using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Predictions;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 事件层的「真·桥」：把本模组的事件预测器注册进 RandomForeseer 自己的 EventPredictionRegistry，
/// 由随机数预测模组按它原本的流程（选项 key、事件模型映射、设置开关、提示排序、去重）来调用。
///
/// 为什么要反射：RandomForeseer 的 EventPredictionRegistry / EventOptionPrediction 全是 internal，
/// 且注册表实例是 EventOptionPrediction 的私有静态字段，没有公开扩展点。
/// 注册失败（RandomForeseer 缺席或改了内部结构）时自动回退到本模组自己的注入路径，
/// 由 Registry.BuildEvent 继续提供同样的预测，功能不会消失。
/// </summary>
internal static class RfEventBridge
{
    private const string AssemblyName = "RandomForeseer";
    private const string EventOptionPredictionType = "RandomForeseer.OutOfCombat.EventOptionPrediction";
    private const string RegistryFieldName = "Registry";
    private const string RegisterMethodName = "Register";

    private static bool _attempted;

    /// <summary>桥是否已接管事件预测（true 时本模组不再自己追加事件提示，避免重复）。</summary>
    public static bool Active { get; private set; }

    public static void TryRegisterAll()
    {
        if (_attempted)
        {
            return;
        }
        _attempted = true;
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            if (assembly == null)
            {
                Log.Info("[RFThingsCompat] 未检测到 RandomForeseer，事件预测走本模组自带注入路径。");
                return;
            }
            var ownerType = assembly.GetType(EventOptionPredictionType, throwOnError: false);
            var registryField = ownerType?.GetField(RegistryFieldName, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            var registry = registryField?.GetValue(null);
            if (registry == null)
            {
                Log.Warn("[RFThingsCompat] 找不到 RandomForeseer 的事件预测注册表，事件预测走本模组自带注入路径。");
                return;
            }
            var registryType = registry.GetType();
            var register = registryType.GetMethod(RegisterMethodName, BindingFlags.Instance | BindingFlags.Public);
            var makeDelegate = typeof(RfEventBridge).GetMethod(nameof(MakePredictor), BindingFlags.Static | BindingFlags.NonPublic);
            if (register == null || makeDelegate == null)
            {
                Log.Warn("[RFThingsCompat] RandomForeseer 事件注册表签名不符，事件预测走本模组自带注入路径。");
                return;
            }

            var registered = 0;
            var skipped = new List<string>();
            foreach (var fullName in Registry.EventPredictors.Keys.ToList())
            {
                var thingsType = Things.FindType(fullName);
                if (thingsType == null || !typeof(EventModel).IsAssignableFrom(thingsType))
                {
                    skipped.Add(fullName);
                    continue;
                }
                try
                {
                    var closedMake = makeDelegate.MakeGenericMethod(thingsType);
                    var predictor = closedMake.Invoke(null, new object[] { fullName });
                    var closedRegister = register.MakeGenericMethod(thingsType);
                    closedRegister.Invoke(registry, new[] { predictor });
                    registered++;
                }
                catch (Exception ex)
                {
                    skipped.Add(fullName + "(" + ex.GetType().Name + ")");
                }
            }

            Active = registered > 0;
            Log.Info($"[RFThingsCompat] 已把 {registered} 个事件预测注册进 RandomForeseer 的注册表（由它调度与排序）。"
                + (skipped.Count > 0 ? " 未注册：" + string.Join(", ", skipped) : string.Empty));
        }
        catch (Exception ex)
        {
            Active = false;
            Log.Warn($"[RFThingsCompat] 桥接 RandomForeseer 事件注册表失败，改走自带注入路径：{ex.Message}");
        }
    }

    /// <summary>供反射闭合泛型用：生成 Func&lt;TEvent, EventOption, IReadOnlyList&lt;IHoverTip&gt;&gt;。</summary>
    private static Func<TEvent, EventOption, IReadOnlyList<IHoverTip>> MakePredictor<TEvent>(string fullName)
        where TEvent : EventModel
    {
        return (model, option) => Registry.InvokeEventPredictor(fullName, model, option);
    }
}
