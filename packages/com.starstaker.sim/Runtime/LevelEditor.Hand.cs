// 关卡编辑器：拼装台上的手在平地和星球、壳上怎么走（STN-R151 第 2 步）——手记住自己的朝向，跟着平移；左右前后沿球面走，举高放低沿那里的“上”；
// 站在哪种地面（平地还是哪个球）只在 GroundAt 一处判。平地上的结果和以前一样。镜头、按钮在客户端（P0cApp.AssemblyLevel.cs）。
using System;

namespace StarStaker.Sim
{
    /// <summary>
    /// 拼关卡的手：在关卡里的哪里；Ahead：第 0 个视角的画面里头朝哪；Facing：水平转 0 度的东西，长边朝哪；Up：这两个方向是按哪个“上”记的。平地上永远是关卡的前（Z）和右（X）；
    /// 球面上贴着那里的地面，手走到哪都跟着平移（不按关卡的 X 重取：星球 ±X 两头那里会乱转）。
    /// </summary>
    public struct LevelHand
    {
        public Vec3 At, Ahead, Facing, Up;
        public static LevelHand On(Vec3 at) { return new LevelHand { At = at, Ahead = new Vec3(0f, 0f, 1f), Facing = new Vec3(1f, 0f, 0f), Up = new Vec3(0f, 1f, 0f) }; }
    }

    public sealed partial class LevelEditor
    {
        /// <summary>关卡里的一点站在哪种地面上：Curved 是球面（Patch 是那一片地面坐标、Centre 是球心）；High 是离地面多高（平地上就是关卡的高度）。</summary>
        struct Ground
        {
            public bool Curved; public int Room; public ArenaShape Shape; public Vec2 Chart; public GroundPatch Patch; public Vec3 Centre, Up; public float High;
            /// <summary>手在这里最多离球面多高：星球是天花板以内，壳里不越过球心（占位）。</summary>
            public float Most { get { return Shape.Outer ? Shape.Top - 0.05f : Shape.Radius * 0.9f; } }
            /// <summary>从球心朝 n 看过去、离球面 high 的那一点。</summary>
            public Vec3 Point(V3 n, float high) { return Centre + ToVec(n) * (Shape.Outer ? Shape.Radius + high : Shape.Radius - high); }
        }

        /// <summary>table：CurvedTable() 的结果；null（没有球面房间，或者手上是房间：房间按关卡的坐标挪）一律是平地。</summary>
        static Ground GroundAt(Vec3 p, RoomTable table)
        {
            var g = new Ground { Up = new Vec3(0f, 1f, 0f), High = p.Y };
            if (table == null) return g;
            var spot = table.ToRoom(p); g.Room = spot.Room;
            if (table.LevelSpace(spot.Room)) return g;
            g.Curved = true; g.Shape = table.Shape(spot.Room); g.Chart = spot.Pos; g.Patch = g.Shape.PatchAt(spot.Pos); g.Centre = table.Origin(spot.Room); g.Up = ToVec(g.Patch.Up); g.High = spot.Y;
            return g;
        }
        static Vec3 ToVec(V3 v) { return new Vec3(v.X, v.Y, v.Z); }
        static V3 ToV3(Vec3 v) { return new V3(v.X, v.Y, v.Z); }
        static Vec3 Cross(Vec3 a, Vec3 b) { return ToVec(V3.Cross(ToV3(a), ToV3(b))); }

        static bool IsRoom(EditItem it) { return it != null && it.Kind == EditKind.Room; }
        RoomTable GroundsFor(bool room) { return room ? null : CurvedTable(); }

        /// <summary>手在不在星球、壳上；room：手上举着的是房间（按关卡的坐标挪，不算在球面上）。</summary>
        public bool OnBall(Vec3 at, bool room) { return GroundAt(at, GroundsFor(room)).Curved; }
        public bool OnPlanet(Vec3 at) { var g = GroundAt(at, CurvedTable()); return g.Curved && g.Shape.Outer; }
        /// <summary>那里的“上”。</summary>
        public Vec3 UpAt(Vec3 at, bool room) { return GroundAt(at, GroundsFor(room)).Up; }
        /// <summary>离地面多高：球面上是离球面，平地上就是关卡的高度。</summary>
        public float HighAt(Vec3 at, bool room) { return GroundAt(at, GroundsFor(room)).High; }
        /// <summary>同一处，改成离地面 high 那么高。</summary>
        public Vec3 AtHeight(Vec3 at, float high, bool room) { return AtHeight(at, high, GroundsFor(room)); }
        static Vec3 AtHeight(Vec3 at, float high, RoomTable table)
        {
            var g = GroundAt(at, table);
            return g.Curved ? g.Point(g.Patch.N, Within(high, 0f, g.Most)) : new Vec3(at.X, high, at.Z);
        }

