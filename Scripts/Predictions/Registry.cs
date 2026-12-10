using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Potions;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 预测器注册表：按「类型全名」登记，运行时按内容真实类型派发。
/// 之所以按字符串键，是因为尖塔琐事的类型只在运行时存在（内嵌程序集），无法硬引用。
/// </summary>
internal static class Registry
{
    public static readonly Dictionary<string, Func<EventModel, EventOption, IEnumerable<IHoverTip>>> EventPredictors =
        new(StringComparer.Ordinal);

    public static readonly Dictionary<string, Func<CardModel, IEnumerable<IHoverTip>>> CardPredictors =
        new(StringComparer.Ordinal);

    public static readonly Dictionary<string, Func<PotionModel, IEnumerable<IHoverTip>>> PotionPredictors =
        new(StringComparer.Ordinal);

    /// <summary>遗物拾取/悬停预测（含「遗物本身确定、后续收益随机」这一类）。</summary>
    public static readonly Dictionary<string, Func<RelicModel, IEnumerable<IHoverTip>>> RelicPredictors =
        new(StringComparer.Ordinal);

    public static int EventCount => EventPredictors.Count;

    public static int CardCount => CardPredictors.Count;

    public static int PotionCount => PotionPredictors.Count;

    public static void RegisterAll()
    {
        EventPredictions.Register();
        CardPredictions.Register();
        PotionPredictions.Register();
        RelicPredictions.Register();

        // 登记完成后尝试把事件预测交给 RandomForeseer 自己的注册表调度（失败则继续用自带注入路径）
        RfEventBridge.TryRegisterAll();
    }

    /// <summary>桥接用：按类型全名调用一次事件预测器。</summary>
    public static IReadOnlyList<IHoverTip> InvokeEventPredictor(string fullName, EventModel model, EventOption option)
    {
        if (!EventPredictors.TryGetValue(fullName, out var predictor))
        {
            return Array.Empty<IHoverTip>();
        }
        try
        {
            return predictor(model, option)?.Where(t => t != null).ToList() ?? (IReadOnlyList<IHoverTip>)Array.Empty<IHoverTip>();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 事件预测器 {fullName} 抛异常：{ex.Message}");
            return Array.Empty<IHoverTip>();
        }
    }

