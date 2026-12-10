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

    /// <summary>
    /// RandomForeseer 0.18.2 把 PredictionHoverTipFactory 从 RandomForeseer.Common.HoverTips
    /// 移到了 RandomForeseer.HoverTips；这里两个都认，兼容旧版。
    /// </summary>
    private static readonly string[] FactoryTypeNames =
    {
        "RandomForeseer.HoverTips.PredictionHoverTipFactory",
        "RandomForeseer.Common.HoverTips.PredictionHoverTipFactory"
    };

    private static bool _probed;
    private static Type? _factoryType;
    private static MethodInfo? _card;
    private static MethodInfo? _cardBundle;
    private static Type? _bundleKindType;
    private static readonly System.Collections.Generic.HashSet<string> _iconWarned = new(StringComparer.Ordinal);
    private static readonly System.Collections.Generic.HashSet<string> _iconPatched = new(StringComparer.Ordinal);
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

    /// <summary>
    /// 补遗物图标。RandomForeseer 生成遗物预测提示时取的是 <c>relic.Icon</c>（atlas 小图），
    /// 尖塔琐事的遗物走 mod pck 里的 atlas sprite，取不到时提示框就只剩文字。
    /// 注意 <c>HoverTip</c> 是 <c>record struct</c>：提示以 IHoverTip 装箱传递，
    /// 必须把字段写回**装箱实例**（FieldInfo.SetValue(boxedTip, ...)），拆箱改副本是无效的。
    /// 取图顺序：Icon → BigIcon → IconOutline → 直接 ResourceLoader 读若干候选路径。
    /// </summary>
    private static void EnsureRelicIcon(MegaCrit.Sts2.Core.HoverTips.IHoverTip tip, MegaCrit.Sts2.Core.Models.RelicModel relic)
    {
        try
        {
            var field = typeof(MegaCrit.Sts2.Core.HoverTips.HoverTip)
                .GetField("<Icon>k__BackingField", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (field == null)
            {
                return;
            }
            if (field.GetValue(tip) is Godot.Texture2D)
            {
                return;
            }
            var icon = SafeTexture(() => relic.Icon)
                ?? SafeTexture(() => relic.BigIcon)
                ?? SafeTexture(() => relic.IconOutline)
                ?? LoadRelicTexture(relic.Id.Entry);
            if (icon == null)
            {
                if (_iconWarned.Add(relic.Id.Entry))
                {
                    Log.Warn("[RFThingsCompat] 遗物预测提示取不到图标：" + relic.Id.Entry + "（Icon/BigIcon/IconOutline/候选路径均为空）");
                }
                return;
            }
            // 装箱值类型：直接对装箱实例写字段才会生效
            field.SetValue(tip, icon);
            if (_iconPatched.Add(relic.Id.Entry))
            {
                Log.Info("[RFThingsCompat] 已补遗物预测图标：" + relic.Id.Entry);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("[RFThingsCompat] 补遗物图标失败：" + ex.Message);
        }
    }

    /// <summary>按若干可能路径直接读贴图（mod 资源挂载方式不同，多试几个）。</summary>
    private static Godot.Texture2D? LoadRelicTexture(string entry)
    {
        var id = (entry ?? string.Empty).ToLowerInvariant();
        if (id.Length == 0)
        {
            return null;
        }
        string[] candidates =
        {
            "res://images/atlases/relic_atlas.sprites/" + id + ".tres",
            "res://images/relics/" + id + "_packed.png",
            "res://images/relics/" + id + ".png",
            "res://images/atlases/relic_outline_atlas.sprites/" + id + ".tres"
        };
        foreach (var path in candidates)
        {
            try
            {
                if (!Godot.ResourceLoader.Exists(path))
                {
                    continue;
                }
                var loaded = Godot.ResourceLoader.Load<Godot.Texture2D>(path, null, Godot.ResourceLoader.CacheMode.Reuse);
                if (loaded != null)
                {
                    return loaded;
                }
            }
            catch
            {
            }
        }
        return null;
    }

    private static Godot.Texture2D? SafeTexture(Func<Godot.Texture2D?> read)
    {
        try
        {
            return read();
        }
        catch
        {
            return null;
        }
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
            // 0.18.2 起实现程序集是 RandomForeseer（外层还有个 RandomForeseer.Loader），
            // 所以不按程序集名挑，直接在所有已加载程序集里找这两个类型名。
            Type? type = null;
            var foundAssembly = false;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                var name = assembly.GetName().Name ?? string.Empty;
                if (!name.StartsWith(AssemblyName, StringComparison.Ordinal))
                {
                    continue;
                }
                foundAssembly = true;
                foreach (var candidate in FactoryTypeNames)
                {
                    type = assembly.GetType(candidate, throwOnError: false);
                    if (type != null)
                    {
                        break;
                    }
                }
                if (type != null)
                {
                    break;
                }
            }
            if (type == null)
            {
                Log.Warn(foundAssembly
                    ? "[RFThingsCompat] 找到 RandomForeseer，但没有 PredictionHoverTipFactory（" + string.Join(" / ", FactoryTypeNames) + "）；改用游戏自带提示外观。"
                    : "[RFThingsCompat] 未找到 RandomForeseer 程序集；改用游戏自带提示外观。");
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
                    EnsureRelicIcon(tip, relic);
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
