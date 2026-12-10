// 试玩记录（测试用）：在 Unity 编辑器里从仓库运行时，把自己每一 tick 的运动状态、出手结果、镜头位置、
// 附近的敌人、选中的机器人、场上实体与弹道的数量，连同收到的对局事件，写到仓库的 results/trace/ 下。
// 用途：有些行为从截图看不出来（大风车转了多久、打了几下、旋转中有没有跳起来、突进时镜头有没有等一下、
// 换弹用了多久、敌人有没有被缩小、巡逻有没有来回走、维修有没有回血），就用这份数据判断（用户 2026-12-10：
// “可以通过记录更多运动数据来判断一些行为能否实现”）。只记录、不改变任何玩法；仓库的 results 目录不存在时（正式构建）不记录。
using System;
using System.Globalization;
using System.IO;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        StreamWriter trace; int traceRows; bool traceTried;
        readonly System.Collections.Generic.List<Vec2> traceRobots = new System.Collections.Generic.List<Vec2>();
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F(float v) { return v.ToString("0.###", Inv); }

        void TraceOpen()
        {
            traceTried = true;
            try
            {
                string results = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "..", "results"));
                if (!Directory.Exists(results)) return;
                string dir = Path.Combine(results, "trace");
                Directory.CreateDirectory(dir);
                trace = new StreamWriter(Path.Combine(dir, "p0c_trace_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv"));
                trace.WriteLine("row,ms,unit,x,z,y,vx,vz,vy,facing,aim,pitch,view,buttons,shield,maxShield,wind,charge,spin,stall,atkCd,dodgeCd,stagger,ammo,heat,flaskLeft,flaskCharges,"
                    + "firedLight,firedHeavy,lunged,spinning,spinHit,camX,camY,camZ,statuses,objects,afterimages,projectiles,tracers,"
                    + "enemies15,nearId,nearDist,nearSize,nearShield,minEnemySize,picked,pickX,pickZ,pickShield,robots,robotShield,robotNearest,robotCentreDist,aimPick,eyes,focus");
            }
            catch (Exception e) { Debug.LogWarning("[P0c] test trace is off: " + e.Message); trace = null; }
        }

        void TraceClose() { if (trace != null) { trace.Flush(); trace.Dispose(); trace = null; } traceTried = false; traceRows = 0; }

        /// <summary>每走完一个输入 tick 记一行。buttons 是这一 tick 实际送出去的按键。</summary>
        void TraceTick(byte buttons)
        {
            if (core.Rules == null || core.Entity < 0) return;
            if (trace == null) { if (traceTried) return; TraceOpen(); if (trace == null) return; }
            var m = core.Predicted; var r = core.LastResult; var g = core.Growth;
            string statuses = "";
            if (g.Seen && g.Own && g.StatusTicks != null) for (int k = 0; k < g.StatusTicks.Length; k++) statuses += (k > 0 ? "|" : "") + g.StatusTicks[k];
            int afterimages = 0;
            if (g.Seen) for (int k = 0; k < g.Objects; k++) if (g.Obj[k].Kind == SecondaryKind.Afterimage) afterimages++;
            int tracers = 0;
            for (int i = 0; i < projs.Count; i++) if (projs[i].Weapon == MatchRuleSet.WeaponMarkShot) tracers++;
            traceRobots.Clear();
            int near = -1, enemies = 0, robots = 0, pickN = 0; float nearD = 1e9f, nearSize = 0f, nearSh = 0f, minSize = 1f, robotSh = 0f, px = 0f, pz = 0f, pSh = 0f;
            for (int id = 0; id < core.EntityCount; id++)
            {
                RemoteEntity e;
                if (id == core.Entity || !core.GetRemote(id, clockMs, out e) || !e.Alive) continue;
                if (core.Rules.IsHostile(core.Faction, e.Faction))
                {
                    float d = (e.Pos - m.Pos).Len;
                    if (d < 15f) enemies++;
                    if (e.Size < minSize) minSize = e.Size;
                    if (d < nearD) { nearD = d; near = id; nearSize = e.Size; nearSh = e.Shield01; }
                }
                else if (e.Kind == EntityKind.Robot)
                {
                    robots++; robotSh += e.Shield01; traceRobots.Add(e.Pos);
                    if (picked.Contains(id)) { pickN++; px += e.Pos.X; pz += e.Pos.Z; pSh += e.Shield01; }
                }
            }
            var cp = cam != null ? cam.transform.position : Vector3.zero;
            trace.Write("T,"); trace.Write(((long)clockMs).ToString(Inv)); trace.Write(','); trace.Write(core.Unit); trace.Write(',');
            trace.Write(F(m.Pos.X) + "," + F(m.Pos.Z) + "," + F(m.Y) + "," + F(m.Vel.X) + "," + F(m.Vel.Z) + "," + F(m.VelY) + "," + F(m.Facing) + "," + F(inAim) + "," + F(inPitch) + "," + viewMode + "," + buttons + ",");
            trace.Write(F(core.Shield) + "," + F(core.OwnMaxShield) + "," + m.WindLeft + "," + m.ChargeTicks + "," + m.SpinLeft + "," + m.StallLeft + "," + m.AttackCd + "," + m.DodgeCd + "," + m.StaggerLeft + "," + m.Ammo + "," + m.Heat + "," + m.FlaskLeft + "," + m.FlaskCharges + ",");
            trace.Write((r.FiredLight ? 1 : 0) + "," + (r.FiredHeavy ? 1 : 0) + "," + F(r.Lunged) + "," + (r.Spin ? 1 : 0) + "," + (r.SpinHit ? 1 : 0) + "," + F(cp.x) + "," + F(cp.y) + "," + F(cp.z) + ",");
            trace.Write(statuses + "," + (g.Seen ? g.Objects : 0) + "," + afterimages + "," + projs.Count + "," + tracers + ",");
            trace.Write(enemies + "," + near + "," + (near >= 0 ? F(nearD) : "") + "," + (near >= 0 ? F(nearSize) : "") + "," + (near >= 0 ? F(nearSh) : "") + "," + F(minSize) + ",");
            // 己方机器人铺得匀不匀：每台到最近一台同伴的距离的平均值，以及到堡垒中心（没有堡垒时到场地中心）的平均距离
            float nn = 0f, cd = 0f;
            Vec2 centre = core.Rules.Pve.Active ? core.Terrain.FortCentre : new Vec2(core.Rules.ArenaSize * 0.5f, core.Rules.ArenaSize * 0.5f);
            for (int i = 0; i < traceRobots.Count; i++)
            {
                float best = 1e9f;
                for (int j = 0; j < traceRobots.Count; j++) if (j != i) { float d = (traceRobots[i] - traceRobots[j]).Len; if (d < best) best = d; }
                if (traceRobots.Count > 1) nn += best;
                cd += (traceRobots[i] - centre).Len;
            }
            int eyes = 0;
            if (g.Seen) for (int k = 0; k < g.Objects; k++) if (g.Obj[k].Kind == SecondaryKind.Eye) eyes++;
            trace.Write(pickN + "," + (pickN > 0 ? F(px / pickN) : "") + "," + (pickN > 0 ? F(pz / pickN) : "") + "," + (pickN > 0 ? F(pSh / pickN) : "") + "," + robots + "," + (robots > 0 ? F(robotSh / robots) : "") + ",");
            trace.WriteLine((robots > 1 ? F(nn / robots) : "") + "," + (robots > 0 ? F(cd / robots) : "") + "," + aimPick + "," + eyes + "," + F(core.Focus01));
            if (++traceRows % 30 == 0) trace.Flush();
        }

        /// <summary>界面收到的鼠标按下、松开各记一行（位置按界面自己的坐标）：用来查“按钮点了没反应”是点击没到，还是到了没处理。</summary>
        void TraceGui(float scale)
        {
            if (trace == null) return;
            var ev = Event.current;
            if (ev.type != EventType.MouseDown && ev.type != EventType.MouseUp) return;
            trace.WriteLine("G," + ((long)clockMs).ToString(Inv) + "," + ev.type + "," + F(ev.mousePosition.x) + "," + F(ev.mousePosition.y) + "," + ev.button + "," + GUIUtility.hotControl + "," + F(Screen.width / scale) + "," + F(Screen.height / scale));
        }

        /// <summary>收到的对局事件各记一行（命中、击杀、硬直等）。</summary>
        void TraceEvent(in ClientEvent e)
        {
            if (trace == null) return;
            trace.WriteLine("E," + ((long)clockMs).ToString(Inv) + "," + e.Type + "," + e.A + "," + e.B + "," + e.C + "," + e.D + "," + e.P + "," + F(e.V));
        }
    }
}
