// 命中几何的唯一实现（PVE-30）：瞄准线、近战扇形、弹道线段、追踪弹道各一份。
// 服务器判定（Simulation）与客户端预测（ClientCore）调的是同一组函数，各自只负责列举候选目标：
// 服务器用“出手者当时看到的位置”（位置历史），客户端用画面上的位置。这里不认识实体，只吃位置、高度、半径。
// 用到的数值全部来自规则集。
using System;

namespace StarStaker.Sim
{
    // size：这个单位此刻的体型倍数（被肉鸽范围 6 级缩小时小于 1；Simulation.SizeOf）。只作用在没有部位的单位的身体半径上；有部位的（首领）按部位自己的尺寸，不缩。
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
            return Aim(rules, shape, a, ay, dir, cosPitch, sinPitch, autoPitch, range, p, py, radius, 1f, out off);
        }

        /// <summary>同上；tolMul 把容许范围放大这么多倍（远程武器“追踪”维度的自动瞄准，GDD-04-R002.1）。1 为不放大。</summary>
        public static bool Aim(MatchRuleSet rules, ArenaShape shape, Vec2 a, float ay, Vec2 dir, float cosPitch, float sinPitch, bool autoPitch,
                               float range, Vec2 p, float py, float radius, float tolMul, out float off)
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
                off = (float)Math.Sqrt(Vec2.DistSq(dir * t, h)) / (rules.ElasticTolerance(radius, t) * tolMul);
            }
            else
            {
                t = (h.X * dir.X + h.Z * dir.Z) * cosPitch + hy * sinPitch;
                if (t < 0f || t > range) return false;
                float ex = dir.X * cosPitch * t - h.X, ez = dir.Z * cosPitch * t - h.Z, ey = sinPitch * t - hy;
                off = (float)Math.Sqrt(ex * ex + ez * ez + ey * ey) / (rules.ElasticTolerance(radius, t) * tolMul);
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
            return Segment(rules, shape, a, b, y, p, feetY, radius, rules.BodyHeight, out t);
        }

        /// <summary>同上，纵向范围的高度由调用方给（身体是 BodyHeight；部位是它那个球的直径）。</summary>
        public static bool Segment(MatchRuleSet rules, ArenaShape shape, Vec2 a, Vec2 b, float y, Vec2 p, float feetY, float radius, float height, out float t)
        {
            t = 0f;
            float r = radius + rules.ProjectileHitPad;
            if (shape.Shell)
            {
                Vec2 la, lb; float lay, lby;
                shape.Local(p, feetY, a, y, out la, out lay);
                shape.Local(p, feetY, b, y, out lb, out lby);
                float lmid = (lay + lby) * 0.5f;
                if (lmid < -rules.ProjectileHitPad || lmid > height + rules.ProjectileHitPad) return false;
                Vec2 lab = lb - la; float ll = lab.LenSq;
                t = ll > 1e-8f ? -Vec2.Dot(la, lab) / ll : 0f;
                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                return (la + lab * t).LenSq <= r * r;
            }
            float above = y - feetY; // 弹道相对目标脚底的高度：身体占 0 到 BodyHeight
            if (above < -rules.ProjectileHitPad || above > height + rules.ProjectileHitPad) return false;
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

        // ------------------------------------------------------------------ 对一个单位判定：有部位的按部位的体积，没有的按身体（PVE-24）
        // 下面三个函数把上面的瞄准线、近战、弹道线段各包一层：单位没有部位时（vols 为 null）就是原来对身体的那一次判定（part 返回 -1）；
        // 有部位时对它此刻的每个体积（一个球，PartVolume）各判一次，返回打中的那个部位。服务器与客户端预测都从这里进。
        // 体积由单位的方块体按此刻的姿势摆出来（BossBody.Place：首领出招时手、脚、尾巴都在动，ARC-R452），在单位自己的坐标里；这里按单位的位置与朝向放进场地。
        // 带部位的单位目前只出现在平面场地（产区）上。

        /// <summary>一个体积的球心在场地里的位置。pos、feetY、facing：单位的位置、脚底高度、朝向。</summary>
        public static void VolumeCentre(in PartVolume v, Vec2 pos, float feetY, float facing, out Vec2 c, out float cy)
        {
            float cos = (float)Math.Cos(facing), sin = (float)Math.Sin(facing);
            c = new Vec2(pos.X + cos * v.Forward - sin * v.Side, pos.Z + sin * v.Forward + cos * v.Side);
            cy = feetY + v.Up;
        }

        /// <summary>部位 part 的“那一处”（掉素材、自动瞄准、锁定的弹道追的地方）：它的主方块的第一个球（BossBody.MainBlock）。</summary>
        public static void PartCentre(BossBody body, PartVolume[] vols, int part, Vec2 pos, float feetY, float facing, out Vec2 c, out float cy, out float radius)
        {
            int first, end; body.VolumesOfBlock(body.MainBlock[part], out first, out end);
            VolumeCentre(in vols[first], pos, feetY, facing, out c, out cy);
            radius = vols[first].Radius;
        }

        /// <summary>部位已经没有可打的进度了：断裂了，或者破坏了而它不会断裂。自动取俯仰的瞄准优先选还有进度的部位。</summary>
        public static bool PartFinished(PartDef def, in PartState st) { return st.Stage == PartState.Severed || (st.Stage == PartState.Broken && def.SeverFraction <= 0f); }

        /// <summary>
        /// 瞄准线对一个单位。state 是它各部位的状态（客户端没有时传 null：都当作完好）。aimY 返回瞄中的那一点的高度（身体中心或体积的球心）。
        /// 同时瞄中几个部位时：先取还有进度的，再取瞄得最准的。
        /// </summary>
        public static bool AimUnit(MatchRuleSet rules, ArenaShape shape, Vec2 a, float ay, Vec2 dir, float cosPitch, float sinPitch, bool autoPitch, float range,
                                   UnitDef def, float size, PartVolume[] vols, PartState[] state, Vec2 pos, float feetY, float facing, out float off, out int part, out Vec2 aimPos, out float aimY)
        {
            return AimUnit(rules, shape, a, ay, dir, cosPitch, sinPitch, autoPitch, range, def, size, vols, state, pos, feetY, facing, 1f, out off, out part, out aimPos, out aimY);
        }

        public static bool AimUnit(MatchRuleSet rules, ArenaShape shape, Vec2 a, float ay, Vec2 dir, float cosPitch, float sinPitch, bool autoPitch, float range,
                                   UnitDef def, float size, PartVolume[] vols, PartState[] state, Vec2 pos, float feetY, float facing, float tolMul, out float off, out int part, out Vec2 aimPos, out float aimY)
        {
            part = -1; aimPos = pos; aimY = feetY + rules.SightHeight;
            if (vols == null) return Aim(rules, shape, a, ay, dir, cosPitch, sinPitch, autoPitch, range, pos, aimY, def.Radius * size, tolMul, out off);
            off = float.MaxValue;
            bool bestFinished = true;
            for (int k = 0; k < vols.Length; k++)
            {
                Vec2 c; float cy, o;
                VolumeCentre(in vols[k], pos, feetY, facing, out c, out cy);
                if (!Aim(rules, shape, a, ay, dir, cosPitch, sinPitch, autoPitch, range, c, cy, vols[k].Radius, tolMul, out o)) continue;
                int pk = vols[k].Part;
                bool finished = state != null && PartFinished(def.Parts[pk], in state[pk]);
                if (part >= 0 && (finished != bestFinished ? finished : o >= off)) continue;
                part = pk; off = o; bestFinished = finished; aimPos = c; aimY = cy;
            }
            return part >= 0;
        }

        /// <summary>近战对一个单位。体积在纵向上按它那个球的范围算够不够得着。d2 是到打中的那一处（身体或球心）的水平距离平方。</summary>
        public static bool MeleeUnit(MatchRuleSet rules, ArenaShape shape, Vec2 from, float fromY, Vec2 dir, float range,
                                     UnitDef def, float size, PartVolume[] vols, Vec2 pos, float feetY, float facing, out float d2, out int part)
        {
            part = -1;
            if (vols == null) return Melee(rules, shape, from, fromY, dir, range, pos, feetY, def.Radius * size, out d2);
            d2 = float.MaxValue;
            for (int k = 0; k < vols.Length; k++)
            {
                Vec2 c; float cy, d, r = vols[k].Radius;
                VolumeCentre(in vols[k], pos, feetY, facing, out c, out cy);
                float nearY = fromY < cy - r ? cy - r : fromY > cy + r ? cy + r : fromY; // 球在纵向上离出手者最近的那个高度
                if (!Melee(rules, shape, from, fromY, dir, range, c, nearY, r, out d) || d >= d2) continue;
                d2 = d; part = vols[k].Part;
            }
            return part >= 0;
        }

        /// <summary>一小段弹道对一个单位。t 是最先擦到的位置。</summary>
        public static bool SegmentUnit(MatchRuleSet rules, ArenaShape shape, Vec2 a, Vec2 b, float y, UnitDef def, float size, PartVolume[] vols, Vec2 pos, float feetY, float facing, out float t, out int part)
        {
            part = -1;
            if (vols == null) return Segment(rules, shape, a, b, y, pos, feetY, def.Radius * size, rules.HeightOf(def), out t);   // 纵向范围按这个单位自己的身高（ARC-R481）
            t = float.MaxValue;
            for (int k = 0; k < vols.Length; k++)
            {
                Vec2 c; float cy, tt, r = vols[k].Radius;
                VolumeCentre(in vols[k], pos, feetY, facing, out c, out cy);
                if (!Segment(rules, shape, a, b, y, c, cy - r, r, 2f * r, out tt) || tt >= t) continue;
                t = tt; part = vols[k].Part;
            }
            return part >= 0;
        }

        /// <summary>
        /// 范围攻击（爆炸、横扫）与机器人、怪物的近战记到哪个部位：离攻击点 (p, py) 最近的体积，球面离它不超过 slack；都更远返回 -1（只扣总血量）。
        /// </summary>
        public static int NearestPart(PartVolume[] vols, Vec2 pos, float feetY, float facing, Vec2 p, float py, float slack)
        {
            int best = -1; float bestD = slack;
            for (int k = 0; k < vols.Length; k++)
            {
                Vec2 c; float cy;
                VolumeCentre(in vols[k], pos, feetY, facing, out c, out cy);
                float dy = cy - py, d = (float)Math.Sqrt(Vec2.DistSq(c, p) + dy * dy) - vols[k].Radius;
                if (d <= bestD) { bestD = d; best = vols[k].Part; }
            }
            return best;
        }
    }
}