    /// <summary>为某个 hover 目标生成预测提示。任何异常只写日志，绝不打断游戏 UI。</summary>
    public static IReadOnlyList<IHoverTip> Build(Control? owner)
    {
        try
        {
            // 极速模式商店「琐事遗物」：RandomForeseer 只认游戏自带条目，这里单独补
            if (BlitzTriviaRelicPrediction.TryBuild(owner, out var blitzTips))
            {
                return blitzTips;
            }
            switch (owner)
            {
                case NEventOptionButton button when button.Option != null:
                    return BuildEvent(button.Option);
                case NPotionHolder holder when holder.Potion?.Model is PotionModel potion:
                    return BuildPotion(potion);
                case NCardHolder cardHolder when cardHolder.CardModel is CardModel card:
                    return BuildCardWithPendingTransform(card);
                case MegaCrit.Sts2.Core.Nodes.Relics.NRelicBasicHolder relicHolder when relicHolder.Relic?.Model is RelicModel relic:
                    return BuildRelic(relic);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 生成预测提示失败：{ex}");
        }
        return Array.Empty<IHoverTip>();
    }

    private static IReadOnlyList<IHoverTip> BuildEvent(EventOption option)
    {
        // 桥生效时由 RandomForeseer 自己调用我们的预测器并渲染，这里不再重复追加
        if (RfEventBridge.Active)
        {
            return Array.Empty<IHoverTip>();
        }
        if (option.IsLocked || !EventOptionMap.TryGet(option, out var eventModel) || eventModel == null)
        {
            return Array.Empty<IHoverTip>();
        }
        if (!EventPredictors.TryGetValue(eventModel.GetType().FullName ?? string.Empty, out var predictor))
        {
            return Array.Empty<IHoverTip>();
        }
        return Run(predictor(eventModel, option), eventModel, "event " + eventModel.GetType().Name);
    }

    /// <summary>
    /// 卡牌悬浮：先给卡牌自身的预测（墨染/蜂蜡等），
    /// 如果玩家刚点了「改写」正在挑牌，再补一张「这张牌会被变成什么」的卡牌提示
    /// —— 对应原版预测模组在变牌选卡界面里的行为。
    /// </summary>
    private static IReadOnlyList<IHoverTip> BuildCardWithPendingTransform(CardModel card)
    {
        var tips = new List<IHoverTip>(BuildCard(card));
        try
        {
            if (PendingTransformSelection.TryGet(out var model, out var kind) && model != null)
            {
                if (kind == PendingTransformSelection.KindRewire)
                {
                    tips.AddRange(EventPredictions.PredictRewirePreview(model, card));
                }
                else if (kind == PendingTransformSelection.KindGenericTransform)
                {
                    // 通用变牌（半幅星夜 / 海风敞窗 / 月相石井）：给「鼠标指着这张牌」自己的变牌结果。
                    // 必须按"这张牌"算，而不是按牌组顺序的序列算：变牌池会排除源牌自己的 Id，
                    // 所以若预测结果正好是这张牌本身，它其实会变成别的牌——只有按源牌算才对得上。
                    // 选牌界面里"已经选了几张"读不到，所以把「这张作为第 1/2/3 张被变」的结果都算出来：
                    // 第 k 张 = 先按同一调用形态推进 k 次随机数，再取一张。玩家实际会拿到的结果必在其中。
                    var plan = TransformSequence.Plan(model, model.GetType().FullName ?? string.Empty);
                    var baseRng = RngTools.EventRng(model);
                    var pool = MegaCrit.Sts2.Core.Factories.CardFactory
                        .GetDefaultTransformationOptions(card, false)
                        .Where(option => option != null)
                        .ToList();
                    if (baseRng != null && pool.Count > 0 && plan.Count > 0)
                    {
                        for (var position = 0; position < plan.Count; position++)
                        {
                            var rng = RngTools.Clone(baseRng);
                            if (rng == null)
                            {
                                break;
                            }
                            for (var consumed = 0; consumed < position; consumed++)
                            {
                                rng.NextItem<CardModel>(pool);
                            }
                            var picked = rng.NextItem<CardModel>(pool);
                            if (picked != null)
                            {
                                tips.AddRange(Tips.Card(picked, model));
                            }
                        }
                    }
                }
                else if (kind == PendingTransformSelection.KindReforge || kind == PendingTransformSelection.KindSwapCoat)
                {
                    var reforgeRng = RngTools.EventRng(model);
                    var reforgeTarget = reforgeRng == null ? null : RfPrediction.TransformResultFor(card, reforgeRng);
                    if (reforgeTarget != null)
                    {
                        tips.AddRange(Tips.Card(reforgeTarget, model));
                    }
                }
                else
                {
                    var target = BlindCrabRewrite.PredictFor(model, card);
                    if (target != null)
                    {
                        tips.AddRange(Tips.Card(target, model));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 改写选牌预览失败：{ex.Message}");
        }
        return tips;
    }

    private static IReadOnlyList<IHoverTip> BuildCard(CardModel card)
    {
        if (!card.IsMutable || card.Owner?.RunState == null)
        {
            return Array.Empty<IHoverTip>();
        }
        if (!CardPredictors.TryGetValue(card.GetType().FullName ?? string.Empty, out var predictor))
        {
            return Array.Empty<IHoverTip>();
        }
        return Run(predictor(card), card, "card " + card.GetType().Name);
    }

    private static IReadOnlyList<IHoverTip> BuildRelic(RelicModel relic)
    {
        if (!RelicPredictors.TryGetValue(relic.GetType().FullName ?? string.Empty, out var predictor))
        {
            return Array.Empty<IHoverTip>();
        }
        try
        {
            return Run(predictor(relic), relic, "relic " + relic.GetType().Name);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 遗物预测失败：{ex.Message}");
            return Array.Empty<IHoverTip>();
        }
    }

    private static IReadOnlyList<IHoverTip> BuildPotion(PotionModel potion)
    {
        if (!potion.IsMutable || potion.Owner?.RunState == null)
        {
            return Array.Empty<IHoverTip>();
        }
        if (!PotionPredictors.TryGetValue(potion.GetType().FullName ?? string.Empty, out var predictor))
        {
            return Array.Empty<IHoverTip>();
        }
        return Run(predictor(potion), potion, "potion " + potion.GetType().Name);
    }


    /// <summary>
    /// 自检：登记的类型是否真的能在已加载的「尖塔：琐事」程序集里找到。
    /// 只在初始化时跑一次，用来证明登记表与运行时类型没有拼错/漂移。
    /// </summary>
    public static string Diagnose()
    {
        var missing = new List<string>();
        var resolved = 0;
        foreach (var key in RelicPredictors.Keys)
        {
            if (Things.FindType(key) != null) { resolved++; } else { missing.Add(key); }
        }
        var relicResolved = resolved;
        resolved = 0;
        foreach (var key in EventPredictors.Keys)
        {
            if (Things.FindType(key) != null) { resolved++; } else { missing.Add(key); }
        }
        var eventResolved = resolved;
        resolved = 0;
        foreach (var key in CardPredictors.Keys)
        {
            if (Things.FindType(key) != null) { resolved++; } else { missing.Add(key); }
        }
        var cardResolved = resolved;
        resolved = 0;
        foreach (var key in PotionPredictors.Keys)
        {
            if (Things.FindType(key) != null) { resolved++; } else { missing.Add(key); }
        }
        var potionResolved = resolved;

        var summary = $"类型自检：事件 {eventResolved}/{EventPredictors.Count}、卡牌 {cardResolved}/{CardPredictors.Count}、药水 {potionResolved}/{PotionPredictors.Count}、遗物 {relicResolved}/{RelicPredictors.Count} 可在运行时程序集中找到。";
        if (missing.Count > 0)
        {
            summary += " 找不到的类型：" + string.Join("; ", missing);
        }
        return summary;
    }

    private static IReadOnlyList<IHoverTip> Run(IEnumerable<IHoverTip>? tips, AbstractModel source, string label)
    {
        if (tips == null)
        {
            return Array.Empty<IHoverTip>();
        }
        try
        {
            return tips.Where(t => t != null).ToList();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 预测器 {label} 结果枚举失败：{ex.Message}");
            return Array.Empty<IHoverTip>();
        }
    }
}

/// <summary>EventOption -> EventModel 映射。EventOption 自己没有反向引用，只能从 UI 创建处记下来。</summary>
internal static class EventOptionMap
{
    private static readonly ConditionalWeakTable<EventOption, EventModel> Map = new();

    public static void Set(EventOption option, EventModel eventModel)
    {
        if (option == null || eventModel == null)
        {
            return;
        }
        Map.Remove(option);
        Map.Add(option, eventModel);
    }

    public static bool TryGet(EventOption option, out EventModel? eventModel)
    {
        if (Map.TryGetValue(option, out var value))
        {
            eventModel = value;
            return true;
        }
        eventModel = null;
        return false;
    }
}