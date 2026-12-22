// 设施状态与供电（统一架构 A3 第二步；ARC-06、ARC-R07、R09、R11、R12、R38；GDD-06-R015.4；用户 2026-12-12 06:57 的四点）。
// 每栋建筑只回答一个问题：现在工作吗（FortBuildingWorking）。不工作的原因是并列的几个标记（BuildingDown），谁设谁清：
//   Destroyed    被打成废墟（ARC-R09：功能一起停摆）
//   Unpowered    电不够，按先后被断开（恢复供电后自动恢复）
//   SwitchedOff  地主在产区的供电计划里把它关了（STN-R67 第 3 步，ZonePower.cs）：不用电、不工作；同时带着 Unpowered（没电的后果一样：传送门不能用、浮空的落地）
//   Infiltrated  内部空间被渗透（ARC-R12：无限持续，这一局不恢复）。渗透的玩法在 A5；这里只有状态与它的后果。
//                ARC-R56（用户 2026-12-12 07:29）：被渗透的建筑仍在运行、照样占电，只是不产出结果——炮台不开火、车间不出机器人、能源设施完全不发电
// 武器、车间只读“工作吗”，不关心原因。
// 电是此刻的功率，每个 tick 重算：供电 = 正在工作的能源设施 × EnergyOutput；按 PowerClass 的先后、同一级里按建筑编号，一栋一栋地给，
// 给到第一栋不够的为止，它和排在它后面的全部断开（先后严格：排在后面的不会越过前面的拿到电）。
using System;

namespace StarStaker.Sim
{
    /// <summary>
    /// 断电的先后（数字小的先保）。传送门 > 悬浮 > 移动：ARC-R38（用户 2026-12-11 23:22）。
    /// 外墙武器 > 机器人车间 > 其他：用户 2026-12-12 06:57。前三种现在还没有耗电的东西，先把次序写在这一处。
    /// 开着的载具排在最后（ARC-R274，用户 2026-12-13 21:23：“总能源是指堡垒能源分配，载具的所有机关都会额外消耗能源”；ARC-R277 断电先后选了“排在最后”）：
    /// 一辆车算一个用电的，几辆车按玩家的位置先后。
    /// </summary>
    public enum PowerClass { Portal = 0, Hover = 1, Move = 2, WallWeapon = 3, Workshop = 4, Other = 5, Vehicle = 6 }

    [Flags]
    public enum BuildingDown : byte { None = 0, Destroyed = 1, Unpowered = 2, Infiltrated = 4, Constructing = 8, SwitchedOff = 16 }   // Constructing：当场建造还没建成（TPL-R15，FortBuild.cs）

    public sealed partial class Simulation
    {
        /// <summary>每栋建筑此刻不工作的原因（没有堡垒时为空）。</summary>
        public BuildingDown[] FortDown = new BuildingDown[0];
        /// <summary>此刻的供电与耗电（耗电：所有想用电的建筑合计，不管给没给上）。</summary>
        public float PowerSupply, PowerDemand;

        public bool FortBuildingWorking(int b) { return FortDown[b] == BuildingDown.None; }

        /// <summary>有没有一座正在工作的、种类是 kind 的设施。</summary>
        public bool AnyFacilityWorking(FacilityKind kind) { return WorkingFacility(kind) >= 0; }

        /// <summary>守方自己的第一座正在工作（建好了、没毁、有电、没被渗透）的 kind 设施是哪一栋；没有返回 -1。只算守方玩家的（土著的车间不给玩家出舱、造车，TPL-R58）。</summary>
        int WorkingFacility(FacilityKind kind)
        {
            for (int b = 0; b < FortDown.Length; b++)
                if (Terrain.Fort.Units[b].Class == PartClass.Facility && Terrain.Fort.Units[b].Kind == kind && FortBuildingWorking(b) && !Terrain.FortBuildingIsNative(b)) return b;
            return -1;
        }

