// 方块体接进地形（ARC-04，统一架构 A1）：移动、落脚与滑落、头顶、视线、弹道、寻路问的都是 Terrain 的那几个函数，
// 方块体在这些函数里各加一处，所以玩家、机器人、怪物、客户端预测走的是同一条路。Solids 为 null（现有的所有玩法）时这些函数一步都不多走。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>这张场地上的方块体；没有就是 null。由规则集决定（ApplyRules），模拟与客户端各自生成同一份。有会动的方块体时它也不是 null（可以是空的一组）。</summary>
        public SolidSet Solids;

        /// <summary>会动的方块体（移动平台、升降机；以后的载具）。它们的位置是 MoverTick 这个 tick 的位置。</summary>
        public SolidMover[] Movers = new SolidMover[0];
        public int MoverTick = int.MinValue;

        /// <summary>
        /// 把会动的方块体摆到 tick 这一刻的位置。模拟每个 tick 开头调一次；客户端在执行每一条输入之前，用那条输入在服务器上被执行的 tick 来调
        /// （ClientCore：快照的 tick 加上“这条输入比已确认的那条晚几条”），这样预测与服务器用的是同一个位置。
        /// </summary>
        /// <summary>内部关卡的路线（没有为 null）。</summary>
        public InnerCourse Course;

        // ---- 机关在地形里的那一半（统一架构 A4 第二步）：哪些门开着、受控的平台走到了哪。模拟与客户端各有一份，客户端的由快照更新 ----
        /// <summary>这张场地的机关清单（没有为 null）。</summary>
        public MechPart[] Mech;
        /// <summary>
        /// 箱庭里射击装置的瞄准（ARC-R138、R140）：每一发开火那一刻定下的水平方向（弧度），按“第几发 % AimSlots”存最近几发的。
        /// 服务器在开火的那个 tick 写，随快照发给客户端；弹丸的位置由它和时间算出来（Bolts.At），两边用的是同一段。横版关卡不用它。
        /// </summary>
        public const int AimSlots = 4;
        float[][] shooterAim;
        public float[] AimOf(int k)
        {
            if (shooterAim == null) shooterAim = new float[Mech.Length][];
            if (shooterAim[k] == null)
            {
                // 还没开过火：朝它自己摆的方向（投到水平面上）
                var p = Mech[k]; Vec3 d = global::StarStaker.Sim.Solid.Turned(p.Pos, new Vec3(0.3f, 0.3f, 0.3f), p.Turn.X, p.Turn.Y, p.Turn.Z).AxisX;
                float a = (float)Math.Atan2(d.Z, d.X);
                shooterAim[k] = new float[AimSlots]; for (int n = 0; n < AimSlots; n++) shooterAim[k][n] = a;
            }
            return shooterAim[k];
        }
        /// <summary>这台射击装置是不是自动瞄准的：不锁平面的关卡（箱庭）里的都是。</summary>
        public bool Aims(int k) { return Course != null && !Course.Side && Mech[k].Kind == MechKind.Shooter; }
        Solid[] levelStatics;          // 关卡全部的静止方块体（含关着的门）；Solids 是其中此刻挡路的那些
        /// <summary>开着的门：第 k 位对应机关清单里的第 k 件。</summary>
        public int DoorsOpen;
        public MoverDrive[] Drive = new MoverDrive[0];

        void LoadMech(SolidLevel level)
        {
            Mech = level.Mech; DoorsOpen = 0; ZonesOn = 0; HasZones = false; HasRails = false; HasSwings = false; HasMagnets = false;
            if (Mech != null) foreach (var part in Mech) { if (part.IsZone) HasZones = true; if (part.Kind == MechKind.Rail) HasRails = true; if (part.Kind == MechKind.Swing) HasSwings = true; if (part.Kind == MechKind.Magnet) HasMagnets = true; }
            levelStatics = level.Statics.Items;
            Drive = new MoverDrive[level.Movers.Length];
            FreePos = new Vec3[level.Movers.Length]; FreeCount = 0;
            if (Mech == null) return;
            var problems = new System.Collections.Generic.List<string>();
            LevelBlueprint.CheckMech(Mech, levelStatics.Length, level.Movers, problems);
            if (problems.Count > 0) throw new InvalidOperationException("the level's mechanisms are not valid: " + string.Join("; ", problems.ToArray()));
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind == MechKind.Crate) { Drive[p.Mover] = new MoverDrive { Free = true }; FreePos[p.Mover] = p.Pos; Movers[p.Mover].Group.Pose = new SolidPose(p.Pos, 0f); Movers[p.Mover].Prev = Movers[p.Mover].Group.Pose; FreeCount++; }
                if (p.Kind == MechKind.Seesaw)
                {
                    // 跷跷板（ARC-R86）：两头各是一块只在自己的轨道（高处 A 到低处 B）上走的板，一开始都停在中间
                    foreach (int m2 in new[] { p.Mover, p.Mover2 })
                    {
                        int half = Movers[m2].Track.PeriodTicks / 2;
                        Drive[m2] = new MoverDrive { Driven = true, Rate = 0, PrevRate = 0, Lo = 0, Hi = half, Phase = half / 2, AtTick = 0 };
                    }
                    continue;
                }
                if (p.Kind != MechKind.Platform) continue;
                int period = Movers[p.Mover].Track.PeriodTicks;
                // 来回走的：轨迹时间不设限；“通了过去、断了回来”的：只在起点（0）与另一头（半个周期）之间
                Drive[p.Mover] = new MoverDrive { Driven = true, Rate = p.Return ? -1 : 0, PrevRate = p.Return ? -1 : 0, Lo = p.Return ? 0 : int.MinValue / 2, Hi = p.Return ? period / 2 : int.MaxValue / 2 };
            }
        }

        /// <summary>哪些门开着。变了才重建挡路的方块体，并让 Version 递增。</summary>
        /// <summary>一个身体放在这里会不会嵌进方块体（静止的与会动的）。</summary>
        public bool BlocksBodyAt(float x, float z, float r, float y, float height)
        {
            if (Solids != null && Solids.BlocksBody(x, z, r, y + StepEps, height - StepEps)) return true;
            for (int m = 0; m < Movers.Length; m++) if (Movers[m].Group.BlocksBody(x, z, r, y + StepEps, height - StepEps)) return true;
            return false;
        }

        /// <summary>弹跳垫、气流此刻哪几件在起作用（每件一位）。模拟每个 tick 算出来；客户端从快照里的机关状态得到。Motor.Step 看它。</summary>
        public int ZonesOn;
        public bool HasZones, HasRails, HasSwings, HasMagnets;

        /// <summary>
        /// 抓钩摆荡点（ARC-R92，用户 2026-12-12：“人人都能用”——靠近摆荡点按跳跃键就钩上，不需要装备）。
        /// 人在摆荡点下方、离它不超过 Radius（绳长）加 SwingCatch 时按住跳跃键：被一根长 Radius 的绳子拴在点上——离点不会超过绳长，
        /// 所以掉不下去、可以挂着左右荡过去；松开跳跃键就脱钩。to、y 是这一步走完打算到的位置，被绳子拉住时改成绳子够得着的地方。
        /// 没有另记“钩在哪个点上”：每一步都按“按着键、够得着”重新判断（占位：没有甩出去的惯性）。
        /// </summary>
        public bool HangOnSwing(ref Vec2 to, ref float y, ref float velY, InnerRules rules)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Swing || (ZonesOn & (1 << k)) == 0) continue;
                float dx = to.X - p.Pos.X, dy = y - p.Pos.Y, dz = to.Z - p.Pos.Z;
                float dist = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
                if (dy > 0f || dist > p.Radius + rules.SwingCatch) continue;      // 要在点的下方、够得着
                if (dist <= p.Radius) return true;                                 // 绳子松着：钩上了，但没拉着
                float s = p.Radius / dist;
                to = new Vec2(p.Pos.X + dx * s, p.Pos.Z + dz * s); y = p.Pos.Y + dy * s;
                if (velY < 0f) velY = 0f;
                return true;
            }
            return false;
        }

        /// <summary>这个位置的身体是不是在颠倒重力的范围里（ARC-R90 的第二种）：是的话“脚下”是天花板——头顶到板底的时候可以起跳（朝下蹬）。</summary>
        public bool InvertedAt(Vec2 pos, float y, float height)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Gravity || p.Power >= 0f || (ZonesOn & (1 << k)) == 0) continue;
                if (Math.Abs(pos.X - p.Pos.X) > p.Half.X || Math.Abs(pos.Z - p.Pos.Z) > p.Half.Z || y + height < p.Pos.Y - p.Half.Y || y > p.Pos.Y + p.Half.Y) continue;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 磁性表面（ARC-R94、R98、R100：带近战武器的人靠近了被吸上去，沿着它走，按跳跃弹开）。表面是从 Pos 到 Track.B 的一段（可以横着贴在天花板下面，也可以竖着贴在墙上）。
        /// 身体中心离这一段不超过 MagnetReach（加上半个身体）就被吸住：不往下掉，贴在它旁边；贴着竖的表面时用上下键（along，朝上为正）沿着它爬；
        /// 按着跳跃键不吸——正吸着的时候按跳跃就是弹开：朝离开表面的方向给一个纵向速度（竖的表面是朝上跳开）。返回这一步是不是吸着。
        /// 只对带近战武器的人调用（调用的地方判断）。
        /// </summary>
        public bool StickToMagnet(ref Vec2 pos, ref float y, ref float velY, float height, float radius, float along, bool jump, float speed, float jumpSpeed, float dt, InnerRules rules)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Magnet || (ZonesOn & (1 << k)) == 0) continue;
                Vec3 a = p.Pos, d = p.Track.B - p.Pos; float len2 = Vec3.Dot(d, d);
                if (len2 < 1e-6f) continue;
                var c = new Vec3(pos.X, y + height * 0.5f, pos.Z);
                float t = Vec3.Dot(c - a, d) / len2; t = t < 0f ? 0f : t > 1f ? 1f : t;
                Vec3 on = a + d * t, off = c - on; float dist = off.Len;
                if (dist > rules.MagnetReach + height * 0.5f) continue;
                Vec3 n = dist > 1e-4f ? off * (1f / dist) : new Vec3(0f, -1f, 0f);       // 从表面指向人
                bool flat = Math.Abs(n.Y) > 0.7f;                                         // 人在它的上面或下面（天花板、地板一类）；否则是贴在墙上
                // 正在离开它的不吸回来（刚弹开、正往下掉的；从墙上跳开、正往上升的）：不然轻点一下跳跃，下一个 tick 就又被吸回去
                if (flat ? velY * n.Y > rules.MagnetLetGoSpeed : velY > rules.MagnetLetGoSpeed) continue;
                if (jump) { velY = flat ? n.Y * rules.MagnetLaunchSpeed : jumpSpeed; return false; }   // 弹开
                float len = (float)Math.Sqrt(len2);
                if (!flat && along != 0f) { t = Math.Min(1f, Math.Max(0f, t + along * speed * dt * (d.Y >= 0f ? 1f : -1f) / len)); on = a + d * t; }   // 沿着竖的表面爬
                Vec3 to = on + n * ((flat ? height * 0.5f : radius) + 0.02f);
                pos = new Vec2(to.X, to.Z); y = to.Y - height * 0.5f; velY = 0f;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 滑轨（ARC-R93，用户 2026-12-12 12:12：“滑轨踩上去自动滑到头”）：脚落在轨上（离轨不超过 RailReach、没有在往上升）的人被带着从 Pos 滑到 Track.B，
        /// 速度 Power 米/秒，一路上左右不听使唤；滑到头就松开，中途按跳跃键跳下来。返回这一步是不是在轨上。
        /// </summary>
        public bool RideRail(Vec2 from, ref Vec2 pos, ref float y, ref float velY, bool jump, float jumpSpeed, float dt, InnerRules rules)
        {
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Rail || (ZonesOn & (1 << k)) == 0) continue;
                Vec3 a = p.Pos, d = p.Track.B - p.Pos; float len2 = Vec3.Dot(d, d);
                if (len2 < 1e-6f) continue;
                var at = new Vec3(from.X, y, from.Z);          // 按这一步走动之前的位置算：在轨上的时候左右不听使唤
                float t = Vec3.Dot(at - a, d) / len2;
                if (t < -0.02f || t >= 1f) continue;
                Vec3 on = a + d * Math.Max(0f, t);
                if ((at - on).Len > rules.RailReach || velY > 0f) continue;
                if (jump) { velY = jumpSpeed; return false; }                     // 跳下来
                float t2 = Math.Max(0f, t) + p.Power * dt / (float)Math.Sqrt(len2);
                Vec3 to = a + d * Math.Min(1f, t2);
                pos = new Vec2(to.X, to.Z); y = to.Y; velY = 0f;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 弹跳垫与气流对一个身体这一步的作用（ARC-R86）：改它的纵向速度，返回这一步被横着吹出去多远。
        /// grounded：它这一步开始时是不是站在地上（弹跳垫只弹站在上面的）。
        /// </summary>
        public Vec2 ApplyZones(Vec2 pos, float y, float height, bool grounded, float dt, InnerRules rules, ref float velY, float gravity)
        {
            var push = new Vec2(0f, 0f);
            for (int k = 0; k < Mech.Length; k++)
            {
                if ((ZonesOn & (1 << k)) == 0) continue;
                var p = Mech[k];
                if (p.Kind == MechKind.Bounce)
                {
                    float dx = pos.X - p.Pos.X, dz = pos.Z - p.Pos.Z;
                    if (grounded && dx * dx + dz * dz <= p.Radius * p.Radius && Math.Abs(y - p.Pos.Y) <= rules.PlateReach) velY = (float)Math.Sqrt(2f * gravity * p.Power) - 0.5f * gravity * dt;   // 与起跳同一种算法：这一步先走了半步的重力
                }
                else if (p.Kind == MechKind.Gravity)
                {
                    // 低重力的范围（ARC-R90 的第一种）：里面的重力是平时的 Power 倍（小于 1：跳得高、落得慢）。移动规则已经按平时的重力算过这一步，这里把多扣的补回来
                    if (Math.Abs(pos.X - p.Pos.X) > p.Half.X || Math.Abs(pos.Z - p.Pos.Z) > p.Half.Z || y + height < p.Pos.Y - p.Half.Y || y > p.Pos.Y + p.Half.Y) continue;
                    // 颠倒重力（ARC-R90 的第二种，Power 小于 0）：里面的重力朝上，是平时的 -Power 倍。站在地上的人也被托起来（移动规则对站着的人没有算重力，这里直接加上朝上的那一份）
                    if (p.Power < 0f) velY += gravity * (grounded ? -p.Power : 1f - p.Power) * dt;
                    else if (!grounded) velY += gravity * (1f - p.Power) * dt;
                }
                else if (p.Kind == MechKind.Wind)
                {
                    if (Math.Abs(pos.X - p.Pos.X) > p.Half.X || Math.Abs(pos.Z - p.Pos.Z) > p.Half.Z || y + height < p.Pos.Y - p.Half.Y || y > p.Pos.Y + p.Half.Y) continue;
                    Vec3 dir = global::StarStaker.Sim.Solid.Turned(p.Pos, new Vec3(0.3f, 0.3f, 0.3f), p.Turn.X, p.Turn.Y, p.Turn.Z).AxisX;
                    float want = dir.Y * p.Power;
                    if (dir.Y > 0.01f && velY < want) velY = Math.Min(want, velY + (rules.WindAccel + gravity) * dt);        // 往上吹：托起来，最快到气流的速度
                    else if (dir.Y < -0.01f && velY > want) velY = Math.Max(want, velY - rules.WindAccel * dt);            // 往下吹：压下去
                    push = push + new Vec2(dir.X, dir.Z) * (p.Power * dt);
                }
            }
            return push;
        }

        public void SetDoorsOpen(int mask)
        {
            if (mask == DoorsOpen) return;
            DoorsOpen = mask;
            var open = new bool[levelStatics.Length];
            for (int k = 0; k < Mech.Length; k++) if (Mech[k].Kind == MechKind.Door && (mask & (1 << k)) != 0) open[Mech[k].Solid] = true;
            var shut = new System.Collections.Generic.List<Solid>();
            for (int i = 0; i < levelStatics.Length; i++) if (!open[i]) shut.Add(levelStatics[i]);
            Solids = new SolidSet(shut.ToArray());
            Version++;
        }

        /// <summary>第 k 件机关（一扇门）的方块体：不管它此刻开着还是关着。</summary>
        public Solid DoorSolid(int k) { return levelStatics[Mech[k].Solid]; }

        /// <summary>
        /// 脚底在 (pos, y) 的东西是不是正踩在第 m 组会动的方块体的顶面上（按它此刻的位置、它第一块的外包范围；左右多算 radius）。跷跷板数两头各站了几个用的是它。
        /// </summary>
        public bool StandsOnMover(int m, Vec2 pos, float y, float radius)
        {
            var box = Movers[m].Group.Local.Items[0]; var at = Movers[m].Group.Pose.Pos;
            float top = at.Y + box.Centre.Y + box.Half.Y;
            return Math.Abs(y - top) <= 0.06f && Math.Abs(pos.X - (at.X + box.Centre.X)) <= box.Half.X + radius && Math.Abs(pos.Z - (at.Z + box.Centre.Z)) <= box.Half.Z + radius;
        }

        /// <summary>第 m 组会动的方块体在 tick 这一刻的“轨迹时间”：不受机关控制的就是 tick 本身。</summary>
        public int MoverPhase(int m, int tick)
        {
            var d = Drive[m];
            if (!d.Driven) return tick;
            long ph = tick >= d.AtTick ? d.Phase + (long)d.Rate * (tick - d.AtTick) : d.Phase - (long)d.PrevRate * (d.AtTick - tick);
            return (int)(ph < d.Lo ? d.Lo : ph > d.Hi ? d.Hi : ph);
        }

        /// <summary>受控的平台从 atTick 起按 rate 走（phase 是它在 atTick 的轨迹时间；prevRate：在那之前的速率）。</summary>
        public void SetMoverDrive(int m, int phase, int atTick, int rate, int prevRate)
        {
            Drive[m].Phase = phase; Drive[m].AtTick = atTick; Drive[m].Rate = rate; Drive[m].PrevRate = prevRate;
            MoverTick = int.MinValue;   // 下一次 SetMoverTick 一定重摆
        }

        /// <summary>
        /// 一个单位出现在 (x, z) 时脚底的高度。平常是地面（高度场）；内部关卡里是那一处最高的方块体顶面——关卡整个是方块体搭的，
        /// 底下的地面是“掉下去了”。那一处没有方块体就是地面（随后会判为掉下去）。
        /// </summary>
        public float StandHeight(int room, float x, float z)
        {
            if (!LevelSpace(room)) return 0f;   // 球面的房间：地面就是球面（高度 0）
            float y;
            if (Course != null && Solids != null && Solids.GroundBelow(x, z, 1e4f, out y)) return y;
            return FieldHeight(x, z);
        }

        public void SetMoverTick(int tick)
        {
            if (tick == MoverTick) return;
            MoverTick = tick;                    // 没有会动的方块体也要记：周期障碍、射击装置的弹丸画在哪也看它
            if (Movers.Length == 0) return;
            for (int i = 0; i < Movers.Length; i++)
            {
                if (Drive.Length > i && Drive[i].Free) { Movers[i].Group.Pose = new SolidPose(FreePos[i], 0f); Movers[i].Prev = Movers[i].Group.Pose; continue; }   // 箱子：不带着站在上面的人走（占位）
                Movers[i].Prev = Movers[i].Track.At(MoverPhase(i, tick - 1)); Movers[i].Group.Pose = Movers[i].Track.At(MoverPhase(i, tick));
            }
        }

        // ---- 箱子（ARC-R73）：位置由对局记着。推它的规则写在这里，Motor.Step 调（服务器与客户端预测共用） ----
        /// <summary>每组不走轨迹的方块体（箱子）此刻在哪：它的底面中心。不是箱子的那几项没有意义。</summary>
        public Vec3[] FreePos = new Vec3[0];
        public int FreeCount;

        /// <summary>把第 m 组（一个箱子）放到 at。</summary>
        public void SetFree(int m, Vec3 at)
        {
            FreePos[m] = at; Movers[m].Group.Pose = new SolidPose(at, 0f); Movers[m].Prev = Movers[m].Group.Pose;
        }

        /// <summary>箱子在 at 处放不放得下：不嵌进任何静止的方块体，也不嵌进别的会动的方块体（按箱子的外包范围、留一点余量）。</summary>
        public bool FreeFits(int m, Vec3 at, float skin = CrateSkin)
        {
            var box = Movers[m].Group.Local.Items[0];
            var world = global::StarStaker.Sim.Solid.Aligned(new Vec3(at.X + box.Centre.X, at.Y + box.Centre.Y, at.Z + box.Centre.Z), box.Half);
            if (at.X - box.Half.X < 0f || at.Z - box.Half.Z < 0f || at.X + box.Half.X > ArenaSize || at.Z + box.Half.Z > ArenaSize) return false;
            if (Solids != null) foreach (var s in Solids.Items) if (world.Touches(s, -skin)) return false;
            for (int j = 0; j < Movers.Length; j++)
            {
                if (j == m) continue;
                foreach (var l in Movers[j].Group.Local.Items)
                {
                    var p = Movers[j].Group.Pose.Pos;
                    if (world.Touches(global::StarStaker.Sim.Solid.Aligned(new Vec3(p.X + l.Centre.X, p.Y + l.Centre.Y, p.Z + l.Centre.Z), l.Half), -skin)) return false;   // 别的会动的方块体按没有转过的算（占位）
                }
            }
            return true;
        }
        public const float CrateSkin = 0.02f;      // 横着推的时候允许嵌进这么多（贴着地面、墙滑动不算嵌进去）
        public const float CrateRestSkin = 0.001f; // 往下落的时候只允许嵌进这么多（落稳之后的高度差不超过它）

        /// <summary>
        /// 一个身体（在 pos、脚底高 y、半径 r、身高 height）这一步想走 step：挡在它前面的箱子被推着走，最多 maxPush。
        /// 只沿这一步里较大的那个水平方向推；箱子前面放不下（墙、别的箱子、平台）就推不动。站在箱子顶上的人不推它。
        /// </summary>
        public void PushFree(Vec2 pos, float r, float y, float height, Vec2 step, float maxPush)
        {
            for (int m = 0; m < Movers.Length; m++)
            {
                if (!Drive[m].Free) continue;
                var g = Movers[m].Group;
                if (!g.BlocksBody(pos.X + step.X, pos.Z + step.Z, r, y, height) || g.BlocksBody(pos.X, pos.Z, r - CrateSkin, y, height)) continue;
                bool alongX = Math.Abs(step.X) >= Math.Abs(step.Z);
                float want = alongX ? step.X : step.Z, d = Math.Sign(want) * Math.Min(Math.Abs(want), maxPush);
                var to = new Vec3(FreePos[m].X + (alongX ? d : 0f), FreePos[m].Y, FreePos[m].Z + (alongX ? 0f : d));
                if (FreeFits(m, to)) SetFree(m, to);
            }
        }

        /// <summary>
        /// 站在会动的方块体上的身体被它带着走：上一个 tick 结束时脚底正落在它的表面上（按它上一个 tick 的位置看），就跟着它这一个 tick 的移动与转动一起动。
        /// 返回被抬高了多少（没有被带着走是 0）。玩家、机器人、怪物在各自移动之前调同一个函数。
        /// </summary>
        public float CarryOnMovers(ref Vec2 pos, ref float y, float r)
        {
            for (int i = 0; i < Movers.Length; i++)
            {
                var m = Movers[i];
                var now = m.Group.Pose;
                m.Group.Pose = m.Prev;
                float top;
                bool on = m.Group.GroundBelow(pos.X, pos.Z, y + FootClear(r) + StepEps, out top) && Math.Abs(y - top) <= 2f * StepEps;
                m.Group.Pose = now;
                if (!on) continue;
                Vec3 to = m.Group.Carried(new Vec3(pos.X, y, pos.Z), m.Prev);
                float dy = to.Y - y;
                pos = new Vec2(to.X, to.Z); y = to.Y;
                return dy;
            }
            return 0f;
        }

        /// <summary>
        /// 身体的脚边留出的一截：比脚底高出不到这么多的表面归“地面”管（Ground），不算挡路。
        /// 胶囊底部的球站在可行走的最陡坡面上时，会比脚底正下方的表面低 r·(√(1+坡度²) − 1)；不留这一截，人在斜面上每一步都被自己脚下的板挡住。
        /// </summary>
        public float FootClear(float r) { return r * ((float)Math.Sqrt(1f + MaxWalkSlope * MaxWalkSlope) - 1f) + StepEps; }

        bool SolidsBlockBody(float x, float z, float r, float y)
        {
            float clear = FootClear(r);
            if (Solids.BlocksBody(x, z, r, y + clear, BodyHeight - clear)) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.BlocksBody(x, z, r, y + clear, BodyHeight - clear)) return true;
            // 脚下的表面比脚底高、而且陡得站不住：上不去（与高度场的崖壁同一条规则，MoveBlocked）。不拦往下走、不拦站在上面往下滑
            float top; Vec3 n;
            if (!Solids.GroundBelow(x, z, y + clear + StepEps, out top, out n) || top <= y + ClimbEps) return false;
            return n.Y <= 0f || (float)Math.Sqrt(n.X * n.X + n.Z * n.Z) > MaxWalkSlope * n.Y;
        }

        /// <summary>脚底在 y 的身体脚下的方块体表面（从脚边那一截的上沿往下找）。</summary>
        bool SolidsGround(float x, float z, float r, float y, out float top)
        {
            float from = y + FootClear(r) + StepEps;
            bool any = Solids.GroundUnderBody(x, z, r, from, MaxWalkSlope, out top);
            // 会动的方块体：正中底下的表面（站在平台的边上、正中已经出去了就不算被它托着）
            for (int i = 0; i < Movers.Length; i++)
            {
                float mt;
                if (Movers[i].Group.GroundBelow(x, z, from, out mt) && (!any || mt > top)) { top = mt; any = true; }
            }
            return any;
        }

        /// <summary>
        /// 脚底在 y 的身体是不是正踩在一块站不住的方块体表面上（太陡，或者容不下它，ARC-R17、R21、R22）；是的话 slide 是滑下去的水平方向。
        /// 脚下是地面（高度场、掩体）或者离方块体的表面还有距离时返回 false。
        /// </summary>
        public bool SlidesOffSolid(int room, float x, float z, float r, float y, out Vec2 slide)
        {
            slide = new Vec2(0f, 0f);
            if (Solids == null || !LevelSpace(room)) return false;
            float top;
            if (floorFn == null) floorFn = FieldHeight;
            if (Solids.FootingBelow(x, z, r, y + FootClear(r) + StepEps, MaxWalkSlope, floorFn, out top, out slide) != Footing.Slide) return false;
            // 正落在脚下的表面上（Ground：身体被一圈里最高的点托着），不是从上方飞过
            return y <= Ground(room, x, z, r, y) + StepEps;
        }

        Func<float, float, float> floorFn;

        bool SolidsContain(Vec3 p)
        {
            if (Solids.Contains(p)) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.Contains(p)) return true;
            return false;
        }

        /// <summary>从 from 竖直往上最先碰到的方块体底面离 from 多远；头顶没有返回 false。</summary>
        bool SolidsAbove(float x, float z, float from, out float up)
        {
            bool any = Solids.Ray(new Vec3(x, from, z), new Vec3(0f, 1f, 0f), Tall, out up) >= 0;
            for (int i = 0; i < Movers.Length; i++)
            {
                float t;
                if (Movers[i].Group.Ray(new Vec3(x, from, z), new Vec3(0f, 1f, 0f), Tall, out t) >= 0 && (!any || t < up)) { up = t; any = true; }
            }
            return any;
        }

        /// <summary>
        /// 身体站到 (x, z) 会被静止的方块体挡住时，那面墙朝外的水平方向（顶着墙走时沿墙面滑过去要用，Motor.Step）。没有被方块体挡住返回 false。
        /// </summary>
        public bool SolidWallNormal(float x, float z, float r, float y, out Vec2 n)
        {
            n = new Vec2(0f, 0f);
            if (Solids == null) return false;
            float clear = FootClear(r);
            return Solids.PushOut(x, z, r, y + clear, BodyHeight - clear, out n);
        }

        bool SolidsBlockSight(Vec2 a, float ay, Vec2 b, float by)
        {
            float t;
            Vec3 from = new Vec3(a.X, ay, a.Z), dir = new Vec3(b.X - a.X, by - ay, b.Z - a.Z);
            if (Solids.Ray(from, dir, 1f, out t) >= 0) return true;
            for (int i = 0; i < Movers.Length; i++) if (Movers[i].Group.Ray(from, dir, 1f, out t) >= 0) return true;
            return false;
        }
    }

    /// <summary>一张方块体关卡：静止的一组，加上会动的几组。</summary>
    public sealed class SolidLevel
    {
        public SolidSet Statics; public SolidMover[] Movers;
        /// <summary>内部关卡的那一半（统一架构 A4）；测试场没有，为 null。</summary>
        public InnerCourse Course;
        /// <summary>机关（统一架构 A4 第二步）；没有为 null。</summary>
        public MechPart[] Mech;
    }

    /// <summary>
    /// 机关的种类（IW-020、IW-037 的第一批）。前两种是触发器（给出“通 / 断”），后两种是被控制的东西（读触发器）。
    /// Plate 压力板：有人站在上面就通；Latch 为真时踩过一次就一直通。Switch 开关：挨一下攻击切换一次（ARC-R65）。
    /// Door 门：通了就开（它的方块体不再挡路），断了就关——门框里有人时等人走开再关（ARC-R66）。
    /// Platform 受控的平台、升降机：通着的时候沿自己的轨迹走，断了就停在原地；Return 为真的是另一种——通了走到另一头停住，断了自己走回起点。
    /// Key 钥匙卡（ARC-R68、R131）：碰到就捡起、带着走，失败回检查点也留在身上；队里任何人走到读它的那扇门跟前，门就开，钥匙卡用掉。它也是触发器：用掉了才算“通”。
    /// Sensor 感应器：它的范围里（一个球）有它认的人就通——不用踩着，路过、跳过去都算。
    /// Relay 线路（IW-020 的“能源传导”、IW-037 的“能源线路”）：自己不感应什么，把读到的几件按“任何一件 / 全部 / 反过来”合成一个通断，再给后面的用。
    /// Timer 定时器：不读别的时自己按“通 OnSec、断 OffSec”循环；读了别的时是延时——读到通就通，读到断之后再通 HoldSec 才断。
    /// Crate 箱子（ARC-R73，用户 2026-12-12 09:13：“搬运物体只有推”）：一个可以推着走的长方体，挡路、能站上去、压得住压力板、挡得住能源光束；没有托着就往下掉。
    /// Emitter 发射器、Mirror 镜子、Receiver 接收器（ARC-R74：“反射板是镜子，有独立的能源光束，不是玩家的子弹或者光束”）：
    ///   发射器沿自己的朝向射出一束能源光束（不读别的就一直开着）；光束碰到镜子按镜面反射，碰到方块体、箱子就断；照到接收器，接收器就通。
    ///   镜子读了别的机关时有两个角度：断着用 Turn，通了用 TurnOn（用开关把镜子转过去）。
    /// Bounce 弹跳垫（ARC-R86）：踩在上面就被弹起来，弹到 Power 米高。Wind 气流（ARC-R86）：一个长方体的范围（Pos 是中心、Half 是半边长），
    ///   里面的人沿它的朝向（Turn）被吹着走，速度 Power 米/秒：朝上的把人托起来，横着的把人推着走。两样读了别的机关都只在通的时候起作用。
    ///   这两样改的是人的移动，所以写在移动的规则里（Terrain.ApplyZones，Motor.Step 调），服务器与客户端预测是同一段。
    /// 压力板的 People（ARC-R86“多人同时触发”）：大于 0 时要这么多名玩家同时踩着才通，箱子不算。
    /// Shooter 定期射击的装置（ARC-R82、R85）：每隔 PeriodSec 沿自己的朝向（Turn）射出一发，飞到碰上方块体为止；打中人扣 Damage 点护盾。读了别的机关就只在通的时候射。
    /// Teleport 传送装置（ARC-R82）：踩到 Pos 处的那一头就到 Track.B 处的另一头；Return 为真时两头都能进。读了别的机关就只在通的时候能用。
    /// 尖刺（ARC-R82）就是一根不动的周期障碍（Track.A 与 Track.B 相同）。触发倒计时的压力板（ARC-R82、R83）是 HoldSec 大于 0 的压力板：踩一下通 HoldSec 秒，时间到了就断。
    /// Hazard 周期障碍（ARC-R69）：一块按自己的轨迹来回走的长方体，不挡路，碰到它的人扣护盾。可以不读触发器（一直开着），读了就只在通的时候伤人。
    /// </summary>
    public enum MechKind : byte { Plate = 0, Switch = 1, Door = 2, Platform = 3, Key = 4, Hazard = 5, Sensor = 6, Relay = 7, Timer = 8, Crate = 9, Emitter = 10, Mirror = 11, Receiver = 12, Shooter = 13, Teleport = 14, Bounce = 15, Wind = 16, Gravity = 17, Rail = 18, Swing = 19, Magnet = 20, MagnetSwitch = 21, Seesaw = 22 }

    /// <summary>感应器认谁：玩家、玩家的敌人（怪物与敌方单位）、谁都算。</summary>
    public enum SensorWho : byte { Players = 0, Hostiles = 1, Anyone = 2 }

    /// <summary>
    /// 一件机关。触发器用 Pos、Radius（压力板还有 Latch）；门用 Solid（它是关卡静止方块体里的第几块）；平台用 Mover（第几组会动的方块体）。
    /// 被控制的东西用 Inputs 指明读哪几件触发器（按它们在清单里的编号）：All 为假是“任何一件通了就算通”，为真是“全部通了才算”；Invert 把结果反过来。
    /// 连接的规矩（IW-037、IWA-05）：一件机关只能读清单里排在它前面的、给得出通断的机关。这样连不出环，每个 tick 按清单的次序算一遍就都是最新的；
    /// 编辑器保存时把玩家连的线排成这个次序（连成环的排不出来，保存不了）。
    /// </summary>
    public sealed class MechPart
    {
        public MechKind Kind;
        public Vec3 Pos; public float Radius; public bool Latch;
        public float Power;                       // 弹跳垫弹多高（米）；气流的速度（米/秒）
        public int People;                        // 压力板：要几名玩家同时踩着（0：谁踩都行，箱子也行）
        public int Solid = -1, Mover = -1;
        public bool Return;                       // 平台：通了走到另一头停住，断了自己走回起点
        public Vec3 Half; public SolidTrack Track; public float Damage;   // 周期障碍：半边长、轨迹（位置只由 tick 决定）、碰一下扣多少护盾
        public float PeriodSec;                   // 周期障碍的轨迹一个来回多少秒（关卡蓝图里写秒；定型时换成 Track.PeriodTicks）
        public SensorWho Who;                     // 感应器认谁
        public float OnSec, OffSec, HoldSec;      // 定时器
        public Vec3 Turn, TurnOn;                 // 发射器、镜子的朝向（偏航、俯仰、滚转，度；含义同 Solid.Turned）；镜子通了之后用 TurnOn
        public int Mover2 = -1;   // 跷跷板的另一头（Mover 是这一头）
        public int[] Inputs = new int[0]; public bool All, Invert;
        /// <summary>给得出“通 / 断”、可以被后面的机关读的：压力板、开关、钥匙、感应器、线路、定时器。</summary>
        public bool IsSource { get { return Kind == MechKind.Plate || Kind == MechKind.Switch || Kind == MechKind.Key || Kind == MechKind.Sensor || Kind == MechKind.Relay || Kind == MechKind.Timer || Kind == MechKind.Receiver || Kind == MechKind.MagnetSwitch; } }
        /// <summary>自己感应外界、不读别的机关的。</summary>
        /// <summary>改变人怎么移动的范围类机关（弹跳垫、气流、重力区）：它们通没通要让移动的规则知道（Terrain.ZonesOn）。</summary>
        public bool IsZone { get { return Kind == MechKind.Bounce || Kind == MechKind.Wind || Kind == MechKind.Gravity || Kind == MechKind.Rail || Kind == MechKind.Swing || Kind == MechKind.Magnet; } }
        public bool IsSensing { get { return Kind == MechKind.Plate || Kind == MechKind.Switch || Kind == MechKind.Key || Kind == MechKind.Sensor || Kind == MechKind.Receiver || Kind == MechKind.Crate || Kind == MechKind.MagnetSwitch; } }
    }

    /// <summary>钥匙的状态（MechState 里的那个字节）。只有 Used 算“通”。</summary>
    /// <summary>关卡里的一个房间：一块长方体范围（见 LevelBlueprint.Rooms）。</summary>
    public struct LevelRoom { public Vec3 Pos, Half; public RoomFloor Floor; }

    /// <summary>
    /// 房间的地板是什么形状（ARC-R144、R153：“迷你星球的每个星球也应该是房间，只是把地板变成球形，壳中斗同理”“允许一个内部世界里存在不同地板的房间”）。
    /// Flat 平的；Planet 星球（站在球的外面）；Shell 壳（站在球壳的内壁上）。球的半径是房间三个方向里最小的那个半宽。
    /// 现在这只是关卡里记下来的数据：对局里按它来走路、受重力还没有做（见设计文档第四十六节的做法与分步）。
    /// </summary>
    public enum RoomFloor : byte { Flat = 0, Planet = 1, Shell = 2 }
    public static class RoomFloors
    {
        public static readonly string[] Names = { "flat", "planet", "shell" };
        public static bool TryParse(string s, out RoomFloor f) { int k = Array.IndexOf(Names, s); f = (RoomFloor)Math.Max(0, k); return k >= 0; }
    }

    public static class KeyState { public const byte Home = 0, Carried = 1, Used = 2; }

    /// <summary>
    /// 受机关控制的一组会动的方块体走到了哪：Phase 是 AtTick 那一刻的“轨迹时间”，之后每个 tick 加 Rate（1 往前、0 停、-1 往回），
    /// 夹在 Lo 与 Hi 之间（走到头就停住）。PrevRate 是 AtTick 之前的速率（算“上一个 tick 在哪”要用）。
    /// </summary>
    /// Free：这一组不走轨迹，位置由对局自己记着（箱子）：见 Terrain.FreePos。
    /// <summary>箱子的状态字节：低位是已经挨了几下（ARC-R77：打 3 下打破、回到原处、清零）；Lost：掉出关卡了，等着回原处。</summary>
    public static class CrateState { public const byte HitMask = 0x0F, Lost = 0x80; }

    public struct MoverDrive { public bool Driven, Free; public int Rate, PrevRate, Phase, AtTick, Lo, Hi; }

    /// <summary>
    /// 一份内部关卡的路线：起点、检查点、终点、掉到多低算失败；横版关卡还有“锁在哪个平面上”（ARC-R60）。
    /// 起点与检查点上方必须是空的：人出现在那一处最高的方块体顶面上（Terrain.StandHeight）。
    /// </summary>
    /// <summary>关卡里的一个守卫（ARC-R105，用户 2026-12-12 13:01：“巡逻单位可以使用占位机器人，用于测试主副武器的攻击和套装效果”）：站在 Pos，近战或远程的机器人，敌对。</summary>
    /// <summary>
    /// 守卫是哪种单位（ARC-R108，用户 2026-12-12 13:29：“守卫就使用PVE机器人占位即可，土著堡垒里的守卫就是土著”；ARC-R118 提到小怪、精英、首领守卫）。
    /// 文本里的名字见 GuardKinds.Names；用的单位见 GuardKinds.Unit。
    /// </summary>
    public enum GuardKind : byte { Melee = 0, Ranged = 1, Native = 2, NativeShooter = 3, Elite = 4, Boss = 5 }

    public static class GuardKinds
    {
        public static readonly string[] Names = { "melee", "ranged", "native", "native-shooter", "elite", "boss" };
        static readonly short[] units = { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged, MatchRuleSet.UnitNativeGrunt, MatchRuleSet.UnitNativeShooter, MatchRuleSet.UnitNativeElite, MatchRuleSet.UnitNativeBoss };
        public static short Unit(GuardKind k) { return units[(int)k]; }
        public static bool TryParse(string name, out GuardKind k) { int i = Array.IndexOf(Names, name); k = (GuardKind)Math.Max(i, 0); return i >= 0; }
    }

    public struct LevelGuard
    {
        public Vec3 Pos; public GuardKind Kind;
        public bool Patrols; public Vec3 PatrolTo;   // 巡逻的守卫（ARC-R122）：没有目标时在 Pos 和 PatrolTo 之间来回走
        public bool Cloaked;   // 隐形的守卫（ARC-R110）：一直带着迷彩，眼（反隐形）照得见；它出手时短暂显形，和烟雾迷彩同一条规则
    }

    public sealed class InnerCourse
    {
        public Vec3 Start;
        public Vec3[] Checkpoints = new Vec3[0];
        public Vec3 Goal;
        public float FailBelowY;        // 脚底低于这个高度就算掉下去了
        public LevelGuard[] Guards = new LevelGuard[0];   // 守卫（占位的巡逻单位，ARC-R105）
        public LevelRoom[] Rooms = new LevelRoom[0];      // 房间（见 LevelBlueprint.Rooms）：对局里只画自己所在的那个房间（ARC-R146）
        public Vec3[] Cars = new Vec3[0];                 // 车停在哪（ARC-R99）
        public bool[] HiddenSolid = new bool[0];          // 第 k 块不动的方块体是不是隐形的（ARC-R110）：照样挡路、照样能站，只是要己方的眼照到才看得见
        public bool Side;               // 横版：所有玩家锁在 z = PlaneZ 这个竖直的平面上
        public float PlaneZ;
    }

    /// <summary>手写的方块体关卡（A1 的测试关；蓝图与定型做出来之后由蓝图取代，ARC-03）。按名字取，模拟与客户端各自生成同一份。</summary>
    public static class SolidLevels
    {
        /// <summary>A1 的方块体测试场：手写的，不是关卡蓝图。</summary>
        public const string YardName = "yard";
        public static SolidLevel Build(string name, int tickHz)
        {
            switch (name)
            {
                case YardName: return Yard(tickHz);
                default: return Blueprint(name).Build(tickHz);   // 其余的都是关卡蓝图：内置的，或者登记进来的（玩家搭的）
            }
        }

        // ---- 关卡蓝图的登记处：按名字取。内置的两份写在 Level.cs；玩家搭的由宿主（验证通关、开房间）登记进来 ----
        static readonly System.Collections.Generic.Dictionary<string, LevelBlueprint> registered = new System.Collections.Generic.Dictionary<string, LevelBlueprint>();

        public static LevelBlueprint Blueprint(string name)
        {
            switch (name)
            {
                case "side-test": return Levels.SideTest();
                case "lift-test": return Levels.LiftTest();
                case "puzzle-test": return Levels.PuzzleTest();
                case "showcase": return Levels.Showcase();
                case "box-test": return Levels.BoxTest();
                case "rooms-test": return Levels.RoomsTest();
            }
            lock (registered)
            {
                LevelBlueprint bp;
                if (registered.TryGetValue(name, out bp)) return bp;
            }
            throw new ArgumentException("solid level '" + name + "' is not known; built in: yard, side-test, lift-test, puzzle-test, showcase, box-test, rooms-test; and whatever was registered");
        }

        /// <summary>登记一份关卡蓝图，返回取它用的名字（由它的内容算出来：同一份内容得到同一个名字）。不合规矩的蓝图直接报错。</summary>
        public static string Register(LevelBlueprint bp)
        {
            var problems = bp.Validate();
            if (problems.Count > 0) throw new ArgumentException("level blueprint '" + bp.Name + "' is not valid: " + string.Join("; ", problems.ToArray()));
            string name = "level:" + bp.Hash().ToString("x16");
            lock (registered) registered[name] = bp;
            return name;
        }

        /// <summary>
        /// 测试场（48 米见方的平地上）：一堵转了 30 度的宽墙（顶上站得住）、一堵转了 60 度的窄墙（顶上站不住）、
        /// 一段 25 度的坡道通到一个平台、一块 55 度的陡板（站不住）、两块拼成的矮台、一块悬空的板（底下能走、头会顶到）；
        /// 会动的：一块贴着地面来回平移的板、一台在地面与平台高度之间升降的升降机、一块原地慢慢转的转盘。尺寸与速度都是为了试验，不是规则。
        /// </summary>
        static SolidLevel Yard(int tickHz)
        {
            float rampLen = 4f, rampRise = (float)Math.Sin(25.0 * Math.PI / 180.0) * rampLen, rampRun = (float)Math.Cos(25.0 * Math.PI / 180.0) * rampLen;
            float deck = 2f * rampRise;   // 坡道顶端的高度：平台与它齐平
            float deckTop = deck - 0.1f;
            var statics = new SolidSet(new[]
            {
                Solid.Turned(new Vec3(14f, 1.5f, 34f), new Vec3(5f, 1.5f, 1.5f), 30f, 0f, 0f),            // 宽墙：顶面 3 米宽
                Solid.Turned(new Vec3(34f, 1.5f, 34f), new Vec3(5f, 1.5f, 0.25f), 60f, 0f, 0f),           // 窄墙：顶面 0.5 米宽
                Solid.Turned(new Vec3(24f - rampRun, rampRise - 0.2f, 14f), new Vec3(rampLen, 0.2f, 1.5f), 0f, 0f, 25f),   // 坡道：沿 +x 升高
                Solid.Aligned(new Vec3(27f, deck * 0.5f - 0.1f, 14f), new Vec3(3f, deck * 0.5f - 0.1f + 0.1f, 3f)),       // 平台：坡道通上来
                Solid.Turned(new Vec3(38f, 1.6f, 14f), new Vec3(2.5f, 0.2f, 2f), 0f, 0f, 55f),            // 陡板
                Solid.Aligned(new Vec3(9f, 0.5f, 20f), new Vec3(1f, 0.5f, 1.5f)),                         // 矮台（两块拼成）
                Solid.Aligned(new Vec3(11f, 0.5f, 20f), new Vec3(1f, 0.5f, 1.5f)),
                Solid.Aligned(new Vec3(24f, 3.2f, 26f), new Vec3(3f, 0.2f, 3f)),                          // 悬空的板：板底离地 3 米
            });
            // 会动的三组：形状写在各自的坐标里（顶面在各自的 y = 0）
            var plate = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, -0.1f, 0f), new Vec3(2f, 0.1f, 2f)) });
            var movers = new[]
            {
                // 平移的板：顶面离地 0.2 米（迈得上去），在 x = 8 到 16 之间来回，一个来回 8 秒
                new SolidMover { Group = new SolidGroup(plate, new SolidPose()), Track = new SolidTrack { A = new Vec3(8f, 0.2f, 6f), B = new Vec3(16f, 0.2f, 6f), PeriodTicks = 8 * tickHz } },
                // 升降机：贴着平台的 +z 一侧，在离地 0.2 米与平台顶面之间升降，一个来回 6 秒
                new SolidMover { Group = new SolidGroup(plate, new SolidPose()), Track = new SolidTrack { A = new Vec3(27f, 0.2f, 19f), B = new Vec3(27f, deckTop, 19f), PeriodTicks = 6 * tickHz } },
                // 转盘：原地每秒转 30 度
                new SolidMover { Group = new SolidGroup(plate, new SolidPose()), Track = new SolidTrack { A = new Vec3(40f, 0.2f, 24f), B = new Vec3(40f, 0.2f, 24f), PeriodTicks = 0, YawDegPerTick = 30f / tickHz } },
            };
            return new SolidLevel { Statics = statics, Movers = movers };
        }
    }
}