        // ---- 朝向跟着平移 ----

        /// <summary>把“上”从 a 转到 b 的最小的转法用到 v 上；正好上下颠倒时绕 right 转半圈。</summary>
        static Vec3 Swing(Vec3 v, Vec3 a, Vec3 b, Vec3 right)
        {
            float d = Vec3.Dot(a, b);
            if (d < -0.9999f) return right * (2f * Vec3.Dot(v, right)) - v;
            var s = a + b;
            return v - s * (Vec3.Dot(s, v) / (1f + d)) + b * (2f * Vec3.Dot(a, v));
        }
        /// <summary>贴回 up 的地面上、长度取 1：一步一步走，误差不会越积越多。</summary>
        static Vec3 Flatten(Vec3 v, Vec3 up) { v = v - up * Vec3.Dot(v, up); return v * (1f / Math.Max(v.Len, 1e-6f)); }

        /// <summary>手到 to 去，朝向跟着平移。到了平地上：就是关卡的前和右。</summary>
        public LevelHand Carried(LevelHand h, Vec3 to, bool room) { return Carried(h, to, GroundsFor(room)); }
        static LevelHand Carried(LevelHand h, Vec3 to, RoomTable table)
        {
            var b = GroundAt(to, table);
            if (!b.Curved) return LevelHand.On(to);
            Vec3 right = Cross(h.Up, h.Ahead);
            return new LevelHand { At = to, Ahead = Flatten(Swing(h.Ahead, h.Up, b.Up, right), b.Up), Facing = Flatten(Swing(h.Facing, h.Up, b.Up, right), b.Up), Up = b.Up };
        }

        /// <summary>从零件库新举起一件：长边朝画面（第 0 个视角）的右边；平地上就是关卡的右。</summary>
        public LevelHand Faced(LevelHand h, bool room) { h = Carried(h, h.At, room); h.Facing = Cross(UpAt(h.At, room), h.Ahead); return h; }

        /// <summary>手摆正：在球面底下的抬到球面上，高过天花板（壳里是快到球心）的压下来，正在球心的（刚摆上一个球）到星球的顶上、壳的底上。界面每帧问一次。</summary>
        public LevelHand Settled(LevelHand h, bool room)
        {
            var table = GroundsFor(room); var g = GroundAt(h.At, table);
            if (!g.Curved) return LevelHand.On(h.At);
            var to = h.At; float r = g.Shape.Radius;
            if ((h.At - g.Centre).Len < r * 0.05f) to = g.Point(new V3(0f, g.Shape.Outer ? 1f : -1f, 0f), 0f);
            else if (g.High < -1e-3f || g.High > g.Most + 1e-3f) to = AtHeight(h.At, g.High, table);
            else if ((h.Up - g.Up).Len < 1e-4f) return h;
            return Carried(h, to, table);
        }

        // ---- 走 ----

        /// <summary>
        /// 从第 view 个视角看，手往画面右边 right、往上 up、往画面里头 forward 米。平地上照 ByView，不出关卡；
        /// 球面上沿球面走（米数按地面量，一直往前就绕一圈回到原处），上下沿那里的“上”，自己不会走出这个球（要离开：点别处，或者 OffBall）。
        /// </summary>
        public LevelHand Moved(LevelHand h, int view, float right, float up, float forward, bool room)
        {
            var table = GroundsFor(room); var g = GroundAt(h.At, table);
            if (!g.Curved)
            {
                var by = Side ? new Vec3(right, 0f, 0f) : ByView(view, right, forward);
                return Settled(Carried(h, new Vec3(Within(h.At.X + by.X, 0f, Size), Within(h.At.Y + up, 0f, Size), Within(h.At.Z + by.Z, 0f, Size)), table), room);
            }
            if (right == 0f && up == 0f && forward == 0f) return h;
            h = Settled(h, room); g = GroundAt(h.At, table);
            double a = view * Math.PI / 4; float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
            Vec3 side = Cross(g.Up, h.Ahead), go = side * (right * c + forward * s) + h.Ahead * (forward * c - right * s);
            var n = g.Patch.Moved(Vec3.Dot(go, ToVec(g.Patch.E1)), Vec3.Dot(go, ToVec(g.Patch.E2))).N;
            return Carried(h, g.Point(n, Within(g.High + up, 0f, g.Most)), table);
        }

