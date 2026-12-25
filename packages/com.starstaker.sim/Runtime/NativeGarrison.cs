// 有土著堡垒的占领局：土著的驻军（TPL-R55“土著既守堡垒”；TPL-R57 第 4、6 条；V0.27.6 第六十五节第三步）。
// 开局就在土著堡垒里，各守一处岗位，和内部关卡的守卫同一套（Posted，ARC-R106、R115）：敌人走到岗位 RobotLeashDist 以内就出来打，追出去就回岗位。
// 驻军里一只首领守在土著的指挥室旁（占的是首领的位置 bossFirst）：玩家的运输船落在它够得着的地方，它就主动来打（TPL-R57 第 6 条）。
// 驻军不刷新；首领打死不算赢（Pve.cs PveDeath），照旧掉落。派来的兵照占领空地的节奏，不出首领（StepPve）。数都是占位（PveRules.GarrisonByCiv）。
// 驻军随小队人数打折，和派来的兵同一个比例（PveRules.SpawnMul；TPL-R68“按照单人难度来调整游戏难度”）：GarrisonByCiv 是 4 人份的，含首领；首领每局一只。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        int garFirst = -1, garCount;

        /// <summary>首领以外的驻军有几个（只有有土著堡垒的占领局有）：4 人份的数（含首领）× 人数比例，四舍五入，再减去首领那一只。</summary>
        static int GarrisonSlots(MatchRuleSet rules, int party)
        {
            var p = rules.Pve;
            if (!p.HasNativeFort) return 0;
            int civ = Math.Max(0, Math.Min(p.GarrisonByCiv.Length - 1, p.CivLevel));
            return Math.Max(0, (int)Math.Round(p.GarrisonByCiv[civ] * p.SpawnMul(party)) - 1);
        }

        public int GarrisonFirst { get { return garFirst; } }
        public int GarrisonCount { get { return garCount; } }

        void InitGarrison(ref int idx)
        {
            garFirst = idx; garCount = GarrisonSlots(Rules, Rules.Pve.Party);
            for (int k = 0; k < garCount; k++) Spawn(idx++, EntityKind.Monster, Rules.WildFaction, (short)Rules.Pve.NativeGrunt, Terrain.MainRoom, new Vec2(0, 0), false);
        }

        /// <summary>开战时驻军上岗：岗位在土著建筑围起来的范围里绕一圈；首领在指挥室旁。</summary>
        void PlaceGarrison()
        {
            var p = Rules.Pve; var t = Terrain;
            if (!p.HasNativeFort || !t.HasFort) return;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue; int command = -1;
            for (int b = 0; b < t.FortBuildings; b++)
            {
                if (!t.FortBuildingIsNative(b)) continue;
                var u = t.Fort.Units[b];
                x0 = Math.Min(x0, u.Min.X); z0 = Math.Min(z0, u.Min.Z); x1 = Math.Max(x1, u.Max.X); z1 = Math.Max(z1, u.Max.Z);
                if (u.IsCommand) command = b;
            }
            if (x0 > x1) return;
            garCount = Math.Min(garCount, GarrisonSlots(Rules, PartySize));   // 有人没来：按到了的人数算，多留的位置空着
            var c = new Vec2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f); float hx = (x1 - x0) * 0.5f, hz = (z1 - z0) * 0.5f;
            int elites = (int)Math.Round(garCount * p.GarrisonEliteShare);
            for (int k = 0; k < garCount; k++)
            {
                float a = k * 2f * (float)Math.PI / Math.Max(1, garCount);
                int unit = k < elites ? p.NativeElite : p.Behaviour.Shooters && rng.Next01() < p.ShooterShare ? p.NativeShooter : p.NativeGrunt;
                Post(garFirst + k, unit, c + new Vec2((float)Math.Cos(a) * hx * 0.6f, (float)Math.Sin(a) * hz * 0.6f));
            }
            if (command < 0) return;
            BossCount = 1; bossesOut = true;
            Post(bossFirst, p.NativeBoss, t.Fort.Units[command].Centre);
        }

        /// <summary>在 near 附近找一块空地上场，守在那里（守卫的规矩：Posted，岗位是上场的那一点）。</summary>
        void Post(int i, int unit, Vec2 near)
        {
            Place(i, unit, FindFree(Terrain.MainRoom, near, Rules.Units[unit].Radius * 4f + 4f));
            E[i].Posted = true;
        }
    }
}
