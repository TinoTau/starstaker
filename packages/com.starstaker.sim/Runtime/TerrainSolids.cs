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
        public void SetMoverTick(int tick)
        {
            if (Movers.Length == 0 || tick == MoverTick) return;
            MoverTick = tick;
            for (int i = 0; i < Movers.Length; i++) { Movers[i].Prev = Movers[i].Track.At(tick - 1); Movers[i].Group.Pose = Movers[i].Track.At(tick); }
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
    }

    /// <summary>手写的方块体关卡（A1 的测试关；蓝图与定型做出来之后由蓝图取代，ARC-03）。按名字取，模拟与客户端各自生成同一份。</summary>
    public static class SolidLevels
    {
        public static SolidLevel Build(string name, int tickHz)
        {
            switch (name)
            {
                case "yard": return Yard(tickHz);
                default: throw new ArgumentException("solid level '" + name + "' is not known; known: yard");
            }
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
