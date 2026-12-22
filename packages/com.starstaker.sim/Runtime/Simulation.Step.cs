// 模拟的主循环（每个 tick 的先后）、空间哈希、视野。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 主循环
        public void Step()
        {
            Tick++;
            if (Terrain.Mech != null) StepMech();   // 先算机关：平台这一个 tick 走不走、门开没开
            if (Terrain.HasFort) StepFortDoors();   // 堡垒的门：这一个 tick 开不开（ARC-R305）
            Terrain.SetMoverTick(Tick);   // 会动的方块体摆到这一个 tick 的位置（没有的场地什么都不做）
            fieldBuildsThisTick = 0;
            ApplyCommands();
            UpdatePods();
            UpdateArenaClock();
            if (Rules.Pve.Active) StepPve();
            else if (Rules.Pve.Build.Swap) { StepConstruction(); StepVisitPower(); }   // 游历：地主落下的建筑往前建一步（STN-R72.2）、供电（STN-R119.2）；对局里的在 StepPve 里走
            if (Rules.Inner.Enabled) StepInner();
            if (Rules.Yard.Enabled || VehicleSlotCount(Rules) > 0) StepCars();   // 试验场、对局里造的车：上车、下车（与内部世界的车同一段）
            if (VehicleSlotCount(Rules) > 0) StepGarage();   // 产区的停车场：车位上的车开走了换下一台（ZoneGarage.cs）
            if (InfiltrationOn) StepInfiltration();
            StepFortColumns();   // 空中堡垒的升降光柱（ARC-R400）
            if (Rules.StationCage) StepStationCage();   // 空间站的八角笼：谁进了笼子、谁出来了（STN-R15）
            if (TrialFirst >= 0) StepStationTrial();    // 空间站的试验区：谁踩进去了、对手该不该动（Simulation.StationTrial.cs）
            UpdateRespawns();
            RebuildSpatial();
            if (Rules.VisibilityEveryTicks <= 1 || Tick % Rules.VisibilityEveryTicks == 0) UpdateVisibility();
            UnitBrains();
            PlayerActions();
            if (Driving != null) StepSelfDriven();   // 没人开的装了核心的车（CarBots.cs）
            if (Driving != null) CheckRams();   // 敌对的车撞上（STN-R96.2、R103，Simulation.Tip.cs）
            Move();
            StepProjectiles();
            if (RogMain != null) StepGrowth();
            Regen();
            RecordHistory();
            if (!Ended)
            {
                int w = win.Evaluate(this);
                if (w >= 0) { Winner = w; Ended = true; Emit(MatchEventType.MatchEnd, w, (int)WonBy, new Vec2(0, 0)); }
            }
        }

        /// <summary>发一条对局事件（没有人听就不发）。字段的意思看 MatchEventType 的说明；用不到的留 0。</summary>
        void Emit(MatchEventType t, int a, int b, Vec2 p, int c = 0, float v = 0f)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = t, A = a, B = b, C = c, X = p.X, Z = p.Z, V = v };
            Events.OnEvent(in e);
        }

        /// <summary>环境造成的伤害（没有来源、没有阵营，不分敌我；飓风、沙虫、时间到的撤退损伤、决战报废机器人……）：走同一条伤害管线。</summary>
        void EnvDamage(int target, float amount) { Damage(-1, -1, 0, target, Rules.Weapons[MatchRuleSet.WeaponEnvironment], amount, 0, 0, -1); }

        void UpdateRespawns()
        {
            bool stress = Rules.StressReviveSec > 0f;
            if (!Rules.PlayersRespawn && !stress) return;
            for (int i = 0; i < Count; i++)
            {
                if (E[i].Alive || !E[i].Deployed || Tick < E[i].RespawnTick) continue;
                Vec2 at; int room;
                if (E[i].Kind == EntityKind.Player)
                {
                    if (!Rules.PlayersRespawn) continue;
                    int q = SlotOf[i];
                    if (Showdown && !(displaced != null && displaced[q])) continue; // 决战：玩家不能复活（SQD-05；产区 PvP，TPL-R11）。被飓风卷走、洪水冲走的不是倒下，照样出现在目的地
                    if (displaced != null && displaced[q])
                    {
                        // 被飓风卷走、被洪水冲走的玩家出现在目的地：不是死亡，护盾原样；运动状态同样整个换新（只留朝向与飞行等级）
                        displaced[q] = false;
                        room = E[i].M.Room; // 卷走、冲走都在同一个房间里
                        E[i].M = new MotorState { Facing = E[i].M.Facing, Flight = E[i].M.Flight, FlaskCharges = E[i].M.FlaskCharges }; // 血瓶剩几次不因死亡而变
                        E[i].PendLeft = 0; E[i].FocusTicks = 0; E[i].FocusTarget = -1; E[i].BeamUntilTick = 0; E[i].Target = -1;
                        at = displaceTo[q];
                    }
                    else
                    {
                    if (UsesCommandRoom(i) && !Terrain.CommandRoomOpen && !Rules.Pve.Pvp) continue;   // 指挥室被毁：不能复活（ARC-R352；产区 PvP 里能，在指挥室的废墟上，TPL-R82），对局照常进行（ARC-R362）
                    at = SpawnPoint(i, out room);
                    // 重生是个人状态重置（PVE-33）：玩家操作造成的状态一律不带过死亡，全部交给唯一的复位函数。
                    // 以后有“存酒”这类明确带到下一次复活的增益时，在增益自己的状态里保留，不在这里抄回运动状态。
                    ResetPlayerCombatState(i); // 复活后在安全区内限时无敌（ARE-18）
                    }
                }
                else
                {
                    if (!stress) continue;
                    room = Terrain.MainRoom;
                    at = E[i].Kind == EntityKind.Robot
                        ? FindFree(room, Rules.Factions[E[i].Faction].Spawn, Rules.StressReviveSpread)
                        : FindFree(room, new Vec2(Rules.ArenaSize * 0.5f, Rules.ArenaSize * 0.5f), Rules.ArenaSize * Rules.MonsterSpawnSpread);
                    if (E[i].Kind == EntityKind.Robot) { E[i].Order = RobotOrderKind.Move; E[i].OrderPos = Rally[E[i].Faction]; }
                    E[i].Target = -1;
                    E[i].Shield = MaxShieldOf(i);
                    E[i].M = new MotorState { Facing = E[i].M.Facing };
                    E[i].StaggerCount = 0; E[i].StaggerImmuneUntil = 0;
                }
                E[i].Alive = true;
                E[i].M = OnGround(E[i].M, room, at);
                if (Rules.Inner.Enabled && SlotOf[i] >= 0) InnerPlace(i);
                Emit(MatchEventType.Respawn, i, 0, E[i].M.Pos);
            }
        }

        // ------------------------------------------------------------------ 空间哈希
        int CellIndex(Vec2 p)
        {
            int cx = (int)(p.X / CellSize), cz = (int)(p.Z / CellSize);
            if (cx < 0) cx = 0; else if (cx >= gridN) cx = gridN - 1;
            if (cz < 0) cz = 0; else if (cz >= gridN) cz = gridN - 1;
            return cz * gridN + cx;
        }

        void RebuildSpatial()
        {
            Array.Clear(cellStart, 0, cellStart.Length);
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure) { cellOf[i] = -1; continue; } // 建筑不是身体：不进网格
                int c = CellIndex(E[i].M.Pos);
                cellOf[i] = c;
                cellStart[c + 1]++;
            }
            for (int c = 0; c < gridN * gridN; c++) cellStart[c + 1] += cellStart[c];
            // 倒序填充后 cellStart[c] 回到起点
            for (int i = Count - 1; i >= 0; i--)
            {
                int c = cellOf[i];
                if (c < 0) continue;
                cellItems[--cellStart[c + 1]] = i;
            }
            // 上面的填充把 cellStart[c+1] 减成了本格起点，整体左移一位恢复“起点数组”
            for (int c = 0; c < gridN * gridN; c++) cellStart[c] = cellStart[c + 1];
            cellStart[gridN * gridN] = AliveDeployedCount();
        }

        int AliveDeployedCount()
        {
            int n = 0;
            for (int i = 0; i < Count; i++) if (cellOf[i] >= 0) n++;
            return n;
        }

        /// <summary>位移 d 朝哪一面：0 东、1 北（Z 正向）、2 西、3 南。</summary>
        public static int SideOf(Vec2 d) { return Math.Abs(d.X) >= Math.Abs(d.Z) ? (d.X >= 0f ? 0 : 2) : (d.Z >= 0f ? 1 : 3); }

        /// <summary>离 p 最近、正在近战前摇的敌对机器人或怪物（range 以内）；没有返回 -1。机器人玩家用它决定要不要躲。</summary>
        public int NearestWindingHostile(int room, Vec2 p, float range, int faction)
        {
            int best = -1; float bestD = range * range;
            for (int j = 0; j < Count; j++)
            {
                if (E[j].M.Room != room || !E[j].Alive || !Rules.IsHostile(faction, E[j].Faction)) continue;
                float d = (E[j].M.Pos - p).LenSq;
                // 巨大化的首领出招（ARC-R501：代打队友躲招）：前摇、生效期间，这一招够得着的距离以内都算（招式自己的 MaxDist，不看 range）
                if (E[j].BossMove != 0)
                {
                    var body = Rules.Units[E[j].Unit].Body; float k;
                    if (body == null || body.PhaseOf(E[j].BossMove - 1, Tick - E[j].BossMoveTick, Rules.TickHz, out k) == BossPhase.Recover) continue;
                    float reach = body.Moves[E[j].BossMove - 1].MaxDist + 1f;
                    if (d < reach * reach && (best < 0 || d < bestD)) { bestD = d; best = j; }
                    continue;
                }
                if (E[j].WindTargetPlus1 == 0) continue;
                if (d < bestD) { bestD = d; best = j; }
            }
            return best;
        }

        /// <summary>room 号房间里离 p 最近的敌对实体。visFaction >= 0 时只考虑该阵营看得见的。</summary>
        public int NearestHostile(int room, Vec2 p, float range, int faction, int visFaction) { return NearestHostile(room, p, range, faction, visFaction, false); }

        /// <summary>
        /// PvE 里土著不把此刻无敌的人当目标（安全区里入场、复活后的那几十秒；用户 2026-12-17“可以”：土著不再死盯着无敌的人）：打不动，盯着他就去不了别处。
        /// 只管土著找目标；别的阵营、PvP 照旧。
        /// </summary>
        bool NativesIgnore(int faction, int j) { return faction == Rules.WildFaction && Rules.Pve.Active && E[j].M.SafeLeft > 0; }

        /// <summary>faction 一方看得见、离 p 不超过 range 的敌对玩家里最近的一个；没有返回 -1。烟同样挡得住（GDD-03-R009.1）。</summary>
        public int NearestHostilePlayer(int room, Vec2 p, float range, int faction)
        {
            int best = -1; float bestD = range * range;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int j = SlotEntity[q];
                if (E[j].M.Room != room || !E[j].Alive || !E[j].Deployed || !Vis[faction][j] || !Rules.IsHostile(faction, E[j].Faction) || NativesIgnore(faction, j)) continue;
                float d = Vec2.DistSq(p, E[j].M.Pos);
                if (d >= bestD || (smokeCount > 0 && SmokeHides(faction, room, p, E[j].M.Pos))) continue;
                bestD = d; best = j;
            }
            return best;
        }

        // 机器人的追踪范围（ARC-R469）：没有玩家指令的 PvE 机器人只找离己方信标（没有指令的机器人就是绕着它铺开的，PVE-122）Fort.HalfSize + Pve.RobotLeashOutside 以内的目标，
        // 这样玩家可以把首领带到远处自己打。玩家亲自下了指令的机器人照指令走。指挥 AI（RobotCommander）找敌人用的也是这一个函数。
        Vec2 leashC; float leashRSq;
        /// <summary>离 p 不超过 range、robot 这台机器人可以去打的最近的敌人（带追踪范围）。</summary>
        public int NearestHostileForRobot(int robot, Vec2 p, float range)
        {
            int f = E[robot].Faction;
            bool leashed = Rules.Pve.Active && Terrain.HasFort && Rules.Pve.RobotLeashOutside > 0f && E[robot].Kind == EntityKind.Robot && f == Rules.Pve.Defenders && !E[robot].PlayerOrdered;
            if (leashed) { float r = Rules.Pve.Fort.HalfSize + Rules.Pve.RobotLeashOutside; leashC = Beacon[f]; leashRSq = r * r; }
            int t = NearestHostile(E[robot].M.Room, p, range, f, f, GroundMelee(E[robot].Unit));
            leashRSq = 0f;
            return t;
        }

        /// <summary>同上；skipFlyers 为真时不算天生会飞的单位（UnitDef.FlyHeight 大于 0，它们不会落地）：地面上的近战单位索敌时用它，否则会追着头顶够不着的目标满图跑。</summary>
        public int NearestHostile(int room, Vec2 p, float range, int faction, int visFaction, bool skipFlyers)
        {
            var shape = Terrain.ShapeOf(room);
            if (shape.Shell)
            {
                // 壳体、球面上坐标不能直接加减（格子分桶不成立）：直接遍历在场的单位，按真实距离比较。
                // 守卫、车这些不是玩家的单位也在里面（ARC-R166；原来只遍历玩家，因为 PvP 的球场上只有玩家）
                float bestS = range * range; int bs = -1;
                bool[] visS = visFaction >= 0 ? Vis[visFaction] : null;
                for (int j = 0; j < Count; j++)
                {
                    if (E[j].M.Room != room || !E[j].Alive || !E[j].Deployed || !Rules.IsHostile(faction, E[j].Faction) || NativesIgnore(faction, j)) continue;
                    if (visS != null && !visS[j]) continue;
                    if (skipFlyers && Rules.Units[E[j].Unit].FlyHeight > 0f) continue;
                    Vec2 rel; float relY;
                    shape.Local(p, Rules.SightHeight, E[j].M.Pos, E[j].M.Y + Rules.SightHeight, out rel, out relY);
                    float d = rel.LenSq + relY * relY;
                    if (d < bestS && smokeCount > 0 && SmokeHides(faction, room, p, E[j].M.Pos)) continue; // 隔着烟看不见（与平地同一条）
                    if (d < bestS) { bestS = d; bs = j; }
                }
                return bs;
            }
            int x0 = Math.Max(0, (int)((p.X - range) / CellSize)), x1 = Math.Min(gridN - 1, (int)((p.X + range) / CellSize));
            int z0 = Math.Max(0, (int)((p.Z - range) / CellSize)), z1 = Math.Min(gridN - 1, (int)((p.Z + range) / CellSize));
            float best = range * range;
            int bi = -1;
            bool[] vis = visFaction >= 0 ? Vis[visFaction] : null;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int j = cellItems[k];
                    if (E[j].M.Room != room || !E[j].Alive || !Rules.IsHostile(faction, E[j].Faction) || NativesIgnore(faction, j)) continue;
                    if (vis != null && !vis[j]) continue;
                    if (skipFlyers && Rules.Units[E[j].Unit].FlyHeight > 0f) continue;
                    if (leashRSq > 0f && Vec2.DistSq(leashC, E[j].M.Pos) > leashRSq) continue;   // 没有指令的 PvE 机器人不找追踪范围以外的（ARC-R469）
                    float d = Vec2.DistSq(p, E[j].M.Pos);
                    if (d < best && smokeCount > 0 && SmokeHides(faction, room, p, E[j].M.Pos)) continue; // 隔着烟看不见（GDD-03-R009.1）
                    if (d < best) { best = d; bi = j; }
                }
            }
            return bi;
        }

        // ------------------------------------------------------------------ 视野（GDD-01-R013.1、R013.2）
        void UpdateVisibility()
        {
            for (int f = 0; f < Vis.Length; f++)
            {
                var vis = Vis[f];
                for (int t = 0; t < Count; t++)
                {
                    if (cellOf[t] < 0) { vis[t] = false; continue; }
                    if (E[t].Faction == f) { vis[t] = true; continue; }
                    if (Rules.Units[E[t].Unit].Brain == UnitBrain.Inert) { vis[t] = true; continue; } // 运输船是双方都知道在哪的目标：始终看得见（SQD-03）
                    vis[t] = AnyViewer(f, E[t].M.Room, E[t].M.Pos, E[t].M.Y);
                }
            }
            if (RogMain != null) { EyeVisibility(); StatusVisibility(); }
            // 人在内部世界里（ARC-R214）：敌方看不见外面的身体，不会把它当目标；自己一方照样看得见（半透明，告诉队友他在里面）
            // 躲在指挥室里的守方玩家也一样（ARC-R372）
            if (InnerAway.Length > 0 || Terrain.FortRooms.Length > 0)
                for (int t = 0; t < Count; t++)
                    if (Untouchable(t)) for (int f = 0; f < Vis.Length; f++) if (Rules.IsHostile(f, E[t].Faction)) Vis[f][t] = false;
        }

        /// <summary>f 一方有没有人看得见 room 号房间里 (p, py) 处的东西：只有同一个房间里的人看得见（ARC-R155）。</summary>
        bool AnyViewer(int f, int room, Vec2 p, float py)
        {
            var shape = Terrain.ShapeOf(room);
            if (shape.Shell)
            {
                // 壳体、球面：直接遍历在场的单位（守卫这些不是玩家的单位也会看，ARC-R166）
                for (int v = 0; v < Count; v++)
                {
                    if (E[v].M.Room != room || E[v].Faction != f || !E[v].Alive || !E[v].Deployed) continue;
                    float r = Rules.Units[E[v].Unit].SightRange;
                    Vec2 rel; float relY;
                    shape.Local(E[v].M.Pos, E[v].M.Y + Rules.SightHeight, p, py + Rules.SightHeight, out rel, out relY);
                    if (rel.LenSq + relY * relY > r * r) continue;
                    if (Terrain.Los(room, E[v].M.Pos, E[v].M.Y + Rules.SightHeight, p, py + Rules.SightHeight)) return true;
                }
                return false;
            }
            float range = maxSight;
            int x0 = Math.Max(0, (int)((p.X - range) / CellSize)), x1 = Math.Min(gridN - 1, (int)((p.X + range) / CellSize));
            int z0 = Math.Max(0, (int)((p.Z - range) / CellSize)), z1 = Math.Min(gridN - 1, (int)((p.Z + range) / CellSize));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int c = z * gridN + x;
                for (int k = cellStart[c]; k < cellStart[c + 1]; k++)
                {
                    int v = cellItems[k];
                    if (E[v].M.Room != room || E[v].Faction != f || !E[v].Alive) continue;
                    float r = Rules.Units[E[v].Unit].SightRange;
                    if (Vec2.DistSq(E[v].M.Pos, p) > r * r) continue;
                    if (Terrain.Los(room, E[v].M.Pos, E[v].M.Y + Rules.SightHeight, p, py + Rules.SightHeight)) return true;
                }
            }
            return false;
        }
    }
}
