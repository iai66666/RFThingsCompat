using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 补充批次：概率 / 数值型随机结果、以及「先选牌后随机」类事件。
/// 这些事件的随机点无法用「一张卡/一瓶药」一句话说完，需要算出一条链或者逐张候选算。
/// </summary>
internal static partial class EventPredictions
{
    private static void RegisterExtra()
    {
        Add<EventModel>("STS2_Things.Events.ThingsBackrooms", Backrooms);
        Add<EventModel>("STS2_Things.Events.ThingsBlindCrabInkwell", BlindCrabInkwell);
    }

    /// <summary>
    /// 后室 ·「寻找出口」。
    /// 源码（ThingsBackrooms.cs:83-109）每次搜索：先受 SearchDamage 点不可格挡伤害，再掷 Rng.NextInt(100)；
    /// 掷值 &lt; SearchChance 则成功进入出口页，否则 SearchChance += 20、下次伤害 +2。
    /// 玩家真正关心的是「还要搜几次」，所以这里把整条链一次算完（上限 10 次，几率到 110 时必成）。
    /// </summary>
    private static IEnumerable<IHoverTip> Backrooms(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "SEARCH_EXIT")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var rng = RngTools.EventRng(model);
        if (rng == null)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var chance = (int)model.DynamicVars["SearchChance"].BaseValue;
        var damage = (int)model.DynamicVars.HpLoss.BaseValue;
        var currentHp = model.Owner?.Creature?.CurrentHp ?? int.MaxValue;

        var rolls = new List<int>();
        var damages = new List<int>();
        var totalDamage = 0;
        var attempts = 0;
        var success = false;
        var wouldDie = false;

        while (attempts < 10)
        {
            attempts++;
            var roll = rng.NextInt(100);
            rolls.Add(roll);
            damages.Add(damage);
            totalDamage += damage;
            if (totalDamage >= currentHp)
            {
                wouldDie = true;
                break;
            }
            if (roll < chance)
            {
                success = true;
                break;
            }
            chance += 20;
            damage += 2;
        }

        string description;
        if (wouldDie)
        {
            description = $"还需要 {attempts} 次才能成功，但你会先倒下。";
        }
        else if (success)
        {
            description = attempts == 1 ? "下一次搜索就能成功。" : $"还需要 {attempts} 次搜索才能成功。";
        }
        else
        {
            description = "十次内都搜不出去。";
        }

        return BackroomsNote.Create(description);
    }

    /// <summary>
    /// 盲蟹墨水瓶 ·「改写」：先从牌库选 1 张可变换的非诅咒牌，再把它变成一张随机无色牌。
    /// 与原版预测模组对「变化牌组中的一张牌」的处理方式一致：把每张候选各自算出的结果**去重后逐张列成卡牌提示**
    /// （两种可能就显示两张），不写文字说明。具体推算见 BlindCrabRewrite。
    /// </summary>
    private static IEnumerable<IHoverTip> BlindCrabInkwell(EventModel model, EventOption option)
    {
        if (OptionKey(option) != "REWRITE")
        {
            return Enumerable.Empty<IHoverTip>();
        }

        var results = BlindCrabRewrite.PredictAll(model);
        if (results.Count == 0)
        {
            return Enumerable.Empty<IHoverTip>();
        }

        // 与原版一致：只列可能结果本体（去重、全部列出），不写任何文字说明。
        var distinct = results
            .Where(c => c != null)
            .DistinctBy(c => c.Id.Entry)
            .ToList();
        return Tips.Cards(distinct, model);
    }

}