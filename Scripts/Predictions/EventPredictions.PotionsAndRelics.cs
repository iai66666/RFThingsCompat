using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>批次 A：药水 / 遗物类随机结果。</summary>
internal static partial class EventPredictions
{
    private static void RegisterPotionsAndRelics()
    {
        Add<EventModel>("STS2_Things.Events.ThingsPotionTasting", PotionTasting);
    }

    /// <summary>
    /// 试饮药水：事件开局就用自身 Rng 掷出两份药水（_rolledPotions），选项只是取前 N 份发放。
    /// SAMPLE 取 1 份，BUY / BARTER 取 2 份，因此预测就是「把已经掷好的结果亮出来」。
    /// </summary>
    private static IEnumerable<IHoverTip> PotionTasting(EventModel model, EventOption option)
    {
        var key = OptionKey(option);
        if (key != "SAMPLE" && key != "BUY" && key != "BARTER")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        if (Reflect.GetField(model, "_rolledPotions") is not IEnumerable<PotionModel> rolled)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var receivable = rolled.Where(p => p != null && IsReceivable(model, p)).ToList();
        var count = key == "SAMPLE" ? 1 : 2;
        return Tips.Potions(receivable.Take(count).ToList());
    }

    /// <summary>复刻事件里的 CanReceive(PotionModel)：能否拿到这份药水。</summary>
    private static bool IsReceivable(EventModel model, PotionModel potion)
    {
        try
        {
            var result = Reflect.Call(model, "CanReceive", potion);
            return result is bool allowed && allowed;
        }
        catch
        {
            // 取不到就当可以拿，宁可多显示也不要漏
            return true;
        }
    }
}
