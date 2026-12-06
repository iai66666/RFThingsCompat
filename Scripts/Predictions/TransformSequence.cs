using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 「一次变 N 张」的变牌序列预测。
///
/// 两个要点：
/// 1. 每一张都消耗一次 <c>NextItem</c>，所以这里用**同一个克隆流**连续算 N 次，第 1/2/3 张取到的随机数各不相同。
/// 2. 同一批变牌里，**已经变出来的结果不会再出现**（否则两张会变成同一张）。
///    因此逐张推进时把"前几张已经产出的牌"从变牌池里排除；被排除后这一张会变出什么，就是这里给出的结果。
///    变牌池本身用游戏自己的 <c>CardFactory.GetDefaultTransformationOptions</c>，不自己拼。
/// </summary>
internal static class TransformSequence
{
    /// <summary>一张源牌的预测：源牌 Id + 变出来的牌。</summary>
    internal readonly record struct Entry(string SourceId, CardModel Result);

    /// <summary>按事件规则给出候选牌与本次最多变几张。</summary>
    public static (List<CardModel> Candidates, int Count) Plan(EventModel model, string typeName)
    {
        var player = model.Owner;
        if (player == null)
        {
            return (new List<CardModel>(), 0);
        }
        var deck = player.Deck.Cards.ToList();
        switch (typeName)
        {
            case "STS2_Things.Events.ThingsHalfStarryNight":
            {
                var candidates = deck.Where(card => card.IsTransformable).ToList();
                return (candidates, Math.Min(2, Math.Max(1, candidates.Count)));
            }
            case "STS2_Things.Events.ThingsOpenSeaWindow":
            {
                var candidates = deck
                    .Where(card => card.Rarity != MegaCrit.Sts2.Core.Entities.Cards.CardRarity.Basic && card.IsTransformable)
                    .ToList();
                return (candidates, Math.Min(3, Math.Max(1, candidates.Count)));
            }
            case "STS2_Things.Events.ThingsMoonphaseWell":
            {
                var basics = deck
                    .Where(card => card.Rarity == MegaCrit.Sts2.Core.Entities.Cards.CardRarity.Basic && card.IsTransformable)
                    .ToList();
                if (basics.Count > 0)
                {
                    return (basics, Math.Min(2, basics.Count));
                }
                var any = deck.Where(card => card.IsTransformable).ToList();
                return (any, any.Count > 0 ? 1 : 0);
            }
            default:
                return (new List<CardModel>(), 0);
        }
    }

    /// <summary>逐张推进的变牌结果（已排除前几张产出的牌）。</summary>
    public static List<Entry> Predict(EventModel model, string typeName)
    {
        var predicted = new List<Entry>();
        var plan = Plan(model, typeName);
        if (plan.Count <= 0 || plan.Candidates.Count == 0)
        {
            return predicted;
        }
        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return predicted;
        }

        var produced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var source in plan.Candidates.Take(plan.Count))
        {
            var full = CardFactory.GetDefaultTransformationOptions(source, false)
                .Where(card => card != null)
                .ToList();
            if (full.Count == 0)
            {
                continue;
            }
            var pool = full.Where(card => !produced.Contains(card.Id.Entry)).ToList();
            if (pool.Count == 0)
            {
                pool = full;
            }
            var picked = rng.NextItem<CardModel>(pool);
            if (picked == null)
            {
                continue;
            }
            produced.Add(picked.Id.Entry);
            predicted.Add(new Entry(source.Id.Entry, picked));
        }
        return predicted;
    }

    /// <summary>只取结果牌（选项层用）。</summary>
    public static List<CardModel> Results(EventModel model, string typeName)
    {
        return Predict(model, typeName).Select(entry => entry.Result).ToList();
    }
}
