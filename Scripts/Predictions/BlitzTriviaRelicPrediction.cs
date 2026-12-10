using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using Godot;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 极速模式（Blitz）商店里「尖塔琐事」新增的「琐事遗物」货位预测。
///
/// 尖塔琐事的做法（ThingsBlitzShopTriviaRelicPatch + ThingsBlitzTriviaRelicEntry）：
/// 1. 生成商店条目时，有 35% 概率（PlayerRng.Shops.NextFloat() &lt; 0.35）把某个货位换成「琐事遗物」；
/// 2. 买下时再从 6 件琐事遗物里按 Id 排序、过滤掉已拥有/配置关闭/不允许的，
///    PlayerRng.Shops.NextItem(候选) 抽一件（候选为空才走遗物袋背面兜底）。
/// 所以悬停时克隆当前 Shops 流、重放一次 NextItem，就能精确给出会拿到哪件。
///
/// 为什么要单独做：RandomForeseer 的 BlitzMerchantPrediction 只认游戏自带的 BlitzMerchantEntry 子类，
/// 遇到尖塔琐事的这个自定义条目会返回空。
/// </summary>
internal static class BlitzTriviaRelicPrediction
{
    private const string EntryTypeName = "STS2_Things.Platform.Blitz.ThingsBlitzTriviaRelicEntry";

    /// <summary>悬停的是不是极速模式的货位；是就给出会买到的遗物。</summary>
    public static bool TryBuild(Control? owner, out IReadOnlyList<IHoverTip> tips)
    {
        tips = Array.Empty<IHoverTip>();
        try
        {
            if (owner == null || !string.Equals(owner.GetType().Name, "NBlitzMerchantSlot", StringComparison.Ordinal))
            {
                return false;
            }
            var entry = Reflect.GetMember(owner, "Entry");
            if (entry == null || !string.Equals(entry.GetType().FullName, EntryTypeName, StringComparison.Ordinal))
            {
                return false;
            }
            // MerchantEntry.Player 是所有条目都有的公开属性
            if (Reflect.GetMember(entry, "Player") is not Player player)
            {
                return true;
            }
            if (Reflect.CallStatic(entry.GetType(), "GetEligibleTriviaRelics", player) is not IEnumerable<RelicModel> raw)
            {
                return true;
            }
            var eligible = raw.Where(relic => relic != null).ToList();
            if (eligible.Count == 0)
            {
                return true;
            }
            var rng = RngTools.Clone(player.PlayerRng.Shops);
            if (rng == null)
            {
                return true;
            }
            var picked = rng.NextItem<RelicModel>(eligible);
            if (picked != null)
            {
                tips = Tips.Relic(picked).ToList();
            }
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 极速模式琐事遗物预测失败：{ex.Message}");
            return false;
        }
    }
}
