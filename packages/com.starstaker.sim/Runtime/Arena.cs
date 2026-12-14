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

        /// <summary>实体 i 出生、复活的地方；room 是那个地方所在的房间。</summary>
        Vec2 SpawnPoint(int i, out int room)
        {
            room = Terrain.MainRoom; // 阵营与小队的出生点、安全区以外的出生点都在主房间（单房间玩法）
            if (Rules.Inner.Enabled) { var mark = InnerMark(i); room = mark.Room; return mark.Pos; }   // 内部关卡：起点、检查点或能量站所在的房间
            if (UsesCommandRoom(i) && Terrain.CommandRoomOpen) return CommandSpawn(i);   // 有指挥室的堡垒：守方在指挥室里出生、复活（ARC-R350、R351）
            int f = E[i].Faction;
            // 有安全区则在己方安全区内（ARE-04）
            for (int z = 0; z < Rules.Zones.Count; z++)
            {
                var zv = Rules.Zones[z];
                if ((zv.Flags & ZoneFlags.SafeZone) == 0 || zv.Owner != f) continue;
                for (int k = 0; k < 32; k++)
                {
                    Vec2 p;
                    if (zv.Radius > 0f)
                    {
                        // 圆形安全区：在圆内随机取一点
                        float q = (zv.Radius - Rules.SafeSpawnMargin) * Rules.SafeSpawnRadiusFraction, py;
                        Terrain.ShapeOf(zv.Room).FromLocal(zv.Center, 0f, new Vec2(rng.Range(-q, q), rng.Range(-q, q)), 0f, out p, out py);
                    }
                    else { float m = Rules.SafeSpawnMargin; p = new Vec2(rng.Range(zv.Min.X + m, zv.Max.X - m), rng.Range(zv.Min.Z + m, zv.Max.Z - m)); }
                    if (!Terrain.CircleBlocked(zv.Room, p.X, p.Z, Rules.SafeSpawnClearRadius)) { room = zv.Room; return p; }
                }
            }
            if (Rules.Squad.Active && SquadSpawns.Length > f && SquadSpawns[f] != null && SlotOf[i] >= 0)
                return FindFree(room, SquadSpawns[f][SpawnChoice[SlotOf[i]]], Math.Min(Rules.SpawnSpread, Rules.Squad.SpawnClear - 1f)); // 自己选的那个出生点（SQD-11）
            return FindFree(room, Rules.Factions[f].Spawn, Rules.SpawnSpread);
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
                    // 强制移出按 ARE-10 处理。保留金边、体型增大等主城内的效果（ARE-22、ARE-23）由大厅实例负责，此处只发事件。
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
                if (!E[i].Deployed) continue;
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
