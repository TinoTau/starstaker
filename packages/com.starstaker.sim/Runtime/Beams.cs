// 能源光束（ARC-R74，用户 2026-12-12 09:13：“反射板是镜子，有独立的能源光束，不是玩家的子弹或者光束”）。
// 光束怎么走只由“地形此刻的样子 + 每件机关的状态”决定，所以模拟（判定接收器通不通）与客户端（画光束）调的是同一个函数。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public struct BeamSeg { public Vec3 A, B; }

    /// <summary>
    /// 射击装置的弹丸（ARC-R82）。弹丸在哪只由“此刻是第几个 tick、地形此刻的样子”决定：模拟（判定打没打中人）与客户端（画弹丸）调的是同一个函数，快照里不用带弹丸。
    /// </summary>
    /// <summary>隐形的方块体（ARC-R110，用户 2026-12-12 14:49：“增加隐形守卫和平台”）什么时候看得见：己方的眼（反隐形）照到它。客户端画不画它，问的是这一条。</summary>
    public static class HiddenSolids
    {
        /// <summary>在 eye 的一只眼、侦测半径 radius：照不照得到这块方块体（按它的外包范围算最近的一点）。</summary>
        public static bool SeenBy(in Solid s, Vec3 eye, float radius)
        {
            float dx = Math.Max(Math.Max(s.Min.X - eye.X, 0f), eye.X - s.Max.X), dy = Math.Max(Math.Max(s.Min.Y - eye.Y, 0f), eye.Y - s.Max.Y), dz = Math.Max(Math.Max(s.Min.Z - eye.Z, 0f), eye.Z - s.Max.Z);
            return dx * dx + dy * dy + dz * dz <= radius * radius;
        }

        /// <summary>
        /// faction 一方此刻看不见哪几块方块体：隐形的、而且没有被这一方的任何一只眼照到的。unseen 的长度不够就换一个新的。
        /// 眼的位置是它的身体中心（立的高度加上离地的高度），侦测半径就是它对隐形单位的那个半径。
        /// </summary>
        public static bool[] Unseen(InnerCourse course, SolidSet solids, Net.ObjectView[] objects, int count, MatchRuleSet rules, int faction, bool[] unseen)
        {
            int n = course.HiddenSolid.Length;
            if (unseen == null || unseen.Length != n) unseen = new bool[n];
            for (int k = 0; k < n; k++)
            {
                unseen[k] = course.HiddenSolid[k];
                if (!unseen[k] || objects == null) continue;
                for (int o = 0; o < count && unseen[k]; o++)
                    if (objects[o].Kind == SecondaryKind.Eye && !rules.IsHostile(faction, objects[o].Faction)
                        && SeenBy(in solids.Items[k], new Vec3(objects[o].Pos.X, objects[o].Y + objects[o].Lift, objects[o].Pos.Z), objects[o].Radius)) unseen[k] = false;
            }
            return unseen;
        }
    }

    public static class Bolts
    {
        /// <summary>第 k 件射击装置此刻在飞的每一发弹丸的位置，以及它上一个 tick 的位置（prev，判定用）。</summary>
        public static void At(Terrain t, int k, int tick, int tickHz, InnerRules rules, List<Vec3> now, List<Vec3> prev) { At(t, k, tick, tickHz, rules, now, prev, null, null); }

        /// <summary>
        /// 同上，再去掉被场上的实体挡下的弹丸（ARC-R112，用户 2026-12-12 14:49：“陷阱算攻击”）：从装置到弹丸此刻位置的这一段，穿过了挡土著一方攻击的屏障或物理掩体，这一发就没了。
        /// field 为 null 时不看实体。
        /// 横版：每一发都沿装置自己的朝向。箱庭：每一发沿它开火那一刻瞄好的水平方向（Terrain.AimOf，ARC-R138），在装置自己的高度上直着飞。
        /// </summary>
        public static void At(Terrain t, int k, int tick, int tickHz, InnerRules rules, List<Vec3> now, List<Vec3> prev, MotorField field, MatchRuleSet match)
        {
            now.Clear(); if (prev != null) prev.Clear();
            var p = t.Mech[k];
            int period = Math.Max(1, (int)Math.Round(p.PeriodSec * tickHz));
            bool aims = t.Aims(k);
            Vec3 fixedDir = Solid.Turned(p.Pos, new Vec3(0.3f, 0.3f, 0.3f), p.Turn.X, p.Turn.Y, p.Turn.Z).AxisX;
            float step = rules.BoltSpeed / tickHz;
            int newest = tick / period;
            for (int shot = newest; shot >= 0; shot--)
            {
                if (aims && newest - shot >= Terrain.AimSlots) break;   // 只记着最近几发的方向
                Vec3 dir = fixedDir;
                if (aims) { float a = t.AimOf(k)[shot % Terrain.AimSlots]; dir = new Vec3((float)Math.Cos(a), 0f, (float)Math.Sin(a)); }
                float range = rules.BoltMaxLen, tt;
                if (t.Solids != null && t.Solids.Ray(p.Pos, dir, range, out tt) >= 0 && tt < range) range = tt;
                for (int m = 0; m < t.Movers.Length; m++) if (t.Movers[m].Group.Ray(p.Pos, dir, range, out tt) >= 0 && tt < range) range = tt;
                float gone = (tick - shot * period) * step;
                if (gone > range) { if (aims) continue; break; }
                Vec3 at = p.Pos + dir * gone;
                if (field != null && field.Count > 0 && field.StopsAttack(match, t.Rooms.RoomOfPoint(t.Mech[k].Pos), match.WildFaction, new Vec2(p.Pos.X, p.Pos.Z), p.Pos.Y, new Vec2(at.X, at.Z), at.Y)) continue;
                now.Add(at);
                if (prev != null) prev.Add(p.Pos + dir * Math.Max(0f, gone - step));
            }
        }
    }

    public static class Beams
    {
        /// <summary>发射器、镜子此刻的朝向换成一块方块体：发射器沿它的 AxisX 发射；镜子的镜面法线是它的 AxisY。</summary>
        public static Solid Oriented(MechPart p, bool on)
        {
            Vec3 t = on && p.Kind == MechKind.Mirror ? p.TurnOn : p.Turn;
            Vec3 half = p.Kind == MechKind.Mirror ? p.Half : new Vec3(0.3f, 0.3f, 0.3f);
            return Solid.Turned(p.Pos, half, t.X, t.Y, t.Z);
        }

        static bool Sphere(Vec3 from, Vec3 dir, Vec3 c, float r, float maxT, out float t)
        {
            Vec3 m = c - from; float along = Vec3.Dot(m, dir); t = 0f;
            float d2 = Vec3.Dot(m, m) - along * along;
            if (along < 0f || d2 > r * r) return false;
            t = along - (float)Math.Sqrt(r * r - d2);
            if (t < 0f) t = 0f;
            return t <= maxT;
        }

        /// <summary>
        /// 把每一束走一遍。segs：光束的每一段（画面用，可以为 null）；lit[k]：第 k 件（接收器）有没有被照到。
        /// state：每件机关的状态（发射器 1 是开着、镜子 1 是转到了 TurnOn）。
        /// </summary>
        public static void Trace(Terrain t, MechPart[] parts, byte[] state, float maxLen, int maxBounces, List<BeamSeg> segs, bool[] lit)
        {
            for (int k = 0; k < lit.Length; k++) lit[k] = false;
            for (int e = 0; e < parts.Length; e++)
            {
                if (parts[e].Kind != MechKind.Emitter || state[e] == 0) continue;
                Vec3 from = parts[e].Pos, dir = Oriented(parts[e], false).AxisX;
                float left = maxLen; int skip = -1;
                for (int bounce = 0; bounce <= maxBounces && left > 0.01f; bounce++)
                {
                    float best = left, tt; int mirror = -1, receiver = -1;
                    if (t.Solids != null && t.Solids.Ray(from, dir, best, out tt) >= 0 && tt < best) best = tt;
                    for (int m = 0; m < t.Movers.Length; m++) if (t.Movers[m].Group.Ray(from, dir, best, out tt) >= 0 && tt < best) best = tt;
                    for (int k = 0; k < parts.Length; k++)
                    {
                        if (parts[k].Kind == MechKind.Mirror && k != skip && Oriented(parts[k], state[k] != 0).Ray(from, dir, best, out tt) && tt < best) { best = tt; mirror = k; receiver = -1; }
                        else if (parts[k].Kind == MechKind.Receiver && Sphere(from, dir, parts[k].Pos, parts[k].Radius, best, out tt) && tt < best) { best = tt; receiver = k; mirror = -1; }
                    }
                    Vec3 hit = from + dir * best;
                    if (segs != null) segs.Add(new BeamSeg { A = from, B = hit });
                    if (receiver >= 0) { lit[receiver] = true; break; }
                    if (mirror < 0) break;                              // 照在方块体、箱子上，或者照到头了
                    Vec3 n = Oriented(parts[mirror], state[mirror] != 0).AxisY;
                    dir = dir - n * (2f * Vec3.Dot(dir, n));
                    float len = dir.Len; dir = dir * (1f / len);
                    from = hit; left -= best; skip = mirror;
                }
            }
        }
    }
}