        /// <summary>
        /// 退出这个球的编辑，手回到平地上（STN-R153.2）：平地上有能放东西的，就到离球最近的那一件的顶上（rest 是那个顶多高）；没有，就到球旁边（范围以外一米，和球的最低处一样高，rest 是 NaN）——
        /// 先挑从第 view 个视角看过去靠近镜头的那一边（球在手的后面，两样都看得到），出了场地再依次是右、左、里头。都没有地方就不动。
        /// </summary>
        public LevelHand OffBall(LevelHand h, int view, out float rest)
        {
            rest = float.NaN; var table = CurvedTable(); var g = GroundAt(h.At, table); if (!g.Curved) return h;
            EditItem on = null; float near = float.MaxValue;
            foreach (var it in Items) { if (!Holds(it.Kind) || GroundAt(it.Pos, table).Curved) continue; float d = (it.Pos - g.Centre).Len; if (d < near) { near = d; on = it; } }
            if (on != null) { rest = TopOf(on, table); var top = Middle(on, table, false); return LevelHand.On(new Vec3(top.X, rest, top.Z)); }
            float away = (g.Shape.Outer ? g.Shape.Radius + g.Shape.Top : g.Shape.Radius * 1.4143f) + 1f, y = Math.Max(0f, g.Centre.Y - g.Shape.Radius);
            // 壳的范围是一个方盒子：斜着走要过了它的角才算出去
            foreach (var d in new[] { ByView(view, 0f, -1f), ByView(view, 1f, 0f), ByView(view, -1f, 0f), ByView(view, 0f, 1f) })
            {
                var p = new Vec3(g.Centre.X, y, g.Centre.Z) + d * (away / d.Len);
                if (InLevel(p) && !GroundAt(p, table).Curved) return LevelHand.On(p);
            }
            return h;
        }
        /// <summary>手跳到下一个星球、壳上（按摆的先后，最后一个之后回到第一个）：星球的顶上、壳的底上，贴着球面。没有别的球：不动，返回 null；不然返回那一间。</summary>
        public EditItem NextBall(ref LevelHand h)
        {
            var table = CurvedTable(); if (table == null) return null;
            int mine = table.RoomOfPoint(h.At), n = 0; EditItem first = null, next = null; if (table.LevelSpace(mine)) mine = 0;
            foreach (var it in Items)
            {
                if (it.Kind != EditKind.Room) continue;
                n++; if (!IsBall(it) || n == mine) continue;
                if (first == null) first = it;
                if (next == null && n > mine) next = it;
            }
            var to = next ?? first; if (to != null) h = Settled(LevelHand.On(to.Pos), false);
            return to;
        }
        bool InLevel(Vec3 p) { return p.X >= 0f && p.X <= Size && p.Z >= 0f && p.Z <= Size; }

        // ---- 举着、拿起来、再来一件 ----

