using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Random;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>随机流工具：克隆真实 Rng 后重放，和游戏真正执行时用同一套调用。</summary>
internal static class RngTools
{
    /// <summary>克隆一个 Rng（游戏自己存读档用的同一条路径：ToSerializable -> new Rng）。</summary>
    public static Rng? Clone(Rng? rng)
    {
        return rng == null ? null : new Rng(rng.ToSerializable());
    }

    /// <summary>事件自己的 RNG（每个事件独立，克隆后重放即可得到精确结果）。</summary>
    public static Rng? EventRng(EventModel model)
    {
        return Clone(model?.Rng);
    }
}

/// <summary>玩家卡堆相关的常用取数。</summary>
internal static class Piles
{
    public static IReadOnlyList<CardModel> Hand(Player? player)
    {
        return player == null
            ? (IReadOnlyList<CardModel>)System.Array.Empty<CardModel>()
            : PileTypeExtensions.GetPile(PileType.Hand, player).Cards.ToList();
    }

    public static IReadOnlyList<CardModel> Deck(Player? player)
    {
        return player?.Deck.Cards.ToList() ?? (IReadOnlyList<CardModel>)System.Array.Empty<CardModel>();
    }
}
