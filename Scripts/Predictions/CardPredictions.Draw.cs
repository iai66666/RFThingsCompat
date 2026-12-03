using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>批次：抽到时触发随机效果的卡（蜂蜡）。</summary>
internal static partial class CardPredictions
{
    /// <summary>「尖塔：琐事」里唯一在抽牌时掷骰的卡。类型只在运行时存在，按全名登记。</summary>
    private const string StickyBeeswaxTypeName = "STS2_Things.Cards.ThingsStickyBeeswax";

    private static void RegisterDrawTriggers()
    {
        // 这张卡自己也会被墨染/失明改费，所以把通配预测和专属预测串成一条：
        // 通配项在 RegisterCostRandomizers 里已经挂过一次，这里覆盖同名键时必须把那份内容带上。
        Add<CardModel>(StickyBeeswaxTypeName, card =>
            CostRandomizerTips(card).Concat(StickyBeeswaxPenalty(card)));
    }

    /// <summary>
    /// 粘性蜂蜡：被抽到手的一瞬间（ThingsStickyBeeswax.cs:64-110）用 CombatEnergyCosts.NextItem(候选)
    /// 从手牌里挑一张「可加费」的卡 +1 费（NextItem = 1 次 NextInt(0, count)）。
    /// 候选 = 手牌里 c != 自己 && !c.EnergyCost.CostsX && c.EnergyCost.Canonical >= 0（:49-56），
    /// 顺序就是手牌槽位顺序（CardPile.Cards 的当前顺序，预测侧不能排序）。
    ///
    /// 只在「它还没到手」时给预测：悬浮抽牌堆/弃牌堆里的它，得到的就是下一次抽到它时会被加费的卡。
    /// 已经到手时掷骰早已结算，事后重算只会拿到「下一次」的随机值，那是错的。
    /// </summary>
    private static IEnumerable<IHoverTip> StickyBeeswaxPenalty(CardModel wax)
    {
        try
        {
            return StickyBeeswaxPenaltyCore(wax);
        }
        catch (Exception ex)
        {
            // 预测只是锦上添花：取数失败只写日志，绝不打断 UI
            Log.Warn($"[RFThingsCompat] 粘性蜂蜡预测失败：{ex.Message}");
            return Enumerable.Empty<IHoverTip>();
        }
    }

    private static IEnumerable<IHoverTip> StickyBeeswaxPenaltyCore(CardModel wax)
    {
        var owner = wax.Owner;
        var runRng = owner?.RunState?.Rng;
        if (owner == null || runRng == null || wax.CombatState == null)
        {
            return Enumerable.Empty<IHoverTip>();      // 不在战斗里就没有「被抽到」这件事
        }

        var pileType = wax.Pile?.Type;
        if (pileType == PileType.Hand)
        {
            // 已经在手里：AfterCardDrawn 当场结算完了。唯一还有信息量的是源码的兜底分支
            // _pendingPenalty（抽到时手里没有可加费的卡）：改成「接下来抽到的第一张合格卡 +1 费」，且不掷骰。
            return Reflect.GetField(wax, "_pendingPenalty") is bool pending && pending
                ? Enumerable.Empty<IHoverTip>()
                : Enumerable.Empty<IHoverTip>();
        }
        if (pileType == null || pileType == PileType.Deck)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var hand = CardPile.Get(PileType.Hand, owner);
        if (hand == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var candidates = hand.Cards
            .Where(c => c != null && !ReferenceEquals(c, wax) && !c.EnergyCost.CostsX && c.EnergyCost.Canonical >= 0)
            .ToList();
        if (candidates.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var rng = RngTools.Clone(runRng.CombatEnergyCosts);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // 候选顺序与源码完全一致，所以这里的索引直接对应真实抽牌时会选中的那张
        var hit = candidates[rng.NextInt(0, candidates.Count)];
        var preview = (CardModel)hit.MutableClone();
        preview.EnergyCost.AddThisTurnOrUntilPlayed(1, false);   // 与 ApplyPenalty 同一句（:58-62）

        var tips = new List<IHoverTip>();
        tips.AddRange(Tips.Card(preview, source: wax));
        return tips;
    }
}