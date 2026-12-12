// 内部世界的对局那一半（统一架构 A4 第一步；IW-006、010 至 012、020 的检查点与起终点；ARC-R60 至 R63）。
// 关卡的几何是方块体（Terrain.Solids、Movers），路线是 Terrain.Course；这里只有三件事：
//   出现在哪（起点或碰到过的最后一个检查点）、什么时候算失败（掉下去；被打倒走原有的死亡）、什么时候算通关（碰到终点）。
// 横版把人锁在一个平面上是移动的规则，写在 Motor.Step 里（服务器与客户端预测共用）。
using System;

namespace StarStaker.Sim
{
    /// <summary>有人到了终点就通关：合作闯关只有一方，赢的就是这一方。（“要不要所有人都到”没有裁定，占位。）</summary>
    public sealed class InnerGoalWinner : IWinEvaluator
    {
        public int Evaluate(Simulation s) { return s.InnerClearedTick >= 0 ? 0 : -1; }
    }

    public sealed partial class Simulation
    {
        /// <summary>按席位：碰到过的最后一个检查点（-1 是起点）、失败了几次。</summary>
        public int[] InnerCheckpoint = new int[0], InnerFails = new int[0];
        /// <summary>每个席位：正在开的车是哪个单位（没有为 -1）；坐进去之前自己用的单位、自己的护盾；上一次下车的 tick。</summary>
        public int[] Driving; int[] drivingOwnUnit, carExitTick; float[] drivingOwnShield;
        /// <summary>通关的那个 tick；没通关为 -1。</summary>
        public int InnerClearedTick = -1;

        void InitInner()
        {
            if (Terrain.Course == null) throw new InvalidOperationException("rule set '" + Rules.Name + "' is an inner world but its level '" + Rules.SolidLevel + "' has no course (start, checkpoints, goal)");
            InnerCheckpoint = new int[SlotEntity.Length]; InnerFails = new int[SlotEntity.Length];
            for (int q = 0; q < InnerCheckpoint.Length; q++) InnerCheckpoint[q] = -1;
            // 守卫（ARC-R105）：规则集按关卡蓝图留了这么多个敌人的位置（Rules.Monsters），这里把它们摆到蓝图写的地方、换成守卫用的机器人
            var guards = Terrain.Course.Guards; int g = 0;
            for (int i = 0; i < Count && g < guards.Length; i++)
            {
                if (E[i].Kind != EntityKind.Monster) continue;
                var post = Terrain.Rooms.ToRoom(guards[g].Pos);   // 守卫在蓝图写的那个房间里、那个房间的坐标里（球面房间：离球面的高度，ARC-R166）
                Spawn(i, EntityKind.Monster, Rules.WildFaction, GuardKinds.Unit(guards[g].Kind), post.Room, post.Pos, true);
                E[i].M.Y = post.Y; E[i].M.PeakY = post.Y;
                E[i].Posted = true;   // 守在蓝图写的位置：追踪有距离，丢了目标走回去（ARC-R106）
                E[i].Cloaked = guards[g].Cloaked; E[i].PostY = post.Y;
                // 巡逻的守卫（ARC-R122）：没有目标时在岗位和巡逻点之间来回走——用的是机器人已有的巡逻指令
                if (guards[g].Patrols) { E[i].Order = RobotOrderKind.Patrol; E[i].OrderPos2 = Terrain.Rooms.ToRoom(guards[g].PatrolTo).Pos; }   // 巡逻的另一头在同一个房间里（Validate）
                g++;
            }
            // 车（ARC-R99）：规则集也给它们留了位置；停着的车是玩家一方的一个不动的单位（守卫会打它，玩家打不到自己的车）
            var cars = Terrain.Course.Cars; int nc = 0, slots = SlotEntity.Length;
            Driving = new int[slots]; drivingOwnUnit = new int[slots]; carExitTick = new int[slots]; drivingOwnShield = new float[slots];
            for (int q = 0; q < slots; q++) { Driving[q] = -1; carExitTick[q] = int.MinValue / 2; }
            for (int i = 0; i < Count && nc < cars.Length; i++)
            {
                if (E[i].Kind != EntityKind.Monster || E[i].Posted) continue;
                var park = Terrain.Rooms.ToRoom(cars[nc]);
                Spawn(i, EntityKind.Monster, CarFaction, (short)MatchRuleSet.UnitCar, park.Room, park.Pos, true);
                E[i].M.Y = park.Y; E[i].M.PeakY = park.Y; E[i].IsCar = true;
                nc++;
            }
            if (nc != cars.Length) throw new InvalidOperationException("level '" + Rules.SolidLevel + "' has " + cars.Length + " cars but the rule set left room for " + nc + " (Rules.Monsters)");
            if (g != guards.Length) throw new InvalidOperationException("level '" + Rules.SolidLevel + "' has " + guards.Length + " guards but the rule set left room for " + g + " (Rules.Monsters)");
        }


