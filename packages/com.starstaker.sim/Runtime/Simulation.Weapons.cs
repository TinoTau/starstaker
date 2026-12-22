// 各种出手（光束、横扫、抛射、爆炸）、硬直、瞄准与近战找目标、延迟补偿的历史位置。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>
        /// 沿一段（子弹走的这一步、近战够得着的那一段、激光照出去的那一条线）碰到堡垒的第一块：浮空组件扣它自己的耐久（ARC-R405、R409），
        /// 别的记到那一栋上（同一条伤害管线；自己人过不了阵营那一关）。武器都能拆建筑（TPL-R71“都能打”），子弹、近战、激光只走这一条。碰到了返回 true。
        /// </summary>
        bool HitFortAlong(int owner, int faction, int band, WeaponDef w, float amount, uint seq, int id, Vec2 a, float ay, Vec2 b, float by)
        {
            if (!Terrain.HasFort) return false;
            int solid = Terrain.FortSolidHit(a, ay, b, by);
            if (solid < 0) return false;
            if (Bake.IsFloat(Terrain.Fort.Parts[solid])) DamageFloat(Array.IndexOf(Terrain.FortFloatPart, solid), faction, amount);
            else if (Terrain.Fort.UnitOfSolid[solid] >= 0) Damage(owner, faction, band, octFirst + Terrain.Fort.UnitOfSolid[solid], w, amount, seq, id, -1);
            return true;
        }

        /// <summary>激光：出手即到。对同一目标持续命中则伤害逐渐升高，失焦或换目标即重置（GDD-02-R006.1）。</summary>
        void FireBeam(int i, Vec2 dir, WeaponDef w, float amount, uint seq, float rewind, InputCmd c, float rmul, float tolMul)
        {
            float pitch = c.AutoPitch ? 0f : c.PitchRad;
            int part;
            int t = AimTarget(i, dir, w.Range * rmul, rewind, c.AutoPitch, pitch, tolMul, out part);
            int pulse = Math.Max(1, Ticks(w.CooldownSec));
            // 按出手者自己的输入序号算间隔：网络卡顿不算停火
            bool paused = seq - E[i].LastPulseSeq > (uint)(pulse * w.FocusBreakPulses);
            E[i].LastPulseSeq = seq;
            // 聚焦还在不在（GDD-02-R006.1、EQP-56）：没有停火，离上一束照中聚焦目标不超过“一个脉冲 + 宽限”。宽限以内偏开了再照回来，倍率接着涨
            bool focused = !paused && E[i].FocusTarget >= 0 && E[E[i].FocusTarget].Alive && E[i].FocusTicks > 0 && Tick - E[i].FocusHitTick <= pulse + Ticks(w.FocusGraceSec);
            if (!focused) LoseFocus(i, w);
            // 微追踪（GDD-02-R006.2）：不停火的情况下，这一束与上一束之间准星动了（水平加俯仰），之后一小段时间里的伤害有倍率
            float aimNow = (float)Math.Atan2(dir.Z, dir.X), turned = Math.Abs(aimNow - E[i].BeamAim);
            if (turned > 3.14159274f) turned = 6.28318548f - turned;
            if (!paused && turned + Math.Abs(pitch - E[i].BeamPitch) >= w.MicroTrackMinRad) E[i].MicroTrackUntil = Tick + Ticks(w.MicroTrackHoldSec);
            if (paused) E[i].MicroTrackUntil = 0;
            E[i].BeamAim = aimNow; E[i].BeamPitch = pitch;
            if (t >= 0 && !c.AutoPitch && AimsAtObject(i, dir, pitch, w.Range * rmul)) t = -1; // 自己抬枪瞄着真眼：照在眼上，不照人
            // 俯视（自动俯仰）：这一束到目标的路上有打得中的敌方实体、或穿过身上挂着敌方子眼的队友，先照在眼上（“MOBA 模式下都应该先打眼”），与子弹同一个判断
            if (t >= 0 && c.AutoPitch && AnyStoppers && ObjectStops(E[i].M.Room, E[i].Faction, i, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, E[t].M.Pos, E[t].M.Y + Rules.SightHeight, amount)) { E[i].BeamTarget = -1; E[i].BeamUntilTick = Tick + pulse + Ticks(w.BeamShowGraceSec); return; }
            // 横扫接照射（EQP-62）：照到的是刚被自己横扫打中的人，直接从满聚焦开始；用掉即止
            if (t >= 0 && E[t].SweptBy == i && Tick <= E[t].SweptUntil)
            {
                E[t].SweptUntil = 0;
                E[i].FocusTarget = t; E[i].FocusTicks = (int)Math.Ceiling(w.FocusSec * Rules.TickHz); E[i].FocusHitTick = Tick;
            }
            if (E[i].FocusTarget < 0) E[i].FocusTarget = t; // 没有聚焦目标：照到谁就从谁聚起
            E[i].BeamTarget = t; E[i].BeamUntilTick = Tick + pulse + Ticks(w.BeamShowGraceSec);
            if (t < 0)
            {
                // 没有照到身体：这一束沿着枪口的方向（含俯仰）照出去，路上先碰到打得中的实体（真眼、能量站）就照在它上面，否则照在堡垒上（和子弹同一个先后）
                float cp = (float)Math.Cos(pitch), range = w.Range * rmul, y0 = E[i].M.Y + Rules.SightHeight;
                Vec2 end = E[i].M.Pos + dir * (range * cp); float endY = y0 + (float)Math.Sin(pitch) * range;
                if (!(AnyStoppers && ObjectStops(E[i].M.Room, E[i].Faction, i, E[i].M.Pos, y0, end, endY, amount))) HitFortAlong(i, E[i].Faction, BandOf(i), w, amount, seq, 0, E[i].M.Pos, y0, end, endY);
                return;
            }
            // 聚焦的倍率只给聚焦目标；宽限以内照到的别人（准星扫过去、或原目标被挡住）按基础伤害算，也不抢走聚焦
            bool onFocus = t == E[i].FocusTarget;
            float f = onFocus && w.FocusSec > 0f ? Math.Min(1f, E[i].FocusTicks / (w.FocusSec * Rules.TickHz)) : 0f;
            if (HeadAim(i, t, c.AutoPitch, pitch) || PartHeadshot(i, t, part, !c.AutoPitch)) { amount *= Rules.HeadshotMul; E[i].Headshots++; }
            if (Tick <= E[i].MicroTrackUntil) amount *= w.MicroTrackMul;
            Damage(i, E[i].Faction, BandOf(i), t, w, amount * (1f + (w.FocusMaxMul - 1f) * f), seq, 0, part);
            if (!onFocus) return;
            if (lastDamageHit) { E[i].FocusTicks += pulse; E[i].FocusHitTick = Tick; if (RogMain != null) CrossFocus(i, t, w); }
            else LoseFocus(i, w); // 被闪避：失焦
        }

        /// <summary>
        /// 给界面看的聚焦进度（脉冲累计的 tick 数）：还在开火才有，松开了键就是 0。
        /// 核心里的 FocusTicks 要到下一次开火才清（按输入序号判断停火，网络卡顿不算），直接下发的话松手后界面会停在旧值上。
        /// </summary>
        public int FocusShown(int i) { return Tick <= E[i].BeamUntilTick ? E[i].FocusTicks : 0; }

        /// <summary>失焦：倍率清零，没有聚焦目标了。</summary>
        void LoseFocus(int i, WeaponDef w)
        {
            if (E[i].FocusTicks > 0 && RogMain != null) CrossFocusLost(i, w);
            E[i].FocusTicks = 0; E[i].FocusTarget = -1;
        }

        /// <summary>激光重击：横扫面前的扇形，命中的敌人都受伤并硬直（GDD-02-R006.3）。闪避中的人不受影响。</summary>
        void FireSweep(int i, Vec2 dir, WeaponDef w, float amount, uint seq, float rewind, float rmul, float pitch)
        {
            Vec2 a = E[i].M.Pos; float ay = E[i].M.Y + Rules.SightHeight;
            E[i].BeamTarget = -2; E[i].BeamUntilTick = Tick + Ticks(w.SweepShowSec); E[i].FocusTicks = 0; // -2：横扫
            if (blockerCount > 0) SweepObjects(i, a, ay, dir, w, amount, rmul, pitch);
            int room = E[i].M.Room; var shape = Terrain.ShapeOf(room);
            for (int j = 0; j < Count; j++)
            {
                if (j == i || !Body(j) || !Rules.IsHostile(E[i].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                py += Rules.SightHeight;
                Vec2 h; float hy;
                shape.Local(a, ay, p, py, out h, out hy);
                float d = h.Len;
                if (d > w.SweepRange * rmul + Rules.Units[E[j].Unit].Radius || Math.Abs(hy) > w.SweepVertical) continue;
                if (d > w.SweepPointBlank && Vec2.Dot(h, dir) / d < w.SweepCos) continue;
                if (!Terrain.Los(room, a, ay, p, py)) continue;
                Damage(i, E[i].Faction, BandOf(i), j, w, amount, seq, 0, PartNear(j, a, ay));
                if (lastDamageHit) { Stagger(i, j, w.StaggerSec); if (w.SweepPrimeSec > 0f) { E[j].SweptBy = i; E[j].SweptUntil = Tick + Ticks(w.SweepPrimeSec); } }
            }
        }

        /// <summary>已经判定、要让这个人从哪个输入序号起生效的事（硬直、卡肉）提前几个 tick 约定：按他的画面落后多少算，这样他的预测不被拉回。不是玩家为 0。</summary>
        int PendLead(int e)
        {
            return E[e].ViewLag < 0f ? 0 : Math.Max(Ticks(Rules.StaggerLeadMinSec), Math.Min(Ticks(Rules.StaggerLeadMaxSec), (int)Math.Ceiling(E[e].ViewLag * Rules.StaggerLeadViewLagMul) + Ticks(Rules.StaggerLeadMarginSec)));
        }

        /// <summary>
        /// 让目标进入硬直，玩家、机器人、怪物走同一个函数（PVE-34）。目标统一记录次数：每次时长按比例衰减，第 4 次之后免疫一段时间（GDD-01-R007；比例与清零条件是占位）。
        /// 硬直不是立刻开始，而是从目标稍后的一个输入序号开始：这段提前量大约是他的网络往返时间，
        /// 这样他的客户端能在同一个序号上自己停下来，不会出现“先走出去再被拉回来”（NET-01）。
        /// </summary>
        void Stagger(int source, int target, float baseSec)
        {
            if (!E[target].Alive) return;
            TipByImpact(source, target, baseSec);   // 开着车的：冲击大过倾翻余量就翻（STN-R96.2，Simulation.Tip.cs）
            if (Tick < E[target].StaggerImmuneUntil || E[target].M.StaggerLeft > 0 || E[target].M.PendStagger > 0)
            {
                EmitStagger(source, target, 0f);
                return;
            }
            if (Tick - E[target].LastStaggerTick > Ticks(Rules.StaggerResetSec)) E[target].StaggerCount = 0;
            int n = Math.Min(E[target].StaggerCount, Rules.StaggerDecay.Length - 1);
            float sec = baseSec * Rules.StaggerDecay[n];
            E[target].StaggerCount++;
            E[target].LastStaggerTick = Tick;
            int ticks = Math.Max(1, Ticks(sec));
            if (E[target].StaggerCount >= Rules.StaggerDecay.Length)
            {
                E[target].StaggerCount = 0;
                E[target].StaggerImmuneUntil = Tick + ticks + Ticks(Rules.StaggerImmuneSec);
            }
            E[target].M.PendStagger = ticks;
            E[target].M.PendStaggerSeq = ActionSeq(target) + (uint)PendLead(target) + 1u;
            EmitStagger(source, target, sec);
        }

        /// <summary>
        /// 实体的“行动序号”：硬直约定从哪个序号开始，用的就是它。玩家按自己已处理的输入数走（Motor.cs 文件头），
        /// 机器人与怪物没有输入，按服务器 tick 走。
        /// </summary>
        uint ActionSeq(int e) { int q = SlotOf[e]; return q >= 0 ? LastSeq[q] : (uint)Tick; }

        void EmitStagger(int source, int target, float sec) { Emit(MatchEventType.Stagger, source, target, E[target].M.Pos, 0, sec); }

        /// <summary>榴弹：抛射。俯仰由客户端给；没有给（触屏、机器人）时朝瞄中的目标取低弹道，没瞄中就按武器的默认仰角抛出。</summary>
        void FireArc(int i, Vec2 dir, WeaponDef w, int weaponId, float amount, uint seq, float rewind, InputCmd c, float rmul, float tolMul)
        {
            float pitch;
            if (!c.AutoPitch) pitch = c.PitchRad;
            else
            {
                int part;
                int t = AimTarget(i, dir, w.Range, rewind, true, 0f, tolMul, out part);
                if (t >= 0)
                {
                    Vec2 ar; float ary;
                    Terrain.ShapeOf(E[i].M.Room).Local(E[i].M.Pos, E[i].M.Y, E[t].M.Pos, E[t].M.Y, out ar, out ary);
                    pitch = Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, ar.Len, ary);
                }
                else pitch = w.ArcDefaultPitchRad;
            }
            SpawnProjectile(i, dir * (float)Math.Cos(pitch), (float)Math.Sin(pitch), w, weaponId, amount, seq);
            // 高角度抛射提高伤害及冲击范围（GDD-02-R007.2；曲线待测，占位为 30 度到 75 度线性）
            float hi = (pitch - w.HighArcFromRad) / w.HighArcSpanRad;
            if (hi < 0f) hi = 0f; else if (hi > 1f) hi = 1f;
            Proj[ProjCount - 1].Arc = true;
            Proj[ProjCount - 1].DieTick = Tick + Ticks(w.ArcLifeSec);
            Proj[ProjCount - 1].Damage = amount * (1f + w.HighArcBonus * hi);
            Proj[ProjCount - 1].Blast = w.BlastRadius * (1f + w.HighArcBonus * hi) * rmul; // 榴弹的范围维度放大爆炸半径（射程由初速决定，不变）
            if (RogMain != null) CrossOnProjectile(i, default(MotorResult), w, hi);
        }

        /// <summary>爆炸：范围内的敌方都受伤；不伤队友也不伤自己（CMB-09）；掩体挡得住。</summary>
        void Explode(int p, Vec2 at, float y)
        {
            tallyOn = Proj[p].QuickDodge; dmgTally = 0f;
            bool muted = sixMuted; sixMuted = muted || Proj[p].Derived;
            BlastAt(Proj[p].Room, Proj[p].Owner, Proj[p].Faction, Proj[p].Band, Rules.Weapons[Proj[p].Weapon], Proj[p].Damage, Proj[p].Blast, Proj[p].ShotSeq, Proj[p].Id, at, y);
            sixMuted = muted;
            if (tallyOn) { tallyOn = false; if (dmgTally > 0f && E[Proj[p].Owner].Alive) QuickDodge(Proj[p].Owner); } // R025：高角度抛射命中后闪避快速冷却
        }

        /// <summary>
        /// 按“目标最大护盾的比例”算伤害的武器（三角雷）打在 j 身上是多大的比例：运输船、建筑 3%（SQD-08）；精英、首领 10%（EQP-07）；其余 33%（GDD-01-R009.3）。
        /// 数值都在 WeaponDef 上。
        /// </summary>
        float ShieldFractionAgainst(WeaponDef w, int j)
        {
            var d = Rules.Units[E[j].Unit];
            if (d.Structure || E[j].Kind == EntityKind.Structure) return w.StructureShieldFraction;
            return d.Heavy && w.HeavyShieldFraction > 0f ? w.HeavyShieldFraction : w.MaxShieldFraction;
        }

        /// <summary>在 room 号房间的 at 处、高度 y 炸开一次（榴弹落点、三角雷）：唯一的爆炸结算。只炸得到同一个房间里的。</summary>
        public void BlastAt(int room, int owner, int faction, int band, WeaponDef w, float amount, float radius, uint seq, int id, Vec2 at, float y)
        {
            if (Events != null)
            {
                var e = new MatchEvent { Tick = Tick, Type = MatchEventType.Explode, A = owner, B = (int)(radius * 10f),
                                         P = (int)(Math.Max(0f, y) * 100f), X = at.X, Z = at.Z, V = radius };
                Events.OnEvent(in e);
            }
            float ey = y + Rules.BlastLosLift;
            if (Terrain.Mech != null) MechBlast(room, at, y, radius);   // 爆炸也拨得动开关
            if (blockerCount > 0) BlastObjects(room, faction, w, amount, radius, at, y);
            // 爆炸也炸敌方的墙（EQP-70，用户 2026-12-11：“榴弹炮爆炸也应该能炸敌方的墙，按固定伤害来算”）：碰到的每个象限各吃一次，
            // 数值与炸到单位的同一个（固定伤害；三角雷这类按比例的对建筑是 3%，SQD-08）
            // 爆炸按位置也伤到浮空组件（ARC-R410：流弹和范围伤害按位置照样伤到）
            for (int floats = Terrain.FortFloatsInBlast(at, y, radius), k = 0; floats != 0; k++, floats >>= 1) if ((floats & 1) != 0) DamageFloat(k, faction, amount);
            var walls = Terrain.FortBuildingsInBlast(at, y, radius);
            for (int k = 0; !walls.IsEmpty && k < Terrain.FortBuildings; k++)
            {
                int oe = octFirst + k;
                if (!walls.Has(k) || !E[oe].Alive || !Rules.IsHostile(faction, E[oe].Faction)) continue;
                Damage(owner, faction, band, oe, w, w.MaxShieldFraction > 0f ? MaxShieldOf(oe) * ShieldFractionAgainst(w, oe) : amount, seq, id, -1);
            }
            var shape = Terrain.ShapeOf(room);
            for (int j = 0; j < E.Length; j++)
            {
                if (!HostileBody(j, room, faction)) continue;
                float reach = radius + Rules.Units[E[j].Unit].Radius;
                Vec2 xr; float dy;
                shape.Local(at, y, E[j].M.Pos, E[j].M.Y + Rules.SightHeight, out xr, out dy);
                if (xr.LenSq + dy * dy > reach * reach) continue;
                if (!Terrain.Los(room, at, ey, E[j].M.Pos, E[j].M.Y + Rules.SightHeight)) continue;
                Damage(owner, faction, band, j, w, w.MaxShieldFraction > 0f ? MaxShieldOf(j) * ShieldFractionAgainst(w, j) : amount, seq, id, PartNear(j, at, y));
                if (lastDamageHit && w.StaggerSec > 0f) Stagger(owner, j, w.StaggerSec); // 爆炸带冲击（CMB-16）
            }
        }

        /// <summary>某个实体在 rewind 个 tick 之前、在 room 号房间里的位置。那时不在场（已死亡、未投放）或者不在这个房间返回 false。</summary>
        bool PastPos(int e, int room, float rewind, out Vec2 p, out float y)
        {
            // 历史在每个 tick 结束时记录：客户端画面显示的 tick v 对应 posHist[v]。本 tick 尚未结束，最近一条是 Tick-1
            float t = Tick - rewind;
            if (t > Tick - 1) t = Tick - 1;
            int t0 = (int)Math.Floor(t);
            float f = t - t0;
            int a = ((t0 % PosHist) + PosHist) % PosHist, b = (a + 1) % PosHist;
            p = posHist[e][a]; y = yHist[e][a];
            if (!aliveHist[e][a] || roomHist[e][a] != room) return false;
            if (f > 0f && aliveHist[e][b] && roomHist[e][b] == room && Vec2.DistSq(posHist[e][a], posHist[e][b]) < Rules.RewindTeleportDist * Rules.RewindTeleportDist) { p = posHist[e][a] + (posHist[e][b] - posHist[e][a]) * f; y += (yHist[e][b] - y) * f; }
            return true;
        }

        void RecordHistory()
        {
            int h = Tick % PosHist;
            for (int i = 0; i < Count; i++)
            {
                posHist[i][h] = E[i].M.Pos; yHist[i][h] = E[i].M.Y; roomHist[i][h] = E[i].M.Room;
                aliveHist[i][h] = E[i].Alive && E[i].Deployed;
            }
            RecordBossHistory(h);
        }

        /// <summary>
        /// 瞄中了谁（弹性命中，NET-02）：沿瞄准方向的射线，对着 rewind 个 tick 之前各个敌对实体的位置判定，取瞄得最准的那个。
        /// 激光、直射弹道的锁定、俯仰交给服务器的榴弹都用它。几何在 HitGeometry.Aim，客户端预测用的是同一个函数。
        /// </summary>
        int AimTarget(int attacker, Vec2 dir, float range, float rewind, bool autoPitch, float pitch, float tolMul, out int part)
        {
            part = -1;
            Vec2 a = E[attacker].M.Pos;
            float ay = E[attacker].M.Y + Rules.SightHeight;
            float cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
            int room = E[attacker].M.Room; var shape = Terrain.ShapeOf(room);
            int best = -1; float bestOff = float.MaxValue;
            for (int j = 0; j < Count; j++)
            {
                if (j == attacker || !Body(j) || !Rules.IsHostile(E[attacker].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                float off, aimY; int k; Vec2 aimPos;
                float jf; var jv = PastVolumesOf(j, rewind, out jf);   // 首领当时的姿势与朝向（ARC-R499）
                if (!HitGeometry.AimUnit(Rules, shape, a, ay, dir, cp, sp, autoPitch, range, Rules.Units[E[j].Unit], SizeOf(j), jv, Parts[j], p, py, jf, tolMul, out off, out k, out aimPos, out aimY) || off >= bestOff) continue;
                if (!Terrain.Los(room, a, ay, aimPos, aimY)) continue;
                bestOff = off; best = j; part = k;
            }
            return best;
        }

        /// <summary>
        /// 近战打中了谁：射程内、正面扇形内、无遮挡的敌对实体里最近的一个，位置取 rewind 个 tick 之前的。
        /// 几何在 HitGeometry.Melee，客户端预测用的是同一个函数。
        /// </summary>
        int MeleeTarget(int attacker, Vec2 from, float fromY, Vec2 dir, float range, float rewind, out int part)
        {
            part = -1;
            int room = E[attacker].M.Room; var shape = Terrain.ShapeOf(room);
            int best = -1; float bestD = float.MaxValue;
            for (int j = 0; j < Count; j++)
            {
                if (j == attacker || !Body(j) || !Rules.IsHostile(E[attacker].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                float d2; int k;
                float jf; var jv = PastVolumesOf(j, rewind, out jf);
                if (!HitGeometry.MeleeUnit(Rules, shape, from, fromY, dir, range, Rules.Units[E[j].Unit], SizeOf(j), jv, p, py, jf, out d2, out k)) continue;
                if (!Terrain.Los(room, from, fromY + Rules.SightHeight, p, py + Rules.SightHeight)) continue;
                if (d2 < bestD) { bestD = d2; best = j; part = k; }
            }
            return best;
        }

        /// <summary>
        /// 近战的范围攻击（横挥、大风车）：够得着的敌人都挨一下；高度够得着的敌方实体（真眼、能量站）也挨一下。
        /// arc 为真只打 dir 正面的扇形，为假打周围一圈。返回打中了几个身体。
        /// </summary>
        int MeleeArea(int i, Vec2 from, float fromY, Vec2 dir, float reach, float arcCos, float amount, WeaponDef w, uint seq, float rewind, bool staggers, float charge, int layers, int skip)
        {
            int hits = 0;
            bool around = arcCos <= -1f, narrow = arcCos > Rules.MeleeArcCos; // 比默认的扇形还窄的（劈砍）在这里另外卡一道
            int room = E[i].M.Room; var shape = Terrain.ShapeOf(room);
            for (int j = 0; j < Count; j++)
            {
                if (j == i || j == skip || !Body(j) || !Rules.IsHostile(E[i].Faction, E[j].Faction)) continue;
                Vec2 p; float py;
                if (!PastPos(j, room, rewind, out p, out py)) continue;
                Vec2 toward = p - from;
                Vec2 d = !around || toward.LenSq < 1e-6f ? dir : toward.Normalized;
                if (narrow && toward.LenSq > Rules.MeleePointBlank * Rules.MeleePointBlank && (toward.X * dir.X + toward.Z * dir.Z) < arcCos * toward.Len) continue;
                float d2; int part;
                float jf; var jv = PastVolumesOf(j, rewind, out jf);
                if (!HitGeometry.MeleeUnit(Rules, shape, from, fromY, d, reach, Rules.Units[E[j].Unit], SizeOf(j), jv, p, py, jf, out d2, out part)) continue;
                if (!Terrain.Los(room, from, fromY + Rules.SightHeight, p, py + Rules.SightHeight)) continue;
                Damage(i, E[i].Faction, BandOf(i), j, w, amount, seq, 0, part);
                if (!lastDamageHit) continue;
                if (staggers) Stagger(i, j, StaggerSecFor(w));
                if (hits++ == 0 && RogMain != null) CrossMeleeHit(i, j, amount, layers, charge);
            }
            if (blockerCount > 0) AreaObjects(i, from, fromY, dir, reach, around ? -2f : Math.Max(arcCos, Rules.MeleeArcCos), amount);
            return hits;
        }

        /// <summary>玩家抬枪瞄的那条线在目标身上落在头的高度（EQP-48）。自动俯仰（俯视、触屏）不算；有部位的目标（首领）按部位算，不在这里。</summary>
        bool HeadAim(int i, int t, bool autoPitch, float pitch)
        {
            if (autoPitch || t < 0 || !CanHeadshot(i, t) || Parts[t] != null) return false;   // 有部位的按部位算（PartHeadshot）
            float d = Toward(i, E[t].M.Pos).Len;
            return InHead(t, E[i].M.Y + Rules.SightHeight + (float)Math.Tan(pitch) * d);
        }

        /// <summary>
        /// i 打 t 有没有爆头这回事：玩家打没有部位的目标，而且主武器的追踪等级是 0（ROG-08，用户 2026-12-10：“爆头确实和追踪冲突，也就是让玩家自己选择，
        /// 如果升级了追踪等级，就无法进行爆头操作了”）。能量站的增益把追踪抬到 1 级的那段时间也算升了级。
        /// </summary>
        bool CanHeadshot(int i, int t) { return E[i].Kind == EntityKind.Player && MainLevel(i, Rog.Track) == 0; }
        /// <summary>有部位的目标（巨大化的首领）：自己抬枪瞄、打在头这个部位上就是爆头（ARC-R487“爆头对首领和精英都有效”）。</summary>
        bool PartHeadshot(int i, int t, int part, bool manual) { return manual && Parts[t] != null && part == MatchRuleSet.PartHead && CanHeadshot(i, t); }

        /// <summary>高度 y 在实体 t 身上是不是头：身高的 HeadFromFrac 以上、头顶再往上 HeadAbove 以内。</summary>
        bool InHead(int t, float y)
        {
            float h = Rules.HeightOf(Rules.Units[E[t].Unit]);
            float rel = y - E[t].M.Y;
            return rel >= h * Rules.HeadFromFrac && rel <= h + Rules.HeadAbove;
        }

        /// <summary>机器人、怪物朝单位 t 出手一次（冷却没好就不出）。part：近战打在目标的哪个部位（-1 为没有）。</summary>
        void Attack(int i, int t, WeaponDef w, int weaponId, int part)
        {
            if (Tick < E[i].NextAttackTick) return;
            // 3 级文明起土著带肉鸽等级（PVE-110）：速度缩短出手间隔，范围放大射程，追踪让远程弹道锁定——都与玩家同一套算法
            // 机器人随机一个维度 3 级（GDD-06-R002.3）：同一套算法，只是三个维度不一样高
            int rogRange = NpcRog(i, Rog.Range), rogTrack = NpcRog(i, Rog.Track), rog = Math.Max(rogRange, rogTrack);
            E[i].NextAttackTick = Tick + Ticks(Rules.Growth.Cooldown(w.CooldownSec, NpcRog(i, Rog.Speed)));
            StatusOnAttack(i);
            float amount = w.Damage * PartMul(i, PartEffect.DamageMul);
            if (w.ProjectileSpeed <= 0f && w.WindupSec > 0f) { E[i].M.WindLeft = Ticks(w.WindupSec); E[i].WindTargetPlus1 = t + 1; E[i].WindPart = part; return; } // 有前摇的近战：先举手，走完再结算
            if (w.ProjectileSpeed <= 0f) Damage(i, E[i].Faction, BandOf(i), t, w, amount, 0, 0, part);
            else
            {
                // 机器人、怪物的远程会打偏（PVE-119）：飞着出手更容易偏。偏的那一发从目标身边擦过去，也不会锁定
                var me = Rules.Units[E[i].Unit];
                bool miss = combatRng.Next01() < (me.FlyHeight > 0f ? Rules.NpcMissChanceFlying : Rules.NpcMissChance);
                Vec2 aimAt = E[t].M.Pos;
                if (miss)
                {
                    Vec2 to = (aimAt - E[i].M.Pos).Normalized;
                    aimAt = aimAt + new Vec2(-to.Z, to.X) * ((Rules.Units[E[t].Unit].Radius + Rules.NpcMissBy) * (combatRng.Next01() < 0.5f ? 1f : -1f));
                }
                Shoot(i, aimAt, E[t].M.Y - E[i].M.Y, w, weaponId, amount);
                if (rog > 0 && miss) Proj[ProjCount - 1].DieTick = Tick + Ticks(w.Range * Rules.Growth.RangeMul(rogRange) / w.ProjectileSpeed);
                else if (rog > 0)
                {
                    float range = w.Range * Rules.Growth.RangeMul(rogRange);
                    Proj[ProjCount - 1].DieTick = Tick + Ticks(range / w.ProjectileSpeed);
                    if (rogTrack > 0 && combatRng.Next01() < Rules.Pve.NativeLockPerLevel * rogTrack) { Proj[ProjCount - 1].Lock = t; Proj[ProjCount - 1].DieTick = Tick + Ticks(Rules.LockedShotLifeMul * range / w.ProjectileSpeed) + Ticks(Rules.LockedShotGraceSec); }
                }
            } // 朝目标身体中心射击（目标可能在空中）：两人的枪口、身体中心离脚底一样高，所以高度差就是脚底的高度差
        }

        /// <summary>机器人、怪物朝一个点射出一发不锁定的弹道。pos：那一点的地面坐标；dy：它比枪口高多少。</summary>
        void Shoot(int i, Vec2 pos, float dy, WeaponDef w, int weaponId, float amount)
        {
            Vec2 h = pos - E[i].M.Pos;
            float hl = h.Len, l3 = (float)Math.Sqrt(hl * hl + dy * dy);
            if (l3 < 1e-4f) SpawnProjectile(i, h.Normalized, 0f, w, weaponId, amount, 0);
            else SpawnProjectile(i, h * (1f / l3), dy / l3, w, weaponId, amount, 0);
        }

        /// <summary>dir 是三维单位方向的水平分量，dirY 是纵向分量。</summary>
        void SpawnProjectile(int owner, Vec2 dir, float dirY, WeaponDef w, int weaponId, float amount, uint shotSeq)
        {
            SpawnProjectileFrom(owner, E[owner].M.Room, E[owner].M.Pos, E[owner].M.Y + Rules.SightHeight, dir, dirY, w, weaponId, amount, shotSeq);
        }

        /// <summary>从 room 号房间里的一点（pos、高度 y）射出：载具的火炮从它摆在车上的位置出手（ARC-R269）；别的都从出手者的枪口（上面那个）。</summary>
        void SpawnProjectileFrom(int owner, int room, Vec2 pos, float y, Vec2 dir, float dirY, WeaponDef w, int weaponId, float amount, uint shotSeq)
        {
            if (ProjCount == Proj.Length) Array.Resize(ref Proj, Proj.Length * 2);
            if (nextProjId == 0) nextProjId = 1;
            Proj[ProjCount++] = new Projectile
            {
                Room = (byte)room, Pos = pos, Vel = dir * w.ProjectileSpeed, Y = y, VelY = dirY * w.ProjectileSpeed, Owner = owner, Faction = E[owner].Faction,
                Weapon = (short)weaponId, DieTick = Tick + Ticks(w.Range / w.ProjectileSpeed), Damage = amount, ShotSeq = shotSeq, Id = nextProjId++, Lock = -1, Part = -1, Band = (byte)BandOf(owner),
            };
        }
    }
}
