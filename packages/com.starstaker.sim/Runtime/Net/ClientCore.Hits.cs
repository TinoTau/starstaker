// 客户端核心：闪避判定一致性、命中争议（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：VisualImpacts、CompareIncoming、Expire、OnHitEvent、PredictShot、RayTargetOnScreen、MeleeTargetOnScreen、StepGhosts、GetOwnGhosts
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        // ------------------------------------------------------------------ 闪避判定一致性（飞向自己的弹道）
        void VisualImpacts(double nowMs, double entRt, double rt)
        {
            lastEntRt = entRt;
            for (int i = projs.Count - 1; i >= 0; i--)
            {
                var p = projs[i];
                if (entRt > p.LastTick + PlayerMotor.Ticks(ProjTrackKeepSec, Rules.TickHz)) { projs.RemoveAt(i); continue; }
                if (Entity < 0 || !Alive || p.Touched || p.Owner == Entity || p.Room != Predicted.Room) continue;
                if (rt < p.FirstTick) continue;
                RemoteEntity owner;
                bool st;
                if (!GetRemote(p.Owner, entRt, out owner, out st) || owner.Faction == Faction) continue;
                float rr = Rules.Units[Unit].Radius + Rules.ProjectileHitPad;
                // 弹道每帧飞出一两米，必须按“上一帧位置到这一帧位置”的线段判定，否则会穿过去
                // 提前显示时，弹道会飞过服务器最后一次报告的位置，按其射程上限截断
                double maxTick = p.FirstTick + Rules.Weapons[p.Weapon].Range / Rules.Weapons[p.Weapon].ProjectileSpeed * 1000.0 / dtMs;
                double r0 = Math.Max(p.FirstTick, Math.Min(lastImpactRt, rt)), r1 = Math.Min(rt, ProjectileLead ? maxTick : p.LastTick + 1);
                if (r1 < r0) continue;
                if (p.Lock >= 0)
                {
                    if (p.Lock != Entity) continue;
                    if (Vec2.DistSq(ProjPos(p, rt), Predicted.Pos) > rr * rr) continue;
                    goto touched;
                }
                // 画面上的弹道只有水平位置可信（高度不插值），所以按自己身体中心的高度判：只看水平方向擦没擦到
                float tt;
                if (!HitGeometry.Segment(Rules, OwnShape, ProjPos(p, r0), ProjPos(p, r1), Predicted.Y + Rules.SightHeight, Predicted.Pos, Predicted.Y, Rules.Units[Unit].Radius, out tt)) continue;
                touched:
                p.Touched = true; projs[i] = p;
                var v = Predicted.InvulnLeft > 0 ? HitVerdict.Dodged : (Predicted.SafeLeft > 0 ? HitVerdict.SafeZone : HitVerdict.Hit);
                double at;
                if (serverIncoming.TryGetValue(p.Id, out at))
                {
                    // 服务器已经判过：现在比较
                    CompareIncoming(p.Id, v);
                    serverIncoming.Remove(p.Id);
                }
                else { visualVerdict[p.Id] = v; visualAt[p.Id] = nowMs; }
            }
            lastImpactRt = rt;
            // 超时清理
            if (visualAt.Count > 0 || serverIncoming.Count > 0) Expire(nowMs);
        }

        double lastImpactRt = double.MaxValue;
        readonly Dictionary<int, HitVerdict> serverVerdict = new Dictionary<int, HitVerdict>();
        readonly List<int> tmpKeys = new List<int>();

        void CompareIncoming(int projId, HitVerdict visual)
        {
            HitVerdict sv;
            if (!serverVerdict.TryGetValue(projId, out sv)) return;
            serverVerdict.Remove(projId);
            if (sv == visual) M.IncomingAgree++; else M.IncomingDisagree++;
        }

        void Expire(double nowMs)
        {
            tmpKeys.Clear();
            foreach (var kv in visualAt) if (nowMs - kv.Value > 1500) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) { visualAt.Remove(tmpKeys[i]); visualVerdict.Remove(tmpKeys[i]); M.IncomingPhantom++; }
            tmpKeys.Clear();
            foreach (var kv in serverIncoming) if (nowMs - kv.Value > 1500) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) { serverIncoming.Remove(tmpKeys[i]); serverVerdict.Remove(tmpKeys[i]); M.IncomingUnseen++; }
        }

        void OnHitEvent(ClientEvent e, double nowMs)
        {
            if (e.B == Entity && e.P != 0 && e.D <= (int)HitVerdict.SafeZone)
            {
                // 别人的弹道打到我：记下服务器的判定，等画面上碰到时比较
                serverVerdict[e.P] = (HitVerdict)e.D;
                HitVerdict v;
                if (visualVerdict.TryGetValue(e.P, out v))
                {
                    visualVerdict.Remove(e.P); visualAt.Remove(e.P);
                    CompareIncoming(e.P, v);
                }
                else serverIncoming[e.P] = nowMs;
            }
            if (e.A == Entity)
            {
                // 我的出手被服务器判中
                for (int i = 0; i < ghosts.Count; i++)
                {
                    if (ghosts[i].Seq != e.C) continue;
                    var g = ghosts[i]; g.ServerHit = true; g.ServerTarget = e.B; ghosts[i] = g;
                    if (e.D == (int)HitVerdict.Dodged) M.ShotDodged++; else if (e.D == (int)HitVerdict.Blocked) M.ShotBlocked++; else if (e.D == (int)HitVerdict.TargetGone) M.ShotGone++;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ 命中争议（自己的出手）
        void PredictShot(uint seq, double nowMs, UnitDef def, InputCmd cmd)
        {
            var w = Rules.Weapons[def.Weapon];
            var dir = new Vec2((float)Math.Cos(Predicted.Facing), (float)Math.Sin(Predicted.Facing));
            if (w.Hitscan && LastResult.FiredHeavy)
            {
                // 激光横扫：一次打到多人，不做单发的命中预测，只画出横扫，结果以服务器为准
                OwnSweepUntilMs = nowMs + w.SweepShowSec * 1000.0;
                return;
            }
            M.Shots++;
            var g = new Ghost { Room = Predicted.Room, Seq = seq, Pos = Predicted.Pos, Y = Predicted.Y + Rules.SightHeight, FiredAt = nowMs, Hit = -1, ServerTarget = -1, Lock = -1 };
            if (w.Hitscan)
            {
                // 激光：出手即到，按玩家此刻看到的画面判定
                float bp = cmd.AutoPitch ? 0f : cmd.PitchRad;
                g.Melee = true; g.Done = true;
                g.Hit = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.SightHeight, dir, w.Range, nowMs, cmd.AutoPitch, bp);
                OwnBeamUntilMs = nowMs + 1000.0 * w.CooldownSec + 50.0; OwnBeamTarget = g.Hit; OwnBeamPitch = bp;
            }
            else if (w.ArcGravity > 0f)
            {
                // 榴弹：范围伤害，不做“瞄中了谁”的预测，只画出预测的抛物线
                M.Shots--;
                float ap;
                if (!cmd.AutoPitch) ap = cmd.PitchRad;
                else
                {
                    int at = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.SightHeight, dir, w.Range, nowMs, true, 0f);
                    RemoteEntity ae; bool ast;
                    ap = at >= 0 && GetRemote(at, RenderTick(nowMs), out ae, out ast)
                        ? Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, (float)Math.Sqrt(Vec2.DistSq(ae.Pos, Predicted.Pos)), ae.Y - Predicted.Y) : w.ArcDefaultPitchRad;
                }
                g.Area = true; g.Arc = w.ArcGravity;
                g.Vel = dir * (w.ProjectileSpeed * (float)Math.Cos(ap)); g.VelY = w.ProjectileSpeed * (float)Math.Sin(ap);
                g.DieAt = nowMs + 1000.0 * w.ArcLifeSec;
            }
            else if (w.ProjectileSpeed <= 0f)
            {
                // 近战：按玩家此刻看到的画面判定
                g.Melee = true; g.Done = true;
                // 与服务器一致：从出手前的位置算，够得着的距离是射程加上这次突进的距离
                g.Hit = MeleeTargetOnScreen(preFirePos, preFireY + LastResult.LungedY, dir, w.Range + LastResult.Lunged, nowMs);
            }
            else
            {
                float pitch = cmd.AutoPitch ? 0f : cmd.PitchRad;
                g.Vel = dir * (w.ProjectileSpeed * (float)Math.Cos(pitch)); g.VelY = w.ProjectileSpeed * (float)Math.Sin(pitch);
                g.DieAt = nowMs + 1000.0 * w.Range / w.ProjectileSpeed;
                // 与服务器相同的判定：出手这一刻，在我的画面上瞄中了谁
                g.Lock = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.SightHeight, dir, w.Range, nowMs, cmd.AutoPitch, pitch);
                if (g.Lock >= 0) { g.Hit = g.Lock; g.DieAt = nowMs + 1000.0 * Rules.LockedShotLifeMul * w.Range / w.ProjectileSpeed; }
            }
            ghosts.Add(g);
        }

        /// <summary>在我此刻的画面上瞄中了谁。几何与服务器的 Simulation.AimTarget 是同一个函数（HitGeometry.Aim），这里只负责列举画面上的敌人。</summary>
        int RayTargetOnScreen(Vec2 a, float ay, Vec2 dir, float range, double nowMs, bool autoPitch, float pitch)
        {
            float cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
            double rt = RenderTick(nowMs);
            int best = -1; float bestOff = float.MaxValue;
            for (int id = 0; id < EntityCount; id++)
            {
                RemoteEntity e; bool st;
                if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Room != Predicted.Room || !Rules.IsHostile(Faction, e.Faction)) continue;
                float off;
                int part; Vec2 aimPos; float aimY;
                if (!HitGeometry.AimUnit(Rules, OwnShape, a, ay, dir, cp, sp, autoPitch, range, Rules.Units[e.Unit], e.Size, VolumesOf(id, e.Unit, rt), null, e.Pos, e.Y, e.Facing, out off, out part, out aimPos, out aimY) || off >= bestOff) continue;
                if (!Terrain.Los(Predicted.Room, a, ay, aimPos, aimY)) continue;
                bestOff = off; best = id;
            }
            return best;
        }

        /// <summary>画面显示比服务器晚了多少毫秒；超过弹性命中的上限时，超出部分得不到补偿。</summary>
        public float ViewDelayMs { get { return rttAvg + InterpDelayMs; } }
        public bool ViewDelayOverCap { get { return Rules != null && Rules.LagCompMaxMs > 0f && ViewDelayMs > Rules.LagCompMaxMs; } }

        /// <summary>在我此刻的画面上近战打得到谁。几何与服务器的 Simulation.MeleeTarget 是同一个函数（HitGeometry.Melee）。</summary>
        int MeleeTargetOnScreen(Vec2 from, float fromY, Vec2 dir, float range, double nowMs)
        {
            double rt = RenderTick(nowMs);
            int best = -1; float bestD = float.MaxValue;
            for (int id = 0; id < EntityCount; id++)
            {
                RemoteEntity e; bool st;
                if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Room != Predicted.Room || !Rules.IsHostile(Faction, e.Faction)) continue;
                float d2;
                int part;
                if (!HitGeometry.MeleeUnit(Rules, OwnShape, from, fromY, dir, range, Rules.Units[e.Unit], e.Size, VolumesOf(id, e.Unit, rt), e.Pos, e.Y, e.Facing, out d2, out part)) continue;
                if (!Terrain.Los(Predicted.Room, from, fromY + Rules.SightHeight, e.Pos, e.Y + Rules.SightHeight)) continue;
                if (d2 < bestD) { bestD = d2; best = id; }
            }
            return best;
        }

        void StepGhosts(double nowMs)
        {
            double rt = RenderTick(nowMs);
            float dt = dtMs / 1000f;
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                var g = ghosts[i];
                var shape = rooms.Shape(g.Room); // 自己的子弹在出手时的那个房间里飞
                if (!g.Done && g.Lock >= 0)
                {
                    // 锁定的出手：自己的子弹追向目标在画面上的位置
                    RemoteEntity te; bool st2;
                    if (nowMs >= g.DieAt || !GetRemote(g.Lock, rt, out te, out st2) || !te.Alive || te.Room != g.Room) g.Done = true;
                    else
                    {
                        float sp3 = (float)Math.Sqrt(g.Vel.LenSq + g.VelY * g.VelY);
                        if (HitGeometry.Chase(shape, ref g.Pos, ref g.Y, ref g.Vel, ref g.VelY, te.Pos, te.Y + Rules.SightHeight, sp3, dt, 0f))
                        {
                            g.Pos = te.Pos; g.Y = te.Y + Rules.SightHeight; g.Done = true;
                        }
                    }
                    ghosts[i] = g;
                }
                else if (!g.Done)
                {
                    if (g.Arc > 0f) g.VelY -= g.Arc * shape.GravityScale(g.Y) * dt;
                    Vec2 a = g.Pos, b; float gya = g.Y, gyb;
                    shape.FromLocal(a, gya, g.Vel * dt, g.VelY * dt, out b, out gyb);
                    float gym = (gya + gyb) * 0.5f;
                    if (nowMs >= g.DieAt || !Terrain.Los(g.Room, a, gya, b, gyb) || Terrain.BlocksAt(g.Room, b, gyb)) g.Done = true; // BlocksAt 含“落到地面以下”
                    else
                    {
                        // 对着画面上的敌人做线段检测（与服务器同一个几何函数）
                        for (int id = 0; id < EntityCount && !g.Done; id++)
                        {
                            RemoteEntity e; bool st; float t;
                            if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Room != g.Room || !Rules.IsHostile(Faction, e.Faction)) continue;
                            int part;
                            if (HitGeometry.SegmentUnit(Rules, shape, a, b, gym, Rules.Units[e.Unit], e.Size, VolumesOf(id, e.Unit, rt), e.Pos, e.Y, e.Facing, out t, out part)) { g.Hit = id; g.Done = true; }
                        }
                        shape.Carry(a, b, ref g.Vel, ref g.VelY);
                        g.Pos = b; g.Y = gyb;
                    }
                    ghosts[i] = g;
                }
                if (nowMs - g.FiredAt < ShotTimeoutMs) continue;
                if (g.Area) { ghosts.RemoveAt(i); continue; } // 范围武器不计入“瞄中与否”的统计
                // 结算这次出手
                bool clientHit = g.Hit >= 0;
                if (clientHit && g.ServerHit) M.ShotAgree++;
                else if (clientHit) M.ShotClientOnly++;
                else if (g.ServerHit) M.ShotServerOnly++;
                ghosts.RemoveAt(i);
            }
        }

        /// <summary>自己这次出手在画面上的弹道位置（用于立即显示自己的子弹）。</summary>
        public int GetOwnGhosts(List<Vec2> dst)
        {
            dst.Clear();
            for (int i = 0; i < ghosts.Count; i++) if (!ghosts[i].Done && !ghosts[i].Melee) dst.Add(ghosts[i].Pos);
            return dst.Count;
        }

        /// <summary>同上，另外给出每发子弹的高度。</summary>
        public int GetOwnGhosts(List<Vec2> dst, List<float> heights)
        {
            dst.Clear(); heights.Clear();
            for (int i = 0; i < ghosts.Count; i++) if (!ghosts[i].Done && !ghosts[i].Melee) { dst.Add(ghosts[i].Pos); heights.Add(ghosts[i].Y); }
            return dst.Count;
        }

        // ---- 首领的方块体（ARC-R452）：姿势随快照下发，画面与预测的命中体积都按它摆 ----
        readonly System.Collections.Generic.Dictionary<int, BossBody.Work> bossWork = new System.Collections.Generic.Dictionary<int, BossBody.Work>();

        /// <summary>首领 id 在第 tick 个 tick（画面此刻显示的那个 tick）是什么姿势：最近一张快照里的姿势按差的 tick 数挪过去；不在名单里、那一招那时还没开始，都是站着。</summary>
        public BossPose BossPoseAt(int id, double tick)
        {
            for (int k = 0; k < Pve.Bosses; k++)
            {
                if (Pve.BossId[k] != id) continue;
                var p = Pve.BossPose[k];
                if (p.Kind == BossPose.Idle) return p;
                p.Ticks += (int)Math.Round(tick - Pve.BossTick);
                return p.Ticks < 0 ? new BossPose() : p;
            }
            return new BossPose();
        }

        /// <summary>首领 id 各部位的阶段（PartState 的阶段）；不在名单里都算完好。</summary>
        public int BossStage(int id, int part)
        {
            for (int k = 0; k < Pve.Bosses; k++) if (Pve.BossId[k] == id) return (Pve.BossStages[k] >> (2 * part)) & 3;
            return PartState.Intact;
        }

        /// <summary>首领 id 在第 tick 个 tick 摆好的方块与命中体积（身体坐标）；单位没有方块体返回 null。</summary>
        public BossBody.Work BossPlaced(int id, int unit, double tick)
        {
            var body = Rules.Units[unit].Body;
            if (body == null) return null;
            BossBody.Work w;
            if (!bossWork.TryGetValue(id, out w)) { w = new BossBody.Work(body); bossWork[id] = w; }
            return body.Place(BossPoseAt(id, tick), Rules.TickHz, w);
        }

        PartVolume[] VolumesOf(int id, int unit, double tick) { var w = BossPlaced(id, unit, tick); return w == null ? null : w.Volumes; }
    }
}
