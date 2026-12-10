using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>批次：会随机变换手牌的药水（熵减）。</summary>
internal static partial class PotionPredictions
{
    /// <summary>「尖塔：琐事」里唯一会随机生成卡牌的药水。</summary>
    private const string NegentropyTypeName = "STS2_Things.Potions.ThingsNegentropy";

    private static void RegisterTransformations()
    {
        Add<PotionModel>(NegentropyTypeName, Negentropy);
        Add<PotionModel>("STS2_Things.Potions.ThingsHearthsideBrew", HearthsideBrew);
        Add<PotionModel>("STS2_Things.Potions.ThingsScaldingDraught", ScaldingDraught);
        Add<PotionModel>("STS2_Things.Potions.ThingsClarifyingTonic", ClarifyingTonic);
        // 「星海吧台」调出来的苦艾基特调：4 种配料各一个类，使用后都是抽 4 张
        Add<PotionModel>("STS2_Things.Potions.ThingsCocktailAbsintheChili", AbsintheCocktail);
        Add<PotionModel>("STS2_Things.Potions.ThingsCocktailAbsintheIce", AbsintheCocktail);
        Add<PotionModel>("STS2_Things.Potions.ThingsCocktailAbsintheSugar", AbsintheCocktail);
        Add<PotionModel>("STS2_Things.Potions.ThingsCocktailAbsintheHoney", AbsintheCocktail);
    }

    /// <summary>
    /// 清澄露（ThingsClarifyingTonic 3.1.1）：清掉手牌恶疾、三种虚弱/脆弱/易伤各减 2，
    /// 最后 <c>DrawWithoutBlockingOnOtherPlayers(Cards=1)</c> 抽 1 张。抽牌不掷骰，直接给牌堆顶那张。
    /// </summary>
    private static IEnumerable<IHoverTip> ClarifyingTonic(PotionModel potion)
    {
        return PredictDrawnCards(potion);
    }

    /// <summary>
    /// 苦艾基特调（ThingsStarlightCocktailBase 的 4 个子类）：基底是苦艾时使用后
    /// <c>CardPileCmd.Draw(Cards=4)</c>，其余效果（能量/格挡/治疗/力量等）不抽牌，所以牌堆顶顺序可直接给。
    /// </summary>
    private static IEnumerable<IHoverTip> AbsintheCocktail(PotionModel potion)
    {
        return PredictDrawnCards(potion);
    }

    /// <summary>
    /// 同炉暖酿（ThingsHearthsideBrew.cs:41-70）：给所有队友上格挡，然后每人抽 1 张牌。
    /// 抽牌不消耗随机数——牌堆顶就是下一张，所以直接显示自己抽牌堆顶部那几张。
    /// </summary>
    private static IEnumerable<IHoverTip> HearthsideBrew(PotionModel potion)
    {
        return PredictDrawnCards(potion);
    }

    /// <summary>
    /// 炽血烈酒（ThingsScaldingDraught.cs:44-63）：失去生命 → 获得能量 → 抽 2 张牌 → 获得力量。
    /// 抽牌同样不掷骰，直接给抽牌堆顶部那几张。
    /// </summary>
    private static IEnumerable<IHoverTip> ScaldingDraught(PotionModel potion)
    {
        return PredictDrawnCards(potion);
    }

