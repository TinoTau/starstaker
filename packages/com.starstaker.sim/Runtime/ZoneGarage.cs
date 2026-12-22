// 产区的载具和停车场（对局模版 P2；TPL-R43 至 R47）。
//   一个产区最多 16 台载具（TPL-R47）；造第 17 台时最早的那台拆掉，素材全退给造它的人（照机器人超名额，TPL-R32）。
//   载具车间大门外一个车位（FortParking）：平时只停一台——地主最后开过的那台，地主没开过就是最后造的那台（TPL-R44）；
//   谁走到车位旁按交互键都弹出这个产区收着的车的菜单，选了的停到车位上（原来停着的那台收起来），自己走过去开（TPL-R44、R45）；
//   车位上的车开走了，换下一台（TPL-R43、R44）。车开出来以后一直在场上，打完（所有人都走了）才收回停车场——停车场只是把散在外面的车收起来、不占服务器（TPL-R46）。
// 收着的车不是实体，只记“是哪种车、第几台造的、谁付的”；停在车位上的、场上跑的、正被人开着的才占载具位的实体。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>产区的一台车：单位（没变形的那一种）、第几台（越小越早）、谁付的（席位 + 1；0：上一局留下来的，付钱的人这一局不在账上）。</summary>
        struct ZoneCar { public int Unit, Seq, Payer; }
        /// <summary>收在停车场里的车（按造出来的先后）。</summary>
        readonly List<ZoneCar> garage = new List<ZoneCar>();
        /// <summary>每个载具位上那台车是第几台、谁付的（按载具位；空位上的数没有意义）。</summary>
        int[] carSeq = new int[0], carPayer = new int[0];
        int carSerial;
        /// <summary>车位上该停的那一台是第几台（-1：还没有）；ShownByLandlord：是地主最后开过的那台（不是的话是最后造的那台）。</summary>
        public int ShownSeq = -1; public bool ShownByLandlord;
        /// <summary>地主在这一局里的席位（宿主按身份认出来以后设；-1：不在、或者这不是谁的产区）。</summary>
        public int LandlordSlot = -1;
        /// <summary>此刻停在车位上的那台车的实体（-1：车位空着）。</summary>
        public int ParkedCar = -1;
        /// <summary>拆掉的上一局留下来的车退的素材（付钱的人不在这一局的账上）：打完时进产区主人的仓库（按素材序号）。</summary>
        public int[] LandlordRefund = new int[0];

        /// <summary>离车位中心多远以内按交互键算“在停车场旁边”（米，占位）。</summary>
        public const float ParkingReach = 8f;

        void InitGarage()
        {
            carSeq = new int[VehicleSlotCount(Rules)]; carPayer = new int[carSeq.Length];
            LandlordRefund = new int[Rules.Materials.Length];
        }

        /// <summary>载具位 k 上有没有车：停着的、或者正被谁开着（开着的车不在场上，人就是车，ARC-R95）。</summary>
        bool CarInSlot(int k) { int e = VehicleFirst + k; return E[e].Alive || DriverOf(e) >= 0; }
        /// <summary>第一个空的载具位（造车、随地拼、从停车场停出来、出击都从这里找）；都有车返回 -1。</summary>
        int FreeCarSlot() { for (int k = 0; k < VehicleSlotCount(Rules); k++) if (!CarInSlot(k)) return k; return -1; }

        /// <summary>正开着这台车的玩家（实体编号）；没人开是 -1。</summary>
        int DriverOf(int car)
        {
            if (Driving == null) return -1;
            for (int q = 0; q < Driving.Length; q++) if (Driving[q] == car && SlotEntity[q] >= 0) return SlotEntity[q];
            return -1;
        }

        /// <summary>这一局的车位（第一座还立着的载具车间门口那一个，FortParking.Find）；没有返回 false。</summary>
        public bool ParkingSpot(out FortParking.Spot spot) { return FortParking.Find(Terrain, FacilityKind.VehicleWorkshop, Rules.Pve.Fort, out spot); }

        /// <summary>这个产区一共几台车：收着的、停在车位上的、场上的、正被人开着的。</summary>
        public int ZoneCarCount() { int n = garage.Count; for (int k = 0; k < carSeq.Length; k++) if (CarInSlot(k)) n++; return n; }

        /// <summary>收在停车场里的车（单位，按先后）：菜单里列的就是这些（停在车位上的那台另算，它在场上）。</summary>
        public int[] GarageUnits() { var u = new int[garage.Count]; for (int k = 0; k < u.Length; k++) u[k] = garage[k].Unit; return u; }

        /// <summary>
        /// 开局时把上一局留下来的车收进停车场（按先后；shown：该停在车位上的是第几台，-1 没有）。车位上的那一台随后由 StepGarage 停上去。
        /// 返回每一台收进来后是第几台（ShownSeq 用的那个数；收不进来的是 0）：宿主拿它把“地主开了哪一台”换回存着的那一台（ArenaHost.LandlordDroveKept）。
        /// </summary>
        public int[] ParkKept(int[] units, int shown, bool shownByLandlord)
        {
            var seqs = new int[units.Length];
            for (int k = 0; k < units.Length && garage.Count < Rules.Vehicles.BuildSlots; k++)
            {
                if ((uint)units[k] >= (uint)Rules.Units.Length || Rules.Units[units[k]].Vehicle == null) continue;
                garage.Add(new ZoneCar { Unit = units[k], Seq = ++carSerial, Payer = 0 });
                seqs[k] = carSerial;
                if (k == shown) { ShownSeq = carSerial; ShownByLandlord = shownByLandlord; }
            }
            StepGarage();
            return seqs;
        }

        /// <summary>
        /// 每个 tick：车位上那台被开走了（人坐进去、或者被挪出了车位）、被打坏了，车位就空了；车位空着、停车场里还有车、车位上没有别的车挡着，就停上下一台——
        /// 该停的那台（ShownSeq）还收着就停它，不然停收着的最早那一台。
        /// </summary>
        void StepGarage()
        {
            FortParking.Spot spot;
            if (!ParkingSpot(out spot)) { ParkedCar = -1; return; }
            if (ParkedCar >= 0 && (!E[ParkedCar].Alive || !OnSpot(spot, E[ParkedCar].M.Pos))) ParkedCar = -1;
            if (ParkedCar >= 0 || garage.Count == 0) return;
            for (int k = 0; k < carSeq.Length; k++) if (E[VehicleFirst + k].Alive && OnSpot(spot, E[VehicleFirst + k].M.Pos)) return;   // 车位上停着别的车
            int pick = 0;
            for (int g = 0; g < garage.Count; g++) if (garage[g].Seq == ShownSeq) pick = g;
            ParkFromGarage(pick, spot);
        }

        static bool OnSpot(FortParking.Spot s, Vec2 p)
        {
            float dx = p.X - s.Centre.X, dz = p.Z - s.Centre.Z;
            return Math.Abs(dx * s.Out.X + dz * s.Out.Z) <= s.Half && Math.Abs(dx * s.Side.X + dz * s.Side.Z) <= s.Half;
        }

        /// <summary>把收着的第 g 台停到车位上（满血、马上能开，TPL-R41），车头朝外。没有空的载具位就不停。</summary>
        void ParkFromGarage(int g, FortParking.Spot spot)
        {
            int k = FreeCarSlot();
            if (k < 0) return;
            var car = garage[g]; garage.RemoveAt(g);
            int e = VehicleFirst + k;
            carSeq[k] = car.Seq; carPayer[k] = car.Payer;
            ParkVehicle(e, Rules.Pve.Defenders, car.Unit, spot.Centre, spot.Centre - spot.Out, Tick);
            ParkedCar = e;
        }

        /// <summary>
        /// 玩家 by 在停车场旁边按交互键、从菜单里选了收着的第 index 台（TPL-R44、R45）：车位上原来停着的那台收起来，选的这台停上去，他自己走过去开。
        /// 选车不收素材、不用等（TPL-R46 确认）。选不了返回原因。
        /// </summary>
        public string PickVehicle(int by, int index)
        {
            FortParking.Spot spot;
            string why = GarageProblem(by, index, out spot);
            if (why != null) return why;
            int chosen = garage[index].Seq;
            if (ParkedCar >= 0 && E[ParkedCar].Alive && DriverOf(ParkedCar) < 0)
            {
                // 车位上原来停着的那台收起来（还没被人开走）
                int k = ParkedCar - VehicleFirst;
                garage.Add(new ZoneCar { Unit = FormZero(E[ParkedCar].Unit), Seq = carSeq[k], Payer = carPayer[k] });
                garage.Sort((x, y) => x.Seq.CompareTo(y.Seq));
                E[ParkedCar].Alive = false; E[ParkedCar].Deployed = false;
            }
            ParkedCar = -1;
            ParkFromGarage(garage.FindIndex(c => c.Seq == chosen), spot);
            return null;
        }

        /// <summary>选停车场里收着的第 index 台行不行（选到车位上、出击同一段）：行返回 null、spot 是车位。只有守方（地主一边）的人能选（产区 PvP 的进攻方不带载具，ARC-R255）。</summary>
        string GarageProblem(int by, int index, out FortParking.Spot spot)
        {
            spot = default(FortParking.Spot);
            if (VehicleSlotCount(Rules) == 0) return "there are no vehicles in this match";
            if ((uint)by >= (uint)Count || !E[by].Alive || E[by].Kind != EntityKind.Player) return "only a living player can take out a vehicle";
            if (E[by].Faction != Rules.Pve.Defenders) return "only the zone's own side can take out its vehicles";
            if (!ParkingSpot(out spot)) return "there is no vehicle workshop with a parking space";
            if (Vec2.DistSq(E[by].M.Pos, spot.Centre) > ParkingReach * ParkingReach) return "too far: stand by the parking space in front of the vehicle workshop";
            if ((uint)index >= (uint)garage.Count) return "there is no vehicle number " + index + " in the parking";
            return null;
        }

        /// <summary>
        /// “出击”（STN-R99.4、R100：只是省掉一辆辆开出停车场的省事按钮，不是对局的规矩；R101：哪里有停车场哪里有，PvP 守方也有）：
        /// 停车场里收着的第 index 台直接摆到车位外面（车位朝外那一边、空一米），车头朝外，马上能开、马上听指令；那里已经有车就把它往旁边挤开（连着挤）。
        /// 不收素材、不改名额。没有空的载具位（16 台都在外面）就出不了。
        /// </summary>
        public string SortieVehicle(int by, int index)
        {
            FortParking.Spot spot;
            string why = GarageProblem(by, index, out spot);
            if (why != null) return why;
            int k = FreeCarSlot();
            if (k < 0) return "all " + carSeq.Length + " vehicles of this zone are already out";
            float r = Rules.Units[garage[index].Unit].Radius;
            Vec2 at = spot.Centre + spot.Out * (spot.Half + r + SortieGap);
            ShoveAside(at, r, spot.Side);
            var car = garage[index]; garage.RemoveAt(index);
            int e = VehicleFirst + k;
            carSeq[k] = car.Seq; carPayer[k] = car.Payer;
            ParkVehicle(e, Rules.Pve.Defenders, car.Unit, at, spot.Centre, Tick);
            return null;
        }
        const float SortieGap = 1f;   // 出击的车离车位多远、挤开的车之间空多少（米，占位）

        /// <summary>at 一圈（半径 r）里停着的车往 side（或反过来，那边挡着时）挤开一个车身；挤过去又碰上的接着挤（连续出击互相挤开）。</summary>
        void ShoveAside(Vec2 at, float r, Vec2 side)
        {
            var spots = new List<Vec3>(); var who = new List<int>(); spots.Add(new Vec3(at.X, r, at.Z)); who.Add(-1);   // 每一处：位置、半径（Y）、是哪台车挪过去的（-1 是新出来的那台）
            for (int round = 0; round < carSeq.Length && spots.Count > 0; round++)
            {
                var next = new List<Vec3>(); var nextWho = new List<int>();
                for (int n = 0; n < spots.Count; n++)
                    for (int k = 0; k < carSeq.Length; k++)
                    {
                        int c = VehicleFirst + k; var s = spots[n];
                        if (!E[c].Alive || !E[c].IsCar || c == who[n]) continue;
                        float rc = Rules.Units[E[c].Unit].Radius, need = s.Y + rc + SortieGap;
                        Vec2 d = E[c].M.Pos - new Vec2(s.X, s.Z);
                        if (d.LenSq >= need * need) continue;
                        Vec2 dir = Vec2.Dot(d, side) >= 0f ? side : side * -1f;
                        Vec2 to = new Vec2(s.X, s.Z) + dir * need;
                        if (Terrain.CircleBlocked(Terrain.MainRoom, to.X, to.Z, rc)) { dir = dir * -1f; to = new Vec2(s.X, s.Z) + dir * need; }
                        E[c].M.Pos = to; E[c].M.Y = Terrain.Ground(Terrain.MainRoom, to.X, to.Z, rc, E[c].M.Y + 2f); E[c].M.PeakY = E[c].M.Y;
                        next.Add(new Vec3(to.X, rc, to.Z)); nextWho.Add(c);
                    }
                spots = next; who = nextWho;
            }
        }

        int FormZero(int unit) { var u = Rules.Units[unit]; return u.Form == 0 ? unit : u.OtherForm; }

        /// <summary>地主坐进了一台车（EnterCar 调）：车位上该停的就是这一台（TPL-R44“地主开过的最后一台”）。</summary>
        void CarEntered(int player, int car)
        {
            int k = car - VehicleFirst;
            if ((uint)k >= (uint)carSeq.Length || SlotOf[player] != LandlordSlot || LandlordSlot < 0) return;
            ShownSeq = carSeq[k]; ShownByLandlord = true;
        }

        /// <summary>新造了一台（BuildVehicle 调）：记下它是第几台、谁付的；地主还没开过哪一台的话，车位上该停的就是它（TPL-R44“没有的话就显示最后制造的一台”）。</summary>
        void CarBuilt(int car, int payerSlot)
        {
            int k = car - VehicleFirst;
            carSeq[k] = ++carSerial; carPayer[k] = payerSlot + 1;
            if (!ShownByLandlord) ShownSeq = carSerial;
        }

        /// <summary>
        /// 产区已经有 16 台车，再造一台之前：最早的那台拆掉（收着的、停着的、场上的、正被人开着的都算），素材全退给付钱的人；
        /// 上一局留下来的那种（付钱的人不在这一局的账上）退进产区主人的仓库（TPL-R47）。正被人开着的：人从车里出来。
        /// </summary>
        void RemoveEarliestCar()
        {
            int best = int.MaxValue, inGarage = -1, inSlot = -1;
            for (int g = 0; g < garage.Count; g++) if (garage[g].Seq < best) { best = garage[g].Seq; inGarage = g; }
            for (int k = 0; k < carSeq.Length; k++) if (CarInSlot(k) && carSeq[k] < best) { best = carSeq[k]; inSlot = k; inGarage = -1; }
            int unit, payer;
            if (inGarage >= 0) { unit = garage[inGarage].Unit; payer = garage[inGarage].Payer; garage.RemoveAt(inGarage); }
            else if (inSlot >= 0)
            {
                int e = VehicleFirst + inSlot, driver = DriverOf(e);
                if (driver >= 0) { unit = FormZero(E[driver].Unit); LeaveCar(driver, true); }
                else unit = FormZero(E[e].Unit);
                payer = carPayer[inSlot];
                E[e].Alive = false; E[e].Deployed = false;
                if (ParkedCar == e) ParkedCar = -1;
            }
            else return;
            var cost = Rules.VehicleCost(Rules.Units[unit].Vehicle);
            if (payer > 0) ChargeBuild(payer - 1, cost, -1);
            else for (int m = 0; m < cost.Length; m++) LandlordRefund[m] += cost[m];
        }

        /// <summary>
        /// 打完时这个产区的车（收着的、停着的、场上的、正被人开着的，按造出来的先后；单位都换成没变形的那一种）和车位上该停的是第几台（-1 没有）。
        /// 被打坏的、被拆掉的不在里面。下一局开局全收进停车场（ParkKept），车位上停该停的那一台。
        /// </summary>
        public int[] KeptVehicleUnits(out int shown)
        {
            var all = new List<ZoneCar>(garage);
            for (int k = 0; k < carSeq.Length; k++)
            {
                int e = VehicleFirst + k, driver = DriverOf(e);
                if (!CarInSlot(k) || (driver < 0 && E[e].Faction != Rules.Pve.Defenders)) continue;
                all.Add(new ZoneCar { Unit = FormZero(driver >= 0 ? E[driver].Unit : E[e].Unit), Seq = carSeq[k], Payer = carPayer[k] });
            }
            all.Sort((a, b) => a.Seq.CompareTo(b.Seq));
            shown = all.FindIndex(c => c.Seq == ShownSeq);
            var units = new int[all.Count];
            for (int k = 0; k < units.Length; k++) units[k] = all[k].Unit;
            return units;
        }
    }
}
