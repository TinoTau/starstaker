// 空间站各房间先摆好的东西（V0.27.5 第二步，STN-R03、R09、R10、R14）：一张表，全部是占位方块。
// 模拟里：挡人的物件把脚下的格子标成墙（Terrain.Station.cs）；客户端：照这张表一件一件画（ArenaView.Station.cs）。
// “功能物件”（柜台、停着的运输船、指挥台……）位置固定，以后的家具画布不能覆盖它们（STN-R19）；其余的是装饰，可以被覆盖。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>走到功能物件跟前能做什么。只有 Ship（上运输船离站，STN-R06）现在接了；银行、拍卖行到后面几步接；其余先没有功能。</summary>
    public enum StationUse : byte { None = 0, Ship = 1, Bank = 2, Auction = 3, StarMap = 4, RobotWorks = 6, Storage = 7, RobotBox = 8, PodBay = 9, BlueprintEdit = 10, BlueprintTest = 11, Challenge = 12, Leisure = 13, WeaponBench = 14, NecklaceBench = 15, GearBench = 16, TrialBox = 17, ZoneDesk = 18, Assembly = 19, Ops = 20, Squad = 21 }
    // Storage：公共大厅的储物箱，站在旁边才能换装备（STN-R25；只管换装备，TPL-R136）。RobotBox：机器人制造中心里的制造箱，造好的机器人放在里面；PodBay：旁边一只空的运兵舱，编组用（TPL-R136、R137）
    // WeaponBench、NecklaceBench、GearBench：装备制造中心制作区的三张台子——主武器台、项链台、装备台（TPL-R147）；站在哪一张跟前造哪一类，也能在那里换装（“做完以后选择直接穿上”）；存取仓库不行，只在储物箱（TPL-R158）
    // TrialBox：装备制造中心试验区边上的试验箱——领临时装备、点肉鸽等级、收藏一身（TPL-R149、R156）；也是能换装的地方（TPL-R158：连着仓库，直接拿自己的装备配装）
    // ZoneDesk：银行里单独的一个产区管理柜台（STN-R67.2“在银行，单独一个柜台，可以管理所有自己的产区”）
    // Ops：指挥室指挥席前面的两个操作台（STN-R113“pve对局和产区PvP……双船接到空间站指挥台上”）：开主动 PvE、产区 PvP、双船。Squad：公共大厅八角笼旁的战术小队报名台（STN-R113）
    // Assembly：蓝图试验场、内部世界安保测试房间（STN-R145）正中的拼装台（STN-R61、R85、R86）：站在它跟前举起、旋转、拼上，拼的东西摆在台子正中（Assembly.cs）
    // BlueprintEdit、BlueprintTest：蓝图试验场两头的蓝图台（编辑）和试验台（测试）；Challenge：内部世界安保测试房间的操作台；Leisure：休闲街的入口（TPL-R140、R141）

    /// <summary>一件摆设：在哪一圈哪一间；中心相对房间中心的位置（Along 沿圆环、Back 朝“背墙”——背离另一个圆环的那一面）；半长、半宽、高；颜色；挡不挡人；是不是功能物件。</summary>
    public struct StationProp
    {
        public string Name; public int Ring, Room;
        public float Along, Back, HalfAlong, HalfBack, Height, Lift;   // Lift：底离地多高（挂在墙上的屏幕、悬着的灯）
        public float R, G, B;
        public bool Solid, Functional, Glow; public StationUse Use;

        /// <summary>中心在圆筒地面坐标里的位置。</summary>
        public Vec2 Centre { get { var c = StationLayout.Centre(Ring, Room); return new Vec2(c.X + Along, c.Z + (Ring == 0 ? -Back : Back)); } }
    }

    public static class StationProps
    {
        public static readonly StationProp[] All = Build();

        public const float Reach = 3f;   // 占位：离功能物件的边多近算“走到跟前”（模拟里换装备、客户端的提示都用这一个数）

        /// <summary>p 是不是站在某一种功能物件跟前。</summary>
        public static bool Near(Vec2 p, StationUse use) { int i = UsableNear(p, Reach); return i >= 0 && All[i].Use == use; }

        /// <summary>是不是装备制造中心的三张台子之一。</summary>
        public static bool IsGearBench(StationUse use) { return use >= StationUse.WeaponBench && use <= StationUse.GearBench; }

        /// <summary>p 是不是站在能换装的功能物件跟前：公共大厅的储物箱（STN-R25），装备制造中心的一张台子（TPL-R147：造出来的可以“直接穿上”），或者试验箱（TPL-R158）。</summary>
        public static bool NearGearSpot(Vec2 p) { int i = UsableNear(p, Reach); return i >= 0 && (All[i].Use == StationUse.Storage || All[i].Use == StationUse.TrialBox || IsGearBench(All[i].Use)); }

        /// <summary>离 p 最近、够得着（边缘 reach 米以内）的那件能用的功能物件；没有返回 -1。</summary>
        public static int UsableNear(Vec2 p, float reach)
        {
            int best = -1; float bestD = float.MaxValue;
            for (int i = 0; i < All.Length; i++)
            {
                if (All[i].Use == StationUse.None) continue;
                var c = All[i].Centre;
                float dx = Math.Max(0f, Math.Abs(p.X - c.X) - All[i].HalfAlong), dz = Math.Max(0f, Math.Abs(p.Z - c.Z) - All[i].HalfBack);
                float d = dx * dx + dz * dz;
                if (d <= reach * reach && d < bestD) { best = i; bestD = d; }
            }
            return best;
        }

        // ---------------------------------------------------------------- 下面是表
        static List<StationProp> list; static int ring, room;
        static bool exact;   // true：这一间的位置按现在的房间尺寸写的，不再往外挪（公共大厅）
        const float GrowAlong = (StationLayout.RoomLen - 80f) * 0.5f, GrowBack = (StationLayout.RingWidth - 60f) * 0.5f;
        static void In(int r, int k) { ring = r; room = k; exact = false; }
        static StationProp P(string name, float along, float back, float halfAlong, float halfBack, float height, float r, float g, float b)
        {
            // 表里的位置是按 80×60 的房间写的；房间加大以后（STN-R21），靠两头、靠两边墙的东西跟着墙往外挪，房间中间的不动
            if (!exact) { if (Math.Abs(along) >= 30f) along += Math.Sign(along) * GrowAlong; if (Math.Abs(back) >= 20f) back += Math.Sign(back) * GrowBack; }
            return new StationProp { Name = name, Ring = ring, Room = room, Along = along, Back = back, HalfAlong = halfAlong, HalfBack = halfBack, Height = height, R = r, G = g, B = b };
        }
        static void Deco(string name, float along, float back, float ha, float hb, float h, float r, float g, float b) { list.Add(P(name, along, back, ha, hb, h, r, g, b)); }
        static void Block(string name, float along, float back, float ha, float hb, float h, float r, float g, float b) { var p = P(name, along, back, ha, hb, h, r, g, b); p.Solid = true; list.Add(p); }
        static void Fixed(string name, StationUse use, float along, float back, float ha, float hb, float h, float r, float g, float b) { var p = P(name, along, back, ha, hb, h, r, g, b); p.Solid = true; p.Functional = true; p.Use = use; list.Add(p); }
        static void Screen(string name, StationUse use, float along, float back, float ha, float h, float lift, float r, float g, float b) { var p = P(name, along, back, ha, 0.3f, h, r, g, b); p.Lift = lift; p.Functional = true; p.Glow = true; p.Use = use; list.Add(p); }
        /// <summary>占位的 NPC（一人高的方块）的名字：客户端按名字把它们画得和摆设不一样可以用，测试也认它。</summary>
        public const string TellerName = "bank teller", AuctioneerName = "auctioneer", ZoneDeskName = "zone desk";
        /// <summary>左右对称的一对（沿圆环的方向一正一负）。</summary>
        static void Pair(Action<float> one, float along) { one(along); one(-along); }

        /// <summary>房间正中的拼装台：两间房一样大、一样的位置（STN-R145）。</summary>
        static void Pad() { Fixed(AssemblyPad.Name, StationUse.Assembly, 0f, 6f, 3f, 3f, AssemblyPad.Height, 0.40f, 0.45f, 0.55f); }

        static StationProp[] Build()
        {
            list = new List<StationProp>();

            // ---- 机库（STN-R14：空旷，停得下多艘运输船）：四个停机位各一艘船，靠四角；中间和通往门洞、通道的路都空着 ----
            In(0, 0);
            foreach (float back in new[] { 16f, -16f })
                Pair(a =>
                {
                    Deco("landing pad", a, back, 10f, 7f, 0.08f, 0.85f, 0.75f, 0.25f);
                    Fixed("transport ship", StationUse.Ship, a, back, 7f, 3.5f, 4.5f, 0.55f, 0.62f, 0.72f);
                    Deco("ship cockpit", a + (a > 0 ? -5.5f : 5.5f), back, 1.5f, 1.6f, 5.6f, 0.35f, 0.75f, 0.95f);
                }, 24f);
            Pair(a => Block("cargo crates", a, 27f, 3f, 1.5f, 2.2f, 0.60f, 0.45f, 0.28f), 6f);
            Pair(a => Block("fuel tank", a, -27f, 2f, 2f, 3.5f, 0.75f, 0.35f, 0.30f), 37f);
            Pair(a => Deco("guide lights", a, 0f, 0.3f, 12f, 0.12f, 0.45f, 0.95f, 0.6f), 9f);

            // ---- 公共大厅（STN-R09、R21；HUB-07）：正中是八角笼（一圈到顶的围栏，StationLayout 的 Cage 那一段）；围栏外面一圈走道；
            //      两条长边的走道外面是看台，看台上方各一块大屏记分板；房间两头是公共空间：吧台、成组的桌凳、沙发。门洞到红门蓝门、去第二圈的通道都留着路 ----
            In(0, 1); exact = true;
            Deco("octagon floor", 0f, 0f, 24f, 24f, 0.06f, 0.42f, 0.30f, 0.30f);
            foreach (float back in new[] { 1f, -1f })
            {
                // 看台：两级，前低后高；正中留 10 米（一边是去第二圈的通道，另一边对称着留）
                Pair(a => Block("spectator stand front", a, back * 33f, 9f, 1.5f, 1.2f, 0.52f, 0.54f, 0.62f), 14f);
                Pair(a => Block("spectator stand back", a, back * 37f, 9f, 2.5f, 2.6f, 0.46f, 0.48f, 0.56f), 14f);
                Screen("scoreboard", StationUse.None, 0f, back * 39.2f, 14f, 6f, 7.5f, 0.95f, 0.85f, 0.35f);
            }
            // 储物箱（STN-R25）：公共空间里，红门那一头靠窗一侧；站在它跟前才能换装备（功能物件，固定）
            Fixed("storage box", StationUse.Storage, -27.5f, 33f, 1.5f, 1.5f, 1.4f, 0.62f, 0.45f, 0.25f);
            // 战术小队报名台（STN-R113“战术小队接到八角笼房间”）：和储物箱对称，蓝门那一头靠窗一侧
            Fixed("squad terminal", StationUse.Squad, 27.5f, 33f, 1.2f, 1.2f, 1.6f, 0.85f, 0.35f, 0.30f);
            // 两头的公共空间：靠隔墙一条吧台、吧台前的高脚凳、成组的桌凳、角上的沙发
            foreach (float back in new[] { 20f, -20f })
            {
                Pair(a => Block("bar counter", a, back, 1.2f, 8f, 1.2f, 0.55f, 0.36f, 0.22f), 45f);
                Pair(a => Deco("bar stools", a, back, 0.4f, 7f, 0.7f, 0.40f, 0.30f, 0.25f), 42.6f);
                Pair(a => Block("sofa", a, back * 1.8f, 6f, 1.2f, 0.9f, 0.62f, 0.30f, 0.34f), 40f);
            }
            foreach (float back in new[] { 10f, 19f, 28f, -10f, -19f, -28f })
                foreach (float along in new[] { 33f, 39f })
                    Pair(a => { Block("bar table", a, back, 0.9f, 0.9f, 0.9f, 0.70f, 0.55f, 0.38f); Deco("bar stools", a, back + 1.9f, 1.4f, 0.4f, 0.6f, 0.40f, 0.30f, 0.25f); }, along);

            // ---- 银行（STN-R07；STN-R58：在第二圈，对着机库）：一排柜台、背墙正中的金库大门、两侧的保险箱墙、等候的长椅 ----
            In(1, 0);
            Pair(a => Block("teller counter", a, 14f, 9f, 1.2f, 1.25f, 0.50f, 0.40f, 0.28f), 14f);
            // 银行职员（TPL-R143“都用占位方块替代NPC，玩家使用交互键与NPC互动，打开UI”）：一人高的方块，站在柜台前面；走到跟前用交互键打开银行
            Pair(a => Fixed(TellerName, StationUse.Bank, a, 14f - 1.2f - 0.7f, 0.4f, 0.4f, 1.8f, 0.95f, 0.80f, 0.30f), 14f);
            // 产区管理柜台（STN-R67.2）：两排柜台中间、金库大门前面单独的一张，颜色和银行柜台不一样；走到跟前用交互键打开产区管理
            Fixed(ZoneDeskName, StationUse.ZoneDesk, 0f, 14f, 3f, 1.2f, 1.25f, 0.30f, 0.62f, 0.45f);
            Block("vault door", 0f, 28f, 6f, 1.2f, 7f, 0.78f, 0.74f, 0.55f);
            Pair(a => Block("deposit boxes", a, 27f, 9f, 1.5f, 5f, 0.52f, 0.56f, 0.62f), 26f);
            foreach (float back in new[] { -6f, -14f })
                Pair(a => Block("waiting bench", a, back, 5f, 0.7f, 0.55f, 0.45f, 0.35f, 0.30f), 16f);
            Pair(a => Block("pillar", a, 8f, 1f, 1f, 9f, 0.80f, 0.78f, 0.70f), 30f);   // 让开门洞正对着的那 8 米（r506）

            // ---- 拍卖行（STN-R08；STN-R58：在第二圈，对着指挥室）：拍卖台、背后的成交价大屏、两侧的询价柜台、货样展台、一排排座位 ----
            In(1, 4);
            Block("auction podium", 0f, 18f, 4f, 2.5f, 1.6f, 0.60f, 0.30f, 0.30f);
            // 拍卖师（TPL-R143）：一人高的方块，拍卖台前面一位、两侧四个询价柜台靠房间里面的那一侧各一位；走到跟前用交互键打开拍卖行
            Fixed(AuctioneerName, StationUse.Auction, 0f, 18f - 2.5f - 0.7f, 0.4f, 0.4f, 1.8f, 0.95f, 0.45f, 0.75f);
            Screen("price board", StationUse.None, 0f, 29f, 16f, 6f, 4f, 0.40f, 0.90f, 0.75f);
            foreach (float back in new[] { 10f, -10f })   // 两头各让开门洞正对着的那 8 米（r506：原来靠背墙的那一个伸进了门洞前面）
            {
                Pair(a => Block("auction counter", a, back, 1.5f, 5f, 1.25f, 0.50f, 0.40f, 0.28f), 32f);
                Pair(a => Fixed(AuctioneerName, StationUse.Auction, a, back, 0.4f, 0.4f, 1.8f, 0.95f, 0.45f, 0.75f), 30.1f);   // 30.1：和柜台一样跟着墙往外挪（P 里 30 米以外的才挪），落在柜台靠里一侧 1.9 米
            }
            Pair(a => Block("sample stand", a, 22f, 2f, 2f, 1.4f, 0.70f, 0.66f, 0.50f), 16f);
            foreach (float back in new[] { 6f, 2f, -2f })
                Pair(a => Block("seats", a, back, 7f, 0.7f, 0.6f, 0.38f, 0.34f, 0.44f), 14f);

            // ---- 指挥室（STN-R10、R17）：正前方的大屏幕（以后放星图），中间的指挥席，前面两个操作台，两侧和后排的工作站，围栏 ----
            In(0, 4);
            Screen("main viewscreen", StationUse.StarMap, 0f, 29f, 20f, 9f, 3f, 0.30f, 0.55f, 0.95f);
            Fixed("command chair", StationUse.StarMap, 0f, 4f, 1.3f, 1.3f, 1.5f, 0.75f, 0.30f, 0.28f);
            Pair(a => Fixed("helm console", StationUse.Ops, a, 10f, 2.2f, 1.2f, 1.1f, 0.35f, 0.40f, 0.52f), 4.5f);   // 作战台（STN-R113）：出击去打 PvE、产区 PvP、双船
            foreach (float back in new[] { 16f, 7f, -7f })
                Pair(a => Block("side station", a, back, 1.3f, 3f, 1.3f, 0.35f, 0.40f, 0.52f), 26f);
            Pair(a => Block("rear station", a, -14f, 4.5f, 1.2f, 1.3f, 0.35f, 0.40f, 0.52f), 13f);
            Pair(a => Deco("railing", a, -5f, 0.2f, 6f, 1f, 0.80f, 0.80f, 0.85f), 7.5f);

            // ---- 装备制造中心（STN-R18；TPL-R147“制作区是三个台子，主武器，项链，装备”）：房间中间偏背墙一侧一排三张台子（占位方块，固定的功能物件）；
            //      背墙正中的熔炉、两边的素材架是摆设。靠窗的那三分之一留给试验区（TPL-R148、R149） ----
            In(1, 2);
            Block("forge furnace", 0f, 24f, 5f, 3f, 5f, 0.80f, 0.40f, 0.20f);
            Fixed("main weapon bench", StationUse.WeaponBench, -14f, 10f, 3f, 1.2f, 1.1f, 0.80f, 0.35f, 0.30f);
            Fixed("necklace bench", StationUse.NecklaceBench, 0f, 10f, 3f, 1.2f, 1.1f, 0.90f, 0.78f, 0.35f);
            Fixed("gear bench", StationUse.GearBench, 14f, 10f, 3f, 1.2f, 1.1f, 0.35f, 0.60f, 0.85f);
            Pair(a => Block("material rack", a, 27f, 7f, 1.3f, 4f, 0.45f, 0.50f, 0.42f), 26f);
            // 试验区（TPL-R149）：靠通道那一面三分之一的长条，地上一层颜色标出范围（不挡人）；试验箱在它边上、房间里这一侧（位置按现在的房间尺寸写）
            exact = true;
            { Vec2 c = StationLayout.Centre(1, 2), a0 = StationLayout.TrialMin, a1 = StationLayout.TrialMax;
              Deco("trial floor", (a0.X + a1.X) * 0.5f - c.X, (a0.Z + 0.5f + a1.Z) * 0.5f - c.Z, (a1.X - a0.X) * 0.5f, (a1.Z - a0.Z - 0.5f) * 0.5f, 0.05f, 0.55f, 0.30f, 0.30f);   // 贴墙那一边留半米（摆设不伸到墙里）
              Fixed("trial box", StationUse.TrialBox, -10f, a1.Z + 4f - c.Z, 1.5f, 1.2f, 1.4f, 0.85f, 0.35f, 0.75f); }

            // ---- 机器人制造中心（STN-R18）：装配架（造机器人、买修理包）、制造箱（造好的机器人）、一只空的运兵舱（编组），再是停放架、传送带、零件箱 ----
            In(1, 3);
            Fixed("assembly gantry", StationUse.RobotWorks, 0f, 20f, 8f, 3f, 6f, 0.60f, 0.62f, 0.30f);
            Fixed("robot box", StationUse.RobotBox, -12f, 6f, 1.5f, 1.5f, 1.4f, 0.62f, 0.45f, 0.25f);          // 制造箱：和储物箱一个样子的箱子（占位）
            Fixed("empty drop pod", StationUse.PodBay, 12f, 6f, 2f, 2f, 3.2f, 0.45f, 0.55f, 0.70f);            // 空的运兵舱（占位）
            Pair(a => Block("robot rack", a, 26f, 8f, 1.6f, 3f, 0.42f, 0.46f, 0.54f), 26f);
            Pair(a => Block("conveyor", a, 10f, 1.2f, 7f, 0.9f, 0.30f, 0.32f, 0.36f), 24f);
            Pair(a => Block("parts crates", a, -18f, 2.5f, 2f, 1.8f, 0.60f, 0.45f, 0.28f), 30f);

            // ---- 内部世界安保测试房间（TPL-R140；STN-R145“一个操作台，中间是建造区，和建筑载具的建造区一样”）：正中的拼装台拼横版、箱庭关卡，房间一头一台操作台试玩自己的、挑战别人的，两侧各一排看关卡的屏幕 ----
            In(0, 2); exact = true;
            Fixed("level console", StationUse.Challenge, 40f, 14f, 3f, 3f, 2.6f, 0.30f, 0.75f, 0.85f);   // 和蓝图试验场的试验台一样大、一样的位置（STN-R146.2“尽量使用蓝图拼装建筑的房间的设定”）
            Pad();
            Pair(a => Block("level screen", a, 34f, 7f, 0.6f, 5f, 0.20f, 0.45f, 0.60f), 18f);

            // ---- 蓝图试验场（TPL-R141“把蓝图编辑器的编辑和测试放在房间两头”）：一头是蓝图台（编辑），另一头是试验台（测试），中间空着 ----
            In(0, 3); exact = true;
            Fixed("blueprint desk", StationUse.BlueprintEdit, -40f, 14f, 3f, 1.5f, 1.2f, 0.25f, 0.50f, 0.90f);
            Fixed("blueprint test rig", StationUse.BlueprintTest, 40f, 14f, 3f, 3f, 2.6f, 0.90f, 0.60f, 0.25f);
            // 拼装台（STN-R86.1“只拼在大厅中央”）：大厅正中稍往里的一块矮台子（往通道那一侧的路空着，EntryOf）；人围着它拼，拼的东西摆在台面正中。挡人：人走不进正在拼的东西里
            Pad();

            // ---- 休闲街（TPL-R140：休闲街小游戏）：正中靠背墙一道入口，两侧是六个场所的门面（占位：只是色块，进去以后才是小游戏） ----
            In(1, 1); exact = true;
            Fixed("leisure street gate", StationUse.Leisure, 0f, 22f, 4f, 1f, 4.5f, 0.95f, 0.80f, 0.35f);
            float[][] fronts = { new[] { 0.75f, 0.45f, 0.25f }, new[] { 0.65f, 0.20f, 0.25f }, new[] { 0.25f, 0.55f, 0.80f }, new[] { 0.35f, 0.65f, 0.35f }, new[] { 0.85f, 0.75f, 0.35f }, new[] { 0.40f, 0.30f, 0.55f } };
            for (int i = 0; i < fronts.Length; i++) Block("venue front", (i < 3 ? -1f : 1f) * (14f + (i % 3) * 13f), 35f, 6f, 2f, 6f, fronts[i][0], fronts[i][1], fronts[i][2]);

            var all = list.ToArray(); list = null;
            return all;
        }
    }
}