        /// <summary>
        /// 这名玩家此刻的复活点：他自己放的能量站还在，就是那座站（ARC-R109，用户 2026-12-12 14:49：“能量站在内部世界起到临时复活点的作用即可……
        /// 让玩家能够给自己准备一个缩短跑路时间的选择”）；否则是他碰到过的最后一个检查点；都没有就是起点。
        /// </summary>
        public Spot InnerMark(int i)
        {
            if (Rules.Growth.Station.RespawnPoint)
            {
                // 自己放的站优先；没有就用队友的（ARC-R113，用户 2026-12-12 15:27：“能量站复活对队友生效”），有几座时用最新放的那座
                int best = -1;
                for (int k = 0; k < ObjectCount; k++)
                {
                    if (Objects[k].Kind != SecondaryKind.Station || Rules.IsHostile(E[i].Faction, Objects[k].Faction)) continue;
                    if (Objects[k].Owner == i) { best = k; break; }
                    if (best < 0 || Objects[k].BornTick > Objects[best].BornTick) best = k;
                }
                if (best >= 0) return new Spot(Objects[best].Room, Objects[best].Pos, Objects[best].Y);
            }
            var c = Terrain.Course; int cp = InnerCheckpoint[SlotOf[i]];
            return Terrain.Rooms.ToRoom(cp < 0 ? c.Start : c.Checkpoints[cp]);   // 起点、检查点在关卡里写的那一点所在的房间
        }

        /// <summary>刚被放到复活点的玩家：站在复活点那一层的地板上（复活点头顶上还有一层时，不会被放到上面那一层去）。</summary>
        void InnerPlace(int i)
        {
            float y = Terrain.FloorBelow(E[i].M.Room, E[i].M.Pos.X, E[i].M.Pos.Z, InnerMark(i).Y + 0.1f);
            E[i].M.Y = y; E[i].M.PeakY = y;
        }

        /// <summary>停着的车算哪一方的：玩家一方（内部世界里玩家都在 0 号一方）。</summary>
        const int CarFaction = 0;

        /// <summary>玩家换成另一种单位：出手相关的运动状态清零（和换主武器同一段，Simulation.Wear 也用它）。</summary>
        void ChangeUnit(int player, int unit)
        {
            E[player].Unit = (short)unit;
            ref MotorState m = ref E[player].M;
            m.Heat = 0; m.Ammo = 0; m.AttackCd = 0; m.StallLeft = 0; m.WindLeft = 0; m.WindHeavy = false; m.WindLunge = 0; m.BurstLeft = 0; m.Bursting = false;
            m.Momentum = 0; m.LastAct = 0; m.ChainLeft = 0; m.ChargeTicks = 0;
        }

        /// <summary>坐进车里（ARC-R95“跳到载具头上就坐进去开始驾驶”）：车从场上取下，玩家自己换成车这个单位，护盾就是车的血量；自己原来的单位和护盾记着。</summary>
        void EnterCar(int i, int car)
        {
            int q = SlotOf[i];
            Driving[q] = car; drivingOwnUnit[q] = E[i].Unit; drivingOwnShield[q] = E[i].Shield;
            ChangeUnit(i, MatchRuleSet.UnitCar);
            E[i].Shield = E[car].Shield;
            E[i].M.Room = E[car].M.Room; E[i].M.Pos = E[car].M.Pos; E[i].M.Y = E[car].M.Y; E[i].M.PeakY = E[i].M.Y; E[i].M.VelY = 0f;
            E[car].Alive = false; E[car].Deployed = false;
        }

        /// <summary>
        /// 离开车。destroyed 为假：自己下车（ARC-R95“按住下+跳跃离开载具”）——车带着剩下的血量停在原地，人往上跳出来。
        /// 为真：车坏了（血量打空，或者连车带人掉出了关卡）——车没了。两种情况下人都换回自己原来的单位和护盾。
        /// </summary>
        void LeaveCar(int i, bool destroyed)
        {
            int q = SlotOf[i], car = Driving[q];
            float left = E[i].Shield;
            Driving[q] = -1; carExitTick[q] = Tick;
            ChangeUnit(i, drivingOwnUnit[q]);
            E[i].Shield = drivingOwnShield[q];
            if (destroyed) return;
            E[car].Alive = true; E[car].Deployed = true; E[car].Shield = left;
            E[car].M.Room = E[i].M.Room; E[car].M.Pos = E[i].M.Pos; E[car].M.Y = E[i].M.Y; E[car].M.PeakY = E[i].M.Y; E[car].M.Vel = new Vec2(0f, 0f); E[car].M.VelY = 0f;
            E[i].M.VelY = Rules.JumpSpeed;
        }

        /// <summary>这名玩家是不是正开着车。</summary>
        public bool IsDriving(int player) { int q = SlotOf[player]; return Driving != null && q >= 0 && Driving[q] >= 0; }

