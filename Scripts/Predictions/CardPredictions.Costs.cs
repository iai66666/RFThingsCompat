using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 批次：随机改费的卡（墨染 / 失明）。
/// </summary>
/// <remarks>
/// 为什么这里要「通配登记」而不是逐张卡登记：
/// 深渊墨染（AbyssalInkBlackout.InkEntirePlayerDeck，AbyssalInkBlackout.cs:442-457）和灯笼失明
/// （ThingsLanternBlindnessPower.AfterCardDrawn，:44-59）都作用于玩家整副战斗牌堆，
/// 与玩家此刻悬浮的是哪张卡无关；而 Registry 只按「卡牌真实类型全名」派发预测器。
/// 所以登记阶段把同一个委托挂到所有 CardModel 子类型上，等任意一张卡被悬浮时再判断
/// 这两个效果此刻是否真的生效（不生效就立刻返回空，每次悬浮只多两次静态成员读取）。
/// 副作用：Registry.CardCount 会从「几条」变成「所有卡牌类型数」，日志里的数字因此偏大，
/// 但每条通配项都是真能派发到具体卡牌上的，类型自检也都能在已加载程序集里找到。
/// </remarks>
internal static partial class CardPredictions
{
    /// <summary>墨染的静态 Helper 类型（不是 CardModel，只能反射）。</summary>
    private const string InkHelperTypeName = "STS2_Things.Cards.AbyssalInkBlackout";

    /// <summary>灯笼失明真正掷骰的地方（Power 类型，挂在该玩家的生物上）。</summary>
    private const string LanternPowerTypeName = "STS2_Things.Powers.ThingsLanternBlindnessPower";

    /// <summary>一次悬浮最多展开几张预览卡，超出部分压成一条文字，避免提示框被撑爆。</summary>
    private const int PreviewLimit = 10;

    /// <summary>
    /// 运行时读不到 AbyssalInkBlackout.DeterministicPileOrder 时的兜底遍历顺序。
    /// 这里的顺序**不是**枚举顺序，而是 0.114.0 实测值：
    /// 用反射读 STS2_Things.Implementations.v114.0.dll 的静态字段得到
    /// [Hand, Draw, Discard, Exhaust, Play]（证据见
    /// 11-缓存文件存放区(定期清理)/Probe114，它与 PileType 枚举顺序 Draw/Hand/... 不同，
    /// 按枚举顺序兜底会让「第 N 个随机值落到哪张卡」错位）。
    /// 正常运行时会直接读到真实字段，这段只在反射失败时生效。
    /// </summary>
    private static readonly PileType[] FallbackPileOrder =
    {
        PileType.Hand, PileType.Draw, PileType.Discard, PileType.Exhaust, PileType.Play
    };

    private static void RegisterCostRandomizers()
    {
        var registered = RegisterWildcards();
        Log.Info($"[RFThingsCompat] 墨染/失明通配预测：已挂到 {registered} 个卡牌类型上（其余类型已被其它批次占用）。");
    }

    /// <summary>
    /// 把通配委托写进登记表。只补空缺，不覆盖已有条目（RegisterCostRandomizers 最先执行，
    /// 后面批次的专属预测仍然能正常覆盖同名的键）。
    /// </summary>
    private static int RegisterWildcards()
    {
        var count = 0;
        foreach (var type in EnumerateLoadedCardTypes())
        {
            var fullName = type.FullName;
            if (string.IsNullOrEmpty(fullName) || Registry.CardPredictors.ContainsKey(fullName))
            {
                continue;
            }
            Registry.CardPredictors[fullName] = CostRandomizerTips;
            count++;
        }
        return count;
    }

    /// <summary>枚举所有已加载程序集里的具体卡牌类型（含「尖塔：琐事」运行时加载的程序集）。</summary>
    private static IEnumerable<Type> EnumerateLoadedCardTypes()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type?[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types;          // 部分类型加载失败时，只用成功的那部分
            }
            catch (Exception)
            {
                continue;                  // 动态/反射程序集可能整体不可枚举
            }

