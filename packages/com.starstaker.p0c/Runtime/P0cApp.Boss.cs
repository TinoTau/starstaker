// 首领的方块体在客户端的那一半（ARC-R452）：按快照里的姿势摆、画；护甲掉落与断尾的那一截；俯视时前摇期间在地面画出要打到的范围（BOSS-P05）。
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const float ArmourFallSec = 0.9f;   // 占位：护甲片掉到地上用多久
        sealed class BossSeen
        {
            public int[] Stage; public float[] BrokeAt;      // 上一帧各部位的阶段、哪一刻被破坏的（画护甲往下掉）
            public bool Cut; public Vector3 CutAt; public float CutYaw;   // 断下来的尾尖躺在哪
            public BossBody.Work Sweep;                       // 画范围时摆姿势用的工作区（不和画身体的那一份抢）
        }
        readonly Dictionary<int, BossSeen> bossSeen = new Dictionary<int, BossSeen>();

        /// <summary>首领的名字（ARC-R508、R509）：顶上的血条和头顶标的是同一个。现在是占位的“首领 1、2、3”（它在首领小队里排第几），真名字以后再定。</summary>
        string ChiefName(int index) { return T("chief ", "首领 ") + (index + 1); }

        /// <summary>在场的每一只首领头顶标上名字（ARC-R509），和顶上那条血条的名字一样，看得出哪条是哪只。</summary>
        void ChiefNames(float w, float h)
        {
            var pv = core.Pve;
            if (cam == null || view == null || !pv.Seen || pv.BarId == null) return;
            float scale = Mathf.Max(1f, Screen.height / 720f);
            ClayStyles();
            for (int k = 0; k < pv.Bars; k++)
            {
                RemoteEntity e;
                if (!core.GetRemote(pv.BarId[k], clockMs, out e) || !e.Alive || e.Hidden || view.OtherRoom(e.Room)) continue;
                var def = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)];
                float up = core.Rules.HeightOf(def) + ArenaView.ChiefBarAbove + ArenaView.ChiefNameAbove;   // 血条再往上一点
                Vector3 sp = cam.WorldToScreenPoint(view.ToWorld(e.Room, new Vector3(e.Pos.X, e.Y + up, e.Pos.Z)));
                if (sp.z <= 0f) continue;
                GUI.Label(new Rect(sp.x / scale - 60f, h - sp.y / scale - 10f, 120f, 20f), ChiefName(pv.BarIndex[k]), inkCentre);
            }
        }

        /// <summary>这个单位正在读条变身（ARC-R475）：在它头顶画读条。不是首领、没在读条就什么都不画。</summary>
        void DrawGrowBar(int id, in RemoteEntity e, Vector3 at)
        {
            var pv = core.Pve;
            if (!pv.Seen || pv.GrowId == null) return;
            for (int k = 0; k < pv.Grows; k++)
            {
                if (pv.GrowId[k] != id) continue;
                float h = core.Rules.HeightOf(core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)]);
                view.DrawGrowBar(at + Vector3.up * (h + ArenaView.ChiefBarAbove), ArenaView.ChiefBarWidth, pv.Grow01[k], pv.GrowHits[k], pv.GrowNeed[k]);
                return;
            }
        }

        /// <summary>画一只有方块体的单位（首领）。返回 false：这个单位没有方块体（照原来的画法）。</summary>
        bool DrawBossBody(int id, in RemoteEntity e, Vector3 at)
        {
            var def = core.Rules.Units[Mathf.Clamp(e.Unit, 0, core.Rules.Units.Length - 1)];
            if (def.Body == null) return false;
            var body = def.Body;
            double tick = core.RenderTick(clockMs);
            var placed = core.BossPlaced(id, e.Unit, tick);
            BossSeen seen;
            if (!bossSeen.TryGetValue(id, out seen)) { seen = new BossSeen { Stage = new int[def.Parts.Length], BrokeAt = new float[def.Parts.Length], Sweep = new BossBody.Work(body) }; bossSeen[id] = seen; }
            float now = (float)(clockMs * 0.001);
            for (int k = 0; k < def.Parts.Length; k++)
            {
                int st = core.BossStage(id, k);
                if (st >= PartState.Broken && seen.Stage[k] == PartState.Intact) seen.BrokeAt[k] = now;
                if (st < seen.Stage[k]) { seen.BrokeAt[k] = 0f; seen.Cut = false; }   // 换了一只（同一个名额下一局的首领）：从头来
                seen.Stage[k] = st;
            }
            // 尾尖刚断：记下它此刻在哪，以后就躺在那里
            int tip = System.Array.FindIndex(body.Blocks, b => b.Tip);
            if (tip >= 0 && seen.Stage[body.Blocks[tip].Part] == PartState.Severed && !seen.Cut)
            {
                var s = placed.Blocks[tip]; float cos = Mathf.Cos(e.Facing), sin = Mathf.Sin(e.Facing);
                float x = at.x + cos * s.Centre.X - sin * s.Centre.Z, z = at.z + sin * s.Centre.X + cos * s.Centre.Z;
                seen.Cut = true; seen.CutAt = new Vector3(x, GroundY(x, z), z); seen.CutYaw = -e.Facing * Mathf.Rad2Deg + Mathf.Atan2(-s.AxisX.Z, s.AxisX.X) * Mathf.Rad2Deg;
            }
            int hitPart = id == hitStopBoss && HitStopped ? hitStopPart : -1; float hitFlashNow; Vector3 hitShake = HitPartShake(id, hitPart, out hitFlashNow);
            view.DrawBoss(at, e.Facing, body, placed, k => seen.Stage[k], k => seen.BrokeAt[k] > 0f ? (now - seen.BrokeAt[k]) / ArmourFallSec : 0f, e.Faction, e.Shield01, hitPart, hitShake, hitFlashNow);
            if (id == hitStopBoss) DrawHitChips();
            if (seen.Cut && tip >= 0) view.DrawBossPiece(seen.CutAt, seen.CutYaw, body.Blocks[tip].Half);
            if (viewMode == 0) DrawBossTelegraph(id, in e, at, body, seen, tick);
            return true;
        }

        /// <summary>
        /// 前摇期间在地面上画出这一招将要打到的范围（BOSS-P05，只在俯视时）：把生效段从头到尾摆一遍，招式指定的那几个部位经过的地方各画一个圆（半径是体积加招式的 Reach）。
        /// 只在脚落地那一下结算的招式（踩踏）只画落地时的那一处。
        /// </summary>
        void DrawBossTelegraph(int id, in RemoteEntity e, Vector3 at, BossBody body, BossSeen seen, double tick)
        {
            var pose = core.BossPoseAt(id, tick);
            if (pose.Kind == BossPose.Idle || pose.Kind == BossPose.Down || pose.Kind > body.Moves.Length) return;
            int move = pose.Kind - 1, hz = core.Rules.TickHz; float k;
            if (body.PhaseOf(move, pose.Ticks, hz, out k) != BossPhase.Windup) return;
            var m = body.Moves[move];
            int w = BossBody.TicksOf(m.WindupSec, hz), a = BossBody.TicksOf(m.ActiveSec, hz);
            float cos = Mathf.Cos(e.Facing), sin = Mathf.Sin(e.Facing);
            for (int t = m.ImpactOnly ? w + a - 1 : w; t < w + a; t += 2)
            {
                var vols = body.Place(new BossPose { Kind = pose.Kind, Ticks = t }, hz, seen.Sweep).Volumes;
                for (int v = 0; v < vols.Length; v++)
                {
                    if ((m.Strike & (1 << vols[v].Part)) == 0) continue;
                    if (!m.GroundOnly && vols[v].Up - vols[v].Radius - m.Reach > core.Rules.BodyHeight) continue;   // 这一截从人头顶上过去，打不到地面上的人
                    float x = at.x + cos * vols[v].Forward - sin * vols[v].Side, z = at.z + sin * vols[v].Forward + cos * vols[v].Side;
                    view.DrawTelegraph(new Vector3(x, GroundY(x, z), z), vols[v].Radius + m.Reach, k);
                }
            }
        }
    }
}
