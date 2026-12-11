// 设施状态与供电（统一架构 A3 第二步；ARC-06、ARC-R07、R09、R11、R12、R38；GDD-06-R015.4；用户 2026-12-12 06:57 的四点）。
// 每栋建筑只回答一个问题：现在工作吗（FortBuildingWorking）。不工作的原因是并列的几个标记（BuildingDown），谁设谁清：
//   Destroyed    被打成废墟（ARC-R09：功能一起停摆）
//   Unpowered    电不够，按先后被断开（恢复供电后自动恢复）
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
    /// </summary>
    public enum PowerClass { Portal = 0, Hover = 1, Move = 2, WallWeapon = 3, Workshop = 4, Other = 5 }

    [Flags]
    public enum BuildingDown : byte { None = 0, Destroyed = 1, Unpowered = 2, Infiltrated = 4 }

    public sealed partial class Simulation
    {
        /// <summary>每栋建筑此刻不工作的原因（没有堡垒时为空）。</summary>
        public BuildingDown[] FortDown = new BuildingDown[0];
        /// <summary>此刻的供电与耗电（耗电：所有想用电的建筑合计，不管给没给上）。</summary>
        public float PowerSupply, PowerDemand;

        public bool FortBuildingWorking(int b) { return FortDown[b] == BuildingDown.None; }

        /// <summary>有没有一座正在工作的、种类是 kind 的设施。</summary>
        public bool AnyFacilityWorking(FacilityKind kind)
        {
            for (int b = 0; b < FortDown.Length; b++)
                if (Terrain.Fort.Units[b].Kind == kind && Terrain.Fort.Units[b].Class == PartClass.Facility && FortBuildingWorking(b)) return true;
            return false;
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

        void InitFortPower()
        {
            FortDown = new BuildingDown[Terrain.FortBuildings];
            StepFortPower();
        }

        /// <summary>这栋建筑想用多少电、排在哪一级。不用电的返回 0。</summary>
        float PowerWanted(int b, out PowerClass cls)
        {
            var f = Rules.Pve.Fort; var u = Terrain.Fort.Units[b];
            cls = PowerClass.Other;
            if ((FortDown[b] & BuildingDown.Destroyed) != 0) return 0f;
            // 被渗透的建筑照样占电（ARC-R07、ARC-R56）：渗透的意思是它仍在运行、只是不产出结果
            if (u.Class == PartClass.Wall) { cls = PowerClass.WallWeapon; return f.TurretPower; }
            if (u.Kind == FacilityKind.Workshop) { cls = PowerClass.Workshop; return f.WorkshopPower; }
            return 0f;
        }

        /// <summary>每个 tick 一次（有建筑被毁、被渗透时也立刻算一次）：重算每栋建筑的状态、供电与耗电。</summary>
        void StepFortPower()
        {
            int n = FortDown.Length;
            if (n == 0) return;
            var f = Rules.Pve.Fort;
            float supply = 0f, demand = 0f;
            for (int b = 0; b < n; b++)
            {
                FortDown[b] &= ~(BuildingDown.Destroyed | BuildingDown.Unpowered);
                if (!Terrain.FortBuildingAlive(b)) FortDown[b] |= BuildingDown.Destroyed;
                if (Terrain.Fort.Units[b].Kind == FacilityKind.Energy && FortDown[b] == BuildingDown.None) supply += f.EnergyOutput;
            }
            float left = supply; bool cut = false;
            for (int c = 0; c <= (int)PowerClass.Other; c++)
                for (int b = 0; b < n; b++)
                {
                    PowerClass cls; float want = PowerWanted(b, out cls);
                    if (want <= 0f || (int)cls != c) continue;
                    demand += want;
                    if (!cut && want <= left) { left -= want; continue; }
                    cut = true; FortDown[b] |= BuildingDown.Unpowered;
                }
            PowerSupply = supply; PowerDemand = demand;
        }
    }
}
