using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 事件选项预测登记处。
/// 约定：预测器统一形状为 IEnumerable&lt;IHoverTip&gt; GetHoverTips(EventModel model, EventOption option)，
/// 内部按选项 key 后缀分支；返回空集合表示该选项没有可展示的随机结果。
/// 每个内容批次写在独立的分部类文件里，避免多人同时改同一个文件。
/// </summary>
internal static partial class EventPredictions
{
    public static void Register()
    {
        RegisterPotionsAndRelics();
        RegisterCardPicks();
        RegisterMiscReveals();
        RegisterExtra();
        RegisterBridgeBatch();
        RegisterReportedGaps();
        RegisterMinigameOptionPreviews();
    }

    /// <summary>取选项 key 的最后一段（例如 "THINGS_POTION_TASTING.pages.INITIAL.options.SAMPLE" -> "SAMPLE"）。</summary>
    internal static string OptionKey(EventOption option)
    {
        var key = option?.TextKey ?? string.Empty;
        var index = key.LastIndexOf('.');
        return index >= 0 && index < key.Length - 1 ? key.Substring(index + 1) : key;
    }

    internal static void Add<TEvent>(string fullName, Func<TEvent, EventOption, IEnumerable<IHoverTip>> predictor)
        where TEvent : EventModel
    {
        Registry.EventPredictors[fullName] = (model, option) =>
            model is TEvent typed ? predictor(typed, option) : Enumerable.Empty<IHoverTip>();
    }
}
