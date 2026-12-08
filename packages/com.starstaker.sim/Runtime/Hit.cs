// 命中几何的唯一实现（PVE-30）：瞄准线、近战扇形、弹道线段、追踪弹道各一份。
// 服务器判定（Simulation）与客户端预测（ClientCore）调的是同一组函数，各自只负责列举候选目标：
// 服务器用“出手者当时看到的位置”（位置历史），客户端用画面上的位置。这里不认识实体，只吃位置、高度、半径。
// 用到的数值全部来自规则集。
using System;

namespace StarStaker.Sim
{
    public static class HitGeometry
    {
        /// <summary>
        /// 瞄准线对一个候选目标。a、ay：出手点与高度；dir：水平瞄准方向；cosPitch、sinPitch：俯仰。p、py：目标身体中心。
        /// autoPitch（MOBA 视角）：只按水平方向判断瞄没瞄中，俯仰由服务器朝目标取；否则按三维射线判断。射程按三维距离算（ARN-09）。
        /// 返回是否瞄中；off 是瞄准线到目标的距离占容许范围的比例（越小瞄得越准），调用方在瞄中的候选里取最小的。
        /// </summary>
        public static bool Aim(MatchRuleSet rules, ArenaShape shape, Vec2 a, float ay, Vec2 dir, float cosPitch, float sinPitch, bool autoPitch,
                               float range, Vec2 p, float py, float radius, out float off)
        {
            off = float.MaxValue;
            // 目标相对出手者的位置，按出手者所在处的“上”来分水平与纵向（壳体里两人的“上”方向不同）
            Vec2 h; float hy;
            shape.Local(a, ay, p, py, out h, out hy);
            float t;
            if (autoPitch)
            {
                t = Vec2.Dot(h, dir);
                if (t < -rules.AutoAimBehindSlack) return false; // 正上方或正下方的目标水平距离接近 0，留一点余量
                if (t < 0f) t = 0f;
                float d3 = (float)Math.Sqrt(h.LenSq + hy * hy);
                if (d3 > range) return false;
                off = (float)Math.Sqrt(Vec2.DistSq(dir * t, h)) / rules.ElasticTolerance(radius, t);
            }
            else
            {
                t = (h.X * dir.X + h.Z * dir.Z) * cosPitch + hy * sinPitch;
                if (t < 0f || t > range) return false;
                float ex = dir.X * cosPitch * t - h.X, ez = dir.Z * cosPitch * t - h.Z, ey = sinPitch * t - hy;
                off = (float)Math.Sqrt(ex * ex + ez * ez + ey * ey) / rules.ElasticTolerance(radius, t);
            }
            return !(off > 1f);
        }

        /// <summary>
        /// 近战对一个候选目标：纵向够得着、在射程内、在正面扇形里。from、fromY：出手者脚底（fromY 已含空中突进的纵向位移，ARN-28）；
        /// p、py：目标脚底。d2 是水平距离的平方，调用方在够得着的候选里取最近的。视线由调用方另查。
        /// </summary>
        public static bool Melee(MatchRuleSet rules, ArenaShape shape, Vec2 from, float fromY, Vec2 dir, float range, Vec2 p, float py, float radius, out float d2)
        {
            Vec2 to; float toY;
            shape.Local(from, fromY, p, py, out to, out toY);
            d2 = to.LenSq;
            if (Math.Abs(toY) > rules.MeleeVertical) return false;
            float reach = range + radius;
            return !(d2 > reach * reach || Vec2.Dot(to.Normalized, dir) < rules.MeleeArcCos);
        }

        /// <summary>
        /// 一小段弹道（a 到 b，高度 y）有没有擦到一个目标的身体。p、feetY：目标脚底。t 是擦到的位置在这一段上的比例，调用方取最靠前的。
        /// 纵向范围是脚底到脚底加身高（BodyHeight），上下各放宽 ProjectileHitPad。
        /// 壳体里把这一小段换到目标自己的坐标系里，再按“水平距离加纵向范围”判断。
        /// </summary>
        public static bool Segment(MatchRuleSet rules, ArenaShape shape, Vec2 a, Vec2 b, float y, Vec2 p, float feetY, float radius, out float t)
        {
            t = 0f;
            float r = radius + rules.ProjectileHitPad;
            if (shape.Shell)
            {
                Vec2 la, lb; float lay, lby;
                shape.Local(p, feetY, a, y, out la, out lay);
                shape.Local(p, feetY, b, y, out lb, out lby);
                float lmid = (lay + lby) * 0.5f;
                if (lmid < -rules.ProjectileHitPad || lmid > rules.BodyHeight + rules.ProjectileHitPad) return false;
                Vec2 lab = lb - la; float ll = lab.LenSq;
                t = ll > 1e-8f ? -Vec2.Dot(la, lab) / ll : 0f;
                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                return (la + lab * t).LenSq <= r * r;
            }
            float above = y - feetY; // 弹道相对目标脚底的高度：身体占 0 到 BodyHeight
            if (above < -rules.ProjectileHitPad || above > rules.BodyHeight + rules.ProjectileHitPad) return false;
            Vec2 ab = b - a; float len2 = ab.LenSq;
            t = len2 > 1e-8f ? Vec2.Dot(p - a, ab) / len2 : 0f;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            return Vec2.DistSq(a + ab * t, p) <= r * r;
        }

        /// <summary>
        /// 锁定的弹道朝目标追一步（弹性命中，NET-02）。target、targetY：目标身体中心。离目标不超过“这一步的路程 + arriveWithin”即到达，
        /// 返回 true，位置不动；否则沿直线前进一步并更新速度方向。
        /// </summary>
        public static bool Chase(ArenaShape shape, ref Vec2 pos, ref float y, ref Vec2 vel, ref float velY, Vec2 target, float targetY, float speed, float dt, float arriveWithin)
        {
            Vec2 to; float ty;
            shape.Local(pos, y, target, targetY, out to, out ty);
            float d = (float)Math.Sqrt(to.LenSq + ty * ty);
            if (d <= speed * dt + arriveWithin) return true;
            float k = speed / d;
            vel = to * k; velY = ty * k;
            Vec2 np; float npy;
            shape.FromLocal(pos, y, to * (k * dt), ty * k * dt, out np, out npy);
            pos = np; y = npy;
            return false;
        }
    }
}
