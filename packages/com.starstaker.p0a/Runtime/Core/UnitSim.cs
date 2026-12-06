// P0a 单位与效果的本地脚本驱动。对应 P0a-CLIENT-STRESS.md §1.2、§1.3、T-P0a-04。
// 这不是战斗规则实现：没有伤害、没有死亡，单位数量始终严格等于配置值。
// 目的只是让渲染端承受与真实战场相近的运动、弹道和特效负载。
using System;

namespace StarStaker.P0a.Core
{
    public enum UnitKind : byte { Player = 0, RobotMelee = 1, RobotRanged = 2, Monster = 3, VehicleGround = 4, VehicleHover = 5 }
    public enum FxKind : byte { Explosion = 0, Smoke = 1, Barrier = 2 }

    public struct Fx
    {
        public V3 Pos;
        public float Age, Life, Radius, Yaw;
        public FxKind Kind;
    }

    public sealed class UnitSim
    {
        public readonly StressConfig Cfg;
        public readonly World World;

        // ---- 单位（结构数组）----
        public readonly int Count;
        public readonly V3[] Pos;
        public readonly float[] Yaw;        // 度
        public readonly byte[] Team;        // 0/1；怪物为 2
        public readonly UnitKind[] Kind;
        public readonly bool[] Flying;
        public readonly int[] Model;        // 模型编号 0..ModelVariety-1
        public readonly float[] AnimPhase;  // 动画相位，渲染端使用
        public readonly float[] Speed01;    // 当前速度/最大速度，渲染端使用
        readonly int[] target;
        readonly float[] fireCd, actionT, baseAlt;
        readonly V3[] home;

        // ---- 弹道（紧凑数组，交换删除）----
        public int ProjCount;
        public readonly V3[] ProjPos;
        readonly V3[] projVel;
        readonly float[] projLife;
        readonly bool[] projBallistic;
        public long ProjectilesFired, ProjectilesDropped;
        public int ProjPeak;

        // ---- 特效 ----
        public int FxCount;
        public readonly Fx[] Fxs = new Fx[128];

        // ---- 炮塔 ----
        public readonly V3[] TurretPos;
        public readonly float[] TurretYaw;
        readonly float[] turretCd;
        readonly int[] turretShots;

        /// <summary>每发生一次分区移除（或整体重建）加一，渲染端据此重建建筑批次。</summary>
        public int DestructionSerial;
        public float Time;
        /// <summary>镜头跟随、同时也是战斗中心的玩家下标（-1=没有玩家）。</summary>
        public readonly int FocusIndex;

        readonly Rng rng;
        float destructionT, mineT, smokeT, barrierT;
        int retargetCursor;
        readonly float half;
        const float Gravity = 20f;

