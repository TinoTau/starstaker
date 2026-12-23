// 星系空间站的布局（V0.27.5，STN-R01 至 R05、R18；房间的排法 STN-R58）：两个并排的圆环，每个圆环五等分成五间房。数只有这一处；
// 模拟里的墙（Terrain.Station.cs）、规则集（Rules.Sets.cs 的 Station）、客户端画的轮毂与房间名字都查这张表。全部是占位，可调。
using System;

namespace StarStaker.Sim
{
    /// <summary>空间站的一间房是干什么的。Security 是内部世界安保测试房间、Blueprint 是蓝图试验场、Leisure 是休闲街（STN-R58；里面放什么 TPL-R140、R141）。</summary>
    public enum StationRoomKind : byte { Hangar = 0, Hall = 1, Bank = 2, Auction = 3, Bridge = 4, Forge = 5, RobotWorks = 6, Security = 7, Blueprint = 8, Leisure = 9 }

    public static class StationLayout
    {
        /// <summary>规则集的名字。地形模板的名字是它加上八角笼里用的那张掩体模板，如 "station:staggered"（TemplateOf、CageTemplate）。</summary>
        public const string Name = "station";

        /// <summary>空间站的地形模板名字：笼子里用公共八角笼的哪一张掩体模板（MAP-02）。</summary>
        public static string TemplateOf(string cageTemplate) { return Name + ":" + cageTemplate; }
        public static bool IsTemplate(string template) { return template != null && template.StartsWith(Name + ":", StringComparison.Ordinal); }
        public static string CageTemplate(string template) { return template.Substring(Name.Length + 1); }

        public const int RoomsPerRing = 5, Rings = 2;
        public const float RoomLen = 100f;     // 一间房沿圆环多长：八角笼宽 48 米，放在公共大厅正中，四周还要有走道、看台和公共空间（STN-R02、R21）
        public const float RingWidth = 80f;    // 一个圆环的轴向宽度
        public const float Gap = 10f;          // 两个圆环之间的那一段：只有通道的位置走得过去
        public const float Circ = RoomLen * RoomsPerRing;                  // 一圈 500 米，半径约 80 米
        public const float Width = RingWidth * Rings + Gap * (Rings - 1);  // 模拟里是一个圆筒壳体：第一圈、通道段、第二圈
        public const float Ceiling = 16f;      // 顶高：脚底最高到这里
        public const int WallThick = 2;        // 隔墙厚几格
        public const float DoorHalf = 4f;      // 门洞、通道的半宽

        /// <summary>
        /// 每个圆环上五间房的种类，沿圆环依次；第二圈的第 k 间正对着第一圈的第 k 间（STN-R58，用户 2026-12-19）。
        /// 第一圈：指挥室隔壁是机库，机库隔壁是公共大厅，再是内部世界安保测试房间、蓝图试验场，蓝图试验场隔壁又是指挥室。
        /// 第二圈：拍卖行对着指挥室，隔壁是银行（对着机库），再是休闲街、装备制造中心、机器人制造中心，机器人制造中心隔壁又是拍卖行。
        /// </summary>
        static readonly StationRoomKind[][] kinds =
        {
            new[] { StationRoomKind.Hangar, StationRoomKind.Hall, StationRoomKind.Security, StationRoomKind.Blueprint, StationRoomKind.Bridge },
            new[] { StationRoomKind.Bank, StationRoomKind.Leisure, StationRoomKind.Forge, StationRoomKind.RobotWorks, StationRoomKind.Auction },
        };

        static readonly string[] names = { "hangar", "public hall", "bank", "auction house", "command bridge", "gear forge", "robot works", "inner-world security test room", "blueprint proving ground", "leisure street" };
        static readonly string[] namesZh = { "机库", "公共大厅", "银行", "拍卖行", "指挥室", "装备制造中心", "机器人制造中心", "内部世界安保测试房间", "蓝图试验场", "休闲街" };
        public static string NameOf(StationRoomKind k, bool zh) { return (zh ? namesZh : names)[(int)k]; }

        /// <summary>第 ring 圈的第 k 间是什么房。</summary>
        public static StationRoomKind KindOf(int ring, int k) { return kinds[ring][((k % RoomsPerRing) + RoomsPerRing) % RoomsPerRing]; }

        /// <summary>
        /// 进站时直接出现在某一间房里的位置（从编辑器、内部关卡、休闲街回来，回到出去的那一间；TPL-R141）：
        /// 房间正中往通向另一圈的通道那一侧 34 米——每间房从正中到通道的那条线都是空的。
        /// </summary>
        public static Vec2 EntryOf(StationRoomKind kind)
        {
            for (int ring = 0; ring < Rings; ring++)
                for (int k = 0; k < RoomsPerRing; k++)
                    if (kinds[ring][k] == kind) { var c = Centre(ring, k); return new Vec2(c.X, c.Z + (ring == 0 ? 1f : -1f) * (RingWidth * 0.5f - 6f)); }
            throw new ArgumentException("the station has no " + kind + " room");
        }

