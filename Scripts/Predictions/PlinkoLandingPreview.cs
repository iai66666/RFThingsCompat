using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using RFThingsCompat.Scripts.Compat;

namespace RFThingsCompat.Scripts.Predictions;

/// <summary>
/// 古林落籽盘（弹珠）局内落点预览：鼠标停在某个投落点时，高亮"现在从这点投下去会进的槽"。
/// 三点约束：
/// 1) 不自己画：Godot 的 _Draw 是引擎虚方法，Harmony 不允许补丁；改为把目标 PlinkoBin.Flash 设为 1，
///    让屏幕自己的绘制逻辑把它画成发光圈。
/// 2) 不在 Create 里连信号：那时屏幕还没进场景树（GetTree() 为 null）；改为登记屏幕 + 初始化时连一次的
///    SceneTree.ProcessFrame 统一驱动。
/// 3) 不重写物理：克隆同种子小游戏，用它自己的 TryDropSeed + StepUntilBallLands 求落槽。
/// </summary>
internal static class PlinkoLandingPreview
{
    private const int MaxTicks = 900;
    private const int SlotCount = 7;
    private const float SlotBaseX = 75f;
    private const float SlotStepX = 80f;
    private const float SlotHitHalfWidth = 34f;
    private const float SlotMinY = -40f;
    private const float SlotMaxY = 90f;

    private sealed class Prediction
    {
        public int State;
        public int DropsUsed;
        public int LastSelectedSlot;
        public readonly List<int> History = new();
        public readonly Dictionary<int, int> Landing = new();
    }

    private static readonly List<Control> Screens = new();
    private static readonly Dictionary<object, Prediction> Predictions = new();
    private static readonly Dictionary<Control, int> FlashedBin = new();
    private static bool _failed;

    public static void Apply(Harmony harmony)
    {
        try
        {
            var screenType = Things.FindType("STS2_Things.Events.Minigames.NForestPlinkoScreen");
            var create = screenType?.GetMethod("Create", BindingFlags.Static | BindingFlags.Public);
            if (screenType == null || create == null)
            {
                Log.Warn("[RFThingsCompat] 弹珠落点预览：找不到 NForestPlinkoScreen.Create，跳过。");
                return;
            }
            var postfix = typeof(PlinkoLandingPreview).GetMethod(nameof(OnCreated), BindingFlags.Static | BindingFlags.NonPublic);
            harmony.Patch(create, postfix: new HarmonyMethod(postfix));

            if (Engine.GetMainLoop() is not SceneTree tree)
            {
                Log.Warn("[RFThingsCompat] 弹珠落点预览：拿不到 SceneTree，落点预览不可用。");
                return;
            }
            tree.Connect(SceneTree.SignalName.ProcessFrame, Callable.From(new Action(OnFrame)));
            Log.Info("[RFThingsCompat] 已挂上古林落籽盘（弹珠）落点预览补丁。");
        }
        catch (Exception ex)
        {
            Log.Warn($"[RFThingsCompat] 弹珠落点预览补丁挂载失败：{ex.Message}");
        }
    }

    private static void OnCreated(object __result)
    {
        if (__result is Control screen)
        {
            Screens.Add(screen);
        }
    }

    private static void OnFrame()
    {
        if (_failed || Screens.Count == 0)
        {
            return;
        }
        for (var i = Screens.Count - 1; i >= 0; i--)
        {
            var screen = Screens[i];
            if (!GodotObject.IsInstanceValid(screen) || screen.GetTree() == null)
            {
                Screens.RemoveAt(i);
                FlashedBin.Remove(screen);
                continue;
            }
            Tick(screen);
        }
    }

    private static void Tick(Control screen)
    {
        try
        {
            // 注意：屏幕把实例存在私有字段 _minigame 里，公开属性 Minigame 未必被赋值 —— 两个都试。
            var minigame = Reflect.GetField(screen, "_minigame") ?? Reflect.GetMember(screen, "Minigame");
            if (minigame == null)
            {
                return;
            }
            if (!Predictions.TryGetValue(minigame, out var prediction))
            {
                prediction = new Prediction { State = int.MinValue };
                Predictions[minigame] = prediction;
            }

            var dropsUsed = Reflect.GetProperty<int>(minigame, "DropsUsed");
            var selectedSlot = Reflect.GetProperty<int>(minigame, "SelectedSlot");
            if (dropsUsed > prediction.DropsUsed)
            {
                // 玩家又投了一颗：把「投之前选中的落口」记进历史，重放时才和真实随机流一致
                for (var k = prediction.DropsUsed; k < dropsUsed; k++)
                {
                    prediction.History.Add(prediction.LastSelectedSlot >= 0 ? prediction.LastSelectedSlot : selectedSlot);
                }
                prediction.Landing.Clear();
            }
            prediction.DropsUsed = dropsUsed;
            prediction.LastSelectedSlot = selectedSlot;

            var state = dropsUsed;
            if (state != prediction.State)
            {
                prediction.Landing.Clear();
                prediction.State = state;
            }
            if (prediction.Landing.Count == 0)
            {
                PredictAll(minigame, prediction);
            }

            if (Reflect.GetMember(minigame, "Bins") is not System.Collections.IEnumerable bins)
            {
                return;
            }
            var binList = new List<object>();
            foreach (var bin in bins)
            {
                if (bin != null)
                {
                    binList.Add(bin);
                }
            }

            if (FlashedBin.TryGetValue(screen, out var previous) && previous >= 0 && previous < binList.Count)
            {
                Reflect.SetMember(binList[previous], "Flash", 0f);
            }
            FlashedBin[screen] = -1;

            var slot = HoveredSlot(screen, minigame);
            if (slot < 0 || !prediction.Landing.TryGetValue(slot, out var target) || target < 0 || target >= binList.Count)
            {
                screen.QueueRedraw();
                return;
            }

            Reflect.SetMember(binList[target], "Flash", 1f);
            FlashedBin[screen] = target;
            screen.QueueRedraw();
        }
        catch (Exception ex)
        {
            _failed = true;
            Log.Warn($"[RFThingsCompat] 弹珠落点预览失败，已停用：{ex.Message}");
        }
    }

