// 客户端核心：预测校正、插值（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：TickOfInput、Reconcile、Replay、RenderTick、ProjectileTick、GetRemote、SampleRender、GetProjectiles、ScreenPos、ProjPos
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        // ------------------------------------------------------------------ 预测校正
        /// <summary>
        /// 序号 seq 的那条输入在服务器上是哪个 tick 执行的：服务器每个 tick 执行我一条输入，最近一张快照是 ServerTick、它已经执行到 ackSeen，
        /// 所以是 ServerTick 加上“比 ackSeen 晚几条”。会动的方块体按这个 tick 摆位置，预测才与服务器一致（IWA-06）。
        /// 输入迟到、服务器空过一个 tick 时这个对应会差一个 tick，下一张快照到了重新对齐，中间的误差由原有的校正处理。
        /// </summary>
        int TickOfInput(uint seq) { return ServerTick + (int)(seq - ackSeen); }
        uint ackSeen;

        void Reconcile(MotorState sv, uint ack, uint ackTime, bool alive, double nowMs)
        {
            ackSeen = ack;
            bool wasAlive = Alive;
            Alive = alive;
            if (ack != 0 && ack != lastAck)
            {
                float rtt = (float)(nowMs - ackTime);
                M.RttMs.Add(rtt);
                rttAvg = rttAvg <= 0f ? rtt : rttAvg + (rtt - rttAvg) * 0.1f;
                lastAck = ack;
            }
            haveReplay = false;
            if (!alive || nextSeq - ack > Hist - 2)
            {
                // 死亡、积压过多：直接采用服务器状态
                Predicted = sv;
                return;
            }
            // 服务器还没处理过我的任何输入（ack 为 0）时走下面同一条路：从服务器状态起把已发出的输入全部重放（PVE-43）
            int h = (int)(ack % Hist);
            // 只有“当时活着并且本地执行过”的那条历史才能拿来和服务器比对
            if (wasAlive && hSeq[h] == ack && hLive[h])
            {
                float err;
                if (hState[h].Warps != sv.Warps) { M.Warps++; Replay(sv, ack); return; }   // 服务器把我传送走了（预测不做传送）：从服务器状态起重放，不算预测错了
                if (MotorState.Same(in hState[h], in sv, rooms.Shape(hState[h].Room), CorrectionEps, out err))
                {
                    replayFrom = hState[h]; replayAck = ack; haveReplay = true;   // 有箱子的关卡读完机关还要重放一遍（见 ReadSnapshot）：从自己当时的状态起，结果与没重放逐位相同
                    return; // 预测正确，什么都不用做
                }
                if (err > CorrectionEps)
                {
                    M.Corrections++; M.CorrectionSum += err;
                    if (err > M.CorrectionMax) M.CorrectionMax = err;
                    if (err > 0.5f) M.LargeCorrections++;
                }
            }
            Replay(sv, ack);
        }

        MotorState replayFrom; uint replayAck; bool haveReplay;

        /// <summary>回到服务器状态，把尚未确认的输入重放一遍。</summary>
        void Replay(MotorState sv, uint ack)
        {
            replayFrom = sv; replayAck = ack; haveReplay = true;
            var s = sv;
            var def = Rules.Units[Unit];
            for (uint q = ack + 1; q < nextSeq; q++)
            {
                int i = (int)(q % Hist);
                if (hSeq[i] != q) continue;
                PlayerMotor.ApplyPending(ref s, q);
                Terrain.SetMoverTick(TickOfInput(q));
                PlayerMotor.Step(ref s, hCmd[i], Terrain, Rules, def, Faction, FieldNow());
                hState[i] = s; hLive[i] = true;
            }
            Predicted = s;
        }

        // ------------------------------------------------------------------ 插值
        /// <summary>画面此刻应当显示的服务器 tick（带小数）。</summary>
        public double RenderTick(double nowMs)
        {
            if (tickOffsetMs == double.MaxValue) return ServerTick;
            return (nowMs - tickOffsetMs - InterpDelayMs) / dtMs;
        }

        /// <summary>弹道显示用的 tick：开启 ProjectileLead 时是“我现在发出的输入在服务器上生效的那个 tick”。</summary>
        public double ProjectileTick(double nowMs)
        {
            if (!ProjectileLead || tickOffsetMs == double.MaxValue) return RenderTick(nowMs);
            return (nowMs - tickOffsetMs + rttAvg) / dtMs;
        }

        /// <summary>某个单位在画面此刻的状态。返回 false 表示它不在场。</summary>
        public bool GetRemote(int id, double nowMs, out RemoteEntity e) { bool st; return GetRemote(id, RenderTick(nowMs), out e, out st); }

        bool GetRemote(int id, double rt, out RemoteEntity e, out bool starved)
        {
            e = default(RemoteEntity); starved = false;
            if ((uint)id >= (uint)EntityCount || lastSeenTick[id] < 0) return false;
            var buf = samples[id];
            int h = sampleHead[id];
            // 多久没收到就算不在场：玩家每次快照都有；机器人、怪物在远处时每 SnapshotFarEvery 次才轮到一次
            int quiet = buf[h].E.Kind == EntityKind.Player ? 2 : Rules.SnapshotFarEvery * Rules.SnapshotEveryTicks + 2;
            if (lastSeenTick[id] < ServerTick - quiet) return false;
            if (buf[h].E.Kind != EntityKind.Player)
            {
                // 远处的机器人、怪物样本稀（每 SnapshotFarEvery 次快照一个）：把它们的显示时刻再往回拨“样本间隔 − 近处的间隔”，
                // 让显示时刻总落在两个样本之间，移动是连续的而不是一跳一跳（PVE-52）。近处的不受影响
                Sample prev = buf[(h - 1 + Buf) % Buf];
                int extra = prev.E.Present && prev.Tick < buf[h].Tick ? buf[h].Tick - prev.Tick - Rules.SnapshotNearEvery * Rules.SnapshotEveryTicks : 0;
                if (extra > 0) rt -= Math.Min(extra, (Rules.SnapshotFarEvery - Rules.SnapshotNearEvery) * Rules.SnapshotEveryTicks);
            }
            // 从最新往回找：第一个不晚于 rt 的样本 a，以及它后面的 b
            Sample b = buf[h], a = b;
            if (b.Tick <= rt) { e = b.E; starved = rt - b.Tick > 1.0; return e.Present; } // 没有更新的数据：停在最后一个样本
            for (int k = 1; k < Buf; k++)
            {
                a = buf[(h - k + Buf) % Buf];
                if (!a.E.Present || a.Tick > b.Tick) { e = b.E; return e.Present; }
                if (a.Tick <= rt) break;
                b = a;
            }
            e = b.E;
            if (a.Tick == b.Tick || !a.E.Alive || !b.E.Alive || a.E.Hidden || b.E.Hidden || a.E.Room != b.E.Room) return e.Present; // 换了房间：不插值
            float t = (float)((rt - a.Tick) / (b.Tick - a.Tick));
            var shape = rooms.Shape(b.E.Room);
            if (shape.Shell)
                {
                    // 壳体：在真实空间里插值（地面坐标在接缝处不连续）
                    V3 wa = shape.World(a.E.Pos, a.E.Y), wb = shape.World(b.E.Pos, b.E.Y);
                    if ((wb - wa).Len < Rules.InterpTeleportDist) { V3 wm = wa + (wb - wa) * t; Vec2 ip; float iy; shape.ToChart(wm.X, wm.Y, wm.Z, out ip, out iy); e.Pos = ip; e.Y = iy; }
                }
                else if (Vec2.DistSq(a.E.Pos, b.E.Pos) < Rules.InterpTeleportDist * Rules.InterpTeleportDist) { e.Pos = a.E.Pos + (b.E.Pos - a.E.Pos) * t; e.Y = a.E.Y + (b.E.Y - a.E.Y) * t; } // 瞬移（复活、换地形）不插值
            float df = b.E.Facing - a.E.Facing;
            if (df > 3.14159274f) df -= 6.28318548f; else if (df < -3.14159274f) df += 6.28318548f;
            e.Facing = a.E.Facing + df * t;
            return e.Present;
        }

        /// <summary>每次画面采样调用一次，统计“别人定住”的比例。Unity 客户端每帧调用，无头客户端每 tick 调用。</summary>
        public void SampleRender(double nowMs, double frameMs)
        {
            if (!Welcomed || M.Snapshots < 10) return;
            double rt = RenderTick(nowMs);
            M.RenderSamples++;
            if (rt - ServerTick > 1.0) { M.RenderStarved++; M.StarvedMsSum += frameMs; }
            VisualImpacts(nowMs, rt, ProjectileTick(nowMs));
        }

        public int GetProjectiles(double nowMs, List<RemoteProjectile> dst)
        {
            dst.Clear();
            double rt = ProjectileTick(nowMs);
            lastEntRt = RenderTick(nowMs);
            double newest = (nowMs - tickOffsetMs) / dtMs;
            for (int i = 0; i < projs.Count; i++)
            {
                var p = projs[i];
                // 服务器已经不再报告它（命中或消失）就不再画
                if (rt < p.FirstTick || (ProjectileLead ? newest > p.LastTick + 2.5 : rt > p.LastTick + 1)) continue;
                var pp = ProjPos(p, rt);
                float ang = p.Angle;
                if (p.Lock >= 0) { Vec2 tp; if (ScreenPos(p.Lock, out tp) && Vec2.DistSq(tp, pp) > 0.01f) ang = (float)Math.Atan2(tp.Z - pp.Z, tp.X - pp.X); }
                dst.Add(new RemoteProjectile { Id = p.Id, Room = p.Room, Weapon = p.Weapon, Owner = p.Owner, Angle = ang, Pos = pp, Y = p.Y });
            }
            return dst.Count;
        }

        /// <summary>画面上某个单位的位置：自己用预测位置，别人用插值位置。</summary>
        bool ScreenPos(int id, out Vec2 pos)
        {
            if (id == Entity) { pos = Predicted.Pos; return Alive; }
            RemoteEntity e; bool st;
            if (GetRemote(id, lastEntRt, out e, out st) && e.Alive && !e.Hidden) { pos = e.Pos; return true; }
            pos = new Vec2(0, 0); return false;
        }
        double lastEntRt;

        Vec2 ProjPos(ProjTrack p, double rt)
        {
            if (p.Lock >= 0)
            {
                // 锁定弹道：从服务器最近一次报告的位置出发，朝目标在画面上的位置追过去，不越过目标
                Vec2 tp;
                if (!ScreenPos(p.Lock, out tp)) return p.LastPos;
                Vec2 to = tp - p.LastPos; float dist = to.Len;
                float adv = Rules.Weapons[p.Weapon].ProjectileSpeed * (float)Math.Max(0.0, (rt - p.LastTick) * dtMs / 1000.0);
                return adv >= dist || dist < 1e-4f ? tp : p.LastPos + to * (adv / dist);
            }
            float speed = Rules.Weapons[p.Weapon].ProjectileSpeed;
            float d = speed * (float)((rt - p.FirstTick) * dtMs / 1000.0);
            return p.FirstPos + new Vec2((float)Math.Cos(p.Angle), (float)Math.Sin(p.Angle)) * d;
        }
    }
}
