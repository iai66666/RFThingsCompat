using System.Collections.Generic;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 「后室 · 寻找出口」专用文本提示。
/// 这是全模组唯一允许出现的文字：该选项的结果是「还要搜几次」，没有任何卡牌/药水/遗物可以承载。
/// 其余事件一律只用模型提示表达。
/// </summary>
internal static class BackroomsNote
{
    private const string Key = "THINGS_BACKROOMS_SEARCH_CHAIN";

    public static IEnumerable<IHoverTip> Create(string description)
    {
        if (!LocInjector.Ensure(Key, "随机数预测", description))
        {
            return System.Array.Empty<IHoverTip>();
        }
        var tip = new HoverTip(
            new LocString(LocInjector.TableName, Key + ".title"),
            new LocString(LocInjector.TableName, Key + ".description"));
        return new IHoverTip[] { tip };
    }
}