        /// <summary>
        /// 第 b 栋建筑的内部空间被渗透（ARC-R07、R11、R12、R56）：仍在运行、照样占电，但不产出结果——外墙上的武器停摆；能源设施完全不发电；车间停产。无限持续。
        /// 渗透的玩法（A5）之后调这里；现在只有测试调。已经被毁的建筑不能再被渗透（ARC-R03：外墙破坏以后内部世界不再允许进入）。
        /// </summary>
        public void InfiltrateFortBuilding(int b)
        {
            if ((uint)b >= (uint)FortDown.Length) throw new ArgumentOutOfRangeException("b", "the fortress has " + FortDown.Length + " buildings, got " + b);
            if (!Terrain.FortBuildingAlive(b)) throw new InvalidOperationException("fortress building " + b + " is a ruin; a destroyed building cannot be infiltrated (ARC-R03)");
            FortDown[b] |= BuildingDown.Infiltrated;
            StepFortPower();
        }

        // 产区的供电计划对到这一座的每栋建筑上（ZonePower.cs）：关着的、排过先后的（按先后）。堡垒换了一座（当场建造、地主换了）就重对一遍
        bool[] powerOff = new bool[0], powerRanked = new bool[0]; int[] powerOrder = new int[0]; Baked powerPlanFor;
        string powerPlanLive;   // 对局里改过的供电计划（RestartPower）；null：照开局时规则集里的
        int powerRestartUntil;  // 电力系统重启到第几个 tick 为止
        string PowerPlanNow { get { return powerPlanLive ?? Rules.Pve.Fort.PowerPlan; } }
        /// <summary>电力系统正在重启（STN-R118.2）。</summary>
        public bool PowerRestarting { get { return Tick < powerRestartUntil; } }

        /// <summary>
        /// 地主在局外改了这个产区的供电计划，对局开着（STN-R118.2“当场生效，只不过是一个电力系统重启的过程”）：换成新计划，电力系统重启——
        /// PowerRestartSec 秒里守方不浮空的建筑都断电（浮空的外墙照常供电，不然会掉下来），之后照新计划供电。发一个 PowerRestart 事件。
        /// plan 的写法见 ZonePower.cs（空的是没有计划）；写错抛 FormatException，什么都不变。
        /// </summary>
        public void RestartPower(string plan)
        {
            ZonePower.Parse(plan ?? "");   // 先验一遍：写错就什么都不变
            powerPlanLive = plan ?? ""; powerPlanFor = null;
            int ticks = Math.Max(1, Ticks(Rules.Pve.Fort.PowerRestartSec));
            powerRestartUntil = Tick + ticks;
            Emit(MatchEventType.PowerRestart, -1, 0, default(Vec2), ticks);
            StepFortPower();
        }
        void ResolvePowerPlan()
        {
            if (ReferenceEquals(powerPlanFor, Terrain.Fort) && powerOff.Length == FortDown.Length) return;
            powerPlanFor = Terrain.Fort; int n = FortDown.Length;
            powerOff = new bool[n]; powerRanked = new bool[n]; powerOrder = new int[0];
            string text = PowerPlanNow;
            if (n == 0 || string.IsNullOrEmpty(text)) return;
            PowerEntry[] plan;
            try { plan = ZonePower.Parse(text); } catch (FormatException e) { throw new ArgumentException("Pve.Fort.PowerPlan: " + e.Message); }
            var rank = new int[n];
            ZonePower.Resolve(Terrain.Fort, plan, rank, powerOff);
            for (int b = 0; b < n; b++) if (Terrain.FortBuildingIsNative(b)) { rank[b] = 0; powerOff[b] = false; }   // 土著的建筑不归地主的计划管
            powerOrder = ZonePower.Ranked(rank);
            foreach (int b in powerOrder) powerRanked[b] = true;
        }

        /// <summary>
        /// 游历里的供电（STN-R119.2“游历也要供电，电力不足就显现出来”；取代 r565 的“游历里不供电”）：游历没有对局的那一步，这里每一步算一遍，
        /// 和对局同一段（StepFortPower）、同一份供电计划。开着的车不在游历的电网上（游历里不打仗，车照常开）。断电的情况变了 FortPowerSeq 加一，宿主发给在场的人。
        /// </summary>
        void StepVisitPower()
        {
            if (!Terrain.HasFort) return;
            if (FortDown.Length != Terrain.FortBuildings) InitFortPower();
            MarkConstruction(); StepFortPower();
            int sig = (int)PowerSupply * 7919 ^ (int)PowerDemand;
            for (int b = 0; b < FortDown.Length; b++) sig = sig * 31 + (int)FortDown[b];
            if (sig != powerSig) { powerSig = sig; FortPowerSeq++; }
        }
        int powerSig = int.MinValue;
        /// <summary>游历里断电的情况（每栋停摆的原因、发电、用电）变了几次（宿主看它决定发不发 SFortPower）。</summary>
        public int FortPowerSeq;

