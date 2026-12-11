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
        Solid[] levelStatics;          // 关卡全部的静止方块体（含关着的门）；Solids 是其中此刻挡路的那些
        /// <summary>开着的门：第 k 位对应机关清单里的第 k 件。</summary>
        public int DoorsOpen;
        public MoverDrive[] Drive = new MoverDrive[0];

        void LoadMech(SolidLevel level)
        {
            Mech = level.Mech; DoorsOpen = 0;
            levelStatics = level.Statics.Items;
            Drive = new MoverDrive[level.Movers.Length];
            if (Mech == null) return;
            var problems = new System.Collections.Generic.List<string>();
            LevelBlueprint.CheckMech(Mech, levelStatics.Length, level.Movers, problems);
            if (problems.Count > 0) throw new InvalidOperationException("the level's mechanisms are not valid: " + string.Join("; ", problems.ToArray()));
            for (int k = 0; k < Mech.Length; k++)
            {
                var p = Mech[k];
                if (p.Kind != MechKind.Platform) continue;
                int period = Movers[p.Mover].Track.PeriodTicks;
                // 来回走的：轨迹时间不设限；“通了过去、断了回来”的：只在起点（0）与另一头（半个周期）之间
                Drive[p.Mover] = new MoverDrive { Driven = true, Rate = p.Return ? -1 : 0, PrevRate = p.Return ? -1 : 0, Lo = p.Return ? 0 : int.MinValue / 2, Hi = p.Return ? period / 2 : int.MaxValue / 2 };
            }
        }

        /// <summary>哪些门开着。变了才重建挡路的方块体，并让 Version 递增。</summary>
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
        public float StandHeight(float x, float z)
        {
            float y;
            if (Course != null && Solids != null && Solids.GroundBelow(x, z, 1e4f, out y)) return y;
            return FieldHeight(x, z);
        }

        public void SetMoverTick(int tick)
        {
            if (Movers.Length == 0 || tick == MoverTick) return;
            MoverTick = tick;
            for (int i = 0; i < Movers.Length; i++) { Movers[i].Prev = Movers[i].Track.At(MoverPhase(i, tick - 1)); Movers[i].Group.Pose = Movers[i].Track.At(MoverPhase(i, tick)); }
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
        public bool SlidesOffSolid(float x, float z, float r, float y, out Vec2 slide)
        {
            slide = new Vec2(0f, 0f);
            if (Solids == null) return false;
            float top;
            if (floorFn == null) floorFn = FieldHeight;
            if (Solids.FootingBelow(x, z, r, y + FootClear(r) + StepEps, MaxWalkSlope, floorFn, out top, out slide) != Footing.Slide) return false;
            // 正落在脚下的表面上（Ground：身体被一圈里最高的点托着），不是从上方飞过
            return y <= Ground(x, z, r, y) + StepEps;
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
    /// Key 钥匙（ARC-R68）：碰到就捡起、带着走；带到读它的那扇门跟前，门就开，钥匙用掉。它也是触发器：用掉了才算“通”。
    /// Sensor 感应器：它的范围里（一个球）有它认的人就通——不用踩着，路过、跳过去都算。
    /// Relay 线路（IW-020 的“能源传导”、IW-037 的“能源线路”）：自己不感应什么，把读到的几件按“任何一件 / 全部 / 反过来”合成一个通断，再给后面的用。
    /// Timer 定时器：不读别的时自己按“通 OnSec、断 OffSec”循环；读了别的时是延时——读到通就通，读到断之后再通 HoldSec 才断。
    /// Hazard 周期障碍（ARC-R69）：一块按自己的轨迹来回走的长方体，不挡路，碰到它的人扣护盾。可以不读触发器（一直开着），读了就只在通的时候伤人。
    /// </summary>
    public enum MechKind : byte { Plate = 0, Switch = 1, Door = 2, Platform = 3, Key = 4, Hazard = 5, Sensor = 6, Relay = 7, Timer = 8 }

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
        public int Solid = -1, Mover = -1;
        public bool Return;                       // 平台：通了走到另一头停住，断了自己走回起点
        public Vec3 Half; public SolidTrack Track; public float Damage;   // 周期障碍：半边长、轨迹（位置只由 tick 决定）、碰一下扣多少护盾
        public float PeriodSec;                   // 周期障碍的轨迹一个来回多少秒（关卡蓝图里写秒；定型时换成 Track.PeriodTicks）
        public SensorWho Who;                     // 感应器认谁
        public float OnSec, OffSec, HoldSec;      // 定时器
        public int[] Inputs = new int[0]; public bool All, Invert;
        /// <summary>给得出“通 / 断”、可以被后面的机关读的：压力板、开关、钥匙、感应器、线路、定时器。</summary>
        public bool IsSource { get { return Kind == MechKind.Plate || Kind == MechKind.Switch || Kind == MechKind.Key || Kind == MechKind.Sensor || Kind == MechKind.Relay || Kind == MechKind.Timer; } }
        /// <summary>自己感应外界、不读别的机关的。</summary>
        public bool IsSensing { get { return Kind == MechKind.Plate || Kind == MechKind.Switch || Kind == MechKind.Key || Kind == MechKind.Sensor; } }
    }

    /// <summary>钥匙的状态（MechState 里的那个字节）。只有 Used 算“通”。</summary>
    public static class KeyState { public const byte Home = 0, Carried = 1, Dropped = 2, Used = 3; }

    /// <summary>
    /// 受机关控制的一组会动的方块体走到了哪：Phase 是 AtTick 那一刻的“轨迹时间”，之后每个 tick 加 Rate（1 往前、0 停、-1 往回），
    /// 夹在 Lo 与 Hi 之间（走到头就停住）。PrevRate 是 AtTick 之前的速率（算“上一个 tick 在哪”要用）。
    /// </summary>
    public struct MoverDrive { public bool Driven; public int Rate, PrevRate, Phase, AtTick, Lo, Hi; }

    /// <summary>
    /// 一份内部关卡的路线：起点、检查点、终点、掉到多低算失败；横版关卡还有“锁在哪个平面上”（ARC-R60）。
    /// 起点与检查点上方必须是空的：人出现在那一处最高的方块体顶面上（Terrain.StandHeight）。
    /// </summary>
    public sealed class InnerCourse
    {
        public Vec3 Start;
        public Vec3[] Checkpoints = new Vec3[0];
        public Vec3 Goal;
        public float FailBelowY;        // 脚底低于这个高度就算掉下去了
        public bool Side;               // 横版：所有玩家锁在 z = PlaneZ 这个竖直的平面上
        public float PlaneZ;
    }

    /// <summary>手写的方块体关卡（A1 的测试关；蓝图与定型做出来之后由蓝图取代，ARC-03）。按名字取，模拟与客户端各自生成同一份。</summary>
    public static class SolidLevels
    {
        public static SolidLevel Build(string name, int tickHz)
        {
            switch (name)
            {
                case "yard": return Yard(tickHz);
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
            }
            lock (registered)
            {
                LevelBlueprint bp;
                if (registered.TryGetValue(name, out bp)) return bp;
            }
            throw new ArgumentException("solid level '" + name + "' is not known; built in: yard, side-test, lift-test; and whatever was registered");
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
