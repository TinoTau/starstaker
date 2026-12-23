// 关卡编辑器：放置、移动、吸附、删除（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Place、Move、MoveItem、Halves、MoveEnd、Raise、KeepLift、SphereLift、RoomList、CurvedTable……
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class LevelEditor
    {
        // ------------------------------------------------------------------ 放置、移动、吸附、删除、转

        /// <summary>从目录里拿一件放到 at（鼠标指着的地方当作它的中心）。起点、终点各只有一个：再放就是把原来那个挪过来。</summary>
        public EditItem Place(int piece, float x, float y) { return Place(piece, x, y, PlaneZ); }

        /// <summary>同上，带前后位置（箱庭）。横版关卡里 z 不起作用：一律在 PlaneZ 上。</summary>
        public EditItem Place(int piece, float x, float y, float z)
        {
            if (piece < 0 || piece >= Catalogue.Length) throw new ArgumentException("piece " + piece + " is not in the catalogue (0 to " + (Catalogue.Length - 1) + ")");
            var d = Catalogue[piece];
            EditItem it = null;
            if (d.Kind == EditKind.Start || d.Kind == EditKind.Goal || d.Kind == EditKind.GoalZone) foreach (var o in Items) if (o.Kind == d.Kind) it = o;   // 一关只有一个：再放就是挪过去
            if (it == null) { it = Make(piece, x, y, z); MoveItem(it, x, y, z, true); it.Id = nextId++; Items.Add(it); }
            else MoveItem(it, x, y, z, true);
            if (it.Water) SyncWater(WaterGroup(it)[0].Id);   // 接上了别的水：跟着那一片同升同降（ARC-R178）
            return it;
        }

        /// <summary>把一件东西挪到（中心在）x、y、z 附近：它的边离别的方块体的边不到 SnapDist 就吸齐（BLD-03 不放格子、贴着表面对准；IW-028 吸附），三个方向各吸各的。平台、障碍的另一头跟着走。横版关卡里 z 一律是 PlaneZ。</summary>
        public void Move(int id, float x, float y) { Move(id, x, y, PlaneZ); }

        public void Move(int id, float x, float y, float z)
        {
            var it = Find(id); if (it != null) Carry(it, () => MoveItem(it, x, y, z, false));
            if (it != null && it.Water) SyncWater(WaterGroup(it)[0].Id);
        }

        /// <summary>fresh：刚放下（Place）——在球面房间里贴到 SphereLift，不沿用“原来的高度”。byHand：拼装台上手举着的——在球面房间里也按手的高度摆，能摞、能悬空、和别的方块对齐（OnSphere）；turned：手上水平转了多少度（没给就看它的 Yaw）。</summary>
        void MoveItem(EditItem it, float x, float y, float z, bool fresh, bool byHand = false, float turned = float.NaN)
        {
            if (it == null) return;
            if (Side) z = PlaneZ;
            // 星球、壳房间里（ARC-R165，第 5 步）：贴着球面摆——从球心看过去的方向不变，落到球面上（底放在球面上；起点、检查点这些是脚踩在球面上）
            var table = it.Kind == EditKind.Room ? null : CurvedTable();   // 终点区贴着球面摆（ARC-R207），房间不贴
            Vec3 was = it.Pos;
            if (table != null)
            {
                var spot = table.ToRoom(new Vec3(x, y, z));
                if (!table.LevelSpace(spot.Room))
                {
                    if (it.Kind == EditKind.Block) it.Roll = 0f;   // 球面上的方块跟着地面弯，不能歪（STN-R151.2）
                    if (byHand) { spot = OnSphere(it, table, spot, float.IsNaN(turned) ? it.Yaw : turned); if (it.Bottom) spot.Y -= it.HalfY; }
                    else spot.Y = fresh ? (it.Bottom ? 0f : SphereLift(it)) : KeepLift(it, table, spot.Room, it.Pos);
                    it.Pos = table.ToLevel(spot);
                    if (TwoEnded(it.Kind)) it.PosB = EndAfter(table, was, it.Pos, it.PosB, it.Id == 0);
                    return;
                }
                if (!Faces(it.Kind)) it.Yaw = 0f;   // 门在球面上转成和旁边的方块平行（OnSphere）；回到平地上还是只有横平竖直
            }
            var c = new[] { x, y, z };
            if (Upright(it))
            {
                float[] h = Halves(it);
                var best = new[] { SnapDist, SnapDist, SnapDist }; var snap = new float[3];
                foreach (var o in Items)
                {
                    if (o == it || (it.Id != 0 && o.Id == it.Id) || !(IsSolid(o.Kind) || o.Water) || !Upright(o)) continue;   // 水也吸：几块水拼成一片（ARC-R176）
                    float[] oh = Halves(o); var oc = new[] { o.Pos.X, o.CentreY, o.Pos.Z };
                    for (int a = 0; a < 3; a++)
                    {
                        int b1 = (a + 1) % 3, b2 = (a + 2) % 3;
                        if (Math.Abs(c[b1] - oc[b1]) > h[b1] + oh[b1] + SnapDist || Math.Abs(c[b2] - oc[b2]) > h[b2] + oh[b2] + SnapDist) continue;   // 另外两个方向上挨不着的不吸
                        float e = Edge(c[a], h[a], oc[a], oh[a], ref best[a]); if (e != 0f) snap[a] = e;
                    }
                }
                for (int a = 0; a < 3; a++) c[a] += snap[a];
            }
            var to = new Vec3(c[0], it.Bottom ? c[1] - it.HalfY : c[1], c[2]);
            it.Pos = to;
            if (TwoEnded(it.Kind)) it.PosB = EndAfter(table, was, to, it.PosB, it.Id == 0);
        }

        /// <summary>外形是正的（没转，或者转了几个直角）：能和别的对齐。斜着的不吸。</summary>
        static bool Upright(EditItem it) { return !BoxTurns(it.Kind) || (it.Roll % 90f == 0f && it.Yaw % 90f == 0f); }

        /// <summary>这一件在横、竖、纵三个方向上的半宽（歪了 90 度的方块体横竖对调，再水平转了 90 度的横纵对调）。</summary>
        float[] Halves(EditItem it) { return Halves(it, it.Yaw); }
        float[] Halves(EditItem it, float yaw)
        {
            bool flip = BoxTurns(it.Kind) && Math.Abs(it.Roll % 180f) == 90f;
            float x = flip ? it.HalfY : it.HalfX, y = flip ? it.HalfX : it.HalfY, z = DepthOf(it);
            return BoxTurns(it.Kind) && Math.Abs(yaw % 180f) == 90f ? new[] { z, y, x } : new[] { x, y, z };
        }

        /// <summary>平台、周期障碍的另一头挪到 x、y。</summary>
        public void MoveEnd(int id, float x, float y) { MoveEnd(id, x, y, PlaneZ); }
        /// <summary>
        /// 把一件东西升高、降低 step 米（编辑器的“工作高度升降一档”；both：有两头的另一头也跟着）。平的房间里是关卡的上下；
        /// 星球、壳房间里是那里的“上”（底贴着球面的东西不动，别的最低到 SphereLift）。
        /// </summary>
        public void Raise(int id, float step, bool both)
        {
            var it = Find(id); if (it == null) return;
            var table = it.Kind == EditKind.Room ? null : CurvedTable();   // 终点区贴着球面摆（ARC-R207），房间不贴
            Func<Vec3, float, Vec3> up = (p, add) =>
            {
                if (table != null) { var sp = table.ToRoom(p); if (!table.LevelSpace(sp.Room)) return table.ToLevel(new Spot(sp.Room, sp.Pos, sp.Y + add)); }
                return new Vec3(p.X, p.Y + add, p.Z);
            };
            if (table != null && !table.LevelSpace(table.ToRoom(it.Pos).Room))
            {
                // 星球、壳房间里：沿那里的“上”直接挪（Move 会贴回原来的高度）；底贴着球面的不动，别的最低到 SphereLift
                if (it.Bottom) return;
                Func<Vec3, Vec3> lift = p => { var sp = table.ToRoom(p); return table.ToLevel(new Spot(sp.Room, sp.Pos, Math.Max(SphereLift(it), sp.Y + step))); };
                it.Pos = lift(it.Pos);
                if (TwoEnded(it.Kind) && both) it.PosB = lift(it.PosB);
                return;
            }
            var c = up(new Vec3(it.Pos.X, it.CentreY, it.Pos.Z), step);
            var b = up(it.PosB, step);
            Move(it.Id, c.X, c.Y, c.Z);
            if (TwoEnded(it.Kind) && both) MoveEnd(it.Id, b.X, b.Y, b.Z);
        }

        /// <summary>
        /// 摆到星球、壳房间里时，这件东西的位置离球面多高：底放在球面上的是 0；跷跷板的中心抬到板走到最低时刚好贴着球面（半个厚度 + 能走的距离）；
        /// 别的东西中心离球面半个高度（ARC-R165、R166）。
        /// </summary>
        /// <summary>
        /// 摆到 room 号球面房间里这件东西离球面多高：底贴着球面的是 0；别的照它原来的高度（was 是它挪动之前在哪——已经在这个房间里、被升高过的，拖着走时保持那个高度），
        /// 最低到 SphereLift；从别的房间拖过来的是 SphereLift（ARC-R165：指着房间里哪儿都贴到球面上；刚放下的见 MoveItem 的 fresh）。
        /// </summary>
        static float KeepLift(EditItem it, RoomTable table, int room, Vec3 was)
        {
            if (it.Bottom) return 0f;
            var before = table.ToRoom(was);
            return before.Room == room ? Math.Max(SphereLift(it), before.Y) : SphereLift(it);
        }

        static float SphereLift(EditItem it)
        {
            if (it.Bottom) return 0f;
            if (it.Kind == EditKind.Seesaw) return it.HalfY + SeesawTravel;
            return it.HalfY;
        }

        public void MoveEnd(int id, float x, float y, float z)
        {
            var it = Find(id); if (it == null || !TwoEnded(it.Kind)) return;
            it.PosB = new Vec3(x, y, Side ? PlaneZ : z);
            // 另一头落在星球、壳房间里：也贴着球面，与这一头同一条（底放在球面上的离球面 0；别的中心离球面半个高度，比如平台，ARC-R166）
            var table = CurvedTable();
            if (table == null) { if (it.Water) SyncWater(id); return; }
            var spot = table.ToRoom(it.PosB);
            if (!table.LevelSpace(spot.Room)) it.PosB = table.ToLevel(new Spot(spot.Room, spot.Pos, KeepLift(it, table, spot.Room, it.PosB)));
            if (it.Water) SyncWater(id);   // 拖的是哪一块的另一头，那一片都照它（ARC-R178）
        }

        /// <summary>摆着的房间，照蓝图里的写法（ToBlueprint 也用它）。</summary>
        public LevelRoom[] RoomList()
        {
            var list = new List<LevelRoom>();
            foreach (var it in Items) if (it.Kind == EditKind.Room) list.Add(new LevelRoom { Pos = new Vec3(it.Pos.X, it.CentreY, it.Pos.Z), Half = new Vec3(it.HalfX, it.HalfY, DepthOf(it)), Floor = it.Floor });
            return list.ToArray();
        }

        /// <summary>有星球、壳房间的箱庭的房间表（与对局里同一个 RoomTable.ForLevel）；横版、没有这种房间（或者房间多到放不下）的是 null。</summary>
        public RoomTable CurvedTable() { return TableFor(Side, RoomList(), Size); }

        static RoomTable TableFor(bool side, LevelRoom[] rooms, float size)
        {
            if (side || rooms == null) return null;
            bool curved = false;
            foreach (var r in rooms) if (r.Floor != RoomFloor.Flat) curved = true;
            if (!curved || rooms.Length >= RoomTable.MaxRooms) return null;
            return RoomTable.ForLevel(rooms, size);
        }

        /// <summary>箱庭里把一件东西水平转四分之一圈：左右的宽和前后的宽对调（墙、门横着摆还是竖着摆）。横版关卡里没有这回事。</summary>
        public void Turn90(int id)
        {
            var it = Find(id); if (it == null || Side) return;
            SwapWide(it);
        }

        /// <summary>
        /// 一条射线（3D 视角里鼠标指着的方向）最先碰到的那件东西；没有返回 null。横版里薄的零件（压力板、滑轨、检查点……）先算：它们和地板在同一个平面上，不然总点到地板（Unity 第三十二次查看）。每件东西按它的样子算（斜着的、球面上弯着的都是，Hits；太小的按 0.3 米算，好点中）；有两头的东西另一头也算。
        /// end：碰到的是不是它的另一头。gone：哪些球挡着手、没有画（InTheWay）。
        /// </summary>
        public EditItem AtRay(Vec3 from, Vec3 dir, out bool end, bool[] gone = null)
        {
            EditItem hit = null; float bestT = float.MaxValue; end = false; var table = CurvedTable();
            float behind = NearestBall(from, dir, table, gone);   // 星球、壳的后面看不到：不算（球本身除外）
            for (int pass = Side ? 0 : 1; pass < 3 && hit == null; pass++)   // 房间是一大块范围：先找里面的东西，什么都没碰到才算碰的是房间
            foreach (var it in Items)
            {
                if (pass == 0 ? !Thin(it) : IsArea(it.Kind) != (pass == 2)) continue;
                float t, most = pass < 2 ? Math.Min(bestT, behind) : bestT;
                if (pass == 2 && gone != null && gone[RoomNumber(it)]) continue;   // 没有画的球：点不到
                if (!Covers(it, table, from, false, gone) && Hits(it, table, 0.3f, false, from, dir, most, out t) && t < bestT) { bestT = t; hit = it; end = false; }
                if (TwoEnded(it.Kind) && !Covers(it, table, from, true, gone) && Hits(it, table, 0.3f, true, from, dir, Math.Min(most, bestT), out t) && t < bestT) { bestT = t; hit = it; end = true; }
            }
            return hit;
        }

        /// <summary>这一间房间在房间表里是几号（按摆的先后，从 1 起）；不是房间的是 0。</summary>
        public int RoomNumber(EditItem room)
        {
            if (room == null || room.Kind != EditKind.Room) return 0;
            int n = 1; foreach (var o in Items) { if (o == room) break; if (o.Kind == EditKind.Room) n++; }
            return n;
        }

        static bool Thin(EditItem it) { return it.Kind != EditKind.Block && !IsArea(it.Kind) && Math.Min(it.HalfX, it.HalfY) < 0.3f; }

        /// <summary>转一下（方块体、发射器、镜子）。on：转的是镜子“通了之后”的那个角度。</summary>
        public void Rotate(int id, bool on = false)
        {
            var it = Find(id); if (it == null || !Turns(it.Kind)) return;
            if (!Side && it.Kind == EditKind.Wind) return;   // 箱庭里气流只朝上吹（ARC-R138“气流是纵向方向”）
            if (on && it.Kind == EditKind.Mirror) it.RollOn = Angles.WrapDeg(it.RollOn + RotateStep); else it.Roll = Angles.WrapDeg(it.Roll + RotateStep);
        }
        /// <summary>箱庭里把发射器、镜子、方块的水平朝向定到任意一个角度（ARC-R138：解谜用的激光发射器和镜子“不限角度”）。on：定的是镜子通了之后的。横版里没有这回事。</summary>
        public void SetYaw(int id, float deg, bool on = false)
        {
            var it = Find(id); if (it == null || !Faces(it.Kind)) return;
            if (on && it.Kind == EditKind.Mirror) it.YawOn = Angles.WrapDeg(deg); else it.Yaw = Angles.WrapDeg(deg);
        }


        /// <summary>删掉一件；读它的那些线一起断掉。</summary>
        public void Remove(int id)
        {
            var ball = Find(id);
            if (ball != null && IsBall(ball))   // 星球、壳没了：里面的东西回到平地上，只能横平竖直的不留着歪的朝向
            {
                var table = CurvedTable(); int room = RoomNumber(ball);
                if (table != null) foreach (var o in Items) if (!Faces(o.Kind) && GroundAt(o.Pos, table).Room == room) o.Yaw = 0f;
            }
            Items.RemoveAll(it => it.Id == id);
            foreach (var it in Items) it.Inputs.Remove(id);
        }

        /// <summary>x、y 处最上面（最后放的）那件东西；没有返回 null。</summary>
        public EditItem At(float x, float y)
        {
            for (int pass = 0; pass < 2; pass++)   // 房间是一大块范围：先找里面的东西，什么都没点到才算点的是房间
            for (int k = Items.Count - 1; k >= 0; k--)
            {
                var it = Items[k];
                if (IsArea(it.Kind) != (pass == 1)) continue;
                float r = Math.Max(it.HalfX, 0.3f), ry = Math.Max(it.HalfY, 0.3f);
                bool flip = BoxTurns(it.Kind) && Math.Abs(it.Roll % 180f) == 90f; if (flip) { float t = r; r = ry; ry = t; }
                if (Math.Abs(x - it.Pos.X) <= r && Math.Abs(y - it.CentreY) <= ry) return it;
                if (TwoEnded(it.Kind) && Math.Abs(x - it.PosB.X) <= r && Math.Abs(y - it.PosB.Y) <= ry) return it;
            }
            return null;
        }
    }
}
