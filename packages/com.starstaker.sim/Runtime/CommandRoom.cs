// 指挥室（ARC-R350 至 R373，用户 2026-12-14）。
//
// 依据（用户原话见设计文档 V0.27.4 第一百三十三至一百三十八节）：
//   ARC-R354：指挥室是堡垒里一间单独的房间，不是内部世界；己方玩家通过入口进入；敌方玩家无法进入或者渗透。
//   ARC-R350、R351：复活点在指挥室里，复活在里面，走出来才到外面。ARC-R352：全部指挥室被毁就不能复活。
//   STN-R80（2026-12-21）：一座堡垒可以有几间指挥室（加建出来的），每一间都是全功能；“指挥室还在不在”问的是“还有任何一间”。取代 ARC-R355“一座堡垒只需要一个”。
//   ARC-R370：室内不把外面屏蔽掉——像帐篷一样敞开的大门，屋外的景色和单位仍然能从屋内看到。
//   ARC-R371：进屋时视角拉近、人物变小，看起来就是房间相对变大了。ARC-R372：敌方的攻击打不进来。
//   ARC-R356、R368、R369、R373：从走出大门算 30 秒无敌（只有出生、复活后第一次）；无敌期间不能攻击；离开指挥室附近就没了，回来也不再给。
//
// 做法：指挥室就是外面世界里它自己这一块建筑。挡人的不再是一整块，而是它的壳——四面墙加屋顶，朝它自己 +x 的那一面中间留着大门（建造者转它就是改门的朝向）。
// 屋里是同一个房间、同一套坐标，所以屋里屋外互相看得见。己方玩家本人走得进去；别的单位（土著、机器人、载具、敌方玩家）被挡在门外。
// 在屋里的己方玩家：变小（半径、速度按 Scale），只能走路；敌方看不到、打不到（与身体留在外面去了内部世界的人同一条：Simulation.Untouchable）。
using System;

namespace StarStaker.Sim
{
    /// <summary>指挥室的壳、室内几处的位置与进出的数值（ARC-R361：先用占位布局，美术以后定）。全部是占位。</summary>
    public sealed class CommandRoomRules
    {
        public float Scale = 1f / 3f;                 // ARC-R371：在屋里人变成原来的这么多（半径、速度都按它）；画面拉近同样的倍数
        public float WallThick = 0.5f, RoofThick = 0.3f;
        public float DoorPorch = 0.5f;                // 大门外沿往外这么远以内（正对着门洞的那一条）人就已经是小个子：比人的半径大一点，顶到门口的墙就能变小走进去（占位）
        public float DoorClear = 1f;                  // 大门里侧这么深（与门洞一样宽）要空着，不能摆家具（STN-R129，占位）
        public float DoorHalfWidth = 1.25f;           // 大门的半宽（在 +x 那一面的正中，与墙一样高）
        // 室内几处的位置：指挥室自己的坐标（中心是 0，x 朝大门），单位米
        public float RespawnX = 0.6f, RespawnZ = 0f;    // 复活点
        public float BoxX = 0.6f, BoxZ = -1.7f;           // 储物箱
        public float BoxReach = 0.8f;                     // 离储物箱这么近才能换装、存素材
        public float PortalX = -2.0f, PortalGapX = 0.7f, PortalSpanZ = 1.6f;   // 传送门靠背面的墙排成两列：第一列的 x、两列隔多远、最两头的 z（太靠墙的那一排俯视时被近处的墙挡住，Unity 里看过）
        public float PortalReach = 0.25f;                 // 站在传送门上：离它的中心不超过这么远
        public float PortalPower = 5f;                    // 每扇绑了载具的传送门耗这么多电（ARC-R366）
        public float PortalLanding = 3f;                  // 传送过去落在载具周围这么远以内
        public float RespawnSpread = 0.5f;            // 几个人同时复活时散开这么远
        public float SafeSec = 30f;                   // ARC-R356：出生、复活后第一次走出大门的无敌时间（期间不能攻击，ARC-R368）
        public float SafeRadius = 8f;                 // ARC-R356“离开指挥室附近”：离大门超过这么远就不再无敌
    }

