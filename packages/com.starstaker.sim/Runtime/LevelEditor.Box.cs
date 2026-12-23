// 关卡编辑器：在台子上拼箱庭（STN-R142）——每一件怎么转、此刻占着的长方体、点画面点到哪里手就放到哪里、手下面离多高、再来一件往哪摆。
// 横版也走这里的 Body（斜着的方块点得准）；画面和按钮在客户端（P0cApp.AssemblyLevel.cs）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class LevelEditor
    {
        // ---- 怎么转（箱庭；STN-R142.3） ----

        /// <summary>水平朝向可以是任意角度的：方块、地板、墙，发射器、镜子（ARC-R138）。横版里没有水平朝向。</summary>
        public bool Faces(EditKind k) { return !Side && (k == EditKind.Block || k == EditKind.Emitter || k == EditKind.Mirror); }
        /// <summary>水平只能一次转 90 度的（左右、前后的宽对调，Turn90）：门、平台、陷阱，房间和终点区。</summary>
        public bool Quarters(EditKind k) { return !Side && (k == EditKind.Door || k == EditKind.Platform || k == EditKind.Hazard || k == EditKind.Spikes || IsArea(k)); }
        /// <summary>能歪的：横版里就是能转的那几种；箱庭里气流只朝上、射击装置自己瞄人（ARC-R138），不能转。</summary>
        public bool Tilts(EditKind k) { return Side ? Turns(k) : Faces(k); }

        /// <summary>水平转一下以后的朝向：45 度一档、fine 是 5 度一档；只能转 90 度的一律 90 度；转不了的不变。</summary>
        public float TurnedYaw(EditKind k, float yaw, bool fine, bool back)
        {
            if (Quarters(k)) return Angles.WrapDeg(yaw + (back ? -90f : 90f));
            return Faces(k) ? Turned(yaw, fine, back) : yaw;
        }
        /// <summary>拿起这一件时，手上的水平朝向从多少算起（只能转 90 度的从 0 算起：它现在的样子）。</summary>
        public float YawOf(EditItem it) { return Faces(it.Kind) ? it.Yaw : 0f; }

        /// <summary>把手上的水平朝向用到还没摆的这一件上。</summary>
        void Face(EditItem it, float yaw)
        {
            if (Faces(it.Kind)) { it.Yaw = Angles.WrapDeg(yaw); if (it.Kind == EditKind.Mirror && it.Id == 0) it.YawOn = it.Yaw; }   // 新的镜子：通了以后只换歪的角度，朝向先一样，要改再单独改
            else if (Quarters(it.Kind) && Math.Abs(Math.Round(yaw / 90f)) % 2 == 1) SwapWide(it);
        }
        static void SwapWide(EditItem it) { float t = it.HalfX; it.HalfX = it.HalfZ; it.HalfZ = t; }

        // ---- 占着的地方 ----

        /// <summary>这一件的中心在关卡里的哪里（底放在地上的，沿那里的“上”升半个高度）；far：有两头的，另一头。</summary>
        public Vec3 Middle(EditItem it, bool far = false) { return Middle(it, CurvedTable(), far); }
        /// <summary>同上；table 是 CurvedTable() 的结果。</summary>
        public static Vec3 Middle(EditItem it, RoomTable table, bool far)
        {
            if (!far) return BodyCentre(it, table);
            if (!it.Bottom) return it.PosB;
            var g = GroundAt(it.PosB, table);
            return g.Curved ? g.Point(g.Patch.N, g.High + it.HalfY) : new Vec3(it.PosB.X, it.PosB.Y + it.HalfY, it.PosB.Z);
        }

        /// <summary>这一件此刻占着的长方体（转过的方块、镜子是转过的；球面上的按那一处的“上”立着）；least：每个方向的半宽至少按多少算；far：有两头的，另一头。</summary>
        public Solid Body(EditItem it, float least = 1e-3f, bool far = false) { return Body(it, CurvedTable(), least, far); }
        /// <summary>同上；table 是 CurvedTable() 的结果（一次问很多件时只建一次）。</summary>
        public Solid Body(EditItem it, RoomTable table, float least, bool far)
        {
            var at = Middle(it, table, far); var half = new Vec3(Math.Max(it.HalfX, least), Math.Max(it.HalfY, least), Math.Max(DepthOf(it), least));
            bool turns = BoxTurns(it.Kind); var g = GroundAt(far ? it.PosB : it.Pos, IsRoom(it) ? null : table);
            var b = Solid.Turned(at, half, turns || (g.Curved && Heads(it.Kind) && !Faces(it.Kind)) ? it.Yaw : 0f, 0f, turns ? it.Roll : 0f);
            return g.Curved ? b.Stood(at, ToVec(g.Patch.E1), g.Up, ToVec(g.Patch.E2)) : b;
        }

        /// <summary>这一件的中心离它最低的那一点多高（沿那里的“上”量；歪着的方块比半个高度多）；空着手是 0。</summary>
        public float HalfTall(EditItem it) { if (it == null) return 0f; var table = CurvedTable(); return Reach(Body(it, table, 1e-3f, false), GroundAt(it.Pos, IsRoom(it) ? null : table).Up); }

        /// <summary>上面能放东西的：方块、门、平台（水也算）、箱子。</summary>
        static bool Holds(EditKind k) { return IsSolid(k) || k == EditKind.Platform || k == EditKind.Crate; }

        /// <summary>一条线最先碰到的、上面能放东西的：On 是哪一件；On 是 null、Hit 是真就是星球、壳的球面。T 是在线上的哪里。</summary>
        struct Touch { public bool Hit; public EditItem On; public float T; }

        /// <summary>
        /// 从 from 沿 dir 最先碰到的、上面能放东西的那一件，或者球面；skip 是手上那一件原来的编号（不算它自己）；room：手上是房间，只看平地上的；
        /// seen：是从镜头看过去（壳朝着镜头的那一半上面的东西不算，和画的一样）。
        /// </summary>
        Touch SurfaceAt(Vec3 from, Vec3 dir, int skip, RoomTable table, bool room, bool seen, bool[] gone = null)
        {
            var hit = new Touch { T = float.MaxValue };
            if (!room) { hit.T = NearestBall(from, dir, table, gone); hit.Hit = hit.T < float.MaxValue; }
            foreach (var it in Items)
            {
                if (!Holds(it.Kind) || (skip != 0 && it.Id == skip) || (room && GroundAt(it.Pos, table).Curved) || (seen && Covers(it, table, from, false, gone))) continue;
                float d;
                if (Hits(it, table, 1e-3f, false, from, dir, hit.T, out d) && d < hit.T) hit = new Touch { Hit = true, On = it, T = d };
            }
            return hit;
        }

        // ---- 点画面 ----

        /// <summary>
        /// 箱庭里点画面（从 from 沿 dir 的一条线），手该到哪里（举着的那一件的中心；held 是 null 就是点到的那一点）：
        /// 点到东西的顶、球面，就放在那上面（rest 记下那个顶多高；球面上是离球面多高）；点到侧面，高度不变、水平贴着那一面；点空处，在手现在的高度 hand 上过去
        /// （手在球面上：那么高的一个球面上过去；连那个球面也没碰到，就到球外面的平地上）。点在天上返回 false。gone：哪些球挡着手、没有画（InTheWay）。
        /// </summary>
        public bool Tapped(Vec3 from, Vec3 dir, EditItem held, Vec3 hand, out Vec3 at, ref float rest, bool[] gone = null)
        {
            bool room = IsRoom(held); var table = CurvedTable(); var ground = GroundAt(hand, room ? null : table);
            var hit = SurfaceAt(from, dir, held != null ? held.Id : 0, table, room, true, gone);
            if (!hit.Hit) { if (!TappedEmpty(from, dir, ground, room ? null : table, out at)) return false; }
            else if (hit.On == null || GroundAt(hit.On.Pos, table).Curved) { at = TappedBall(hit.On, from + dir * hit.T, held, ground, table, ref rest); return true; }
            else
            {
                Vec3 p = from + dir * hit.T; var on = Body(hit.On, table, 1e-3f, false); var n = NormalAt(on, p);
                if (n.Y > 0.5f) { rest = p.Y; at = new Vec3(p.X, p.Y + HalfTall(held), p.Z); return true; }
                float flat = (float)Math.Sqrt(n.X * n.X + n.Z * n.Z), reach = 0f;
                if (flat > 1e-3f) { n = new Vec3(n.X / flat, 0f, n.Z / flat); if (held != null) reach = Reach(BodyAt(held, table, new Vec3(0f, 1f, 0f)), n); } else n = default(Vec3);
                at = new Vec3(p.X + n.X * reach, ground.Curved ? on.Min.Y + HalfTall(held) : ground.High, p.Z + n.Z * reach);   // 手从球面上过来：和那一件的底一样平
            }
            var now = GroundAt(at, room ? null : table);
            if (now.Curved != ground.Curved || now.Room != ground.Room && now.Curved) rest = float.NaN;   // 换了一种地面：原来的高度对不上了
            return true;
        }
        /// <summary>同上，只给手的高度（没有星球、壳的关卡）。</summary>
        public bool Tapped(Vec3 from, Vec3 dir, EditItem held, float hand, out Vec3 at, ref float rest) { return Tapped(from, dir, held, new Vec3(0f, hand, 0f), out at, ref rest); }

        /// <summary>长方体面上的一点在哪个面上：那个面朝外的方向。</summary>
        static Vec3 NormalAt(Solid b, Vec3 p)
        {
            var l = b.ToLocal(p); float x = Math.Abs(l.X) - b.Half.X, y = Math.Abs(l.Y) - b.Half.Y, z = Math.Abs(l.Z) - b.Half.Z;
            return y >= x && y >= z ? b.AxisY * (l.Y < 0f ? -1f : 1f) : x >= z ? b.AxisX * (l.X < 0f ? -1f : 1f) : b.AxisZ * (l.Z < 0f ? -1f : 1f);
        }
        /// <summary>长方体沿 n 这个方向从中心伸出去多远。</summary>
        static float Reach(Solid b, Vec3 n) { return Math.Abs(Vec3.Dot(b.AxisX, n)) * b.Half.X + Math.Abs(Vec3.Dot(b.AxisY, n)) * b.Half.Y + Math.Abs(Vec3.Dot(b.AxisZ, n)) * b.Half.Z; }

        // ---- 手下面、再来一件 ----

        /// <summary>手（at）下面（沿那里的“上”往回看）落在多高：最先碰到的那个顶；球面上下面什么都没有就是球面（0），平地上是 floor（台面）。held：手上那一件，不算它自己。</summary>
        public float Under(Vec3 at, EditItem held, float floor)
        {
            bool room = IsRoom(held); var table = CurvedTable(); var g = GroundAt(at, room ? null : table);
            var hit = SurfaceAt(at, g.Up * -1f, held != null ? held.Id : 0, table, room, false);
            return hit.Hit ? hit.On == null && g.Curved ? 0f : g.High - hit.T : g.Curved ? 0f : Math.Min(floor, at.Y);
        }

        /// <summary>举着 held、手在 at：埋在上面能放东西的那几样里的话，该举到多高的那个顶上（一层埋着一层就到最上面那层；球面上是离球面多高）；没埋着是 NaN。</summary>
        public float Buried(Vec3 at, EditItem held)
        {
            bool room = IsRoom(held); var table = CurvedTable(); var g = GroundAt(at, room ? null : table);
            float half = HalfTall(held), y = g.High + half;
            for (int k = 0; k <= Items.Count; k++)
            {
                var hit = SurfaceAt(AtHeight(at, y, room ? null : table), g.Up * -1f, held != null ? held.Id : 0, table, room, false);
                if (hit.On == null) return float.NaN;
                if (hit.T > 0f) return y - hit.T > g.High - half + 1e-3f ? y - hit.T : float.NaN;
                y = TopOf(hit.On, table) + 0.01f;   // 从它里面开始的：到它上面再往下看
                if (g.Curved && y > g.Most) return float.NaN;
            }
            return float.NaN;
        }

        /// <summary>刚摆上 it，再来一件时手在哪：顺着它的朝向往右一个身位，高度不变（一排接着摆）。</summary>
        public static Vec3 NextTo(EditItem it)
        {
            double y = it.Yaw * Math.PI / 180;
            return new Vec3(it.Pos.X + 2f * it.HalfX * (float)Math.Cos(y), it.CentreY, it.Pos.Z - 2f * it.HalfX * (float)Math.Sin(y));
        }

        // ---- 视角 ----

        public const int Views = 8;   // 转视角 45 度一档（ARC-R137）
        /// <summary>
        /// 按画面的方向挪手：从第 view 个视角（每个 45 度）看，往画面右边、往画面里头各 right、forward 米，在关卡里是左右、前后各多少。
        /// 斜着看的时候左右、前后各走满一步：方向不变，位置还落在 0.25 米的格子上。
        /// </summary>
        public static Vec3 ByView(int view, float right, float forward)
        {
            double a = view * Math.PI / 4; int s = Math.Sign(Math.Round(Math.Sin(a), 3)), c = Math.Sign(Math.Round(Math.Cos(a), 3));
            return new Vec3(right * c + forward * s, 0f, forward * c - right * s);
        }
    }
}
