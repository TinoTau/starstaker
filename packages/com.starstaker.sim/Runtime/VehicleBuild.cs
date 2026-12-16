// 对局里造载具（ARC-R250 至 R258）。
// 用户 2026-12-13 19:25：“在对局中可以随时建造”；选项：消耗素材（照旧档）、堡垒车间里造好开出来、所有对局包括 PvP、不限数量只受代价约束；
// 19:51：“PVP的进攻方无法使用载具。PVE里消耗的素材都用占位数字，PVP对局里不消耗素材。PVE里制造速度是给一个组装动画，10秒后可以使用”。
// 做法：玩家点一辆自己存过的载具（服务器按编号取出蓝图、登记成一个单位，MatchRuleSet.AddVehicleUnit，同一份也发给客户端），
// 在自家堡垒的车间门口摆出一辆停着的车，组装 BuildSec 秒之后才坐得进去（客户端放组装动画）。上车、下车与试验场、内部世界的车同一段（StepCars）。
// 现在只有 PvE 对局有玩家自家的堡垒和车间；PvP 的防守方有了堡垒之后，同一个条件（自家的堡垒）就放开给他们，进攻方没有自家堡垒，造不了（ARC-R255）。
using System;

namespace StarStaker.Sim
{
    /// <summary>造不了的原因（VehicleRefused 事件的 B）。</summary>
    public enum VehicleRefusal : byte { NotHere = 1, NotAVehicle = 2, NoMaterials = 3, NoRoom = 4, NoWorkshop = 5 }

    public sealed partial class MatchRuleSet
    {
        /// <summary>
        /// 把一份载具蓝图加成这一局的一个单位（ARC-R250）：同一份内容（Vehicles.ContentId）已经加过就返回原来的编号。服务器和客户端按同样的先后加，所以编号一样
        /// （服务器加了就把蓝图发给客户端，客户端核对编号）。不合规矩的报错。
        /// </summary>
        public int AddVehicleUnit(Blueprint bp)
        {
            string id = bp.ContentId();
            for (int u = 0; u < Units.Length; u++) if (Units[u].Vehicle != null && Units[u].Form == 0 && Units[u].Vehicle.ContentId() == id) return u;
            var spec = VehicleSpec.Of(bp, Vehicles);
            var a = spec.Unit(); var b = spec.UnitB();   // 有运动机构的：两种形态各一个单位，紧挨着（ARC-R270）
            int at = Units.Length;
            var units = new UnitDef[Units.Length + (b != null ? 2 : 1)];
            Array.Copy(Units, units, Units.Length);
            units[at] = a;
            if (b != null) { units[at + 1] = b; a.OtherForm = at + 1; b.OtherForm = at; a.TransformSec = b.TransformSec = spec.TransformSec; }
            Units = units;
            return at;
        }

