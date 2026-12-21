// 举起、旋转、拼上（蓝图试验场的拼装台，STN-R61“照王国之泪：举起一件、旋转调好角度、再拼上”、R85；ARC-R228 粘表面、R412 45 度一档、5 度微调）。
// 界面只告诉这里“手在哪、拿的是哪一件、转成什么角度”；离手最近的零件表面就是它会粘上去的那个面。粘成什么样照旧是 Attached、OnGround（不另写一套）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class VehicleEditor
    {
        /// <summary>手离一个面多近，就预览粘在那个面上（占位）。</summary>
        public const float HoldSnap = 1.5f;
        /// <summary>拿着移动组件时，朝上、朝下的面多算多远（侧面优先，占位）。</summary>
        public const float MoverUpPenalty = 0.6f;

        /// <summary>转一下：axis 0 偏航（绕竖直轴）、1 俯仰、2 滚转；fine 时转 FineStep（5 度），否则 RotateStep（45 度）；back 时反着转。摆好的零件（Rotate）和手上拿着的那一件都用它。</summary>
        public static void Turn(ref float yaw, ref float pitch, ref float roll, int axis, bool fine, bool back)
        {
            float step = (fine ? FineStep : RotateStep) * (back ? -1f : 1f);
            if (axis == 0) yaw = Angles.WrapDeg(yaw + step); else if (axis == 1) pitch = Angles.WrapDeg(pitch + step); else roll = Angles.WrapDeg(roll + step);
        }

        /// <summary>
        /// 离 point 最近的零件表面（六个面都算，按零件转过之后的轴）：返回哪一件，normal 是那个面朝外的方向，hit 是面上离 point 最近的那一点，dist 是距离。没有零件返回 -1。
        /// 一样近时取编号小的（两端算出来一样）。
        /// </summary>
        public int NearestFace(Vec3 point, out Vec3 normal, out Vec3 hit, out float dist) { return NearestFace(point, 0f, out normal, out hit, out dist); }

        /// <summary>
        /// 同上；朝上、朝下的面多算 upPenalty 米远：拿着移动组件（轮子、腿、履带、浮空器）时侧面优先——手在车身边角、略高一点时，
        /// 离手最近的常常是顶面，轮子就粘到车顶上、不贴地、不托重（Unity 查看 r573：平板车装了三个轮子载重还是一个轮子的）。
        /// upPenalty 大于 0 时，手伸进了一件零件里面：这一件的顶面、底面都不算，只粘它的侧面——手默认 0.3 米高，常常落在平板里面，
        /// 离得最近的是底面，轮子粘到平板底下正中，看不见、却拼得上，还比别的轮子低、把它们顶离了地（Unity 查看 r574）。
        /// </summary>
        public int NearestFace(Vec3 point, float upPenalty, out Vec3 normal, out Vec3 hit, out float dist)
        {
            normal = new Vec3(0f, 1f, 0f); hit = point; dist = float.MaxValue; int best = -1; float bestScore = float.MaxValue;
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = Parts[i];
                var s = Solid.Turned(p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll);
                Vec3[] axes = { s.AxisX, s.AxisY, s.AxisZ }; float[] half = { p.Half.X, p.Half.Y, p.Half.Z };
                Vec3 rel = point - p.Pos;
                float[] at = { Dot(rel, axes[0]), Dot(rel, axes[1]), Dot(rel, axes[2]) };
                bool inside = upPenalty > 0f && Math.Abs(at[0]) <= half[0] && Math.Abs(at[1]) <= half[1] && Math.Abs(at[2]) <= half[2];
                for (int a = 0; a < 3; a++)
                    for (int sign = -1; sign <= 1; sign += 2)
                    {
                        // 这个面上离 point 最近的一点：沿面的两根轴夹在半边长里，沿法线就在面上
                        Vec3 q = p.Pos;
                        for (int b = 0; b < 3; b++) q = q + axes[b] * (b == a ? sign * half[a] : Math.Max(-half[b], Math.Min(half[b], at[b])));
                        Vec3 d = point - q; float dd = (float)Math.Sqrt(Dot(d, d));
                        Vec3 n = axes[a] * sign;
                        bool flat = Math.Abs(n.Y) > 0.5f;
                        if (inside && flat) continue;
                        float score = dd + (flat ? upPenalty : 0f);
                        if (score < bestScore - 1e-5f) { bestScore = score; dist = dd; best = i; normal = n; hit = q; }
                    }
            }
            return best;
        }

        /// <summary>
        /// 手上拿着第 piece 件、转成 (yaw, pitch, roll)、手在 hand（编辑器坐标）：这一件放下去会是什么样（pose），粘在第几件上（target；放在地上是 -1）。
        /// 载具还一件都没有：第一件放在地上正中（原点）。手离最近的面 HoldSnap 米以内：粘在那个面上（Attached）。都不是：返回 false，pose 是悬在手上的样子（拼不上）。
        /// </summary>
        public bool HeldPose(int piece, Vec3 hand, float yaw, float pitch, float roll, out BlueprintPart pose, out int target)
        {
            target = -1;
            if (Parts.Count == 0) { pose = OnGround(piece, 0f, 0f, yaw, pitch, roll); return true; }
            Vec3 normal, hit; float dist;
            int t = NearestFace(hand, Pieces[piece].Class == PartClass.Vehicle && VehicleSpec.IsMover(Pieces[piece].Kind) ? MoverUpPenalty : 0f, out normal, out hit, out dist);
            if (t >= 0 && dist <= HoldSnap) { target = t; pose = Attached(piece, t, normal, hit, yaw, pitch, roll); return true; }
            pose = Make(piece, hand, yaw, pitch, roll);
            return false;
        }
    }
}
