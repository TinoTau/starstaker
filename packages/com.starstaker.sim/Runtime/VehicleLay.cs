// 车会翻（STN-R96、R103、R104；细节设计第二节）：六种倒向，定型时每种倒向各算一份（不在对局里算）。
// 坐标都是“车头坐标”：x 朝车头、y 朝上、z 朝车的左边（和车头角度转到地面上的那一套一样，VehicleArms.ArmAt）。
// 一种倒向就是“车身的哪一根轴朝下”；翻一次转 90 度（大冲击也只翻 90 度，连着挨就连着翻）。
using System;

namespace StarStaker.Sim
{
    /// <summary>车的倒向（STN-R96 细节设计第二节第 1 条）：正着、往左倒、往右倒、往前倒（车头着地）、往后倒（车尾着地）、四脚朝天。</summary>
    public enum Lay : byte { Upright, Left, Right, Front, Back, Upside }

    /// <summary>一种倒向下这辆车的样子：哪些零件贴地（支撑范围）、重心多高、往四个方向各有多少倾翻余量（重心到支撑范围那条边的水平距离 ÷ 重心高度）。</summary>
    public sealed class VehicleLay
    {
        public bool[] Support;           // 每个零件（按蓝图的下标）这个倒向下是不是贴地
        public Vec3 Com;                 // 重心（车头坐标，相对车的原点；y 从贴地的那一面算起就是 ComHeight）
        public float ComHeight;          // 重心离地多高
        public float[] Margin = new float[4];   // 往前、往左、往后、往右的倾翻余量（坡度的正切比它大就往那边倒）；小于 0：重心在支撑范围外面，平地上也站不住
        public float[] Reach = new float[4];    // 支撑范围往四个方向伸出多远（车头坐标，相对原点）
        public float Lift;                      // 这个倒向下车身比正着时抬高多少（贴地的那一面换了）：零件的高度 = 转过去的高度 + Lift
        public float Height;                    // 这个倒向下车有多高（对地形的身体，ARC-R247 的圆柱换成这一份的高）
        // 翻了以后照样能开（STN-R96.3）：这个倒向下贴地的移动组件定走法（同 ARC-R232、R236 的规矩），没有就开不了
        public bool CanDrive; public VehicleKind Gait; public float Speed; public Terrain.Mobility Mobility;
    }

    public static class VehicleLays
    {
        /// <summary>四个方向（车头坐标）：往前、往左、往后、往右。</summary>
        public static readonly Vec3[] Dirs = { new Vec3(1f, 0f, 0f), new Vec3(0f, 0f, 1f), new Vec3(-1f, 0f, 0f), new Vec3(0f, 0f, -1f) };
        public const int Count = 6;

        /// <summary>车身坐标里的一点（或方向），这个倒向下在车头坐标里是哪。</summary>
        public static Vec3 Turn(Lay l, Vec3 v)
        {
            switch (l)
            {
                case Lay.Left: return new Vec3(v.X, -v.Z, v.Y);     // 左边着地：车身的 +z 朝下，车顶朝左
                case Lay.Right: return new Vec3(v.X, v.Z, -v.Y);
                case Lay.Front: return new Vec3(v.Y, -v.X, v.Z);    // 车头着地：车身的 +x 朝下，车顶朝前
                case Lay.Back: return new Vec3(-v.Y, v.X, v.Z);
                case Lay.Upside: return new Vec3(v.X, -v.Y, -v.Z);
                default: return v;
            }
        }

        /// <summary>Turn 反过来：车头坐标里的方向，是车身的哪个方向。</summary>
        public static Vec3 Back(Lay l, Vec3 w)
        {
            switch (l)
            {
                case Lay.Left: return new Vec3(w.X, w.Z, -w.Y);
                case Lay.Right: return new Vec3(w.X, -w.Z, w.Y);
                case Lay.Front: return new Vec3(-w.Y, w.X, w.Z);
                case Lay.Back: return new Vec3(w.Y, -w.X, w.Z);
                case Lay.Upside: return new Vec3(w.X, -w.Y, -w.Z);
                default: return w;
            }
        }

        /// <summary>往 dir（0 前、1 左、2 后、3 右）翻一次（90 度）以后是哪个倒向：原来朝那边的那根车身轴变成朝下。</summary>
        public static Lay Next(Lay l, int dir)
        {
            Vec3 b = Back(l, Dirs[dir]);
            for (int k = 0; k < Count; k++)
            {
                Vec3 down = Back((Lay)k, new Vec3(0f, -1f, 0f));
                if (Vec3.Dot(down, b) > 0.5f) return (Lay)k;
            }
            return l;
        }

