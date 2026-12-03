using System.Collections.Generic;
using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using RFThingsCompat.Scripts.Predictions;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 悬浮提示注入点：游戏把某个控件的悬浮提示交给 NHoverTipSet.Init 时，
/// 我们在原列表后面追加「尖塔：琐事」内容的预测提示。
/// 优先级 700 低于 RandomForeseer 自己的 800，所以它先跑完、我们后追加。
/// </summary>
[HarmonyPatch(typeof(NHoverTipSet), "Init")]
internal static class HoverTipInjectionPatch
{
    [HarmonyPriority(700)]
    private static void Prefix(Godot.Control? owner, ref IEnumerable<IHoverTip> hoverTips)
    {
        if (owner == null)
        {
            return;
        }
        IReadOnlyList<IHoverTip> extra = Registry.Build(owner);
        if (extra.Count == 0)
        {
            return;
        }
        var list = new List<IHoverTip>();
        if (hoverTips != null)
        {
            list.AddRange(hoverTips);
        }
        list.AddRange(IHoverTip.RemoveDupes(extra));
        hoverTips = list;
    }
}

/// <summary>记录 EventOption 属于哪个事件模型，供事件预测使用。</summary>
[HarmonyPatch(typeof(NEventOptionButton), "Create")]
internal static class EventOptionRegistrationPatch
{
    private static void Prefix(EventModel? eventModel, EventOption? option)
    {
        if (eventModel != null && option != null)
        {
            EventOptionMap.Set(option, eventModel);
        }
    }
}
