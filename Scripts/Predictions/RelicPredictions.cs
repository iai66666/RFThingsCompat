using System.Collections.Generic;
using System.Linq;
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
        var cards = RfPrediction.UpgradeByStableShuffle(player, 2, card => card.IsUpgradable, rng);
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