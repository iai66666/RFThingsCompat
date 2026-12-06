using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 遗物类预测：遗物本身是确定的，但「开出来的收益」是随机的，这类也要给可视化预测。
/// </summary>
internal static partial class RelicPredictions
{
    public static void Register()
    {
        Registry.RelicPredictors["STS2_Things.Relics.ThingsHotWaxParcel"] = HotWaxParcel;
        Registry.RelicPredictors["STS2_Things.Relics.ThingsChilledWaxParcel"] = ChilledWaxParcel;
        Registry.RelicPredictors["STS2_Things.Relics.ThingsOneWayTicket"] = OneWayTicket;
        Registry.RelicPredictors["STS2_Things.Relics.ThingsSilverCloche"] = SilverCloche;
    }

    /// <summary>
    /// 单程车票（3.0 新增）：获得时复制牌库里 2 张非基础/非诅咒/非任务牌
    /// （ThingsOneWayTicket.cs:30-52，StableShuffle(PlayerRng.Rewards).Take(2)；牌不够时补基础牌）。
    /// 与冷蜡包裹同一个洗牌语义，直接用玩家奖励流的克隆算。
    /// </summary>
    private static IEnumerable<IHoverTip> OneWayTicket(RelicModel relic)
    {
        var player = relic.Owner;
        if (player?.RunState == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var rng = RngTools.Clone(player.PlayerRng.Rewards);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        // 源码 ThingsOneWayTicket.cs:30-52：list = 非基础/非诅咒/非任务牌; StableShuffle(PlayerRng.Rewards).Take(2)
        var candidates = player.Deck.Cards
            .Where(card => card.Rarity != CardRarity.Basic && card.Type != CardType.Curse && card.Type != CardType.Quest)
            .ToList();
        if (candidates.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var duplicates = MegaCrit.Sts2.Core.Extensions.ListExtensions
            .StableShuffle(candidates, rng)
            .Take(2)
            .ToList();
        return Tips.Cards(duplicates, relic);
    }

    /// <summary>
    /// 银餐盖（3.0 新增）：战斗第 1 回合开始时随机往手牌塞 1 张菜品牌
    /// （ThingsSilverCloche.cs:47-60：Rng.CombatCardGeneration.NextItem(GetDishModels())，费用设 0）。
    /// 菜池是私有静态字段，用反射读；随机流克隆后重放一次 NextItem。
    /// </summary>
    private static IEnumerable<IHoverTip> SilverCloche(RelicModel relic)
    {
        try
        {
            var player = relic.Owner;
            if (player?.RunState == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            if (Reflect.CallStatic(relic.GetType(), "GetDishModels") is not IEnumerable<CardModel> dishModels)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var dishes = dishModels.Where(card => card != null).ToList();
            if (dishes.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.Clone(player.RunState.Rng.CombatCardGeneration);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = rng.NextItem<CardModel>(dishes);
            return picked == null ? Enumerable.Empty<IHoverTip>() : Tips.Card(picked, relic);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 冷蜡包裹：任务达成时把 2 张可升级牌升级（ThingsChilledWaxParcel.cs:116，
    /// ListExtensions.StableShuffle(deck, Owner.PlayerRng.Rewards).Take(2)）。
    /// 洗牌用的就是玩家奖励流，所以直接交给随机数预测模组的 PredictUpgradedDeckCards（同一套 StableShuffle）。
    /// </summary>
    private static IEnumerable<IHoverTip> ChilledWaxParcel(RelicModel relic)
    {
        var player = relic.Owner;
        if (player?.RunState == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var rng = RngTools.Clone(player.PlayerRng.Rewards);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        // 源码 ThingsChilledWaxParcel：deck.Where(IsUpgradable).StableShuffle(PlayerRng.Rewards).Take(2)
        var upgradable = player.Deck.Cards.Where(card => card.IsUpgradable).ToList();
        if (upgradable.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var cards = MegaCrit.Sts2.Core.Extensions.ListExtensions
            .StableShuffle(upgradable, rng)
            .Take(2)
            .ToList();
        return Tips.Cards(cards, relic);
    }

    /// <summary>
    /// 发烫的蜡封匣：3 个房间内赢 2 场战斗，开匣时给 1 件**稀有遗物** + 80 金币；
    /// 超时则改为掉血 + 随机诅咒。
    /// 稀有遗物取的是遗物抓袋队首（ThingsHotWaxParcel 里 PullNextRelicFromFront(Rare)，不掷骰），
    /// 所以这里直接按稀有度把队首亮出来；超时惩罚是失败分支，不预测。
    /// </summary>
    private static IEnumerable<IHoverTip> HotWaxParcel(RelicModel relic)
    {
        var player = relic.Owner;
        if (player?.RunState == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare));
    }
}