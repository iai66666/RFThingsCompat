using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 三个小游戏的「局外预测」：只列这些选项结算时**真正会产出**的奖励本体。
///
/// 依据各自 BuildRewards（结算时组装）：
/// - 暗渠货栅 ThingBilgeMines.cs:307-344：普通遗物 ×1、药水 ×1、卡牌三选一（角色池 3 张）
/// - 蚌口夹珍 ThingsClamClaw.cs:299-349：稀有遗物/普通遗物、药水 ×2、卡牌三选一
/// - 古林落籽盘 ThingsForestPlinko.cs:321-368：稀有遗物/普通遗物、药水 ×3、卡牌三选一
/// 遗物取遗物抓袋队首（确定性），药水取 PotionReward 的奖励流，卡牌三选一走随机数预测模组的卡牌奖励预测。
/// 盘面布局由玩家操作决定，属于局内的事，这里不猜。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterMinigameOptionPreviews()
    {
        Add<EventModel>("STS2_Things.Events.ThingsBilgeMines", BilgeMinesOptions);
        Add<EventModel>("STS2_Things.Events.ThingsClamClaw", ClamClawOptions);
        Add<EventModel>("STS2_Things.Events.ThingsForestPlinko", ForestPlinkoOptions);
    }

    /// <summary>暗渠货栅：搜寻格栅 / 粗根长钩 —— 只出普通遗物 + 1 瓶药水 + 卡牌三选一。</summary>
    private static IEnumerable<IHoverTip> BilgeMinesOptions(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key != "SWEEP" && key != "SWEEP_PAID")
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return RewardBodies(model.Owner, includeRareRelic: false, potionCount: 1, cardPicks: 1);
    }

    /// <summary>蚌口夹珍：抓 2/4/6 次 —— 稀有或普通遗物 + 2 瓶药水 + 卡牌三选一。</summary>
    private static IEnumerable<IHoverTip> ClamClawOptions(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key != "GRAB_1" && key != "GRAB_2" && key != "GRAB_3")
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return RewardBodies(model.Owner, includeRareRelic: true, potionCount: 2, cardPicks: 1);
    }

    /// <summary>古林落籽盘：凝成 1/2/3 颗籽 —— 稀有或普通遗物 + 至多 3 瓶药水 + 卡牌三选一。</summary>
    private static IEnumerable<IHoverTip> ForestPlinkoOptions(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key != "DROP_1" && key != "DROP_2" && key != "DROP_3")
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return RewardBodies(model.Owner, includeRareRelic: true, potionCount: 3, cardPicks: 1);
    }

    private static IEnumerable<IHoverTip> RewardBodies(
        MegaCrit.Sts2.Core.Entities.Players.Player? player,
        bool includeRareRelic,
        int potionCount,
        int cardPicks)
    {
        if (player == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var tips = new List<IHoverTip>();
        if (includeRareRelic)
        {
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare)));
        }
        tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Common)));

        var potionRng = RngTools.Clone(player.PlayerRng.Rewards);
        if (potionRng != null)
        {
            for (var i = 0; i < potionCount; i++)
            {
                var potion = PotionFactory.CreateRandomPotionOutOfCombat(player, potionRng);
                if (potion == null)
                {
                    break;
                }
                tips.AddRange(Tips.Potion(potion));
            }
        }

        if (cardPicks > 0)
        {
            // 奖励里的 CardReward 用的是玩家奖励流，这里换成同一条流的克隆交给随机数预测模组算三选一
            var options = CardCreationOptions
                .ForNonCombatWithDefaultOdds(new[] { player.Character.CardPool }, null);
            for (var i = 0; i < cardPicks; i++)
            {
                var rng = RngTools.Clone(player.PlayerRng.Rewards);
                if (rng == null)
                {
                    break;
                }
                tips.AddRange(Tips.Cards(RfPrediction.CardRewardWithEventRng(player, 3, rng, options), null));
            }
        }
        return tips;
    }
}