        /// <summary>
        /// 定型时算六份（STN-R96 细节设计第二节第 2 条）：每个倒向下最低的那些零件贴地（同一套 GroundContact），
        /// 重心按零件体积算（零件一样密，STN-R100 第 5 条），倾翻余量 = 支撑范围往那边伸出去的距离减重心的位置，再除以重心高度。
        /// </summary>
        public static VehicleLay[] Of(Blueprint bp, VehicleRules r)
        {
            var all = new VehicleLay[Count];
            for (int k = 0; k < Count; k++)
            {
                var l = (Lay)k; var lay = new VehicleLay { Support = new bool[bp.Parts.Length] };
                Vec3 up = Back(l, new Vec3(0f, 1f, 0f));
                float low = float.MaxValue, vol = 0f; Vec3 sum = new Vec3(0f, 0f, 0f);
                var at = new Vec3[bp.Parts.Length]; var bottom = new float[bp.Parts.Length];
                for (int i = 0; i < bp.Parts.Length; i++)
                {
                    var p = bp.Parts[i];
                    at[i] = Turn(l, p.Pos);
                    bottom[i] = at[i].Y - VehicleEditor.Extent(p, up);
                    low = Math.Min(low, bottom[i]);
                    float v = 8f * p.Half.X * p.Half.Y * p.Half.Z;
                    vol += v; sum = sum + at[i] * v;
                }
                lay.Com = vol > 0f ? sum * (1f / vol) : new Vec3(0f, 0f, 0f);
                float top = float.MinValue;
                for (int i = 0; i < bp.Parts.Length; i++) top = Math.Max(top, at[i].Y + VehicleEditor.Extent(bp.Parts[i], up));
                lay.Height = top - low; lay.Lift = -low;
                lay.ComHeight = Math.Max(MinComHeight, lay.Com.Y - low);
                for (int i = 0; i < bp.Parts.Length; i++) lay.Support[i] = bottom[i] <= low + r.GroundContact;
                for (int d = 0; d < 4; d++)
                {
                    Vec3 dir = Dirs[d], body = Back(l, dir); float reach = float.MinValue;
                    for (int i = 0; i < bp.Parts.Length; i++)
                        if (lay.Support[i]) reach = Math.Max(reach, Vec3.Dot(at[i], dir) + VehicleEditor.Extent(bp.Parts[i], body));
                    lay.Reach[d] = reach;
                    lay.Margin[d] = (reach - Vec3.Dot(lay.Com, dir)) / lay.ComHeight;
                }
                all[k] = lay;
            }
            float low0 = -all[0].Lift;
            for (int k = 0; k < Count; k++) all[k].Lift += low0;   // 正着时 Lift 为 0（零件的高度照原来，不变）
            return all;
        }

        /// <summary>
        /// 每个倒向下能不能开、怎么开（STN-R96.3“翻了以后照样能开”“车顶安装了车轮就可以继续开”）：贴地的零件里的移动组件按 ARC-R232、R236 的规矩定走法
        /// （有浮空器就浮空；否则一样低的几种里按慢的走），只有它们托重（ARC-R237），按载重减速。正着的那一份就是车本来的性能（逐项相同）。
        /// </summary>
        public static void Drive(VehicleSpec v, VehicleRules r)
        {
            var bp = v.Blueprint;
            for (int k = 0; k < Count; k++)
            {
                var lay = v.Lays[k];
                if (k == 0) { lay.CanDrive = v.MoveCount[(int)VehicleKind.Wheel] + v.MoveCount[(int)VehicleKind.Leg] + v.MoveCount[(int)VehicleKind.Track] + v.MoveCount[(int)VehicleKind.Hover] > 0; lay.Gait = v.Move; lay.Speed = v.Speed; lay.Mobility = v.Mobility(); continue; }
                var touch = new int[VehicleRules.KindCount];
                for (int i = 0; i < bp.Parts.Length; i++) if (lay.Support[i] && VehicleSpec.IsMover(bp.Parts[i].Vehicle)) touch[(int)bp.Parts[i].Vehicle]++;
                VehicleKind gait = VehicleKind.Hover; float slowest = float.MaxValue;
                if (touch[(int)VehicleKind.Hover] == 0)
                    foreach (var m in new[] { VehicleKind.Wheel, VehicleKind.Track, VehicleKind.Leg })
                        if (touch[(int)m] > 0 && r.Speed[(int)m] < slowest) { slowest = r.Speed[(int)m]; gait = m; }
                float cap = touch[(int)gait] * r.Capacity[(int)gait];
                lay.CanDrive = cap > 0f;
                if (!lay.CanDrive) { lay.Mobility = VehicleSpec.MobilityOf(false, 0f, 0f, lay.Height); continue; }   // 开不了：原地不动，身体照这个倒向的高
                lay.Gait = gait;
                lay.Speed = r.Speed[(int)gait] * (1f - r.LoadSlowdown * Math.Min(1f, v.Mass / cap));
                bool hover = gait == VehicleKind.Hover;
                lay.Mobility = VehicleSpec.MobilityOf(hover, r.MaxSlope[(int)gait], hover ? v.HoverHeightFor(r) : r.StepHeight[(int)gait], lay.Height);
            }
        }
        const float MinComHeight = 0.05f;   // 重心贴着地面时不除以 0

        /// <summary>地面上的方向（世界坐标）换成车头坐标里最近的那一个（0 前、1 左、2 后、3 右）。</summary>
        public static int DirOf(float facing, Vec2 world)
        {
            float a = (float)Math.Atan2(world.Z, world.X) - facing;
            int d = (int)Math.Round(a / (Math.PI / 2));
            return ((d % 4) + 4) % 4;
        }

        /// <summary>车头坐标里的方向在地面上（世界坐标）朝哪。</summary>
        public static Vec2 World(float facing, int dir)
        {
            float a = facing + dir * (float)(Math.PI / 2);
            return new Vec2((float)Math.Cos(a), (float)Math.Sin(a));
        }
    }
}