    /// <summary>
    /// 通用「抽牌预测」：按药水自己的 Cards 变量，取抽牌堆顶部对应张数。
    /// 抽牌堆不够时只给现有的那几张（剩下的要先洗弃牌堆，顺序由 Shuffle 流决定，不猜）。
    /// </summary>
    private static IEnumerable<IHoverTip> PredictDrawnCards(PotionModel potion)
    {
        var owner = potion.Owner;
        if (owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var pile = CardPile.Get(PileType.Draw, owner);
        if (pile == null || pile.Cards.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var count = 1;
        if (potion.DynamicVars.TryGetValue("Cards", out var cardsVar))
        {
            count = (int)cardsVar.BaseValue;
        }
        if (count <= 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var drawn = pile.Cards.Take(System.Math.Min(count, pile.Cards.Count)).ToList();
        return Tips.Cards(drawn, potion);
    }

    /// <summary>
    /// 熵减（ThingsNegentropy.cs:36-82）：使用后把手里每张可转换的卡换成一张随机卡，
    /// 并且每张都独立掷一次「是否升级」。全程只用一条流 RunState.Rng.CombatCardGeneration，
    /// 按手牌顺序逐张连续消费，每张固定 2 次：
    ///   1) CardFactory.GetForCombat(…,1,gen) → FilterForCombat → FilterForRun → rng.NextItem(opts) = 1 次 NextInt(0, count)
    ///   2) gen.NextBool() —— 源码是 if (gen.NextBool() && val.IsUpgradable)，短路在右边，**必定**消费一次
    /// 后面 CardCmd.Transform(…, rng: null) 因为每个 CardTransformation 都带显式 Replacement，不消耗随机。
    ///
    /// 候选池顺序必须照抄：CharacterCardPools → 各池 GetUnlockedCards → FilterForCombat（保序去重）→ ToList；
    /// 每张手牌的候选都先剔掉与它同 Id 的那张（:63-67），再经 GetForCombat 内部那一遍过滤。
    /// 预测侧不能排序、不能 HashSet 化，否则索引会错位。
    /// </summary>
    private static IEnumerable<IHoverTip> Negentropy(PotionModel potion)
    {
        try
        {
            // 源码要求战斗中（:40），不在战斗里就不预测
            if (!CombatManager.Instance.IsInProgress)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = potion.Owner;
            var runState = player?.RunState;
            var runRng = runState?.Rng;
            if (player == null || runState == null || runRng == null || player.PlayerCombatState == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var hand = CardPile.Get(PileType.Hand, player);
            if (hand == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var originals = hand.Cards.Where(c => c != null && c.IsTransformable).ToList();
            if (originals.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();   // 不消耗随机
            }

            var pool = CardFactory.FilterForCombat(
                    player.UnlockState.CharacterCardPools
                        .SelectMany(p => p.GetUnlockedCards(player.UnlockState, runState.CardMultiplayerConstraint))
                        .ToList())
                .ToList();
            if (pool.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();   // 不消耗随机
            }

            // 克隆真实流后逐张重放；真实 Rng 不动
            var rng = RngTools.Clone(runRng.CombatCardGeneration);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var tips = new List<IHoverTip>();
            var mapping = new List<string>();
            foreach (var original in originals)
            {
                // 同序：先剔同名，再补回整池（源码 :63-67）
                var options = pool.Where(c => c.Id != original.Id).ToList();
                if (options.Count == 0)
                {
                    options = pool;
                }

                // CardFactory.GetForCombat 内部会再跑一遍 FilterForCombat + FilterForRun，必须一起复刻
                var filtered = CardFactory.FilterForCombat(options)
                    .Where(c => c.IsAllowedInRun(runState))
                    .ToList();
                if (filtered.Count == 0)
                {
                    break;                              // 游戏侧这时 NextItem 返回 null（不消耗随机），预测到此为止
                }

                var picked = filtered[rng.NextInt(0, filtered.Count)];   // 第 1 次
                var upgradeRoll = rng.NextBool();                        // 第 2 次：无条件消费

                var preview = picked.ToMutable();                        // 只造预览副本，不写战斗状态
                preview.Owner = player;
                var upgraded = upgradeRoll && preview.IsUpgradable;
                if (upgraded)
                {
                    preview.UpgradeInternal(false);                      // 与 PredictionUtils.UpgradeCard 同一条预览路径
                    preview.FinalizeUpgradeInternal();
                }

                tips.AddRange(Tips.Card(preview, source: potion));
                mapping.Add(original.Title + "→" + preview.Title);
            }

            if (tips.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            return tips;
        }
        catch (System.Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 熵减预测失败：{ex.Message}");
            return Enumerable.Empty<IHoverTip>();
        }
    }
}