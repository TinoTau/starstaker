// 关卡编辑器：在拼装台上往星球、壳房间里摆（STN-R151）——按手的高度摞起来、悬空，挨着别的方块对齐（位置和朝向）；挪动、改大小星球和壳时里面的东西跟着走。
// 平地上怎么写，这里就怎么写在“地面坐标的一小片”（GroundPatch）里，不另起算法（ARC-R169、R170）。点画面点到球面、点到弯着的东西也在这里（第 2 步）；手怎么走在 LevelEditor.Hand.cs。摆的时候不按高度、只贴着球面的（Place、Move）在 LevelEditor.Place.cs。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class LevelEditor
    {
        // ---- 朝向 ----

        /// <summary>table 的 at 那一处（球面房间）的一片地面坐标，长边方向水平转了 yaw 度：绕那里的“上”转，哪一处转的都一样多。</summary>
        static GroundPatch Facing(RoomTable table, Spot at, float yaw)
        {
            var g = table.Shape(at.Room).PatchAt(at.Pos);
            return GroundPatch.Make(g.N, g.Turned(yaw), g.R, g.Outer);
        }

        // ---- 按手的高度摆 ----

        const float TurnToLineUp = 22.5f, FineTurnToLineUp = 4.9f;   // 挨着别的方块时，差多少度以内转成和它对齐；按 5 度微调过的只认很小的差（占位）

        /// <summary>
        /// 手（这一件的中心）在球面房间里的 hand 这一处：摆在哪一处、中心离球面多高。离球面不到 SnapDist 就贴着球面，不会陷进去；
        /// turned：手上水平转了多少度（按 5 度微调过没有）。挨着方块、门、水时吸齐，和平地上同一条（MoveItem）：上下和谁都能齐；左右、前后照最合适的那一块，在它那一片地面坐标里量，方块、门、平台、陷阱、机关还转成和它平行（球面上各处的“关卡 X”不平行，不转就留缝）。
        /// </summary>
        Spot OnSphere(EditItem it, RoomTable table, Spot hand, float turned)
        {
            float low = it.Bottom ? it.HalfY : SphereLift(it), high = Math.Max(low, hand.Y);
            if (high < low + SnapDist) high = low;
            if (BoxTurns(it.Kind) && it.Roll % 90f != 0f) return new Spot(hand.Room, hand.Pos, high);   // 歪着的（镜子）不吸
            var shape = table.Shape(hand.Room); V3 ground = shape.World(hand.Pos, 0f);
            var mine = Facing(table, hand, it.Yaw); float[] h = Halves(it, 0f);
            bool turns = IsSolid(it.Kind) || (Heads(it.Kind) && !Faces(it.Kind)), free = Faces(it.Kind);   // free：玩家自己能随意转的；别的转不了，差多少都帮他转平行（STN-R153.3）
            float within = !free ? 45.1f : turned % RotateStep == 0f ? TurnToLineUp : FineTurnToLineUp;
            var near = new List<Neighbour>(); float up = 0f, bestUp = SnapDist;
            foreach (var o in Items)
            {
                if (o == it || (it.Id != 0 && o.Id == it.Id) || !(IsSolid(o.Kind) || o.Water) || o.Roll % 90f != 0f) continue;
                var at = table.ToRoom(BodyCentre(o, table)); if (at.Room != hand.Room) continue;
                var n = new Neighbour { Patch = Facing(table, at, o.Yaw), Half = Halves(o, 0f), Y = at.Y }; float skip;
                n.Patch.ToFlat(ground, out n.X, out skip, out n.Z);
                var there = n.Patch.Moved(n.X, n.Z);   // 它那一片挪到手这里：两件差多少度
                double off = Math.Atan2(-V3.Dot(mine.E1, there.E2), V3.Dot(mine.E1, there.E1)) * 180 / Math.PI;
                n.Quarter = (int)Math.Round(off / 90);
                if (Math.Abs(off - 90 * n.Quarter) > within) continue;
                n.Mine = n.Quarter % 2 != 0 ? new[] { h[2], h[1], h[0] } : h;
                if (Math.Abs(n.X) > n.Mine[0] + n.Half[0] + SnapDist || Math.Abs(n.Z) > n.Mine[2] + n.Half[2] + SnapDist) continue;
                near.Add(n);
                float e = Edge(high, h[1], n.Y, n.Half[1], ref bestUp); if (e != 0f && high + e >= low - 1e-3f) up = e;
            }
            high += up;
            Neighbour to = null; int most = 0; float least = float.MaxValue, dx = 0f, dz = 0f;
            foreach (var n in near)
            {
                if (Math.Abs(high - n.Y) > h[1] + n.Half[1] + SnapDist) continue;
                float bx = SnapDist, bz = SnapDist, x = Edge(n.X, n.Mine[0], 0f, n.Half[0], ref bx), z = Edge(n.Z, n.Mine[2], 0f, n.Half[2], ref bz);
                int count = (bx < SnapDist ? 1 : 0) + (bz < SnapDist ? 1 : 0); float sum = bx + bz;
                if (count < most || count == 0 || (count == most && sum >= least)) continue;
                to = n; most = count; least = sum; dx = x; dz = z;
            }
            if (to == null)
            {
                // 边没有对上的，但正压在哪一块上面（或者里面）：位置不动，转成和它平行
                if (turns && !free) foreach (var n in near) if (to == null && Math.Abs(n.X) <= n.Half[0] && Math.Abs(n.Z) <= n.Half[2] && Math.Abs(high - n.Y) <= h[1] + n.Half[1] + SnapDist) to = n;
                if (to != null) it.Yaw = (float)Math.Round(YawIn(shape.PatchAt(hand.Pos), to.Patch.Moved(to.X, to.Z).Turned(90f * to.Quarter)), 3) + 0f;
                return new Spot(hand.Room, hand.Pos, high);
            }
            var g = to.Patch.Moved(to.X + dx, to.Z + dz); var spot = new Spot(hand.Room, default(Vec2), high); float none;
            shape.ToChart(g.N.X * g.R, g.N.Y * g.R, g.N.Z * g.R, out spot.Pos, out none);
            if (turns) it.Yaw = (float)Math.Round(YawIn(shape.PatchAt(spot.Pos), g.Turned(90f * to.Quarter)), 3);
            return spot;
        }
        sealed class Neighbour { public GroundPatch Patch; public float X, Z, Y; public float[] Half, Mine; public int Quarter; }   // X、Z：手在它那一片里的位置；Y：它的中心离球面多高；Quarter：手上那一件比它多转了几个 90 度

        /// <summary>方向 dir 在这一片里是水平转了多少度（Turned 的反面）。</summary>
        static float YawIn(GroundPatch g, V3 dir) { return Angles.WrapDeg((float)(Math.Atan2(-V3.Dot(dir, g.E2), V3.Dot(dir, g.E1)) * 180 / Math.PI)); }

        /// <summary>一个方向上：中心在 c、半宽 h 的挪多少，边就和中心在 oc、半宽 oh 的那一件的边对齐；差得不比 best 少的不算（是 0）。</summary>
        static float Edge(float c, float h, float oc, float oh, ref float best)
        {
            float move = 0f;
            foreach (float e in new[] { (oc + oh) - (c - h), (oc - oh) - (c + h), (oc - oh) - (c - h), (oc + oh) - (c + h) })
                if (Math.Abs(e) < best) { best = Math.Abs(e); move = e; }
            return move;
        }

        // ---- 点画面：线碰到球面、碰到弯着的东西 ----

        /// <summary>画出来是弯的（和对局里一样，CurvedPart.Bend）：点的时候也按弯的算。</summary>
        static bool Bends(EditKind k) { return Holds(k) || k == EditKind.Hazard || k == EditKind.Spikes || k == EditKind.GoalZone; }

        /// <summary>球面上的一件弯成什么样。</summary>
        Terrain.BoxObj Bent(EditItem it, Ground g, float least)
        {
            float mid = it.Bottom ? g.High + it.HalfY : g.High;
            return CurvedPart.BendAt(g.Shape, g.Chart, mid, new BlueprintPart { Half = new Vec3(Math.Max(it.HalfX, least), Math.Max(it.HalfY, least), Math.Max(DepthOf(it), least)), Yaw = it.Yaw });
        }

        /// <summary>从 from 沿 dir 走 most 以内碰不碰得到这一件（least：半宽至少按多少算；far：另一头）；t 是碰到的地方。星球、壳房间是那个球，球面上弯着的东西按弯的算。</summary>
        bool Hits(EditItem it, RoomTable table, float least, bool far, Vec3 from, Vec3 dir, float most, out float t)
        {
            if (!Side && IsBall(it)) { t = BallRay(it.Pos, Math.Min(it.HalfX, Math.Min(it.HalfY, it.HalfZ)), it.Floor == RoomFloor.Planet, from, dir); return t < most; }
            if (table != null && !far && Bends(it.Kind)) { var g = GroundAt(it.Pos, table); if (g.Curved) return BentRay(Bent(it, g, least), from - g.Centre, dir, most, out t); }
            return Body(it, table, least, far).Ray(from, dir, most, out t);
        }

        /// <summary>线碰到一个球的哪里：星球是朝镜头的外面，壳是对面的内壁；碰不到是 float.MaxValue。</summary>
        static float BallRay(Vec3 centre, float r, bool outer, Vec3 from, Vec3 dir)
        {
            var o = from - centre; float a = Vec3.Dot(dir, dir), b = Vec3.Dot(o, dir), c = Vec3.Dot(o, o) - r * r, d = b * b - a * c;
            if (d < 0f) return float.MaxValue;
            float t = (outer ? -b - (float)Math.Sqrt(d) : -b + (float)Math.Sqrt(d)) / a;
            return t >= 0f ? t : float.MaxValue;
        }
        static float NearestBall(Vec3 from, Vec3 dir, RoomTable table, bool[] gone = null)
        {
            float t = float.MaxValue; if (table == null) return t;
            for (int r = 1; r < table.Count; r++) if (!table.LevelSpace(r) && !(gone != null && gone[r])) t = Math.Min(t, BallRay(table.Origin(r), table.Shape(r).Radius, table.Shape(r).Outer, from, dir));
            return t;
        }

        /// <summary>线（球心是原点）碰到弯方块的哪里：沿线一小步一小步看进没进去，再对半找准。</summary>
        static bool BentRay(Terrain.BoxObj b, Vec3 from, Vec3 dir, float most, out float t)
        {
            const float Step = 0.05f; t = 0f;
            float len = dir.Len, reach = (float)Math.Sqrt(b.HalfU * b.HalfU + b.HalfV * b.HalfV) * Math.Max(1f, 1f + (b.P.Outer ? b.Top : -b.Bottom) / b.P.R) + (b.Top - b.Bottom) * 0.5f + Step;
            Vec3 o = from - ToVec(b.P.ToWorld(0f, (b.Bottom + b.Top) * 0.5f, 0f)); float m = Vec3.Dot(o, dir) / len, off = m * m - Vec3.Dot(o, o) + reach * reach;
            if (off < 0f) return false;
            float half = (float)Math.Sqrt(off), lo = Math.Max(0f, -m - half), hi = Math.Min(most >= float.MaxValue / len ? float.MaxValue : most * len, -m + half);
            Vec3 d = dir * (1f / len);
            if (lo > hi) return false;
            if (Within(b, from + d * lo)) { t = lo / len; return true; }
            for (float s = lo; s < hi; s += Step)
            {
                float a = s, z = Math.Min(s + Step, hi);
                if (!Within(b, from + d * z)) continue;
                for (int k = 0; k < 16; k++) { float mid = (a + z) * 0.5f; if (Within(b, from + d * mid)) z = mid; else a = mid; }
                t = z / len; return true;
            }
            return false;
        }
        static bool Within(Terrain.BoxObj b, Vec3 p) { float x, h, z; b.P.ToFlat(ToV3(p), out x, out h, out z); return h >= b.Bottom && h <= b.Top && Math.Abs(x) <= b.HalfU && Math.Abs(z) <= b.HalfV; }

        /// <summary>
        /// 哪些星球、壳挡在镜头 eye 和手之间（手自己所在的那个不算；room：手上是房间）：这些球和里面的东西不画、也点不到，不然两个球挨着时看不见手。下标是房间号；一个都没有是 null。
        /// </summary>
        public bool[] InTheWay(Vec3 eye, Vec3 hand, bool room)
        {
            var table = CurvedTable(); if (table == null) return null;
            bool[] gone = null; int mine = room ? -1 : table.RoomOfPoint(hand); var to = hand - eye; float len2 = Math.Max(Vec3.Dot(to, to), 1e-6f);
            for (int r = 1; r < table.Count; r++)
            {
                if (table.LevelSpace(r) || r == mine) continue;
                var c = table.Origin(r); float u = Within(Vec3.Dot(c - eye, to) / len2, 0f, 1f);
                if ((eye + to * u - c).Len < table.Shape(r).Radius) (gone ?? (gone = new bool[table.Count]))[r] = true;
            }
            return gone;
        }

        /// <summary>这一件（far：它的另一头）在壳朝着镜头 eye 的那半边墙上：或者在挡住手的那个球里（gone，InTheWay）：挡在镜头和手之间，不画、也点不到（STN-R151.3）。</summary>
        public bool Covers(EditItem it, RoomTable table, Vec3 eye, bool far, bool[] gone = null)
        {
            if (table == null || IsRoom(it)) return false;
            var g = GroundAt(far ? it.PosB : it.Pos, table);
            if (gone != null && gone[g.Room]) return true;
            return g.Curved && !g.Shape.Outer && Vec3.Dot(ToVec(g.Patch.N), g.Point(g.Patch.N, 0f) - eye) < 0f;
        }

        /// <summary>从 eye 看不到这一件（它的标签不写）：Covers 的那半边，或者在星球的背面。</summary>
        public bool Unseen(EditItem it, RoomTable table, Vec3 eye, bool[] gone = null)
        {
            if (table == null || IsRoom(it)) return false;
            if (Covers(it, table, eye, false, gone)) return true;
            return Behind(Middle(it, table, false), table, eye, gone);
        }
        /// <summary>从 eye 看 p，中间隔着一个星球，或者一个壳画着的那一半（离镜头远的内壁）。</summary>
        public static bool Behind(Vec3 p, RoomTable table, Vec3 eye, bool[] gone = null)
        {
            if (table == null) return false;
            var to = p - eye;
            for (int r = 1; r < table.Count; r++)
            {
                if (table.LevelSpace(r) || (gone != null && gone[r])) continue;
                var s = table.Shape(r);   // 贴着球面的东西不算被自己脚下的球挡住：星球算小 0.1 米，壳算大 0.1 米
                if (BallRay(table.Origin(r), s.Outer ? s.Radius - 0.1f : s.Radius + 0.1f, s.Outer, eye, to) < 1f) return true;
            }
            return false;
        }

        /// <summary>点了空处：手在平地上就在它那么高的平面上过去；在星球上就在离球面那么高的球面上过去，没碰到就到球外面、和球的最低处一样高的平地上。</summary>
        bool TappedEmpty(Vec3 from, Vec3 dir, Ground hand, RoomTable table, out Vec3 at)
        {
            at = default(Vec3); float t;
            if (hand.Curved && hand.Shape.Outer && hand.High > 0f)
            {
                t = BallRay(hand.Centre, hand.Shape.Radius + hand.High, true, from, dir);
                if (t < float.MaxValue) { at = from + dir * t; return true; }
            }
            if (Math.Abs(dir.Y) < 1e-4f) return false;
            float y = hand.Curved ? Math.Max(0f, hand.Centre.Y - hand.Shape.Radius) : hand.High;
            t = (y - from.Y) / dir.Y; if (t <= 0f) return false;
            at = from + dir * t; at.Y = y;
            return !hand.Curved || (InLevel(at) && !GroundAt(at, table).Curved);
        }

        /// <summary>点到了球面上的 p（on 是 null），或者球面上一件弯着的东西：手该到哪里（同 Tapped，“上”是那里的“上”）。</summary>
        Vec3 TappedBall(EditItem on, Vec3 p, EditItem held, Ground hand, RoomTable table, ref float rest)
        {
            if (on == null) { rest = 0f; return AtHeight(p, HalfTall(held), table); }
            var g = GroundAt(on.Pos, table); var b = Bent(on, g, 1e-3f); float x, h, z; b.P.ToFlat(ToV3(p - g.Centre), out x, out h, out z);
            float mid = (b.Bottom + b.Top) * 0.5f, dx = Math.Abs(x) - b.HalfU, dh = Math.Abs(h - mid) - (b.Top - b.Bottom) * 0.5f, dz = Math.Abs(z) - b.HalfV;
            if (dh >= dx && dh >= dz && h > mid) { rest = b.Top; return AtHeight(p, b.Top + HalfTall(held), table); }
            bool same = hand.Curved && hand.Room == g.Room; if (!same) rest = float.NaN;
            float high = same ? hand.High : Math.Max(0f, b.Bottom) + HalfTall(held);   // 手从别处过来：和那一件的底一样平
            if (dh < dx || dh < dz)
            {
                var n = b.P.Moved(x, z); bool side = dx >= dz; var to = (side ? n.E1 : n.E2) * ((side ? x : z) < 0f ? -1f : 1f);
                float reach = held != null ? Reach(BodyAt(held, table, ToVec(n.Up)), ToVec(to)) : 0f;
                if (side) x += x < 0f ? -reach : reach; else z += z < 0f ? -reach : reach;
            }
            return g.Point(b.P.Moved(x, z).N, Within(high, 0f, g.Most));
        }

        /// <summary>手上那一件带到“上”是 up 的地方去，朝向跟着平移：占着的长方体。</summary>
        Solid BodyAt(EditItem held, RoomTable table, Vec3 up)
        {
            var b = Body(held, table, 1e-3f, false); var was = GroundAt(held.Pos, IsRoom(held) ? null : table).Up;
            if (Vec3.Dot(was, up) > 1f - 1e-6f) return b;
            var right = Flatten(b.AxisX, was); Func<Vec3, Vec3> go = v => Swing(v, was, up, right);
            b.AxisX = go(b.AxisX); b.AxisY = go(b.AxisY); b.AxisZ = go(b.AxisZ); return b;
        }

        /// <summary>这一件的顶多高（球面上是离球面多高）。</summary>
        float TopOf(EditItem it, RoomTable table) { var g = GroundAt(it.Pos, table); return g.Curved ? Bent(it, g, 1e-3f).Top : Body(it, table, 1e-3f, false).Max.Y; }

        // ---- 有两头的 ----

        /// <summary>
        /// 这一头从 from 挪到 to 以后，另一头 end 在哪：在同一个球面房间里的，照原来在那一片地面坐标里差多少；刚从零件库举起来的（made）照关卡里差多少写进那一片；
        /// 两头不在同一个房间、有一头在球面上的（穿到别的星球的传送装置）：另一头不动。
        /// </summary>
        static Vec3 EndAfter(RoomTable table, Vec3 from, Vec3 to, Vec3 end, bool made)
        {
            if (table == null) return end + (to - from);
            int a = table.RoomOfPoint(from), b = table.RoomOfPoint(end); bool curved = !table.LevelSpace(a);
            if (!made && a != b && (curved || !table.LevelSpace(b))) return end;
            Vec3 off = made || !curved ? end - from : table.ToAnchor(from, end);
            return table.LevelSpace(table.RoomOfPoint(to)) ? to + off : table.FromAnchor(to, off);
        }

        /// <summary>单独挪一头时，和不动的那一头差不多一样高、一样左右、一样前后就对平：在不动的那一头那一片地面坐标里量。两头不在同一个球面房间里：不对平。</summary>
        static Vec3 LevelledOnSphere(RoomTable table, Vec3 stay, Vec3 end)
        {
            if (table.RoomOfPoint(stay) != table.RoomOfPoint(end)) return end;
            var d = table.ToAnchor(stay, end);
            return table.FromAnchor(stay, new Vec3(Math.Abs(d.X) < SnapDist ? 0f : d.X, Math.Abs(d.Y) < SnapDist ? 0f : d.Y, Math.Abs(d.Z) < SnapDist ? 0f : d.Z));
        }

        // ---- 星球、壳：挪动、改大小 ----

        public const float BallMin = 4f;   // 星球、壳的半径最小多少米（占位）
        static bool IsBall(EditItem it) { return it.Kind == EditKind.Room && it.Floor != RoomFloor.Flat; }

        /// <summary>星球、壳的半径加减 steps 米（三个方向一起；最大到场地的一半）：里面的东西从球心看过去的方向、离球面的高度都不变。</summary>
        public void ResizeBall(int id, int steps)
        {
            var it = Find(id); if (it == null || !IsBall(it) || Side) return;
            float r = Within(Math.Min(it.HalfX, Math.Min(it.HalfY, it.HalfZ)) + steps * RoomStep, BallMin, Size * 0.5f);
            Carry(it, () => { it.HalfX = it.HalfY = it.HalfZ = r; it.Piece = -1; Repiece(it); });
        }

        /// <summary>改一间星球、壳房间（change：挪到别处、改大小、星球换成壳），里面的东西跟着它走：从球心看过去的方向、离球面的高度、朝向不变。平的房间只是一块范围，里面的东西不动。</summary>
        void Carry(EditItem ball, Action change)
        {
            var table = IsBall(ball) ? CurvedTable() : null;
            if (table == null) { change(); return; }
            int room = RoomNumber(ball);
            var from = ball.Pos; var ends = new List<Riding>();
            foreach (var it in Items)
            {
                if (it.Kind == EditKind.Room) continue;
                for (int end = 0; end < (TwoEnded(it.Kind) ? 2 : 1); end++)
                {
                    Vec3 p = end == 0 ? it.Pos : it.PosB; var at = table.ToRoom(p);
                    if (at.Room == room) ends.Add(new Riding { Item = it, Far = end == 1, Dir = new V3(p.X - from.X, p.Y - from.Y, p.Z - from.Z).Normalized, Up = at.Y });
                }
            }
            change();
            if (!IsBall(ball)) return;
            float r = Math.Min(ball.HalfX, Math.Min(ball.HalfY, ball.HalfZ));
            foreach (var e in ends)
            {
                V3 d = e.Dir * (ball.Floor == RoomFloor.Planet ? r + e.Up : r - Math.Min(e.Up, r * 0.95f));   // 壳变小：不越过球心
                var p = ball.Pos + new Vec3(d.X, d.Y, d.Z);
                if (e.Far) e.Item.PosB = p; else e.Item.Pos = p;
            }
        }
        struct Riding { public EditItem Item; public bool Far; public V3 Dir; public float Up; }
    }
}
