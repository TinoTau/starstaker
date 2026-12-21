// 指挥室里的储物箱与传送门（ARC-R350、R353、R363、R375，ARC-R30、R31、R35、R36、R38、R366；用户 2026-12-14）。
//
//   储物箱（ARC-R350“储物箱用来切换武器装备、存入素材”，R363“储物箱就是仓库……存放，就能带出局外”）：站在箱子旁才能换装；
//     按交互键把背包里的素材都存进去——腾出背包的格子，结算、中途退出时与背包里的一起带回自己的仓库（ARC-R364）。
//   传送门（ARC-R30：按开出堡垒的顺序绑定载具，另一头在指挥室里，只有己方玩家可以通过；R35 机器人不用）：
//     第 k 扇绑第 k 个载具名额；那辆车在场时，站在这扇门上按交互键就到车旁边。传送门耗电（R31、R366：按绑了载具的扇数），排在供电的最前（R38）。
//   交互键（ARC-R375“有必要的话给一个交互键”）：一个键，按人站在哪决定做什么——箱子旁是存素材，传送门上是传送；
//     占领无主产区时站在运输船旁也是存素材（TPL-R20）。存进去的和背包里的一样，带回自己的仓库。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Terrain
    {
        /// <summary>第 room 间指挥室里第 k 扇传送门的位置（一共 n 扇，靠背面的墙排成两列）。每一间各摆一排，绑的是同一批载具（STN-R80）。</summary>
        public Vec2 CommandPortal(int room, int k, int n)
        {
            var c = commandRules;
            int rows = (n + 1) / 2, row = k / 2;
            float z = rows <= 1 ? 0f : -c.PortalSpanZ + 2f * c.PortalSpanZ * row / (rows - 1);
            return CommandPoint(room, c.PortalX + (k % 2) * c.PortalGapX, z);
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>按席位：存进储物箱的素材（按素材序号）。不占背包的格子；带出对局时与背包里的合在一起（TakeHomeMaterials）。</summary>
        public int[][] StoredOf;

        /// <summary>这名玩家此刻躲在第几间指挥室里；不在是 -1。</summary>
        public int CommandOf(int player) { return Sheltered(player) ? Terrain.CommandAt(E[player].M.Room, E[player].M.Pos, E[player].M.Y) : -1; }

        /// <summary>这名玩家此刻站在储物箱旁（在指挥室里、离箱子不超过 BoxReach）。</summary>
        public bool AtCommandBox(int player)
        {
            float r = Rules.Pve.Fort.Command.BoxReach;
            int room = CommandOf(player);
            return room >= 0 && Vec2.DistSq(E[player].M.Pos, Terrain.CommandBox(room)) <= r * r;
        }

        /// <summary>这名玩家此刻站在第几扇传送门上；不在任何一扇上（或不在指挥室里）是 -1。</summary>
        public int PortalUnder(int player)
        {
            int room = CommandOf(player);
            if (room < 0) return -1;
            int n = VehicleSlotCount(Rules); float r = Rules.Pve.Fort.Command.PortalReach;
            for (int k = 0; k < n; k++) if (Vec2.DistSq(E[player].M.Pos, Terrain.CommandPortal(room, k, n)) <= r * r) return k;
            return -1;
        }

        /// <summary>第 k 扇传送门绑的那辆车在不在场（造出来了、没被毁）。</summary>
        public bool PortalBound(int k) { return (uint)k < (uint)VehicleSlotCount(Rules) && E[VehicleFirst + k].Alive && E[VehicleFirst + k].Deployed; }

        /// <summary>第 room 间指挥室里的第 k 扇传送门此刻能不能用：绑的车在场，这一间指挥室还在、有电。</summary>
        public bool PortalWorks(int room, int k)
        {
            var t = Terrain;
            if ((uint)room >= (uint)t.CommandRooms.Length || !t.CommandAlive(room) || !PortalBound(k)) return false;
            int b = t.CommandBuildingOf(room);
            return b >= FortDown.Length || (FortDown[b] & BuildingDown.Unpowered) == 0;
        }
        /// <summary>第 k 扇传送门在哪一间指挥室里都能不能用（至少一间）。</summary>
        bool PortalWorksSomewhere(int k) { for (int room = 0; room < Terrain.CommandRooms.Length; room++) if (PortalWorks(room, k)) return true; return false; }

        /// <summary>能用的传送门（位掩码，第 k 位是第 k 扇）：随 PvE 的快照发给客户端画。</summary>
        public int PortalMask { get { int m = 0, n = Math.Min(VehicleSlotCount(Rules), 16); for (int k = 0; k < n; k++) if (PortalWorksSomewhere(k)) m |= 1 << k; return m; } }

        /// <summary>绑了载具的传送门有几扇（指挥室按它耗电，ARC-R366）。</summary>
        int PortalsBound() { int c = 0, n = VehicleSlotCount(Rules); for (int k = 0; k < n; k++) if (PortalBound(k)) c++; return c; }

        /// <summary>这名玩家此刻站在守方那艘运输船旁（占领无主产区的那一局；船还在）。</summary>
        public bool AtClaimShip(int player)
        {
            return PveShipEntity >= 0 && Rules.Pve.Warehouse && E[PveShipEntity].Alive && E[player].Alive && E[player].M.Room == Terrain.MainRoom && Terrain.AtShip(E[player].M.Pos);
        }

        public void SubmitInteract(int entity) { cmds.Add(new Cmd { Kind = CmdKind.Interact, Robot = entity }); }

        /// <summary>交互键（ARC-R375）：站在储物箱旁——背包里的素材都存进去；站在一扇能用的传送门上——到它绑的那辆车旁边。别处不起作用。</summary>
        void Interact(int player)
        {
            if ((uint)player >= (uint)Count || SlotOf[player] < 0) return;
            int q = SlotOf[player];
            // 运输船旁（占领无主产区，TPL-R20“运输船的互动键需要有个投入键，按了投入才是自动把背包里的所有素材都投进去，而储物箱也有这个功能”）：和储物箱是同一件事
            bool atShip = AtClaimShip(player);
            if (!atShip && !Sheltered(player)) return;
            if (atShip || AtCommandBox(player))
            {
                if (MaterialsOf == null) return;
                int moved = 0;
                for (int m = 0; m < MaterialsOf[q].Length; m++) { moved += MaterialsOf[q][m]; StoredOf[q][m] += MaterialsOf[q][m]; MaterialsOf[q][m] = 0; }
                if (moved == 0) return;
                BagSerial[q]++;
                Emit(MatchEventType.Stored, player, 0, E[player].M.Pos, moved);
                return;
            }
            int k = PortalUnder(player);
            if (k < 0 || !PortalWorks(CommandOf(player), k)) return;
            Vec2 to = FindFree(Terrain.MainRoom, E[VehicleFirst + k].M.Pos, Rules.Pve.Fort.Command.PortalLanding);
            E[player].M = OnGround(E[player].M, Terrain.MainRoom, to);
            E[player].M.Vel = new Vec2(0f, 0f); E[player].M.VelY = 0f;
            E[player].M.Warps = (byte)((E[player].M.Warps + 1) & MotorState.WarpMask);   // 客户端预测不做传送：靠这个认出是服务器送走的（与传送装置同一条）
            Emit(MatchEventType.PortalUsed, player, k, to);
        }

        /// <summary>这名玩家没打完就走、背包和投进去的素材、钱已经带出对局（ARC-R364）：席位上清零，同一个人再进这个席位不会再带一次。</summary>
        public void EmptyPockets(int player)
        {
            int q = SlotOf[player];
            if (q < 0) return;
            Array.Clear(MaterialsOf[q], 0, MaterialsOf[q].Length);
            if (StoredOf != null) Array.Clear(StoredOf[q], 0, StoredOf[q].Length);
            CoinsOf[q] = 0;
        }

        /// <summary>这个席位带出对局的素材：背包里的加上存进储物箱的（ARC-R363）。</summary>
        public int[] TakeHomeMaterials(int q)
        {
            var sum = (int[])MaterialsOf[q].Clone();
            if (StoredOf != null) for (int m = 0; m < sum.Length; m++) sum[m] += StoredOf[q][m];
            return sum;
        }
    }
}