    /// <summary>
    /// 一座功能设施的室内（ARC-R358：“其他设施也是一样，都需要一个入口，己方玩家可以随时进入设施”；2026-12-14 18:35：“其他设施把大门做出来就行，内部可以先空着”）。
    /// 每座功能设施都是这样一间：挡人的是它的壳（三面整墙、大门两侧的两段、屋顶），朝它自己 +x 的那一面中间留着大门。指挥室是其中放了复活点、储物箱、传送门的那一间。
    /// </summary>
    public sealed class FacilityRoom
    {
        public int Part, Building;      // 堡垒方块体里的第几块、第几栋建筑
        public FacilityKind Kind;
        public Solid Box;               // 整块的外形（朝向、大小都从它取）
        public Solid[] Shell;           // 挡人的壳；屋顶是最后一块
        public float InX, InZ;          // 室内净空的半长、半宽（墙里面）
        public float DoorHalf, Porch;   // 大门的半宽；大门外沿往外多远以内算“大门口”
        public Vec2 Door, DoorOut;      // 大门正中（墙厚的中间）、门外一步远
        /// <summary>屋里的摆设（玩家摆的家具有实体，挡人：STN-R129；Blocks 是挡人的那几块）：玩家给这座设施摆了家具就是那些（ARC-R445、R446），没摆的是种类表里固定的那几件（ARC-R382）。</summary>
        public FacilityProp[] Props = new FacilityProp[0];
        public Solid[] Blocks = new Solid[0];
        /// <summary>这间屋此刻浮在空中（ARC-R398）；浮着的屋子按高度分里外：脚底在地板以下的（从底下走过的人）不算在这间屋里。落在地面上的屋子不看高度（原样）。</summary>
        public bool Aloft; public float FloorY, TopY;
        public bool Level(float y) { return !Aloft || (y > FloorY - 0.6f && y < TopY); }

        /// <summary>这间屋自己的坐标里的一点（x 朝大门、z 朝左右）换成地面坐标。</summary>
        public Vec2 Point(float lx, float lz) { return new Vec2(Box.Centre.X + Box.AxisX.X * lx + Box.AxisZ.X * lz, Box.Centre.Z + Box.AxisX.Z * lx + Box.AxisZ.Z * lz); }
        void Local(Vec2 p, out float lx, out float lz)
        {
            float dx = p.X - Box.Centre.X, dz = p.Z - Box.Centre.Z;
            lx = dx * Box.AxisX.X + dz * Box.AxisX.Z; lz = dx * Box.AxisZ.X + dz * Box.AxisZ.Z;
        }
        /// <summary>在不在屋里（墙里面的净空；门洞不算）。</summary>
        public bool Holds(Vec2 p) { if (Open) return false; float lx, lz; Local(p, out lx, out lz); return Math.Abs(lx) < InX && Math.Abs(lz) < InZ; }
        /// <summary>
        /// 这座设施不是屋子，是一座露天的高台（港口，STN-R40）：没有墙、没有门、没有“屋里”——Holds、AtDoor 永远是 false。
        /// Shell 是台面和斜坡两块；DeckY 是台面的高度；DeckHalfX 是台面沿自己 x 的半长（台面中心在自己坐标的 DeckX 处，斜坡在 +x 那一头）。
        /// </summary>
        public bool Open; public float DeckY, DeckX, DeckHalfX;
        /// <summary>平面位置在不在台面的正上方（不算斜坡）。</summary>
        public bool OverDeck(Vec2 p) { float lx, lz; Local(p, out lx, out lz); return Open && Math.Abs(lx - DeckX) <= DeckHalfX && Math.Abs(lz) <= Box.Half.Z; }
        /// <summary>在不在这座高台上（台面或斜坡上，脚不低于台面往下 below 米）。</summary>
        public bool OnDeck(Vec2 p, float y, float below) { float lx, lz; Local(p, out lx, out lz); return Open && Math.Abs(lx) <= Box.Half.X && Math.Abs(lz) <= Box.Half.Z && y >= DeckY - below; }
        /// <summary>半径 r 的身体站在 p 会不会碰到这间屋占的那块地（里面、墙、门洞）。</summary>
        public bool Touches(Vec2 p, float r) { float lx, lz; Local(p, out lx, out lz); return Math.Abs(lx) < Box.Half.X + r && Math.Abs(lz) < Box.Half.Z + r; }
        /// <summary>在不在大门口：门洞里（那一段墙厚），或者大门外沿往外 Porch 以内、正对着门洞。</summary>
        public bool AtDoor(Vec2 p) { if (Open) return false; float lx, lz; Local(p, out lx, out lz); return lx >= InX && lx < Box.Half.X + Porch && Math.Abs(lz) < DoorHalf; }
    }