        public UnitSim(StressConfig cfg, World world)
        {
            Cfg = cfg; World = world;
            rng = new Rng(cfg.Seed ^ 0x5bd1e995);
            half = cfg.MapSize * 0.5f - 4f;
            Count = cfg.TotalUnits;
            Pos = new V3[Count]; Yaw = new float[Count]; Team = new byte[Count]; Kind = new UnitKind[Count];
            Flying = new bool[Count]; Model = new int[Count]; AnimPhase = new float[Count]; Speed01 = new float[Count];
            target = new int[Count]; fireCd = new float[Count]; actionT = new float[Count]; baseAlt = new float[Count];
            home = new V3[Count];

            int max = Math.Max(1, cfg.MaxProjectiles);
            ProjPos = new V3[max]; projVel = new V3[max]; projLife = new float[max]; projBallistic = new bool[max];

            FocusIndex = cfg.Players > 2 ? 2 : (cfg.Players > 0 ? 0 : -1);   // 0、1 号是飞行玩家，优先跟随地面玩家
            int n = 0;
            int variety = Math.Max(1, cfg.ModelVariety);
            // 玩家：两队各半；每队第一名飞行/悬停（共2名，规格“其中2名飞行或悬停”）。
            for (int i = 0; i < cfg.Players; i++, n++)
            {
                Kind[n] = UnitKind.Player; Team[n] = (byte)(i % 2);
                Flying[n] = i < 2;
            }
            // 机器人：两队各半；近战与远程各半；约 FlyingFraction 飞行。
            for (int i = 0; i < cfg.Robots; i++, n++)
            {
                Kind[n] = (i / 2) % 2 == 0 ? UnitKind.RobotMelee : UnitKind.RobotRanged;
                Team[n] = (byte)(i % 2);
                Flying[n] = IsFlyingSlot(i, cfg.FlyingFraction);
            }
            for (int i = 0; i < cfg.Monsters; i++, n++)
            {
                Kind[n] = UnitKind.Monster; Team[n] = 2;
                Flying[n] = IsFlyingSlot(i, cfg.FlyingFraction);
            }
            for (int i = 0; i < cfg.VehiclesGround; i++, n++) { Kind[n] = UnitKind.VehicleGround; Team[n] = (byte)(i % 2); }
            for (int i = 0; i < cfg.VehiclesHover; i++, n++) { Kind[n] = UnitKind.VehicleHover; Team[n] = (byte)(i % 2); Flying[n] = true; }

            for (int i = 0; i < Count; i++)
            {
                Model[i] = i % variety;
                target[i] = -1;
                AnimPhase[i] = rng.Range(0f, 6.28f);
                fireCd[i] = rng.Range(0f, 1f);
                actionT[i] = rng.Range(0f, 6f);
                baseAlt[i] = Flying[i] ? (Kind[i] == UnitKind.VehicleHover ? 6f : rng.Range(8f, 15f)) : 0f;
                float side = Team[i] == 0 ? -1f : Team[i] == 1 ? 1f : 0f;
                if (cfg.Converge && FocusIndex >= 0)
                {
                    // 同屏模式：出生在战斗中心周围，两队分列两侧。
                    V3 c = PlayerPath(FocusIndex, 0f);
                    home[i] = new V3(Clamp(c.x + side * 14f + rng.Range(-16f, 16f), -half, half), 0, Clamp(c.z + rng.Range(-22f, 22f), -half, half));
                }
                else home[i] = Team[i] == 2
                    ? new V3(rng.Range(-half, half), 0, rng.Range(-half, half))
                    : new V3(side * half * 0.8f + rng.Range(-12f, 12f), 0, rng.Range(-half * 0.7f, half * 0.7f));
                Pos[i] = new V3(home[i].x, baseAlt[i], home[i].z);
            }

            int tn = world.TurretPiece.Length;
            TurretPos = new V3[tn]; TurretYaw = new float[tn]; turretCd = new float[tn]; turretShots = new int[tn];
            for (int t = 0; t < tn; t++)
            {
                int p = world.TurretPiece[t];
                TurretPos[t] = p >= 0 ? world.Pieces[p].Pos + new V3(0, World.Cell * 0.5f + 0.6f, 0) : new V3(0, 1, 0);
                turretCd[t] = rng.Range(0f, 0.4f);
            }
            destructionT = cfg.DestructionIntervalSec;
            mineT = 2f; smokeT = 6f; barrierT = 9f;
        }

        static bool IsFlyingSlot(int i, float fraction)
        {
            if (fraction <= 0f) return false;
            int every = Math.Max(1, (int)Math.Round(1f / fraction));
            return (i / 4) % every == every - 1;   // 以4个为一组，保证各队各兵种的飞行比例一致
        }

        /// <summary>玩家的 8 字形巡回路线。同屏模式下放慢速度并让所有玩家结伴，机器人才跟得上。</summary>
        V3 PlayerPath(int i, float t)
        {
            float a = Cfg.Converge
                ? t * 0.03f + 2 * 0.785f + (i - 2) * 0.03f
                : t * 0.12f + i * 0.785f;
            return new V3((float)Math.Sin(a) * half * 0.75f, 0, (float)Math.Sin(a * 2f) * half * 0.45f);
        }

        V3 Focus { get { return Pos[FocusIndex]; } }

        static float MaxSpeed(UnitKind k)
        {
            switch (k)
            {
                case UnitKind.Player: return 8f;
                case UnitKind.Monster: return 5f;
                case UnitKind.VehicleGround: return 10f;
                case UnitKind.VehicleHover: return 12f;
                default: return 6f;
            }
        }

        public void Step(float dt)
        {
            if (dt <= 0f) return;
            if (dt > 0.1f) dt = 0.1f;   // 掉帧时不让模拟爆炸
            Time += dt;
            Retarget();
            for (int i = 0; i < Count; i++) StepUnit(i, dt);
            StepTurrets(dt);
            StepProjectiles(dt);
            StepFx(dt);
            StepScripted(dt);
        }

        // 每帧只让一部分单位重新选目标，约 0.5 秒轮完一遍。
        void Retarget()
        {
            if (Count == 0) return;
            int per = Math.Max(1, Count / 15);
            for (int k = 0; k < per; k++)
            {
                int i = retargetCursor; retargetCursor = (retargetCursor + 1) % Count;
                int best = -1; float bestD = 70f * 70f;
                for (int j = 0; j < Count; j++)
                {
                    if (Team[j] == Team[i]) continue;
                    float d = V3.DistSq(Pos[i], Pos[j]);
                    if (d < bestD) { bestD = d; best = j; }
                }
                target[i] = best;
            }
        }

