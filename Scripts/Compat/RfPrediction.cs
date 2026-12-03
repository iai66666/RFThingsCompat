using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Logging;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 「翻译桥」：直接把尖塔琐事事件的随机结果，交给 RandomForeseer 自己的预测函数算。
///
/// RandomForeseer 对原版事件的预测几乎都是薄薄一层包装，核心算法在
/// `RandomForeseer.OutOfCombat.OutOfCombatPredictionUtils`（以及 `RandomForeseer.Common.PredictionUtils`）里，
/// 这些函数接受的是 public 类型（Player / Rng / CardModel / RelicRarity），只是类型本身是 internal，
/// 所以这里反射调用它们，而不是自己重写一遍随机重放。
///
/// 好处：随机语义、候选池、洗牌细节永远跟随机数预测模组本身一致，它升级我们自动跟着变。
/// 代价：函数签名变了就失效，所以每个入口都 try/catch，失败返回空（由调用方决定要不要自研兜底）。
/// </summary>
internal static class RfPrediction
{
    private const string AssemblyName = "RandomForeseer";
    private const string UtilsTypeName = "RandomForeseer.OutOfCombat.OutOfCombatPredictionUtils";

    private static bool _resolved;
    private static Type? _utils;

    private static Type? Utils()
    {
        if (_resolved)
        {
            return _utils;
        }
        _resolved = true;
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            _utils = assembly?.GetType(UtilsTypeName, throwOnError: false);
            if (_utils == null)
            {
                Log.Info("[RFThingsCompat] 未找到 RandomForeseer 的预测工具类，事件预测将使用自研重放。");
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 解析 RandomForeseer 预测工具失败：{ex.Message}");
        }
        return _utils;
    }

