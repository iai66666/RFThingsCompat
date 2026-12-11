using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 尖塔琐事 3.0 新增的「出牌时随机」卡牌。
/// 随机流都是战斗内的 <c>Rng.CombatCardSelection</c> / <c>Rng.CombatEnergyCosts</c>，
/// 用克隆流按源码同样的候选顺序重放一次，得到「现在打出这张牌会随到谁」。
/// 只读：不调用任何 Cmd，也不改真牌。
/// </summary>
internal static partial class CardPredictions
{
    private static void RegisterThings3Cards()
    {
        Add<CardModel>("STS2_Things.Cards.ThingsExpressVintage", ExpressVintage);
        Add<CardModel>("STS2_Things.Cards.ThingsBoundFolio", BoundFolioDiscount);
        Add<CardModel>("STS2_Things.Cards.ThingsIcedCitrusFizz", IcedCitrusFizz);
        Add<CardModel>("STS2_Things.Cards.ThingsSunstrokeCard", Sunstroke);
        Add<CardModel>("STS2_Things.Cards.ThingsTidalDrenchCard", TidalDrench);
        Add<CardModel>("STS2_Things.Cards.ThingsPhilosopherStoneCard", PhilosopherStone);
        Add<CardModel>("STS2_Things.Cards.ThingsBountyNotice", BountyNotice);
        Add<CardModel>("STS2_Things.Cards.ThingsGeneReprogramming", GeneReprogramming);
    }

