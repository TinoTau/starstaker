// 载具的运动机构（ARC-R260：按规则运动，不做真实物理；R261 机构只给创作空间，走法仍由移动组件定；R270 形态是玩家用机构搭出来的）。
// 用户 2026-12-13 20:49：“一辆车不用专门设定形态数量，应该是玩家通过运动机构在蓝图系统里搭建的……玩家自行拼接运动机构的两端，也就确定了使用中能够变成的形态。
// 在驾驶室里准备一个按钮来控制全车的运动机构启动，就能进行变形了。变形过程最好还是通过机构运动来自然变换，而不是通过动画直接变身”。
//
// 做法：机构是一种零件（转动关节 Hinge、伸缩 Slider）。它粘着两边：驾驶座那一边不动（底座），另一边整串零件（连同更远处的机构）跟着它动。
// 关着时在 0，开着时在 Travel；驾驶室里一个按钮让全车的机构一起从关到开、或从开到关，按各自的速度动过去——所以一辆车有两种形态（全关、全开），
// 中间的每一刻都是真的零件位置（服务器与客户端用同一个 Pose 算，画出来就是这样，没有另做的变身动画）。
// 每种形态各自定型、各自验证、各自算性能（哪种移动组件贴地按哪种走，ARC-R232），所以变形换的是走法本身。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed class VehicleRig
    {
        public readonly Blueprint Base;              // 全关时的样子（编辑器里搭出来的就是这个）
        public readonly int[] Joints;                // 机构零件的下标，从离驾驶座最远的排到最近的（先转里层的，再转外层的）
        readonly bool[][] moves;                     // moves[k][i]：第 k 个机构动的时候，第 i 个零件跟着动
        readonly bool[] swung;                       // swung[i]：第 i 个零件被来回摆的机构带着
        public bool HasJoints { get { return Joints.Length > 0; } }
        /// <summary>有变形用的机构（转动关节、伸缩）：车有两种形态。只有来回摆的不算。</summary>
        public readonly bool HasForms;
        /// <summary>有来回摆的机构（ARC-R260）。</summary>
        public readonly bool HasSwing;

        /// <summary>堡垒上的机关（ARC-R389）：没有驾驶座，哪一边不动按“大的那一边”定（见构造里的说明）；摆姿势时不把最低点挪到地面（堡垒立在哪就在哪）。</summary>
        public readonly bool Fortress;

        public VehicleRig(Blueprint bp) : this(bp, false) { }

        public VehicleRig(Blueprint bp, bool fortress)
        {
            Base = bp; Fortress = fortress;
            int n = bp.Parts.Length;
            var joints = new List<int>();
            for (int i = 0; i < n; i++) if (IsJoint(bp.Parts[i].Vehicle)) joints.Add(i);
            int seat = -1;
            for (int i = 0; i < n && seat < 0; i++) if (bp.Parts[i].Vehicle == VehicleKind.Seat) seat = i;
            for (int i = 0; i < n && seat < 0; i++) if (bp.Parts[i].Vehicle == VehicleKind.Core) seat = i;   // 只装核心的无人车没有驾驶座：根是核心
            // 谁挨着谁（与定型同一个“粘在一起”的判断）
            var solids = new Solid[n];
            for (int i = 0; i < n; i++) solids[i] = Solid.Of(bp.Parts[i]);
            var touch = new List<int>[n];
            for (int i = 0; i < n; i++) touch[i] = new List<int>();
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (solids[i].Touches(solids[j], Bake.GlueTolerance)) { touch[i].Add(j); touch[j].Add(i); }
            // 每个机构：从驾驶座出发、不经过它自己能走到的是底座那一边；剩下的（经过它才连得上的）跟着它动。没有驾驶座的蓝图不动（验证会说缺驾驶座）
            var mv = new bool[joints.Count][]; var depth = new int[joints.Count];
            for (int k = 0; k < joints.Count; k++)
            {
                mv[k] = new bool[n];
                // 底座从哪一件算起：载具是驾驶座；堡垒没有驾驶座，是挨着这个机构的几串零件里体积最大的那一串（一样大取零件序号小的）——墙带着门板动，不是门板带着墙动
                int root = fortress ? BiggestSide(joints[k], touch, bp) : seat;
                if (root < 0 || root == joints[k]) continue;
                var seen = new bool[n]; seen[joints[k]] = true; seen[root] = true;
                var q = new Queue<int>(); q.Enqueue(root);
                while (q.Count > 0) { int a = q.Dequeue(); foreach (int b in touch[a]) if (!seen[b]) { seen[b] = true; q.Enqueue(b); } }
                // 机构自己的另一边：挨着机构、底座那一边走不到的
                var far = new Queue<int>();
                foreach (int b in touch[joints[k]]) if (!seen[b]) { seen[b] = true; mv[k][b] = true; far.Enqueue(b); }
                while (far.Count > 0) { int a = far.Dequeue(); foreach (int b in touch[a]) if (!seen[b]) { seen[b] = true; mv[k][b] = true; far.Enqueue(b); } }
            }
            // 深度：这个机构自己被几个机构带着动（越深越先转）
            for (int k = 0; k < joints.Count; k++) for (int m = 0; m < joints.Count; m++) if (m != k && mv[m][joints[k]]) depth[k]++;
            var order = new int[joints.Count];
            for (int k = 0; k < order.Length; k++) order[k] = k;
            Array.Sort(order, (a, b) => depth[b] != depth[a] ? depth[b] - depth[a] : joints[a] - joints[b]);   // 深的在前；一样深按零件的先后（两端逐位相同）
            Joints = new int[order.Length]; moves = new bool[order.Length][];
            for (int k = 0; k < order.Length; k++) { Joints[k] = joints[order[k]]; moves[k] = mv[order[k]]; }
            foreach (int j in Joints) { if (bp.Parts[j].Vehicle == VehicleKind.Swing) HasSwing = true; else HasForms = true; }
            swung = new bool[n];
            for (int k = 0; k < Joints.Length; k++) if (bp.Parts[Joints[k]].Vehicle == VehicleKind.Swing) for (int i = 0; i < n; i++) if (moves[k][i]) swung[i] = true;
        }

        /// <summary>去掉机构 joint 以后，挨着它的几串零件里体积最大的那一串的一件（挨着 joint 的那一件）；它什么都不挨着返回 -1。</summary>
        static int BiggestSide(int joint, List<int>[] touch, Blueprint bp)
        {
            int n = bp.Parts.Length, best = -1; float bestVol = -1f;
            var seen = new bool[n]; seen[joint] = true;
            foreach (int start in touch[joint])
            {
                if (seen[start]) continue;   // 已经算在前面某一串里
                float vol = 0f; seen[start] = true;
                var q = new Queue<int>(); q.Enqueue(start);
                while (q.Count > 0)
                {
                    int a = q.Dequeue(); var h = bp.Parts[a].Half; vol += h.X * h.Y * h.Z;
                    foreach (int b in touch[a]) if (!seen[b]) { seen[b] = true; q.Enqueue(b); }
                }
                if (vol > bestVol) { bestVol = vol; best = start; }   // touch[joint] 按零件序号从小到大，一样大的留下先遇到的
            }
            return best;
        }

        public static bool IsJoint(VehicleKind k) { return k == VehicleKind.Hinge || k == VehicleKind.Slider || k == VehicleKind.Swing; }

        /// <summary>来回摆的机构此刻摆到哪（-1 到 1，正弦）：模拟按它自己的 tick 算，客户端按画面的 tick 算，同一个式子（ARC-R260）。</summary>
        public static float SwingAt(double tick, int tickHz, float periodSec)
        {
            double period = Math.Max(1.0, periodSec * tickHz);
            return (float)Math.Sin(2.0 * Math.PI * (tick % period) / period);
        }

        /// <summary>第 k 个机构（Joints 的次序）动的时候，第 i 个零件跟不跟着动。</summary>
        public bool Moves(int k, int i) { return moves[k][i]; }

        /// <summary>
        /// 全车的机构都走到 f（0 全关、1 全开；每个机构走到自己 Travel 的 f 倍）时的样子：先转里层的再转外层的，零件的朝向跟着转。
        /// 再整体上下挪，让最低的一点在 y = 0（变形把车撑高、放低，VehicleSpec 把原点当作车底）。f 为 0 时就是 Base 本身。
        /// </summary>
        public Blueprint Pose(float f) { return Pose(f, 0f); }

        /// <summary>
        /// 同上，再加上来回摆的机构摆到 swing（-1 到 1；每个摆到自己 Travel 的 swing 倍）。摆动不改变车底在哪：最低的一点只按没被摆动带着的零件算（锯齿往下挥不会把车顶起来）。
        /// </summary>
        public Blueprint Pose(float f, float swing) { return Pose(f, swing, new PoseBuffer()); }

        /// <summary>
        /// 摆姿势用的工作区（代码审查 2026-12-14 C1）：每个 tick、每帧都要摆的地方（对局里在摆动、在变形的车）各留一份反复用，不再每次新建一份蓝图和四个数组。
        /// 摆出来的蓝图就放在这份工作区里：下一次用同一份工作区摆，上一次的结果就被盖掉——要留着的另用一份（或用不带工作区的 Pose）。
        /// </summary>
        public sealed class PoseBuffer
        {
            internal Vec3[] C, Ax, Ay, Az; internal Blueprint Out;
            internal void Fit(Blueprint b)
            {
                int n = b.Parts.Length;
                if (C == null || C.Length != n) { C = new Vec3[n]; Ax = new Vec3[n]; Ay = new Vec3[n]; Az = new Vec3[n]; Out = null; }
                if (Out == null || Out.Name != b.Name || Out.Version != b.Version) Out = new Blueprint { Name = b.Name, Version = b.Version, Parts = new BlueprintPart[n] };
            }
        }

        /// <summary>同上，摆在 buf 里（见 PoseBuffer）。算法、结果与不带工作区的逐位相同。</summary>
        public Blueprint Pose(float f, float swing, PoseBuffer buf)
        {
            if (Joints.Length == 0 || (f == 0f && swing == 0f)) return Base;
            int n = Base.Parts.Length;
            buf.Fit(Base);
            Vec3[] c = buf.C, ax = buf.Ax, ay = buf.Ay, az = buf.Az;
            for (int i = 0; i < n; i++)
            {
                var p = Base.Parts[i]; var s = Solid.Of(p);
                c[i] = p.Pos; ax[i] = s.AxisX; ay[i] = s.AxisY; az[i] = s.AxisZ;
            }
            for (int k = 0; k < Joints.Length; k++)
            {
                int j = Joints[k]; var jp = Base.Parts[j];
                Vec3 pivot = c[j];
                if (jp.Vehicle == VehicleKind.Hinge || jp.Vehicle == VehicleKind.Swing)
                {
                    Vec3 axis = az[j]; double a = jp.Travel * (jp.Vehicle == VehicleKind.Swing ? swing : f) * Math.PI / 180.0;
                    if (a == 0.0) continue;
                    float cs = (float)Math.Cos(a), sn = (float)Math.Sin(a);
                    for (int i = 0; i < n; i++)
                    {
                        if (!moves[k][i]) continue;
                        c[i] = pivot + Turn(c[i] - pivot, axis, cs, sn);
                        ax[i] = Turn(ax[i], axis, cs, sn); ay[i] = Turn(ay[i], axis, cs, sn); az[i] = Turn(az[i], axis, cs, sn);
                    }
                }
                else
                {
                    Vec3 d = ay[j] * (jp.Travel * f);
                    for (int i = 0; i < n; i++) if (moves[k][i]) c[i] = c[i] + d;
                }
            }
            var parts = buf.Out.Parts;
            float low = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var p = Base.Parts[i];
                // 转过之后的朝向写回三个角（Solid.Turned 的 R = Ry(yaw)·Rx(pitch)·Rz(roll)：AxisZ = (sy·cp, −sp, cy·cp)，AxisX.y = cp·sr，AxisY.y = cp·cr）
                float pitch = (float)(Math.Asin(Math.Max(-1f, Math.Min(1f, -az[i].Y))) * 180.0 / Math.PI);
                float yaw = (float)(Math.Atan2(az[i].X, az[i].Z) * 180.0 / Math.PI);
                float roll = (float)(Math.Atan2(ax[i].Y, ay[i].Y) * 180.0 / Math.PI);
                p.Pos = c[i]; p.Yaw = yaw; p.Pitch = pitch; p.Roll = roll;
                parts[i] = p;
                if (!swung[i]) low = Math.Min(low, c[i].Y - (Math.Abs(ax[i].Y) * p.Half.X + Math.Abs(ay[i].Y) * p.Half.Y + Math.Abs(az[i].Y) * p.Half.Z));
            }
            if (!Fortress) for (int i = 0; i < n; i++) parts[i].Pos = new Vec3(parts[i].Pos.X, parts[i].Pos.Y - low, parts[i].Pos.Z);
            return buf.Out;
        }

        /// <summary>从全关到全开（或反过来）要几秒：最慢的那个机构走完（VehicleRules 的机构速度）。没有机构是 0。</summary>
        public float TransformSec(VehicleRules r)
        {
            float t = 0f;
            foreach (int j in Joints)
            {
                var p = Base.Parts[j];
                if (p.Vehicle == VehicleKind.Swing) continue;   // 来回摆的不参与变形
                t = Math.Max(t, p.Vehicle == VehicleKind.Hinge ? Math.Abs(p.Travel) / r.HingeDegPerSec : Math.Abs(p.Travel) / r.SliderPerSec);
            }
            return t;
        }

        /// <summary>向量 v 绕单位轴 k 转一个角（cos、sin 已算好；罗德里格斯公式）。</summary>
        static Vec3 Turn(Vec3 v, Vec3 k, float cs, float sn)
        {
            float d = k.X * v.X + k.Y * v.Y + k.Z * v.Z;
            Vec3 cross = new Vec3(k.Y * v.Z - k.Z * v.Y, k.Z * v.X - k.X * v.Z, k.X * v.Y - k.Y * v.X);
            return v * cs + cross * sn + k * (d * (1f - cs));
        }
    }
}
