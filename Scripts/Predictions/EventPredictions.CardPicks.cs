using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Extensions;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 批次 B：随机抽卡 / 随机变换类结果。
/// 统一做法：克隆事件自己的 Rng（RngTools.EventRng）后按源码「同样的候选列表构造顺序」重放一次
/// Rng.NextItem，把结果亮出来。候选列表的过滤条件与元素顺序必须和源码逐字一致，
/// 否则 NextInt(0, count) 会落到不同下标，预测结果就会偏。
/// 所有预测器都只读：绝不调用会写游戏状态的 Cmd（例如 CardCmd.Transform / CardScope.CreateCard）。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterCardPicks()
    {
        // 类型全名照抄 Things114-decomp/STS2_Things.Events 下的类名。
        // 程序集是运行时才加载的，所以只能按字符串登记（Registry 按 GetType().FullName 派发）。
        Add<EventModel>("STS2_Things.Events.ThingsLendingVine", LendingVine);
        Add<EventModel>("STS2_Things.Events.ThingsSilveredGallery", SilveredGallery);
        Add<EventModel>("STS2_Things.Events.ThingsSpliceBooth", SpliceBooth);
        Add<EventModel>("STS2_Things.Events.ThingsWarmRoyalCell", WarmRoyalCell);
        Add<EventModel>("STS2_Things.Events.ThingsScalesOfVanity", ScalesOfVanity);
        Add<EventModel>("STS2_Things.Events.ThingsWallCrackLedger", WallCrackLedger);
        Add<EventModel>("STS2_Things.Events.ThingsNarrowGate", NarrowGate);
    }

    // ===================== 借藤 ThingsLendingVine =====================

    /// <summary>
    /// 借藤：开局 GenerateInitialOptions 就调 PickNextGrabbedCard（ThingsLendingVine.cs:69）抽好了 _grabbedCard，
    /// 所以此刻事件 Rng 已经消耗过一次；后面每个分支各自再抽一次。
    /// </summary>
    private static IEnumerable<IHoverTip> LendingVine(EventModel model, EventOption option)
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
                case "GIVE":
                    return LendingVineGive(model, player);
                case "PULL":
                    return LendingVinePull(model, player, option);
                case "ESCAPE_POTION":
                    return LendingVineEscapePotion(model, player);
                default:
                    // GIVE_LOCKED 不可点（Registry 已过滤），ESCAPE_CURSE 只加诅咒不用随机数
                    return Enumerable.Empty<IHoverTip>();
            }
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// GIVE：ThingsLendingVine.cs:149-177。
    /// 先 RemoveFromDeck(_grabbedCard)，再从「牌库剩下的可升级牌」里 Rng.NextItem 一张升级。
    /// 注意：如果 _grabbedCard 已经不在牌库/不可移除（157 行），源码不会移除，而是重抽下一张（160 行），
    /// 那条分支只抽一次、抽的是 _grabbedCard，所以两种分支的预测都只消耗一次随机数，只是候选列表不同。
    /// </summary>
    private static IEnumerable<IHoverTip> LendingVineGive(EventModel model, Player player)
    {
        var grabbed = Reflect.GetField<CardModel>(model, "_grabbedCard");
        if (grabbed == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var deck = player.Deck.Cards;
        var stillValid = deck.Contains(grabbed) && grabbed.IsRemovable;
        if (!stillValid)
        {
            var regrab = PredictNextGrab(model, player, grabbed);
            if (regrab == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            return Tips.Card(regrab, model);
        }

        // 157 行移除后再取可升级列表，所以候选里不能包含被交出去的这张
        var upgradable = deck.Where(card => card != grabbed && card.IsUpgradable).ToList();
        if (upgradable.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // ThingsLendingVine.cs:168：唯一一次 Rng.NextItem
        var target = rng.NextItem<CardModel>(upgradable);
        if (target == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        return UpgradedCardTip(target);
    }

    /// <summary>拉回预览的步数：与原版「滑脚木桥」一样，从左到右给出接下来几次的结果。</summary>
    private const int PullPreviewCount = 5;

    /// <summary>
    /// PULL：ThingsLendingVine.cs:179-205。先扣血，死了直接结束（186 行），否则 PickNextGrabbedCard 再抽一张。
    /// 抽不抽取决于这一下会不会致死 —— 用选项自带的 WillKillPlayer 先排除。
    /// 展示方式对齐原版「滑脚木桥」的保留预览：连抽 N 次的结果逐张列出（因为拉回后还会回到同一个选项），
    /// 只给卡牌，不写文字说明。
    /// </summary>
    private static IEnumerable<IHoverTip> LendingVinePull(EventModel model, Player player, EventOption option)
    {
        if (option.WillKillPlayer != null && option.WillKillPlayer(player))
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var grabbed = Reflect.GetField<CardModel>(model, "_grabbedCard");
        var chain = PredictGrabChain(model, player, grabbed, PullPreviewCount);
        return Tips.Cards(chain, model);
    }

    /// <summary>
    /// 连续 N 次 PickNextGrabbedCard 的重放：每次把上一张记为「已抓过」，候选三级回退照抄源码，
    /// 随机数只克隆一次、逐次消费（对应玩家真的连点 N 次拉回）。
    /// </summary>
    private static List<CardModel> PredictGrabChain(EventModel model, Player player, CardModel? previous, int count)
    {
        var results = new List<CardModel>();
        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return results;
        }

        var skipped = new HashSet<CardModel>();
        if (Reflect.GetField(model, "_skippedCards") is IEnumerable<CardModel> existing)
        {
            foreach (var skippedCard in existing)
            {
                skipped.Add(skippedCard);
            }
        }

        var current = previous;
        for (var step = 0; step < count; step++)
        {
            var candidates = BuildGrabCandidates(player, current, skipped);
            if (candidates.Count == 0)
            {
                break;
            }
            current = rng.NextItem<CardModel>(candidates);
            if (current == null)
            {
                break;
            }
            results.Add(current);
            skipped.Add(current);
        }
        return results;
    }

    /// <summary>源码 110-132 行的候选构造，skipped 用调用方给的副本（不回写事件的 _skippedCards）。</summary>
    private static List<CardModel> BuildGrabCandidates(Player player, CardModel? previous, HashSet<CardModel> skipped)
    {
        var deck = player.Deck.Cards;
        if (previous == null)
        {
            return deck.Where(card => card.IsRemovable).ToList();
        }

        var probe = new HashSet<CardModel>(skipped) { previous };
        var previousType = previous.GetType();
        var candidates = deck
            .Where(card => card.IsRemovable && card.GetType() != previousType && !probe.Contains(card))
            .ToList();
        if (candidates.Count == 0)
        {
            candidates = deck.Where(card => card.IsRemovable && !probe.Contains(card)).ToList();
        }
        if (candidates.Count == 0)
        {
            candidates = deck.Where(card => card.IsRemovable).ToList();
        }
        return candidates;
    }

    /// <summary>ESCAPE_POTION：ThingsLendingVine.cs:207-227，从身上药水里 Rng.NextItem 一瓶丢掉。</summary>
    private static IEnumerable<IHoverTip> LendingVineEscapePotion(EventModel model, Player player)
    {
        // 源码 214 行：eventOwner.Potions.ToList()，顺序就是药水槽位顺序
        var potions = player.Potions.ToList();
        if (potions.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // ThingsLendingVine.cs:217：唯一一次 Rng.NextItem
        var picked = rng.NextItem<PotionModel>(potions);
        if (picked == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        return Tips.Potion(picked);
    }

    /// <summary>
    /// 复刻 PickNextGrabbedCard 的候选列表（ThingsLendingVine.cs:107-137），然后重放一次 NextItem。
    /// 关键点：
    /// 1) 源码 121 行会往 _skippedCards 里 Add(_grabbedCard)，那是写状态 —— 这里只在本地副本上做；
    /// 2) 三级回退顺序（不同类型 → 不重复 → 全部可移除）必须照抄，否则候选集合大小不同，随机下标就不同。
    /// </summary>
    private static CardModel? PredictNextGrab(EventModel model, Player player, CardModel? previous)
    {
        var deck = player.Deck.Cards;
        List<CardModel> candidates;
        if (previous == null)
        {
            candidates = deck.Where(card => card.IsRemovable).ToList();
        }
        else
        {
            var skipped = new HashSet<CardModel>();
            if (Reflect.GetField(model, "_skippedCards") is IEnumerable<CardModel> existing)
            {
                foreach (var skippedCard in existing)
                {
                    skipped.Add(skippedCard);
                }
            }

            skipped.Add(previous);
            var previousType = previous.GetType();

            // 123 行：不同类型且没抓过
            candidates = deck
                .Where(card => card.IsRemovable && card.GetType() != previousType && !skipped.Contains(card))
                .ToList();
            if (candidates.Count == 0)
            {
                // 126 行：放宽到「没抓过」
                candidates = deck.Where(card => card.IsRemovable && !skipped.Contains(card)).ToList();
            }

            if (candidates.Count == 0)
            {
                // 130 行：再放宽到全部可移除
                candidates = deck.Where(card => card.IsRemovable).ToList();
            }
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        var rng = RngTools.EventRng(model);
        return rng?.NextItem<CardModel>(candidates);
    }

    // ===================== 镀银画廊 ThingsSilveredGallery =====================

    /// <summary>
    /// 镀银画廊：只有「抛光」用事件随机数。
    /// POLISH_UPGRADE：ThingsSilveredGallery.cs:189-208，从可升级的牌里 NextItem 一张升级。
    /// 另外两个选项不产生事件随机数：DUPLICATE_RARE/ANY 是玩家自己选一张复制（133-160 行），
    /// PAWN 走遗物抓袋（162-187 行，RelicGrabBag，不是事件 Rng），所以都不预测。
    /// </summary>
    private static IEnumerable<IHoverTip> SilveredGallery(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "POLISH_UPGRADE")
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // ThingsSilveredGallery.cs:195：候选顺序 = 牌库顺序
            var upgradable = player.Deck.Cards.Where(card => card.IsUpgradable).ToList();
            if (upgradable.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // ThingsSilveredGallery.cs:198：唯一一次 Rng.NextItem
            var target = rng.NextItem<CardModel>(upgradable);
            if (target == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            return UpgradedCardTip(target);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    // ===================== 拼接亭 ThingsSpliceBooth =====================

    /// <summary>
    /// 拼接亭：SALVAGE 可预测，REWIRE 不可预测。
    /// SALVAGE：ThingsSpliceBooth.cs:216-238，从「已升级的牌」里 NextItem 一张降级并给 85 金币。
    /// REWIRE：ThingsSpliceBooth.cs:173-214 —— 先让玩家自己挑 2 张牌，每张牌的候选池
    /// （GetSameClassSameRarityPool，70-77 行）取决于挑了哪张，抽卡发生在选择之后；
    /// 悬浮提示出现在选择之前，没有确定的候选池，所以这里不做（强行猜只会给出错的牌）。
    /// OVERCLOCK 是玩家选一张牌附魔，没有事件随机数。
    /// </summary>
    private static IEnumerable<IHoverTip> SpliceBooth(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "SALVAGE")
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // ThingsSpliceBooth.cs:90-93 + 222：候选 = 牌库里 IsUpgraded 的牌，顺序 = 牌库顺序
            var upgraded = player.Deck.Cards.Where(card => card.IsUpgraded).ToList();
            if (upgraded.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // ThingsSpliceBooth.cs:225：唯一一次 Rng.NextItem
            var target = rng.NextItem<CardModel>(upgraded);
            if (target == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            return Tips.Card(target, model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    // ===================== 暖王cell ThingsWarmRoyalCell =====================

    /// <summary>
    /// REFORGE：ThingsWarmRoyalCell.cs:153-186。两步随机：
    /// 1) 159-166 行：对「基础打击/防御」列表做 ListExtensions.StableShuffle，取前 2 张；
    /// 2) 167-180 行：对每张依次 GetCommonPoolCandidates + Rng.NextItem（一张一次）。
    /// StableShuffle 内部会先按 Comparable 排序、再用 rng.NextUnsignedLong() 派生一条子 Rng 洗牌
    /// （ListExtensions.cs:22-61），父 Rng 只前进一次 —— 所以这里直接调用游戏自己的 StableShuffle，
    /// 不要自己写洗牌，否则子 Rng 的派生方式一改就全错。
    /// EAT_JELLY / TAKE_CORE 是固定发牌，没有随机数。
    /// </summary>
    private static IEnumerable<IHoverTip> WarmRoyalCell(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "REFORGE")
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // ThingsWarmRoyalCell.cs:80-83：IsTransformable && 稀有度 Basic && 带 Strike/Defend 标签
            var basics = player.Deck.Cards.Where(IsBasicStrikeOrDefend).ToList();
            if (basics.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 166 行：StableShuffle(候选, 事件Rng).Take(min(2, count))
            var shuffled = ListExtensions.StableShuffle<CardModel>(basics, rng);
            var taken = shuffled.Take(Math.Min(2, basics.Count)).ToList();

            var results = new List<CardModel>();
            foreach (var original in taken)
            {
                // 170 行 + 85-92 行：同职业普通卡池（排除自己）
                var pool = CommonCardPool(player, original.Id);
                if (pool.Count == 0)
                {
                    // 源码这种情况下这一张不抽随机数、也不参与变换
                    continue;
                }

                // 173 行：每张一次 Rng.NextItem
                var replacement = rng.NextItem<CardModel>(pool);
                if (replacement == null)
                {
                    continue;
                }

                results.Add(replacement);
            }

            if (results.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            return Tips.Cards(results, model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    private static bool IsBasicStrikeOrDefend(CardModel card)
    {
        return card.IsTransformable
            && card.Rarity == CardRarity.Basic
            && (card.Tags.Contains(CardTag.Strike) || card.Tags.Contains(CardTag.Defend));
    }

    /// <summary>ThingsWarmRoyalCell.cs:85-92：同职业卡池里稀有度 Common、可移除、且不是自己。</summary>
    private static List<CardModel> CommonCardPool(Player player, ModelId excluded)
    {
        return player.Character.CardPool
            .GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
            .Where(card => card.Rarity == CardRarity.Common && card.IsRemovable && card.Id != excluded)
            .ToList();
    }

    // ===================== 虚荣天平 ThingsScalesOfVanity =====================

    /// <summary>
    /// CRAWL_UNDER：ThingsScalesOfVanity.cs:204-227。两次随机：
    /// 1) 218 行从「可变换且非基础」的牌里 NextItem 一张（空了就退化成全部可变换）；
    /// 2) 221 行 CardCmd.TransformToRandom 内部再抽一次决定变成什么。
    /// 第 2 步的语义在 CardCmd.cs:330-333 → CardTransformation.GetReplacement（161-174 行）
    /// → CardFactory.CreateRandomCardForTransform（CardFactory.cs:180-216），只用到一次 Rng.NextItem。
    /// 这里不调用 CardFactory 本体：它在最后会 CardScope.CreateCard 把新卡注册进 RunState（写状态），
    /// 预测路径必须只读，所以只复刻到「抽中哪张」为止（见 PickTransformTarget）。
    /// EMPTY_PURSE / BLOOD_WEIGHT 分别走遗物抓袋与 CardFactory 奖励池，不在本批次范围。
    /// </summary>
    private static IEnumerable<IHoverTip> ScalesOfVanity(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "CRAWL_UNDER")
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // ThingsScalesOfVanity.cs:211-215
            var candidates = player.Deck.Cards
                .Where(card => card.IsTransformable && card.Rarity != CardRarity.Basic)
                .ToList();
            if (candidates.Count == 0)
            {
                candidates = player.Deck.Cards.Where(card => card.IsTransformable).ToList();
            }

            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 218 行
            var chosen = rng.NextItem<CardModel>(candidates);
            if (chosen == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 221 行内部的那一次
            var replacement = PickTransformTarget(chosen, rng);
            if (replacement == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 原版「变化牌组中的一张牌」的呈现方式：把「被选中的牌」和「变成的牌」并排列出
            return Tips.Card(chosen, model).Concat(Tips.Card(replacement, model));
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 复刻 CardFactory.CreateRandomCardForTransform 里决定「抽中哪张」的那部分（CardFactory.cs:180-216）：
    /// 默认池 → 稀有度过滤（除非原卡是 Status/Curse 才不限制）→ 排除自己 → IsAllowedInRun。
    /// 顺序与源码一致（Where 链不改变相对顺序），所以同一个 rng 得到同一个下标。
    /// </summary>
    private static CardModel? PickTransformTarget(CardModel original, Rng rng)
    {
        if (!original.IsTransformable)
        {
            return null;
        }

        // CardFactory.cs:173-178：默认池（非 Quest/Event/Ancient/Token 用卡自己的池，否则无色池）
        IEnumerable<CardModel> options = CardFactory.GetDefaultTransformationOptions(original, false);

        // CardFactory.cs:196-204：原卡不是 Status/Curse 时，只保留 Common/Uncommon/Rare
        if (original.Rarity != CardRarity.Status && original.Rarity != CardRarity.Curse)
        {
            options = options.Where(card => card.Rarity == CardRarity.Common
                || card.Rarity == CardRarity.Uncommon
                || card.Rarity == CardRarity.Rare);
        }

        // 209 行：排除自己
        options = options.Where(card => card.Id != original.Id);

        // 210 行：FilterForRun -> IsAllowedInRun（RunState 取不到就放弃预测，别猜）
        var runState = original.RunState;
        if (runState == null)
        {
            return null;
        }

        var filtered = options.Where(card => card.IsAllowedInRun(runState)).ToArray();

        // 189 行：rng.NextItem<CardModel>(filtered)
        return filtered.Length == 0 ? null : rng.NextItem<CardModel>(filtered);
    }

    // ===================== 墙缝账本 ThingsWallCrackLedger =====================

    /// <summary>
    /// PAWN_RELIC：ThingsWallCrackLedger.cs:83-96 + 115 —— _pawnRelic 在事件开局（CalculateVars/GenerateInitialOptions）
    /// 就已经用事件 Rng 掷好并写进 DynamicVars["PawnRelic"]，所以这里不需要重放随机数，直接把结果和
    /// 25% 最大生命治疗量（56-59 行）说清楚即可。
    /// 没做 SIGN_LOAN：它走 RelicFactory.PullNextRelicFromFront（139 行）＝ 遗物抓袋（RelicGrabBag）
    /// 的桶顺序 + 稀有度 roll，要复刻得读袋子私有桶并在无副作用前提下模拟 PickFromFront 的降级链路，
    /// 属于未验证范围（0.114 无 RelicGrabBag 源码），留作风险点。
    /// </summary>
    private static IEnumerable<IHoverTip> WallCrackLedger(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "PAWN_RELIC")
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = model.Owner;
            var relic = Reflect.GetField<RelicModel>(model, "_pawnRelic");
            if (player == null || relic == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 每张遗物本体就是预测结果（治疗量 = max(1, floor(最大生命 25%))，是固定值不掷骰，不需要额外提示）
            return Tips.Relic(relic);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    // ===================== 窄门 ThingsNarrowGate =====================

    /// <summary>
    /// REROLL：ThingsNarrowGate.cs:309-328。两轮 StableShuffle（各消耗父 Rng 一次 NextUnsignedLong）：
    /// fresh = 没见过的可移除牌洗乱；second = fresh 之外的可移除牌洗乱；拼起来取前 3 张。
    /// 初始的 3 张（241-251 行 BeforeEventStarted）已经显示在选项上了，所以 REMOVE_CARD 不重复提示。
    /// </summary>
    private static IEnumerable<IHoverTip> NarrowGate(EventModel model, EventOption option)
    {
        try
        {
            if (OptionKey(option) != "REROLL")
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var player = model.Owner;
            if (player == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 181-191 行 Removable：牌库只剩 1 张时视为没有候选
            var deck = player.Deck.Cards;
            if (deck.Count <= 1)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            var removable = deck.Where(card => card.IsRemovable).ToList();
            if (removable.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // _seenCandidates 只读一份副本；源码 320-323 行会往里写，预测路径不能碰
            var seen = new HashSet<CardModel>();
            if (Reflect.GetField(model, "_seenCandidates") is IEnumerable<CardModel> existing)
            {
                foreach (var card in existing)
                {
                    seen.Add(card);
                }
            }

            var rng = RngTools.EventRng(model);
            if (rng == null)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            // 316-317 行：两次 StableShuffle，顺序固定（fresh 先、second 后）
            var fresh = ListExtensions.StableShuffle<CardModel>(
                removable.Where(card => !seen.Contains(card)).ToList(), rng);
            var second = ListExtensions.StableShuffle<CardModel>(
                removable.Where(card => !fresh.Contains(card)).ToList(), rng);

            // 318 行：Concat 后 Take(3)
            var candidates = fresh.Concat(second).Take(3).ToList();
            if (candidates.Count == 0)
            {
                return Enumerable.Empty<IHoverTip>();
            }

            return Tips.Cards(candidates, model);
        }
        catch
        {
            return Enumerable.Empty<IHoverTip>();
        }
    }

    /// <summary>
    /// 「升级后」的卡牌预览。
    /// HoverTipFactory.FromCard(card, upgrade: true) 只在本机 MutableClone 上执行 UpgradeInternal
    /// （HoverTipFactory.cs:163-172），不会把改动写回牌库里的那张牌，也不会注册进 RunState。
    /// 借藤/镀银画廊的随机结果是「某张牌被升级」，直接显示基础数值会读错，所以这里单独走这条路。
    /// </summary>
    private static IEnumerable<IHoverTip> UpgradedCardTip(CardModel card)
    {
        try
        {
            return new[] { HoverTipFactory.FromCard(card, true) };
        }
        catch
        {
            return Tips.Card(card);
        }
    }
}