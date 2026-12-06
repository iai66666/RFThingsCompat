using System;
using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 盲蟹墨水瓶「改写」的随机结果推算。
/// 源码（ThingsBlindCrabInkwell.cs:195-221）：玩家先从牌库选 1 张可改写的牌，
/// 再 CardFactory.CreateRandomCardForTransform(card, GetColorlessTransformPool(player, card), false, this.Rng)，
/// 内部只有一次 rng.NextItem（CardFactory.cs:186-190 + 192-210 再过滤稀有度 2..4、排除同 Id）。
/// 由于目标牌由玩家后选，这里对「每张候选」分别用同一个起始 Rng 克隆推算：
/// 真正只会消耗一次随机，所以对「你选的那张」给出的结果与游戏实际一致。
/// </summary>
internal static class BlindCrabRewrite
{
    public const string EventTypeName = "STS2_Things.Events.ThingsBlindCrabInkwell";

    /// <summary>单张牌改写后的结果（不含写存档的 CreateCard）。</summary>
    public static CardModel? PredictFor(EventModel model, CardModel card)
    {
        var player = model.Owner;
        if (player == null || card == null)
        {
            return null;
        }
        var eventType = model.GetType();
        if (Reflect.CallStatic(eventType, "CanRewrite", player, card) is not bool canRewrite || !canRewrite)
        {
            return null;
        }
        if (Reflect.CallStatic(eventType, "GetColorlessTransformPool", player, card) is not IEnumerable<CardModel> pool)
        {
            return null;
        }
        var candidates = pool
            .Where(c => c != null)
            .Where(c => (int)c.Rarity - 2 <= 2 && c.Id != card.Id)
            .ToList();
        if (candidates.Count == 0)
        {
            return null;
        }
        var rng = RngTools.Clone(model.Rng);
        return rng?.NextItem(candidates);
    }

    /// <summary>所有候选牌各自的结果（保持牌库顺序，未去重）。</summary>
    public static List<CardModel> PredictAll(EventModel model)
    {
        var results = new List<CardModel>();
        var player = model.Owner;
        if (player == null)
        {
            return results;
        }
        foreach (var card in Piles.Deck(player))
        {
            var target = PredictFor(model, card);
            if (target != null)
            {
                results.Add(target);
            }
        }
        return results;
    }
}

/// <summary>
/// 「刚刚在事件里点了改写，正在挑牌」的状态。
/// 只有这个状态成立时，牌库选卡界面里的悬浮才会显示「这张牌会变成什么」，
/// 避免在其它选卡界面乱出预测。
/// </summary>
internal static class PendingTransformSelection
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(180);

    public const string KindBlindCrab = "blindcrab";
    public const string KindRewire = "rewire";
    public const string KindReforge = "reforge";
    public const string KindSwapCoat = "swapcoat";

    /// <summary>通用变牌：用事件随机流克隆 + 随机数预测模组的默认变牌预测（下一张被变的结果）。</summary>
    public const string KindGenericTransform = "transform";

    private static EventModel? _model;
    private static string _kind = string.Empty;
    private static DateTime _since;

    public static void Set(EventModel model, string kind)
    {
        _model = model;
        _kind = kind;
        _since = DateTime.UtcNow;
    }

    public static void Clear()
    {
        _model = null;
        _kind = string.Empty;
    }

    public static bool TryGet(out EventModel? model, out string kind)
    {
        kind = _kind;
        return TryGet(out model);
    }

    public static bool TryGet(out EventModel? model)
    {
        model = _model;
        if (model == null)
        {
            return false;
        }
        if (DateTime.UtcNow - _since > Window || model.IsFinished)
        {
            _model = null;
            model = null;
            return false;
        }
        return true;
    }
}