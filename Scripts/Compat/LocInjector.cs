using System;
using System.Collections.Generic;
using System.Reflection;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 运行时本地化表注入：本模组是纯 DLL 模组（没有 pck），
/// 游戏只会从 res:// 下的 json 加载本地化表，所以这里把一张自己的表塞进
/// LocManager 的私有表字典，让 new LocString(表名, 键) 能取到文本。
/// 纯粹为了让「预测说明」这类文字提示可用；注入失败时所有文字提示自动降级为不显示，
/// 卡牌/药水/遗物这一类模型提示不受影响。
/// </summary>
internal static class LocInjector
{
    public const string TableName = "RFThingsCompatPrediction";

    private static readonly Dictionary<string, string> Entries = new(StringComparer.Ordinal);
    private static bool _failed;

    public static bool Ensure(string key, string title, string description)
    {
        if (_failed)
        {
            return false;
        }
        Entries[key + ".title"] = title;
        Entries[key + ".description"] = description;
        return Inject();
    }

    private static bool Inject()
    {
        try
        {
            var manager = LocManager.Instance;
            if (manager == null)
            {
                return false;
            }
            var ok = false;
            foreach (var fieldName in new[] { "_tables", "_engTables" })
            {
                var field = typeof(LocManager).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
                if (field?.GetValue(manager) is not Dictionary<string, LocTable> tables)
                {
                    continue;
                }
                tables[TableName] = new LocTable(TableName, new Dictionary<string, string>(Entries, StringComparer.Ordinal));
                ok = true;
            }
            if (!ok)
            {
                _failed = true;
                Log.Warn("[RFThingsCompat] 本地化表注入失败：找不到 LocManager 的表字典。文字类预测已停用，模型类预测不受影响。");
            }
            return ok;
        }
        catch (Exception ex)
        {
            _failed = true;
            Log.Warn($"[RFThingsCompat] 本地化表注入异常，文字类预测已停用：{ex.Message}");
            return false;
        }
    }
}