    public sealed partial class Terrain
    {
        /// <summary>堡垒里每座功能设施的室内（没有堡垒、没有设施是空的）；FortRoomOfPart[i]：第 i 块方块体是哪一间，不是设施是 -1。</summary>
        public FacilityRoom[] FortRooms = new FacilityRoom[0];
        public int[] FortRoomOfPart = new int[0];
        /// <summary>
        /// 堡垒里给玩家用的每一间指挥室（FortRooms 里的编号，按堡垒方块体的先后）；没有堡垒、没有指挥室是空的。土著的指挥室不给玩家用（TPL-R55），不在里面。
        /// 一座堡垒可以有不止一间（加建出来的），每一间都是全功能：复活点、储物箱、传送门、屋里缩小和安全、走出大门的无敌（STN-R80，取代 ARC-R355“只需要一个”）。
        /// 下面带 n 的都是“第 n 间指挥室”（这张表里的序号）。
        /// </summary>
        public int[] CommandRooms = new int[0];
        int[] commandOfRoom = new int[0];   // FortRooms 里的第 k 间是第几间指挥室；不是指挥室是 -1
        CommandRoomRules commandRules;

        public bool HasCommandRoom { get { return CommandRooms.Length > 0; } }
        public FacilityRoom CommandRoomOf(int n) { return FortRooms[CommandRooms[n]]; }
        public int CommandBuildingOf(int n) { return FortRooms[CommandRooms[n]].Building; }
        /// <summary>第 n 间指挥室还在（没被打成废墟）：进得去、能在里面复活。</summary>
        public bool CommandAlive(int n) { return FortBuildingAlive(CommandBuildingOf(n)); }
        /// <summary>还有任何一间指挥室在（STN-R80：问“指挥室还在不在”的地方都是问这一句）。</summary>
        public bool CommandRoomOpen { get { for (int n = 0; n < CommandRooms.Length; n++) if (CommandAlive(n)) return true; return false; } }
        /// <summary>FortRooms 里的第 fortRoom 间是第几间指挥室；不是指挥室（或 -1）是 -1。</summary>
        public int CommandIndex(int fortRoom) { return (uint)fortRoom < (uint)commandOfRoom.Length ? commandOfRoom[fortRoom] : -1; }
        /// <summary>第 b 栋建筑是不是一间指挥室。</summary>
        public bool IsCommandBuilding(int b) { for (int n = 0; n < CommandRooms.Length; n++) if (CommandBuildingOf(n) == b) return true; return false; }
        /// <summary>复活在哪一间：想要的那一间还在就是它；不在（或没选过，传 0）退到还在的序号最小的一间；一间都不在是 -1（STN-R80）。</summary>
        public int CommandToSpawn(int wanted)
        {
            if ((uint)wanted < (uint)CommandRooms.Length && CommandAlive(wanted)) return wanted;
            for (int n = 0; n < CommandRooms.Length; n++) if (CommandAlive(n)) return n;
            return -1;
        }
        public float CommandScale { get { return commandRules.Scale; } }
        public float CommandSafeSec { get { return SafeZonesEnded ? 0f : commandRules.SafeSec; } }   // 决战以后走出指挥室不再给无敌（EndSafeZones）

        /// <summary>第 n 间指挥室自己的坐标里的一点（x 朝大门、z 朝左右）换成地面坐标；复活点、储物箱。</summary>
        public Vec2 CommandPoint(int n, float lx, float lz) { return CommandRoomOf(n).Point(lx, lz); }
        public Vec2 CommandRespawn(int n) { return CommandPoint(n, commandRules.RespawnX, commandRules.RespawnZ); }
        public Vec2 CommandBox(int n) { return CommandPoint(n, commandRules.BoxX, commandRules.BoxZ); }

