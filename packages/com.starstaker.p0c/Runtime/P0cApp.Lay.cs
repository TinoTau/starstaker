// 车翻倒的画面和操作（STN-R96.3、R99.2、R102.3；细节设计第二节第 5、7 条）：
// 车按倒向整辆转过去画，翻倒的那 0.6 秒补间（自己的按预测的运动状态，别人的、停着的按快照里的倒向）；驾驶舱视角跟着倒（看出去是歪的）；
// 下车站在翻倒的车旁：屏幕上“推一把”（按住；键盘按住交互键 G），推一下就翻正（四脚朝天也是，STN-R107.2）；变形以后翻倒了：提示按三下方向键往那边站起来。
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public partial class P0cApp
    {
        struct LayTween { public Lay To; public Quaternion From; public float FromLift, At; }
        readonly Dictionary<int, LayTween> layTweens = new Dictionary<int, LayTween>();

        /// <summary>车身坐标转到车头坐标的那一下（同 VehicleLays.Turn）。</summary>
        static Quaternion LayRotation(Lay l)
        {
            Vec3 x = VehicleLays.Turn(l, new Vec3(1f, 0f, 0f)), y = VehicleLays.Turn(l, new Vec3(0f, 1f, 0f)), z = VehicleLays.Turn(l, new Vec3(0f, 0f, 1f));
            var m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(x.X, x.Y, x.Z, 0f)); m.SetColumn(1, new Vector4(y.X, y.Y, y.Z, 0f)); m.SetColumn(2, new Vector4(z.X, z.Y, z.Z, 0f));
            return m.rotation;
        }

        /// <summary>
        /// 第 id 号（开着的、停着的车）此刻该怎么歪着画：转到倒向、抬到贴地的那一面上；倒向一变就用 FlipSec 秒补间过去（翻倒、推正、爬起来都是这一下）。
        /// 正着、不是蓝图搭的载具：不歪。
        /// </summary>
        Matrix4x4 LayTilt(int id, int unit, Lay lay)
        {
            Quaternion rot; float lift;
            LayPose(id, unit, lay, out rot, out lift);
            // 装了核心、没人开的车翻倒着等起身（STN-R110.5“等1.5秒起身，可以做一个占位的动画效果”；CarBots.cs）：一边晃一边往上撑（占位动画）
            var def = core.Rules.UnitDefAt(unit); LayTween t;
            if (lay != Lay.Upright && def.RobotCore && id != core.Entity && layTweens.TryGetValue(id, out t))
            {
                float since = Time.unscaledTime - t.At - core.Rules.Vehicles.FlipSec;
                if (since > 0f) { float k = Mathf.Clamp01(since / core.Rules.Vehicles.SelfRightSec); rot = Quaternion.AngleAxis(Mathf.Sin(since * 14f) * 6f * k, Vector3.forward) * rot; lift += 0.25f * k; }
            }
            return Matrix4x4.TRS(new Vector3(0f, lift, 0f), rot, Vector3.one);
        }

        void LayPose(int id, int unit, Lay lay, out Quaternion rot, out float lift)
        {
            var def = core.Rules.UnitDefAt(unit);
            Quaternion want = LayRotation(lay); float wantLift = def.Lays != null ? def.Lays[(int)lay].Lift : 0f;
            LayTween t;
            if (!layTweens.TryGetValue(id, out t)) { t = new LayTween { To = lay, From = want, FromLift = wantLift, At = -10f }; layTweens[id] = t; }
            if (t.To != lay)
            {
                Quaternion was; float wasLift; Settle(t, def, out was, out wasLift);
                t = new LayTween { To = lay, From = was, FromLift = wasLift, At = Time.unscaledTime }; layTweens[id] = t;
            }
            Settle(t, def, out rot, out lift);
        }

        void Settle(LayTween t, UnitDef def, out Quaternion rot, out float lift)
        {
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Time.unscaledTime - t.At) / Mathf.Max(0.05f, core.Rules.Vehicles.FlipSec)));
            float toLift = def.Lays != null ? def.Lays[(int)t.To].Lift : 0f;
            rot = Quaternion.Slerp(t.From, LayRotation(t.To), k);
            lift = Mathf.Lerp(t.FromLift, toLift, k) + Mathf.Sin(k * Mathf.PI) * 0.4f;   // 翻的半路稍微抬起来一点（占位）
        }

        /// <summary>开着车时车身此刻的歪法（驾驶舱视角跟着倒，STN-R96 细节设计第二节第 7 条）。</summary>
        Quaternion OwnCarTilt()
        {
            if (!AsmDriving) return Quaternion.identity;
            Quaternion rot; float lift; LayPose(core.Entity, core.Unit, core.Predicted.Lay, out rot, out lift);
            return rot;
        }

        /// <summary>人在车外、旁边有翻倒的车（车身外沿 PushReach 米以内）：推一把的那辆的编号；没有返回 -1。只是画按钮、提示用；推不推得动由模拟定（Simulation.StepPush）。</summary>
        int LyingCarBeside()
        {
            if (core.Entity < 0 || !core.Alive || Driving || core.Rules == null) return -1;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive || e.Lay == Lay.Upright || e.Room != core.Predicted.Room) continue;
                var def = core.Rules.UnitDefAt(e.Unit);
                if (def.Vehicle == null) continue;
                float reach = def.Radius + core.Rules.Vehicles.PushReach;
                if ((e.Pos - core.Predicted.Pos).LenSq <= reach * reach) return id;
            }
            return -1;
        }

        bool pushHeld;   // 这一帧按着“推一把”（屏幕按钮或交互键）：发出去的输入带变形键那一位（人在车外时就是推）

        /// <summary>翻倒相关的屏幕按钮和提示：推一把（按住）、变形以后按三下方向键爬起来。在功能键那一列的左边。</summary>
        void LayGui(float w, float h)
        {
            if (core.Rules == null || core.Entity < 0) return;
            int car = LyingCarBeside();
            if (car >= 0)
            {
                var r = new Rect(KeysLeft(w) - 130f, h * 0.5f + 20f, 120f, 40f);
                Panel(r, new Color(1f, 0.92f, 0.7f));
                GUI.Label(r, T("PUSH (hold G)", "推一把（按住 G）"), inkCentre);
                if (GUI.RepeatButton(r, GUIContent.none, GUIStyle.none)) pushHeld = true;
                var tip = new Rect(KeysLeft(w) - 330f, h * 0.5f + 64f, 320f, 24f);
                GUI.Label(tip, T("push once to right it", "推一下就翻正"), ink);
                return;
            }
            if (AsmDriving && core.Predicted.Lay != Lay.Upright)
            {
                var def = core.Rules.UnitDefAt(core.Unit);
                string say = def.Form != 0 ? T("tipped over: tap a direction three times to stand up that way", "翻倒了：同一个方向按三下方向键，往那边站起来")
                    : def.Lays != null && def.Lays[(int)core.Predicted.Lay].CanDrive ? T("tipped over, but the wheels on this side still touch the ground: you can drive", "翻倒了，这一面的移动组件还着地：照样能开")
                    : T("tipped over: transform (T) to push yourself up, or get out and push", "翻倒了：按变形（T）看能不能撑起来，或者下车推一把");
                var note = new Rect(w * 0.5f - 300f, 110f, 600f, 30f);   // 顶上正中、游历提示的下面（Unity 查看 r578：在画面正中压着车和名字）
                Panel(note); GUI.Label(note, say, inkCentre);
            }
        }
    }
}
