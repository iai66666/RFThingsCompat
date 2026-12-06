using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>卡牌预测登记处：按卡牌类型全名登记，返回这张卡在战斗里会随机到什么。</summary>
internal static partial class CardPredictions
{
    public static void Register()
    {
        RegisterCostRandomizers();
        RegisterDrawTriggers();
        RegisterThings3Cards();
    }

    internal static void Add<TCard>(string fullName, System.Func<TCard, IEnumerable<IHoverTip>> predictor)
        where TCard : CardModel
    {
        Registry.CardPredictors[fullName] = card =>
            card is TCard typed ? predictor(typed) : Enumerable.Empty<IHoverTip>();
    }
}
