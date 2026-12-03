using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using RFThingsCompat.Scripts.Predictions;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 事件选项被点击时记下「是否进入了盲蟹墨水瓶的改写选牌阶段」。
/// 选牌界面的悬浮预测只在这个阶段生效（见 PendingTransformSelection）。
/// </summary>
[HarmonyPatch(typeof(EventOption), nameof(EventOption.Chosen))]
internal static class EventOptionChosenPatch
{
    private static void Prefix(EventOption? __instance)
    {
        if (__instance == null)
        {
            return;
        }
        if (EventOptionMap.TryGet(__instance, out var model) && model != null)
        {
            var typeName = model.GetType().FullName;
            var key = EventPredictions.OptionKey(__instance);
            if (string.Equals(typeName, BlindCrabRewrite.EventTypeName, System.StringComparison.Ordinal) && key == "REWRITE")
            {
                PendingTransformSelection.Set(model, PendingTransformSelection.KindBlindCrab);
                return;
            }
            if (string.Equals(typeName, "STS2_Things.Events.ThingsSpliceBooth", System.StringComparison.Ordinal) && key == "REWIRE")
            {
                PendingTransformSelection.Set(model, PendingTransformSelection.KindRewire);
                return;
            }
            if (string.Equals(typeName, "STS2_Things.Events.ThingsRelicWorkshop", System.StringComparison.Ordinal) && key == "REFORGE")
            {
                PendingTransformSelection.Set(model, PendingTransformSelection.KindReforge);
                return;
            }
            if (string.Equals(typeName, "STS2_Things.Events.ThingsShadowCloakroom", System.StringComparison.Ordinal) && key == "SWAP_COAT")
            {
                PendingTransformSelection.Set(model, PendingTransformSelection.KindSwapCoat);
                return;
            }
        }
        PendingTransformSelection.Clear();
    }
}