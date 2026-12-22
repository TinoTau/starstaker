// 八角笼的进出、回合、金边与地形轮换（V0.25.4–V0.25.6）。
// 这些行为全部由规则集里的数据开关控制（TDD-05 A2），不按模式名分支；计时在服务器（A10）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        public int RoundIndex = 1;        // 当前回合序号，从 1 开始
        public int RoundTicksLeft;        // 当前回合剩余 tick
        public int TerrainIndex;          // 当前地形模板序号
        public int RoundsUntilTerrain;    // 距下次地形轮换还有几个回合（含当前回合）
        bool[] prevRoundGolden;

        public const int RemovedConsecutiveGolden = 1;

        void InitArena()
        {
            prevRoundGolden = new bool[Count];
            RoundTicksLeft = Rules.RoundSec > 0f ? Ticks(Rules.RoundSec) : 0;
            RoundsUntilTerrain = Rules.RoundsPerTerrain;
        }

        /// <summary>距离下次地形轮换的 tick 数；不轮换时为 -1。计分牌提前 30 秒预告用（MAP-04）。</summary>
        public int TicksUntilTerrainChange
        {
            get
            {
                if (Rules.RoundsPerTerrain <= 0 || Rules.RoundSec <= 0f) return -1;
                return RoundTicksLeft + (RoundsUntilTerrain - 1) * Ticks(Rules.RoundSec);
            }
        }

        /// <summary>
        /// 玩家战斗状态的唯一复位：入场、换地形、死亡复活都调它。护盾回满，重新获得安全区无敌（ARE-18、ARE-27）。
        /// 运动状态整个换成新的，只留位置、朝向与飞行等级（装备词条），所以 MotorState 以后加字段不用回来改这里。
        /// </summary>
        void ResetPlayerCombatState(int i)
        {
            E[i].Shield = MaxShieldOf(i);
            E[i].M = new MotorState { Room = E[i].M.Room, Pos = E[i].M.Pos, Facing = E[i].M.Facing, Flight = E[i].M.Flight, SafeLeft = Ticks(Rules.SafeInvulnSec), RogSpeed = (byte)MainLevel(i, Rog.Speed), AttrSpeed = AttrOf(i, Attr.Speed),
                FlaskCharges = E[i].M.FlaskCharges };   // 血瓶剩几次不因死亡而变（EQP-33；2026-12-10 实测发现复活后变成 0）
            E[i].PendLeft = 0;
            E[i].FocusTicks = 0; E[i].FocusTarget = -1; E[i].BeamUntilTick = 0;
            E[i].StaggerCount = 0; E[i].StaggerImmuneUntil = 0;
            E[i].Target = -1;
        }

        /// <summary>
        /// 坐船来的玩家自己挑的落点（STN-R50、R51）：按实体记，各有各的船。没挑的不在这张表里，船停在产区自动定的那一处。
        /// 入场前记下（JoinPlayer 带落点的那个），离场时清掉。
        /// </summary>
        readonly System.Collections.Generic.Dictionary<int, Vec2> arrivePick = new System.Collections.Generic.Dictionary<int, Vec2>();
        Vec2 joinPick; bool joinPicked;   // 正在入场的这一个人挑的落点（JoinPlayer 里用一下）

        /// <summary>实体 i 的船停在哪（没挑落点、挑的地方落不了：产区自动定的那一处）。</summary>
        public ShipSpot ShipOf(int i)
        {
            Vec2 pick;
            return arrivePick.TryGetValue(i, out pick) ? Terrain.SpotFor(pick, true) : Terrain.SpotFor(default(Vec2), false);
        }

        /// <summary>坐船入场、自己挑了落点（产区里的坐标）。别的和 JoinPlayer(faction, unit) 一样。</summary>
        public int JoinPlayer(int faction, int unit, Vec2 arrive)
        {
            joinPick = arrive; joinPicked = true;
            try { return JoinPlayer(faction, unit); }
            finally { joinPicked = false; }
        }

        /// <summary>
        /// 加入一个阵营的空席位（ARE-02：有空位即可加入，不强制人数平衡）。faction 为 -1 时进人少的一方。
        /// 返回实体编号；没有空位返回 -1。
        /// </summary>
        public int JoinPlayer(int faction, int unit)
        {
            if (faction < 0)
            {
                int best = -1, bestN = int.MaxValue;
                for (int f = 0; f < Rules.Factions.Length; f++)
                {
                    int present = 0, free = 0;
                    for (int q = 0; q < SlotEntity.Length; q++)
                    {
                        int e = SlotEntity[q];
                        if (E[e].Faction != f) continue;
                        if (E[e].Deployed) present++; else free++;
                    }
                    if (free > 0 && present < bestN) { bestN = present; best = f; }
                }
                faction = best;
                if (faction < 0) return -1;
            }
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (E[i].Faction != faction || E[i].Deployed) continue;
                E[i].Unit = (short)unit;
                E[i].Deployed = true; E[i].Alive = true;
                E[i].Kills = E[i].Deaths = E[i].RoundKills = E[i].RoundDeaths = 0; // 再次进入重新统计（ARE-10）
                E[i].Golden = false; prevRoundGolden[i] = false;
                ResetPlayerCombatState(i);
                if (joinPicked) arrivePick[i] = joinPick; else arrivePick.Remove(i);   // 这个席位上一个人挑的落点不留给下一个人
                { int room; Vec2 at = SpawnPoint(i, out room); E[i].M = OnGround(E[i].M, room, at); }
                if (Rules.Inner.Enabled)
                {
                    InnerReached[q] = false; InnerJoinTick[q] = Tick; InnerPlace(i);   // 新进来的人还没到过终点：到了也报一次（ARC-R188）；用时从现在算（ARC-R191）
                    // 单人闯关（ARC-R195）：进来时房间里只有他才算；他一进来，已经在里面的人也都不再是一个人了
                    for (int o = 0; o < SlotEntity.Length; o++) InnerSolo[o] = false;
                    InnerSolo[q] = PlayersPresent() == 1;
                }
                if (RogMain != null) E[i].M.FlaskCharges = (byte)Rules.Growth.Flask.Charges; // 血瓶：入场时满的（EQP-33）
                inCount[q] = 0; LastInput[q] = default(InputCmd); LastSeq[q] = 0; LastClientTime[q] = 0;
                Emit(MatchEventType.Joined, i, faction, E[i].M.Pos);
                if (PlayTap != null) PlayTap.Joined(Tick, i, unit);
                return i;
            }
            return -1;
        }

        /// <summary>退出：立即移除计分牌记录、统计与战斗状态，并重新判定金边（ARE-10）。</summary>
        public void LeavePlayer(int i)
        {
            if ((uint)i >= (uint)Count || SlotOf[i] < 0 || !E[i].Deployed) return;
            E[i].Deployed = false; E[i].Alive = false;
            ForgetAway(SlotOf[i]);   // 在内部世界里的人走了：外面这边当他出来了，不算通关
            E[i].Kills = E[i].Deaths = E[i].RoundKills = E[i].RoundDeaths = 0;
            E[i].Golden = false; prevRoundGolden[i] = false;
            inCount[SlotOf[i]] = 0;
            ForgetPayer(SlotOf[i]);   // 他付的机器人、车不再按这个席位退（会换人）
            ForgetSeatLevels(SlotOf[i]);   // 对手档案定的肉鸽起始等级是给这个人的，不留给下一个坐这个席位的人（OpponentProfile.cs）
            Emit(MatchEventType.Left, i, 0, E[i].M.Pos);
            if (Rules.RoundSec > 0f) UpdateGolden();
        }

        /// <summary>金边：当前回合击杀最高且至少一次击杀；并列共享；实时转移（ARE-07）。</summary>
        void UpdateGolden()
        {
            int max = 0;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (E[i].Deployed && E[i].RoundKills > max) max = E[i].RoundKills;
            }
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (CageBystander(i)) continue;   // 空间站：笼子外面的访客不参加金边的判定（被移出的人带着的金边另算，Simulation.Station.cs）
                E[i].Golden = E[i].Deployed && max > 0 && E[i].RoundKills == max;
            }
        }

        void UpdateArenaClock()
        {
            if (Rules.RoundSec <= 0f) return;
            // 回合时钟不因空场暂停（ARE-17）
            if (--RoundTicksLeft > 0) return;

            // 回合结束。先判定连续金边（ARE-29、ARE-30、ARE-31），再清除回合统计
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                bool golden = E[i].Deployed && E[i].Golden;
                if (golden && prevRoundGolden[i] && Rules.RemoveOnConsecutiveGolden)
                {
                    if (Rules.StationCage) { CageSendOut(i); continue; }   // 空间站：移出笼子、人还在站里，带着金边与变大（ARE-22、23）
                    // 强制移出按 ARE-10 处理。单独的八角笼这里只发事件（没有大厅可去）。
                    Emit(MatchEventType.Removed, i, RemovedConsecutiveGolden, E[i].M.Pos);
                    LeavePlayer(i);
                    continue;
                }
                prevRoundGolden[i] = golden;
            }

            bool rotate = false;
            if (Rules.RoundsPerTerrain > 0 && --RoundsUntilTerrain <= 0)
            {
                RoundsUntilTerrain = Rules.RoundsPerTerrain;
                rotate = Rules.TerrainTemplates != null && Rules.TerrainTemplates.Length > 0;
            }
            if (rotate) RotateTerrain();

            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                E[i].RoundKills = 0; E[i].RoundDeaths = 0; E[i].Golden = false; // ARE-06、MAP-06
            }
            RoundIndex++;
            RoundTicksLeft = Ticks(Rules.RoundSec);
            Emit(MatchEventType.RoundStart, RoundIndex, 0, new Vec2(0, 0));
        }

        /// <summary>地形轮换（MAP-02、MAP-05、MAP-06、MAP-11、ARE-27）。</summary>
        public void RotateTerrain()
        {
            var tpl = Rules.TerrainTemplates;
            // 随机轮换，不连续重复（MAP-02）
            int next = TerrainIndex;
            if (tpl.Length > 1) { next = rng.Range(0, tpl.Length - 1); if (next >= TerrainIndex) next++; }
            TerrainIndex = next;
            Terrain.LoadArenaTemplate(Terrain.MainRoom, tpl[next], Rules.Octagon, Rules.Zones);
            ProjCount = 0; // 清除残留弹道
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed || CageBystander(i)) continue;   // 空间站：换的只是笼子里的掩体，笼子外面的人不动
                // 全员满状态回到己方安全区；复活倒计时中的玩家取消倒计时，不计额外死亡（MAP-11）；视同复活，重新获得无敌（ARE-27）
                E[i].Alive = true;
                ResetPlayerCombatState(i);
                { int room; Vec2 at = SpawnPoint(i, out room); E[i].M = OnGround(E[i].M, room, at); }
                if (Rules.Inner.Enabled) InnerPlace(i);
            }
            Emit(MatchEventType.TerrainChanged, next, 0, new Vec2(0, 0));
        }
    }
}
