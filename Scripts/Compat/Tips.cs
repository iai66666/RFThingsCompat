using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace RFThingsCompat.Scripts.Compat;

/// <summary>
/// 预测结果 -> 悬浮提示的统一出口。
/// 只产出模型类提示（卡牌 / 药水 / 遗物）：这是本模组唯一的展示方式。
/// 唯一的文字提示在 Predictions/BackroomsNote.cs（后室用）。
/// </summary>
internal static class Tips
{
    public static IEnumerable<IHoverTip> Cards(IEnumerable<CardModel?> cards, AbstractModel? source = null, bool isDimmed = false)
    {
        var list = cards.Where(card => card != null).Select(card => card!).ToList();
        if (list.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }
        // 多张卡必须打包成一个提示：游戏在同一提示组里只画一张"单卡提示"，分开给会只剩一张可见。
        if (list.Count > 1)
        {
            var bundle = RfBridge.CardBundle(list, source);
            if (bundle != null)
            {
                return new[] { bundle };
            }
        }
        var result = new List<IHoverTip>();
        foreach (var card in list)
        {
            var tip = RfBridge.Card(card, isDimmed, source);
            if (tip != null)
            {
                result.Add(tip);
            }
        }
        return result;
    }

    public static IEnumerable<IHoverTip> Card(CardModel? card, AbstractModel? source = null, bool isDimmed = false)
    {
        return card == null ? Enumerable.Empty<IHoverTip>() : Cards(new[] { card }, source, isDimmed);
    }

    public static IEnumerable<IHoverTip> Potions(IEnumerable<PotionModel?> potions)
    {
        var result = new List<IHoverTip>();
        foreach (var potion in potions)
        {
            var tip = RfBridge.Potion(potion!);
            if (tip != null)
            {
                result.Add(tip);
            }
        }
        return result;
    }

    public static IEnumerable<IHoverTip> Potion(PotionModel? potion)
    {
        return potion == null ? Enumerable.Empty<IHoverTip>() : Potions(new[] { potion });
    }

    public static IEnumerable<IHoverTip> Relics(IEnumerable<RelicModel?> relics)
    {
        var result = new List<IHoverTip>();
        foreach (var relic in relics)
        {
            if (relic != null)
            {
                result.AddRange(RfBridge.Relic(relic));
            }
        }
        return result;
    }

    public static IEnumerable<IHoverTip> Relic(RelicModel? relic)
    {
        return relic == null ? Enumerable.Empty<IHoverTip>() : Relics(new[] { relic });
    }
}