        /// <summary>造这辆要花的素材，按 Materials 的序号（PvE；TPL-R32：每个零件收普通素材，份数是 ARC-R256 的占位数字，另加一根稀有素材做的操纵杆）。PvP 不花（ARC-R257）。客户端拿它显示价钱。</summary>
        public int[] VehicleCost(Blueprint bp)
        {
            var cost = new int[Materials.Length];
            if (!Pve.Active) return cost;
            foreach (var p in bp.Parts)
            {
                int material, count; PartCost.Of(p, this, out material, out count, true);   // 与堡垒零件同一张价目
                cost[material] += (int)Math.Ceiling(count * Vehicles.BuildCostScale);
            }
            cost[Vehicles.CostStickMaterial] += (int)Math.Ceiling(Vehicles.CostStickCount * Vehicles.BuildCostScale);   // 操纵杆：稀有素材做的（TPL-R32）
            return cost;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>对局里造的载具占的第一个实体位置（一共 VehicleSlotCount 个，开局时留好）。</summary>
        public int VehicleFirst;

        /// <summary>这一局能不能造载具、留几个位置：有玩家自家的堡垒（现在只有 PvE 对局）。</summary>
        public static int VehicleSlotCount(MatchRuleSet rules) { return rules.Pve.Active || rules.ShowsZoneKeeps ? rules.Vehicles.BuildSlots : 0; }   // 游历也留着：停车场的车停出来（TPL-R44）

        void InitVehicleBuild()
        {
            if (Driving == null) InitCars(new Vec3[0], null);   // 上车、下车的记录（试验场、内部世界已经有了就不重来）
            for (int k = 0; k < VehicleSlotCount(Rules); k++)
                Spawn(VehicleFirst + k, EntityKind.Monster, CarFaction, (short)MatchRuleSet.UnitCar, Terrain.MainRoom, new Vec2(0f, 0f), false);
            InitGarage();
        }

        /// <summary>
        /// 玩家要造一辆（单位 unit 已经由 AddVehicleUnit 加好）。造得了就在自家堡垒的车间门口摆出来、扣素材、发 VehicleBuilt，返回实体编号；
        /// 造不了发 VehicleRefused，返回 -1。服务器在收到玩家的指令时调（与换装同一种：在两个 tick 之间）。
        /// </summary>
        public int BuildVehicle(int player, int unit)
        {
            var why = FortBuilder(player) ? VehicleRefusal.NoWorkshop : VehicleRefusal.NotHere;   // 人对、堡垒里没有正常工作的车间：说清是缺车间（ARC-R252）
            int slot = -1; Vec2 at = new Vec2(0f, 0f);
            if (MayBuildVehicles(player))
            {
                why = VehicleRefusal.NotAVehicle;
                if ((uint)unit < (uint)Rules.Units.Length && Rules.Units[unit].Vehicle != null)
                {
                    why = VehicleRefusal.NoRoom;
                    // 产区已经有 16 台：最早的那台拆掉、素材退回（TPL-R47），先看付不付得起这一台，付不起就什么都不拆
                    if (ZoneCarCount() >= Rules.Vehicles.BuildSlots && CanPayVehicle(player, Rules.Units[unit].Vehicle)) RemoveEarliestCar();
                    for (int k = 0; k < VehicleSlotCount(Rules) && slot < 0; k++) if (!CarInSlot(k)) slot = VehicleFirst + k;   // 正被人开着的车不在场上，它的位子也不是空的
                    if (slot >= 0 && !WorkshopDoor(WorkingVehicleWorkshop(), Rules.Units[unit].Radius, out at)) slot = -1;   // 车间门口都被挡住了：没地方出车
                    if (slot >= 0 && !PayForVehicle(player, Rules.Units[unit].Vehicle)) { why = VehicleRefusal.NoMaterials; slot = -1; }
                }
            }
            if (slot < 0) { Emit(MatchEventType.VehicleRefused, player, (int)why, (uint)player < (uint)Count ? E[player].M.Pos : new Vec2(0f, 0f)); return -1; }
            int ticks = Ticks(Rules.Vehicles.BuildSec);
            ParkVehicle(slot, E[player].Faction, unit, at, BuildingCentre(WorkingVehicleWorkshop()), Tick + ticks);   // 车头背对车间（从车间开出去）
            CarBuilt(slot, SlotOf[player]);
            Emit(MatchEventType.VehicleBuilt, slot, unit, at, ticks);
            return slot;
        }

        /// <summary>
        /// 这名玩家此刻能不能造载具（ARC-R252“在堡垒车间里造好再开出来”、R255）：活着的守方玩家，自家堡垒里有一座正常工作的载具车间（ARC-R385；没被毁、有电、没被渗透）。
        /// 宿主收到造车的请求先问这一句，不能造的不往这一局里加单位（代码审查 2026-12-14 A3）。
        /// </summary>
        public bool MayBuildVehicles(int player)
        {
            return FortBuilder(player) && WorkingVehicleWorkshop() >= 0;
        }

        /// <summary>活着的守方玩家、这一局能造载具：差的只是车间。</summary>
        bool FortBuilder(int player)
        {
            return (uint)player < (uint)Count && E[player].Kind == EntityKind.Player && E[player].Alive && E[player].Deployed && Rules.Pve.Active && VehicleSlotCount(Rules) > 0
                && E[player].Faction == Rules.Pve.Defenders;
        }

        /// <summary>第一座正常工作的载具车间是哪一栋；没有返回 -1。ARC-R385：载具只在载具车间造，机器人车间只出机器人。</summary>
        int WorkingVehicleWorkshop()
        {
            if (!Terrain.HasFort) return -1;
            for (int b = 0; b < Terrain.Fort.Units.Length; b++)
                if (Terrain.Fort.Units[b].Kind == FacilityKind.VehicleWorkshop && FortBuildingWorking(b)) return b;
            return -1;
        }


        bool CanPayVehicle(int player, Blueprint bp)
        {
            var cost = Rules.VehicleCost(bp);
            int q = SlotOf[player];
            if (q < 0) return false;
            var have = BuildFundsOf(q);
            for (int m = 0; m < cost.Length; m++) if (cost[m] > 0 && have[m] < cost[m]) return false;
            return true;
        }

        bool PayForVehicle(int player, Blueprint bp)
        {
            // 从带进对局的仓库扣（TPL-R34“所有pve对局都需要把仓库带进对局”；原来是从背包扣，ARC-R251），记在建造的账上、打完时结
            if (!CanPayVehicle(player, bp)) return false;
            ChargeBuild(SlotOf[player], Rules.VehicleCost(bp), 1);
            return true;
        }

        /// <summary>在 slot 号载具位摆一辆停着的车（faction 那一方的，单位 unit）：贴地，车头背对 from（从那里开出来），到 readyTick 才坐得进去。造车和上一局留下的车（ZoneKeep.cs）同一段。</summary>
        void ParkVehicle(int slot, int faction, int unit, Vec2 at, Vec2 from, int readyTick)
        {
            Spawn(slot, EntityKind.Monster, faction, (short)unit, Terrain.MainRoom, at, true);
            float y = Terrain.Ground(Terrain.MainRoom, at.X, at.Z, Rules.Units[unit].Radius, Terrain.FortTop + 50f);
            E[slot].M.Y = y; E[slot].M.PeakY = y; E[slot].IsCar = true;
            E[slot].M.Facing = (float)Math.Atan2(at.Z - from.Z, at.X - from.X);
            E[slot].ReadyTick = readyTick;
        }

        /// <summary>堡垒第 b 栋外包范围的中心（地面上的那一点）。</summary>
        Vec2 BuildingCentre(int b) { var u = Terrain.Fort.Units[b]; return new Vec2((u.Min.X + u.Max.X) * 0.5f, (u.Min.Z + u.Max.Z) * 0.5f); }

        /// <summary>
        /// 车间门口（b：哪一栋车间）：那栋的外包范围中心，朝堡垒中心挪出车间的半边、半径 radius 的东西、再空一米（ARC-R252“堡垒车间里造好开出来”）；
        /// 朝堡垒中心的那一面先试，四面都被挡住返回 false（at 是车间中心）。造车、上一局留下的车和机器人回到车间旁边（ZoneKeep.cs）都用它。
        /// </summary>
        bool WorkshopDoor(int b, float radius, out Vec2 at)
        {
            var u = Terrain.Fort.Units[b];
            var c = BuildingCentre(b);
            float hx = (u.Max.X - u.Min.X) * 0.5f + radius + WorkshopDoorGap, hz = (u.Max.Z - u.Min.Z) * 0.5f + radius + WorkshopDoorGap;
            // 朝堡垒中心的那一面排在最前（原来的做法），其余三面依次试
            Vec2 d = Terrain.FortCentre - c;
            bool alongX = Math.Abs(d.X) >= Math.Abs(d.Z);
            float sx = d.X >= 0f ? 1f : -1f, sz = d.Z >= 0f ? 1f : -1f;
            Vec2[] sides = alongX ? new[] { new Vec2(sx * hx, 0f), new Vec2(0f, sz * hz), new Vec2(0f, -sz * hz), new Vec2(-sx * hx, 0f) }
                                  : new[] { new Vec2(0f, sz * hz), new Vec2(sx * hx, 0f), new Vec2(-sx * hx, 0f), new Vec2(0f, -sz * hz) };
            foreach (var side in sides)
            {
                at = c + side;
                if (!Terrain.CircleBlocked(Terrain.MainRoom, at.X, at.Z, radius)) return true;
            }
            at = c;
            return false;
        }

        const float WorkshopDoorGap = 1f;   // 出车点离车间的墙面多远（米，几何上的间隙）
    }
}