        void ClearFortRooms()
        {
            FortRooms = new FacilityRoom[0]; FortRoomOfPart = new int[0];
            CommandRooms = new int[0]; commandOfRoom = new int[0];
        }

        /// <summary>堡垒定型以后（AdoptFort）：给每座功能设施造出它的壳，找到指挥室、定下它室内几处的位置。服务器与客户端同一段，结果逐位相同。</summary>
        void PlaceFortRooms(CommandRoomRules c)
        {
            commandRules = c; ClearFortRooms();
            var rooms = new System.Collections.Generic.List<FacilityRoom>(); var commands = new System.Collections.Generic.List<int>();
            FortRoomOfPart = new int[Fort.Solids.Items.Length];
            for (int i = 0; i < Fort.Solids.Items.Length; i++)
            {
                FortRoomOfPart[i] = -1;
                var part = Fort.Parts[i];
                if (part.Class != PartClass.Facility) continue;
                FortRoomOfPart[i] = rooms.Count;
                rooms.Add(MakeRoom(i, c));
                if (part.Kind == FacilityKind.Command && !FortBuildingIsNative(Fort.UnitOfSolid[i])) commands.Add(rooms.Count - 1);   // 土著的指挥室不给玩家用（TPL-R55）
            }
            FortRooms = rooms.ToArray();
            foreach (var room in FortRooms)
            {
                var own = new System.Collections.Generic.List<FacilityProp>();
                foreach (var f in Fort.Furniture) if (f.Part == room.Part) own.Add(Furnishings.Prop(f));
                room.Props = own.Count > 0 ? own.ToArray() : Facilities.Of(room.Kind).Props;
                if (!room.Open && own.Count > 0) room.Blocks = PropBlocks(room, c);   // 只有玩家摆的挡人；种类表里固定的那几件（操作台、发电芯……）不挡（STN-R130）
            }
            CommandRooms = commands.ToArray();
            commandOfRoom = new int[FortRooms.Length];
            for (int k = 0; k < commandOfRoom.Length; k++) commandOfRoom[k] = commands.IndexOf(k);
        }

        /// <summary>
        /// 屋里的摆设挡人的方块（STN-R129“挡人，有实体才有真实感”）：和画出来的一样大、立在地板上。迈得过去的（垫子）不算。
        /// 堵着门口的不会有：摆不进去，以前存的在服务器启动时移除了（Furnishings.ClearDoorways，STN-R131）。
        /// </summary>
        Solid[] PropBlocks(FacilityRoom room, CommandRoomRules c)
        {
            var list = new System.Collections.Generic.List<Solid>(); var p = Fort.Parts[room.Part]; var b = room.Box;
            foreach (var q in room.Props)
            {
                if (q.HalfY <= Furnishings.StepOver) continue;
                Vec3 half, at = Furnishings.Stand(b, q, c.Scale, 0f, out half);
                list.Add(Sim.Solid.Turned(at, half, p.Yaw, p.Pitch, p.Roll));
            }
            return list.ToArray();
        }