        void StepUnit(int i, float dt)
        {
            var kind = Kind[i];
            float max = MaxSpeed(kind);
            V3 goal;
            float stopDist = 0.5f;
            int tg = target[i];
            actionT[i] += dt;

            if (kind == UnitKind.VehicleGround || kind == UnitKind.VehicleHover)
            {
                // 载具：绕地图巡逻。
                if (Cfg.Converge && FocusIndex >= 0)
                {
                    float a = Time * 0.35f * (Team[i] == 0 ? 1f : -1f) + i * 1.6f;
                    goal = new V3(Focus.x + (float)Math.Cos(a) * 24f, 0, Focus.z + (float)Math.Sin(a) * 24f);
                }
                else
                {
                    float a = Time * (max / (half * 0.9f)) * (Team[i] == 0 ? 1f : -1f) + i;
                    goal = new V3((float)Math.Cos(a) * half * 0.9f, 0, (float)Math.Sin(a) * half * 0.9f);
                }
            }
            else if (kind == UnitKind.Player)
            {
                // 玩家：8字形巡回，周期性闪避和跳跃（GDD-01-R001.1 的动作，仅表现）。
                goal = PlayerPath(i, Time);
                float cyc = actionT[i] % 6f;                 // 闪避冷却 6 秒（GDD-01-R005.1）
                if (cyc < 0.3f) max *= 2.5f;                  // 0.3 秒冲刺位移
            }
            else if (tg >= 0 && !(Cfg.Converge && FocusIndex >= 0 && V3.DistSq(Pos[i], Focus) > 38f * 38f))
            {
                goal = Pos[tg];
                stopDist = kind == UnitKind.RobotRanged ? 25f : 1.5f;
            }
            else if (Cfg.Converge && FocusIndex >= 0)
            {
                // 同屏模式：没有目标或离战斗中心太远时，回到中心周围的编队位置。
                float side = Team[i] == 0 ? -1f : Team[i] == 1 ? 1f : 0f;
                goal = new V3(Focus.x + side * 9f + ((i * 7) % 11 - 5) * 2.2f, 0, Focus.z + ((i * 13) % 17 - 8) * 2.2f);
                stopDist = 1.5f;
            }
            else
            {
                // 无目标：按小队向战场中部和侧翼的集结点移动，每 20 秒换点。
                int squad = i / 10;
                int phase = (int)(Time / 20f) + squad;
                float sx = ((phase * 37) % 7 - 3) / 3f, sz = ((phase * 53) % 9 - 4) / 4f;
                goal = new V3(sx * half * 0.5f + (i % 10 - 5) * 1.5f, 0, sz * half * 0.7f + (i / 10 % 5 - 2) * 1.5f);
            }

            V3 to = new V3(goal.x - Pos[i].x, 0, goal.z - Pos[i].z);
            float dist = to.LengthXZ;
            float speed = 0f;
            if (dist > stopDist)
            {
                V3 dir = to * (1f / dist);
                speed = Math.Min(max, (dist - stopDist) / dt);
                Pos[i].x += dir.x * speed * dt;
                Pos[i].z += dir.z * speed * dt;
                Yaw[i] = (float)(Math.Atan2(dir.x, dir.z) * 57.29578);
            }
            else if (tg >= 0)
            {
                Yaw[i] = (float)(Math.Atan2(Pos[tg].x - Pos[i].x, Pos[tg].z - Pos[i].z) * 57.29578);
            }
            Pos[i].x = Clamp(Pos[i].x, -half, half);
            Pos[i].z = Clamp(Pos[i].z, -half, half);

            // 高度：飞行单位上下浮动；玩家每 3 秒起跳一次。
            float y = baseAlt[i];
            if (Flying[i]) y += (float)Math.Sin(Time * 0.8f + i) * 1.5f;
            else if (kind == UnitKind.Player)
            {
                float j = actionT[i] % 3f;
                if (j < 0.8f) y = Math.Max(0f, 8f * j - 0.5f * Gravity * j * j);
            }
            Pos[i].y = y;

            Speed01[i] = speed / MaxSpeed(kind);
            AnimPhase[i] += dt * (2f + 8f * Speed01[i]);

            // 开火：远程机器人、怪物（远程半数）和半数玩家。
            bool shooter = kind == UnitKind.RobotRanged || (kind == UnitKind.Player && i % 2 == 0) || (kind == UnitKind.Monster && i % 2 == 0);
            if (shooter && tg >= 0)
            {
                fireCd[i] -= dt;
                if (fireCd[i] <= 0f)
                {
                    fireCd[i] = kind == UnitKind.Player ? 0.5f : 1f;
                    if (V3.DistSq(Pos[i], Pos[tg]) < 45f * 45f)
                        Fire(Pos[i] + new V3(0, 1.2f, 0), Pos[tg] + new V3(0, 1f, 0), 40f, false);
                }
            }
        }

