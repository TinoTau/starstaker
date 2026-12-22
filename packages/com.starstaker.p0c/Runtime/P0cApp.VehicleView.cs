// 对局里的载具：组装、开火等事件与画法、此刻的零件位置（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：VehicleBuiltEvent、VehicleRefusedEvent、AssemblyDone、VehicleTransformEvent、DrawVehicleFx、ResetVehicleViews、Roll、Working、DrawDriven、VehiclePower……
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Networking;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        void VehicleBuiltEvent(ClientEvent e)
        {
            assembleAt[e.A] = clockMs; assembleSec[e.A] = e.C / (float)core.Rules.TickHz;
            if (core.Entity >= 0 && Vector2.Distance(new Vector2(core.Predicted.Pos.X, core.Predicted.Pos.Z), new Vector2(e.X, e.Z)) < 400f) Feed("a vehicle is being assembled at the vehicle workshop door");
        }

        void VehicleRefusedEvent(ClientEvent e)
        {
            if (e.A != core.Entity) return;
            var why = (VehicleRefusal)e.B;
            Feed(why == VehicleRefusal.NoMaterials ? "not enough materials for that vehicle" : why == VehicleRefusal.NoRoom ? "too many vehicles in this match" : why == VehicleRefusal.NotAVehicle ? "that vehicle is not on the server"
                : why == VehicleRefusal.NoWorkshop ? "no working vehicle workshop in your fortress" : "you cannot build vehicles here (only at your own fortress)");
        }

        /// <summary>这辆组装到几成了（0 到 1）；不是在组装的（或者没看到开始）是 1。</summary>
        float AssemblyDone(int id)
        {
            double at; float sec;
            if (!assembleAt.TryGetValue(id, out at) || !assembleSec.TryGetValue(id, out sec) || sec <= 0f) return 1f;
            float t = (float)((clockMs - at) / 1000.0 / sec);
            if (t >= 1f) { assembleAt.Remove(id); assembleSec.Remove(id); return 1f; }
            return Mathf.Max(0f, t);
        }

        // ---- 变形的画面（ARC-R270）：零件按机构此刻走到哪儿摆（VehicleRig.Pose，与模拟定型同一个），不是另做的变身动画 ----
        bool transformTap;
        readonly Dictionary<Blueprint, VehicleRig> rigs = new Dictionary<Blueprint, VehicleRig>();
        struct Morph { public double At; public float Sec; public int To; }
        readonly Dictionary<int, Morph> morphs = new Dictionary<int, Morph>();   // 实体 → 正在变的那一次

        void VehicleTransformEvent(ClientEvent e) { morphs[e.A] = new Morph { At = clockMs, Sec = e.C / (float)core.Rules.TickHz, To = e.B }; }

        // ---- 攻击组件的画面（ARC-R268、R269；占位画法）：激光炮开火画一道光，铁笼从天上落到落点、落下后停一会儿（套住是金色，落空是灰色） ----
        struct ArmShot { public int Owner, Part, Target; public double At; }
        readonly List<ArmShot> armShots = new List<ArmShot>();
        struct CageThrow { public int Owner; public Vector3 At; public double Start, End; public float Sec; public int Stage; }
        readonly List<CageThrow> cages = new List<CageThrow>();
        const float ArmBeamMs = 150f, CageStayMs = 800f;

        readonly Dictionary<Blueprint, float> vehPower = new Dictionary<Blueprint, float>();
        /// <summary>
        /// 开着的车的火箭与风扇（占位画法；ARC-R289：自己的、别人的都画）：火箭冲刺时每支火箭朝冲的反方向喷火、火箭跳往上冲时朝下喷火（火箭能转向，ARC-R282）；
        /// 有电时风扇往前吹出几道风（ARC-R267）。pos、facing 是车在画面上的位置、车头；dashDir 是冲的方向（自己的取预测的，别人的取画面上的移动方向）。
        /// </summary>
        void DrawVehicleFx(Blueprint bp, Vector3 pos, float facing, bool dash, Vector3 dashDir, bool rocketUp, bool noPower)
        {
            if (bp == null || noPower) return;
            float c = Mathf.Cos(facing), s = Mathf.Sin(facing);
            for (int k = 0; k < bp.Parts.Length; k++)
            {
                var p = bp.Parts[k];
                if (p.Vehicle != VehicleKind.Rocket && p.Vehicle != VehicleKind.Fan) continue;
                var q = p.Pos;
                var at = pos + new Vector3(q.X * c - q.Z * s, q.Y, q.X * s + q.Z * c);
                if (p.Vehicle == VehicleKind.Rocket)
                {
                    Vector3 back = dash && dashDir.sqrMagnitude > 0.01f ? -dashDir.normalized : rocketUp ? Vector3.down : Vector3.zero;
                    if (back != Vector3.zero) view.DrawBeam(at, at + back * 1.6f, new Color(1f, 0.55f, 0.1f), 0.22f);
                    continue;
                }
                var a = VehicleSpec.Facing(p);
                var dir = new Vector3(a.X * c - a.Z * s, a.Y, a.X * s + a.Z * c);
                float reach = core.Rules.Vehicles.FanReach;
                for (int n = 0; n < 3; n++)
                {
                    float t = Mathf.Repeat((float)(clockMs / 1000.0) * 2f + n / 3f, 1f);
                    var side = new Vector3(-dir.z, 0f, dir.x) * ((n - 1) * 0.35f);
                    view.DrawBeam(at + side + dir * (t * reach), at + side + dir * Mathf.Min(reach, t * reach + 0.8f), new Color(0.85f, 0.95f, 1f, 0.6f * (1f - t)), 0.04f);
                }
            }
        }

        // ---- 贴地在干活的移动组件动起来（ARC-R232“至少从外部能看到这个贴地组件在动”，ARC-R289）：按车在画面上走过的路程转轮子、迈腿、走履带 ----
        struct Rolling { public Vector3 Last; public float Travel; public Vector3 Dir; }
        readonly Dictionary<int, Rolling> rolling = new Dictionary<int, Rolling>();
        readonly Dictionary<int, bool[]> working = new Dictionary<int, bool[]>();

        /// <summary>
        /// 换了一局：按单位编号、实体编号记着的画面状态都作废（代码审查 2026-12-14 B10）——下一局同一个编号是别的车、别的实体。ConnectTo 调它。
        /// </summary>
        void ResetVehicleViews()
        {
            working.Clear(); rolling.Clear(); morphs.Clear(); assembleAt.Clear(); assembleSec.Clear(); armShots.Clear(); cages.Clear(); rigs.Clear(); vehPower.Clear();
        }

        /// <summary>这辆车（实体 id）在画面上一共走了多远（米），顺便记下最近往哪走（别人的火箭冲刺朝哪喷火用）。一帧挪了好几米的算瞬移，不算路程。</summary>
        float Roll(int id, Vector3 pos, out Vector3 dir)
        {
            Rolling r;
            if (!rolling.TryGetValue(id, out r)) r = new Rolling { Last = pos };
            var d = pos - r.Last; d.y = 0f;
            float m = d.magnitude;
            if (m < 4f) { r.Travel += m; if (m > 0.01f) r.Dir = d / m; }
            r.Last = pos; rolling[id] = r;
            dir = r.Dir;
            return r.Travel;
        }

        /// <summary>这种单位（形态）的车哪几件零件是在干活的移动组件（VehicleSpec.Contact，与模拟定型同一个；按单位记下来）。</summary>
        bool[] Working(int unit)
        {
            bool[] w;
            if (working.TryGetValue(unit, out w)) return w;
            var def = core.Rules.UnitDefAt(unit);
            if (def.Vehicle == null) return null;
            var spec = VehicleSpec.Of(def.Vehicle, core.Rules.Vehicles);
            w = def.Form == 1 && spec.FormB != null ? spec.FormB.Contact : spec.Contact;
            working[unit] = w;
            return w;
        }

        /// <summary>画一辆有人开着的车：零件按机构此刻的位置、移动组件动起来、火箭风扇的样子（自己的、别人的同一段，ARC-R289）。</summary>
        void DrawDriven(int id, int unit, Vector3 pos, float facing, int faction, float shield01, bool dash, Vector3 dashDir, bool rocketUp, bool noPower, Lay lay)
        {
            var bp = PosedVehicle(id, unit, !noPower);
            Vector3 moved;
            float travel = Roll(id, pos, out moved);
            view.DrawVehicle(pos, facing, bp, faction, shield01, Working(unit), travel, (float)(clockMs * 0.001), LayTilt(id, unit, lay));   // 翻倒的车整辆转过去画（STN-R96，P0cApp.Lay.cs）
            DrawVehicleFx(bp, pos, facing, dash, dash && dashDir.sqrMagnitude < 0.01f ? moved : dashDir, rocketUp, noPower);
        }

        /// <summary>这辆车开着时耗多少电（ARC-R274；算一次记下来）。</summary>
        float VehiclePower(Blueprint bp) { float w; if (!vehPower.TryGetValue(bp, out w)) { w = VehicleSpec.Of(bp, core.Rules.Vehicles).Power; vehPower[bp] = w; } return w; }

        /// <summary>
        /// 开着车时护盾条下面的格子（ARC-R291，用户 2026-12-13 23:32：“车里的技能格换成载具自己的，变形，闪避，近战攻击，远程攻击”）：
        /// 变形（T，点格子也行）：收起、展开、正在变；闪避：火箭跳（没变形的地面车，空格）、火箭冲刺（变形以后，Shift）、空中冲刺（浮空车，Shift），冷却秒数；
        /// 近战：几片锯齿，变形以后乘几倍；远程：几件火炮、激光炮、铁笼（按住攻击键轮流开火），变形以后标题换成打首领乘几倍（格子窄，写在标题里）。没有的写“-”。
        /// </summary>
        void VehicleSlots(float sx, float sy, float sw, float gap)
        {
            var rules = core.Rules; var def = rules.Units[core.Unit]; int hz = rules.TickHz;
            var bp = def.Vehicle;
            int saws = 0, guns = 0;
            foreach (var p in bp.Parts) { if (p.Vehicle == VehicleKind.Saw) saws++; if (p.Vehicle == VehicleKind.Cannon || p.Vehicle == VehicleKind.Laser || p.Vehicle == VehicleKind.Cage) guns++; }
            Color off = new Color(0.85f, 0.85f, 0.85f);
            // 变形
            bool canMorph = def.OtherForm >= 0;
            Morph m; bool morphing = morphs.TryGetValue(core.Entity, out m) && (clockMs - m.At) / 1000.0 < m.Sec;
            var tr = new Rect(sx, sy, sw, sw);
            Slot(tr, T("transform", "变形"), !canMorph ? "-" : morphing ? "..." : def.Form == 1 ? T("open", "展开") : T("closed", "收起"), canMorph ? "T" : "", canMorph && !core.Predicted.NoPower ? Color.white : off);
            if (canMorph && GUI.Button(tr, GUIContent.none, GUIStyle.none)) transformTap = true;   // 点这一格也是变形（原来驾驶室里的按钮）
            sx += sw + gap;
            // 闪避（火箭）
            bool hover = def.OwnMobility && def.Mobility.Hover, jump = !hover && def.Form == 0;
            int cd = core.Predicted.DodgeCd;
            string dodgeTitle = hover ? T("air dash", "空中冲刺") : jump ? T("rocket jump", "火箭跳") : T("rocket dash", "火箭冲刺");
            Slot(new Rect(sx, sy, sw, sw), def.RocketCount == 0 ? T("dodge", "闪避") : dodgeTitle, def.RocketCount == 0 ? "-" : cd > 0 ? (cd / (float)hz).ToString("F1") : T("ready", "就绪"), def.RocketCount == 0 ? "" : jump ? "Space" : CombatKeyName(CkDodge), def.RocketCount > 0 && cd == 0 && !core.Predicted.NoPower ? Color.white : off);
            sx += sw + gap;
            // 近战（锯齿）
            float mul = (def.Form == 1 ? rules.Vehicles.SawTransformedMul : 1f) * rules.Vehicles.SawSizeMul[(int)def.VehicleSize];
            Slot(new Rect(sx, sy, sw, sw), T("melee", "近战"), saws == 0 ? "-" : saws + " x" + mul.ToString("0.#"), "", saws > 0 && !core.Predicted.NoPower ? (def.Form == 1 ? new Color(1f, 0.85f, 0.7f) : Color.white) : off);
            sx += sw + gap;
            // 远程（火炮、激光炮、铁笼）
            Slot(new Rect(sx, sy, sw, sw), def.Form == 1 && guns > 0 ? T("chief x", "首领x") + rules.Vehicles.RangedBossMul.ToString("0.#") : T("ranged", "远程"), guns == 0 ? "-" : guns.ToString(), guns > 0 ? "LMB" : "", guns > 0 && !core.Predicted.NoPower ? (def.Form == 1 ? new Color(1f, 0.85f, 0.7f) : Color.white) : off);   // 变形以后打首领加强（ARC-R293）
        }

        void VehicleFireEvent(ClientEvent e) { armShots.Add(new ArmShot { Owner = e.A, Part = e.B, Target = (int)e.C, At = clockMs }); }

        void VehicleCageEvent(ClientEvent e)
        {
            if (e.C == 0) { cages.Add(new CageThrow { Owner = e.A, At = new Vector3(e.X, GroundY(e.X, e.Z), e.Z), Start = clockMs, Sec = core.Rules.Vehicles.CageWindupSec }); return; }
            for (int i = cages.Count - 1; i >= 0; i--)
                if (cages[i].Owner == e.A && cages[i].Stage == 0) { var c = cages[i]; c.Stage = (int)e.C; c.End = clockMs; cages[i] = c; break; }
            if (e.A == core.Entity) Feed(e.C == 1 ? "the cage caught an energy animal" : "the cage missed");
        }

        /// <summary>实体 id（单位 unit）的车上第 part 件零件此刻在哪（画面坐标；车头朝 facing）。没有这件返回假。</summary>
        bool ArmWorld(int id, int part, out Vector3 at)
        {
            at = Vector3.zero;
            Vector3 p; float facing; int unit;
            if (id == core.Entity && core.Alive) { p = SelfRenderPos(); facing = core.Predicted.Facing; unit = core.Unit; }
            else { RemoteEntity e; if (!core.GetRemote(id, clockMs, out e) || !e.Alive) return false; p = new Vector3(e.Pos.X, e.Y, e.Pos.Z); facing = e.Facing; unit = e.Unit; }
            var bp = PosedVehicle(id, unit, true);
            if (bp == null || part < 0 || part >= bp.Parts.Length) return false;
            var q = bp.Parts[part].Pos;
            float c = Mathf.Cos(facing), s = Mathf.Sin(facing);
            at = p + new Vector3(q.X * c - q.Z * s, q.Y, q.X * s + q.Z * c);
            return true;
        }

        void DrawArmFx()
        {
            float bc = core.Rules.SightHeight;
            for (int i = armShots.Count - 1; i >= 0; i--)
            {
                var a = armShots[i];
                float t = (float)(clockMs - a.At) / ArmBeamMs;
                if (t >= 1f) { armShots.RemoveAt(i); continue; }
                Vector3 from, to; RemoteEntity te;
                int unit = a.Owner == core.Entity ? core.Unit : -1;
                RemoteEntity oe; if (unit < 0 && core.GetRemote(a.Owner, clockMs, out oe)) unit = oe.Unit;
                var fort = core.Terrain != null ? core.Terrain.Fort : null;
                if ((unit == MatchRuleSet.UnitFortBuilding || unit == MatchRuleSet.UnitNativeBuilding) && fort != null && fort.Parts != null)
                {
                    // 堡垒墙上的攻击组件开的火（ARC-R298）：第 part 块是堡垒蓝图里的那一块，光从它的顶上出去（与模拟里一样）
                    if (a.Part < 0 || a.Part >= fort.Parts.Length || fort.Parts[a.Part].Vehicle != VehicleKind.Laser || !Bake.IsAttachment(fort.Parts[a.Part])) { armShots.RemoveAt(i); continue; }
                    var sd = fort.Solids.Items[a.Part];
                    from = new Vector3(sd.Centre.X, sd.Max.Y + 0.1f, sd.Centre.Z);
                }
                else
                {
                    if (!ArmWorld(a.Owner, a.Part, out from)) continue;
                    var bp = unit >= 0 ? core.Rules.UnitDefAt(unit).Vehicle : null;
                    if (bp == null || a.Part >= bp.Parts.Length || bp.Parts[a.Part].Vehicle != VehicleKind.Laser) { armShots.RemoveAt(i); continue; }   // 火炮另有弹道
                }
                if (a.Target == core.Entity && core.Alive) to = SelfRenderPos() + Vector3.up * bc;
                else if (core.GetRemote(a.Target, clockMs, out te) && te.Alive) to = new Vector3(te.Pos.X, te.Y + bc, te.Pos.Z);
                else continue;
                view.DrawBeam(from, to, Color.Lerp(new Color(1f, 0.3f, 0.75f), Color.white, 1f - t), 0.08f * (1f - t) + 0.02f);
            }
            float rad = core.Rules.Vehicles.CageCatchRadius * 0.75f;
            for (int i = cages.Count - 1; i >= 0; i--)
            {
                var c = cages[i];
                float drop;
                Color col = new Color(0.55f, 0.45f, 0.3f);
                if (c.Stage == 0) drop = 6f * (1f - Mathf.Clamp01((float)(clockMs - c.Start) / 1000f / Mathf.Max(0.05f, c.Sec)));
                else
                {
                    if (clockMs - c.End > CageStayMs) { cages.RemoveAt(i); continue; }
                    drop = 0f; col = c.Stage == 1 ? new Color(1f, 0.85f, 0.3f) : new Color(0.45f, 0.45f, 0.45f);
                }
                var b = c.At + Vector3.up * drop;
                for (int k = 0; k < 4; k++)
                {
                    float ang = k * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    var foot = b + new Vector3(Mathf.Cos(ang) * rad, 0f, Mathf.Sin(ang) * rad);
                    float nx = (k + 1) * Mathf.PI * 0.5f + Mathf.PI * 0.25f;
                    var next = b + new Vector3(Mathf.Cos(nx) * rad, 0f, Mathf.Sin(nx) * rad);
                    view.DrawBeam(foot, foot + Vector3.up * 1.6f, col, 0.07f);
                    view.DrawBeam(foot + Vector3.up * 1.6f, next + Vector3.up * 1.6f, col, 0.07f);
                }
            }
        }

        /// <summary>这个实体开着（或停着）的那辆车此刻的零件位置：形态 0 或 1；正在变的按变到几成摆。driven：有人开着，来回摆的机构在摆（ARC-R260；自己断了电不摆）。</summary>
        Blueprint PosedVehicle(int id, int unit, bool driven)
        {
            var def = core.Rules.UnitDefAt(unit);
            var bp = def.Vehicle;
            if (bp == null) return null;
            VehicleRig rig;
            if (!rigs.TryGetValue(bp, out rig)) { rig = new VehicleRig(bp); rigs[bp] = rig; }
            if (!rig.HasJoints) return bp;
            float f = def.Form;
            Morph m;
            if (morphs.TryGetValue(id, out m))
            {
                float t = m.Sec > 0f ? (float)((clockMs - m.At) / 1000.0 / m.Sec) : 1f;
                int to = Mathf.Clamp(m.To, 0, core.Rules.Units.Length - 1);
                float target = core.Rules.Units[to].Form;
                if (t >= 1f && unit == to) morphs.Remove(id);
                else f = Mathf.Lerp(1f - target, target, Mathf.Clamp01(t));
            }
            float swing = driven && rig.HasSwing && !(id == core.Entity && core.Predicted.NoPower) ? VehicleRig.SwingAt(core.RenderTick(clockMs), core.Rules.TickHz, core.Rules.Vehicles.SwingPeriodSec) : 0f;
            return rig.Pose(f, swing);
        }
    }
}
