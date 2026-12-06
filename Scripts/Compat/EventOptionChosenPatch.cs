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
            // 3.0 的通用变牌选项：选牌界面里逐张显示「这张会变成什么」
            if (IsGenericTransform(typeName, key))
            {
                PendingTransformSelection.Set(model, PendingTransformSelection.KindGenericTransform);
                return;
            }
            // 3.0 把「换旧风衣」改名为 CLAIM_LOST，两个 key 都要认
            if (string.Equals(typeName, "STS2_Things.Events.ThingsShadowCloakroom", System.StringComparison.Ordinal)
                && (key == "SWAP_COAT" || key == "CLAIM_LOST"))
            {
                PendingTransformSelection.Set(model, PendingTransformSelection.KindSwapCoat);
                return;
            }
        }
        PendingTransformSelection.Clear();
    }

    /// <summary>哪些「事件 + 选项」会在选牌界面里做随机变牌（不含已单独实现的盲蟹/混接/重铸/换衣）。</summary>
    private static bool IsGenericTransform(string? typeName, string key)
    {
        return typeName switch
        {
            "STS2_Things.Events.ThingsHalfStarryNight" => key == "SCRAPE_REPAINT",
            "STS2_Things.Events.ThingsOpenSeaWindow" => key == "LET_WIND_TAKE",
            "STS2_Things.Events.ThingsMoonphaseWell" => key == "SHATTER_REFLECTION" || key == "SHATTER_REFLECTION_ANY",
            "STS2_Things.Events.ThingsNarrowGate" => false,
            _ => false
        };
    }
}