        void StepTurrets(float dt)
        {
            for (int t = 0; t < TurretPos.Length; t++)
            {
                if (!World.TurretAlive(t)) continue;
                // 找最近的任意非友方单位（炮塔属于队伍0）。
                int best = -1; float bestD = 90f * 90f;
                // 每个炮塔只抽查一部分单位，避免 O(T×N) 全量扫描成为测试本身的瓶颈。
                for (int j = (t * 7) % 5; j < Count; j += 5)
                {
                    if (Team[j] == 0) continue;
                    float d = V3.DistSq(TurretPos[t], Pos[j]);
                    if (d < bestD) { bestD = d; best = j; }
                }
                if (best < 0) continue;
                TurretYaw[t] = (float)(Math.Atan2(Pos[best].x - TurretPos[t].x, Pos[best].z - TurretPos[t].z) * 57.29578);
                turretCd[t] -= dt;
                if (turretCd[t] <= 0f)
                {
                    turretCd[t] = 0.4f;
                    turretShots[t]++;
                    bool grenade = turretShots[t] % 4 == 0;   // 每第4发为榴弹抛物线
                    Fire(TurretPos[t], Pos[best] + new V3(0, 1f, 0), grenade ? 25f : 60f, grenade);
                }
            }
        }

        void Fire(V3 from, V3 to, float speed, bool ballistic)
        {
            ProjectilesFired++;
            if (ProjCount >= ProjPos.Length) { ProjectilesDropped++; return; }
            V3 d = to - from;
            float dist = Math.Max(0.01f, d.Length);
            float tFlight = dist / speed;
            V3 v = d * (1f / tFlight);
            if (ballistic) v.y += 0.5f * Gravity * tFlight;   // 抛射补偿，使落点大致命中
            int k = ProjCount++;
            ProjPos[k] = from; projVel[k] = v; projBallistic[k] = ballistic;
            // 直射弹固定飞行 1.5 秒（打不中会飞过目标），保证近距离混战时同屏弹道数量仍接近上限。
            projLife[k] = ballistic ? Math.Min(3f, tFlight + 0.05f) : 1.5f;
            if (ProjCount > ProjPeak) ProjPeak = ProjCount;
        }

        void StepProjectiles(float dt)
        {
            for (int k = 0; k < ProjCount; )
            {
                if (projBallistic[k]) projVel[k].y -= Gravity * dt;
                ProjPos[k] = ProjPos[k] + projVel[k] * dt;
                projLife[k] -= dt;
                if (projLife[k] <= 0f || ProjPos[k].y < 0f)
                {
                    if (projBallistic[k]) AddFx(FxKind.Explosion, new V3(ProjPos[k].x, 0.5f, ProjPos[k].z), 0.6f, 4f);
                    int last = --ProjCount;
                    ProjPos[k] = ProjPos[last]; projVel[k] = projVel[last];
                    projLife[k] = projLife[last]; projBallistic[k] = projBallistic[last];
                }
                else k++;
            }
        }

        void AddFx(FxKind kind, V3 pos, float life, float radius)
        {
            if (FxCount >= Fxs.Length) return;
            Fxs[FxCount++] = new Fx { Kind = kind, Pos = pos, Life = life, Radius = radius, Age = 0f, Yaw = rng.Range(0f, 360f) };
        }

        void StepFx(float dt)
        {
            for (int k = 0; k < FxCount; )
            {
                Fxs[k].Age += dt;
                if (Fxs[k].Age >= Fxs[k].Life) Fxs[k] = Fxs[--FxCount]; else k++;
            }
        }

        // 副武器表现与破坏事件（仅表现）：三角雷爆炸、烟雾体积、屏障面片；每隔 N 秒移除一个墙体分区。
        void StepScripted(float dt)
        {
            V3 hot = Count > 0 ? Pos[rng.Range(0, Count)] : new V3(0, 0, 0);
            hot.y = 0.5f;
            mineT -= dt; smokeT -= dt; barrierT -= dt;
            if (mineT <= 0f) { mineT = 5f; AddFx(FxKind.Explosion, hot, 0.8f, 6f); }
            if (smokeT <= 0f) { smokeT = 15f; AddFx(FxKind.Smoke, hot, 12f, 8f); }
            if (barrierT <= 0f) { barrierT = 20f; AddFx(FxKind.Barrier, hot + new V3(0, 1.5f, 0), 10f, 5f); }

            if (Cfg.DestructionIntervalSec > 0f && World.Pieces.Length > 0)
            {
                destructionT -= dt;
                if (destructionT <= 0f)
                {
                    destructionT = Cfg.DestructionIntervalSec;
                    World.DestroyNextSection();
                    DestructionSerial++;
                }
            }
        }

        static float Clamp(float v, float a, float b) { return v < a ? a : v > b ? b : v; }
    }
}