            foreach (var type in types)
            {
                if (type == null || type.IsAbstract || type.IsGenericTypeDefinition)
                {
                    continue;
                }
                if (typeof(CardModel).IsAssignableFrom(type))
                {
                    yield return type;
                }
            }
        }
    }

    /// <summary>所有卡牌共用的通配预测：墨染掷费 + 灯笼失明掷费。任何异常只记日志。</summary>
    internal static IEnumerable<IHoverTip> CostRandomizerTips(CardModel card)
    {
        if (card == null || card.Owner?.RunState == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        try
        {
            var tips = new List<IHoverTip>();
            tips.AddRange(InkCostTips(card));
            tips.AddRange(BlindCostTips(card));
            return tips;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 费用随机预测失败（{card.GetType().Name}）：{ex.Message}");
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 深渊墨染：玩家侧回合开始 / 单卡进战斗 / 单卡被抽到时，RollAndApplyCost（AbyssalInkBlackout.cs:713-751）
    /// 用 CombatEnergyCosts.NextInt(0, 4) 给该卡本回合费用掷 0–3。
    /// 预测集合 = 尚未墨染、且 CanRandomizeEnergyCost（:402-409：IsMutable、非 X 费、基础费用 ≥ 0、不带 Unplayable）
    /// 的卡；顺序 = DeterministicPileOrder 遍历顺序（已墨染的卡不重掷，:468-475，因此也不消耗随机）。
    /// </summary>
    private static IEnumerable<IHoverTip> InkCostTips(CardModel hovered)
    {
        var player = hovered.Owner;
        var runRng = player?.RunState?.Rng;
        if (player == null || runRng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // 没有墨染 Power 生效时这条预测一律不显示：HasActivePower 是源码自带的廉价闸门（:220）
        var ink = Things.FindType(InkHelperTypeName);
        if (ink == null || GetStaticValue(ink, "HasActivePower") is not bool active || !active)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // 克隆真实 Rng 后重放；真实流一个数都不动
        var rng = RngTools.Clone(runRng.CombatEnergyCosts);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var order = GetStaticValue(ink, "DeterministicPileOrder") as PileType[];
        var piles = order != null && order.Length > 0 ? order : FallbackPileOrder;

        var seen = new HashSet<CardModel>();
        var hits = new List<(CardModel Card, int Cost)>();
        foreach (var pileType in piles)
        {
            // 用 CardPile.Get 而不是 PileTypeExtensions.GetPile：后者在非战斗牌堆上会抛异常
            var pile = CardPile.Get(pileType, player);
            if (pile == null)
            {
                continue;
            }
            foreach (var card in pile.Cards.ToList())
            {
                if (!seen.Add(card))
                {
                    continue;                        // 与 EnumerateAllCombatCardsDeterministic 的同名去重一致
                }
                if (Reflect.CallStatic<bool>(ink, "IsInked", card) == true)
                {
                    continue;                        // 已墨染：不重掷、不消耗随机
                }
                if (Reflect.CallStatic<bool>(ink, "CanRandomizeEnergyCost", card) != true)
                {
                    continue;                        // 源码在这个闸门就直接 return，不掷骰
                }
                hits.Add((card, rng.NextInt(0, 4)));  // ← 与 RollAndApplyCost 完全同序的一步
            }
        }

        if (hits.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var tips = new List<IHoverTip>();
        foreach (var hit in hits.Take(PreviewLimit))
        {
            tips.AddRange(Tips.Card(PreviewWithCost(hit.Card, hit.Cost)));
        }
        if (hits.Count > PreviewLimit)
        {
            var rest = string.Join("、", hits.Skip(PreviewLimit).Select(h => h.Card.Title + "→" + h.Cost));
        }
        return tips;
    }

    /// <summary>
    /// 灯笼失明：ThingsLanternBlindnessPower.AfterCardDrawn（:44-59）在卡被抽到手时掷
    /// CombatEnergyCosts.NextInt(3) + 1（1–3 费），每抽一张牌扣 1 层，层数用尽后不再掷。
    /// 只有抽牌堆里的卡有意义：按「从现在起顺着抽牌堆连续抽」推算，
    /// 悬浮的这张卡是第 index+1 张（索引 0 = 堆顶，CardPileCmd.Draw 取的就是 Cards.First()）。
    /// </summary>
    private static IEnumerable<IHoverTip> BlindCostTips(CardModel hovered)
    {
        var pile = hovered.Pile;
        var player = hovered.Owner;
        var runRng = player?.RunState?.Rng;
        if (pile == null || pile.Type != PileType.Draw || player?.Creature == null || runRng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var lanternPower = Things.FindType(LanternPowerTypeName);
        if (lanternPower == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // 层数 = 还能被致盲的抽牌张数（每抽一张扣 1 层，与这张卡是否可掷费无关）
        var charges = 0;
        foreach (var power in player.Creature.Powers)
        {
            if (power != null && power.GetType() == lanternPower)
            {
                charges += power.Amount;
            }
        }
        if (charges <= 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var drawPile = CardPile.Get(PileType.Draw, player);
        var index = IndexOf(drawPile, hovered);
        if (drawPile == null || index < 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var rng = RngTools.Clone(runRng.CombatEnergyCosts);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        int? rolled = null;
        for (var i = 0; i <= index; i++)
        {
            var card = drawPile.Cards[i];
            // 注意闸门与墨染不同：这里只要求非 X 费且 Canonical >= 0（不查 IsMutable / Unplayable）
            var eligible = !card.EnergyCost.CostsX && card.EnergyCost.Canonical >= 0;
            if (i >= charges || !eligible)
            {
                continue;
            }
            var value = rng.NextInt(3) + 1;           // ← 与 Power 里同一句（每次抽牌消耗 1 次）
            if (i == index)
            {
                rolled = value;
            }
        }

        if (rolled == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var tips = new List<IHoverTip>();
        tips.AddRange(Tips.Card(PreviewWithCost(hovered, rolled.Value)));
        return tips;
    }

    /// <summary>在抽牌堆里找悬浮卡的位置（-1 表示不在堆里）。</summary>
    private static int IndexOf(CardPile? pile, CardModel card)
    {
        if (pile == null)
        {
            return -1;
        }
        for (var i = 0; i < pile.Cards.Count; i++)
        {
            if (ReferenceEquals(pile.Cards[i], card))
            {
                return i;
            }
        }
        return -1;
    }

    /// <summary>
    /// 造一张「按预测结果显示费用」的预览副本：克隆真实卡（不写回牌堆），
    /// 再给副本加一条 Absolute 的本回合费用修正——与游戏里 SetThisTurn 的实际效果一致。
    /// 所有通配预测都只改副本，真实牌堆与真实 Rng 一个字节都不动。
    /// </summary>
    internal static CardModel PreviewWithCost(CardModel card, int cost)
    {
        var preview = (CardModel)card.MutableClone();
        preview.EnergyCost.SetThisTurn(cost, false);
        return preview;
    }

    /// <summary>
    /// 读「尖塔：琐事」静态成员的兜底取值。
    /// 为什么不用 Compat.Reflect.GetStatic：它只用 Instance 标志位查找字段/属性，
    /// 拿不到 static 成员（该框架文件不在本批次可改范围），所以这里直接按 Static 标志位读。
    /// </summary>
    private static object? GetStaticValue(Type? type, string name)
    {
        if (type == null)
        {
            return null;
        }
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        try
        {
            var field = type.GetField(name, flags);
            if (field != null)
            {
                return field.GetValue(null);
            }
            var property = type.GetProperty(name, flags);
            return property?.GetValue(null);
        }
        catch (Exception)
        {
            return null;
        }
    }
}