    /// <summary>
    /// 先问屏幕自己：它给每个落口都挂了 hover 命中框（_hoverHitboxes），鼠标落在哪个框里就是哪个落口；
    /// 取不到时退回 <c>Minigame.SelectedSlot</c>（屏幕顶部那枚种子所在的位置），最后才用坐标估算。
    /// </summary>
    private static int HoveredSlot(Control screen, object minigame)
    {
        try
        {
            if (Reflect.GetField(screen, "_hoverHitboxes") is System.Collections.IEnumerable raw)
            {
                var boxes = new List<Control>();
                foreach (var item in raw)
                {
                    if (item is Control control)
                    {
                        boxes.Add(control);
                    }
                }
                if (boxes.Count == SlotCount)
                {
                    var globalMouse = screen.GetGlobalMousePosition();
                    for (var i = 0; i < boxes.Count; i++)
                    {
                        if (GodotObject.IsInstanceValid(boxes[i]) && boxes[i].GetGlobalRect().HasPoint(globalMouse))
                        {
                            return i;
                        }
                    }
                }
            }

            var selected = Reflect.GetProperty<int>(minigame, "SelectedSlot");
            if (selected >= 0 && selected < SlotCount)
            {
                return selected;
            }
        }
        catch
        {
        }
        return HoveredSlotByCoordinates(screen);
    }

    private static int HoveredSlotByCoordinates(Control screen)
    {
        var mouse = screen.GetLocalMousePosition();
        if (mouse.Y < SlotMinY || mouse.Y > SlotMaxY)
        {
            return -1;
        }
        var best = -1;
        var bestDistance = float.MaxValue;
        for (var i = 0; i < SlotCount; i++)
        {
            var distance = MathF.Abs(mouse.X - (SlotBaseX + i * SlotStepX));
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }
        return bestDistance <= SlotHitHalfWidth ? best : -1;
    }

    private static void PredictAll(object minigame, Prediction prediction)
    {
        var type = minigame.GetType();
        var owner = Reflect.GetMember(minigame, "Owner") as MegaCrit.Sts2.Core.Entities.Players.Player;
        var maxDrops = Reflect.GetProperty<int>(minigame, "MaxDrops");
        if (owner == null)
        {
            return;
        }

        var tryDrop = type.GetMethod("TryDropSeed", BindingFlags.Instance | BindingFlags.Public);
        var step = type.GetMethod("StepUntilBallLands", BindingFlags.Instance | BindingFlags.Public);
        var activeBallProp = type.GetProperty("ActiveBall", BindingFlags.Instance | BindingFlags.Public);
        if (tryDrop == null || step == null || activeBallProp == null)
        {
            return;
        }

        for (var slot = 0; slot < SlotCount; slot++)
        {
            try
            {
                // 关键：必须从「事件开局的那条初始随机流」重建，才能得到和现场一致的盘面
                // （构造函数里的 BuildBoard 会消耗随机数；直接克隆场上的 rng 会造出另一个盘面）。
                var cloneRng = CreateInitialRng(owner, maxDrops);
                if (cloneRng == null)
                {
                    return;
                }
                var clone = Activator.CreateInstance(type, new object?[] { owner, cloneRng, maxDrops });
                if (clone == null)
                {
                    return;
                }

                // 重放玩家已经投过的落点，把随机流推进到与现场相同的状态
                foreach (var used in prediction.History)
                {
                    tryDrop.Invoke(clone, new object?[] { (int?)used });
                    step.Invoke(clone, new object?[] { MaxTicks });
                }

                tryDrop.Invoke(clone, new object?[] { (int?)slot });
                step.Invoke(clone, new object?[] { MaxTicks });
                var ball = activeBallProp.GetValue(clone);
                if (ball == null)
                {
                    continue;
                }
                var bin = Reflect.GetProperty<int>(ball, "LastBinIndex");
                if (bin >= 0)
                {
                    prediction.Landing[slot] = bin;
                }
            }
            catch
            {
            }
        }
    }

    /// <summary>调用事件自己的 CreateLocalMinigameRng，拿到与开局完全相同的一条随机流。</summary>
    private static MegaCrit.Sts2.Core.Random.Rng? CreateInitialRng(MegaCrit.Sts2.Core.Entities.Players.Player owner, int maxDrops)
    {
        var eventType = Things.FindType("STS2_Things.Events.ThingsForestPlinko");
        return Reflect.CallStatic(eventType, "CreateLocalMinigameRng", owner, maxDrops) as MegaCrit.Sts2.Core.Random.Rng;
    }

}