        void InitFortPower()
        {
            FortDown = new BuildingDown[Terrain.FortBuildings];
            InitFortFloat();
            StepFortPower();
        }

        /// <summary>这栋建筑想用多少电、排在哪一级。不用电的返回 0。被渗透的建筑照样占电（ARC-R07、ARC-R56）：渗透的意思是它仍在运行、只是不产出结果。</summary>
        float PowerWanted(int b, out PowerClass cls)
        {
            cls = PowerClass.Other;
            if ((FortDown[b] & (BuildingDown.Destroyed | BuildingDown.Constructing | BuildingDown.SwitchedOff)) != 0) return 0f;   // 还在建的不用电（第二十七节第 2 条；审查 D5）
            float want = BuildingPower(Terrain.Fort, b, Rules, out cls);
            // 指挥室（ARC-R366）：只有复活点时不耗电；有传送门时按绑了载具的扇数耗电，排在最前（ARC-R38、R54）
            if (Terrain.IsCommandBuilding(b)) { int bound = PortalsBound(); if (bound > 0) { cls = PowerClass.Portal; want += bound * Rules.Pve.Fort.Command.PortalPower; } }
            return want;
        }

        /// <summary>
        /// 一栋完好的建筑要用多少电、排在哪一级（对局里与编辑器检查“耗电不超过发电”同一段，ARC-R302）。
        /// 粘在这一栋上的攻击组件、门和机关各耗各的电（ARC-R298、R301，与载具同一张 VehicleRules.Power）：外墙排在“外墙武器”那一级。
        /// </summary>
        public static float BuildingPower(Baked fort, int b, MatchRuleSet rules, out PowerClass cls)
        {
            var u = fort.Units[b];
            float arms = 0f;
            foreach (int k in u.Solids)
            {
                var p = fort.Parts[k];
                if (p.Class == PartClass.Door) arms += rules.Pve.Fort.DoorPower;   // 门也是会动的机关（ARC-R305、R273）
                else if (Bake.IsFloat(p)) continue;                               // 浮空组件的电另算，排“悬浮”那一级（FloatPower）
                else if (Bake.IsAttachment(p)) arms += rules.Vehicles.Power[(int)p.Vehicle];
            }
            if (u.Class == PartClass.Wall) { cls = PowerClass.WallWeapon; return arms; }
            cls = Facilities.Of(u.Kind).Power;   // 设施排在哪一级按种类查表；自己耗多少电见 FortRules.FacilityPower
            return rules.Pve.Fort.FacilityPower(u.Kind) + arms;
        }

        /// <summary>
        /// 粘在第 b 栋上的浮空组件要用多少电（ARC-R405；与载具的浮空器同一张 VehicleRules.Power）。排在“悬浮”那一级（ARC-R54），比这一栋别的用电先保；
        /// 这一级给不上，这一栋就断电（ARC-R403 断电就坠落）。
        /// </summary>
        public static float FloatPower(Baked fort, int b, MatchRuleSet rules)
        {
            float want = 0f;
            foreach (int k in fort.Units[b].Solids) if (Bake.IsFloat(fort.Parts[k])) want += rules.Vehicles.Power[(int)VehicleKind.Hover];
            return want;
        }

        /// <summary>同上，对局里此刻的：被单独打掉的浮空组件不再耗电。</summary>
        float FloatPowerNow(int b)
        {
            float want = 0f;
            foreach (int k in Terrain.Fort.Units[b].Solids) if (Bake.IsFloat(Terrain.Fort.Parts[k]) && !Terrain.FortFloatGone(k)) want += Rules.Vehicles.Power[(int)VehicleKind.Hover];
            return want;
        }

