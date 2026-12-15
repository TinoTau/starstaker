// 走一步时身边的东西：障碍、场上物件的形状、力场（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>一个会影响玩家移动的副武器实体，只带移动要用到的那几项（服务器取自 FieldObject，客户端取自快照里的 ObjectView）。</summary>
    public struct Obstacle
    {
        public SecondaryKind Kind; public ObjFlags Flags; public int Faction;
        public int Room;        // 在哪个房间：只挡同一个房间里的人
        public Vec2 Pos; public float Facing, Width, Arc;
        public float Body;      // 实体半径（巨大化的三角雷）；0 为没有
        public float Gravity;   // 引力范围（三角雷 B2）；0 为没有
        public float Y;         // 它立在多高的地面上
        public float Lift;      // 打得中的实体（能量站、真眼）：身体中心离它立的地面多高
        public Vec2 Move; public float Rise;   // 首领身上的方块：这一个 tick 它横着挪了多少、顶面升了多少（站在上面的被带着走，ARC-R514）；别的是 0
        public int Owner1;      // 首领身上的方块：是哪个实体的（实体号加 1；0 为不是谁的）——它自己不被自己的方块挡
        public float Top;       // 顶面的高度；0 为没有顶面（无限高，外面的对战场地一直是这样）。有顶面的：脚底高过它就不挡，还能站在上面（ARC-R104）
    }

    /// <summary>
    /// 挡不挡、穿没穿过：模拟里对机器人与怪物（Simulation.SolidBlocksMove）、对攻击（ObjectStops），和这里对玩家，用的是同一组判断。
    /// </summary>
    public static class ObjectShape
    {
        /// <summary>flags、objFaction 的实体挡不挡 faction 一方：敌方一律挡；物理掩体连友方也挡，除非它对友方放行（GDD-03-R018.1、R018.2）。</summary>
        /// <summary>立在 y 高度、实体半径为 body 的物理掩体的顶面在多高；没有顶面返回 0。服务器与客户端预测用同一条。</summary>
        public static float TopOf(MatchRuleSet rules, float y, float body)
        {
            float h = rules.Growth.SetNumbers.CoverTopHeight;
            return h > 0f && body > 0f ? y + h : 0f;
        }

        /// <summary>同上，按实体的种类：屏障的顶面是它立的地面加上屏障的高度（Barrier.Height；0 为没有顶面）；别的按实体半径（物理掩体）。</summary>
        public static float TopOf(MatchRuleSet rules, SecondaryKind kind, float y, float body)
        {
            if (kind == SecondaryKind.Barrier) { float h = rules.Growth.Barrier.Height; return h > 0f ? y + h : 0f; }
            return TopOf(rules, y, body);
        }

        /// <summary>
        /// 从高度 ya 到 yb 的一击，在高度上碰不碰得到立在 y、顶面在 top 的实体（ARC-R116，用户 2026-12-12 15:43：屏障和掩体不该是无限高）：
        /// 整段都在顶面之上、或者整段都在它脚下，就碰不到。top 为 0（没有顶面）或者不知道高度（NaN）时一律算碰得到。
        /// </summary>
        public static bool HeightReaches(float y, float top, float ya, float yb)
        {
            if (top <= 0f || float.IsNaN(ya) || float.IsNaN(yb)) return true;
            return Math.Max(ya, yb) >= y && Math.Min(ya, yb) <= top;
        }

        /// <summary>线段 a→b（带两端的高度）到球心 c、高度 yc 的最近距离在不在半径 r 之内。</summary>
        public static bool SegSphere(Vec2 a, float ya, Vec2 b, float yb, Vec2 c, float yc, float r)
        {
            float dx = b.X - a.X, dy = yb - ya, dz = b.Z - a.Z;
            float len2 = dx * dx + dy * dy + dz * dz;
            float t = len2 > 1e-9f ? ((c.X - a.X) * dx + (yc - ya) * dy + (c.Z - a.Z) * dz) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            float px = a.X + dx * t - c.X, py = ya + dy * t - yc, pz = a.Z + dz * t - c.Z;
            return px * px + py * py + pz * pz <= r * r;
        }

        public static bool Stops(MatchRuleSet rules, int faction, int objFaction, ObjFlags flags)
        {
            if (rules.IsHostile(faction, objFaction)) return true;
            return (flags & ObjFlags.Solid) != 0 && (flags & ObjFlags.FriendPass) == 0;
        }

        /// <summary>线段 a→b 有没有穿过实体的形状：屏障是它的折线；有实体半径的是一个圆；别的没有形状。</summary>
        public static bool Crosses(MatchRuleSet rules, SecondaryKind kind, Vec2 pos, float facing, float width, float arc, float body, Vec2 a, Vec2 b)
        {
            if (kind == SecondaryKind.Barrier) return BarrierShape.Crossed(pos, facing, width, arc, rules.Growth.Barrier, a, b);
            return body > 0f && SegCircle(a, b, pos, body);
        }

        public static bool SegCircle(Vec2 a, Vec2 b, Vec2 c, float r)
        {
            Vec2 d = b - a;
            float len2 = d.LenSq, t = len2 > 1e-9f ? ((c.X - a.X) * d.X + (c.Z - a.Z) * d.Z) / len2 : 0f;
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Vec2.DistSq(a + d * t, c) <= r * r;
        }
    }

    /// <summary>这一刻场上会影响玩家移动的实体。</summary>
    /// <remarks>一局里所有房间的实体放在同一张表里，每一项记着自己的房间；每个查询都带着“在哪个房间问”，只看那个房间里的（ARC-R155：不同房间的东西互相不算）。</remarks>
    public sealed class MotorField
    {
        public Obstacle[] Items = new Obstacle[32];
        public int Count;

        public void Clear() { Count = 0; Bodies = 0; }

        /// <summary>
        /// faction 一方从 a 到 b 的一击会不会被场上的实体挡下（屏障的折线、物理掩体的圆）。只问不记：不扣实体的护盾。
        /// 服务器判定陷阱的伤害、客户端画射击装置的弹丸，用的是这同一条。
        /// </summary>
        public bool StopsAttack(MatchRuleSet rules, int room, int faction, Vec2 a, Vec2 b) { return StopsAttack(rules, room, faction, a, float.NaN, b, float.NaN); }

        /// <summary>
        /// 同上，带这一击两端的高度：打得中的敌方实体（能量站；真眼是隐形的，不算）是空间里的一个球，这一击穿过它也算被它挡下（打在它身上）。
        /// 高度是 NaN 时不看这一类。
        /// </summary>
        public bool StopsAttack(MatchRuleSet rules, int room, int faction, Vec2 a, float ya, Vec2 b, float yb)
        {
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != room || (Items[k].Flags & ObjFlags.BodyOnly) != 0) continue;
                if (!float.IsNaN(ya) && (Items[k].Flags & ObjFlags.Hittable) != 0 && (Items[k].Flags & ObjFlags.Hidden) == 0 && Items[k].Kind != SecondaryKind.Barrier
                    && rules.IsHostile(faction, Items[k].Faction) && ObjectShape.SegSphere(a, ya, b, yb, Items[k].Pos, Items[k].Y + Items[k].Lift, rules.Growth.ObjectBodyRadius)) return true;
                if (ObjectShape.Crosses(rules, Items[k].Kind, Items[k].Pos, Items[k].Facing, Items[k].Width, Items[k].Arc, Items[k].Body, a, b)
                    && ObjectShape.HeightReaches(Items[k].Y, Items[k].Top, ya, yb)
                    && ObjectShape.Stops(rules, faction, Items[k].Faction, Items[k].Flags)) return true;
            }
            return false;
        }

        /// <summary>
        /// 脚底在 y 高度、站在 pos 的人，脚下有没有物理掩体的顶面可以站（ARC-R104，用户 2026-12-12 13:01：“三角类掩体能够作为高台使用”）：
        /// 有就返回最高的那个顶面，没有返回负无穷。只有有顶面（Top 大于 0）、有实体半径的掩体算；谁放的都能站。
        /// </summary>
        public float TopUnder(int room, Vec2 pos, float y)
        {
            float best = float.NegativeInfinity;
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != room || Items[k].Top <= 0f || Items[k].Body <= 0f || (Items[k].Flags & ObjFlags.Solid) == 0) continue;
                if (y < Items[k].Top - Terrain.StepEps || Vec2.DistSq(pos, Items[k].Pos) >= Items[k].Body * Items[k].Body) continue;
                if (Items[k].Top > best) best = Items[k].Top;
            }
            return best;
        }
        /// <summary>
        /// 巨大化首领身上的方块挡人、能站上去（ARC-R497、R502 至 R505、R513 至 R515）：把它此刻的每个命中体积当成一根柱子——半径是那个球的半径，
        /// 底在球底、顶在球顶（按方块自己的高度算：够不着底的从它底下走得过去，ARC-R515）。走不进去、脚底高过顶面就能站在上面。
        /// last 是上一个 tick 各柱子在哪（x、顶面、z；没有就不算挪动）：这一个 tick 挪了多少记在柱子上，站在上面的被带着走（Carry）。
        /// 服务器按模拟里的姿势加；客户端按快照里的姿势加（不带 last：预测里不带着走，人的位置由服务器的结果带着）。
        /// </summary>
        public void AddBody(PartVolume[] vols, Vec2 pos, float feetY, float facing, int room, int faction, int owner = -1, Vec3[] last = null, bool lastValid = false)
        {
            if (vols == null) return;
            for (int k = 0; k < vols.Length; k++)
            {
                Vec2 c; float cy;
                HitGeometry.VolumeCentre(in vols[k], pos, feetY, facing, out c, out cy);
                var o = new Obstacle { Kind = SecondaryKind.Mine, Flags = ObjFlags.Solid | ObjFlags.Indestructible | ObjFlags.BodyOnly, Faction = faction, Room = room, Pos = c, Body = vols[k].Radius, Y = cy - vols[k].Radius, Top = cy + vols[k].Radius, Owner1 = owner + 1 };
                if (last != null)
                {
                    if (lastValid) { o.Move = new Vec2(c.X - last[k].X, c.Z - last[k].Z); o.Rise = o.Top - last[k].Y; }
                    last[k] = new Vec3(c.X, o.Top, c.Z);
                }
                Add(o); Bodies++;
            }
        }

        public int Bodies;   // 里面有几根首领身上的柱子

        /// <summary>首领身上的一根柱子挡不挡这一步（from 到 to；脚底在 y、身高 height）：在它顶上的、整个人在它底下的不挡；本来就在里面的让他走出去。玩家、小怪、机器人同一条（ARC-R513）。</summary>
        static bool BodyStops(in Obstacle o, Vec2 from, Vec2 to, float y, float height)
        {
            if (y >= o.Top - Terrain.StepEps || y + height <= o.Y) return false;
            float r2 = o.Body * o.Body;
            return Vec2.DistSq(to, o.Pos) < r2 && Vec2.DistSq(from, o.Pos) >= r2;
        }

        /// <summary>
        /// 在首领的方块底下往上跳会撞头（ARC-R520）：脚底在 y、身高 height 的人，头顶上最低的那块方块的底让他的脚底最高到哪；头顶上没有方块是正无穷。
        /// 已经和方块叠在一起的（它压下来了）不算，让他走出去。和地形的顶棚是同一种算法（Terrain.Headroom），在 PlayerMotor 里取两者里低的。
        /// </summary>
        public float Headroom(int room, Vec2 pos, float y, float height)
        {
            float best = float.PositiveInfinity;
            for (int k = 0; k < Count; k++)
            {
                if ((Items[k].Flags & ObjFlags.BodyOnly) == 0 || Items[k].Room != room || Items[k].Y < y + height - Terrain.StepEps) continue;
                if (Vec2.DistSq(pos, Items[k].Pos) < Items[k].Body * Items[k].Body && Items[k].Y - height < best) best = Items[k].Y - height;
            }
            return best;
        }

        /// <summary>小怪、机器人这一步有没有撞上首领身上的方块（self 是它自己的实体号：首领不被自己的方块挡）。</summary>
        public bool BodyStopsUnit(int room, Vec2 from, Vec2 to, float y, float height, int self)
        {
            for (int k = 0; k < Count; k++)
                if ((Items[k].Flags & ObjFlags.BodyOnly) != 0 && Items[k].Room == room && Items[k].Owner1 != self + 1 && BodyStops(in Items[k], from, to, y, height)) return true;
            return false;
        }

        /// <summary>
        /// 站在首领的方块上被带着走（ARC-R514、R519）：上一个 tick 结束时脚底正落在某根柱子的顶面上（按它上一个 tick 的位置看），就跟着它这一个 tick 的挪动一起动；
        /// 它这一下动得比 grip（每 tick 多少米）快，人带不住，留在原地——脚下没了就掉下来（ARC-R517：晃得快就带不住）。带过去的地方被地形挡着就不带。
        /// 返回被抬高了多少。玩家、代打队友、机器人、小怪同一条。
        /// </summary>
        public float Carry(int room, ref Vec2 pos, ref float y, float radius, Terrain terrain, float grip, int self = -1)
        {
            if (Bodies == 0) return 0f;
            int best = -1; float bestTop = float.NegativeInfinity;
            for (int k = 0; k < Count; k++)
            {
                if ((Items[k].Flags & ObjFlags.BodyOnly) == 0 || Items[k].Room != room || Items[k].Owner1 == self + 1) continue;
                float top = Items[k].Top - Items[k].Rise;
                if (Math.Abs(y - top) > 2f * Terrain.StepEps || Vec2.DistSq(pos, Items[k].Pos - Items[k].Move) >= Items[k].Body * Items[k].Body || top <= bestTop) continue;
                best = k; bestTop = top;
            }
            if (best < 0) return 0f;
            Vec2 mv = Items[best].Move; float up = Items[best].Rise;
            if (mv.LenSq + up * up > grip * grip) return 0f;
            Vec2 to = pos + mv;
            if (terrain.MoveBlocked(room, pos.X, pos.Z, to.X, to.Z, radius, y + up)) return 0f;
            pos = to; y += up;
            return up;
        }

        public void Add(in Obstacle o)
        {
            if ((o.Flags & (ObjFlags.Solid | ObjFlags.Hittable)) == 0 && o.Gravity <= 0f && o.Kind != SecondaryKind.Barrier) return; // 既不挡路、不拉人，也不挡攻击（屏障）、打不中的不用记
            if (Count == Items.Length) Array.Resize(ref Items, Items.Length * 2);
            Items[Count++] = o;
        }

        /// <summary>
        /// 这一步走完之后：先受引力（敌方的引力雷把人往它那边拉一点，GDD-03-R006.2“包括玩家”），再看有没有撞上物理掩体——
        /// 穿过了它的形状或走进了它的身体，就退回这一步开始的位置（与机器人、怪物同一条规则；掩体不推人，GDD-03-R018.3）。
        /// </summary>
        public void Apply(ref MotorState s, Vec2 from, Terrain terrain, MatchRuleSet rules, UnitDef def, int faction)
        {
            float dt = 1f / rules.TickHz;
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != s.Room || Items[k].Gravity <= 0f || !rules.IsHostile(faction, Items[k].Faction) || s.InvulnLeft > 0) continue;
                Vec2 d = Items[k].Pos - s.Pos;
                float d2 = d.LenSq;
                if (d2 > Items[k].Gravity * Items[k].Gravity || d2 < 0.25f) continue;
                Vec2 to = s.Pos + d * (rules.Growth.SetNumbers.GravityPull * dt / (float)Math.Sqrt(d2));
                if (!terrain.MoveBlocked(s.Room, s.Pos.X, s.Pos.Z, to.X, to.Z, def.Radius, s.Y)) s.Pos = to;
            }
            for (int k = 0; k < Count; k++)
            {
                if (Items[k].Room != s.Room || (Items[k].Flags & ObjFlags.Solid) == 0 || !ObjectShape.Stops(rules, faction, Items[k].Faction, Items[k].Flags)) continue;
                if ((Items[k].Flags & ObjFlags.BodyOnly) != 0)
                {
                    if (!BodyStops(in Items[k], from, s.Pos, s.Y, rules.HeightOf(def))) continue;
                    s.Pos = from; s.Vel = new Vec2(0f, 0f);
                    return;
                }
                if (Items[k].Top > 0f && s.Y >= Items[k].Top - Terrain.StepEps) continue; // 有顶面的掩体：人在它上面，不挡
                bool inside = Items[k].Body > 0f && Vec2.DistSq(s.Pos, Items[k].Pos) < Items[k].Body * Items[k].Body;
                bool wasInside = Items[k].Body > 0f && Vec2.DistSq(from, Items[k].Pos) < Items[k].Body * Items[k].Body;
                if (wasInside) continue; // 掩体放出来的时候人已经在里面（或它跟着主人挪了过来）：让他走出去，不把他钉在原地
                if (inside || ObjectShape.Crosses(rules, Items[k].Kind, Items[k].Pos, Items[k].Facing, Items[k].Width, Items[k].Arc, Items[k].Body, from, s.Pos))
                {
                    s.Pos = from; s.Vel = new Vec2(0f, 0f);
                    return;
                }
            }
        }
    }
}
