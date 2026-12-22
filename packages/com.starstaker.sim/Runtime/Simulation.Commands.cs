// 模拟收到的指令（ICommandSink）与运兵舱。从 Simulation.cs 原样拆出（2026-12-14：代码文件不超过 500 行）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 指令入口（ICommandSink）
        /// <summary>试玩录像用（LocalMatch）：玩家进场、每一条交进来的输入各通知一次。平时为 null。</summary>
        public IPlayTap PlayTap;

        public void SubmitInput(int entity, InputCmd input, uint seq, uint clientTimeMs, float viewTick)
        {
            if ((uint)entity >= (uint)Count) return;
            int q = SlotOf[entity];
            if (q < 0) return;
            if (PlayTap != null) PlayTap.Input(Tick, entity, input);
            if (inCount[q] == InputQueueSize) { inHead[q] = (inHead[q] + 1) % InputQueueSize; inCount[q]--; } // 队列满：丢最旧的
            int at = (inHead[q] + inCount[q]) % InputQueueSize;
            inQ[q][at] = input; inSeq[q][at] = seq; inTime[q][at] = clientTimeMs; inView[q][at] = viewTick;
            inCount[q]++;
        }

        public int QueuedInputs(int entity) { int q = SlotOf[entity]; return q < 0 ? 0 : inCount[q]; }

        public void SubmitRobotOrder(int faction, int robot, RobotOrderKind kind, Vec2 pos, Vec2 pos2, int target)
        {
            cmds.Add(new Cmd { Kind = CmdKind.RobotOrder, Faction = faction, Robot = robot, Order = kind, Pos = pos, Pos2 = pos2, Target = target });
        }

        /// <summary>
        /// 玩家下的机器人指令（ArenaHost 收到客户端的指令走这里；指挥 AI 走上面那个）。玩家指挥过的机器人，指挥 AI 之后不再改它的指令（PVE-121）：
        /// 2026-12-10 在 Unity 里实测，守堡垒的指挥 AI 每 2 秒给全体机器人重新下一次移动指令，玩家下的巡逻、维修两秒内就被盖掉。
        /// </summary>
        public void SubmitPlayerRobotOrder(int faction, int robot, RobotOrderKind kind, Vec2 pos, int target)
        {
            cmds.Add(new Cmd { Kind = CmdKind.RobotOrder, Faction = faction, Robot = robot, Order = kind, Pos = pos, Pos2 = pos, Target = target, ByPlayer = true });
        }

        public void SubmitDeployPod(int faction, Vec2 pos, Vec2 rally)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DeployPod, Faction = faction, Pos = pos, Pos2 = rally });
        }

        public void SubmitUseElement(int entity, int dim, bool onSecondary)
        {
            cmds.Add(new Cmd { Kind = CmdKind.UseElement, Robot = entity, Target = dim, Faction = onSecondary ? 1 : 0 });
        }

        public void SubmitDropElement(int entity, int dim)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DropElement, Robot = entity, Target = dim });
        }

        public void SubmitDropGear(int entity, int item)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DropGear, Robot = entity, Target = item });
        }

        /// <summary>在储物箱跟前把一件装备从仓库拿进背包（toPack），或者从背包放回仓库（TPL-R150、R151）。item 是装备表里的序号。</summary>
        public void SubmitMoveGear(int entity, int item, bool toPack)
        {
            cmds.Add(new Cmd { Kind = CmdKind.MoveGear, Robot = entity, Target = item, Faction = toPack ? 1 : 0 });
        }

        /// <summary>造一辆载具（ARC-R250）：在下一个 tick 里造（与别的指令一起，事件随那一 tick 发出去）。unit 为 -1：没有这辆，发“造不了”。</summary>
        public void SubmitBuildVehicle(int entity, int unit)
        {
            cmds.Add(new Cmd { Kind = CmdKind.BuildVehicle, Robot = entity, Target = unit });
        }

        public void SubmitDropMaterial(int entity, int material)
        {
            cmds.Add(new Cmd { Kind = CmdKind.DropMaterial, Robot = entity, Target = material });
        }

        void ApplyCommands()
        {
            for (int k = 0; k < cmds.Count; k++)
            {
                var c = cmds[k];
                switch (c.Kind)
                {
                    case CmdKind.RobotOrder:
                    {
                        if ((uint)c.Faction >= (uint)Rules.Factions.Length) break;
                        if (c.Robot >= 0)
                        {
                            if (c.Robot < Count && Commandable(E[c.Robot].Kind, Rules.Units[E[c.Robot].Unit]) && E[c.Robot].Faction == c.Faction) SetOrder(c.Robot, c);   // 机器人、停着的装了核心的车（CarBots.cs）
                        }
                        else
                        {
                            for (int i = 0; i < Count; i++)
                                if (Commandable(E[i].Kind, Rules.Units[E[i].Unit]) && E[i].Faction == c.Faction && E[i].Deployed) SetOrder(i, c);
                            if (c.Order == RobotOrderKind.Move) Rally[c.Faction] = c.Pos;
                        }
                        break;
                    }
                    case CmdKind.DeployPod:
                        TryDeployPod(c.Faction, c.Pos, c.Pos2);
                        break;
                    case CmdKind.UseElement:
                        UseElement(c.Robot, c.Target, c.Faction != 0);
                        break;
                    case CmdKind.DropElement:
                        DiscardElement(c.Robot, c.Target);
                        break;
                    case CmdKind.DropGear:
                        DiscardGear(c.Robot, c.Target);
                        break;
                    case CmdKind.MoveGear:
                        MoveGear(c.Robot, c.Target, c.Faction != 0);
                        break;
                    case CmdKind.DropMaterial:
                        DiscardMaterial(c.Robot, c.Target);
                        break;
                    case CmdKind.Interact:
                        Interact(c.Robot);
                        break;
                    case CmdKind.ColumnChoice:
                        ChooseAtColumn(c.Robot, c.Target);
                        break;
                    case CmdKind.BuildVehicle:
                        BuildVehicle(c.Robot, c.Target);
                        break;
                }
            }
            cmds.Clear();
            if (formNew.Count > 0) AssignFormations();   // 这一 tick 点了阵型的一起分格（Formations.cs）
        }

        /// <summary>地面上的近战单位：不找天生会飞的目标（够不着，它们也不会落地）。单位自己找目标与自动指挥调兵用同一个判断。</summary>
        public bool GroundMelee(int unit) { var d = Rules.Units[unit]; return Rules.Weapons[d.Weapon].ProjectileSpeed <= 0f && d.FlyHeight <= 0f; }

        void SetOrder(int i, Cmd c)
        {
            if (E[i].PlayerOrdered && !c.ByPlayer) return;   // 玩家指挥过的机器人不听指挥 AI 的（PVE-121）
            if (c.ByPlayer) E[i].PlayerOrdered = true;
            E[i].OrderByPlayer = c.ByPlayer; E[i].JumpRefused = false;
            var order = c.Order;
            // 阵型（Formations.cs）：点了阵型就是跟着队长、记下阵型，格子等这一 tick 的指令都收完一起分；跟随、移动保留阵型（移动时按阵型排在目的地），别的指令散了阵型
            if (IsFormation(order)) { E[i].FormShape = (byte)order; E[i].FormLeader = c.Target; formNew.Add(i); order = RobotOrderKind.Follow; }
            else if (order == RobotOrderKind.Follow) E[i].FormLeader = c.Target;
            else if (order != RobotOrderKind.Move) E[i].FormShape = 0;
            E[i].Order = order; E[i].OrderPos = order == RobotOrderKind.Move && E[i].FormShape != 0 ? FormationGoal(i, c.Pos) : c.Pos; E[i].OrderPos2 = c.Pos2; E[i].OrderTarget = c.Target;
            // 巡逻：在机器人此刻所在的位置与指定的那一点之间来回（用户 2026-12-10：“巡逻就是从机器人当前位置到鼠标指定位置，来回巡逻”）
            if (c.Order == RobotOrderKind.Patrol) { E[i].OrderPos = E[i].M.Pos; E[i].OrderPos2 = c.Pos; }
            E[i].PatrolBack = false; E[i].Target = -1;
        }

        // ------------------------------------------------------------------ 运兵舱（TDD-05 A13）
        public const int RefusedNoCharge = 1, RefusedNoUnits = 2, RefusedZone = 3, RefusedNoFriendly = 4, RefusedBlocked = 5;

        void TryDeployPod(int f, Vec2 pos, Vec2 rally)
        {
            if ((uint)f >= (uint)Rules.Factions.Length || !Rules.Factions[f].HasPods) return;
            if (Rules.Pods.ProduceEverySec > 0f) { PlaceBeacon(f, pos, rally); return; } // PvE：运兵舱由车间自动发，这条指令是放信标（GDD-06-R037）
            // 产区 PvP 没开战（双方还没到齐）时不能投（2026-12-19 在 Unity 里看到：守方真人还没连上的那一瞬间，替“没有真人的一方”投舱的代打指挥
            // 先把第 1 舱从车间放了出来——放的正是玩家编好的那一舱）。归档也是“开战后”才有运兵舱（GDD-06-R027）
            if (Rules.Pve.Pvp && !MatchRunning) return;
            const int room = Terrain.MainRoom; // 运兵舱落在主房间（指令里还不带房间）
            // 产区 PvP 的守方没放光标：机器人从车间走出来——不用等运兵舱飞过来（TPL-R85）
            bool walkOut = Rules.Pve.Pvp && !Rules.Pve.HasShip(f) && pos.X == FromWorkshop.X && pos.Z == FromWorkshop.Z;   // 有堡垒的一方才有车间；坐船来的一方（进攻方、双船的两边）只能投在己方单位附近
            if (walkOut) { pos = WorkshopExit(); if (rally.X == FromWorkshop.X && rally.Z == FromWorkshop.Z) rally = pos; }
            int refuse = 0;
            if (Pods[f].Charges <= 0) refuse = RefusedNoCharge;
            else if (Pods[f].Remaining <= 0) refuse = RefusedNoUnits;
            else if (walkOut) refuse = 0;
            else if (Terrain.CircleBlocked(room, pos.X, pos.Z, Rules.SpawnClearRadius)) refuse = RefusedBlocked;
            else if (Rules.Pve.Pvp) refuse = PvpPodRefuse(f, pos);   // 产区 PvP：进攻方第一批落在进攻方落点、之后只能在己方机器人旁；守方从堡垒发射（Pve.Pvp.cs）
            else
            {
                for (int z = 0; z < Rules.Zones.Count; z++)
                    if ((Rules.Zones[z].Flags & ZoneFlags.NoPodDrop) != 0 && Rules.Zones[z].Room == room && Rules.Zones[z].InBox(pos)) { refuse = RefusedZone; break; }
                if (refuse == 0)
                {
                    // 只能落在己方单位附近（GDD-06-R031）
                    float r2 = Rules.Pods.MaxDistFromFriendly * Rules.Pods.MaxDistFromFriendly;
                    bool near = false;
                    for (int i = 0; i < Count; i++)
                        if (E[i].Alive && E[i].Deployed && E[i].Faction == f && E[i].M.Room == room && Vec2.DistSq(E[i].M.Pos, pos) <= r2) { near = true; break; }
                    if (!near) refuse = RefusedNoFriendly;
                }
            }
            if (refuse != 0) { Emit(MatchEventType.PodRefused, f, refuse, pos); return; }

            int n = Math.Min(Rules.Pods.PodSize, Pods[f].Remaining);
            var defs = Rules.Pods.PodUnitDefs;
            short unit = (short)defs[Pods[f].PodsUsed % defs.Length];
            podSerial++;
            for (int k = 0; k < n; k++) { E[Pods[f].NextIndex + k].Unit = unit; podOf[Pods[f].NextIndex + k] = podSerial; EnhanceRobot(Pods[f].NextIndex + k, Pods[f].PodsUsed); EquipRoster(Pods[f].NextIndex + k); }
            drops.Add(new PendingDrop { Faction = f, LandTick = walkOut ? Tick : Tick + Ticks(Rules.Pods.DropDelaySec), Serial = podSerial, N = n, Pos = pos });
            Pods[f].Charges--; Pods[f].Remaining -= n; Pods[f].NextIndex += n; Pods[f].PodsUsed++;
            Rally[f] = rally; Pods[f].RallySet = true;
            Emit(MatchEventType.PodCalled, f, n, pos);
        }

        /// <summary>
        /// PvE 的车间（GDD-06-R036、R055）：每 ProduceEverySec 造好一台，在场的、在舱里的、待发的合计不超过 TotalUnits；
        /// 每满 PodSize 台向信标发一舱，到上限时不足一舱也发。被打掉的机器人让出名额，车间接着造。对局没在进行（没开始、已结束）时停产。
        /// </summary>
        void ProducePods(int f)
        {
            if (Phase != PvePhase.Swarm && Phase != PvePhase.Boss) return;
            // 机器人由车间生产（GDD-06-R015.1）：没有一座正在工作的车间（被毁、断电、被渗透）就停产，造到一半的那一台原地等着；
            // 车间恢复工作后接着造（R015.4）。已经造好的也要等车间恢复才发舱
            if (!AnyFacilityWorking(FacilityKind.Workshop)) { Pods[f].NextProduceTick++; return; }
            var pr = Rules.Pods;
            int fielded = 0;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits; i++) if (E[i].Alive || podOf[i] != 0) fielded++;
            bool broke = false;   // 该出一台了但没人付得起（当场建造的对局，TPL-R33“素材不够就停产”）：已经造好的不再等凑满一舱，直接发
            if (fielded + Pods[f].Waiting < pr.TotalUnits && Tick >= Pods[f].NextProduceTick)
            {
                if (PayForWorkshopRobot(f)) { Pods[f].Waiting++; Pods[f].NextProduceTick = Tick + Ticks(pr.ProduceEverySec); }
                else broke = true;
            }
            if (Pods[f].Waiting < pr.PodSize && (Pods[f].Waiting == 0 || (fielded + Pods[f].Waiting < pr.TotalUnits && !broke))) return;
            // 信标不再合法（不在堡垒旁，附近也没有己方机器人）就回到默认落点（GDD-06-R054）
            if (!BeaconValid(f, Beacon[f])) { Beacon[f] = DefaultBeacon(f); Emit(MatchEventType.BeaconPlaced, f, 0, Beacon[f]); }
            int n = Math.Min(pr.PodSize, Pods[f].Waiting), taken = 0;
            short unit = (short)pr.PodUnitDefs[Pods[f].PodsUsed % pr.PodUnitDefs.Length];
            podSerial++;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits && taken < n; i++)
            {
                if (E[i].Alive || podOf[i] != 0) continue;
                E[i].Unit = unit; podOf[i] = podSerial; taken++; EnhanceRobot(i, Pods[f].PodsUsed); RobotLaunched(i);
            }
            drops.Add(new PendingDrop { Faction = f, LandTick = Tick + Ticks(pr.DropDelaySec), Serial = podSerial, N = n, Pos = Beacon[f] });
            Pods[f].Waiting -= n; Pods[f].PodsUsed++;
            Emit(MatchEventType.PodCalled, f, n, Beacon[f]);
        }

        void UpdatePods()
        {
            for (int f = 0; f < Pods.Length; f++)
            {
                if (!Rules.Factions[f].HasPods) continue;
                if (Rules.Pods.ProduceEverySec > 0f) { ProducePods(f); continue; }
                if (Showdown) continue;   // 决战：充能作废，不再充（GDD-06-R011）
                if (Tick >= Pods[f].NextChargeTick && !MatchOver)   // 分出胜负以后运兵舱不再充能
                {
                    if (Pods[f].Charges < Rules.Pods.MaxCharges) Pods[f].Charges++;
                    Pods[f].NextChargeTick += Ticks(Rules.Pods.ChargeIntervalSec);
                }
            }
            for (int d = drops.Count - 1; d >= 0; d--)
            {
                var dr = drops[d];
                if (Tick < dr.LandTick) continue;
                int first = Pods[dr.Faction].First;
                for (int i = first; i < first + Rules.Pods.TotalUnits; i++)
                {
                    if (podOf[i] != dr.Serial) continue;
                    podOf[i] = 0;
                    Vec2 at = dr.Exact ? NearestFree(dr.Pos, Rules.SpawnClearRadius) : FindFree(Terrain.MainRoom, dr.Pos, Rules.Pods.LandingSpread);   // 玩家摆的：落点在这 5 秒里被建筑压住了，落在最近的空地（审查第三节）
                    Spawn(i, EntityKind.Robot, dr.Faction, E[i].Unit, Terrain.MainRoom, at, true); // 整个实体重新开始：被打掉的机器人让出的编号上不留旧状态
                    if (Terrain.FortLift.Length > 0) { E[i].M.Y = Terrain.FieldHeight(at.X, at.Z); E[i].M.PeakY = E[i].M.Y; }   // 空中堡垒底下：机器人落在地面上，不落进头顶浮着的屋子里（它们进不了屋、也用不了光柱，ARC-R410；r320）
                    E[i].OrderPos = Pods[dr.Faction].RallySet ? Rally[dr.Faction] : at; // 没下过集合点就在落点待命（GDD-06-R053）
                }
                Emit(MatchEventType.PodLanded, dr.Faction, dr.N, dr.Pos);
                drops.RemoveAt(d);
            }
        }
    }
}