        /// <summary>举着目录里第 piece 件、手在 hand：朝向从手的 Facing 算起再水平转 yaw 度。平地上和 Held(piece, 位置, …) 一样。</summary>
        public EditItem Held(int piece, LevelHand hand, float roll, float yaw) { return HeldAt(Make(piece, hand.At.X, hand.At.Y, hand.At.Z), hand, roll, yaw); }
        /// <summary>同上，拿起来的是第 id 件（手从 TakenUp 开始、yaw 从 YawOf 算起，不动就和原来一样）。</summary>
        public EditItem HeldAgain(int id, LevelHand hand, float roll, float yaw) { var it = Find(id); return it == null ? null : HeldAt(it.Copy(), hand, roll, yaw); }
        EditItem HeldAt(EditItem it, LevelHand hand, float roll, float yaw)
        {
            var g = GroundAt(hand.At, GroundsFor(IsRoom(it)));
            if (!g.Curved || !Heads(it.Kind)) return HeldAt(it, hand.At, roll, yaw);
            float from = (float)Math.Round(YawIn(g.Patch, ToV3(hand.Facing)), 3) + 0f;
            if (Tilts(it.Kind)) it.Roll = Angles.WrapDeg(roll);
            if (Faces(it.Kind)) { if (it.Id != 0 && it.Kind == EditKind.Mirror) it.YawOn = Angles.WrapDeg(it.YawOn + from); Face(it, from + yaw); }   // 摆好的镜子：通了以后的朝向也跟着平移
            else { Face(it, yaw); it.Yaw = from; }                                                                                                   // 别的（门、平台、陷阱、机关）：转 90 度是宽和深对调，朝向另外记
            MoveItem(it, hand.At.X, hand.At.Y, hand.At.Z, true, true, yaw);
            return it;
        }
        /// <summary>在球面上有自己的水平朝向的（STN-R153.3：玩家不用管它朝哪——手走到哪都不转，挨着、压在方块上就自己转成平行）。没有的：只画一个点的（起点、守卫……）、朝哪都一样的（钥匙、传送装置），和按两头定方向的（滑轨、磁条）。</summary>
        bool Heads(EditKind k)
        {
            if (Side) return false;
            switch (k)
            {
                case EditKind.Start: case EditKind.Goal: case EditKind.Checkpoint: case EditKind.Guard: case EditKind.GuardPatrol: case EditKind.Car: case EditKind.Room:
                case EditKind.Key: case EditKind.Teleporter: case EditKind.Rail: case EditKind.Magnet: return false;
                default: return true;
            }
        }

        /// <summary>把摆好的一件拿起来时手在哪、朝哪：在它的中心，Facing 是它现在的朝向（水平转从 YawOf 算起）。</summary>
        public LevelHand TakenUp(EditItem it, LevelHand h)
        {
            var table = GroundsFor(IsRoom(it)); h = Carried(h, Middle(it, table, false), table);
            var g = GroundAt(it.Pos, table);
            if (g.Curved) h.Facing = Flatten(ToVec(g.Patch.Turned(Heads(it.Kind) ? it.Yaw - YawOf(it) : 0f)), g.Up);
            return h;
        }

        /// <summary>刚摆上 it（手在 h、水平转了 yaw 度），再来一件时手在哪、朝哪：顺着它的朝向往右一个身位；球面上沿弧走，朝向跟着走。</summary>
        public LevelHand NextTo(EditItem it, LevelHand h, float yaw)
        {
            var table = GroundsFor(IsRoom(it)); var g = GroundAt(it.Pos, table);
            if (!g.Curved) return Carried(h, NextTo(it), table);
            var mid = Middle(it, table, false); bool heads = Heads(it.Kind);
            var next = GroundPatch.Make(g.Patch.N, g.Patch.Turned(heads ? it.Yaw : 0f), g.Patch.R, g.Patch.Outer).Moved(2f * it.HalfX, 0f);
            h = Carried(Carried(h, mid, table), g.Point(next.N, GroundAt(mid, table).High), table);
            if (heads) h.Facing = Flatten(ToVec(next.Turned(Faces(it.Kind) ? -yaw : 0f)), ToVec(next.Up));
            return h;
        }

        // ---- 球面上不能的 ----

        public const string NotHiddenOnBall = "a hidden block cannot be put on a planet or a shell yet";
        /// <summary>手上这一件为什么不能摆在这里（英文，界面翻）；能摆是 null。</summary>
        public string WhyNotHere(EditItem held) { return held != null && held.Kind == EditKind.Block && held.Hidden && OnBall(held.Pos, false) ? NotHiddenOnBall : null; }
        /// <summary>手在 at 时这一种能不能歪：球面上的方块不能（STN-R151.2）。</summary>
        public bool TiltsHere(EditKind k, Vec3 at) { return Tilts(k) && !(k == EditKind.Block && OnBall(at, false)); }
    }
}
