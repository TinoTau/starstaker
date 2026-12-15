// 首领的动作模组在模拟里的那一半（BOSS-R01 至 R04、ARC-R452）：姿势、命中体积、选招、生效段扫到谁。身体与招式的数据在 BossBody.cs。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>每个有方块体的单位在模拟里的一份运行时数据：只有这一处，按实体号取（Rt）。</summary>
        sealed class BossRuntime
        {
            public BossBody.Work Work, WorkPast;                 // 摆好的方块与体积：此刻的；延迟补偿回溯时用的（不和此刻的那一份抢）
            public readonly HashSet<int> Struck = new HashSet<int>();   // 这一招已经打过谁（每招每个目标只挨一次）
            public BossPose[] PoseHist; public float[] FacingHist;      // 和位置同一个环形历史里的姿势与朝向（ARC-R499）
            public Vec3[] BodyLast; public int BodyLastTick = -2;       // 身上每根柱子上一个 tick 在哪（x、顶面、z），哪个 tick 记的（带着站在上面的走，ARC-R514）
        }
        BossRuntime[] bossRt = new BossRuntime[0];
        BossRuntime Rt(int e)
        {
            if (bossRt.Length != Count) bossRt = new BossRuntime[Count];
            return bossRt[e] ?? (bossRt[e] = new BossRuntime());
        }

        /// <summary>单位 e 此刻的姿势：被打出硬直是跪倒；正在出招是那一招走到第几个 tick；否则站着。没有方块体的单位也返回“站着”。</summary>
        public BossPose BossPoseOf(int e)
        {
            if (E[e].M.StaggerLeft > 0 && E[e].BossDownSeen >= Tick - 1 && E[e].BossDownSeen > 0) return new BossPose { Kind = BossPose.Down, Ticks = Tick - E[e].BossDownTick + 1 };
            if (E[e].BossMove > 0) return new BossPose { Kind = E[e].BossMove, Ticks = Tick - E[e].BossMoveTick };
            return new BossPose();
        }

        BossBody.Work BossWorkOf(int e, BossBody body)
        {
            var rt = Rt(e);
            return body.Place(BossPoseOf(e), Rules.TickHz, rt.Work ?? (rt.Work = new BossBody.Work(body)));
        }

        /// <summary>单位 e 此刻的命中体积（身体坐标）；没有部位的单位返回 null（按身体判定）。</summary>
        public PartVolume[] VolumesOf(int e)
        {
            var body = Rules.Units[E[e].Unit].Body;
            return body == null ? null : BossWorkOf(e, body).Volumes;
        }

        /// <summary>延迟补偿回溯首领的姿势（ARC-R499）：每个 tick 结束时把有方块体的首领的姿势与朝向记进和位置同一个环形历史里（h 是这一格）。</summary>
        void RecordBossHistory(int h)
        {
            for (int k = 0; k < BossCount; k++)
            {
                int b = BossAt(k);
                if (b < 0 || Rules.Units[E[b].Unit].Body == null) continue;
                var rt = Rt(b); var pose = BossPoseOf(b);
                if (rt.PoseHist == null)
                {
                    // 刚有方块体（巨大化的那一刻）：之前的历史都按现在的算
                    rt.PoseHist = new BossPose[PosHist]; rt.FacingHist = new float[PosHist];
                    for (int q = 0; q < PosHist; q++) { rt.PoseHist[q] = pose; rt.FacingHist[q] = E[b].M.Facing; }
                }
                rt.PoseHist[h] = pose; rt.FacingHist[h] = E[b].M.Facing;
            }
        }

        /// <summary>
        /// rewind 个 tick 之前单位 e 的命中体积与朝向：出手的人画面上看到的是那时候的首领，位置已经回溯（PastPos），姿势与朝向也按那时候的算。
        /// 没有方块体的单位返回 null、现在的朝向；rewind 为 0 或没有历史时就是现在的。
        /// </summary>
        PartVolume[] PastVolumesOf(int e, float rewind, out float facing)
        {
            facing = E[e].M.Facing;
            var body = Rules.Units[E[e].Unit].Body;
            if (body == null) return null;
            var rt = Rt(e);
            if (rewind <= 0f || rt.PoseHist == null) return VolumesOf(e);
            int t0 = (int)Math.Floor(Math.Min(Tick - rewind, Tick - 1f));
            int a = ((t0 % PosHist) + PosHist) % PosHist;
            facing = rt.FacingHist[a];
            return body.Place(rt.PoseHist[a], Rules.TickHz, rt.WorkPast ?? (rt.WorkPast = new BossBody.Work(body))).Volumes;
        }

        /// <summary>
        /// 巨大化首领身上的方块放进“会挡人的实体”里（ARC-R497、R513 至 R515）：每个 tick 在玩家移动之前由 BuildField 调。
        /// 连同每根柱子这一个 tick 挪了多少（和上一个 tick 记下的位置比），站在上面的才带得走。
        /// </summary>
        void AddBossBodies(MotorField field)
        {
            for (int k = 0; k < BossCount; k++)
            {
                int b = BossAt(k);
                if (b < 0 || !E[b].Alive || !E[b].Deployed || Rules.Units[E[b].Unit].Body == null) continue;
                var vols = VolumesOf(b); var rt = Rt(b);
                bool known = rt.BodyLast != null && rt.BodyLast.Length == vols.Length && rt.BodyLastTick == Tick - 1;   // 上一个 tick 也摆过：才算得出这一个 tick 挪了多少
                if (rt.BodyLast == null || rt.BodyLast.Length != vols.Length) rt.BodyLast = new Vec3[vols.Length];
                rt.BodyLastTick = Tick;
                field.AddBody(vols, E[b].M.Pos, E[b].M.Y, E[b].M.Facing, E[b].M.Room, E[b].Faction, b, rt.BodyLast, known);
            }
        }

        /// <summary>单位 e 的部位 part 此刻在场地里的那一处（主方块的球心）与球的半径。</summary>
        public void PartCentreOf(int e, int part, out Vec2 c, out float cy, out float radius)
        {
            HitGeometry.PartCentre(Rules.Units[E[e].Unit].Body, VolumesOf(e), part, E[e].M.Pos, E[e].M.Y, E[e].M.Facing, out c, out cy, out radius);
        }

        /// <summary>首领此刻是不是在收招（破绽，BOSS-P04）：这时挨的打有加成。</summary>
        public bool BossOpen(int e)
        {
            var body = Rules.Units[E[e].Unit].Body; float k;
            return body != null && E[e].BossMove > 0 && E[e].M.StaggerLeft <= 0 && body.PhaseOf(E[e].BossMove - 1, Tick - E[e].BossMoveTick, Rules.TickHz, out k) == BossPhase.Recover;
        }

        /// <summary>
        /// 有方块体的单位每个 tick 走一次（在 UnitBrains 里、硬直之后）：正在出招就把这一招往下走（原地不动、不转身；生效段结算扫到的人），返回 true；没在出招返回 false。
        /// </summary>
        bool BossMoveStep(int i, BossBody body)
        {
            if (E[i].BossMove == 0) return false;
            int move = E[i].BossMove - 1, ticks = Tick - E[i].BossMoveTick; float k;
            var phase = body.PhaseOf(move, ticks, Rules.TickHz, out k);
            if (phase == BossPhase.None) { E[i].BossMove = 0; E[i].BossNextMoveTick = Tick + Ticks(body.MoveGapSec); return false; }
            E[i].M.Vel = new Vec2(0f, 0f);
            if (phase == BossPhase.Active && (!body.Moves[move].ImpactOnly || k >= 1f)) BossStrike(i, body, body.Moves[move]);
            return true;
        }

        /// <summary>硬直打断出招（与小怪的前摇被打断同一条，PVE-34）；记下从哪个 tick 起跪倒。</summary>
        void BossStaggered(int i)
        {
            E[i].BossMove = 0;
            if (E[i].BossDownSeen != Tick - 1) E[i].BossDownTick = Tick;   // 上一个 tick 不在硬直里：这是新的一次
            E[i].BossDownSeen = Tick;
        }

        /// <summary>
        /// 生效段：招式指定的那几个部位此刻的体积（往外再算 Reach）碰到的敌方身体各挨一下——每招每个目标只挨一次；
        /// 走统一的伤害入口（闪避的无敌、安全区照常挡得住）。隔着墙、掩体打不到。打不到堡垒的建筑（拆墙走原来那一条）。
        /// </summary>
        void BossStrike(int i, BossBody body, BossMove m)
        {
            var vols = BossWorkOf(i, body).Volumes;
            var w = Rules.Weapons[Rules.Units[E[i].Unit].Weapon];
            float amount = w.Damage * m.DamageMul * PartMul(i, PartEffect.DamageMul);
            int room = E[i].M.Room, f = E[i].Faction;
            for (int j = 0; j < Count; j++)
            {
                if (j == i || !HostileBody(j, room, f) || Rt(i).Struck.Contains(j)) continue;
                if (Toward(i, E[j].M.Pos).LenSq > (body.Bound + m.Reach + 2f) * (body.Bound + m.Reach + 2f)) continue;
                var td = Rules.Units[E[j].Unit];
                float feet = E[j].M.Y, top = feet + Rules.HeightOf(td), tr = td.Radius * SizeOf(j);
                if (m.GroundOnly && feet > Terrain.Ground(room, E[j].M.Pos.X, E[j].M.Pos.Z, feet) + Rules.Pve.Boss.GroundedWithin) continue;
                for (int v = 0; v < vols.Length; v++)
                {
                    if ((m.Strike & (1 << vols[v].Part)) == 0) continue;
                    Vec2 c; float cy;
                    HitGeometry.VolumeCentre(in vols[v], E[i].M.Pos, E[i].M.Y, E[i].M.Facing, out c, out cy);
                    float r = vols[v].Radius + m.Reach;
                    if (Vec2.DistSq(c, E[j].M.Pos) > (r + tr) * (r + tr)) continue;
                    if (!m.GroundOnly && (cy - r > top || cy + r < feet)) continue;   // 震波贴着地面走，不看高度；别的招要在高度上碰得到
                    // 隔着墙打不到（r328，Unity 里看到人在堡垒外墙里面被墙外的首领扫中）：从首领的身体中间到目标之间有东西挡着就不算
                    if (!Terrain.Los(room, E[i].M.Pos, E[i].M.Y + Rules.Pve.Boss.StrikeFromHeight, E[j].M.Pos, feet + Rules.SightHeight)) break;
                    Rt(i).Struck.Add(j);
                    Damage(i, f, BandOf(i), j, w, amount, 0, 0, -1);
                    break;
                }
            }
        }

        /// <summary>
        /// 没在出招的首领选一招（每个 tick 问一次）：按 Moves 的先后，先看手上的目标 target 在不在这一招的范围里，再看别的敌方玩家——
        /// 追着尾巴砍的人不是它的目标也会挨甩尾。选中了就开始前摇，返回 true。
        /// </summary>
        bool BossPickMove(int i, BossBody body, int target)
        {
            if (Tick < E[i].BossNextMoveTick) return false;
            for (int pass = 0; pass < 2; pass++)
                for (int m = 0; m < body.Moves.Length; m++)
                {
                    if (pass == 0) { if (target < 0 || !BossInZone(i, body.Moves[m], target)) continue; }
                    else
                    {
                        bool any = false;
                        for (int q = 0; q < SlotEntity.Length && !any; q++)
                        {
                            int j = SlotEntity[q];
                            any = j != target && HostileBody(j, E[i].M.Room, E[i].Faction) && BossInZone(i, body.Moves[m], j);
                        }
                        if (!any) continue;
                    }
                    E[i].BossMove = (byte)(m + 1); E[i].BossMoveTick = Tick; E[i].M.Vel = new Vec2(0f, 0f);
                    Rt(i).Struck.Clear();
                    StatusOnAttack(i);
                    return true;
                }
            return false;
        }

        /// <summary>单位 j 在不在首领 i 的招式 m 的范围里：离身体中心不超过 MaxDist，方位（相对朝向）在 FromDeg 到 ToDeg 之间（Behind：在这之外）。</summary>
        bool BossInZone(int i, BossMove m, int j)
        {
            Vec2 to = Toward(i, E[j].M.Pos);
            float d = to.Len;
            if (d > m.MaxDist + Rules.Units[E[j].Unit].Radius) return false;
            if (m.GroundOnly && E[j].M.Y > E[i].M.Y + Rules.Pve.Boss.GroundedWithin + Rules.JumpHeight) return false;   // 飞在天上的踩不着
            float cos = (float)Math.Cos(E[i].M.Facing), sin = (float)Math.Sin(E[i].M.Facing);
            float deg = (float)(Math.Atan2(-sin * to.X + cos * to.Z, cos * to.X + sin * to.Z) * 180.0 / Math.PI);
            bool inside = deg >= m.FromDeg && deg <= m.ToDeg;
            return m.Behind ? !inside : inside;
        }

        /// <summary>首领转身：朝 want 转，每个 tick 最多转 TurnDegPerSec ÷ 帧率（转得慢，玩家才绕得到身后）。</summary>
        void BossTurn(int i, BossBody body, float want)
        {
            float cur = E[i].M.Facing, d = Angles.WrapRad(want - cur);
            float step = body.TurnDegPerSec * (float)Math.PI / 180f * Dt;
            E[i].M.Facing = Math.Abs(d) <= step ? want : cur + (d > 0f ? step : -step);
        }
    }
}
