using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 批次 C：遗物 / 药水 / 随机数值类。
///
/// 取数只有两条路线，逐个事件确认过用哪条（不要凭感觉套）：
/// 1) 事件在「选项生成 / 事件开始」阶段就把结果掷完并存进私有字段
///    （_oilPotion / _mudPotion / _vendingPotions / _offeredRelic / _offer）
///    → 反射读字段。最精确（Rng 早被别的东西消耗过也没关系），而且完全不碰真实 Rng。
/// 2) 事件在「点选项」时才掷骰（NextItem / NextInt / NextFloat），或是无骰的「遗物袋队首」
///    → 克隆真实 Rng 后重放同样的调用；遗物袋队首只做只读窥视，
///      绝不复用 RelicFactory.PullNextRelicFromFront —— 它会真的把遗物从袋里移走（写状态）。
///
/// 纯数值结果（伤害/金币）本来就能从 DynamicVars 或选项文案看到，本文件不重复；
/// 只有「玩家此刻看不到、又影响决策」的随机结果才出提示。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterMiscReveals()
    {
        // 1. 计时器台架：开局掷好的那瓶油（私有字段）
        Add<EventModel>("STS2_Things.Events.ThingsChronometerRig", MiscChronometerRig);

        // 2. 淤泥绞盘：开局掷好的泥浆药水 + 第三段遗物稀有度掷骰
        Add<EventModel>("STS2_Things.Events.ThingsSiltWinch", MiscSiltWinch);

        // 3. 怨恨贩卖机：开局掷好的 3 瓶货 + 踢机器时的 NextItem 没收
        Add<EventModel>("STS2_Things.Events.ThingsGrudgeVendingMachine", MiscGrudgeVendingMachine);

        // 4. 有礼貌的巨口：_offeredRelic 是「遗物袋队首」，无骰；选项自带提示里已经显示了它，
        //    这里只在游戏没给该遗物提示时兜底追加，保证不会出现两条一样的提示。
        Add<EventModel>("STS2_Things.Events.ThingsPoliteMaw", MiscPoliteMaw);

        // 5. 遗物工坊：同理（_offer = 队首，名示在 DynamicVars["Offer"] + TRADE 选项自带提示里）
        Add<EventModel>("STS2_Things.Events.ThingsRelicWorkshop", MiscRelicWorkshop);

        // 6. 尖刺门：推门 1 骰稀有度 + 抽签（确定性 FNV，非随机）+ 挤过去 NextItem 降级
        Add<EventModel>("STS2_Things.Events.ThingsSpikedDoor", MiscSpikedDoor);

        // 7. 歪配重：短板升级 NextItem
        Add<EventModel>("STS2_Things.Events.ThingsCrookedCounterweight", MiscCrookedCounterweight);

        // 8. 咬人的箱子：伸手 NextInt(2) 分支 + 重试 NextInt(100) 分支 + 嵌木的普通遗物
        Add<EventModel>("STS2_Things.Events.ThingsBitingChest", MiscBitingChest);
    }

    // ───────────────────────────── 1. 计时器台架 ─────────────────────────────

    /// <summary>
    /// ThingsChronometerRig：事件开始前就掷好一瓶药水（_oilPotion），
    /// OIL_POTION 只是把它发下来（ThingsChronometerRig.cs:76-79 掷、:182-184 发），
    /// 所以这里是「读出已经掷好的结果」，不重放。OIL_GOLD 是固定 35 金，没有随机成分。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscChronometerRig(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "OIL_POTION")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (Reflect.GetField(model, "_oilPotion") is not PotionModel potion)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Potion(potion);
    }

    // ───────────────────────────── 2. 淤泥绞盘 ─────────────────────────────

    /// <summary>
    /// ThingsSiltWinch：
    /// - HAUL_2_POTION：泥浆药水在事件开始就掷好（ThingsSiltWinch.cs:74-79），
    ///   这一页给不给药水也是那时定的（:147、:161-168）→ 读字段。
    /// - HAUL_3：只有「罕见/稀有遗物都有货」时才掷一次 NextFloat()&lt;0.35 选稀有度（:214-220），
    ///   属于「点下去才掷」，必须克隆 Rng 重放 1 骰；遗物本体是遗物袋队首（无骰）。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscSiltWinch(EventModel model, EventOption option)
    {
        var key = OptionKey(option);

        if (key == "HAUL_2_POTION")
        {
            if (Reflect.GetField(model, "_mudPotion") is not PotionModel mud)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            return Tips.Potion(mud);
        }

        if (key != "HAUL_3")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var owner = model.Owner;
        if (owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var hasUncommon = MiscHasGrabBagRelic(owner, RelicRarity.Uncommon);
        var hasRare = MiscHasGrabBagRelic(owner, RelicRarity.Rare);
        if (!hasUncommon && !hasRare)
        {
            // 两种稀有度都没货 → 事件这一跳不给遗物（:214-221 的 val2 为 null 分支）
            return Enumerable.Empty<IHoverTip>();
        }

        RelicRarity rarity;
        var rolledHere = hasUncommon && hasRare;
        if (rolledHere)
        {
            var roll = MiscCloneNextFloat(model);
            if (roll == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            rarity = roll.Value < 0.35f ? RelicRarity.Rare : RelicRarity.Uncommon;
        }
        else
        {
            rarity = hasRare ? RelicRarity.Rare : RelicRarity.Uncommon;
        }

        return MiscRelicGiftTips(owner, rarity);
    }

    // ─────────────────────────── 3. 怨恨贩卖机 ───────────────────────────

    /// <summary>
    /// ThingsGrudgeVendingMachine：
    /// - INSERT_COIN：3 瓶货在事件开始就掷好（:104-109，每瓶 2 骰、已抽出的会从候选剔除）
    ///   → 读字段；再按事件自己的 CanReceive 过滤（:135、:168），和托盘里真正会出现的货一致。
    /// - KICK_TWICE_POTION：踢两次时 Rng.NextItem(Potions) 随机没收一瓶（:250），是「点下去才掷」的 1 骰
    ///   → 克隆 Rng 重放；没收哪瓶决定「要不要踢」，但用模型提示会被误解成"获得"，所以只写字。
    /// - KICK_TWICE_DEBT / KICK_THRICE：随后的遗物是队首（:261-263 Common、:287-289 Rare）
    /// - TRAY/ BUY_POTION 不处理：每个托盘选项自带的就是那瓶药水的提示（:182），再追加会重复。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscGrudgeVendingMachine(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        var owner = model.Owner;
        if (owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        switch (key)
        {
            case "INSERT_COIN":
            {
                if (Reflect.GetField(model, "_vendingPotions") is not PotionModel[] rolled || rolled.Length == 0)
                {
                    return Enumerable.Empty<IHoverTip>();
                }

                var offerable = rolled.Where(p => p != null && MiscCanReceivePotion(owner, p)).ToList();
                if (offerable.Count == 0)
                {
                    return Enumerable.Empty<IHoverTip>();
                }

                var tips = new List<IHoverTip>();
                tips.AddRange(Tips.Potions(offerable));
                return tips;
            }

            case "KICK_TWICE_POTION":
            {
                var rng = RngTools.EventRng(model);
                var potions = owner.Potions.ToList();
                if (rng == null || potions.Count == 0)
                {
                    return Enumerable.Empty<IHoverTip>();
                }

                var taken = rng.NextItem(potions);
                if (taken == null)
                {
                    return Enumerable.Empty<IHoverTip>();
                }

                var tips = new List<IHoverTip>();
                // 之后若袋子还有普通遗物，会再给 1 件（:261-263）
                tips.AddRange(MiscRelicGiftTips(owner, RelicRarity.Common));
                return tips;
            }

            case "KICK_TWICE_DEBT":
                // 没有药水可没收 → 塞 Debt，然后给普通遗物（:257-264）
                return MiscRelicGiftTips(owner, RelicRarity.Common);

            case "KICK_THRICE":
                // 扣一半金币 + Shame，然后给稀有遗物（:276-291）
                return MiscRelicGiftTips(owner, RelicRarity.Rare);

            default:
                return Enumerable.Empty<IHoverTip>();
        }
    }

    // ─────────────────────── 4/5. 有礼貌的巨口 / 遗物工坊 ───────────────────────

    /// <summary>
    /// ThingsPoliteMaw：_offeredRelic 在事件开始用「遗物袋队首」取好（ThingsPoliteMaw.cs:113-118），
    /// 名字已写进 DynamicVars["Relic"]（:42-54），效果写在 POWER 选项自带的 HoverTips 里（:148-149）。
    /// 也就是说这件遗物对玩家完全可见、没有隐藏随机量；这里只在「选项没带该遗物提示」时兜底，
    /// 免得同一条提示在悬浮里出现两次。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscPoliteMaw(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "POWER")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (Reflect.GetField(model, "_offeredRelic") is not RelicModel relic)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        if (MiscOptionShowsRelic(option, relic))
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relic(relic);
    }

    /// <summary>
    /// ThingsRelicWorkshop：_offer 同样是「遗物袋队首」（ThingsRelicWorkshop.cs:115-128，无骰），
    /// 名字在 DynamicVars["Offer"]（:57-69），TRADE 选项自带它的 HoverTips（:144-146、:190-201）。
    /// REFORGE 是 CardCmd.TransformToRandom(card, Rng)（:267），结果取决于玩家先选哪张卡，
    /// 悬浮阶段无法给出，故不预测。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscRelicWorkshop(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key != "TRADE" && key != "SELL")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (Reflect.GetField(model, "_offer") is not RelicModel offer)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        if (MiscOptionShowsRelic(option, offer))
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relic(offer);
    }

    // ───────────────────────────── 6. 尖刺门 ─────────────────────────────

    /// <summary>
    /// ThingsSpikedDoor（IsShared = true，全员共用同一条事件 Rng）：
    /// - PUSH_TOGETHER：RelicFactory.PullNextRelicFromFront(player, Rng)（:140）= 1 骰 RollRarity
    ///   （&lt;0.5 普通 / &lt;0.83 罕见 / 其余稀有，RelicFactory.cs:81-90）+ 遗物袋队首。
    /// - DRAW_LOTS：替罪羊由确定性 FNV 选出（:89-116，不吃骰）；替罪羊 22 伤 + Injury +（稀有遗物 或 150 金）+ 100 金
    ///   （:154-172），其他人 +50 金 + 随机药水 2 骰（:176-185，拿不到药水则改 30 金）。
    /// - SQUEEZE_PAST：牌组里（手牌不算）已升级卡 NextItem 抽 1 张降级（:197-207）；没有已升级卡则只扣 40 金。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscSpikedDoor(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        var owner = model.Owner;
        if (owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (key == "PUSH_TOGETHER")
        {
            var roll = MiscCloneNextFloat(model);
            if (roll == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rarity = roll.Value < 0.5f
                ? RelicRarity.Common
                : (roll.Value < 0.83f ? RelicRarity.Uncommon : RelicRarity.Rare);
            var relic = MiscRelicPeek(owner, rarity);

            var tips = new List<IHoverTip>();
            tips.AddRange(Tips.Relic(relic));
            return tips;
        }

        if (key == "DRAW_LOTS")
        {
            var victim = MiscIsSpikedDoorVictim(owner);
            if (victim == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            if (victim.Value)
            {
                var hasRare = MiscHasGrabBagRelic(owner, RelicRarity.Rare);
                var tips = new List<IHoverTip>();
                tips.AddRange(MiscRelicGiftTips(owner, RelicRarity.Rare));
                return tips;
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            PotionModel? potion = null;
            try
            {
                // 与 :177 同一条流：克隆当前状态后第一次消耗就是这两骰
                potion = PotionFactory.CreateRandomPotionOutOfCombat(owner, rng, null);
            }
            catch
            {
                potion = null;
            }

            var safeTips = new List<IHoverTip>();
            if (potion != null && MiscCanReceivePotion(owner, potion))
            {
                safeTips.AddRange(Tips.Potion(potion));
            }
            else
            {
            }
            return safeTips;
        }

        if (key == "SQUEEZE_PAST")
        {
            var upgraded = Piles.Deck(owner).Where(c => c.IsUpgraded).ToList();
            if (upgraded.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var target = rng.NextItem(upgraded);
            if (target == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var tips = new List<IHoverTip>();
            tips.AddRange(Tips.Card(target));
            return tips;
        }

        return Enumerable.Empty<IHoverTip>();
    }

    // ─────────────────────────── 7. 歪配重 ───────────────────────────

    /// <summary>
    /// ThingsCrookedCounterweight：SHIM_UPGRADE 在点下去时 Rng.NextItem(候选) 抽 1 张升级
    /// （ThingsCrookedCounterweight.cs:241-256），1 骰；候选是牌组里 IsUpgradable 且 (int)Rarity-1&lt;=1
    /// 的牌（:71-89，即 Basic/Common）。候选为空时选项会换成 SHIM_HEAL（固定 8 治疗），不用预测。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscCrookedCounterweight(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "SHIM_UPGRADE")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var owner = model.Owner;
        var rng = RngTools.EventRng(model);
        if (owner == null || rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var candidates = Piles.Deck(owner)
            .Where(c => c.IsUpgradable && (int)c.Rarity - 1 <= 1)
            .ToList();
        if (candidates.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var target = rng.NextItem(candidates);
        if (target == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var tips = new List<IHoverTip>();
        tips.AddRange(Tips.Card(target));
        return tips;
    }

    // ─────────────────────────── 8. 咬人的箱子 ───────────────────────────

    /// <summary>
    /// ThingsBitingChest：
    /// - REACH：Rng.NextInt(2) == 0 时成功拿稀有遗物，否则受 16 伤进重试页（:150-174），1 骰。
    /// - BITTEN_RETRY 的 REACH_AGAIN：Rng.NextInt(100) &lt; 75 成功，否则塞 1 张 Injury（:176-195），1 骰；
    ///   此时 Rng 已被 REACH 消耗 1 步，克隆的是「当前」状态，所以直接再抽 1 次就对上。
    /// - WEDGE / WEDGE_GOLD：先 HasRelic(Common) 再给普通遗物（:261-296），遗物是队首（无骰）。
    /// </summary>
    private static IEnumerable<IHoverTip> MiscBitingChest(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        var owner = model.Owner;
        if (owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (key == "REACH")
        {
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            if (rng.NextInt(2) != 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var tips = new List<IHoverTip>();
            tips.AddRange(MiscRelicGiftTips(owner, RelicRarity.Rare));
            return tips;
        }

        if (key == "REACH_AGAIN")
        {
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            if (rng.NextInt(100) >= 75)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var tips = new List<IHoverTip>();
            tips.AddRange(MiscRelicGiftTips(owner, RelicRarity.Rare));
            return tips;
        }

        if (key == "WEDGE" || key == "WEDGE_GOLD")
        {
            return MiscRelicGiftTips(owner, RelicRarity.Common);
        }

        return Enumerable.Empty<IHoverTip>();
    }

    // ───────────────────────────── 共用工具 ─────────────────────────────

    /// <summary>
    /// 只读窥视遗物袋队首：复刻 RelicGrabBag.PullFromFront 的选择顺序，但一件都不移除。
    /// 为什么不用 RelicFactory.PullNextRelicFromFront：它会 PullFromFront + SharedRelicGrabBag.Remove，
    /// 真的把遗物从这个跑局里移走（RelicFactory.cs:53-58），预测路径绝不能调。
    /// 稀有度回退链与 RelicGrabBag.GetAvailableDeque 一致（Shop→Common→Uncommon→Rare，RelicGrabBag.cs:229-244），
    /// 过滤条件与游戏里的 PullFromFront(filter) 一致：IsAllowed + 未拥有。
    /// </summary>
    private static RelicModel? MiscRelicPeek(Player? player, RelicRarity rarity)
    {
        if (player == null)
        {
            return null;
        }

        try
        {
            var bag = player.RelicGrabBag;
            if (bag == null)
            {
                return null;
            }

            var runState = player.RunState;
            var saved = bag.ToSerializable();
            if (saved == null)
            {
                return null;
            }

            foreach (var candidate in MiscRarityChain(rarity))
            {
                if (!saved.RelicIdLists.TryGetValue(candidate, out var ids) || ids == null)
                {
                    continue;
                }
                foreach (var id in ids)
                {
                    var relic = ModelDb.GetByIdOrNull<RelicModel>(id);
                    if (relic == null || relic.Rarity != candidate || !relic.IsAllowed(runState))
                    {
                        continue;
                    }
                    if (player.Relics.Any(owned => owned.Id == relic.Id))
                    {
                        continue;
                    }
                    return relic;
                }
            }
        }
        catch
        {
            // 拿不到就当不知道，宁可不显示
        }
        return null;
    }

    /// <summary>RelicGrabBag.GetAvailableDeque 的稀有度回退链（RelicGrabBag.cs:229-244）。</summary>
    private static IEnumerable<RelicRarity> MiscRarityChain(RelicRarity rarity)
    {
        var current = rarity;
        while (current != RelicRarity.None)
        {
            yield return current;
            current = current switch
            {
                RelicRarity.Shop => RelicRarity.Common,
                RelicRarity.Common => RelicRarity.Uncommon,
                RelicRarity.Uncommon => RelicRarity.Rare,
                _ => RelicRarity.None,
            };
        }
    }

    /// <summary>
    /// 复刻 ThingsEventHelpers.HasGrabBagRelic（ThingsEventHelpers.cs:77-83）：
    /// 该稀有度在袋里还「有货且没拥有」。事件里所有「先判断再给遗物」的分支都用它，
    /// 所以我们也要先判断，否则会把别的稀有度的遗物错报成奖励。
    /// </summary>
    private static bool MiscHasGrabBagRelic(Player? player, RelicRarity rarity)
    {
        if (player == null)
        {
            return false;
        }

        try
        {
            var runState = player.RunState;
            return ModelDb.AllRelics.Any(relic =>
                relic.Rarity == rarity
                && relic.IsAllowed(runState)
                && player.RelicGrabBag.Contains(relic)
                && player.Relics.All(owned => owned.Id != relic.Id));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>「先判有货、再取队首」的遗物奖励提示。</summary>
    private static IEnumerable<IHoverTip> MiscRelicGiftTips(Player? player, RelicRarity rarity)
    {
        if (player != null && !MiscHasGrabBagRelic(player, rarity))
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var relic = MiscRelicPeek(player, rarity);
        if (relic == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        return Tips.Relic(relic);
    }

    /// <summary>
    /// 复刻 ThingsEventHelpers.CanReceivePotion（ThingsEventHelpers.cs:97-104）：
    /// 有空药水槽 + ShouldProcurePotion 才拿得到，否则事件改给金币。用反射调它的原实现，免得抄错钩子细节。
    /// </summary>
    private static bool MiscCanReceivePotion(Player? player, PotionModel? potion)
    {
        if (player == null || potion == null)
        {
            return false;
        }

        try
        {
            var helper = Things.FindType("STS2_Things.Events.ThingsEventHelpers");
            if (helper != null && Reflect.CallStatic(helper, "CanReceivePotion", player, potion) is bool allowed)
            {
                return allowed;
            }
        }
        catch
        {
            // 落到下面的兜底
        }

        try
        {
            return player.HasOpenPotionSlots;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>克隆事件 Rng 后只抽一骰 NextFloat(1f)（对应 RollRarity / 0.35 阈值这类判定）。</summary>
    private static float? MiscCloneNextFloat(EventModel model)
    {
        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return null;
        }
        try
        {
            return rng.NextFloat(1f);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 复刻 ThingsSpikedDoor.PickDeterministicScapegoatNetId（ThingsSpikedDoor.cs:89-116）：
    /// 它是 FNV 哈希算出来的确定性值（吃 StringSeed / 层数 / 幕 / 人数），完全不消耗 Rng，
    /// 所以直接反射调原方法判断「本事件的主人在抽签里是不是替罪羊」，比抄一遍哈希更稳。
    /// </summary>
    private static bool? MiscIsSpikedDoorVictim(Player owner)
    {
        try
        {
            var type = Things.FindType("STS2_Things.Events.ThingsSpikedDoor");
            if (type == null)
            {
                return null;
            }
            var result = Reflect.CallStatic(type, "PickDeterministicScapegoatNetId", owner.RunState);
            if (result is ulong netId)
            {
                return owner.NetId == netId;
            }
        }
        catch
        {
            // 反射失败 → 不知道，调用方不显示
        }
        return null;
    }

    /// <summary>选项自带的提示里是否已经包含这件遗物（游戏自己就会把 _offeredRelic / _offer 的提示挂上去）。</summary>
    private static bool MiscOptionShowsRelic(EventOption option, RelicModel relic)
    {
        try
        {
            var existing = option?.HoverTips;
            if (existing == null || relic == null)
            {
                return false;
            }

            var entry = relic.Id.Entry;
            foreach (var tip in existing)
            {
                if (tip == null)
                {
                    continue;
                }
                if (tip.CanonicalModel != null && tip.CanonicalModel.Id == relic.Id)
                {
                    return true;
                }
                // 模型提示的 Id 形如 "LocString with Title=relics.XXX.title and Description=..."，
                // RandomForeseer 的预测提示是同一结构前面加了前缀，所以用「包含模型 Entry」两边都能命中。
                if (!string.IsNullOrEmpty(entry) && !string.IsNullOrEmpty(tip.Id) && tip.Id.Contains(entry))
                {
                    return true;
                }
            }
        }
        catch
        {
            // 判断不出来就当作没显示过（宁多不漏）
        }
        return false;
    }

}