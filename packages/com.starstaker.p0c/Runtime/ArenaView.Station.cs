// 画面：空间站圆环中心的轮毂、推进器与辐条（V0.27.5，STN-R04），大窗框、顶上的框、星星（STN-R20），八角笼的护盾罩与门（STN-R31）。只是画面；全部是占位方块（美术以后再做）。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        static readonly Color StationHull = new Color(0.62f, 0.66f, 0.72f), StationEngine = new Color(0.30f, 0.34f, 0.42f), StationGlow = new Color(0.45f, 0.85f, 1f);
        const float HubRadius = 9f, HubOver = 12f, SpokeThick = 2.2f, EngineLen = 22f;   // 占位：轮毂半径、两端各伸出多少、辐条粗细、推进器多长

        /// <summary>
        /// 圆环的轴线上画一根轮毂（比两个圆环加起来长一截），一头是三台推进器；每个圆环在每道隔墙的位置各有一根辐条连到轮毂。
        /// 站在环里抬头，隔着顶看得到它们和对面的环（顶是透明的，占位）。位置都从 StationLayout 和圆筒的形状算。
        /// </summary>
        public void DrawStationCore(bool topDown)
        {
            if (terrain == null || topDown) return;   // 俯视：镜头在顶上，轮毂和辐条横在镜头和地面之间，挡住屋里（STN-R120.4；Unity 第二十一次查看）
            var shape = ShapeOf(Room);
            if (!IsStation(shape)) return;
            // 都用“地面坐标 + 高度”摆（Draw 会把它弯到圆筒里）：抬到离地 R 高就在轴线上；离地 R - d 高就是离轴线 d、朝着脚下那一处的方向
            float R = shape.Radius, hubLen = StationLayout.Width + HubOver * 2f;
            Draw(box, lit, Matrix4x4.TRS(new Vector3(0f, R, StationLayout.Width * 0.5f), Quaternion.identity, new Vector3(HubRadius * 2f, HubRadius * 2f, hubLen)), StationHull);
            // 推进器：轮毂的一头，三台绕着轴线排成一圈，喷口发亮
            float ez = StationLayout.Width + HubOver + EngineLen * 0.5f;
            for (int k = 0; k < 3; k++)
            {
                float u = k * StationLayout.Circ / 3f;
                Draw(box, lit, Matrix4x4.TRS(new Vector3(u, R - HubRadius * 0.9f, ez), Quaternion.identity, new Vector3(7f, 7f, EngineLen)), StationEngine);
                Draw(box, unlit, Matrix4x4.TRS(new Vector3(u, R - HubRadius * 0.9f, ez + EngineLen * 0.5f + 0.6f), Quaternion.identity, new Vector3(5f, 5f, 1.2f)), StationGlow);
            }
            // 辐条：每个圆环、每道隔墙的位置一根，从顶上方到轮毂
            float from = StationLayout.Ceiling + 1f, to = R - HubRadius;
            for (int ring = 0; ring < StationLayout.Rings; ring++)
                for (int k = 0; k < StationLayout.RoomsPerRing; k++)
                    Draw(box, lit, Matrix4x4.TRS(new Vector3(k * StationLayout.RoomLen, (from + to) * 0.5f, (StationLayout.RingMin(ring) + StationLayout.RingMax(ring)) * 0.5f), Quaternion.identity, new Vector3(SpokeThick, to - from, SpokeThick)), StationHull);
        }

        // ---------------------------------------------------------------- 大窗框与八角笼的栅栏（STN-R20）：建场地网格时调，和地面、墙一起弯到圆筒里
        const int WindowBay = 8;          // 占位：每隔几米一根竖框
        const float WindowSill = 0.8f, FrameThick = 0.5f;   // 占位：窗台多高、框多粗

        /// <summary>一格宽的一段窗框：矮窗台、顶上的横框，post 为 true 时再加一根到顶的竖框。中间空着，看得到外面。</summary>
        void AddWindowFrame(List<Vector3> v, List<Vector3> nrm, List<int> idx, int x, float z, bool post)
        {
            float top = StationLayout.Ceiling;
            AddBox(v, nrm, idx, new Vector3(x + 0.5f, WindowSill * 0.5f, z), new Vector3(1f, WindowSill, 1f));
            AddBox(v, nrm, idx, new Vector3(x + 0.5f, top - FrameThick * 0.5f, z), new Vector3(1f, FrameThick, 1f));
            if (post) AddBox(v, nrm, idx, new Vector3(x + 0.5f, top * 0.5f, z), new Vector3(FrameThick, top, FrameThick));
        }

        /// <summary>
        /// 两圈之间那一段里的一格：是墙格就不铺地面、不砌实墙——贴着房间或通道的那一面画窗框，其余的空着（那里是太空）。
        /// 返回 true：这一格已经处理了。通道里能走的格子返回 false，照常铺地面。
        /// </summary>
        bool StationWindowCell(List<Vector3> v, List<Vector3> nrm, List<int> idx, int x, int z)
        {
            if (!StationLayout.GapWallCell(x, z)) return false;
            bool byRoom = !StationLayout.GapWallCell(x, z - 1) || !StationLayout.GapWallCell(x, z + 1);     // 贴着某一圈的房间
            bool byPassage = !StationLayout.GapWallCell(x - 1, z) || !StationLayout.GapWallCell(x + 1, z);  // 贴着通道
            if (byRoom || byPassage) AddWindowFrame(v, nrm, idx, x, z + 0.5f, x % WindowBay == 0 || (byRoom && byPassage));
            return true;
        }

        /// <summary>顶：不封，只有框——每隔一段一根横跨圆环的梁，每个圆环的两边和正中各一道顺着圆环的梁。抬头看得到轮毂、辐条、对面的环和星星。</summary>
        void AddStationRoof(List<Vector3> v, List<Vector3> nrm, List<int> idx, int n)
        {
            float y = StationLayout.Ceiling + FrameThick * 0.5f;
            for (int ring = 0; ring < StationLayout.Rings; ring++)
            {
                float z0 = StationLayout.RingMin(ring), z1 = StationLayout.RingMax(ring);
                for (int x = 0; x < n; x++)
                {
                    if (x % WindowBay == 0) AddBox(v, nrm, idx, new Vector3(x + 0.5f, y, (z0 + z1) * 0.5f), new Vector3(FrameThick, FrameThick, z1 - z0));   // 轴向是直的，一根就行
                    foreach (float z in new[] { z0, (z0 + z1) * 0.5f, z1 }) AddBox(v, nrm, idx, new Vector3(x + 0.5f, y, z), new Vector3(1f, FrameThick, FrameThick));   // 顺着圆环的要一格一段，才弯得过去
                }
            }
        }

        Mesh stationShield, stationRoof;   // 八角笼的护盾、顶上的梁：各一张网格，建场地时一起建（BuildShell），每帧另画
        static readonly Color ShieldCol = new Color(0.35f, 0.85f, 1f);
        const float ShieldAlpha = 0.16f;   // 占位：护盾多透

        /// <summary>八角笼围栏的一格：一整块到顶的护盾板。规则上是一堵到顶的墙（攻击和人都过不去）；画成半透明的护盾罩，里外都看得清（STN-R31）。</summary>
        void AddCageShield(List<Vector3> v, List<Vector3> nrm, List<int> idx, int x, int z)
        {
            float top = StationLayout.Ceiling;
            AddBox(v, nrm, idx, new Vector3(x + 0.5f, top * 0.5f, z + 0.5f), new Vector3(1f, top, 1f));
        }

        /// <summary>
        /// 每帧：画八角笼的护盾（半透明）和顶上的梁。俯视时不画梁——镜头在梁上面，画了会挡住一条一条的画面（STN-R31）。
        /// </summary>
        public void DrawStationShell(bool topDown)
        {
            if (terrain == null || !IsStation(ShapeOf(Room))) return;
            if (!topDown && stationRoof != null) DrawRaw(stationRoof, lit, Matrix4x4.identity, RimCol);
            if (stationShield == null) return;
            float keep = Alpha; Alpha = ShieldAlpha;
            DrawRaw(stationShield, lit, Matrix4x4.identity, ShieldCol);
            Alpha = keep;
        }

        // ---------------------------------------------------------------- 每帧画的：星星、八角笼的门
        const int StarCount = 260;   // 占位
        static readonly Color GateRed = new Color(1f, 0.35f, 0.3f), GateBlue = new Color(0.35f, 0.6f, 1f), StarWhite = new Color(0.95f, 0.96f, 1f);

        /// <summary>
        /// 站外面的星星（STN-R20：看得到宇宙）：固定的一把小亮点，撒在离轴线 150 到 215 米的一圈上（镜头最远看 300 米）。
        /// 位置用“地面坐标 + 高度”写：离地 R - d 高就是离轴线 d。只是画面。
        /// </summary>
        public void DrawStationStars()
        {
            if (terrain == null) return;
            var shape = ShapeOf(Room);
            if (!IsStation(shape)) return;
            uint h = 2166136261u;
            for (int i = 0; i < StarCount; i++)
            {
                h = (h ^ (uint)i) * 16777619u; float a = (h >> 8 & 0xFFFF) / 65535f;
                h = (h ^ 0x9E3779B9u) * 16777619u; float b = (h >> 8 & 0xFFFF) / 65535f;
                h = (h ^ 0x85EBCA6Bu) * 16777619u; float c = (h >> 8 & 0xFFFF) / 65535f;
                float size = 0.5f + c * 1.1f;
                Draw(box, unlit, Matrix4x4.TRS(new Vector3(a * StationLayout.Circ, shape.Radius - (150f + c * 65f), -110f + b * (StationLayout.Width + 220f)), Quaternion.identity, new Vector3(size, size, size)), StarWhite);
            }
        }

        /// <summary>八角笼的两道门：门洞两边各一根发亮的门柱，红门红色、蓝门蓝色（位置从 StationLayout 算）。</summary>
        public void DrawStationCageGates()
        {
            if (terrain == null || !IsStation(ShapeOf(Room))) return;
            var m = StationLayout.CageMin; float midZ = m.Z + StationLayout.CageSize * 0.5f;
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? m.X - 0.5f : m.X + StationLayout.CageSize + 0.5f;
                foreach (float dz in new[] { -StationLayout.CageGateHalf - 0.5f, StationLayout.CageGateHalf + 0.5f })
                    Draw(box, unlit, Matrix4x4.TRS(new Vector3(x, 2.5f, midZ + dz), Quaternion.identity, new Vector3(0.6f, 5f, 0.6f)), side == 0 ? GateRed : GateBlue);
                Draw(box, unlit, Matrix4x4.TRS(new Vector3(x, 5.2f, midZ), Quaternion.identity, new Vector3(0.6f, 0.4f, StationLayout.CageGateHalf * 2f + 1.6f)), side == 0 ? GateRed : GateBlue);
            }
        }

        /// <summary>停在产区落点的运输船（占位方块：船身加驾驶舱，尺寸查 ZoneFort）。at 是船身中心脚下的地面或台面；yaw 是船身朝哪（弧度）。</summary>
        public void DrawParkedShip(Vector3 at, float yaw, bool muddy)
        {
            var turn = Matrix4x4.TRS(at, Quaternion.Euler(0f, -yaw * Mathf.Rad2Deg, 0f), Vector3.one);
            if (muddy)
            {
                // 落在沼泽森林里的（NPC-34）：船身下半截一圈泥浆色，顶上搭着几根树枝（占位）
                var mud = new Color(0.36f, 0.28f, 0.18f); var twig = new Color(0.25f, 0.38f, 0.20f);
                Draw(box, lit, turn * Matrix4x4.TRS(new Vector3(0f, 0.6f, 0f), Quaternion.identity, new Vector3(ZoneFort.ShipHalfLong * 2f + 0.3f, 1.2f, ZoneFort.ShipHalfWide * 2f + 0.3f)), mud);
                for (int k = -1; k <= 1; k++)
                    Draw(box, lit, turn * Matrix4x4.TRS(new Vector3(k * 3.5f, ZoneFort.ShipHeight + 0.15f, k * 0.8f), Quaternion.Euler(0f, 35f + k * 50f, 0f), new Vector3(3.2f, 0.25f, 0.3f)), twig);
            }
            Draw(box, lit, turn * Matrix4x4.TRS(new Vector3(0f, ZoneFort.ShipHeight * 0.5f, 0f), Quaternion.identity, new Vector3(ZoneFort.ShipHalfLong * 2f, ZoneFort.ShipHeight, ZoneFort.ShipHalfWide * 2f)), StationHull);
            Draw(box, lit, turn * Matrix4x4.TRS(new Vector3(ZoneFort.ShipHalfLong - 1.5f, ZoneFort.ShipHeight * 0.5f + 0.55f, 0f), Quaternion.identity, new Vector3(3f, ZoneFort.ShipHeight + 1.1f, 3.2f)), new Color(0.35f, 0.75f, 0.95f));
        }

        static readonly Color PadMark = new Color(0.98f, 0.85f, 0.25f);

        /// <summary>
        /// 港口的高台（STN-R40）：台面和斜坡两块，各按方块自己的三条轴画；台面上一圈方框加一个 H，是停机坪的标志（占位，贴在台面上薄薄一层）。
        /// </summary>
        void DrawPortDeck(FacilityRoom room, Matrix4x4 lean, Color col)
        {
            foreach (var q in room.Shell)
                Draw(box, lit, lean * Matrix4x4.TRS(new Vector3(q.Centre.X, q.Centre.Y, q.Centre.Z),
                    Quaternion.LookRotation(new Vector3(q.AxisZ.X, q.AxisZ.Y, q.AxisZ.Z), new Vector3(q.AxisY.X, q.AxisY.Y, q.AxisY.Z)), new Vector3(q.Half.X * 2f, q.Half.Y * 2f, q.Half.Z * 2f)), col);
            var deck = room.Shell[0];
            var frame = lean * Matrix4x4.TRS(new Vector3(deck.Centre.X, room.DeckY + 0.03f, deck.Centre.Z),
                Quaternion.LookRotation(new Vector3(deck.AxisZ.X, deck.AxisZ.Y, deck.AxisZ.Z), new Vector3(deck.AxisY.X, deck.AxisY.Y, deck.AxisY.Z)), Vector3.one);
            float r = Mathf.Min(deck.Half.X, deck.Half.Z) - 0.8f, w = 0.35f, h = r * 0.45f;
            // 方框
            Draw(box, unlit, frame * Matrix4x4.TRS(new Vector3(0f, 0f, r), Quaternion.identity, new Vector3(r * 2f + w, 0.04f, w)), PadMark);
            Draw(box, unlit, frame * Matrix4x4.TRS(new Vector3(0f, 0f, -r), Quaternion.identity, new Vector3(r * 2f + w, 0.04f, w)), PadMark);
            Draw(box, unlit, frame * Matrix4x4.TRS(new Vector3(r, 0f, 0f), Quaternion.identity, new Vector3(w, 0.04f, r * 2f + w)), PadMark);
            Draw(box, unlit, frame * Matrix4x4.TRS(new Vector3(-r, 0f, 0f), Quaternion.identity, new Vector3(w, 0.04f, r * 2f + w)), PadMark);
            // H
            Draw(box, unlit, frame * Matrix4x4.TRS(new Vector3(-h * 0.6f, 0f, 0f), Quaternion.identity, new Vector3(w, 0.04f, h * 2f)), PadMark);
            Draw(box, unlit, frame * Matrix4x4.TRS(new Vector3(h * 0.6f, 0f, 0f), Quaternion.identity, new Vector3(w, 0.04f, h * 2f)), PadMark);
            Draw(box, unlit, frame * Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(h * 1.2f, 0.04f, w)), PadMark);
        }

        /// <summary>这个圆筒是不是空间站（按尺寸认：一圈多长、多宽和 StationLayout 一样）。</summary>
        static bool IsStation(ArenaShape shape) { return shape.Shell && !shape.Sphere && shape.Circ == StationLayout.Circ && shape.Width == StationLayout.Width; }

        /// <summary>全息影像里的一颗（指挥室的星图，P0cApp.StarMap.cs）：发光、半透明；flat 是贴着水平面的圆片（轨道上的点），否则是一个矮圆柱（从下面抬头看是圆的）。位置是“地面坐标 + 高度”。</summary>
        public void DrawHolo(Vector3 chart, float diameter, Color c, float alpha, bool flat)
        {
            float keep = Alpha; Alpha = alpha;
            Draw(flat ? disc : cyl, unlit, Matrix4x4.TRS(chart, Quaternion.identity, new Vector3(diameter, flat ? 1f : diameter * 0.6f, diameter)), c);
            Alpha = keep;
        }

        const float PropSlice = 2f;   // 沿圆环方向长的摆设切成这么宽的一片一片画：一整块平的放在弯的地面上两头会翘起来

        /// <summary>各房间先摆好的东西（StationProps.All）：照表一件一件画成方块；发亮的（屏幕、灯）用不受光的材质。</summary>
        public void DrawStationProps()
        {
            if (terrain == null || !IsStation(ShapeOf(Room))) return;
            var all = StationProps.All;
            for (int i = 0; i < all.Length; i++)
            {
                var p = all[i]; var c = p.Centre;
                var col = new Color(p.R, p.G, p.B);
                int slices = Mathf.Max(1, Mathf.CeilToInt(p.HalfAlong * 2f / PropSlice));
                float wide = p.HalfAlong * 2f / slices;
                for (int k = 0; k < slices; k++)
                {
                    float u = c.X - p.HalfAlong + wide * (k + 0.5f);
                    Draw(box, p.Glow ? unlit : lit, Matrix4x4.TRS(new Vector3(u, p.Lift + p.Height * 0.5f, c.Z), Quaternion.identity, new Vector3(wide, p.Height, p.HalfBack * 2f)), col);
                }
            }
        }
    }
}
