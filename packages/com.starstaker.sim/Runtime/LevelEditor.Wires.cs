// 关卡编辑器：连线、连在一起的水（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Connect、Disconnect、IsArea、ResizeRoom、NextFloor、RoomName、LinkNames、RoomOf、CrossRoomLinks、TeleportAcross……
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class LevelEditor
    {
        // ------------------------------------------------------------------ 连线（ARC-R80：从触发的拖到被控制的）

        /// <summary>连一条线：to 读 from。连不了的返回一句话说为什么（界面拿给玩家看的是这句话对应的图示，不是文字——现在占位直接显示）；连上了返回 null。</summary>
        public string Connect(int from, int to)
        {
            EditItem a = Find(from), b = Find(to);
            if (a == null || b == null) return "nothing there";
            if (a == b) return "a part cannot read itself";
            if (!IsSource(a.Kind)) return a.Kind + " gives no on/off to read";
            if (!TakesInputs(b.Kind)) return b.Kind + " is not controlled by anything";
            if (!Takes(b)) return "a wall that blasts break is not wired";
            if (a.Kind == EditKind.Key && b.Kind != EditKind.Door) return "a key only opens doors";
            if (b.Inputs.Contains(from)) return null;
            if (Reads(a, to, 0)) return "that would make a loop";
            b.Inputs.Add(from);
            return null;
        }

        public void Disconnect(int from, int to) { var b = Find(to); if (b != null) b.Inputs.Remove(from); }

        /// <summary>
        /// 联动的标签（ARC-R130：“连线画法用颜色+数字标签来辨识，选中对应开关或机关时才显示”）：每一件被别的东西读着的触发器有一个编号，
        /// 从 1 起排（横版从左到右，箱庭按摆放的先后，CountOrder）；颜色跟着编号走。读它的那些件标同一个编号。没有被读着的触发器没有编号。
        /// </summary>
        public const float RoomStep = 1f, RoomMinHalf = 2f;   // 占位：房间一次放大、缩小多少（半宽），最小多大

        /// <summary>一块范围（房间、终点区）：不挡路，大小可以放大缩小，不贴球面，点选时排在最后（先选里面的东西）。</summary>
        public static bool IsArea(EditKind k) { return k == EditKind.Room || k == EditKind.GoalZone; }

        /// <summary>
        /// 把房间、终点区放大或缩小一档（ARC-R145：“房间尺寸不固定大小，允许用户自行扩大，但地图尺寸不应该超过外部世界的最大尺寸”）。
        /// axis：0 左右、1 上下、2 前后（横版里没有前后）。两边一起长，中心不动。上限是关卡的大小：伸到关卡外面的由关卡检查拦住。
        /// </summary>
        public void ResizeRoom(int id, int axis, int steps)
        {
            var it = Find(id); if (it == null || !IsArea(it.Kind)) return;
            float max = Size * 0.5f, d = steps * RoomStep;
            Carry(it, () => {
            if (axis == 0) it.HalfX = Math.Min(max, Math.Max(RoomMinHalf, it.HalfX + d));
            else if (axis == 1) it.HalfY = Math.Min(max, Math.Max(RoomMinHalf, it.HalfY + d));
            else if (axis == 2 && !Side) it.HalfZ = Math.Min(max, Math.Max(RoomMinHalf, it.HalfZ + d));
            it.Piece = -1; Repiece(it);
            });
        }

        /// <summary>把房间的地板换成下一种：平的 → 星球 → 壳 → 平的（ARC-R144、R153）。横版关卡里的房间只有平的。</summary>
        public void NextFloor(int id)
        {
            var it = Find(id); if (it == null || it.Kind != EditKind.Room || Side) return;
            Carry(it, () => { it.Floor = (RoomFloor)(((int)it.Floor + 1) % RoomFloors.Names.Length); it.Piece = -1; Repiece(it); });
        }

        /// <summary>房间自己的名字：room-编号（从 1 起）。</summary>
        public static string RoomName(int room) { return room >= 0 ? "room-" + (room + 1) : "outside"; }

        /// <summary>
        /// 连接开关在提示里的名字（ARC-R147：“room-1_1 是指第一个房间的第一个连接开关”）：room-房间编号_它是这个房间里第几个连接开关，都从 1 起；横版从左到右数，箱庭按摆放的先后（CountOrder）。
        /// 连接开关 = 被别的东西读着的触发器。不在任何房间里的叫 outside_N。
        /// 提示写在数字标签旁边（ARC-R151：“开关的名字加为 to，受控机关的名字加 from”）：开关这一头写 “to 开关的名字”，受它控制的机关那一头写 “from 开关的名字”——两头是同一个名字，对得上。
        /// </summary>
        public Dictionary<int, string> LinkNames()
        {
            var read = new HashSet<int>();
            foreach (var it in Items) foreach (int src in it.Inputs) read.Add(src);
            var count = new Dictionary<int, int>(); var names = new Dictionary<int, string>();
            foreach (var it in CountOrder())
            {
                if (!read.Contains(it.Id)) continue;
                int room = RoomOf(it), n;
                count.TryGetValue(room, out n); count[room] = ++n;
                names[it.Id] = (room >= 0 ? "room-" + (room + 1) : "outside") + "_" + n;
            }
            return names;
        }

        /// <summary>这件东西在第几个房间里（按房间摆放的先后，从 0 起）；不在任何房间里是 -1。房间自己不算在房间里。</summary>
        public int RoomOf(EditItem it)
        {
            if (it.Kind == EditKind.Room) return -1;
            return LevelBlueprint.RoomAt(RoomList(), Middle(it));   // 与蓝图、对局同一条（星球房间是一个球，ARC-R168）
        }

        /// <summary>
        /// 这件东西有哪些联动连到了别的房间（ARC-R130：“跨房间时可以使用线的来源提示用户线连到哪个房间”）：
        /// 每一条给出对面那一件、它在第几个房间（-1 是房间外面）、以及方向（from：对面是触发它的；否则对面是被它控制的）。
        /// </summary>
        public List<CrossLink> CrossRoomLinks(int id)
        {
            var list = new List<CrossLink>(); var me = Find(id);
            if (me == null) return list;
            int mine = RoomOf(me);
            foreach (int src in me.Inputs) { var s = Find(src); if (s != null && RoomOf(s) != mine) list.Add(new CrossLink { Other = s.Id, Room = RoomOf(s), From = true }); }
            foreach (var o in Items) if (o.Inputs.Contains(id) && RoomOf(o) != mine) list.Add(new CrossLink { Other = o.Id, Room = RoomOf(o), From = false });
            return list;
        }

        /// <summary>
        /// 传送装置的两头在不在同一个房间（ARC-R185：多星球之间穿梭就是两头在不同房间的传送装置，逻辑与跨房间联动一样——同一份关卡、同一份模拟，
        /// 编辑器里也照跨房间联动那样只提示对面在哪个房间，不把线拉过去）。roomA、roomB 是两头的房间（-1 是房间外面）。
        /// </summary>
        public bool TeleportAcross(EditItem it, out int roomA, out int roomB)
        {
            roomA = roomB = -1;
            if (it == null || it.Kind != EditKind.Teleporter) return false;
            var rooms = RoomList();
            roomA = LevelBlueprint.RoomAt(rooms, it.Pos); roomB = LevelBlueprint.RoomAt(rooms, it.PosB);
            return roomA != roomB;
        }

        public Dictionary<int, int> LinkNumbers()
        {
            var read = new HashSet<int>();
            foreach (var it in Items) foreach (int src in it.Inputs) read.Add(src);
            var numbers = new Dictionary<int, int>();
            foreach (var it in CountOrder()) if (read.Contains(it.Id)) numbers[it.Id] = numbers.Count + 1;
            return numbers;
        }

        bool Reads(EditItem it, int id, int depth)
        {
            if (depth > Items.Count) return true;
            foreach (int src in it.Inputs) { if (src == id) return true; var s = Find(src); if (s != null && Reads(s, id, depth + 1)) return true; }
            return false;
        }


        // ------------------------------------------------------------------ 连在一起的水（ARC-R178：“连在一起的水，给它们设置成同升同降就可以了”）

        /// <summary>
        /// 两块水连在一起：在同一个房间里，三个方向上都挨着或叠着（边与边差得不到 SnapDist）。星球、壳房间里按 a 那一片地面坐标量（RoomTable.ToAnchor）。
        /// </summary>
        bool WaterTouches(EditItem a, EditItem b, RoomTable table)
        {
            Vec3 ca = BodyCentre(a, table), cb = BodyCentre(b, table), d = cb - ca;
            if (table != null)
            {
                int ra = table.RoomOfPoint(ca);
                if (table.RoomOfPoint(cb) != ra) return false;
                if (!table.LevelSpace(ra)) d = GroundPatch.Into(table.ToAnchor(ca, cb), a.Yaw);
            }
            float[] ha = Halves(a), hb = Halves(b);
            return Math.Abs(d.X) <= ha[0] + hb[0] + SnapDist && Math.Abs(d.Y) <= ha[1] + hb[1] + SnapDist && Math.Abs(d.Z) <= ha[2] + hb[2] + SnapDist;
        }

        /// <summary>和这一块连成一片的全部水（含它自己，一块接一块地连过去），按放下的先后（Id）排。不是水的只有它自己。</summary>
        public List<EditItem> WaterGroup(EditItem it)
        {
            var group = new List<EditItem> { it };
            if (!it.Water) return group;
            var table = CurvedTable();
            for (int k = 0; k < group.Count; k++)
                foreach (var o in Items)
                    if (o.Water && !group.Contains(o) && WaterTouches(group[k], o, table)) group.Add(o);
            group.Sort((x, y) => x.Id.CompareTo(y.Id));
            return group;
        }

        /// <summary>以 id 这一块为准：同一片的别的水块用它的另一头（同样的偏移；球面上写在各自那一片地面坐标里）、秒数、回位方式。</summary>
        public void SyncWater(int id)
        {
            var src = Find(id); if (src == null || !src.Water) return;
            var group = WaterGroup(src); if (group.Count < 2) return;
            var table = CurvedTable();
            Vec3 off = table != null ? table.ToAnchor(src.Pos, src.PosB) : src.PosB - src.Pos;
            foreach (var m in group)
            {
                if (m == src) continue;
                m.PosB = table != null ? table.FromAnchor(m.Pos, off) : m.Pos + off;
                m.Sec = src.Sec; m.Return = src.Return;
            }
        }

        /// <summary>取到毫米：球面上的偏移是换算出来的，读回来再写出去末几位会差一点；取整之后蓝图写出来一字不差。</summary>
        static Vec3 Mm(Vec3 v) { return new Vec3((float)Math.Round(v.X, 3) + 0f, (float)Math.Round(v.Y, 3) + 0f, (float)Math.Round(v.Z, 3) + 0f); }   // + 0：-0 写成 0

        /// <summary>一片水变成蓝图时读哪些线：这一片里每一块连的线合在一起（谁连了线都算这一片的）。</summary>
        List<int> InputsOf(EditItem it, Dictionary<int, List<EditItem>> waterOf)
        {
            List<EditItem> g;
            if (!it.Water || waterOf == null || !waterOf.TryGetValue(it.Id, out g) || g.Count < 2) return it.Inputs;
            var all = new List<int>();
            foreach (var m in g) foreach (int src in m.Inputs) if (!all.Contains(src)) all.Add(src);
            return all;
        }
    }
}
