using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models.CardPools;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 尖塔琐事 3.0 新增事件的预测器。每个方法都对着 3.0 反编译源码写，
/// 并在注释里标出源码位置与「随机数何时消耗」，避免顺序错位。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterThings3Events()
    {
        Add<EventModel>("STS2_Things.Events.ThingsCoalTender", CoalTender);
        Add<EventModel>("STS2_Things.Events.ThingsAstrolabeFork", AstrolabeFork);
        Add<EventModel>("STS2_Things.Events.ThingsFadedMilestone", FadedMilestone);
        Add<EventModel>("STS2_Things.Events.ThingsBackwardClock", BackwardClock);
        Add<EventModel>("STS2_Things.Events.ThingsOpenSeaWindow", OpenSeaWindow);
        Add<EventModel>("STS2_Things.Events.ThingsRotatingBindery", RotatingBindery);
        Add<EventModel>("STS2_Things.Events.ThingsBitterQuarrel", BitterQuarrel);
        Add<EventModel>("STS2_Things.Events.ThingsLingeringAlembic", LingeringAlembic);
        Add<EventModel>("STS2_Things.Events.ThingsWeightlessScale", WeightlessScale);
        Add<EventModel>("STS2_Things.Events.ThingsAbruptDeck", AbruptDeck);
        Add<EventModel>("STS2_Things.Events.ThingsHalfStarryNight", HalfStarryNight);
        Add<EventModel>("STS2_Things.Events.ThingsSilentBanquet", SilentBanquet);
        Add<EventModel>("STS2_Things.Events.ThingsCrackedArmillary", CrackedArmillary);
        Add<EventModel>("STS2_Things.Events.ThingsMisfiledCatalog", MisfiledCatalog);
        Add<EventModel>("STS2_Things.Events.ThingsDawnDuskLine", DawnDuskLine);
        Add<EventModel>("STS2_Things.Events.ThingsSunkenPostbox", SunkenPostbox);
        Add<EventModel>("STS2_Things.Events.ThingsLuggageRack", LuggageRack);
        Add<EventModel>("STS2_Things.Events.ThingsBountyPoster", BountyPoster);
        Add<EventModel>("STS2_Things.Events.ThingsStarBlank", StarBlank);
        Add<EventModel>("STS2_Things.Events.ThingsDraftyWindow", DraftyWindow);
        Add<EventModel>("STS2_Things.Events.ThingsMoonphaseWell", MoonphaseWell);
        Add<EventModel>("STS2_Things.Events.ThingsGildedScarabEvent", GildedScarab);
        Add<EventModel>("STS2_Things.Events.ThingsTidalSmugglerTunnel", TidalSmugglerTunnel);
    }

    /// <summary>
    /// 走私暗道（ThingsTidalSmugglerTunnel 3.0）·「炸塌岔口」SealForCacheAsync:150-230：
    /// 先做地图拓扑处理（保留一条支路），然后
    /// RelicFactory.PullNextRelicFromFront(player, Common) 给 1 件**普通**遗物（空袋退化成金币）。
    /// 遗物是抓袋队首、不掷骰 → 直接亮出本体；地图那部分没有模型可展示，不预测。
    /// 「撬开闸门」只改地图、不掷骰；「顺走金币」纯金币。
    /// </summary>
    private static IEnumerable<IHoverTip> TidalSmugglerTunnel(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "SEAL_FOR_CACHE" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Common));
    }

    /// <summary>
    /// 黄金甲虫（ThingsGildedScarabEvent 3.0）·「截击」AMBUSH_SCARAB：
    /// 战斗结算按伤害分档（EvaluateTier：击杀或 ≥120×人数 为 3 档，≥50×人数 为 2 档），
    ///   3 档：120 金币 + 稀有遗物（抓袋队首；空袋退化成 150 金币）
    ///   2 档：100 金币 + 随机药水（CreateRandomPotionOutOfCombat(player, base.Rng)；没槽位退化成 40 金币）
    ///   1 档：45 金币
    /// 档位取决于战斗表现，但**奖品本体是确定的**，于是把「稀有遗物」和「随机药水」都亮出来。
    /// 「清扫金粉」只给 50 金币，不预测。
    /// </summary>
    private static IEnumerable<IHoverTip> GildedScarab(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "AMBUSH_SCARAB" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var player = model.Owner;
            var tips = new List<IHoverTip>();
            tips.AddRange(Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare)));
            var rng = RngTools.EventRng(model);
            if (rng != null)
            {
                var potion = PotionFactory.CreateRandomPotionOutOfCombat(player, rng);
                if (potion != null)
                {
                    tips.AddRange(Tips.Potion(potion));
                }
            }
            return tips;
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 月相石井（ThingsMoonphaseWell 3.0）·「搅碎水中月」ShatterReflectionAsync:180-230：
    /// 玩家从牌库挑 1~2 张逐张 CardCmd.TransformToRandom(item, base.Rng)，变出来的牌可升级就升级。
    /// 候选优先「基础且可变换」的牌（最多 2 张），没有基础牌时改为任意可变换牌（只 1 张）。
    /// 选牌由玩家决定，所以对每张候选用同一初始流克隆，给出「作为第一张被搅碎时」的结果。
    /// </summary>
    private static IEnumerable<IHoverTip> MoonphaseWell(EventModel model, EventOption option)
    {
        try
        {
            var key = OptionKey(option);
            if (key != "SHATTER_REFLECTION" && key != "SHATTER_REFLECTION_ANY")
            {
                return Enumerable.Empty<IHoverTip>();
            }
            if (model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            // 有基础可变换牌时最多变 2 张，否则 1 张：依次给出每张的结果（随机数逐张不同）
            return Tips.Cards(TransformSequence.Results(model, model.GetType().FullName ?? string.Empty), model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 漏风的拱窗（ThingsDraftyWindow 3.0）·「借霜封存」SealInFrostAsync:120-150：
    /// 给 1 张牌附 Permafrost(2)，然后如果遗物抓袋里还有**罕见**遗物，
    /// 就 ThingsEventHelpers.ObtainGrabBagRelicAsync(player, Uncommon) 给 1 件；
    /// 没有罕见遗物时选项会变成 SEAL_IN_FROST_GOLD（改给 120 金币）。
    /// 遗物是抓袋队首，直接亮出本体；附魔目标由玩家选，选项已带附魔提示。
    /// </summary>
    private static IEnumerable<IHoverTip> DraftyWindow(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "SEAL_IN_FROST" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Uncommon));
    }

    /// <summary>
    /// 未冷的星坯（ThingsStarBlank 3.0）·「趁热敲碎」ShatterScrap:60-105：
    /// 随机流取 <c>base.Rng ?? player.PlayerRng.Rewards</c>，然后
    ///   1) 从「可升级的攻击牌」里 NextInt 一张
    ///   2) 从「可升级的技能牌」里 NextInt 一张
    ///   两张一起升级；若既没有攻击也没有技能，则从全部可升级牌里连抽 2 张（抽到就移除）。
    /// 一张都不可升级时选项会变成 SHATTER_SCRAP_GOLD（只给金币），那种情况不出提示。
    /// </summary>
    private static IEnumerable<IHoverTip> StarBlank(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "SHATTER_SCRAP" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var player = model.Owner;
            var upgradable = player.Deck.Cards.Where(card => card.IsUpgradable).ToList();
            if (upgradable.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model) ?? RngTools.Clone(player.PlayerRng.Rewards);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = new List<CardModel>();
            var attacks = upgradable.Where(card => card.Type == CardType.Attack).ToList();
            var skills = upgradable.Where(card => card.Type == CardType.Skill).ToList();
            if (attacks.Count > 0 || skills.Count > 0)
            {
                if (attacks.Count > 0)
                {
                    picked.Add(attacks[rng.NextInt(attacks.Count)]);
                }
                if (skills.Count > 0)
                {
                    picked.Add(skills[rng.NextInt(skills.Count)]);
                }
            }
            else
            {
                var pool = new List<CardModel>(upgradable);
                var count = Math.Min(2, pool.Count);
                for (var i = 0; i < count; i++)
                {
                    var index = rng.NextInt(pool.Count);
                    picked.Add(pool[index]);
                    pool.RemoveAt(index);
                }
            }
            return picked.Select(card => HoverTipFactory.FromCard(card, true)).ToList();
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 悬赏通缉令（ThingsBountyPoster 3.0）·「撕下通缉令」：
    /// 给一张任务牌 ThingsBountyNotice，牌上标记一处前进精英；在那里获胜后按
    /// RelicFactory.PullNextRelicFromFront(player, Rare) 给 1 件稀有遗物。
    /// 遗物取抓袋队首（不掷骰），直接在选项上亮出本体。
    /// 「顺走定金」只给 45 金币，不预测。
    /// </summary>
    private static IEnumerable<IHoverTip> BountyPoster(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "TEAR_POSTER" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare));
    }

    /// <summary>
    /// 裂开的浑天仪（ThingsCrackedArmillary 3.0）：「拨向长夜」给开局就掷好的 _nightfallPotion
    /// （ThingsCrackedArmillary.cs:68-70）。拿不了药水时选项变成 NIGHTFALL_GOLD（改给金币），不出提示。
    /// </summary>
    private static IEnumerable<IHoverTip> CrackedArmillary(EventModel model, EventOption option)
    {
        try
        {
            switch (OptionKey(option))
            {
                case "NIGHTFALL":
                    // BeforeEventStarted:68-70 就把药水掷好，选项只是发下来
                    return Reflect.GetField(model, "_nightfallPotion") is PotionModel potion
                        ? Tips.Potion(potion)
                        : Enumerable.Empty<IHoverTip>();
                case "DAYLIGHT":
                {
                    // TurnDaylightAsync:120-140：治疗 30% 最大生命后升级一张随机牌，
                    // 候选优先「攻击类可升级牌」，没有才用「全部可升级牌」，一次 Rng.NextItem。
                    var player = model.Owner;
                    if (player == null)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var attacks = player.Deck.Cards
                        .Where(card => card.Type == CardType.Attack && card.IsUpgradable).ToList();
                    var pool = attacks.Count > 0
                        ? attacks
                        : player.Deck.Cards.Where(card => card.IsUpgradable).ToList();
                    if (pool.Count == 0)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var rng = RngTools.EventRng(model) ?? RngTools.Clone(player.PlayerRng.Rewards);
                    if (rng == null)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var picked = rng.NextItem<CardModel>(pool);
                    return picked == null
                        ? Enumerable.Empty<IHoverTip>()
                        : new[] { HoverTipFactory.FromCard(picked, true) };
                }
                default:
                    return Enumerable.Empty<IHoverTip>();
            }
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 错页编目台（ThingsMisfiledCatalog 3.0）·「硬闯禁书架」RaidShelfAsync：
    /// 战后给 1 件**稀有遗物**（RelicFactory.PullNextRelicFromFront(Rare)），选项本身不显示 → 读抓袋队首。
    /// 「按条签借」只加债务牌（选项自带提示），不预测。
    /// </summary>
    private static IEnumerable<IHoverTip> MisfiledCatalog(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "RAID_SHELF" || model.Owner == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        return Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Rare));
    }

    /// <summary>
    /// 晨昏分界线（ThingsDawnDuskLine 3.0）·「踩在交界线上」WalkThresholdAsync:150-185：
    /// 从「可升级的攻击牌」和「可升级的技能牌」里各 Rng.NextItem 一张并升级。
    /// 另两个选项给的是固定遗物（SolarMark / LunarMark），选项自带提示，不需预测。
    /// </summary>
    private static IEnumerable<IHoverTip> DawnDuskLine(EventModel model, EventOption option)
    {
        try
        {
            var key = OptionKey(option);
            if ((key != "WALK_THRESHOLD" && key != "WALK_THRESHOLD_HEAL") || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var tips = new List<IHoverTip>();
            var attacks = model.Owner.Deck.Cards
                .Where(card => card.IsUpgradable && card.Type == CardType.Attack).ToList();
            var skills = model.Owner.Deck.Cards
                .Where(card => card.IsUpgradable && card.Type == CardType.Skill).ToList();
            var picked = new List<CardModel>();
            if (attacks.Count > 0)
            {
                var attack = rng.NextItem<CardModel>(attacks);
                if (attack != null)
                {
                    picked.Add(attack);
                }
            }
            if (skills.Count > 0)
            {
                var skill = rng.NextItem<CardModel>(skills);
                if (skill != null)
                {
                    picked.Add(skill);
                }
            }
            foreach (var card in picked)
            {
                tips.Add(HoverTipFactory.FromCard(card, true));
            }
            return tips;
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 漂流邮筒（ThingsSunkenPostbox 3.0）·「拿走皮包」TakeSatchelAsync:180-205：
    /// +50 金币后再 CreateRandomPotionOutOfCombat(player, base.Rng) 给 1 瓶随机药水。
    /// 「换一只瓶」的卡由 _soloBottleCard 承载，选项自带提示，不再重复。
    /// </summary>
    private static IEnumerable<IHoverTip> SunkenPostbox(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "TAKE_SATCHEL" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var potion = PotionFactory.CreateRandomPotionOutOfCombat(model.Owner, rng);
            return potion == null ? Enumerable.Empty<IHoverTip>() : Tips.Potion(potion);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 失物招领行李架（ThingsLuggageRack 3.0）：
    /// 「拆开麻绳包裹」/「翻大衣口袋」在没有 40 金币时改用**降级一张已升级牌**付费
    /// （OpenParcelAsync:120-140：base.Rng.NextItem(已升级牌) 然后 CardCmd.Downgrade）。
    /// 玩家从格子里挑牌不消耗随机数，所以这里给出的就是要被降级的那张。
    /// 带 _GOLD 后缀的变体是花金币，不掷骰；SWAP_SUITCASE 的遗物已由选项提示显示。
    /// </summary>
    private static IEnumerable<IHoverTip> LuggageRack(EventModel model, EventOption option)
    {
        try
        {
            var key = OptionKey(option);
            if ((key != "OPEN_PARCEL" && key != "CHECK_COAT") || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var upgraded = model.Owner.Deck.Cards.Where(card => card.IsUpgraded).ToList();
            if (upgraded.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = rng.NextItem<CardModel>(upgraded);
            return picked == null ? Enumerable.Empty<IHoverTip>() : Tips.Card(picked, model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 突兀的牌堆（ThingsAbruptDeck 3.0）·「翻找散牌」TwoRewardsAsync:60-80：
    /// 连续生成 2 个普通卡牌奖励（各 3 张，角色卡池，走玩家奖励流）。
    /// 「抽走顶牌」给出的是**全部已解锁稀有权牌**的网格，屏幕里每张都能看到，不需要预测。
    /// 两次奖励共用同一条奖励流，所以对同一个克隆流连续调用两次即可得到 6 张。
    /// </summary>
    private static IEnumerable<IHoverTip> AbruptDeck(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "TWO_REWARDS" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var player = model.Owner;
            var rng = RngTools.Clone(player.PlayerRng.Rewards);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var options = MegaCrit.Sts2.Core.Runs.CardCreationOptions
                .ForNonCombatWithDefaultOdds(new[] { player.Character.CardPool });
            var tips = new List<IHoverTip>();
            for (var i = 0; i < 2; i++)
            {
                tips.AddRange(Tips.Cards(RfPrediction.CardRewardWithEventRng(player, 3, rng, options), model));
            }
            return tips;
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 半幅星夜（ThingsHalfStarryNight 3.0）：
    /// - 「带走空画布」TakeCanvasAsync:150-170：无色卡池的 3 选 1 卡牌奖励（玩家奖励流）→ 直接预测 3 张。
    /// - 「刮开重画」ScrapeRepaintAsync:120-148：玩家选 1~N 张可变换牌逐张 TransformToRandom(base.Rng)，
    ///   与海风敞窗同一套语义，对每张候选用同一初始流克隆给出「作为第一张被重画时」的结果。
    /// - 「厚涂改稿」是给 WetOilPaint 遗物（确定性），无需预测。
    /// </summary>
    private static IEnumerable<IHoverTip> HalfStarryNight(EventModel model, EventOption option)
    {
        try
        {
            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            switch (OptionKey(option))
            {
                case "TAKE_CANVAS":
                {
                    var rng = RngTools.Clone(player.PlayerRng.Rewards);
                    if (rng == null)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var options = MegaCrit.Sts2.Core.Runs.CardCreationOptions
                        .ForNonCombatWithDefaultOdds(new[] { ModelDb.CardPool<ColorlessCardPool>() });
                    return Tips.Cards(RfPrediction.CardRewardWithEventRng(player, 3, rng, options), model);
                }
                case "OVERPAINT":
                {
                    // OverpaintAsync:100-135：移除一张牌后，用「角色卡池 + 均匀概率 + 只留罕见/稀有」生成 3 张
                    // （CardFactory.CreateForReward，未指定 WithRngOverride → 走玩家奖励流），并且每张可升级的都被升级。
                    var rng = RngTools.Clone(player.PlayerRng.Rewards);
                    if (rng == null)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var options = MegaCrit.Sts2.Core.Runs.CardCreationOptions
                        .ForNonCombatWithUniformOdds(new[] { player.Character.CardPool },
                            card => (int)card.Rarity - 3 <= 1)
                        .WithFlags((MegaCrit.Sts2.Core.Runs.CardCreationFlags)1);
                    var cards = RfPrediction.CardRewardWithEventRng(player, 3, rng, options);
                    return cards.Select(card => HoverTipFactory.FromCard(card, true)).ToList();
                }
                case "SCRAPE_REPAINT":
                {
                    // 最多变 2 张：给出「第 1 张、第 2 张」各自的结果（同一克隆流连续推进，两张随机数不同）
                    return Tips.Cards(TransformSequence.Results(model, model.GetType().FullName ?? string.Empty), model);
                }
                default:
                    return Enumerable.Empty<IHoverTip>();
            }
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 沉默宴桌（ThingsSilentBanquet 3.0）·囚徒困境：
    /// 全员合作（num==0）给**罕见遗物** + 60 金币；只有自己背叛（num==1 且选择背叛）给**稀有遗物** + 150 金币；
    /// 其余冲突分支只给金币/诅咒。单人局结果完全确定，所以直接按遗物抓袋队首给出本体。
    /// 多人局里别人选什么未知，这里不猜（返回空）。
    /// </summary>
    private static IEnumerable<IHoverTip> SilentBanquet(EventModel model, EventOption option)
    {
        try
        {
            var player = model.Owner;
            if (player == null || player.RunState.Players.Count > 1)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            switch (OptionKey(option))
            {
                case "COOPERATE":
                    return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Uncommon));
                case "BETRAY":
                    return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare));
                default:
                    return Enumerable.Empty<IHoverTip>();
            }
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 余香蒸馏器（ThingsLingeringAlembic 3.0）·「拿走药瓶」CollectPotionAsync:150-180：
    /// PotionFactory.CreateRandomPotionOutOfCombat(player, base.Rng)，没有药水槽时改成药水奖励。
    /// 蒸馏目标在开局就掷好（EnsureTargetRolled），此处是它之后的下一骰，克隆流直接重放即可。
    /// </summary>
    private static IEnumerable<IHoverTip> LingeringAlembic(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "COLLECT_POTION" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var potion = PotionFactory.CreateRandomPotionOutOfCombat(model.Owner, rng);
            return potion == null ? Enumerable.Empty<IHoverTip>() : Tips.Potion(potion);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 失重石秤（ThingsWeightlessScale 3.0）·「托起右盘」LightPanAsync:145-175：
    /// 先把「可附 Swift 且当前费用 ≥1」的牌洗一遍，再把其余可附的牌洗一遍，拼起来取 2 张附 Swift(2)。
    /// 两次 UnstableShuffle 都用事件随机流，克隆后按同样顺序重放即可。
    /// 「压沉左盘」是升级全部重型可升级牌（确定性）+ 塞一张 Folly，不需要预测。
    /// </summary>
    private static IEnumerable<IHoverTip> WeightlessScale(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "LIGHT_PAN" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var eventType = model.GetType();
            var candidates = model.Owner.Deck.Cards
                .Where(card => Reflect.CallStatic(eventType, "CanEnchantSwift", card) is true)
                .ToList();
            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var paid = candidates
                .Where(card => !card.EnergyCost.CostsX && card.EnergyCost.GetWithModifiers(CostModifiers.None) >= 1)
                .ToList();
            var rest = candidates.Except(paid).ToList();
            MegaCrit.Sts2.Core.Extensions.ListExtensions.UnstableShuffle(paid, rng);
            MegaCrit.Sts2.Core.Extensions.ListExtensions.UnstableShuffle(rest, rng);
            var picked = paid.Concat(rest).Take(2).ToList();
            return Tips.Cards(picked, model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 旋转装订台（ThingsRotatingBindery 3.0）·「启封断纸铡刀」UseGuillotineAsync:196-222：
    /// 移除的牌**是诅咒**时，额外 GainGold(40) 并从「可升级牌」里 Rng.NextItem 一张升级。
    /// 诅咒不可升级，所以移除诅咒不会改动这个候选列表 → 这里给出的就是「选诅咒之后会被升级的那张」。
    /// 「排印定制典籍」走的是 FolioStamp 道具，随机部分由卡牌自身承载，此处不出提示。
    /// </summary>
    private static IEnumerable<IHoverTip> RotatingBindery(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "GUILLOTINE" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var upgradable = model.Owner.Deck.Cards.Where(card => card.IsUpgradable).ToList();
            if (upgradable.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = rng.NextItem<CardModel>(upgradable);
            return picked == null
                ? Enumerable.Empty<IHoverTip>()
                : new[] { HoverTipFactory.FromCard(picked, true) };
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 鹬蚌相争（ThingsBitterQuarrel 3.0）·「摸包溜走」LootAndSlipAsync:339-380：
    /// 先给金币，再 RollTwigSnap 判定是否被树枝绊住进伏击。判定是**独立派生子种子**：
    ///   new Rng(runState.Rng.Seed, $"bitter_quarrel_slip_{actIndex}_{totalFloor}_{row}_{col}").NextInt(100) &lt; 30
    /// 与事件随机流无关，所以可以直接按同一公式重算，用一条文字提示说明结果。
    /// </summary>
    private static IEnumerable<IHoverTip> BitterQuarrel(EventModel model, EventOption option)
    {
        try
        {
            var optionKey = OptionKey(option);
            // 「坐山观虎斗」WaitForVictorAsync：金币 + RelicFactory.PullNextRelicFromFront(Uncommon)（队首，不掷骰）
            if (optionKey == "WAIT_VICTOR")
            {
                return model.Owner == null
                    ? Enumerable.Empty<IHoverTip>()
                    : Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Uncommon));
            }
            // 「趁伤突袭」BackUnderdogAsync：金币 + CreateRandomPotionOutOfCombat(player, base.Rng)
            if (optionKey == "BACK_UNDERDOG")
            {
                var owner = model.Owner;
                var potionRng = RngTools.EventRng(model);
                if (owner == null || potionRng == null)
                {
                    return Enumerable.Empty<IHoverTip>();
                }
                var rolled = PotionFactory.CreateRandomPotionOutOfCombat(owner, potionRng);
                return rolled == null ? Enumerable.Empty<IHoverTip>() : Tips.Potion(rolled);
            }
            if (optionKey != "LOOT_AND_SLIP" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var runState = model.Owner.RunState;
            // 优先调用尖塔琐事自己的 RollTwigSnap（3.2.0 仍是同一公式），拿不到时按同式复算
            var ambush = Reflect.CallStatic(model.GetType(), "RollTwigSnap", runState) is bool twigSnapped
                ? twigSnapped
                : RollTwigSnapLocally(runState);
            return TextNote.Create(
                ambush ? "THINGS_BITTER_QUARREL_SLIP_AMBUSH" : "THINGS_BITTER_QUARREL_SLIP_CLEAN",
                ambush ? "会被树枝绊住：拿完金币后进入伏击战。" : "能干净脱身：只拿金币，不进入战斗。");
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    private static bool RollTwigSnapLocally(MegaCrit.Sts2.Core.Runs.IRunState runState)
    {
        var row = runState.CurrentMapCoord?.row ?? 0;
        var col = runState.CurrentMapCoord?.col ?? 0;
        var rng = new MegaCrit.Sts2.Core.Random.Rng(runState.Rng.Seed,
            $"bitter_quarrel_slip_{runState.CurrentActIndex}_{runState.TotalFloor}_{row}_{col}");
        return rng.NextInt(100) < 30;
    }

    /// <summary>
    /// 倒走的挂钟（ThingsBackwardClock 3.0）：
    /// - WIND_FORWARD（:118-136）：从「可升级牌」里 StableShuffle(base.Rng).Take(2) 并升级 → 与随机升级预测同一语义。
    /// - REWIND_CLOCK（:96-116）：把所有已升级牌全部降级换金币/最大生命，**不消耗随机数**，无预测。
    /// </summary>
    private static IEnumerable<IHoverTip> BackwardClock(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "WIND_FORWARD" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            // 源码 ThingsBackwardClock.cs:118-136：
            // list = deck.Where(IsUpgradable); list2 = list.StableShuffle(base.Rng).Take(2); 逐张升级。
            // 这里直接调游戏自己的 ListExtensions.StableShuffle，与源码同一条算法。
            var rng = RngTools.EventRng(model) ?? RngTools.Clone(model.Owner.PlayerRng.Rewards);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var upgradable = model.Owner.Deck.Cards.Where(card => card.IsUpgradable).ToList();
            if (upgradable.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var picked = MegaCrit.Sts2.Core.Extensions.ListExtensions
                .StableShuffle(upgradable, rng)
                .Take(2)
                .ToList();
            return picked.Select(card => HoverTipFactory.FromCard(card, true)).ToList();
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 海风敞窗（ThingsOpenSeaWindow 3.0）·「任海风卷走」LetWindTakeAsync:80-120：
    /// 玩家从牌库挑 1~3 张（非基础且可变换）逐张 CardCmd.TransformToRandom(item, base.Rng)，
    /// 变出来的牌若可升级还会被升级。选牌由玩家决定、顺序未知，所以这里对**每张候选**用同一初始随机流克隆一次，
    /// 给出「这张作为第一张被卷走时的结果」，与游戏在你只选一张时的结果完全一致。
    /// 另一选项「按住牌角只松一张」是纯移除，不消耗随机数。
    /// </summary>
    private static IEnumerable<IHoverTip> OpenSeaWindow(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "LET_WIND_TAKE" || model.Owner == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            // 最多变 3 张：依次给出第 1/2/3 张的结果（同一克隆流连续推进，随机数逐张不同）
            return Tips.Cards(TransformSequence.Results(model, model.GetType().FullName ?? string.Empty), model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 星盘岔路（ThingsAstrolabeFork 3.0）：_lanternPotion 在事件开始就用
    /// PotionFactory.CreateRandomPotionOutOfCombat(player, base.Rng) 掷好（:120），
    /// LANTERN_ROAD 只是把它发下来（拿不了药水时换成金币，见 LANTERN_ROAD_GOLD）。
    /// 直接读字段，不重放。
    /// </summary>
    private static IEnumerable<IHoverTip> AstrolabeFork(EventModel model, EventOption option)
    {
        switch (OptionKey(option))
        {
            case "LANTERN_ROAD":
                return Reflect.GetField(model, "_lanternPotion") is PotionModel potion
                    ? Tips.Potion(potion)
                    : Enumerable.Empty<IHoverTip>();
            case "WORKSHOP_PASSAGE":
                // WorkshopPassageAsync:120-155：受伤后给 1 件**罕见**遗物（抓袋里没货时改给 120 金币），
                // 然后由玩家自选 1 张牌升级（无随机）。
                return model.Owner == null
                    ? Enumerable.Empty<IHoverTip>()
                    : Tips.Relics(RfPrediction.RelicRewards(model.Owner, RelicRarity.Uncommon));
            default:
                // 「走书库夹层」= 移除 1 张牌 + 75 金币，无随机
                return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 褪色路碑（ThingsFadedMilestone 3.0）·「重整行囊」RepackPotionsAsync:74-133：
    /// 先丢掉全部药水，再按空槽位数补满：
    ///   1) 稀有药水池按 Id 排序后 Rng.NextItem 取一瓶（保底稀有一瓶）
    ///   2) 余下每槽一次 CreateRandomPotionOutOfCombat(player, Rng, 已出的那些)
    /// 全程只有一条事件随机流，克隆后按同样顺序重放即可。
    /// CARVE_NAME 是玩家自选一张已升级牌降级（无随机）、TAKE_RATIONS 纯金币治疗，均不出提示。
    /// </summary>
    private static IEnumerable<IHoverTip> FadedMilestone(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "REPACK")
            {
                return Enumerable.Empty<IHoverTip>();
            }
            var player = model.Owner;
            var rng = RngTools.EventRng(model);
            if (player == null || rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var tips = new List<IHoverTip>();
            var procured = new List<PotionModel>();
            var slots = player.MaxPotionCount;
            if (slots <= 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rarePool = PotionFactory.GetPotionOptions(player)
                .Where(potion => potion.Rarity == PotionRarity.Rare)
                .OrderBy(potion => potion.Id.Entry, StringComparer.Ordinal)
                .ToList();
            if (rarePool.Count > 0)
            {
                var rare = rng.NextItem<PotionModel>(rarePool);
                if (rare != null)
                {
                    tips.AddRange(Tips.Potion(rare));
                    procured.Add(rare);
                    slots--;
                }
            }

            for (var i = 0; i < slots; i++)
            {
                var next = PotionFactory.CreateRandomPotionOutOfCombat(player, rng, procured);
                if (next == null)
                {
                    next = PotionFactory.CreateRandomPotionOutOfCombat(player, rng);
                }
                if (next == null)
                {
                    break;
                }
                tips.AddRange(Tips.Potion(next));
                procured.Add(next);
            }
            return tips;
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 煤斗炉膛（ThingsCoalTender 3.0）：
    /// - TAKE_CHARRED（:187-213）：无色池 → CanBeGeneratedByModifiers 且非 Token → 按 Id 序排 → Rng.NextItem，
    ///   抽到的牌若可升级就升级。事件一开始就能点，随机流尚未被消耗，克隆当前 Rng 直接重放一次 NextItem 即可。
    /// - SHOVEL_3（:158-180）：失去 18 点生命 → ThingEventHelpers.ObtainGrabBagRelicAsync(Rare)，只读抓袋队首。
    /// - SHOVEL_2 的「随机升级 2 张」在玩家**先移除一张牌之后**才洗，取决于玩家的选择，故不给预测（避免给出错的牌）。
    /// </summary>
    private static IEnumerable<IHoverTip> CoalTender(EventModel model, EventOption option)
    {
        try
        {
            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }
            switch (OptionKey(option))
            {
                case "TAKE_CHARRED":
                {
                    var pool = ModelDb.CardPool<ColorlessCardPool>()
                        .GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
                        .Where(card => card.CanBeGeneratedByModifiers && card.Rarity != CardRarity.Token)
                        .OrderBy(card => card.Id.Entry, StringComparer.Ordinal)
                        .ToList();
                    if (pool.Count == 0)
                    {
                        pool = ModelDb.CardPool<ColorlessCardPool>()
                            .GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
                            .Where(card => card.Rarity != CardRarity.Token)
                            .OrderBy(card => card.Id.Entry, StringComparer.Ordinal)
                            .ToList();
                    }
                    if (pool.Count == 0)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var rng = RngTools.EventRng(model);
                    if (rng == null)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    var picked = rng.NextItem<CardModel>(pool);
                    if (picked == null)
                    {
                        return Enumerable.Empty<IHoverTip>();
                    }
                    // 源码抽到后立刻 CardCmd.Upgrade（可升级时），所以预览画升级版
                    return picked.IsUpgradable
                        ? new[] { HoverTipFactory.FromCard(picked, true) }
                        : Tips.Card(picked, model);
                }
                case "SHOVEL_3":
                    return Tips.Relics(RfPrediction.RelicRewards(player, RelicRarity.Rare));
                default:
                    return Enumerable.Empty<IHoverTip>();
            }
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }
}
