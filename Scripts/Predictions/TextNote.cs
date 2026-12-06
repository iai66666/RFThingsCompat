using System;
using System.Collections.Generic;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 「只能用文字表达」的预测提示。
/// 全模组只有两处：后室「寻找出口」的剩余次数（BackroomsNote），
/// 以及鹬蚌相争「摸包溜走」会不会被伏击（本文件）。其余事件一律只用卡牌/药水/遗物提示。
/// </summary>
internal static class TextNote
{
    public static IEnumerable<IHoverTip> Create(string key, string description)
    {
        if (!LocInjector.Ensure(key, "随机数预测", description))
        {
            return Array.Empty<IHoverTip>();
        }
        var tip = new HoverTip(
            new LocString(LocInjector.TableName, key + ".title"),
            new LocString(LocInjector.TableName, key + ".description"));
        return new IHoverTip[] { tip };
    }
}
