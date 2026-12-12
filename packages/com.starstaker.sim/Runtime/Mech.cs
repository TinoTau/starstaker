// 机关在模拟里的那一半（统一架构 A4 第二步；IW-020、IW-037、IWA-05、IWA-06；ARC-R65、R66）。
// 每件机关一个字节的状态：触发器是“通 / 断”，门是“开 / 关”，平台是“走 / 停”。每个 tick 先算触发器，再算被控制的东西。
// 状态进快照；门开没开、平台走到哪由 Terrain 记着，客户端的预测用的是同一份（IWA-06）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>每件机关的状态：0 或 1（没有机关时为空）。</summary>
        public byte[] MechState = new byte[0];
        int[] mechHitTick = new int[0], mechLostTick = new int[0];
        int[] mechRate = new int[0];        // 受控的平台此刻的速率（1 往前、0 停、-1 往回）
        int[] mechHoldUntil = new int[0];   // 延时的定时器通到哪个 tick
        bool[] beamLit = new bool[0]; bool hasBeams;
        bool[] mechPressed = new bool[0];   // 倒计时压力板：上一个 tick 有没有人踩着   // 能源光束：每件接收器这一个 tick 有没有被照到
        /// <summary>钥匙：谁带着（实体编号，没人带是 -1）、此刻在哪、什么时候掉在地上的。</summary>
        public int[] KeyCarrier = new int[0]; public Vec3[] KeyAt = new Vec3[0];
        
        int[][] hazardHitTick = new int[0][]; // 周期障碍：每个席位上一次被它碰到的 tick
        int[] hazardBlockedPass = new int[0]; // 会动的横杆：它在第几趟（加 1）上碰到了挡它的实体（ARC-R114）；0 为没有
        Vec3[] hazardBlockedFrom = new Vec3[0]; // 那一趟上它刚碰到实体时自己的中心在哪：屏障只保护在屏障后面的人，“后面”是相对这一点说的（ARC-R117）
        /// <summary>每件机关在哪个房间（它在关卡里写的位置落在哪个房间，RoomTable.RoomOfPoint）：机关只和同一个房间里的人、东西打交道（ARC-R155）。</summary>
        int[] mechRoom = new int[0];
        /// <summary>传送装置的两头（ARC-R157：房间之间只通过传送装置走）：各是所在房间里的一处，两头可以在不同的房间、不同形状的房间。不是传送装置的没有意义。</summary>
        Spot[] teleA = new Spot[0], teleB = new Spot[0];

        void InitMech()
        {
            var parts = Terrain.Mech; int n = parts.Length;
            MechState = new byte[n]; mechHitTick = new int[n]; mechLostTick = new int[n]; mechRate = new int[n]; mechHoldUntil = new int[n]; beamLit = new bool[n]; mechPressed = new bool[n];
            foreach (var part in parts) if (part.Kind == MechKind.Emitter) hasBeams = true;
            KeyCarrier = new int[n]; KeyAt = new Vec3[n]; hazardBlockedPass = new int[n]; hazardBlockedFrom = new Vec3[n]; hazardHitTick = new int[n][];
            mechRoom = new int[n]; teleA = new Spot[n]; teleB = new Spot[n];
            for (int k = 0; k < n; k++)
            {
                mechHitTick[k] = int.MinValue / 2; KeyCarrier[k] = -1; KeyAt[k] = parts[k].Pos;
                mechRoom[k] = Terrain.Rooms.RoomOfPoint(parts[k].Pos);
                if (parts[k].Kind == MechKind.Teleport) { teleA[k] = Terrain.Rooms.ToRoom(parts[k].Pos); teleB[k] = Terrain.Rooms.ToRoom(parts[k].Track.B); }
                if (parts[k].Kind == MechKind.Platform) mechRate[k] = parts[k].Return ? -1 : 0;
                if (parts[k].Kind == MechKind.Hazard || parts[k].Kind == MechKind.Shooter || parts[k].Kind == MechKind.Teleport) { hazardHitTick[k] = new int[SlotEntity.Length]; for (int q = 0; q < SlotEntity.Length; q++) hazardHitTick[k][q] = int.MinValue / 2; }
            }
        }

        /// <summary>这件触发器此刻算不算“通”：钥匙要用掉了才算，别的看状态是不是 1。</summary>
        public bool MechOn(int k) { return Terrain.Mech[k].Kind == MechKind.Key ? MechState[k] == KeyState.Used : MechState[k] != 0; }

        void SetMechByte(int k, byte v)
        {
            if (MechState[k] == v) return;
            MechState[k] = v;
            Emit(MatchEventType.MechChanged, k, v, new Vec2(KeyAt[k].X, KeyAt[k].Z));
        }

        /// <summary>
        /// 钥匙卡（ARC-R68 的钥匙；规则按 ARC-R131、R134 改过）：在原处时，碰到它的玩家把它带走；带着的人失败回检查点，钥匙卡留在他身上；
        /// 只要有人带着，队里任何一个人走到读它的门跟前，门就开，钥匙卡用掉（R135）。带着的人离开了对局，钥匙卡回到原处。
        /// </summary>
        void StepKey(int k)
        {
            var p = Terrain.Mech[k]; byte st = MechState[k];
            if (st == KeyState.Used) return;
            if (st == KeyState.Carried)
            {
                int c = KeyCarrier[k];
                if (!E[c].Deployed) { KeyCarrier[k] = -1; KeyAt[k] = p.Pos; SetMechByte(k, KeyState.Home); return; }   // 带着的人走了：回到原处，别人还能拿
                if (E[c].Alive) KeyAt[k] = new Vec3(E[c].M.Pos.X, E[c].M.Y + Rules.BodyHeight + 0.3f, E[c].M.Pos.Z);   // 跟在头顶上；他倒下到重新出现之间留在原地不动
                for (int d = 0; d < Terrain.Mech.Length; d++)
                {
                    var door = Terrain.Mech[d];
                    if (door.Kind != MechKind.Door || Array.IndexOf(door.Inputs, k) < 0) continue;
                    var box = Terrain.DoorSolid(d);
                    for (int q = 0; q < SlotEntity.Length; q++)
                    {
                        int i = SlotEntity[q];
                        if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[d]) continue;   // 走到门跟前：要在门的那个房间里
                        float x = E[i].M.Pos.X, dx = x < box.Min.X ? box.Min.X - x : x > box.Max.X ? x - box.Max.X : 0f;
                        float z = E[i].M.Pos.Z, dz = z < box.Min.Z ? box.Min.Z - z : z > box.Max.Z ? z - box.Max.Z : 0f;
                        if (dx * dx + dz * dz > Rules.Inner.KeyUseReach * Rules.Inner.KeyUseReach || E[i].M.Y > box.Max.Y || E[i].M.Y + Rules.BodyHeight < box.Min.Y) continue;
                        KeyCarrier[k] = -1; KeyAt[k] = new Vec3((box.Min.X + box.Max.X) * 0.5f, (box.Min.Y + box.Max.Y) * 0.5f, (box.Min.Z + box.Max.Z) * 0.5f);
                        SetMechByte(k, KeyState.Used);
                        return;
                    }
                }
                return;
            }
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k]) continue;
                float dx = E[i].M.Pos.X - KeyAt[k].X, dz = E[i].M.Pos.Z - KeyAt[k].Z, dy = E[i].M.Y + Rules.BodyHeight * 0.5f - KeyAt[k].Y;
                if (dx * dx + dz * dz > p.Radius * p.Radius || Math.Abs(dy) > Rules.BodyHeight) continue;
                KeyCarrier[k] = i; SetMechByte(k, KeyState.Carried);
                return;
            }
        }

        /// <summary>周期障碍（ARC-R69）：此刻碰到它的玩家扣一次护盾（走同一条伤害管线；扣光了就是被打倒，算一次失败）。不挡路。</summary>
        /// <summary>第 m 组会动的方块体上站着几个：玩家，还有箱子。</summary>
        int WeightOn(int m)
        {
            int n = 0;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (E[i].Alive && E[i].Deployed && Terrain.LevelSpace(E[i].M.Room) && Terrain.StandsOnMover(m, E[i].M.Pos, E[i].M.Y, 0f)) n++;
            }
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
                if (parts[k].Kind == MechKind.Crate && parts[k].Mover != m && Terrain.StandsOnMover(m, new Vec2(Terrain.FreePos[parts[k].Mover].X, Terrain.FreePos[parts[k].Mover].Z), Terrain.FreePos[parts[k].Mover].Y, 0f)) n++;
            return n;
        }

        /// <summary>有没有带近战武器的玩家在这件机关跟前（磁铁只吸带近战武器的人，ARC-R98）。</summary>
        bool MeleeNear(MechPart p, int room)
        {
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != room || Rules.Weapons[Rules.Units[E[i].Unit].Weapon].Class != DamageClass.Melee) continue;
                float dx = E[i].M.Pos.X - p.Pos.X, dy = E[i].M.Y + Rules.BodyHeight * 0.5f - p.Pos.Y, dz = E[i].M.Pos.Z - p.Pos.Z;
                if (dx * dx + dy * dy + dz * dz <= p.Radius * p.Radius) return true;
            }
            return false;
        }

        void StepHazard(int k)
        {
            var p = Terrain.Mech[k];
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            if (!active) return;
            var box = Solid.Aligned(p.Track.At(Tick).Pos, p.Half);
            bool beat = Tick % Math.Max(1, Ticks(Rules.Inner.HazardRearmSec)) == 0;   // 对副武器实体：每隔一个“再次生效”的间隔算一下
            bool moving = (p.Track.B - p.Track.A).Len > 1e-4f && p.Track.PeriodTicks > 0, blocked = false;
            int pass = moving ? (int)(2L * Tick / p.Track.PeriodTicks) + 1 : 0;   // 从一头到另一头算一趟
            if (ObjectCount > 0)
            {
                // 陷阱会消灭能量站（ARC-R113，用户 2026-12-12 15:27：“有生命值，会被陷阱或者守卫消灭”）：碰着它的站挨打
                if (beat)
                    for (int o = ObjectCount - 1; o >= 0; o--)
                        if (Objects[o].Room == mechRoom[k] && Objects[o].Kind == SecondaryKind.Station && Rules.IsHostile(Rules.WildFaction, Objects[o].Faction)
                            && box.BlocksBody(Objects[o].Pos.X, Objects[o].Pos.Z, Rules.Growth.ObjectBodyRadius, Objects[o].Y, Objects[o].Lift * 2f)) HitObject(o, p.Damage);
            }
            // 停着的车也挨陷阱（ARC-R95“被陷阱或者敌人攻击后掉血最后被破坏”）
            if (Rules.Inner.Cars > 0 && beat)
            {
                for (int c = 0; c < Count; c++)
                    if (E[c].IsCar && E[c].Alive && E[c].M.Room == mechRoom[k] && box.BlocksBody(E[c].M.Pos.X, E[c].M.Pos.Z, Rules.Units[E[c].Unit].Radius + Rules.Inner.HazardReach, E[c].M.Y, Rules.Inner.CarTopHeight))
                        Damage(-1, -1, 0, c, Rules.Weapons[MatchRuleSet.WeaponEnvironment], p.Damage, 0, 0, -1);
            }
            if (ObjectCount > 0)
            {
                // 会动的横杆碰到屏障、物理掩体就算被挡（ARC-R114，用户 2026-12-12 15:27：“横杆碰到屏障就算被挡”）：碰着的这段时间它不伤人，伤害记在挡它的实体上
                if (moving)
                {
                    Vec2 x0 = new Vec2(box.Min.X, box.Centre.Z), x1 = new Vec2(box.Max.X, box.Centre.Z), z0 = new Vec2(box.Centre.X, box.Min.Z), z1 = new Vec2(box.Centre.X, box.Max.Z);
                    bool touching = Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, x0, box.Min.Y, x1, box.Max.Y) || Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, z0, box.Min.Y, z1, box.Max.Y);
                    if (touching && hazardBlockedPass[k] != pass) { hazardBlockedPass[k] = pass; hazardBlockedFrom[k] = box.Centre; }
                    if (touching && beat && !ObjectStops(mechRoom[k], Rules.WildFaction, -1, x0, box.Min.Y, x1, box.Max.Y, p.Damage)) ObjectStops(mechRoom[k], Rules.WildFaction, -1, z0, box.Min.Y, z1, box.Max.Y, p.Damage);
                }
            }
            blocked = moving && hazardBlockedPass[k] == pass;   // 这一趟上碰到过屏障或掩体
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k] || Tick - hazardHitTick[k][q] < Ticks(Rules.Inner.HazardRearmSec)) continue;
                if (!box.BlocksBody(E[i].M.Pos.X, E[i].M.Pos.Z, Rules.Units[E[i].Unit].Radius + Rules.Inner.HazardReach, E[i].M.Y, Rules.BodyHeight)) continue;
                hazardHitTick[k][q] = Tick;
                // 横杆这一趟碰到过屏障（ARC-R114）：屏障只保护在它后面的人（ARC-R117，用户 2026-12-12 15:43：“屏障只能保护屏障之后的人，而不是任何一边的人”）——
                // 从横杆刚碰到屏障时的位置到这个人之间，还隔着挡它的实体，这个人这一趟就不挨打；和横杆在同一边的人照样挨打
                if (blocked && Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, new Vec2(hazardBlockedFrom[k].X, hazardBlockedFrom[k].Z), hazardBlockedFrom[k].Y, E[i].M.Pos, E[i].M.Y + Rules.SightHeight)) continue;
                // 陷阱算攻击（ARC-R112）：从障碍的中心到人的这一击，被屏障或物理掩体挡下了就不扣护盾（伤害记在实体上）
                if (ObjectCount > 0 && ObjectStops(mechRoom[k], Rules.WildFaction, -1, new Vec2(box.Centre.X, box.Centre.Z), box.Centre.Y, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, p.Damage)) continue;
                Damage(-1, -1, 0, i, Rules.Weapons[MatchRuleSet.WeaponEnvironment], p.Damage, 0, 0, -1);
            }
        }

        /// <summary>
        /// 触发倒计时的压力板（ARC-R82、R83，用户 2026-12-12 11:01“触发倒计时的压力板”、倒计时走完“机关断开”）：
        /// 踩上去的那一下开始通 HoldSec 秒，时间到了就断；一直站在上面不会续，走下来再踩才重新开始。状态是剩下的时间分成 CountdownSteps 档（0 是断着）。
        /// </summary>
        void StepCountdownPlate(int k)
        {
            var p = Terrain.Mech[k];
            bool pressed = SomeoneOn(p, mechRoom[k]);
            if (pressed && !mechPressed[k]) mechHoldUntil[k] = Tick + Ticks(p.HoldSec);
            mechPressed[k] = pressed;
            int left = mechHoldUntil[k] - Tick, total = Math.Max(1, Ticks(p.HoldSec));
            SetMechByte(k, left <= 0 ? (byte)0 : (byte)Math.Max(1, (left * InnerRules.CountdownSteps + total - 1) / total));
        }

        readonly List<Vec3> boltNow = new List<Vec3>(), boltPrev = new List<Vec3>();

        /// <summary>定期射击的装置（ARC-R82、R85“都扣护盾”）：弹丸这一个 tick 走过的那一小段碰到谁，谁扣 Damage 点护盾；同一台装置一秒内对同一个人只算一次（与周期障碍同一个数）。弹丸不因为打中人停下（占位）。</summary>
        void StepShooter(int k)
        {
            var p = Terrain.Mech[k];
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            if (!active) return;
            if (Terrain.Aims(k))
            {
                // 箱庭：开火的这个 tick 瞄离它最近的玩家，只定水平方向（ARC-R138、R140）；没有人就照上一发的方向
                int period = Math.Max(1, Ticks(p.PeriodSec));
                if (Tick % period == 0)
                {
                    float[] aim = Terrain.AimOf(k); int shot = Tick / period, slot = shot % Terrain.AimSlots;
                    aim[slot] = aim[(slot + Terrain.AimSlots - 1) % Terrain.AimSlots];
                    float best = float.MaxValue;
                    for (int q = 0; q < SlotEntity.Length; q++)
                    {
                        int i = SlotEntity[q];
                        if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k]) continue;
                        float dx = E[i].M.Pos.X - p.Pos.X, dz = E[i].M.Pos.Z - p.Pos.Z, d2 = dx * dx + dz * dz;
                        if (d2 < best && d2 > 1e-4f) { best = d2; aim[slot] = (float)Math.Atan2(dz, dx); }
                    }
                }
            }
            Bolts.At(Terrain, k, Tick, Rules.TickHz, Rules.Inner, boltNow, boltPrev);
            for (int b = 0; b < boltNow.Count; b++)
            {
                // 陷阱算攻击（ARC-R112）：弹丸这一个 tick 走的这一段撞上了挡它的实体——伤害记在实体上（打空了它消失），这一发没了；
                // 之前已经被挡下的（从装置到它此刻的位置之间有实体挡着）不再出现
                if (ObjectCount > 0)
                {
                    Vec2 from = new Vec2(p.Pos.X, p.Pos.Z), was = new Vec2(boltPrev[b].X, boltPrev[b].Z), at2 = new Vec2(boltNow[b].X, boltNow[b].Z);
                    if (Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, from, p.Pos.Y, at2, boltNow[b].Y))
                    {
                        if (!Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, from, p.Pos.Y, was, boltPrev[b].Y)) ObjectStops(mechRoom[k], Rules.WildFaction, -1, from, p.Pos.Y, at2, boltNow[b].Y, p.Damage);   // 刚撞上的这一个 tick：记一次伤害（屏障、能量站挨这一下）
                        continue;
                    }
                }
                Vec3 mid = (boltNow[b] + boltPrev[b]) * 0.5f;
                // 停着的车：弹丸打到它身上（同一辆车一个间隔里只算一次）
                if (Rules.Inner.Cars > 0)
                    for (int c = 0; c < Count; c++)
                    {
                        if (!E[c].IsCar || !E[c].Alive || E[c].M.Room != mechRoom[k] || Tick - E[c].TrapHitTick < Ticks(Rules.Inner.HazardRearmSec)) continue;
                        float cr = Rules.Units[E[c].Unit].Radius + Rules.Inner.BoltRadius, cdx = boltNow[b].X - E[c].M.Pos.X, cdz = boltNow[b].Z - E[c].M.Pos.Z;
                        if (cdx * cdx + cdz * cdz > cr * cr || boltNow[b].Y < E[c].M.Y - Rules.Inner.BoltRadius || boltNow[b].Y > E[c].M.Y + Rules.Inner.CarTopHeight + Rules.Inner.BoltRadius) continue;
                        E[c].TrapHitTick = Tick;
                        Damage(-1, -1, 0, c, Rules.Weapons[MatchRuleSet.WeaponEnvironment], p.Damage, 0, 0, -1);
                    }
                for (int q = 0; q < SlotEntity.Length; q++)
                {
                    int i = SlotEntity[q];
                    if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k] || Tick - hazardHitTick[k][q] < Ticks(Rules.Inner.HazardRearmSec)) continue;
                    float reach = Rules.Units[E[i].Unit].Radius + Rules.Inner.BoltRadius;
                    bool hit = false;
                    foreach (var at in new[] { boltNow[b], mid, boltPrev[b] })
                    {
                        float dx = at.X - E[i].M.Pos.X, dz = at.Z - E[i].M.Pos.Z;
                        if (dx * dx + dz * dz <= reach * reach && at.Y >= E[i].M.Y - Rules.Inner.BoltRadius && at.Y <= E[i].M.Y + Rules.BodyHeight + Rules.Inner.BoltRadius) { hit = true; break; }
                    }
                    if (!hit) continue;
                    hazardHitTick[k][q] = Tick;
                    Damage(-1, -1, 0, i, Rules.Weapons[MatchRuleSet.WeaponEnvironment], p.Damage, 0, 0, -1);
                }
            }
        }

        /// <summary>传送装置（ARC-R82）：踩到一头的人出现在另一头，速度清零。传送之后 TeleportRearmSec 之内这台装置不再传送他（不然两头都能进的会来回弹）。只传送玩家，不传送箱子（占位）。</summary>
        void StepTeleport(int k)
        {
            var p = Terrain.Mech[k];
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            if (!active) return;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed || Tick - hazardHitTick[k][q] < Ticks(Rules.Inner.TeleportRearmSec)) continue;
                Spot to;
                if (OnPad(i, teleA[k], p.Radius)) to = teleB[k];
                else if (p.Return && OnPad(i, teleB[k], p.Radius)) to = teleA[k];
                else continue;
                hazardHitTick[k][q] = Tick;
                // 换到另一头所在的房间（ARC-R157）：房间与位置一起换，这是单位换房间的唯一一处
                E[i].M.Room = (byte)to.Room; E[i].M.Pos = to.Pos; E[i].M.Y = to.Y; E[i].M.PeakY = to.Y; E[i].M.Vel = new Vec2(0, 0); E[i].M.VelY = 0f;
                Emit(MatchEventType.MechChanged, k, MechState[k], to.Pos);
            }
        }

        /// <summary>实体 i 是不是踩在传送装置的这一头上：在这一头的房间里，按那个房间的形状量（地面内离它不超过 radius，脚底贴着它）。</summary>
        bool OnPad(int i, Spot pad, float radius)
        {
            if (E[i].M.Room != pad.Room) return false;
            Vec2 rel; float relY;
            Terrain.ShapeOf(pad.Room).Local(pad.Pos, pad.Y, E[i].M.Pos, E[i].M.Y, out rel, out relY);
            return rel.LenSq <= radius * radius && Math.Abs(relY) <= Rules.Inner.PlateReach;
        }

        /// <summary>有没有一个活着、在场的单位踩在这块压力板上：水平离板心不超过它的半径，脚底贴着板面。</summary>
        bool SomeoneOn(MechPart p, int room)
        {
            int players = 0;
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != room || E[i].Kind == EntityKind.Structure) continue;
                float dx = E[i].M.Pos.X - p.Pos.X, dz = E[i].M.Pos.Z - p.Pos.Z;
                if (dx * dx + dz * dz > p.Radius * p.Radius || Math.Abs(E[i].M.Y - p.Pos.Y) > Rules.Inner.PlateReach) continue;
                if (p.People <= 0) return true;
                if (E[i].Kind == EntityKind.Player) players++;
            }
            // 要几个人同时踩的板（ARC-R86“多人同时触发”）：只数玩家，箱子不算
            if (p.People > 0) return players >= p.People;
            // 箱子压在上面也算（ARC-R73）
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                if (parts[k].Kind != MechKind.Crate || CrateLost(k) || mechRoom[k] != room) continue;
                Vec3 c = Terrain.FreePos[parts[k].Mover]; float dx = c.X - p.Pos.X, dz = c.Z - p.Pos.Z;
                if (dx * dx + dz * dz <= p.Radius * p.Radius && Math.Abs(c.Y - p.Pos.Y) <= Rules.Inner.PlateReach) return true;
            }
            return false;
        }

        bool SomeoneInDoor(int k)
        {
            var door = Terrain.DoorSolid(k);
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k] || E[i].Kind == EntityKind.Structure) continue;
                if (door.BlocksBody(E[i].M.Pos.X, E[i].M.Pos.Z, Rules.Units[E[i].Unit].Radius, E[i].M.Y, Rules.BodyHeight)) return true;
            }
            return false;
        }

        bool MechInput(MechPart p)
        {
            bool on = p.All;
            foreach (int src in p.Inputs) { bool s = MechOn(src); if (p.All) on &= s; else on |= s; }
            return on != p.Invert;
        }

        void SetMech(int k, bool on)
        {
            byte v = on ? (byte)1 : (byte)0;
            if (MechState[k] == v) return;
            MechState[k] = v;
            Emit(MatchEventType.MechChanged, k, v, new Vec2(Terrain.Mech[k].Pos.X, Terrain.Mech[k].Pos.Z));
        }

        /// <summary>
        /// 箱子（ARC-R73）：推它是移动的规则（Terrain.PushFree）；这里只管它往下掉——底下没有东西托着就匀速下落，落到托得住的地方为止。
        /// 掉到失败线以下就是丢了：过 CrateLostReturnSec 回到原处（箱子这一条是占位）。状态见 CrateState：低位是挨了几下，Lost 是丢了。
        /// </summary>
        void StepCrate(int k)
        {
            var p = Terrain.Mech[k]; int m = p.Mover;
            if (CrateLost(k))
            {
                if (Tick - mechLostTick[k] >= Ticks(Rules.Inner.CrateLostReturnSec)) { Terrain.SetFree(m, p.Pos); SetMechByte(k, 0); }
                return;
            }
            Vec3 at = Terrain.FreePos[m];
            // 底下的平台、水面（ARC-R91“人和箱子浮在水面上，水涨就被托上去”）升上来把它顶住了：跟着往上让，最多让 CrateLiftStep
            if (!Terrain.FreeFits(m, at, Terrain.CrateRestSkin))
            {
                float lo = 0f, hi = Rules.Inner.CrateLiftStep;
                if (Terrain.FreeFits(m, new Vec3(at.X, at.Y + hi, at.Z), Terrain.CrateRestSkin))
                {
                    for (int it = 0; it < 8; it++) { float mid = (lo + hi) * 0.5f; if (Terrain.FreeFits(m, new Vec3(at.X, at.Y + mid, at.Z), Terrain.CrateRestSkin)) hi = mid; else lo = mid; }
                    at = new Vec3(at.X, at.Y + hi, at.Z); Terrain.SetFree(m, at);
                }
            }
            Vec3 down = new Vec3(at.X, at.Y - Rules.Inner.CrateFallSpeed * Dt, at.Z);
            if (Terrain.FreeFits(m, down, Terrain.CrateRestSkin)) Terrain.SetFree(m, down);
            else
            {
                // 落不了一整步：贴到托着它的东西上（一点一点试，最多试到 1 毫米）
                float lo = 0f, hi = Rules.Inner.CrateFallSpeed * Dt;
                for (int it = 0; it < 8; it++) { float mid = (lo + hi) * 0.5f; if (Terrain.FreeFits(m, new Vec3(at.X, at.Y - mid, at.Z), Terrain.CrateRestSkin)) lo = mid; else hi = mid; }
                if (lo > 0f) Terrain.SetFree(m, new Vec3(at.X, at.Y - lo, at.Z));
            }
            if (Terrain.FreePos[m].Y < Terrain.Course.FailBelowY) { mechLostTick[k] = Tick; SetMechByte(k, CrateState.Lost); }
        }

        /// <summary>感应器的范围里有没有它认的人（身体的中心离球心不超过半径）。</summary>
        bool SomeoneNear(MechPart p, int room)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != room || E[i].Kind == EntityKind.Structure) continue;
                bool player = E[i].Kind == EntityKind.Player;
                if (p.Who == SensorWho.Players && !player) continue;
                if (p.Who == SensorWho.Hostiles && (player || !Rules.IsHostile(0, E[i].Faction))) continue;   // 内部关卡里玩家是第 0 方
                float dx = E[i].M.Pos.X - p.Pos.X, dz = E[i].M.Pos.Z - p.Pos.Z, dy = E[i].M.Y + Rules.BodyHeight * 0.5f - p.Pos.Y;
                if (dx * dx + dy * dy + dz * dz <= p.Radius * p.Radius) return true;
            }
            return false;
        }

        /// <summary>
        /// 每个 tick 按清单的次序算一遍。一件机关只读排在它前面的（LevelBlueprint.CheckMech 保证），所以算到它时读到的都是这一个 tick 的新状态，
        /// 一条“压力板 → 线路 → 定时器 → 门”的链当个 tick 就传到头，不用反复算，也连不出环。
        /// </summary>
        void StepMech()
        {
            var parts = Terrain.Mech;
            int doors = Terrain.DoorsOpen, zones = 0;
            if (ObjectCount > 0) BuildField();   // 陷阱的攻击要看此刻场上的屏障与掩体
            // 能源光束按上一个 tick 结束时的样子走一遍（发射器开没开、镜子转没转、箱子与平台在哪）：接收器这一个 tick 读到的就是它。
            // 差的这一个 tick 也让“接收器 → …… → 镜子”这样绕回来的连法不成环
            if (hasBeams) Beams.Trace(Terrain, parts, MechState, Rules.Inner.BeamMaxLen, Rules.Inner.BeamMaxBounces, null, beamLit);
            for (int k = 0; k < parts.Length; k++)
            {
                var p = parts[k];
                switch (p.Kind)
                {
                    case MechKind.Emitter: SetMech(k, p.Inputs.Length == 0 || MechInput(p)); break;
                    case MechKind.Mirror: SetMech(k, p.Inputs.Length > 0 && MechInput(p)); break;
                    case MechKind.Receiver: SetMech(k, beamLit[k]); break;
                    case MechKind.Crate: StepCrate(k); break;
                    case MechKind.Plate:
                        if (p.HoldSec > 0f) StepCountdownPlate(k);
                        else SetMech(k, SomeoneOn(p, mechRoom[k]) || (p.Latch && MechState[k] != 0));
                        break;
                    case MechKind.Shooter: StepShooter(k); break;
                    case MechKind.Bounce:
                    case MechKind.Wind:
                    case MechKind.Gravity:
                    case MechKind.Rail:
                    case MechKind.Swing:
                    case MechKind.Magnet:
                    {
                        bool active = p.Inputs.Length == 0 || MechInput(p);
                        SetMech(k, active);
                        if (active) zones |= 1 << k;
                        break;
                    }
                    case MechKind.Teleport: StepTeleport(k); break;
                    case MechKind.Switch: break;                       // 状态由 StrikeSwitch 改
                    case MechKind.Key: StepKey(k); break;
                    case MechKind.Sensor: SetMech(k, SomeoneNear(p, mechRoom[k])); break;
                    case MechKind.MagnetSwitch:   // 磁性开关（ARC-R100“磁性开关吸上去就通”）：带近战武器的人在它跟前就通；人走开之后再保持一会儿（ARC-R127）
                        if (MeleeNear(p, mechRoom[k])) mechHoldUntil[k] = Tick + Ticks(Rules.Inner.MagnetSwitchHoldSec);
                        SetMech(k, Tick < mechHoldUntil[k]);
                        break;
                    case MechKind.Relay: SetMech(k, MechInput(p)); break;
                    case MechKind.Timer:
                        if (p.Inputs.Length == 0)
                        {
                            // 自己循环：通 OnSec、断 OffSec，从对局开始算
                            int on = Math.Max(1, Ticks(p.OnSec)), off = Math.Max(1, Ticks(p.OffSec));
                            SetMech(k, Tick % (on + off) < on);
                        }
                        else
                        {
                            // 延时：读到通就通；读到断之后再通 HoldSec
                            if (MechInput(p)) mechHoldUntil[k] = Tick + Ticks(p.HoldSec);
                            SetMech(k, Tick < mechHoldUntil[k]);
                        }
                        break;
                    case MechKind.Hazard: StepHazard(k); break;
                    case MechKind.Door:
                    {
                        // 通了就开；断了要关时，门框里有人就先开着，等人走开（ARC-R66）
                        // 能炸开的墙（ARC-R101）：不读任何机关、Latch 为真的门——被爆炸波及就开，开了就一直开着（见 MechBlast）
                        bool open = p.Latch && p.Inputs.Length == 0 ? MechState[k] != 0 : MechInput(p) || (MechState[k] != 0 && SomeoneInDoor(k));
                        SetMech(k, open);
                        if (open) doors |= 1 << k; else doors &= ~(1 << k);
                        break;
                    }
                    case MechKind.Seesaw:
                    {
                        // 跷跷板（ARC-R86）：哪一头站的多（人和箱子都算），哪一头往下走、另一头往上走，走到头为止；两头一样多就停在原地。
                        // 状态：0 是这一头在升，1 是不动，2 是这一头在降
                        int rate = Math.Sign(WeightOn(p.Mover) - WeightOn(p.Mover2));
                        if (rate != mechRate[k])
                        {
                            Terrain.SetMoverDrive(p.Mover, Terrain.MoverPhase(p.Mover, Tick), Tick, rate, mechRate[k]);
                            Terrain.SetMoverDrive(p.Mover2, Terrain.MoverPhase(p.Mover2, Tick), Tick, -rate, -mechRate[k]);
                            mechRate[k] = rate;
                        }
                        SetMechByte(k, (byte)(rate + 1));
                        break;
                    }
                    case MechKind.Platform:
                    {
                        // 来回走的：通了走、断了停。“通了过去、断了回来”的：通了往前、断了往回，走到头自己停住
                        bool on = MechInput(p);
                        int rate = p.Return ? (on ? 1 : -1) : (on ? 1 : 0);
                        if (rate != mechRate[k]) { Terrain.SetMoverDrive(p.Mover, Terrain.MoverPhase(p.Mover, Tick), Tick, rate, mechRate[k]); mechRate[k] = rate; }
                        SetMech(k, on);
                        break;
                    }
                    default: throw new InvalidOperationException("mechanism " + k + " is of kind " + p.Kind + ", which the simulation does not know how to run");
                }
            }
            Terrain.SetDoorsOpen(doors);
            Terrain.ZonesOn = zones;
        }

        /// <summary>开关挨了一下：切换一次。同一下攻击（一次挥砍扫过、一发子弹连着几个 tick 都在它旁边）只算一次。</summary>
        void Strike(int k)
        {
            if (Tick - mechHitTick[k] < Ticks(Rules.Inner.SwitchRearmSec)) return;
            mechHitTick[k] = Tick;
            if (Terrain.Mech[k].Kind == MechKind.Switch) { SetMech(k, MechState[k] == 0); return; }
            // 箱子（ARC-R77，用户 2026-12-12 09:35：“攻击箱子，箱子被打3下能打破，打破了就归位”）：状态的低位记挨了几下
            int hits = (MechState[k] & CrateState.HitMask) + 1;
            if (hits >= Rules.Inner.CrateBreakHits) { Terrain.SetFree(Terrain.Mech[k].Mover, Terrain.Mech[k].Pos); hits = 0; }
            SetMechByte(k, (byte)hits);
        }

        /// <summary>第 k 件此刻能不能挨打（开关、在场的箱子），以及打它要对准的那个球。</summary>
        bool Strikable(int k, out Vec3 centre, out float radius)
        {
            var p = Terrain.Mech[k]; centre = p.Pos; radius = p.Radius;
            if (p.Kind == MechKind.Switch) return true;
            if (p.Kind != MechKind.Crate || CrateLost(k)) return false;
            Vec3 at = Terrain.FreePos[p.Mover];
            centre = new Vec3(at.X, at.Y + p.Half.Y, at.Z);
            radius = Math.Max(p.Half.X, Math.Max(p.Half.Y, p.Half.Z)) + 0.15f;   // 子弹停在箱子表面：球比箱子大一圈才算得上
            return true;
        }

        bool CrateLost(int k) { return (MechState[k] & CrateState.Lost) != 0; }


        /// <summary>一次近战出手（ARC-R65）：正面、够得着的开关都挨一下。room、from、fromY 是出手者所在的房间、位置与脚底高度。</summary>
        void MechMelee(int room, Vec2 from, float fromY, Vec2 dir, float reach)
        {
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                Vec3 c; float rad;
                if (mechRoom[k] != room || !Strikable(k, out c, out rad)) continue;
                float dx = c.X - from.X, dz = c.Z - from.Z, dy = c.Y - (fromY + Rules.SightHeight);
                float flat = (float)Math.Sqrt(dx * dx + dz * dz);
                if (flat > reach + rad || Math.Abs(dy) > Rules.BodyHeight) continue;
                if (flat > rad && (dx * dir.X + dz * dir.Z) / flat < Rules.MeleeArcCos) continue;   // 不在正面的扇形里（贴着它时不论朝向）
                Strike(k);
            }
        }

        /// <summary>一次爆炸（ARC-R65 的补充）：炸到的开关都挨一下。</summary>
        void MechBlast(int room, Vec2 at, float y, float radius)
        {
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                if (mechRoom[k] != room) continue;   // 别的房间里的开关、墙炸不到
                // 能炸开的墙（ARC-R101，用户 2026-12-12 12:46：“切换副武器是为了破坏某些墙壁……”）：爆炸的范围碰到这堵墙，它就开了
                if (parts[k].Kind == MechKind.Door && parts[k].Latch && parts[k].Inputs.Length == 0 && MechState[k] == 0)
                {
                    var wall = Terrain.DoorSolid(k);
                    float nx = Math.Max(wall.Min.X, Math.Min(at.X, wall.Max.X)) - at.X, nyy = Math.Max(wall.Min.Y, Math.Min(y, wall.Max.Y)) - y, nz = Math.Max(wall.Min.Z, Math.Min(at.Z, wall.Max.Z)) - at.Z;
                    if (nx * nx + nyy * nyy + nz * nz <= radius * radius) SetMech(k, true);
                    continue;
                }
                Vec3 c; float rad;
                if (!Strikable(k, out c, out rad)) continue;
                float dx = c.X - at.X, dy = c.Y - y, dz = c.Z - at.Z, reach = radius + rad;
                if (dx * dx + dy * dy + dz * dz <= reach * reach) Strike(k);
            }
        }

        /// <summary>一发弹道这一个 tick 走过的一小段（a 到 b）：经过哪个开关的范围，那个开关就挨一下。弹道不因此停下。</summary>
        void MechShot(int room, Vec2 a, float ay, Vec2 b, float by)
        {
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                Vec3 c; float rad;
                if (mechRoom[k] != room || !Strikable(k, out c, out rad)) continue;
                float sx = b.X - a.X, sy = by - ay, sz = b.Z - a.Z, len2 = sx * sx + sy * sy + sz * sz;
                float t = len2 > 1e-9f ? ((c.X - a.X) * sx + (c.Y - ay) * sy + (c.Z - a.Z) * sz) / len2 : 0f;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                float dx = a.X + sx * t - c.X, dy = ay + sy * t - c.Y, dz = a.Z + sz * t - c.Z;
                if (dx * dx + dy * dy + dz * dz <= rad * rad) Strike(k);
            }
        }
    }
}
