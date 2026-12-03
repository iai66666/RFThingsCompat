using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using RFThingsCompat.Scripts.Compat;
using RFThingsCompat.Scripts.Predictions;

namespace RFThingsCompat.Scripts;

/// <summary>
/// 模组入口：只做三件事——打补丁、登记预测器、写日志。
/// 本模组不注册任何游戏内容（卡牌/药水/事件），只给「尖塔：琐事」的随机内容补上预测。
/// </summary>
[ModInitializer(nameof(Init))]
public static class Entry
{
    public const string ModId = "RFThingsCompat";

    public static readonly Harmony Harmony = new($"sts2.mod.{ModId}");

    public static void Init()
    {
        try
        {
            Harmony.PatchAll(Assembly.GetExecutingAssembly());

            // 小游戏「透视」类补丁（需要运行时才知道的类型，单独挂）
            BilgeClairvoyance.Apply(Harmony);
            PlinkoLandingPreview.Apply(Harmony);

            // 预测器登记（内容实现分散在 Predictions 目录，聚合到一张表）
            Registry.RegisterAll();

            Log.Info($"[{ModId}] 初始化完成：已登记事件预测 {Registry.EventCount} 项、卡牌预测 {Registry.CardCount} 项、药水预测 {Registry.PotionCount} 项。");
            Log.Info(RfBridge.DescribeAvailability());
            Log.Info($"[{ModId}] {Registry.Diagnose()}");
        }
        catch (Exception ex)
        {
            Log.Error($"[{ModId}] 初始化失败: {ex}");
        }
    }
}