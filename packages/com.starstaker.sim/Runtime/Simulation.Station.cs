// 空间站里的八角笼（V0.27.5，STN-R15、R21；规则照 ARE、MAP）：访客从红门、蓝门走进笼子就成了红方、蓝方，出来又是访客。
// 笼子里怎么打、怎么复活、回合、金边、连续金边被移出、换地形，都是公共八角笼原有的那一套（按阵营走），
// 这里只管空间站特有的两件事：“换阵营”，和“被移出的人去哪”（移到笼子外面的大厅里，带着金边和变大的体型，ARE-22、23）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        public const int RemovedToHall = 2;   // Removed 事件的原因：连续金边，被移出笼子、人还在站里（服务器不断开他）
        const float CageHonorSec = 600f;      // 被移出的人金边与变大保持 10 分钟（ARE-22）

        bool[] cageFresh;     // 按席位：刚进笼子、还没走进己方安全区（入场的无敌还没给）
        int[] cageHonorUntil; // 按席位：被移出后金边与变大保持到哪个 tick（0 为没有）

        /// <summary>八角笼里某一方此刻有几个人。</summary>
        public int CageCount(int faction)
        {
            int n = 0;
            for (int q = 0; q < SlotEntity.Length; q++) { int e = SlotEntity[q]; if (E[e].Deployed && E[e].Faction == faction) n++; }
            return n;
        }

        /// <summary>这个人此刻是笼子外面的访客（空间站之外的玩法永远是 false）。</summary>
        bool CageBystander(int e) { return Rules.StationCage && E[e].Faction == StationLayout.Visitors; }

        /// <summary>这个访客正带着被移出时的金边与变大（ARE-22）。客户端按“访客 + 金边”画大一半。</summary>
        public bool CageHonored(int e) { return CageBystander(e) && E[e].Golden; }

        /// <summary>
        /// 每个 tick：站在笼子里或门洞里的访客——从哪一侧的门进来就归哪一方（靠机库那一侧是红门），那一方不满 4 人（ARE-02）就入场：
        /// 战绩从头记（ARE-10）、护盾回满、走进己方安全区时得到入场的无敌（ARE-18）；满员就被挡回门外。
        /// 走出笼子的红方、蓝方变回访客，战绩与金边清掉（ARE-10）。离开了空间站的人把席位还给访客。
        /// </summary>
        void StepStationCage()
        {
            float mid = StationLayout.CageMin.X + StationLayout.CageSize * 0.5f;
            if (cageFresh == null) { cageFresh = new bool[SlotEntity.Length]; cageHonorUntil = new int[SlotEntity.Length]; }
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int e = SlotEntity[q];
                if (!E[e].Deployed) { E[e].Faction = (byte)StationLayout.Visitors; cageFresh[q] = false; cageHonorUntil[q] = 0; continue; }   // 人走了；下一个用这个席位的人进站时会穿上他自己的那一身（肉鸽等级随之重写）
                bool inside = StationLayout.InCageOrGate(E[e].M.Pos), visitor = E[e].Faction == StationLayout.Visitors;
                if (visitor) E[e].Golden = cageHonorUntil[q] > Tick;   // 被移出的人的金边：到时间就没了；别的访客没有金边
                if (inside && visitor)
                {
                    int side = E[e].M.Pos.X < mid ? StationLayout.Red : StationLayout.Blue;
                    if (CageCount(side) >= StationLayout.CageSeats) { PutAtCageDoor(e, side); continue; }
                    CageAdmit(e, side);
                }
                else if (cageFresh[q] && !visitor && PlayerMotor.InsideOwnSafeZone(E[e].M.Room, E[e].M.Pos, E[e].M.Y, Rules.Zones, E[e].Faction, Terrain))
                {
                    // 门洞在安全区外面一格：走进己方安全区的那一刻才给入场的无敌（无敌只在安全区里有效，出了就没了，Motor）
                    cageFresh[q] = false; E[e].M.SafeLeft = Ticks(Rules.SafeInvulnSec);
                }
                else if (!inside && !visitor && E[e].Alive)
                {
                    cageFresh[q] = false;
                    E[e].Faction = (byte)StationLayout.Visitors;
                    ResetCageRecord(e);
                    CageRogue(e, false);
                    E[e].Shield = MaxShieldOf(e);
                    UpdateGolden();   // 领先的人走了，剩下的人重新判定金边（ARE-10）
                }
            }
        }

        /// <summary>入场（ARE-02、10）：成为这一方，战绩从头记，金边与变大没了（ARE-23、32），肉鸽满级（ARE-03），护盾回满；走进己方安全区时再给入场的无敌。</summary>
        void CageAdmit(int e, int side)
        {
            int q = SlotOf[e];
            E[e].Faction = (byte)side;
            ResetCageRecord(e); cageHonorUntil[q] = 0;
            CageRogue(e, true);
            E[e].Shield = MaxShieldOf(e); cageFresh[q] = true;
            Emit(MatchEventType.Joined, e, side, E[e].M.Pos);
        }

        /// <summary>
        /// 把一名访客直接放进笼子里某一方的出生点、当场入场（自动对局、测试用：代打不用自己从指挥室走过来）。入场的规矩和自己走进门是同一段（CageAdmit）。
        /// 那一方满员时返回 false，人不动。
        /// </summary>
        public bool EnterCage(int e, int side)
        {
            if (cageFresh == null) { cageFresh = new bool[SlotEntity.Length]; cageHonorUntil = new int[SlotEntity.Length]; }
            if (E[e].Faction != StationLayout.Visitors || CageCount(side) >= StationLayout.CageSeats) return false;
            E[e].M = OnGround(E[e].M, E[e].M.Room, Rules.Factions[side].Spawn); E[e].M.Vel = new Vec2(0f, 0f);
            CageAdmit(e, side);
            return true;
        }

        /// <summary>
        /// 连续两个回合金边（ARE-21、29）：移出笼子——放到他那一方的门外，变回访客，战绩清掉（ARE-10）；
        /// 金边留着、体型大一半，保持 10 分钟，再进笼子或离开空间站就没了（ARE-22、23）。可以立刻再进（ARE-32）。
        /// </summary>
        void CageSendOut(int e)
        {
            int side = E[e].Faction;
            Emit(MatchEventType.Removed, e, RemovedToHall, E[e].M.Pos);
            E[e].Alive = true; ResetPlayerCombatState(e);
            E[e].Faction = (byte)StationLayout.Visitors;
            ResetCageRecord(e);
            CageRogue(e, false);
            PutAtCageDoor(e, side);
            E[e].Golden = true; cageHonorUntil[SlotOf[e]] = Tick + Ticks(CageHonorSec);
        }

        /// <summary>
        /// 笼子里的肉鸽（ARE-03）：进去时主武器三个方向全 6 级、副武器三个方向全 5 级，副武器充能回满；
        /// 出来时这些临时的等级拿掉（ARE-10），回到身上装备自带的——就是把现在这一身重新穿一遍（Wear：场上自己放的东西也随之消失，护盾回满）。
        /// </summary>
        void CageRogue(int e, bool inCage)
        {
            int q = SlotOf[e];
            if (RogMain == null || q < 0 || Rules.StationCageBare) return;   // 基线对局：不给满级，身上什么等级就是什么等级（STN-R27）
            var g = Rules.Growth;
            for (int d = 0; d < Rog.Dims; d++) RogSec[q][d] = (byte)(inCage ? g.SecMax : g.StartSecLevel);
            if (inCage)
            {
                for (int d = 0; d < Rog.Dims; d++) RogMain[q][d] = (byte)g.MainMax;
                if (SecKind[q] >= 0) SecCharges[q] = SecCapacity(q);
            }
            else if (Worn[q] != null) Wear(e, Worn[q]);
            E[e].M.RogSpeed = (byte)MainLevel(e, Rog.Speed);   // 走路的速度看这一位（和复位时写的是同一个来源）
        }

        void PutAtCageDoor(int e, int side) { E[e].M = OnGround(E[e].M, E[e].M.Room, StationLayout.CageDoorstep(side)); E[e].M.Vel = new Vec2(0f, 0f); }

        void ResetCageRecord(int e)
        {
            E[e].Kills = E[e].Deaths = E[e].RoundKills = E[e].RoundDeaths = 0;
            E[e].Golden = false; prevRoundGolden[e] = false;
        }
    }
}