    /// <summary>
    /// 基因重编程（ThingsGeneReprogramming 3.2.0）：把手牌/抽牌堆/弃牌堆里的**状态牌**全部变换成
    /// 角色卡池里的随机**普通**牌（卡池为空时退回故障机器人的普通牌池），
    /// 生成数量等于状态牌数量，随机流是 <c>RunState.Rng.CombatCardGeneration</c>（CardFactory.GetForCombat 每次抽一张）。
    /// 变出来的牌会被设为本次战斗费用 0 并带消耗；本牌已升级时还会升级。
    /// 这里直接调用游戏自己的 CardFactory.GetForCombat + 克隆随机流，结果与实战一致。
    /// </summary>
    private static IEnumerable<IHoverTip> GeneReprogramming(CardModel card)
    {
        try
        {
            var player = card.Owner;
            if (player?.RunState == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var statuses = new List<CardModel>();
            foreach (var pileType in new[] { PileType.Hand, PileType.Draw, PileType.Discard })
            {
                var pile = pileType.GetPile(player);
                if (pile == null)
                {
                    continue;
                }
                statuses.AddRange(pile.Cards.Where(other =>
                    other != null && !other.HasBeenRemovedFromState && other.IsTransformable && other.Type == CardType.Status));
            }
            if (statuses.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var pool = player.Character.CardPool
                .GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
                .Where(candidate => candidate.Rarity == CardRarity.Common)
                .ToList();
            if (pool.Count == 0)
            {
                pool = MegaCrit.Sts2.Core.Models.ModelDb.CardPool<MegaCrit.Sts2.Core.Models.CardPools.DefectCardPool>()
                    .GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
                    .Where(candidate => candidate.Rarity == CardRarity.Common)
                    .ToList();
            }
            if (pool.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rng = RngTools.Clone(player.RunState.Rng.CombatCardGeneration);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var generated = MegaCrit.Sts2.Core.Factories.CardFactory
                .GetForCombat(player, pool, statuses.Count, rng)
                .Where(created => created != null)
                .ToList();
            if (generated.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var upgradeResults = card.IsUpgraded;
            var tips = new List<IHoverTip>();
            foreach (var created in generated)
            {
                tips.Add(upgradeResults && created.IsUpgradable
                    ? HoverTipFactory.FromCard(created, true)
                    : HoverTipFactory.FromCard(created));
            }
            return tips;
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 悬赏通缉令（ThingsBountyNotice 3.0）：这张任务牌在标记的精英处获胜后，除了 150 金币，
    /// 还会按 <c>RelicFactory.PullNextRelicFromFront(player, Rare)</c> 给 1 件**稀有遗物**
    /// （ThingsBountyNotice.CreateRareRelicReward）。遗物是遗物抓袋队首，不掷骰，直接亮出本体。
    /// 标记的精英节点由 <c>new Rng(seed, "{卡Id}:act{幕数}").NextInt(候选数)</c> 决定，也确定，
    /// 但地图节点没有可承载的模型提示，故只预测遗物。
    /// </summary>
    private static IEnumerable<IHoverTip> BountyNotice(CardModel card)
    {
        try
        {
            var player = card.Owner;
            if (player?.RunState == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare));
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 日射病（ThingsSunstrokeCard.cs:28-42）：从手牌里随机点燃 1 张
    /// （CombatCardSelection.NextInt(list.Count)，候选 = 除自己、未带"着火"、且 CanAfflict 的牌）。
    /// </summary>
    private static IEnumerable<IHoverTip> Sunstroke(CardModel card)
    {
        return AfflictOneHandCard(card, "STS2_Things.Afflictions.ThingsAflame");
    }

    /// <summary>
    /// 潮汐浸透（ThingsTidalDrenchCard.cs:28-42）：从手牌里随机冻结 1 张，规则同日射病，恶疾换成"冻结"。
    /// </summary>
    private static IEnumerable<IHoverTip> TidalDrench(CardModel card)
    {
        return AfflictOneHandCard(card, "STS2_Things.Afflictions.ThingsFrozen");
    }

    /// <summary>
    /// 「随机给手牌里一张挂上指定恶疾」的共用实现：
    /// 用卡牌自己的恶疾模型做 CanAfflict 判定（反射取 ModelDb.Affliction&lt;T&gt;），保证候选与游戏一致。
    /// </summary>
    private static IEnumerable<IHoverTip> AfflictOneHandCard(CardModel card, string afflictionTypeName)
    {
        try
        {
            var afflictionType = Things.FindType(afflictionTypeName);
            if (afflictionType == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var modelDbMethod = typeof(ModelDb).GetMethod("Affliction", System.Type.EmptyTypes);
            var generic = modelDbMethod?.MakeGenericMethod(afflictionType);
            var affliction = generic?.Invoke(null, null);
            if (affliction == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var canAfflict = afflictionType.GetMethod("CanAfflict", new[] { typeof(CardModel) });
            var hand = PileType.Hand.GetPile(card.Owner)?.Cards;
            if (hand == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var candidates = hand
                .Where(other => other != card)
                .Where(other => other.Affliction == null || other.Affliction.GetType() != afflictionType)
                .Where(other => canAfflict == null || canAfflict.Invoke(affliction, new object[] { other }) is true)
                .ToList();
            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.Clone(card.Owner.RunState.Rng.CombatCardSelection);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var index = rng.NextInt(candidates.Count);
            if (index < 0 || index >= candidates.Count)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            return Tips.Card(candidates[index], card);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 贤者之石（ThingsPhilosopherStoneCard.cs:60-95）：偶数回合开始时，
    /// 从「战斗中可升级的牌」里 Rng.CombatCardSelection.NextItem 一张并升级。
    /// 候选来自卡牌自己的 GetActiveCombatCards（反射调用，避免自己猜牌堆范围）。
    /// </summary>
    private static IEnumerable<IHoverTip> PhilosopherStone(CardModel card)
    {
        try
        {
            var pcs = card.Owner.PlayerCombatState;
            if (pcs == null || pcs.TurnNumber <= 0 || pcs.TurnNumber % 2 != 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            if (Reflect.CallStatic(card.GetType(), "GetActiveCombatCards", card.Owner) is not System.Collections.IEnumerable raw)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var candidates = raw.Cast<CardModel>()
                .Where(other => other != null && other != card && other.IsUpgradable)
                .ToList();
            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.Clone(card.Owner.RunState.Rng.CombatCardSelection);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = rng.NextItem<CardModel>(candidates);
            return picked == null ? Enumerable.Empty<IHoverTip>() : Tips.Card(picked, card);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>手牌里除自己以外的牌（按 PileType.Hand 的现有顺序）。</summary>
    private static List<CardModel> OtherHandCards(CardModel self)
    {
        var pile = PileType.Hand.GetPile(self.Owner);
        return pile == null
            ? new List<CardModel>()
            : pile.Cards.Where(card => card != self).ToList();
    }

    /// <summary>
    /// 陈年佳酿（ThingsExpressVintage.cs:30-50）：获得能量后，从手牌（除自己）里随机弃 N 张：
    /// 循环 N 次 CombatCardSelection.NextItem，取出一张就从候选里删掉。
    /// </summary>
    private static IEnumerable<IHoverTip> ExpressVintage(CardModel card)
    {
        try
        {
            var count = card.DynamicVars.Cards.IntValue;
            if (count <= 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var candidates = OtherHandCards(card);
            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.Clone(card.Owner.RunState.Rng.CombatCardSelection);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = new List<CardModel>();
            while (picked.Count < count && candidates.Count > 0)
            {
                var one = rng.NextItem<CardModel>(candidates);
                if (one == null)
                {
                    break;
                }
                candidates.Remove(one);
                picked.Add(one);
            }
            return Tips.Cards(picked, card);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 装订成册（ThingsBoundFolio.cs · 折扣印章）：从手牌（除自己、非 X 费、可减费）里
    /// 连取 DiscountCount 张设为 0 费；优先挑「当前费用 > 0」的牌，没有才退回全部候选。
    /// 随机流 CombatEnergyCosts.NextItem，逐张取出后从候选删除。
    /// </summary>
    private static IEnumerable<IHoverTip> BoundFolioDiscount(CardModel card)
    {
        try
        {
            var candidates = OtherHandCards(card)
                .Where(other => !other.EnergyCost.CostsX && other.EnergyCost.Canonical >= 0)
                .ToList();
            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var paid = candidates
                .Where(other => other.EnergyCost.GetWithModifiers(CostModifiers.All) > 0)
                .ToList();
            var pool = paid.Count > 0 ? paid : candidates;
            var count = card.DynamicVars["DiscountCount"].IntValue;
            if (count <= 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.Clone(card.Owner.RunState.Rng.CombatEnergyCosts);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = new List<CardModel>();
            for (var i = 0; i < count && pool.Count > 0; i++)
            {
                var one = rng.NextItem<CardModel>(pool);
                if (one == null)
                {
                    break;
                }
                pool.Remove(one);
                picked.Add(one);
            }
            return Tips.Cards(picked, card);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 冰镇柑橘气泡水（ThingsIcedCitrusFizz.cs:20-40）：把手里 1 张牌的费用改成 TargetCost。
    /// 候选由卡牌自己的 IsEligibleCostTarget 决定（反射调用，保证与游戏判定一致），
    /// 优先挑「当前费用不等于目标费用」的牌，随机流 CombatEnergyCosts 一次 NextItem。
    /// </summary>
    private static IEnumerable<IHoverTip> IcedCitrusFizz(CardModel card)
    {
        try
        {
            var type = card.GetType();
            var hand = PileType.Hand.GetPile(card.Owner)?.Cards;
            if (hand == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var eligible = hand
                .Where(other => Reflect.CallStatic(type, "IsEligibleCostTarget", card, other) is true)
                .ToList();
            if (eligible.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var targetCost = card.DynamicVars["TargetCost"].IntValue;
            var different = eligible
                .Where(other => other.EnergyCost.GetWithModifiers(CostModifiers.All) != targetCost)
                .ToList();
            var pool = different.Count > 0 ? different : eligible;
            var rng = RngTools.Clone(card.Owner.RunState.Rng.CombatEnergyCosts);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = rng.NextItem<CardModel>(pool);
            return picked == null ? Enumerable.Empty<IHoverTip>() : Tips.Card(picked, card);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }
}