        /// <summary>
        /// 港口（STN-R40）：一座带斜坡的高台。台面是一整块（从零件的底到台面），占零件自己 -x 的那一大半；斜坡是一块斜着的薄板，在 +x 那一头，
        /// 从地面升到台面。台面高度取 ZoneFort.PortDeckHeight（零件矮于它时取零件的高度）；斜坡水平长 ZoneFort.PortRampRun（零件短时取一半长）。
        /// </summary>
        FacilityRoom MakePortDeck(int i, CommandRoomRules c)
        {
            var p = Fort.Parts[i];
            var b = Fort.Solids.Items[i];
            float hx = b.Half.X, hy = b.Half.Y, hz = b.Half.Z;
            float rise = Math.Min(ZoneFort.PortDeckHeight, hy * 2f), run = Math.Min(ZoneFort.PortRampRun, hx);
            float deckHalf = hx - run * 0.5f, deckX = -run * 0.5f;
            Func<float, float, float, Vec3> at = (lx, ly, lz) =>
                new Vec3(b.Centre.X + b.AxisX.X * lx + b.AxisY.X * ly + b.AxisZ.X * lz, b.Centre.Y + b.AxisX.Y * lx + b.AxisY.Y * ly + b.AxisZ.Y * lz, b.Centre.Z + b.AxisX.Z * lx + b.AxisY.Z * ly + b.AxisZ.Z * lz);
            float len = (float)Math.Sqrt(run * run + rise * rise) * 0.5f, deg = (float)(Math.Atan2(rise, run) * 180.0 / Math.PI), thin = 0.2f;
            var room = new FacilityRoom { Part = i, Building = Fort.UnitOfSolid[i], Kind = p.Kind, Box = b, InX = hx, InZ = hz, DoorHalf = hz, Porch = c.DoorPorch,
                Aloft = Fort.LiftGroup[i] >= 0 && FortLift[Fort.LiftGroup[i]] > 0f, FloorY = b.Centre.Y - hy, TopY = b.Centre.Y - hy + rise,
                Open = true, DeckY = b.Centre.Y - hy + rise, DeckX = deckX, DeckHalfX = deckHalf };
            room.Shell = new[]
            {
                Sim.Solid.Turned(at(deckX, -hy + rise * 0.5f, 0f), new Vec3(deckHalf, rise * 0.5f, hz), p.Yaw, p.Pitch, p.Roll),          // 台面
                Sim.Solid.Turned(at(hx - run * 0.5f, -hy + rise * 0.5f - thin, 0f), new Vec3(len, thin, hz), p.Yaw, p.Pitch, p.Roll - deg),   // 斜坡：朝 -x 升高
            };
            room.Door = room.Point(hx, 0f);          // 斜坡脚
            room.DoorOut = room.Point(hx + 1.5f, 0f);
            return room;
        }

        FacilityRoom MakeRoom(int i, CommandRoomRules c)
        {
            var p = Fort.Parts[i];
            var b = Fort.Solids.Items[i];
            if (p.Kind == FacilityKind.Port) return MakePortDeck(i, c);
            float hx = b.Half.X, hy = b.Half.Y, hz = b.Half.Z, t = c.WallThick, dw = c.DoorHalfWidth, side = (hz - dw) * 0.5f;   // side：大门每一侧那段墙的半长（从门边到屋角）
            if (hz - t - dw <= 0f || hx <= t * 2f) throw new InvalidOperationException("the " + p.Kind + " facility is too small for its walls and door (half size " + hx + " x " + hz + ", wall " + t + ", door half width " + dw + ")");
            Func<float, float, float, float, float, float, Sim.Solid> piece = (lx, ly, lz, px, py, pz) =>
                Sim.Solid.Turned(new Vec3(b.Centre.X + b.AxisX.X * lx + b.AxisY.X * ly + b.AxisZ.X * lz, b.Centre.Y + b.AxisX.Y * lx + b.AxisY.Y * ly + b.AxisZ.Y * lz, b.Centre.Z + b.AxisX.Z * lx + b.AxisY.Z * ly + b.AxisZ.Z * lz),
                    new Vec3(px, py, pz), p.Yaw, p.Pitch, p.Roll);
            var room = new FacilityRoom { Part = i, Building = Fort.UnitOfSolid[i], Kind = p.Kind, Box = b, InX = hx - t, InZ = hz - t, DoorHalf = dw, Porch = c.DoorPorch,
                Aloft = Fort.LiftGroup[i] >= 0 && FortLift[Fort.LiftGroup[i]] > 0f, FloorY = b.Centre.Y - hy, TopY = b.Centre.Y + hy };
            room.Shell = new[]
            {
                piece(-hx + t * 0.5f, 0f, 0f, t * 0.5f, hy, hz),                     // 背面的墙（-x）
                piece(0f, 0f, hz - t * 0.5f, hx - t, hy, t * 0.5f),                  // 两侧的墙（±z）
                piece(0f, 0f, -hz + t * 0.5f, hx - t, hy, t * 0.5f),
                // 大门两侧的两段（+x 那一面）：从门边正好到屋角
                piece(hx - t * 0.5f, 0f, dw + side, t * 0.5f, hy, side),
                piece(hx - t * 0.5f, 0f, -dw - side, t * 0.5f, hy, side),
                piece(0f, hy - c.RoofThick * 0.5f, 0f, hx, c.RoofThick * 0.5f, hz),  // 屋顶
            };
            // 浮在空中的设施屋里要有地板（落在地面上时踩的是地面）：垫在屋子底下、顶面与屋底齐平，进门不用迈台阶。屋顶仍是最后一块
            if (Fort.LiftGroup[i] >= 0)
            {
                var withFloor = new Sim.Solid[room.Shell.Length + 1];
                Array.Copy(room.Shell, withFloor, room.Shell.Length - 1);
                withFloor[room.Shell.Length - 1] = piece(0f, -hy - c.RoofThick * 0.5f, 0f, hx, c.RoofThick * 0.5f, hz);
                withFloor[room.Shell.Length] = room.Shell[room.Shell.Length - 1];
                room.Shell = withFloor;
            }
            room.Door = room.Point(hx - t * 0.5f, 0f);
            room.DoorOut = room.Point(hx + 1.5f, 0f);
            return room;
        }

