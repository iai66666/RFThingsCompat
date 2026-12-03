using System.Collections.Generic;
using System.Linq;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>药水预测登记处：按药水类型全名登记。</summary>
internal static partial class PotionPredictions
{
    public static void Register()
    {
        RegisterTransformations();
    }

    internal static void Add<TPotion>(string fullName, System.Func<TPotion, IEnumerable<IHoverTip>> predictor)
        where TPotion : PotionModel
    {
        Registry.PotionPredictors[fullName] = potion =>
            potion is TPotion typed ? predictor(typed) : Enumerable.Empty<IHoverTip>();
    }
}