        void StepCars()
        {
            var inner = Rules.Inner;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed || !E[i].Alive) continue;
                if (Driving[q] >= 0)
                {
                    if (Terrain.LevelSpace(E[i].M.Room) && E[i].M.Y < Terrain.Course.FailBelowY) { LeaveCar(i, true); continue; }   // 连车带人掉出去了：车没了，人按掉下去算（球面房间里掉不下去）
                    if (LastInput[q].MoveZ < -40 && (LastInput[q].Buttons & InputCmd.Jump) != 0) { LeaveCar(i, false); continue; }
                    // 碾压：碰到的敌人隔一会儿扣一次
                    if (Tick % Math.Max(1, Ticks(inner.CarCrushSec)) == 0)
                    {
                        float mine = Rules.Units[E[i].Unit].Radius;
                        for (int j = 0; j < Count; j++)
                        {
                            if (j == i || !Body(j) || E[j].M.Room != E[i].M.Room || !Rules.IsHostile(E[i].Faction, E[j].Faction)) continue;
                            float reach = mine + Rules.Units[E[j].Unit].Radius + inner.CarCrushReach;   // 身体互相挤开之后正好隔着两个半径：再多算一点才碰得到
                            if (Toward(i, E[j].M.Pos).LenSq > reach * reach || Math.Abs(E[j].M.Y - E[i].M.Y) > Rules.BodyHeight) continue;
                            Damage(i, E[i].Faction, 0, j, Rules.Weapons[MatchRuleSet.WeaponEnvironment], inner.CarCrushDamage, 0, 0, -1);
                        }
                    }
                    continue;
                }
                if (Tick - carExitTick[q] < Ticks(inner.CarReenterSec) || E[i].M.VelY > 0f) continue;
                // 从上面落到车顶上：坐进去
                for (int c = 0; c < Count; c++)
                {
                    if (!E[c].IsCar || !E[c].Alive || E[c].M.Room != E[i].M.Room) continue;
                    float top = E[c].M.Y + inner.CarTopHeight, r = Rules.Units[E[c].Unit].Radius;
                    if (Toward(i, E[c].M.Pos).LenSq > r * r || E[i].M.Y > top + 0.05f || E[i].M.Y < top - inner.CarEnterBand) continue;
                    if (E[i].M.VelY >= 0f && E[i].M.PeakY < top) continue;   // 没有从车顶以上落下来过：是从旁边走进来的
                    EnterCar(i, c);
                    break;
                }
            }
        }

        /// <summary>实体 i 在不在关卡里写的那一点（起点、检查点、终点）r 以内：要在那一点所在的房间里，距离按那个房间的形状量。</summary>
        bool AtMark(int i, Vec3 mark, float r)
        {
            var at = Terrain.Rooms.ToRoom(mark);
            return E[i].M.Room == at.Room && Terrain.ShapeOf(at.Room).DistSq3(at.Pos, at.Y, E[i].M.Pos, E[i].M.Y) <= r * r;
        }

        void StepInner()
        {
            if (Ended) return;
            // 守卫出了追踪距离（引力雷把它吸走了）：丢下目标，快速跑回去；出了“追踪距离 + 缓冲距离”：归位——一路跑回岗位，到岗位之前不理人
            // （ARC-R115；ARC-R119，用户 2026-12-12 15:43：“归位的过渡画面应该是快速跑回去，脱离追踪范围的画面也是这样”——不再是一下子回到岗位）
            float leash = Rules.Inner.GuardLeash, far = leash + Rules.Inner.GuardBuffer;
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Posted || !E[i].Alive) continue;
                float d2 = PostDistSq(i, E[i].M.Pos);
                if (d2 > far * far) E[i].Homing = true;
                else if (E[i].Homing && d2 <= Rules.RobotArriveDist * Rules.RobotArriveDist) E[i].Homing = false;
                if (E[i].Homing || d2 > leash * leash) { E[i].Target = -1; E[i].ObjTarget = 0; }
            }
            if (Terrain.Course.Cars.Length > 0) StepCars();
            // 隐形的守卫（ARC-R110）：一直“在迷彩里”——和站在迷彩烟里是同一个状态，所以出手、挨打时短暂显形，眼照得见
            if (Status != null)
                for (int i = 0; i < Count; i++)
                    if (E[i].Cloaked && E[i].Alive) Sustain(i, StatusKind.Cloak, E[i].Faction, i, 0f);
            var c = Terrain.Course; float r = Rules.Inner.CheckpointRadius;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed || !E[i].Alive) continue;
                // 掉下去了：算一次失败，过 RetrySec 回到检查点。被打倒走的是原有的死亡，同样在 Die 里记一次失败
                if (Terrain.LevelSpace(E[i].M.Room) && E[i].M.Y < c.FailBelowY) { Die(-1, -1, i); continue; }   // 失败线是关卡坐标里的高度；球面的房间里掉不下去
                // 检查点只往前记：碰到编号更大的才换
                for (int k = c.Checkpoints.Length - 1; k > InnerCheckpoint[q]; k--)
                    if (AtMark(i, c.Checkpoints[k], r)) { InnerCheckpoint[q] = k; Emit(MatchEventType.InnerCheckpoint, i, k, E[i].M.Pos); break; }
                if (InnerClearedTick < 0 && AtMark(i, c.Goal, r)) { InnerClearedTick = Tick; Emit(MatchEventType.InnerCleared, i, InnerFails[q], E[i].M.Pos); }
            }
        }
    }
}
