// 指挥室（ARC-R350 至 R373，用户 2026-12-14）。
//
// 依据（用户原话见设计文档 V0.27.4 第一百三十三至一百三十八节）：
//   ARC-R354：指挥室是堡垒里一间单独的房间，不是内部世界；己方玩家通过入口进入；敌方玩家无法进入或者渗透。
//   ARC-R350、R351：复活点在指挥室里，复活在里面，走出来才到外面。ARC-R352：指挥室被毁就不能复活。ARC-R355：一座堡垒只需要一个。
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

    public sealed partial class Terrain
    {
        /// <summary>指挥室是第几栋建筑、它是堡垒方块体里的第几块；堡垒里没有指挥室（或没有堡垒）是 -1。有几座时是编号最小的那一座（ARC-R355 只需要一个；Claude 先定）。</summary>
        public int CommandBuilding = -1, CommandPart = -1;
        /// <summary>挡人的壳：三面整墙、大门两侧的两段墙、屋顶（最后一块）。指挥室被毁以后不在（RebuildFortSolids）。</summary>
        public Sim.Solid[] CommandShell = new Sim.Solid[0];
        /// <summary>大门正中（地面坐标）、门外一步远的地方（代打的队友朝这里走出去）、复活点、储物箱。</summary>
        public Vec2 CommandDoor, CommandDoorOut, CommandRespawn, CommandBox;
        CommandRoomRules commandRules;
        Sim.Solid commandBox;          // 指挥室整块的外形（朝向、大小都从它取）
        float commandInX, commandInZ;  // 室内净空的半长、半宽（墙里面）
        float commandDoorHalf;         // 大门的半宽

        /// <summary>有指挥室而且它还在（没被打成废墟）：进得去、能在里面复活。</summary>
        public bool CommandRoomOpen { get { return CommandBuilding >= 0 && FortBuildingAlive(CommandBuilding); } }
        public float CommandScale { get { return commandRules.Scale; } }
        public float CommandSafeSec { get { return commandRules.SafeSec; } }

        /// <summary>指挥室自己的坐标里的一点（x 朝大门、z 朝左右）换成地面坐标。</summary>
        public Vec2 CommandPoint(float lx, float lz)
        {
            var b = commandBox;
            return new Vec2(b.Centre.X + b.AxisX.X * lx + b.AxisZ.X * lz, b.Centre.Z + b.AxisX.Z * lx + b.AxisZ.Z * lz);
        }

        void CommandLocal(Vec2 p, out float lx, out float lz)
        {
            var b = commandBox; float dx = p.X - b.Centre.X, dz = p.Z - b.Centre.Z;
            lx = dx * b.AxisX.X + dz * b.AxisX.Z; lz = dx * b.AxisZ.X + dz * b.AxisZ.Z;
        }

        /// <summary>堡垒定型以后（AdoptFort）：找到指挥室，造出它的壳，定下室内几处的位置。服务器与客户端同一段，结果逐位相同。</summary>
        void PlaceCommandRoom(CommandRoomRules c)
        {
            commandRules = c; CommandBuilding = -1; CommandPart = -1; CommandShell = new Sim.Solid[0];
            for (int i = 0; i < Fort.Solids.Items.Length && CommandPart < 0; i++)
            {
                var part = Fort.Parts[i];
                if (part.Class == PartClass.Facility && part.Kind == FacilityKind.Command) { CommandPart = i; CommandBuilding = Fort.UnitOfSolid[i]; }
            }
            if (CommandPart < 0) return;
            var p = Fort.Parts[CommandPart];
            commandBox = Fort.Solids.Items[CommandPart];
            var b = commandBox;
            float hx = b.Half.X, hy = b.Half.Y, hz = b.Half.Z, t = c.WallThick, dw = c.DoorHalfWidth, side = (hz - dw) * 0.5f;   // side：大门每一侧那段墙的半长（从门边到屋角）
            if (hz - t - dw <= 0f || hx <= t * 2f) throw new InvalidOperationException("the command room is too small for its walls and door (half size " + hx + " x " + hz + ", wall " + t + ", door half width " + dw + ")");
            commandInX = hx - t; commandInZ = hz - t; commandDoorHalf = dw;
            Func<float, float, float, float, float, float, Sim.Solid> piece = (lx, ly, lz, px, py, pz) =>
                Sim.Solid.Turned(new Vec3(b.Centre.X + b.AxisX.X * lx + b.AxisY.X * ly + b.AxisZ.X * lz, b.Centre.Y + b.AxisX.Y * lx + b.AxisY.Y * ly + b.AxisZ.Y * lz, b.Centre.Z + b.AxisX.Z * lx + b.AxisY.Z * ly + b.AxisZ.Z * lz),
                    new Vec3(px, py, pz), p.Yaw, p.Pitch, p.Roll);
            CommandShell = new[]
            {
                piece(-hx + t * 0.5f, 0f, 0f, t * 0.5f, hy, hz),                     // 背面的墙（-x）
                piece(0f, 0f, hz - t * 0.5f, hx - t, hy, t * 0.5f),                  // 两侧的墙（±z）
                piece(0f, 0f, -hz + t * 0.5f, hx - t, hy, t * 0.5f),
                // 大门两侧的两段（+x 那一面）：从门边正好到屋角。原来多算了半个墙厚，两段各往门里伸出 0.25，门洞比 DoorHalfWidth 窄（2026-12-14 查“门口容易卡住”时发现）
                piece(hx - t * 0.5f, 0f, dw + side, t * 0.5f, hy, side),
                piece(hx - t * 0.5f, 0f, -dw - side, t * 0.5f, hy, side),
                piece(0f, hy - c.RoofThick * 0.5f, 0f, hx, c.RoofThick * 0.5f, hz),  // 屋顶
            };
            CommandDoor = CommandPoint(hx - t * 0.5f, 0f);
            CommandDoorOut = CommandPoint(hx + 1.5f, 0f);
            CommandRespawn = CommandPoint(c.RespawnX, c.RespawnZ);
            CommandBox = CommandPoint(c.BoxX, c.BoxZ);
        }

        /// <summary>这一点在不在指挥室里面（墙里面的净空；门洞不算）。指挥室被毁以后没有“里面”。</summary>
        public bool InCommandRoom(int room, Vec2 p)
        {
            if (CommandPart < 0 || room != MainRoom || !FortBuildingAlive(CommandBuilding)) return false;
            float lx, lz; CommandLocal(p, out lx, out lz);
            return Math.Abs(lx) < commandInX && Math.Abs(lz) < commandInZ;
        }

        /// <summary>
        /// 这一点在不在大门口：门洞里（那一段墙厚），或者大门外沿往外 DoorPorch 以内、正对着门洞。在这里人已经是屋里的小个子（PlayerMotor 的 CommandSmall），
        /// 但还不算躲在屋里。原样大小的人只有对得很正才挤得进门洞；到门口先变小，整个门洞的宽度都走得进去（2026-12-14 用户：“门口容易卡住”）。
        /// </summary>
        public bool AtCommandDoor(int room, Vec2 p)
        {
            if (CommandPart < 0 || room != MainRoom || !FortBuildingAlive(CommandBuilding)) return false;
            float lx, lz; CommandLocal(p, out lx, out lz);
            return lx >= commandInX && lx < commandBox.Half.X + commandRules.DoorPorch && Math.Abs(lz) < commandDoorHalf;
        }

        /// <summary>半径 r 的身体站在 p 会不会碰到指挥室的里面或者门洞（不许进的单位用它挡在外面，ARC-R354）。</summary>
        public bool CommandKeepsOut(int room, Vec2 p, float r)
        {
            if (CommandPart < 0 || room != MainRoom || !FortBuildingAlive(CommandBuilding)) return false;
            float lx, lz; CommandLocal(p, out lx, out lz);
            return Math.Abs(lx) < commandBox.Half.X + r && Math.Abs(lz) < commandBox.Half.Z + r;
        }

        /// <summary>
        /// ARC-R356 的“指挥室里和指挥室附近”：在屋里，或者离大门不超过 SafeRadius。走出大门得到的无敌离开这里就没了（与安全区同一条，PlayerMotor.InsideOwnSafeZone）。
        /// 只有守方会在这里得到无敌，所以不用再分阵营。
        /// </summary>
        public bool NearCommandRoom(int room, Vec2 p)
        {
            if (CommandPart < 0 || room != MainRoom) return false;
            return InCommandRoom(room, p) || Vec2.DistSq(p, CommandDoor) <= commandRules.SafeRadius * commandRules.SafeRadius;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>
        /// 躲在指挥室里的守方玩家（ARC-R354、R372）：敌方看不到、打不到，也不算“在场的身体”。与身体留在外面去了内部世界的人（IsAway）合成一句 Untouchable。
        /// </summary>
        public bool Sheltered(int e)
        {
            return Terrain.CommandPart >= 0 && (uint)e < (uint)Count && E[e].Kind == EntityKind.Player && E[e].Faction == Rules.Pve.Defenders
                && E[e].Alive && E[e].Deployed && Terrain.InCommandRoom(E[e].M.Room, E[e].M.Pos);
        }

        /// <summary>打不到、看不到的身体：人在内部世界里（ARC-R214），或者躲在指挥室里（ARC-R372）。</summary>
        bool Untouchable(int e) { return IsAway(e) || Sheltered(e); }

        /// <summary>
        /// 只有守方玩家本人走得进指挥室（ARC-R354）：开着载具的守方玩家这一步进了屋就退回去。别的单位在各自的移动里挡（Move 里的 CommandKeepsOut）。
        /// 进出时发一条事件（数据收集、画面用）。
        /// </summary>
        void StepCommandRoom(int i, Vec2 from, bool wasInside)
        {
            if (IsDriving(i) && Terrain.CommandKeepsOut(E[i].M.Room, E[i].M.Pos, Rules.Units[E[i].Unit].Radius)) { E[i].M.Pos = from; E[i].M.Vel = new Vec2(0f, 0f); return; }
            bool inside = Terrain.InCommandRoom(E[i].M.Room, E[i].M.Pos);
            if (inside != wasInside) Emit(MatchEventType.CommandRoomDoor, i, inside ? 1 : 0, E[i].M.Pos);
        }

        /// <summary>守方玩家 i 在指挥室里的复活点（ARC-R350）；几个人同时复活时围着复活点散开。</summary>
        Vec2 CommandSpawn(int i)
        {
            var c = Rules.Pve.Fort.Command;
            int q = SlotOf[i], n = SlotEntity.Length;
            if (n <= 1) return Terrain.CommandRespawn;
            double a = 6.283185307179586 * q / n;
            return Terrain.CommandRespawn + new Vec2((float)Math.Cos(a), (float)Math.Sin(a)) * c.RespawnSpread;
        }

        /// <summary>玩家 i 是不是在指挥室里复活的那一方（有指挥室的堡垒的守方）。</summary>
        bool UsesCommandRoom(int i) { return Terrain.CommandBuilding >= 0 && E[i].Kind == EntityKind.Player && E[i].Faction == Rules.Pve.Defenders; }
    }
}
