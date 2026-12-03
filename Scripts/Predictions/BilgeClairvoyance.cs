using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 暗渠货栅（扫雷小游戏）的「透视」：把未揭开的格子覆盖层改成半透明，并让它下面的战利品/水雷图标显示出来。
///
/// 做法对齐 RandomForeseer 对原版「水晶球」的处理（RandomForeseer.OutOfCombat.Patches.CrystalSphereClairvoyancePatch：
/// 给覆盖遮罩 NCrystalSphereMask 的 SelfModulate 设 alpha=0.4）。这里因为尖塔琐事的未揭开格子
/// 压根不绘制内容（RefreshCellVisual 里先把 LootIcon 隐藏再铺覆盖层），所以除了降 alpha，
/// 还要按格子自己的数据把图标画出来，否则透过去也是空的。
///
/// 覆盖层刷新由 NBilgeSweepScreen.RefreshCellVisual(BilgeCellNode) 负责，我们在它之后统一改写视觉。
/// </summary>
internal static class BilgeClairvoyance
{
    private const float CoverAlpha = 0.4f;

    public static void Apply(Harmony harmony)
    {
        try
        {
            var screenType = Things.FindType("STS2_Things.Events.Minigames.NBilgeSweepScreen");
            var method = screenType?.GetMethod("RefreshCellVisual", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (screenType == null || method == null)
            {
                Log.Warn("[RFThingsCompat] 扫雷透视：找不到 NBilgeSweepScreen.RefreshCellVisual，跳过。");
                return;
            }
            var postfix = typeof(BilgeClairvoyance).GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic);
            harmony.Patch(method, postfix: new HarmonyMethod(postfix));
            Log.Info("[RFThingsCompat] 已挂上暗渠货栅（扫雷）透视补丁。");
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 扫雷透视补丁挂载失败：{ex.Message}");
        }
    }

    private static void Postfix(object __instance, object __0)
    {
        try
        {
            var cell = Reflect.GetMember(__0, "Cell");
            if (cell == null || Reflect.GetProperty<bool>(cell, "IsRevealed"))
            {
                return;
            }
            if (Reflect.GetMember(__0, "CoverArt") is not CanvasItem cover)
            {
                return;
            }

            var color = cover.SelfModulate;
            color.A = CoverAlpha;
            cover.SelfModulate = color;

            if (Reflect.GetMember(__0, "LootIcon") is not TextureRect lootIcon)
            {
                return;
            }

            Texture2D? texture = null;
            if (Reflect.GetProperty<bool>(cell, "IsMine"))
            {
                texture = Reflect.GetMember<Texture2D>(__instance, "_mineIcon");
            }
            else
            {
                var kind = Reflect.GetProperty(cell, "LootKind")?.ToString();
                texture = kind switch
                {
                    "GoldSmall" or "GoldMedium" => Reflect.GetMember<Texture2D>(__instance, "_goldIcon"),
                    "Potion" => Reflect.GetMember<Texture2D>(__instance, "_potionIcon"),
                    "Card" => Reflect.GetMember<Texture2D>(__instance, "_cardIcon"),
                    "CommonRelic" => Reflect.GetMember<Texture2D>(__instance, "_relicIcon"),
                    _ => null
                };
            }

            if (texture != null && lootIcon.Texture != texture)
            {
                lootIcon.Texture = texture;
            }
            if (texture != null)
            {
                lootIcon.Visible = true;
            }
        }
        catch
        {
            // 透视只是锦上添花，出错不能影响小游戏本体
        }
    }
}