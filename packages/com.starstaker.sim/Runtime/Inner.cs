// 内部世界的对局那一半（统一架构 A4 第一步；IW-006、010 至 012、020 的检查点与起终点；ARC-R60 至 R63）。
// 关卡的几何是方块体（Terrain.Solids、Movers），路线是 Terrain.Course；这里只有三件事：
//   出现在哪（起点或碰到过的最后一个检查点）、什么时候算失败（掉下去；被打倒走原有的死亡）、什么时候算通关（碰到终点）。
// 横版把人锁在一个平面上是移动的规则，写在 Motor.Step 里（服务器与客户端预测共用）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>全队开启到的最后一个检查点（-1 是起点）：第一个人碰到就开启，所有人都从它重生（ARC-R190）。</summary>
        public int InnerCheckpoint = -1;
        /// <summary>按席位：失败了几次。</summary>
        public int[] InnerFails = new int[0];
        /// <summary>每个席位：正在开的车是哪个单位（没有为 -1）；坐进去之前自己用的单位、自己的护盾；上一次下车的 tick。</summary>
        public int[] Driving; int[] drivingOwnUnit, carExitTick; float[] drivingOwnShield;
        /// <summary>
        /// 通关的那个 tick（第一个人到终点）；没通关为 -1。
        /// ARC-R188：通关不结束对局——“给后面的玩家继续抵达终点的机会……给出提示，玩家可以继续游玩，然后给出手动退出关卡的按钮”。
        /// </summary>
        public int InnerClearedTick = -1;
        /// <summary>第一个到终点（按下停止按钮）的人；没通关为 -1。随快照发给客户端，中途进来的人也知道已经通关（ARC-R201）。</summary>
        public int InnerClearedBy = -1;
        /// <summary>按席位：到过终点没有（每个人第一次到终点各报一次）。</summary>
        public bool[] InnerReached = new bool[0];
        /// <summary>按席位：这个人进来的那个 tick（用时从这里算：顶部的用时、通关用时、速通，ARC-R191、R195）。</summary>
        public int[] InnerJoinTick = new int[0];
        /// <summary>玩家 e 从进来到此刻过了几秒（到终点的那一下就是他的通关用时）。</summary>
        public float InnerSec(int e) { return (Tick - InnerJoinTick[SlotOf[e]]) / (float)Rules.TickHz; }
        /// <summary>按席位：从进来到现在房间里一直只有他一个人（单人闯关才算速通、拿奖励，ARC-R195）。有人进来就不算了。</summary>
        public bool[] InnerSolo = new bool[0];
        /// <summary>
        /// 停止按钮的保护罩（ARC-R205、R206，用户 2026-12-13 14:32：“只要这个区域里有守卫，终点按钮就无法被触发，玩家把这个区域的守卫消灭，或者把守卫引出区域，都可以触发终点按钮”）：
        /// 关卡有终点区时，每个 tick 看一次区里有没有活着的守卫；有就罩着（碰不到按钮），没有就开着。守卫走回区里又会罩上。
        /// </summary>
        public bool InnerCoverUp;
        const float GoalZoneFloorSlack = 0.1f;   // 脚底比区的底面低这么多也算在区里（站在区底面那层地板上的守卫，量出来可能差一点点）

        void InitInner()
        {
            if (Terrain.Course == null) throw new InvalidOperationException("rule set '" + Rules.Name + "' is an inner world but its level '" + Rules.SolidLevel + "' has no course (start, checkpoints, goal)");
            InnerCoverUp = false;
            InnerCheckpoint = -1; InnerFails = new int[SlotEntity.Length]; InnerReached = new bool[SlotEntity.Length]; InnerJoinTick = new int[SlotEntity.Length]; InnerSolo = new bool[SlotEntity.Length];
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
            int nc = InitCars(Terrain.Course.Cars, null);
            if (nc != Terrain.Course.Cars.Length) throw new InvalidOperationException("level '" + Rules.SolidLevel + "' has " + Terrain.Course.Cars.Length + " cars but the rule set left room for " + nc + " (Rules.Monsters)");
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
            var c = Terrain.Course; int cp = InnerCheckpoint;
            return Terrain.Rooms.ToRoom(cp < 0 ? c.Start : c.Checkpoints[cp]);   // 起点、检查点在关卡里写的那一点所在的房间
        }

        /// <summary>
        /// 终点区里有没有活着的守卫（ARC-R206、R207）。守卫的位置换回关卡里的一点，再写成区底面中心那一片地面坐标里的偏移（RoomTable.ToAnchor）：
        /// 平地上就是减一下；星球、壳上横向是弧长、竖向是离球面的高度。和会动的方块体、水用的是同一个换算。
        /// </summary>
        bool GuardInGoalZone()
        {
            var c = Terrain.Course;
            if (!c.HasGoalZone) return false;
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Posted || !E[i].Alive || !E[i].Deployed) continue;
                if (Terrain.Rooms.RoomOfPoint(c.GoalZonePos) != E[i].M.Room) continue;   // 别的房间里的守卫不算
                var off = Terrain.Rooms.ToAnchor(c.GoalZonePos, Terrain.Rooms.ToLevel(new Spot(E[i].M.Room, E[i].M.Pos, E[i].M.Y)));
                if (c.GoalZoneFace != 0f && !Terrain.LevelSpace(E[i].M.Room)) off = GroundPatch.Into(off, c.GoalZoneFace);
                if (Math.Abs(off.X) <= c.GoalZoneHalf.X && Math.Abs(off.Z) <= c.GoalZoneHalf.Z && off.Y >= -GoalZoneFloorSlack && off.Y <= 2f * c.GoalZoneHalf.Y) return true;
            }
            return false;
        }

        /// <summary>刚被放到复活点的玩家：站在复活点那一层的地板上（复活点头顶上还有一层时，不会被放到上面那一层去）。</summary>
        void InnerPlace(int i)
        {
            float y = Terrain.FloorBelow(E[i].M.Room, E[i].M.Pos.X, E[i].M.Pos.Z, InnerMark(i).Y + 0.1f);
            E[i].M.Y = y; E[i].M.PeakY = y;
        }

        /// <summary>停着的车算哪一方的：玩家一方（内部世界里玩家都在 0 号一方）。</summary>
        const int CarFaction = 0;

        /// <summary>
        /// 摆好停着的车（内部世界的，ARC-R99；试验场的蓝图载具，ARC-R229）：规则集留的敌人位置里还空着的（不是守卫的），一个位置一辆。
        /// units 为 null 时都是内部世界的占位小车；否则第 k 辆用 units[k] 这个单位。返回摆了几辆。
        /// </summary>
        int InitCars(Vec3[] spots, short[] units)
        {
            int slots = SlotEntity.Length, nc = 0;
            Driving = new int[slots]; drivingOwnUnit = new int[slots]; carExitTick = new int[slots]; drivingOwnShield = new float[slots]; transformHeld = new bool[slots];
            for (int q = 0; q < slots; q++) { Driving[q] = -1; carExitTick[q] = int.MinValue / 2; }
            InitArms(slots);
            for (int i = 0; i < Count && nc < spots.Length; i++)
            {
                if (E[i].Kind != EntityKind.Monster || E[i].Posted) continue;
                var park = Terrain.Rooms.ToRoom(spots[nc]);
                Spawn(i, EntityKind.Monster, CarFaction, units == null ? (short)MatchRuleSet.UnitCar : units[nc], park.Room, park.Pos, true);
                E[i].M.Y = park.Y; E[i].M.PeakY = park.Y; E[i].IsCar = true;
                nc++;
            }
            return nc;
        }

        /// <summary>试验场（ARC-R229、R230）：规则集写的每辆载具停在它写的位置上（地面的高度按地形放）。</summary>
        void InitYard()
        {
            var y = Rules.Yard;
            var spots = new Vec3[y.Parks.Length];
            for (int k = 0; k < spots.Length; k++) spots[k] = new Vec3(y.Parks[k].X, Terrain.Ground(Terrain.MainRoom, y.Parks[k].X, y.Parks[k].Z, 0.1f, 50f), y.Parks[k].Z);
            int nc = InitCars(spots, y.Units);
            if (nc != spots.Length) throw new InvalidOperationException("the yard parks " + spots.Length + " vehicles but the rule set left room for " + nc + " (Rules.Monsters)");
        }

        /// <summary>玩家换成另一种单位：出手相关的运动状态清零（和换主武器同一段，Simulation.Wear 也用它）。</summary>
        void ChangeUnit(int player, int unit)
        {
            E[player].Unit = (short)unit;
            ref MotorState m = ref E[player].M;
            m.Heat = 0; m.Ammo = 0; m.AttackCd = 0; m.StallLeft = 0; m.WindLeft = 0; m.WindHeavy = false; m.WindLunge = 0; m.BurstLeft = 0; m.Bursting = false;
            m.Momentum = 0; m.LastAct = 0; m.ChainLeft = 0; m.ChargeTicks = 0; m.Chute = false; m.NoPower = false;
        }

        /// <summary>
        /// 人 i 坐得进车 c 吗：停着的车、活着、同一个房间、组装好了（ARC-R258）、不是对方的（产区 PvP：守方能开产区里留着的车，进攻方不带载具，TPL-R78）、
        /// 装了驾驶座（只装核心的无人车没有驾驶座，坐不进去，STN-R111）。
        /// </summary>
        bool Boardable(int i, int c)
        {
            return E[c].IsCar && E[c].Alive && E[c].M.Room == E[i].M.Room && Tick >= E[c].ReadyTick && !Rules.IsHostile(E[i].Faction, E[c].Faction) && Rules.Units[E[c].Unit].Drivable;
        }

        /// <summary>坐进车里（ARC-R95“跳到载具头上就坐进去开始驾驶”）：车从场上取下，玩家自己换成车这个单位，护盾就是车的血量；自己原来的单位和护盾记着。</summary>
        void EnterCar(int i, int car)
        {
            int q = SlotOf[i];
            Driving[q] = car; drivingOwnUnit[q] = E[i].Unit; drivingOwnShield[q] = E[i].Shield;
            ChangeUnit(i, E[car].Unit);   // 停着的车是哪种单位，坐进去就换成哪种（内部世界的占位小车，或者蓝图搭的载具；停下时是哪种形态就是哪种）
            E[i].FormTo = 0; transformHeld[q] = true;   // 起跳上车的那一下不算按了变形键
            ResetArms(q, E[car].Unit);
            E[i].Shield = E[car].Shield;
            E[i].M.Room = E[car].M.Room; E[i].M.Pos = E[car].M.Pos; E[i].M.Y = E[car].M.Y; E[i].M.PeakY = E[i].M.Y; E[i].M.VelY = 0f;
            E[i].M.Facing = E[car].M.Facing; E[i].M.Speed = 0f;   // 坐进去时车头朝着车停着的方向，从停着开起（STN-R96.1 车头会转）
            E[i].M.Lay = E[car].M.Lay; E[i].M.FlipLeft = 0;      // 翻倒着的车坐进去还是倒着（STN-R96.3：贴地的有移动组件照样能开）
            E[car].Alive = false; E[car].Deployed = false;
            if (VehicleSlotCount(Rules) > 0) CarEntered(i, car);   // 产区的停车场：记下地主最后开的是哪一台（ZoneGarage.cs）
        }

        /// <summary>
        /// 离开车。destroyed 为假：自己下车（ARC-R95“按住下+跳跃离开载具”）——车带着剩下的血量停在原地，人往上跳出来。
        /// 为真：车坏了（血量打空，或者连车带人掉出了关卡）——车没了。两种情况下人都换回自己原来的单位和护盾。
        /// </summary>
        void LeaveCar(int i, bool destroyed)
        {
            int q = SlotOf[i], car = Driving[q];
            float left = E[i].Shield;
            // 停下来的车是此刻的形态（正在变的算变完：ARC-R270）
            int form = E[i].FormTo > 0 ? E[i].FormTo - 1 : E[i].Unit;
            E[i].FormTo = 0;
            if (Rules.Units[form].Drivable) E[car].Unit = (short)form;
            Driving[q] = -1; carExitTick[q] = Tick; DropArms(q);
            Lay lay = E[i].M.Lay;
            ChangeUnit(i, drivingOwnUnit[q]); E[i].M.Speed = 0f; E[i].M.Lay = Lay.Upright; E[i].M.FlipLeft = 0;   // 人没有车速、倒向
            E[i].Shield = drivingOwnShield[q];
            // 在半空中下车（浮空车飞得高，ARC-R243），或者车在半空中坏了：开降落伞（ARC-R245，用户 2026-12-13 18:55：“给降落伞”）
            if (E[i].M.Y - Terrain.Ground(E[i].M.Room, E[i].M.Pos.X, E[i].M.Pos.Z, Rules.Units[E[i].Unit].Radius, E[i].M.Y) > Rules.ChuteFromHeight) { E[i].M.Chute = true; E[i].M.PeakY = E[i].M.Y; }
            if (destroyed) return;
            E[car].Alive = true; E[car].Deployed = true; E[car].Shield = left;
            E[car].M.Room = E[i].M.Room; E[car].M.Pos = E[i].M.Pos; E[car].M.Y = E[i].M.Y; E[car].M.PeakY = E[i].M.Y; E[car].M.Vel = new Vec2(0f, 0f); E[car].M.VelY = 0f;
            E[car].M.Facing = E[i].M.Facing;   // 车头朝着下车时开的方向
            E[car].M.Lay = lay;                // 翻倒着下车：车照样倒着（等人推一把，STN-R96.3）
            E[car].M.Speed = 0f; E[car].Order = RobotOrderKind.Move; E[car].OrderPos = E[car].M.Pos; E[car].OrderTarget = -1; E[car].Target = -1;   // 装了核心的车：人下车后原地待命（细节设计第四节）
            E[i].M.VelY = Rules.JumpSpeed;
        }

        /// <summary>
        /// 变形（ARC-R270，用户 2026-12-13 20:49：“在驾驶室里准备一个按钮来控制全车的运动机构启动，就能进行变形了”）：按下变形键（按住不算多次），
        /// 全车机构开始从关到开、或从开到关；走完（最慢的机构走完，UnitDef.TransformSec）换成另一种形态的单位——走法、速度、底盘外形跟着换（ARC-R232）。
        /// 变的过程中照常开（机构在动，车身跟着；画面由客户端按同一个 VehicleRig.Pose 摆零件）。
        /// </summary>
        void StepTransform(int i, int q)
        {
            bool down = (LastInput[q].Buttons & InputCmd.Transform) != 0, was = transformHeld[q];
            transformHeld[q] = down;
            if (E[i].FormTo > 0)
            {
                if (Tick < E[i].FormDoneTick) return;
                float shield = E[i].Shield;
                ChangeUnit(i, E[i].FormTo - 1);
                E[i].Shield = shield;                 // 同一辆车：血量不变
                E[i].FormTo = 0;
                return;
            }
            var def = Rules.Units[E[i].Unit];
            if (!down || was || def.OtherForm < 0 || E[i].M.NoPower) return;   // 断了电机构动不了（ARC-R274）；已经在变的照样变完
            int ticks = Math.Max(1, Ticks(def.TransformSec));
            E[i].FormTo = def.OtherForm + 1; E[i].FormDoneTick = Tick + ticks;
            Emit(MatchEventType.VehicleTransform, i, def.OtherForm, E[i].M.Pos, ticks);
        }

        bool[] transformHeld = new bool[0];

        const float JumpOffBand = 0.6f;   // 起跳的头一两步：脚离地面不超过这么高（几何上的量：跳起来一个 tick 升不了这么多）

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
                    if (Terrain.Course != null && Terrain.LevelSpace(E[i].M.Room) && E[i].M.Y < Terrain.Course.FailBelowY) { LeaveCar(i, true); continue; }   // 连车带人掉出去了：车没了，人按掉下去算（球面房间里掉不下去）
                    if (LastInput[q].MoveZ < -40 && (LastInput[q].Buttons & InputCmd.Jump) != 0) { LeaveCar(i, false); continue; }
                    StepTransform(i, q);
                    StepArms(i, q, (LastInput[q].Buttons & InputCmd.Light) != 0);   // 车上的攻击组件（ARC-R269）；玩家的座位就是他的席位
                    // 碾压：碰到的敌人隔一会儿扣一次
                    if (Tick % Math.Max(1, Ticks(inner.CarCrushSec)) == 0)
                    {
                        float mine = Rules.Units[E[i].Unit].Radius;
                        for (int j = 0; j < Count; j++)
                        {
                            if (j == i || !HostileBody(j, E[i].M.Room, E[i].Faction)) continue;
                            float reach = mine + Rules.Units[E[j].Unit].Radius + inner.CarCrushReach;   // 身体互相挤开之后正好隔着两个半径：再多算一点才碰得到
                            if (Toward(i, E[j].M.Pos).LenSq > reach * reach || Math.Abs(E[j].M.Y - E[i].M.Y) > Rules.BodyHeight) continue;
                            Damage(i, E[i].Faction, 0, j, Rules.Weapons[MatchRuleSet.WeaponEnvironment], inner.CarCrushDamage, 0, 0, -1);
                        }
                    }
                    continue;
                }
                StepPush(i, q);   // 下车推一把翻倒的车（STN-R96.3、R99.2，Simulation.Tip.cs）
                if (Tick - carExitTick[q] < Ticks(inner.CarReenterSec)) continue;
                // 在车旁起跳：坐进去（ARC-R241，用户 2026-12-13 18:45：“人在车旁跳起就默认要驾驶，不管车多高，都有一个一跃而起从顶部入舱的动画动作”）。
                // 起跳就是这一步按着跳跃、正往上升、脚还贴着地面附近；入舱的那一跃是客户端的动画，模拟里当场就换成车
                if (E[i].M.VelY > 0f)
                {
                    if ((LastInput[q].Buttons & InputCmd.Jump) == 0 || E[i].M.Y - Terrain.Ground(E[i].M.Room, E[i].M.Pos.X, E[i].M.Pos.Z, Rules.Units[E[i].Unit].Radius, E[i].M.Y) > JumpOffBand) continue;
                    int best = -1; float bestD = float.MaxValue;
                    for (int c = 0; c < Count; c++)
                    {
                        if (!Boardable(i, c)) continue;
                        float reach = Rules.Units[E[c].Unit].Radius + inner.CarBesideReach, d = Toward(i, E[c].M.Pos).LenSq;
                        if (d <= reach * reach && Math.Abs(E[i].M.Y - E[c].M.Y) <= Rules.BodyHeight && d < bestD) { bestD = d; best = c; }
                    }
                    if (best >= 0) EnterCar(i, best);
                    continue;
                }
                if (E[i].M.Chute) continue;   // 打着降落伞往下飘：不会又落回刚下的那辆车里（车就在正下方，ARC-R245）
                // 从上面落到车顶上：坐进去
                for (int c = 0; c < Count; c++)
                {
                    if (!Boardable(i, c)) continue;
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
            InnerCoverUp = GuardInGoalZone();
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed || !E[i].Alive) continue;
                // 掉下去了：算一次失败，过 RetrySec 回到检查点。被打倒走的是原有的死亡，同样在 Die 里记一次失败
                if (Terrain.LevelSpace(E[i].M.Room) && E[i].M.Y < c.FailBelowY) { Die(-1, -1, i); continue; }   // 失败线是关卡坐标里的高度；球面的房间里掉不下去
                // 检查点全队共享、只往前记（ARC-R190）：谁碰到编号更大的，全队都换
                for (int k = c.Checkpoints.Length - 1; k > InnerCheckpoint; k--)
                    if (AtMark(i, c.Checkpoints[k], r)) { InnerCheckpoint = k; Emit(MatchEventType.InnerCheckpoint, i, k, E[i].M.Pos); break; }
                // 到终点：每个人第一次到各报一次（C=1 是第一个到的，那一下算关卡通关）；之后关卡照常进行（ARC-R188）
                if (!InnerReached[q] && !InnerCoverUp && AtMark(i, c.Goal, r))   // 只要身体碰到就算按下，不用按键（ARC-R205）；罩着的时候碰不到
                {
                    InnerReached[q] = true;
                    bool first = InnerClearedTick < 0;
                    if (first) { InnerClearedTick = Tick; InnerClearedBy = i; }
                    // V：从进来到碰到终点用了几秒；D=1：一路上房间里只有他一个人（单人速通，ARC-R195）
                    if (Events != null) Events.OnEvent(new MatchEvent { Tick = Tick, Type = MatchEventType.InnerCleared, A = i, B = InnerFails[q], C = first ? 1 : 0, D = InnerSolo[q] ? 1 : 0, X = E[i].M.Pos.X, Z = E[i].M.Pos.Z, V = InnerSec(i) });
                }
            }
        }
    }
}
