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
/// 实机测出来的缺口修复批次。全部只输出卡牌/药水/遗物提示。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterReportedGaps()
    {
        Add<EventModel>("STS2_Things.Events.ThingsHotWaxBox", HotWaxBoxCombined);
        Add<EventModel>("STS2_Things.Events.ThingsGrudgeVendingMachine", GrudgeVendingCombined);
        Add<EventModel>("STS2_Things.Events.ThingsCrackedBrazier", CrackedBrazier);
        Add<EventModel>("STS2_Things.Events.ThingsSpliceBooth", SpliceBoothCombined);
        Add<EventModel>("STS2_Things.Events.ThingsWallCrackLedger", WallCrackLedgerCombined);
        Add<EventModel>("STS2_Things.Events.ThingsShadowCloakroom", ShadowCloakroomCombined);
    }

    // ───────────────── 裂纹琉璃火盆 ─────────────────

    /// <summary>
    /// 「烧掉废牌换炭火」：移除 1 张牌给 1 张附魔消散的灼伤；若移除的是稀有牌，额外给 1 件随机普通遗物。
    /// 源码 ThingsCrackedBrazier.cs:211-218（wasRare && HasGrabBagRelic → ObtainGrabBagRelic(Common)）。
    /// 稀有与否由玩家选牌决定，这里把「可能的普通遗物」先亮出来。
    /// </summary>
    private static IEnumerable<IHoverTip> CrackedBrazier(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "BURN_CARD" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Common));
    }

    // ───────────────── 发烫的蜡封匣（事件） ─────────────────

    /// <summary>
    /// 「接下急件」：3 房内赢 2 战 → 开匣得 80 金 + 1 件随机稀有遗物；超时 → 掉血 + 1 张随机诅咒。
    /// 两种结果都给出：稀有遗物（抓袋队首）+ 随机诅咒（PredictCurses，玩家奖励流）。
    /// 源码 ThingsHotWaxBox.cs:300/317-330、ThingsHotWaxParcel.cs。
    /// </summary>
    private static IEnumerable<IHoverTip> HotWaxBoxCombined(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key == "ACCEPT_URGENT" && model.Owner != null)
        {
            var tips = new List<IHoverTip>();
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare)));
            tips.AddRange(Tips.Cards(RfPrediction.Curses(model.Owner, 1), model));
            return tips;
        }
        return HotWaxBox(model, option);
    }

    // ───────────────── 记仇的贩卖机 ─────────────────

    /// <summary>
    /// 记仇的贩卖机三连踹（源码 ThingsGrudgeVendingMachine.cs:239-293）：
    /// - 第一脚（KICK_ONCE）得 40 金；
    /// - 第二脚（KICK_1 页的 KICK_TWICE_POTION / KICK_TWICE_DEBT）：随机没收一瓶药水，没药水就塞 Debt；然后给普通遗物；
    /// - 第三脚（KICK_2 页的 KICK_THRICE）：扣金币 + 塞 Shame + 给稀有遗物。
    /// 这里把「这一脚」和「后面还没踹的那几脚」按顺序都列出来。
    /// </summary>
    private static IEnumerable<IHoverTip> GrudgeVendingCombined(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        var player = model.Owner;
        if (player == null)
        {
            return MiscGrudgeVendingMachine(model, option);
        }

        var tips = new List<IHoverTip>();

        if (key == "KICK_ONCE")
        {
            // 第二脚：有药水就随机没收一瓶，否则塞 Debt
            var rng = RngTools.EventRng(model);
            var potions = player.Potions.ToList();
            if (potions.Count > 0)
            {
                var taken = rng?.NextItem<PotionModel>(potions);
                if (taken != null)
                {
                    tips.AddRange(Tips.Potion(taken));
                }
            }
            else
            {
                tips.AddRange(Tips.Card(MegaCrit.Sts2.Core.Models.ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.Debt>(), model));
            }
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Common)));
            // 最后一脚（第三脚）：Shame + 稀有遗物
            tips.AddRange(Tips.Card(MegaCrit.Sts2.Core.Models.ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.Shame>(), model));
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare)));
            return tips;
        }
        else if (key == "KICK_TWICE_POTION" || key == "KICK_TWICE_DEBT")
        {
            // 这一页的选项自己只显示「当前会加入的诅咒」，不显示遗物，
            // 所以要补：这脚的普通遗物 + 下一脚（最后一脚）的稀有遗物 + 下一脚的 Shame。
            if (key == "KICK_TWICE_POTION")
            {
                var rng = RngTools.EventRng(model);
                var potions = player.Potions.ToList();
                var taken = potions.Count == 0 ? null : rng?.NextItem<PotionModel>(potions);
                if (taken != null)
                {
                    tips.AddRange(Tips.Potion(taken));
                }
            }
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Common)));
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare)));
            tips.AddRange(Tips.Card(MegaCrit.Sts2.Core.Models.ModelDb.Card<MegaCrit.Sts2.Core.Models.Cards.Shame>(), model));
            return tips;
        }
        else if (key == "KICK_THRICE")
        {
            // 选项自己已经显示 Shame，这里只补稀有遗物。
            return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare));
        }

        return MiscGrudgeVendingMachine(model, option);
    }

    // ───────────────── 拼接亭（过载接线亭） ─────────────────

    /// <summary>
    /// 「混接两张牌」：选 2 张牌，每张各自变成「同职业同稀有度」的随机牌并升级。
    /// 选项阶段没有确定目标，所以把所有可改装候选各自的结果算出来（去重）——和盲蟹「改写」一致的做法。
    /// 源码 ThingsSpliceBooth.cs:196-210。
    /// </summary>
    private static IEnumerable<IHoverTip> SpliceBoothCombined(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "REWIRE" || model.Owner == null)
        {
            return SpliceBooth(model, option);
        }
        var player = model.Owner;
        var results = new List<CardModel>();
        foreach (var card in Piles.Deck(player))
        {
            if (card == null)
            {
                continue;
            }
            if (Reflect.CallStatic(model.GetType(), "CanRewire", player, card) is not bool can || !can)
            {
                continue;
            }
            if (Reflect.CallStatic(model.GetType(), "GetSameClassSameRarityPool", player, card) is not IEnumerable<CardModel> raw)
            {
                continue;
            }
            var pool = raw.Where(c => c != null).ToList();
            if (pool.Count == 0)
            {
                continue;
            }
            var rng = RngTools.EventRng(model);
            var target = rng?.NextItem(pool);
            if (target != null)
            {
                results.Add(target);
            }
        }
        var distinct = results.DistinctBy(c => c.Id.Entry).ToList();
        return distinct.Select(card => HoverTipFactory.FromCard(card, true)).ToList();
    }

    // ───────────────── 墙缝账房 ─────────────────

    /// <summary>
    /// - 「签收横财」SIGN_LOAN：220 金 + 1 件随机遗物（稀有度用事件 Rng 掷一次 RollRarity）+ Debt，见 :139。
    /// - 「典当铲子」PAWN_RELIC：给 1 件普通遗物；它由 EnsurePawnRelicRolled 懒掷，所以优先读字段，没掷就按普通遗物抓袋队首给。
    /// 源码 ThingsWallCrackLedger.cs:83-95、115-119、139。
    /// </summary>
    private static IEnumerable<IHoverTip> WallCrackLedgerCombined(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        var player = model.Owner;
        if (player == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (key == "SIGN_LOAN")
        {
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rarity = RelicFactory.RollRarity(rng);
            return Tips.Relics(RfPrediction.RelicRewards(player, rarity));
        }

        if (key == "PAWN_RELIC")
        {
            // 注意：_pawnRelic 是「被典当掉的那件」（左侧提示已经由选项自带），
            // 这里要预测的是「会获得的那件」——源码给的是普通遗物。
            return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Common));
        }

        return Enumerable.Empty<IHoverTip>();
    }

    // ───────────────── 影子寄存处 ─────────────────

    /// <summary>
    /// 「拿走旧风衣」：1 张随机**无色**牌（ThingsShadowCloakroom.cs:189-190，
    /// CardCreationOptions.ForNonCombatWithDefaultOdds(无色池).WithFlags(18).WithRngOverride(事件 Rng)）。
    /// 交给随机数预测模组的卡牌奖励预测，随机流替换成事件 Rng。
    /// </summary>
    private static IEnumerable<IHoverTip> ShadowCloakroomCombined(EventModel model, EventOption option)
    {
        if (OptionKey(option) == "CLAIM_LOST" && model.Owner != null)
        {
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var player = model.Owner;
            var options = CardCreationOptions
                .ForNonCombatWithDefaultOdds(new[] { ModelDb.CardPool<MegaCrit.Sts2.Core.Models.CardPools.ColorlessCardPool>() }, null)
                .WithFlags((CardCreationFlags)18)
                .WithRngOverride(rng);
            return Tips.Cards(RfPrediction.CardRewardWithEventRng(player, 1, rng, options), model);
        }
        return ShadowCloakroom(model, option);
    }
}