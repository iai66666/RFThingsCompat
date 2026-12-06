using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 走 RandomForeseer 预测函数的批次：只做「把事件的随机语义翻译成随机数预测模组的现成调用」，
/// 不再自己写随机重放（算法见 RfPrediction）。
/// 一律只输出卡牌/药水/遗物提示，不产生文字。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterBridgeBatch()
    {
        Add<EventModel>("STS2_Things.Events.ThingsBronzeCauldron", BronzeCauldron);
        Add<EventModel>("STS2_Things.Events.ThingsOverstuffedBrood", OverstuffedBrood);
        Add<EventModel>("STS2_Things.Events.ThingsRelicWorkshop", RelicWorkshopCombined);
        Add<EventModel>("STS2_Things.Events.ThingsSiltWinch", SiltWinchCombined);
        Add<EventModel>("STS2_Things.Events.ThingsRobberyFakeMerchant", RobberyFakeMerchant);
        Add<EventModel>("STS2_Things.Events.ThingsReturnsCounter", ReturnsCounter);
        Add<EventModel>("STS2_Things.Events.ThingsScalesOfVanity", ScalesOfVanityCombined);
        Add<EventModel>("STS2_Things.Events.ThingsSilveredGallery", SilveredGalleryCombined);
        // ── 3.0 新增事件 ──
        Add<EventModel>("STS2_Things.Events.ThingsThreeLyingCrows", ThreeLyingCrows);
    }

    /// <summary>
    /// 退货柜台 ·「翻找退货篮」：3 张已升级且附魔的牌里选 1 张。
    /// 源码 ThingsReturnsCounter.cs:143-159 —— 这三张在事件开始（BeforeEventStarted）就掷好并存进私有字段 _candidates，
    /// 所以不需要重放随机数，直接把已经掷定的三张亮出来即可。
    /// </summary>
    private static IEnumerable<IHoverTip> ReturnsCounter(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "RUMMAGE")
        {
            return Enumerable.Empty<IHoverTip>();
        }
        if (Reflect.GetField(model, "_candidates") is not IEnumerable<CardModel> candidates)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Cards(candidates.ToList(), model);
    }

    /// <summary>
    /// 假商人 ·「硬抢赝品」：打赢后给 2 件「赝品」遗物。
    /// 源码 ThingsRobberyFakeMerchant.cs:139-165 → RollUnownedRelics(FakeRelicPool, 2, CreatePlayerEventRng(1075056667905))，
    /// 其中 CreatePlayerEventRng 用 runState.Rng.Seed / 楼层 / 座位号 / salt 做确定性混合，
    /// RollUnownedRelics 用 ListExtensions.UnstableShuffle 洗「未拥有的赝品池」。
    /// 这里直接调事件自己的 CreatePlayerEventRng + 游戏自己的 UnstableShuffle（同一套实现），不重写洗牌。
    /// </summary>
    private static IEnumerable<IHoverTip> RobberyFakeMerchant(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "BEGINFIGHT" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var type = model.GetType();
        if (Reflect.GetStatic(type, "FakeRelicPool") is not System.Collections.IEnumerable rawPool)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        if (Reflect.Call(model, "CreatePlayerEventRng", 1075056667905UL) is not MegaCrit.Sts2.Core.Random.Rng rng)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var owned = new HashSet<string>();
        foreach (var relic in model.Owner.Relics)
        {
            if (relic != null)
            {
                owned.Add(relic.Id.Entry);
            }
        }
        var pool = rawPool.Cast<RelicModel>()
            .Where(candidate => candidate != null && !owned.Contains(candidate.Id.Entry))
            .ToList();
        var shuffled = MegaCrit.Sts2.Core.Extensions.ListExtensions.UnstableShuffle(pool, rng);
        var picked = shuffled.Take(2).ToList();
        while (picked.Count < 2)
        {
            picked.Add(MegaCrit.Sts2.Core.Models.ModelDb.Relic<MegaCrit.Sts2.Core.Models.Relics.Circlet>());
        }
        return Tips.Relics(picked);
    }

    /// <summary>
    /// 遗物修补摊 ·「借铁砧敲牌」：把牌组里 1 张牌变成随机牌（ThingsRelicWorkshop.cs:267 CardCmd.TransformToRandom(card, this.Rng)），
    /// 语义等同原版「变化牌组中的一张牌」，直接交给随机数预测模组的去重变牌预测；
    /// 其余选项（换罕见遗物 = 遗物抓袋队首、出售 = 金币）沿用原批次结果。
    /// </summary>
    private static IEnumerable<IHoverTip> RelicWorkshopCombined(EventModel model, EventOption option)
    {
        if (OptionKey(option) == "REFORGE" && model.Owner != null)
        {
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            return Tips.Cards(RfPrediction.DistinctDeckTransformResults(model.Owner, rng), model);
        }
        return MiscRelicWorkshop(model, option);
    }

    /// <summary>
    /// 发烫的蜡封匣（事件本体）·「直接撬开」：给 1 瓶随机药水。
    /// 源码 ThingsHotWaxBox.cs:360 → PotionReward.Populate → PotionFactory.CreateRandomPotionOutOfCombat(player, PlayerRng.Rewards)，
    /// 这里用游戏自己的同一个工厂 + 克隆后的同一条随机流，属于「桥到游戏既有实现」而不是重写。
    /// </summary>
    private static IEnumerable<IHoverTip> HotWaxBox(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "PRY_OPEN" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var rng = RngTools.Clone(model.Owner.PlayerRng.Rewards);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var potion = MegaCrit.Sts2.Core.Factories.PotionFactory.CreateRandomPotionOutOfCombat(model.Owner, rng);
        return Tips.Potion(potion);
    }

    /// <summary>
    /// 拼接亭 ·「改装」：进入选牌阶段后，悬浮某张候选牌，给出它会变成的两张可能结果。
    /// 源码 ThingsSpliceBooth.cs:196-210：对选中的两张牌**按选择顺序**各取一次 NextItem(GetSameClassSameRarityPool(player, card))，
    /// 因此同一张牌放在第 1 位或第 2 位会拿到不同的随机值 —— 这里把两种位移都算出来，去重后逐张展示（有可升级就把升级预览一起给）。
    /// </summary>
    internal static IEnumerable<IHoverTip> PredictRewirePreview(EventModel model, CardModel card)
    {
        var player = model.Owner;
        if (player == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        if (Reflect.CallStatic(model.GetType(), "GetSameClassSameRarityPool", player, card) is not IEnumerable<CardModel> rawPool)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var pool = rawPool.Where(c => c != null).ToList();
        if (pool.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var results = new List<CardModel>();
        var first = RngTools.EventRng(model);
        var second = RngTools.EventRng(model);
        if (first == null || second == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var firstPick = first.NextItem(pool);
        if (firstPick != null)
        {
            results.Add(firstPick);
        }
        second.NextItem(pool); // 模拟第 1 张牌已经消耗过一次
        var secondPick = second.NextItem(pool);
        if (secondPick != null)
        {
            results.Add(secondPick);
        }

        return results
            .Where(c => c != null)
            .DistinctBy(c => c.Id.Entry)
            .Take(4)
            .Select(c => HoverTipFactory.FromCard(c, true))
            .ToList();
    }

    /// <summary>
    /// 淤泥绞盘台 ·「上油摇动绞盘」：从 3 张已升级的普通/罕见牌里选 1 张。
    /// 源码 ThingsSiltWinch.cs:124-140：CardCreationOptions.ForNonCombatWithDefaultOdds(角色池, 稀有度 2..3)
    /// + Flags(19) + WithRngOverride(事件 Rng)，随后对每张可升级牌升级。
    /// 卡池/旗标照抄源码，随机流交给 RandomForeseer 的卡牌奖励预测（见 RfPrediction.CardRewardWithEventRng）。
    /// 其余选项沿用原批次。
    /// </summary>
    private static IEnumerable<IHoverTip> SiltWinchCombined(EventModel model, EventOption option)
    {
        var isFirstHaul = OptionKey(option).StartsWith("HAUL_1", StringComparison.Ordinal)
            || (option.TextKey ?? string.Empty).Contains("HAUL_1", StringComparison.Ordinal);
        if (isFirstHaul && model.Owner != null)
        {
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var player = model.Owner;
            var options = MegaCrit.Sts2.Core.Runs.CardCreationOptions
                .ForNonCombatWithDefaultOdds(
                    new[] { player.Character.CardPool },
                    card => (int)card.Rarity - 2 <= 1)
                .WithFlags((MegaCrit.Sts2.Core.Runs.CardCreationFlags)19)
                .WithRngOverride(rng);
            var cards = RfPrediction.CardRewardWithEventRng(player, 3, rng, options);
            // 3.0 删掉了 AfterGenerated 里的逐张升级（ThingsSiltWinch.cs:190-200），所以这里也不再画升级版
            return cards.Select(card => HoverTipFactory.FromCard(card)).ToList();
        }
        // 3.0 只剩 HAUL_1 与 CUT_POUCH(纯金币)，深拉链已删除
        return Enumerable.Empty<IHoverTip>();
    }

    /// <summary>
    /// 三只说谎的乌鸦（3.0 新增）：三个碗里各装什么，在事件开始就由
    /// GeneratePuzzle(runState.Rng.Seed, salt) 生成并存进 _bowls（ThingsThreeLyingCrows.cs:120-135），
    /// 选项本身不显示。这里直接读字段：LIFT_GOLD→0、LIFT_SILVER→1、LIFT_COPPER→2。
    /// Relic 碗给稀有遗物（LiftBowlAsync: RelicFactory.PullNextRelicFromFront(Rare)），
    /// Gold 碗只给金币、Trap 碗会进伏击战，两者都没有可展示的模型，故不出提示。
    /// </summary>
    private static IEnumerable<IHoverTip> ThreeLyingCrows(EventModel model, EventOption option)
    {
        var index = OptionKey(option) switch
        {
            "LIFT_GOLD" => 0,
            "LIFT_SILVER" => 1,
            "LIFT_COPPER" => 2,
            _ => -1
        };
        if (index < 0 || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        if (Reflect.GetField(model, "_bowls") is not System.Array bowls || bowls.Length <= index)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return bowls.GetValue(index)?.ToString() == "Relic"
            ? Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare))
            : Enumerable.Empty<IHoverTip>();
    }

    /// <summary>
    /// 虚荣天平：在原有「钻过秤底」之外补两条纯遗物选项。
    /// EMPTY_PURSE（清空钱袋上秤）：ThingsScalesOfVanity.cs:86 + EmptyPurseAsync:115 —— 给 1 件稀有遗物。
    /// </summary>
    private static IEnumerable<IHoverTip> ScalesOfVanityCombined(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key == "EMPTY_PURSE" && model.Owner != null)
        {
            return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare));
        }
        if (key == "BLOOD_WEIGHT" && model.Owner != null)
        {
            // 源码 ThingsScalesOfVanity.cs:173-181：均匀稀有度、只要稀有(4)牌，给 3 张并各自升级。
            var player = model.Owner;
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var options = MegaCrit.Sts2.Core.Runs.CardCreationOptions
                .ForNonCombatWithUniformOdds(new[] { player.Character.CardPool }, card => (int)card.Rarity == 4)
                .WithFlags((MegaCrit.Sts2.Core.Runs.CardCreationFlags)1)
                .WithRngOverride(rng);
            var cards = RfPrediction.CardRewardWithEventRng(player, 3, rng, options);
            return cards.Select(card => HoverTipFactory.FromCard(card, true)).ToList();
        }
        return ScalesOfVanity(model, option);
    }

    /// <summary>
    /// 镀银试衣镜：在原有「抛光升级」之外补「典当」。
    /// PAWN：ThingsSilveredGallery.cs:104 —— 失去 1 张牌换 1 件稀有遗物（遗物抓袋队首）。
    /// </summary>
    private static IEnumerable<IHoverTip> SilveredGalleryCombined(EventModel model, EventOption option)
    {
        if (OptionKey(option) == "PAWN" && model.Owner != null)
        {
            return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare));
        }
        return SilveredGallery(model, option);
    }

    /// <summary>
    /// 铜鼎争宝 ·「一起平分」：每人 1 件普通遗物（来源 RelicReward(Common)）→ 遗物抓袋队首是确定的。
    /// 源码：ThingsBronzeCauldron.cs:152-154。
    /// </summary>
    private static IEnumerable<IHoverTip> BronzeCauldron(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "SHARE" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Common));
    }

    /// <summary>
    /// 过饱育婴室 ·「探到底掏出核心」：1 件随机稀有遗物（没有可拿的稀有遗物时改给金币）。
    /// 源码：ThingsOverstuffedBrood.cs:78（REACH_CORE / REACH_CORE_GOLD 两个 key）。
    /// </summary>
    private static IEnumerable<IHoverTip> OverstuffedBrood(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key != "REACH_CORE" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare));
    }

    /// <summary>
    /// 影子寄存处 ·「改一件新衣」：支付45金币把 1 张牌变成随机牌 —— 语义等同原版「变化牌组中的一张牌」，
    /// 直接交给随机数预测模组的 PredictDistinctDeckTransformResults，连候选去重都由它负责。
    /// 源码：ThingsShadowCloakroom.cs:174（CreateRandomCardForTransform(val2, false, this.Rng)）。
    /// </summary>
    private static IEnumerable<IHoverTip> ShadowCloakroom(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "SWAP_COAT" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Cards(RfPrediction.DistinctDeckTransformResults(model.Owner, rng), model);
    }
}