        /// <summary>这一点在哪一间设施的室内（FortRooms 里的编号）；不在任何一间、那间已经被毁，是 -1。</summary>
        public int FortRoomAt(int room, Vec2 p) { return FortRoomAt(room, p, FieldHeight(p.X, p.Z)); }   // 站在地面上的这一点（不带高度的写法）
        public int FortRoomAt(int room, Vec2 p, float y)
        {
            if (room != MainRoom) return -1;
            for (int k = 0; k < FortRooms.Length; k++) if (FortBuildingAlive(FortRooms[k].Building) && FortRooms[k].Level(y) && FortRooms[k].Holds(p)) return k;
            return -1;
        }

        /// <summary>这一点在第几间指挥室里面（墙里面的净空；门洞不算）；不在是 -1。被毁的那一间没有“里面”。</summary>
        public int CommandAt(int room, Vec2 p, float y) { return CommandIndex(FortRoomAt(room, p, y)); }
        public bool InCommandRoom(int room, Vec2 p) { return InCommandRoom(room, p, FieldHeight(p.X, p.Z)); }
        public bool InCommandRoom(int room, Vec2 p, float y) { return CommandAt(room, p, y) >= 0; }

        /// <summary>半径 r 的身体站在 p 会不会碰到哪一间设施占的那块地（不许进的单位用它挡在外面，ARC-R354）。</summary>
        public bool FortRoomKeepsOut(int room, Vec2 p, float r) { return FortRoomKeepsOut(room, p, r, FieldHeight(p.X, p.Z)); }
        public bool FortRoomKeepsOut(int room, Vec2 p, float r, float y)
        {
            if (room != MainRoom) return false;
            for (int k = 0; k < FortRooms.Length; k++) if (FortBuildingAlive(FortRooms[k].Building) && FortRooms[k].Level(y) && FortRooms[k].Touches(p, r)) return true;
            return false;
        }

        /// <summary>
        /// 这一点在不在哪一间设施的大门口。在这里人已经是屋里的小个子（PlayerMotor 的 CommandSmall），但还不算躲在屋里。
        /// 原样大小的人只有对得很正才挤得进门洞；到门口先变小，整个门洞的宽度都走得进去（2026-12-14 用户：“门口容易卡住”）。
        /// </summary>
        public bool AtFortRoomDoor(int room, Vec2 p, float y)
        {
            if (room != MainRoom) return false;
            for (int k = 0; k < FortRooms.Length; k++) if (FortBuildingAlive(FortRooms[k].Building) && FortRooms[k].Level(y) && FortRooms[k].AtDoor(p)) return true;
            return false;
        }