    /// <summary>
    /// 卡牌三选一：走 RandomForeseer 的 CardRewardPrediction.PredictCards，但把「奖励随机流」替换成事件自己的 Rng，
    /// 对应游戏里的 CardCreationOptions.WithRngOverride(事件 Rng)（CardReward.Populate 会用 override 代替 PlayerRng.Rewards）。
    /// 做法：用反射预填 RunPredictionContext 内部的 Rng 映射表 realRewards -> 事件 Rng 克隆。
    /// 任何一步对不上就返回空（宁可不预测，也不给错的牌）。
    /// </summary>
    public static IReadOnlyList<CardModel> CardRewardWithEventRng(Player player, int cardCount, Rng eventRng, MegaCrit.Sts2.Core.Runs.CardCreationOptions options)
    {
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            var contextType = assembly?.GetType("RandomForeseer.OutOfCombat.RunPredictionContext", throwOnError: false);
            var predictorType = assembly?.GetType("RandomForeseer.OutOfCombat.CardRewardPrediction", throwOnError: false);
            if (contextType == null || predictorType == null)
            {
                Log.Warn("[RFThingsCompat] 卡牌奖励预测桥：找不到 RandomForeseer 的 RunPredictionContext / CardRewardPrediction。");
                return Array.Empty<CardModel>();
            }
            var context = Activator.CreateInstance(contextType, new object?[] { player });
            var mapField = contextType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .FirstOrDefault(f => f.FieldType.Name == "RunPredictionRngMap");
            var map = mapField?.GetValue(context);
            var copiesField = map?.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
                .FirstOrDefault(f => typeof(System.Collections.IDictionary).IsAssignableFrom(f.FieldType));
            if (copiesField?.GetValue(map) is not System.Collections.IDictionary copies)
            {
                Log.Warn("[RFThingsCompat] 卡牌奖励预测桥：拿不到 RunPredictionRngMap 的映射表。");
                return Array.Empty<CardModel>();
            }
            copies[player.PlayerRng.Rewards] = eventRng;

            var predict = predictorType.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "PredictCards"
                    && m.GetParameters().Length >= 3
                    && m.GetParameters()[0].ParameterType == contextType);
            if (predict == null)
            {
                Log.Warn("[RFThingsCompat] 卡牌奖励预测桥：找不到 PredictCards(RunPredictionContext, ...) 重载。");
                return Array.Empty<CardModel>();
            }
            var result = predict.Invoke(null, new object?[] { context, cardCount, options, null, null });
            return result as IReadOnlyList<CardModel> ?? (IReadOnlyList<CardModel>)Array.Empty<CardModel>();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 调用 RandomForeseer 卡牌奖励预测失败：{ex.Message}");
            return Array.Empty<CardModel>();
        }
    }


    /// <summary>单张牌的默认变牌结果（RandomForeseer.PredictionUtils.PredictTransformResult）。</summary>
    public static CardModel? TransformResultFor(CardModel card, Rng rng)
    {
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            var utils = assembly?.GetType("RandomForeseer.Common.PredictionUtils", throwOnError: false);
            var method = utils?.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "PredictTransformResult" && m.GetParameters().Length == 3);
            return method?.Invoke(null, new object?[] { card, rng, false }) as CardModel;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 调用 RandomForeseer.PredictTransformResult 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>随机诅咒（OutOfCombatPredictionUtils.PredictCurses，用玩家奖励流）。</summary>
    public static IReadOnlyList<CardModel> Curses(Player player, int count)
    {
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            var contextType = assembly?.GetType("RandomForeseer.OutOfCombat.RunPredictionContext", throwOnError: false);
            var utils = assembly?.GetType(UtilsTypeName, throwOnError: false);
            if (contextType == null || utils == null)
            {
                return Array.Empty<CardModel>();
            }
            var context = Activator.CreateInstance(contextType, new object?[] { player });
            var method = utils.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == "PredictCurses" && m.GetParameters().Length == 3);
            var result = method?.Invoke(null, new object?[] { context, count, Clone(player.PlayerRng.Rewards) });
            return result as IReadOnlyList<CardModel> ?? (IReadOnlyList<CardModel>)Array.Empty<CardModel>();
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 调用 RandomForeseer 诅咒预测失败：{ex.Message}");
            return Array.Empty<CardModel>();
        }
    }

    private static Rng? Clone(Rng? rng)
    {
        return rng == null ? null : new Rng(rng.ToSerializable());
    }

    private static object? Call(string method, Type[] signature, params object?[] args)
    {
        var utils = Utils();
        if (utils == null)
        {
            return null;
        }
        try
        {
            var target = utils.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                .FirstOrDefault(m => m.Name == method
                    && m.GetParameters().Length == signature.Length
                    && m.GetParameters().Select(p => p.ParameterType).SequenceEqual(signature));
            return target?.Invoke(null, args);
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 调用 RandomForeseer.{method} 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>原版「变化牌组中的一张牌」：每张可变换牌各自算一次结果并去重。</summary>
    public static IReadOnlyList<CardModel> DistinctDeckTransformResults(Player player, Rng rng)
    {
        var result = Call(
            "PredictDistinctDeckTransformResults",
            new[] { typeof(Player), typeof(Rng), typeof(int), typeof(IEnumerable<CardModel>) },
            player, rng, 0, null);
        return result as IReadOnlyList<CardModel> ?? (IReadOnlyList<CardModel>)Array.Empty<CardModel>();
    }


    /// <summary>按 StableShuffle 洗牌后升级 N 张牌（对应「随机升级若干张」类遗物/事件）。</summary>
    public static IReadOnlyList<CardModel> UpgradeByStableShuffle(Player player, int count, Func<CardModel, bool> filter, Rng rng)
    {
        var result = Call(
            "PredictUpgradedDeckCards",
            new[] { typeof(Player), typeof(int), typeof(Func<CardModel, bool>), typeof(Rng) },
            player, count, filter, rng);
        return result as IReadOnlyList<CardModel> ?? (IReadOnlyList<CardModel>)Array.Empty<CardModel>();
    }


    /// <summary>按稀有度从遗物抓袋队首取 N 件（遗物抓袋在开局就洗好，取队首是确定性的）。</summary>
    public static IReadOnlyList<RelicModel> RelicRewards(Player player, params RelicRarity[] rarities)
    {
        return RelicRewards(player, (Func<RelicModel, bool>?)null, rarities);
    }

    public static IReadOnlyList<RelicModel> RelicRewards(Player player, Func<RelicModel, bool>? filter, params RelicRarity[] rarities)
    {
        var result = Call(
            "PredictRelicRewards",
            new[] { typeof(Player), typeof(IEnumerable<RelicRarity>), typeof(Func<RelicModel, bool>) },
            player, rarities, filter);
        return result as IReadOnlyList<RelicModel> ?? (IReadOnlyList<RelicModel>)Array.Empty<RelicModel>();
    }
}