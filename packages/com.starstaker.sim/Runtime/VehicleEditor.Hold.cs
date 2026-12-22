// 举起、旋转、拼上（蓝图试验场的拼装台，STN-R61“照王国之泪：举起一件、旋转调好角度、再拼上”、R85；ARC-R228 粘表面、R412 45 度一档、5 度微调）。
// 界面只告诉这里“手在哪、拿的是哪一件、转成什么角度”；离手最近的零件表面就是它会粘上去的那个面。粘成什么样照旧是 Attached、OnGround（不另写一套）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class VehicleEditor
    {
        /// <summary>手离一个面多近，就预览粘在那个面上（占位）。</summary>
        public const float HoldSnap = 1.5f;
        /// <summary>拼建筑时的这个数（STN-R126.3 第 4 条）：零件大得多。</summary>
        public const float FortHoldSnap = 3f;
        public float SnapReach { get { return Fortress ? FortHoldSnap : HoldSnap; } }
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
        /// skip：这些零件不算（拿着移动组件时不粘在别的轮子、腿上：Unity 查看 r578，拼第二个轮子时先粘到第一个轮子上，要推远好几次才到另一边；建筑见 NoStick）。
        /// </summary>
        public int NearestFace(Vec3 point, float upPenalty, out Vec3 normal, out Vec3 hit, out float dist) { return NearestFace(point, upPenalty, null, out normal, out hit, out dist); }

        public int NearestFace(Vec3 point, float upPenalty, Predicate<BlueprintPart> skip, out Vec3 normal, out Vec3 hit, out float dist)
        {
            normal = new Vec3(0f, 1f, 0f); hit = point; dist = float.MaxValue; int best = -1; float bestScore = float.MaxValue;
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = Parts[i];
                if (skip != null && skip(p)) continue;
                var s = Solid.Of(p);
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
                        if (Fortress && n.Y < -0.5f && q.Y < 0.1f) continue;   // 立在地上的建筑，底面压着地：粘上去就沉到地下了
                        float score = dd + (flat ? upPenalty : 0f);
                        if (score < bestScore - 1e-5f) { bestScore = score; dist = dd; best = i; normal = n; hit = q; }
                    }
            }
            return best;
        }

        /// <summary>
        /// 手上拿着第 piece 件、转成 (yaw, pitch, roll)、手在 hand（编辑器坐标）：这一件放下去会是什么样（pose），粘在第几件上（target；放在地上是 -1）。
        /// 载具还一件都没有：第一件放在地上正中（原点）。手离最近的面 SnapReach 米以内：粘在那个面上（Attached）。
        /// 建筑和别的零件叠在一起了（Buried）也拼不上，这时 pose 是会叠上去的样子。
        /// 建筑的外墙、设施：手边没有面就放在手底下的地上（GroundPiece）。都不是：返回 false，pose 是悬在手上的样子（拼不上）。
        /// </summary>
        public bool HeldPose(int piece, Vec3 hand, float yaw, float pitch, float roll, out BlueprintPart pose, out int target)
        {
            target = -1;
            if (!Fortress && Parts.Count == 0) { pose = OnGround(piece, 0f, 0f, yaw, pitch, roll); return true; }
            Vec3 normal, hit; float dist;
            var c = Pieces[piece];
            bool mover = !Fortress && IsMover(c.Class, c.Kind);
            float up = mover ? MoverUpPenalty : c.Class == PartClass.Door ? float.MaxValue : 0f;   // 移动组件侧面优先；门只粘墙的侧面（它总立在地上，粘在墙顶上会插进墙里）
            int t = NearestFace(hand, up, Fortress ? p => NoStick(c, p) : mover ? (Predicate<BlueprintPart>)(p => IsMover(p.Class, p.Vehicle)) : null, out normal, out hit, out dist);
            if (t >= 0 && dist <= SnapReach) { target = t; pose = Attached(piece, t, normal, hit, yaw, pitch, roll); return !Fortress || !Buried(pose); }
            if (Fortress && GroundPiece(piece)) { pose = OnGround(piece, hand.X, hand.Z, yaw, pitch, roll); return !Buried(pose); }
            pose = Make(piece, hand, yaw, pitch, roll);
            return false;
        }

        /// <summary>
        /// p 是不是和已有的一件叠在一起了：一件的正中在另一件里面（Unity 第二十八次查看：一段墙能整个拼进另一段墙里，看着少了一段）。
        /// 只拦这种：斜着粘的零件边角互相插进去一点是常有的（拼球形外墙，ARC-R407）。
        /// </summary>
        public bool Buried(BlueprintPart p)
        {
            var me = Core(p);
            foreach (var q in Parts) if (me.DistSq(q.Pos) == 0f || Core(q).DistSq(p.Pos) == 0f) return true;
            return false;
        }
        /// <summary>零件往里缩一厘米：贴着面的不算在里面。</summary>
        static Solid Core(BlueprintPart p) { const float skin = 0.01f; return Solid.Turned(p.Pos, new Vec3(p.Half.X - skin, p.Half.Y - skin, p.Half.Z - skin), p.Yaw, p.Pitch, p.Roll); }

        /// <summary>
        /// 刚拼上 p（粘在第 target 件上，-1 是放在地上）以后，再来一件同样的该把手放在哪：接着往同一个方向拼——从它粘着的那一件朝它的方向；
        /// 放在地上的第一件顺着长边。手在它那一头外面半米：下一件正好接在那一头上（一段墙接一段墙）。
        /// </summary>
        public Vec3 NextHand(BlueprintPart p, int target)
        {
            var s = Solid.Of(p);
            Vec3[] axes = { s.AxisX, s.AxisY, s.AxisZ }; float[] half = { p.Half.X, p.Half.Y, p.Half.Z };
            int best = p.Half.Z > p.Half.X ? 2 : 0; float sign = 1f;
            if ((uint)target < (uint)Parts.Count)
            {
                Vec3 away = p.Pos - Parts[target].Pos; float most = 0f;
                for (int a = 0; a < 3; a++) { float d = Dot(away, axes[a]) / half[a]; if (Math.Abs(d) > most) { most = Math.Abs(d); best = a; sign = d < 0f ? -1f : 1f; } }
            }
            return p.Pos + axes[best] * (sign * (half[best] + 0.5f));
        }

        static bool IsMover(PartClass cls, VehicleKind kind) { return cls == PartClass.Vehicle && VehicleSpec.IsMover(kind); }

        /// <summary>拼建筑时 held 这一种不往 p 上粘：武器、门、浮空组件上什么都不粘（机关可以：它带着粘在上面的动）；浮空组件只粘外墙（ARC-R405）。</summary>
        static bool NoStick(VehiclePiece held, BlueprintPart p)
        {
            if (Bake.IsAttachment(p) && !VehicleRig.IsJoint(p.Vehicle)) return true;
            return held.Class == PartClass.Vehicle && held.Kind == VehicleKind.Hover && p.Class != PartClass.Wall;
        }
    }
}