        /// <summary>第 ring 圈在轴向上从哪到哪。</summary>
        public static float RingMin(int ring) { return ring * (RingWidth + Gap); }
        public static float RingMax(int ring) { return RingMin(ring) + RingWidth; }

        /// <summary>第 ring 圈第 k 间房的中心（圆筒的地面坐标：X 沿圆环、Z 沿轴向）。</summary>
        public static Vec2 Centre(int ring, int k) { return new Vec2(k * RoomLen + RoomLen * 0.5f, RingMin(ring) + RingWidth * 0.5f); }

        /// <summary>地面坐标 p 在哪一圈、哪一间；在两圈之间的通道里返回 false。</summary>
        public static bool RoomAt(Vec2 p, out int ring, out int k)
        {
            float u = p.X % Circ; if (u < 0f) u += Circ;
            k = Math.Min(RoomsPerRing - 1, (int)(u / RoomLen));
            for (ring = 0; ring < Rings; ring++) if (p.Z >= RingMin(ring) && p.Z < RingMax(ring)) return true;
            ring = -1; return false;
        }

        /// <summary>两点在同一间房里（有一点在通道里就不算）。</summary>
        public static bool SameRoom(Vec2 a, Vec2 b)
        {
            int r1, k1, r2, k2;
            return RoomAt(a, out r1, out k1) && RoomAt(b, out r2, out k2) && r1 == r2 && k1 == k2;
        }

        /// <summary>轴向位置 z（格子）在不在两圈之间的那一段里。</summary>
        public static bool InGap(int z)
        {
            for (int ring = 0; ring + 1 < Rings; ring++) if (z >= (int)RingMax(ring) && z < (int)RingMin(ring + 1)) return true;
            return false;
        }

        /// <summary>这一格是不是两圈之间那一段里的墙：那一段是实心的，只在每间房正对着隔壁圈的地方留一条通道（x 可以超出一圈，会绕回来）。</summary>
        public static bool GapWallCell(int x, int z)
        {
            if (!InGap(z)) return false;
            int len = (int)RoomLen, door = (int)DoorHalf, along = ((x % len) + len) % len;
            return along < len / 2 - door || along >= len / 2 + door;
        }

        // ---------------------------------------------------------------- 公共大厅里的八角笼（STN-R09、R15；规则照 ARE-01 至 14）
        /// <summary>阵营：站里的人平时都是访客（谁也伤不到谁，STN-R16）；从红门、蓝门走进八角笼就成了红方、蓝方，出来又是访客。</summary>
        public const int Visitors = 0, Red = 1, Blue = 2;
        public const int CageSeats = 4;        // 每方最多几人（ARE-02）
        public const float CageSize = 48f;     // 八角笼多宽（ARE；尺寸是占位）
        public const float CageGateHalf = 3f;  // 红门、蓝门的半宽

        /// <summary>八角笼那 48 米见方的一块的左下角（地面坐标）：公共大厅的正中。</summary>
        public static Vec2 CageMin { get { var c = Centre(0, 1); return new Vec2(c.X - CageSize * 0.5f, c.Z - CageSize * 0.5f); } }

        /// <summary>笼子自己坐标里的一格（0 到 47）在不在八角形外面。和 Terrain.OutsideOctagon 是同一个式子（按格子中心）。</summary>
        static bool OutsideOctagon(int cx, int cz)
        {
            float c = CageSize * 0.5f, a = c - 0.5f, dx = Math.Abs(cx + 0.5f - c), dz = Math.Abs(cz + 0.5f - c);
            return dx > a || dz > a || dx + dz > a * 1.41421354f;
        }

        static bool CageInside(int x, int z) { var m = CageMin; return !OutsideOctagon(x - (int)m.X, z - (int)m.Z); }

        /// <summary>地面坐标 p 在不在八角笼里面（按它脚下那一格算，和围栏的格子对得上）。</summary>
        public static bool InCage(Vec2 p) { return CageInside((int)Math.Floor(p.X), (int)Math.Floor(p.Z)); }