        /// <summary>每个 tick 一次（有建筑被毁、被渗透时也立刻算一次）：重算每栋建筑的状态、供电与耗电。</summary>
        void StepFortPower()
        {
            int n = FortDown.Length;
            if (n == 0) return;
            var f = Rules.Pve.Fort;
            ResolvePowerPlan();
            // 两张网（TPL-R55、R57 第 2 条）：土著的建筑只吃土著的能源（网 1），守方玩家的只吃自己的（网 0）；开着的载具在玩家那张网上
            float supply = 0f, demand = 0f, nativeSupply = 0f;
            for (int b = 0; b < n; b++)
            {
                FortDown[b] &= ~(BuildingDown.Destroyed | BuildingDown.Unpowered | BuildingDown.SwitchedOff);
                if (!Terrain.FortBuildingAlive(b)) FortDown[b] |= BuildingDown.Destroyed;
                if (powerOff[b]) FortDown[b] |= BuildingDown.SwitchedOff | BuildingDown.Unpowered;   // 地主关着的：不发电、不用电、不工作
                if (Terrain.Fort.Units[b].Kind == FacilityKind.Energy && FortDown[b] == BuildingDown.None) { if (Terrain.FortBuildingIsNative(b)) nativeSupply += f.EnergyOutput; else supply += f.EnergyOutput; }
            }
            float left = supply, nativeLeft = nativeSupply; bool cut = false, nativeCut = false;
            // 地主排过先后的（供电计划）：照排的一栋一栋给，不分级；每栋先给它的浮空组件、再给它自己。没排过的在后面照级别给
            for (int k = 0; k < powerOrder.Length; k++)
            {
                int b = powerOrder[k]; PowerClass cls;
                for (int part = 0; part < 2; part++)
                {
                    float want = part == 0 ? ((FortDown[b] & (BuildingDown.Destroyed | BuildingDown.SwitchedOff)) != 0 ? 0f : FloatPowerNow(b)) : PowerWanted(b, out cls);
                    if (want <= 0f) continue;
                    demand += want;
                    if (!cut && want <= left) { left -= want; continue; }
                    cut = true; FortDown[b] |= BuildingDown.Unpowered;
                }
            }
            for (int c = 0; c <= (int)PowerClass.Other; c++)
                for (int b = 0; b < n; b++)
                {
                    if (powerRanked[b]) continue;
                    PowerClass cls; float want = PowerWanted(b, out cls);
                    if (c == (int)PowerClass.Hover) { want = (FortDown[b] & (BuildingDown.Destroyed | BuildingDown.SwitchedOff)) != 0 ? 0f : FloatPowerNow(b); cls = PowerClass.Hover; }
                    if (want <= 0f || (int)cls != c) continue;
                    if (Terrain.FortBuildingIsNative(b))
                    {
                        if (!nativeCut && want <= nativeLeft) { nativeLeft -= want; continue; }
                        nativeCut = true; FortDown[b] |= BuildingDown.Unpowered; continue;
                    }
                    demand += want;
                    if (!cut && want <= left) { left -= want; continue; }
                    cut = true; FortDown[b] |= BuildingDown.Unpowered;
                }
            // 开着的载具（ARC-R274）：建筑都给过了，剩下的电按玩家的位置先后一辆一辆给；给不上的那辆和它后面的都断电（开不动，浮空的落地）
            if (Driving != null && Rules.Pve.Active)   // 游历里开着的车不在电网上（StepVisitPower）
                for (int q = 0; q < Driving.Length; q++)
                {
                    if (Driving[q] < 0) continue;
                    int i = SlotEntity[q]; float want = Rules.Units[E[i].Unit].Power;
                    demand += want;
                    if (!cut && want <= left) { left -= want; E[i].M.NoPower = false; continue; }
                    cut = true; E[i].M.NoPower = true;
                }
            // 电力系统重启中（STN-R118.2）：守方不浮空的建筑都断电（浮空的外墙照常供电，不然会掉下来）；土著的那张网不受影响
            if (Tick < powerRestartUntil)
                for (int b = 0; b < n; b++) if (!Terrain.FortBuildingIsNative(b) && FloatPowerNow(b) <= 0f) FortDown[b] |= BuildingDown.Unpowered;
            PowerSupply = supply; PowerDemand = demand;
        }
    }
}
