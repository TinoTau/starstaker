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

        /// <summary>造这辆要花的素材，按 Materials 的序号（PvE，ARC-R251、R256 的占位数字：每个零件按它的种类）。PvP 不花（ARC-R257）。客户端拿它显示价钱。</summary>
        public int[] VehicleCost(Blueprint bp)
        {
            var cost = new int[Materials.Length];
            if (!Pve.Active) return cost;
            foreach (var p in bp.Parts)
            {
                int material, count; PartCost.Of(p, this, out material, out count);   // 与堡垒零件同一张价目
                cost[material] += (int)Math.Ceiling(count * Vehicles.BuildCostScale);
            }
            return cost;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>对局里造的载具占的第一个实体位置（一共 VehicleSlotCount 个，开局时留好）。</summary>
        public int VehicleFirst;

        /// <summary>这一局能不能造载具、留几个位置：有玩家自家的堡垒（现在只有 PvE 对局）。</summary>
        public static int VehicleSlotCount(MatchRuleSet rules) { return rules.Pve.Active ? rules.Vehicles.BuildSlots : 0; }

        void InitVehicleBuild()
        {
            if (Driving == null) InitCars(new Vec3[0], null);   // 上车、下车的记录（试验场、内部世界已经有了就不重来）
            for (int k = 0; k < VehicleSlotCount(Rules); k++)
                Spawn(VehicleFirst + k, EntityKind.Monster, CarFaction, (short)MatchRuleSet.UnitCar, Terrain.MainRoom, new Vec2(0f, 0f), false);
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
                    for (int k = 0; k < VehicleSlotCount(Rules) && slot < 0; k++) if (!E[VehicleFirst + k].Alive && !E[VehicleFirst + k].Deployed) slot = VehicleFirst + k;
                    if (slot >= 0 && !WorkshopDoor(Rules.Units[unit].Radius, out at)) slot = -1;   // 车间门口都被挡住了：没地方出车
                    if (slot >= 0 && !PayForVehicle(player, Rules.Units[unit].Vehicle)) { why = VehicleRefusal.NoMaterials; slot = -1; }
                }
            }
            if (slot < 0) { Emit(MatchEventType.VehicleRefused, player, (int)why, (uint)player < (uint)Count ? E[player].M.Pos : new Vec2(0f, 0f)); return -1; }
            Spawn(slot, EntityKind.Monster, E[player].Faction, (short)unit, Terrain.MainRoom, at, true);
            float y = Terrain.Ground(Terrain.MainRoom, at.X, at.Z, Rules.Units[unit].Radius, Terrain.FortTop + 50f);
            E[slot].M.Y = y; E[slot].M.PeakY = y; E[slot].IsCar = true;
            var w = Terrain.Fort.Units[WorkingVehicleWorkshop()];
            E[slot].M.Facing = (float)Math.Atan2(at.Z - (w.Min.Z + w.Max.Z) * 0.5f, at.X - (w.Min.X + w.Max.X) * 0.5f);   // 车头背对车间（从车间开出去）
            int ticks = Ticks(Rules.Vehicles.BuildSec);
            E[slot].ReadyTick = Tick + ticks;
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
            return (uint)player < (uint)Count && E[player].Kind == EntityKind.Player && E[player].Alive && E[player].Deployed && VehicleSlotCount(Rules) > 0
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


        bool PayForVehicle(int player, Blueprint bp)
        {
            var cost = Rules.VehicleCost(bp);
            bool free = true; foreach (int c in cost) if (c > 0) free = false;
            if (free) return true;
            int q = SlotOf[player];
            if (MaterialsOf == null || q < 0) return false;
            for (int m = 0; m < cost.Length; m++) if (MaterialsOf[q][m] < cost[m]) return false;
            for (int m = 0; m < cost.Length; m++) MaterialsOf[q][m] -= cost[m];
            BagSerial[q]++;
            return true;
        }

        /// <summary>车间门口：车间那栋的外包范围中心，朝堡垒中心挪出车间的半边、车的半径、再空一米（ARC-R252“堡垒车间里造好开出来”）。没有车间就在堡垒中心。</summary>
        bool WorkshopDoor(float radius, out Vec2 at)
        {
            var u = Terrain.Fort.Units[WorkingVehicleWorkshop()];
            var c = new Vec2((u.Min.X + u.Max.X) * 0.5f, (u.Min.Z + u.Max.Z) * 0.5f);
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