        /// <summary>
        /// 算不算“进了笼子”：在八角形里面，或者正站在红门、蓝门的门洞里（围栏那一圈上留出来的那几格）。
        /// 门洞也算：门里面紧挨着的就是那一方的安全区，访客进不了别人的安全区，所以得在门洞里就换成那一方。
        /// </summary>
        public static bool InCageOrGate(Vec2 p)
        {
            int x = (int)Math.Floor(p.X), z = (int)Math.Floor(p.Z);
            if (CageInside(x, z)) return true;
            return !CageWallCell(x, z) && (CageInside(x - 1, z) || CageInside(x + 1, z));
        }

        /// <summary>这一格是不是八角笼的围栏：紧贴着八角形外面的那一圈格子（直边上的在 48 米见方之外一格）；红门（靠机库那一侧）和蓝门（对面）留着不围。</summary>
        public static bool CageWallCell(int x, int z)
        {
            if (CageInside(x, z)) return false;
            if (Math.Abs(z + 0.5f - (CageMin.Z + CageSize * 0.5f)) < CageGateHalf) return false;   // 两道门都在笼子宽度的正中，正对着房间两头的门洞
            return CageInside(x - 1, z) || CageInside(x + 1, z) || CageInside(x, z - 1) || CageInside(x, z + 1);
        }

        /// <summary>笼子里的一格（地面坐标）在笼子自己的 48×48 里是哪一格；不在八角形里面返回 false。铺掩体模板时用。</summary>
        public static bool CageCell(int x, int z, out int lx, out int lz) { var m = CageMin; lx = x - (int)m.X; lz = z - (int)m.Z; return !OutsideOctagon(lx, lz); }
        /// <summary>某一方的门外面一步的地方（笼子满员时把人挡回这里）。</summary>
        public static Vec2 CageDoorstep(int faction) { var m = CageMin; return new Vec2(faction == Red ? m.X - 1.5f : m.X + CageSize + 1.5f, m.Z + 24f); }

        // ---------------------------------------------------------------- 装备制造中心的试验区（TPL-R147 至 R150、R160、R161；模拟在 Simulation.StationTrial.cs）
        /// <summary>试验区里的对手：一头 3 台 PvP 临时机器人，另一头 3 只首领（TPL-R148、R150）。</summary>
        public const int TrialRobots = 3, TrialBosses = 3, TrialDummies = TrialRobots + TrialBosses;
        static int ForgeRoom { get { return Array.IndexOf(kinds[1], StationRoomKind.Forge); } }
        /// <summary>
        /// 试验区那一条（地面坐标，左下角和右上角）：装备制造中心靠窗的一边——朝另一圈、有通道口的那一面——三分之一宽的长条，沿圆环占满整间房
        /// （TPL-R149“试验区就是一个长条，靠窗的一边1/3个房间”）。
        /// </summary>
        public static Vec2 TrialMin { get { return new Vec2(ForgeRoom * RoomLen + WallThick - 1, RingMin(1)); } }
        public static Vec2 TrialMax { get { return new Vec2((ForgeRoom + 1) * RoomLen - 1, RingMin(1) + (float)Math.Floor(RingWidth / 3f)); } }
        /// <summary>地面坐标 p 在不在试验区里。</summary>
        public static bool InTrial(Vec2 p) { Vec2 a = TrialMin, b = TrialMax; return p.X >= a.X && p.X < b.X && p.Z >= a.Z && p.Z < b.Z; }
        /// <summary>试验区的正中：踩进去的人被送到这里（TPL-R149“玩家踩进去以后就被传送到试验区的正中间”）。</summary>
        public static Vec2 TrialCentre { get { Vec2 a = TrialMin, b = TrialMax; return new Vec2((a.X + b.X) * 0.5f, (a.Z + b.Z) * 0.5f); } }
        /// <summary>试验区外面、紧挨着它正中的一点（房间里那一侧）：在试验区里倒下的人在这里起来。</summary>
        public static Vec2 TrialExit { get { return new Vec2(TrialCentre.X, TrialMax.Z + 3f); } }
        /// <summary>第 k 个对手站在哪（占位）：0 到 2 是机器人，在沿圆环靠前的那一头排成一排；3 到 5 是首领，在另一头，隔得开一些。</summary>
        public static Vec2 TrialPost(int k)
        {
            bool boss = k >= TrialRobots; int j = boss ? k - TrialRobots : k;
            return new Vec2(boss ? TrialMax.X - 12f : TrialMin.X + 10f, TrialCentre.Z + (j - 1) * (boss ? 7.5f : 5f));
        }

        /// <summary>进站出现在哪：指挥室里，指挥席后面的空地上（STN-R30：进入游戏以后直接出现在指挥室）。</summary>
        public static Vec2 Arrival { get { var c = Centre(0, Array.IndexOf(kinds[0], StationRoomKind.Bridge)); return new Vec2(c.X, c.Z + 9f); } }
    }
}