        /// <summary>
        /// ARC-R356 的“指挥室里和指挥室附近”：在屋里，或者离大门不超过 SafeRadius。走出大门得到的无敌离开这里就没了（与安全区同一条，PlayerMotor.InsideOwnSafeZone）。
        /// 只有守方会在这里得到无敌，所以不用再分阵营。
        /// </summary>
        public bool NearCommandRoom(int room, Vec2 p, float y)
        {
            if (room != MainRoom) return false;
            for (int n = 0; n < CommandRooms.Length; n++)
            {
                var cr = CommandRoomOf(n);
                if (!cr.Level(y)) continue;
                if (FortRoomAt(room, p, y) == CommandRooms[n] || Vec2.DistSq(p, cr.Door) <= commandRules.SafeRadius * commandRules.SafeRadius) return true;
            }
            return false;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>
        /// 躲在设施室内（指挥室，或别的功能设施，ARC-R358）的守方玩家（ARC-R354、R372）：敌方看不到、打不到，也不算“在场的身体”。与身体留在外面去了内部世界的人（IsAway）合成一句 Untouchable。
        /// </summary>
        public bool Sheltered(int e)
        {
            return Terrain.FortRooms.Length > 0 && (uint)e < (uint)Count && E[e].Kind == EntityKind.Player && E[e].Faction == Rules.Pve.Defenders
                && E[e].Alive && E[e].Deployed && Terrain.FortRoomAt(E[e].M.Room, E[e].M.Pos, E[e].M.Y) >= 0;
        }

        /// <summary>打不到、看不到的身体：人在内部世界里（ARC-R214），或者躲在指挥室里（ARC-R372）。</summary>
        bool Untouchable(int e) { return IsAway(e) || Sheltered(e); }

        /// <summary>
        /// 只有守方玩家本人走得进设施的室内（ARC-R354、R358）：开着载具的守方玩家这一步进了屋就退回去。别的单位在各自的移动里挡（Move 里的 FortRoomKeepsOut）。
        /// 进出时发一条事件（数据收集、画面用）。
        /// </summary>
        void StepFortRooms(int i, Vec2 from, int wasIn)
        {
            if (IsDriving(i) && Terrain.FortRoomKeepsOut(E[i].M.Room, E[i].M.Pos, Rules.Units[E[i].Unit].Radius, E[i].M.Y)) { E[i].M.Pos = from; E[i].M.Vel = new Vec2(0f, 0f); return; }
            int now = Terrain.FortRoomAt(E[i].M.Room, E[i].M.Pos, E[i].M.Y);
            // 土著的设施玩家进不去（TPL-R55，§147 第 4 条“设施的屋子只有堡垒所属阵营的玩家进得去”）：这一步进了土著的屋就退回去
            if (now >= 0 && now != wasIn && Terrain.FortBuildingIsNative(Terrain.FortRooms[now].Building)) { E[i].M.Pos = from; E[i].M.Vel = new Vec2(0f, 0f); return; }
            if (now != wasIn) Emit(MatchEventType.CommandRoomDoor, i, now >= 0 ? 1 : 0, E[i].M.Pos);   // 进出哪一间设施都发（B：1 进、0 出）
        }

        /// <summary>守方玩家 i 在指挥室里的复活点（ARC-R350）；几个人同时复活时围着复活点散开。</summary>
        Vec2 CommandSpawn(int i)
        {
            var c = Rules.Pve.Fort.Command;
            int q = SlotOf[i], n = SlotEntity.Length;
            int want = SpawnChoiceOf(q);   // 自己选的那一间（SubmitSpawnChoice，STN-R80）；没选过是序号最小的
            Vec2 at = Terrain.CommandRespawn(Terrain.CommandToSpawn(want < 0 ? 0 : want));
            if (n <= 1) return at;
            double a = 6.283185307179586 * q / n;
            return at + new Vec2((float)Math.Cos(a), (float)Math.Sin(a)) * c.RespawnSpread;
        }

        /// <summary>玩家 i 是不是在指挥室里复活的那一方（有指挥室的堡垒的守方）。</summary>
        bool UsesCommandRoom(int i) { return Terrain.HasCommandRoom && E[i].Kind == EntityKind.Player && E[i].Faction == Rules.Pve.Defenders; }
    }
}
