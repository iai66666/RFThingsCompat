using System;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Logging;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 与 RandomForeseer（随机数预测）的软桥接。
/// 本模组不硬引用它：RandomForeseer 的类型几乎全是 internal，
/// 这里按程序集名找到 PredictionHoverTipFactory，用反射生成与它完全同款的预测悬浮提示。
/// 找不到时退回游戏自带的 HoverTipFactory，功能不受影响，只是外观不同。
/// </summary>
internal static class RfBridge
{
    public const string AssemblyName = "RandomForeseer";

    private const string FactoryTypeName = "RandomForeseer.Common.HoverTips.PredictionHoverTipFactory";

    private static bool _probed;
    private static Type? _factoryType;
    private static MethodInfo? _card;
    private static MethodInfo? _cardBundle;
    private static Type? _bundleKindType;
    private static MethodInfo? _potion;
    private static MethodInfo? _relic;

    public static bool Available => FactoryType() != null;

    public static string DescribeAvailability()
    {
        if (Available)
        {
            return "已接入 RandomForeseer 的预测提示外观（PredictionHoverTipFactory）。";
        }
        return "未检测到 RandomForeseer 的 PredictionHoverTipFactory，使用游戏自带悬浮提示外观；功能不受影响。";
    }

    private static Type? FactoryType()
    {
        if (_probed)
        {
            return _factoryType;
        }
        _probed = true;
        try
        {
            var assembly = AppDomain.CurrentDomain.GetAssemblies()
                .FirstOrDefault(a => string.Equals(a.GetName().Name, AssemblyName, StringComparison.Ordinal));
            if (assembly == null)
            {
                return null;
            }
            var type = assembly.GetType(FactoryTypeName, throwOnError: false);
            if (type == null)
            {
                Log.Warn($"[RFThingsCompat] 找到 {AssemblyName}，但没有 {FactoryTypeName}；改用游戏自带提示外观。");
                return null;
            }
            _factoryType = type;
            _card = type.GetMethod("Card", BindingFlags.Public | BindingFlags.Static);
            _cardBundle = type.GetMethod("CardBundle", BindingFlags.Public | BindingFlags.Static);
            _bundleKindType = _cardBundle?.GetParameters()
                .Select(parameter => parameter.ParameterType)
                .FirstOrDefault(t => t.IsEnum);
            _potion = type.GetMethod("Potion", BindingFlags.Public | BindingFlags.Static);
            _relic = type.GetMethod("Relic", BindingFlags.Public | BindingFlags.Static);
            return _factoryType;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 探测 RandomForeseer 失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// 多张卡的预测提示：必须用 RandomForeseer 的 CardBundle（一个提示里装多张卡），
    /// 因为游戏只把单张卡提示按「一张」渲染，多张单卡提示在同一个提示组里只会看到一张。
    /// </summary>
    public static MegaCrit.Sts2.Core.HoverTips.IHoverTip? CardBundle(
        System.Collections.Generic.IReadOnlyList<MegaCrit.Sts2.Core.Models.CardModel> cards,
        MegaCrit.Sts2.Core.Models.AbstractModel? source = null)
    {
        FactoryType();
        if (_cardBundle == null || _bundleKindType == null || cards == null || cards.Count == 0)
        {
            return null;
        }
        try
        {
            var kind = Enum.ToObject(_bundleKindType, 0);
            return _cardBundle.Invoke(null, new object?[] { cards, kind, false, source }) as MegaCrit.Sts2.Core.HoverTips.IHoverTip;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 生成多卡预测提示失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>卡牌预测提示。source 一般传触发它的模型（事件/卡牌），可为 null。</summary>
    public static MegaCrit.Sts2.Core.HoverTips.IHoverTip? Card(MegaCrit.Sts2.Core.Models.CardModel card, bool isDimmed = false, MegaCrit.Sts2.Core.Models.AbstractModel? source = null)
    {
        FactoryType();
        if (_card != null && card != null)
        {
            try
            {
                return _card.Invoke(null, new object?[] { card, isDimmed, source }) as MegaCrit.Sts2.Core.HoverTips.IHoverTip;
            }
            catch (Exception ex)
            {
                Log.Warn($"[RFThingsCompat] 生成预测卡牌提示失败：{ex.Message}");
            }
        }
        return card == null ? null : MegaCrit.Sts2.Core.HoverTips.HoverTipFactory.FromCard(card);
    }

    public static MegaCrit.Sts2.Core.HoverTips.IHoverTip? Potion(MegaCrit.Sts2.Core.Models.PotionModel potion)
    {
        FactoryType();
        if (_potion != null && potion != null)
        {
            try
            {
                return _potion.Invoke(null, new object?[] { potion }) as MegaCrit.Sts2.Core.HoverTips.IHoverTip;
            }
            catch (Exception ex)
            {
                Log.Warn($"[RFThingsCompat] 生成预测药水提示失败：{ex.Message}");
            }
        }
        return potion == null ? null : MegaCrit.Sts2.Core.HoverTips.HoverTipFactory.FromPotion(potion);
    }

    public static System.Collections.Generic.IEnumerable<MegaCrit.Sts2.Core.HoverTips.IHoverTip> Relic(MegaCrit.Sts2.Core.Models.RelicModel relic)
    {
        FactoryType();
        if (_relic != null && relic != null)
        {
            try
            {
                var tip = _relic.Invoke(null, new object?[] { relic }) as MegaCrit.Sts2.Core.HoverTips.IHoverTip;
                if (tip != null)
                {
                    return new[] { tip };
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[RFThingsCompat] 生成预测遗物提示失败：{ex.Message}");
            }
        }
        return relic == null
            ? Array.Empty<MegaCrit.Sts2.Core.HoverTips.IHoverTip>()
            : MegaCrit.Sts2.Core.HoverTips.HoverTipFactory.FromRelic(relic).ToArray();
    }
}
