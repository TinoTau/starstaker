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
        /// <summary>每件机关在它那个房间里的哪一处（它在关卡里写的位置换成房间的坐标）。球面房间里的机关按这一处量距离（ARC-R167）。</summary>
        Spot[] mechSpot = new Spot[0];

        /// <summary>
        /// 一处（room 号房间里的地面坐标 pos、高度 y）相对第 k 件机关的那一点：dx、dz 在地面内，dy 是高度差。
        /// 关卡坐标里的房间就是两者直接相减（与原来逐位相同）；球面房间按机关那一处的切平面量（ARC-R167）。
        /// </summary>
        void Rel(int k, Vec2 pos, float y, out float dx, out float dy, out float dz)
        {
            // 与范围类机关同一个坐标系（Terrain.ToView）：关卡坐标里就是相减；球面房间里横向按弧长（ARC-R169）
            var p = Terrain.Mech[k];
            var q = Terrain.ToView(k, pos, y);
            dx = q.X - p.Pos.X; dz = q.Z - p.Pos.Z; dy = q.Y - p.Pos.Y;
        }

        /// <summary>同 Rel，但量到关卡里任意一点 point（它在 room 号房间里）：掉在地上的钥匙卡用。</summary>
        void RelAt(Vec3 point, int room, Vec2 pos, float y, out float dx, out float dy, out float dz)
        {
            if (Terrain.LevelSpace(room)) { dx = pos.X - point.X; dz = pos.Z - point.Z; dy = y - point.Y; return; }
            var spot = Terrain.Rooms.ToRoom(point);
            Vec2 rel; float ry;
            Terrain.ShapeOf(room).ArcLocal(spot.Pos, spot.Y, pos, y, out rel, out ry);
            dx = rel.X; dz = rel.Z; dy = ry;
        }

        /// <summary>第 k 件机关的那一点相对出手者（room 号房间里的 from、高度 fromY）在哪：与 Rel 方向相反，按出手者脚下的坐标系量（开关挨打用）。</summary>
        void RelFrom(int k, int room, Vec2 from, float fromY, Vec3 levelPoint, out float dx, out float dy, out float dz)
        {
            if (Terrain.LevelSpace(room)) { dx = levelPoint.X - from.X; dz = levelPoint.Z - from.Z; dy = levelPoint.Y - fromY; return; }
            Vec2 rel; float ry;
            var spot = Terrain.Rooms.ToRoom(levelPoint);   // 那一点（开关在原处；箱子可能被推走了）
            Terrain.ShapeOf(room).ArcLocal(from, fromY, spot.Pos, spot.Y, out rel, out ry);
            dx = rel.X; dz = rel.Z; dy = ry;
        }

        void InitMech()
        {
            var parts = Terrain.Mech; int n = parts.Length;
            MechState = new byte[n]; mechHitTick = new int[n]; mechLostTick = new int[n]; mechRate = new int[n]; mechHoldUntil = new int[n]; beamLit = new bool[n]; mechPressed = new bool[n];
            foreach (var part in parts) if (part.Kind == MechKind.Emitter) hasBeams = true;
            KeyCarrier = new int[n]; KeyAt = new Vec3[n]; hazardBlockedPass = new int[n]; hazardBlockedFrom = new Vec3[n]; hazardHitTick = new int[n][]; trapTouch = new Dictionary<int, TrapTouch>[n];
            mechRoom = new int[n]; teleA = new Spot[n]; teleB = new Spot[n]; mechSpot = new Spot[n];
            for (int k = 0; k < n; k++)
            {
                mechHitTick[k] = int.MinValue / 2; KeyCarrier[k] = -1; KeyAt[k] = parts[k].Pos;
                mechRoom[k] = Terrain.Rooms.RoomOfPoint(parts[k].Pos); mechSpot[k] = Terrain.Rooms.ToRoom(parts[k].Pos);
                Terrain.BoxObj doorBox; int doorRoom;
                if (Terrain.DoorCurved(k, out doorRoom, out doorBox)) mechRoom[k] = doorRoom;   // 星球、壳房间里的门：算在它那块弯方块的房间里（门的方块体才是它）
                if (parts[k].Kind == MechKind.Teleport) { teleA[k] = Terrain.Rooms.ToRoom(parts[k].Pos); teleB[k] = Terrain.Rooms.ToRoom(parts[k].Track.B); }
                if (parts[k].Kind == MechKind.Platform) mechRate[k] = parts[k].Return ? -1 : 0;
                if (parts[k].Kind == MechKind.Shooter) { hazardHitTick[k] = new int[SlotEntity.Length]; for (int q = 0; q < SlotEntity.Length; q++) hazardHitTick[k][q] = int.MinValue / 2; }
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
                if (E[c].Alive) KeyAt[k] = Terrain.Rooms.ToLevel(new Spot(E[c].M.Room, E[c].M.Pos, E[c].M.Y + Rules.BodyHeight + 0.3f));   // 跟在头顶上（关卡里的那一点：球面房间里也画得对）；他倒下到重新出现之间留在原地不动
                for (int d = 0; d < Terrain.Mech.Length; d++)
                {
                    var door = Terrain.Mech[d];
                    if (door.Kind != MechKind.Door || Array.IndexOf(door.Inputs, k) < 0) continue;
                    Terrain.BoxObj curvedDoor; int doorRoom;
                    if (Terrain.DoorCurved(d, out doorRoom, out curvedDoor))
                    {
                        // 星球、壳房间里的门（ARC-R167）：在门那块弯方块的那片坐标里量“走到跟前”
                        for (int q = 0; q < SlotEntity.Length; q++)
                        {
                            int i = SlotEntity[q];
                            if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[d]) continue;
                            if (E[i].M.Y > curvedDoor.Top || E[i].M.Y + Rules.BodyHeight < curvedDoor.Bottom) continue;
                            float hy = Math.Max(curvedDoor.Bottom, Math.Min(curvedDoor.Top, E[i].M.Y));
                            if (Terrain.CurvedDistSq(mechRoom[d], in curvedDoor, E[i].M.Pos, hy) > Rules.Inner.KeyUseReach * Rules.Inner.KeyUseReach) continue;
                            KeyCarrier[k] = -1; KeyAt[k] = Terrain.CurvedCentre(mechRoom[d], in curvedDoor);
                            SetMechByte(k, KeyState.Used);
                            return;
                        }
                        continue;
                    }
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
                float dx, dy, dz;
                RelAt(KeyAt[k], mechRoom[k], E[i].M.Pos, E[i].M.Y + Rules.BodyHeight * 0.5f, out dx, out dy, out dz);   // 钥匙卡此刻在哪（原处，或者掉在地上的那一点）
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
                if (E[i].Alive && E[i].Deployed && Terrain.StandsOnMover(m, E[i].M.Room, E[i].M.Pos, E[i].M.Y, 0f)) n++;
            }
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
                if (parts[k].Kind == MechKind.Crate && parts[k].Mover != m)
                {
                    Vec2 cp; float cy; Terrain.FromView(k, Terrain.FreePos[parts[k].Mover], out cp, out cy);   // 箱子此刻在房间里的哪一处
                    if (Terrain.StandsOnMover(m, mechRoom[k], cp, cy, 0f)) n++;
                }
            return n;
        }

        /// <summary>有没有带近战武器的玩家在这件机关跟前（磁铁只吸带近战武器的人，ARC-R98）。</summary>
        bool MeleeNear(int k)
        {
            var p = Terrain.Mech[k]; int room = mechRoom[k];
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!Present(i, room) || Rules.Weapons[Rules.Units[E[i].Unit].Weapon].Class != DamageClass.Melee) continue;
                float dx, dy, dz;
                Rel(k, E[i].M.Pos, E[i].M.Y + Rules.BodyHeight * 0.5f, out dx, out dy, out dz);
                if (dx * dx + dy * dy + dz * dz <= p.Radius * p.Radius) return true;
            }
            return false;
        }

        /// <summary>障碍的方块（在它自己的坐标系里）碰不碰得到一个身体（位置 at 已换进那个坐标系，半径 r、身高 h）。</summary>
        static bool BlocksIn(Solid box, Vec3 at, float r, float h) { return box.BlocksBody(at.X, at.Z, r, at.Y, h); }

        /// <summary>陷阱碰着谁的记录：上一次碰着的 tick、上一次扣的 tick。</summary>
        struct TrapTouch { public int Touched, Hit; }
        Dictionary<int, TrapTouch>[] trapTouch = new Dictionary<int, TrapTouch>[0];

        /// <summary>
        /// 尖刺、横杆碰到谁（ARC-R181，用户 2026-12-13 09:24：“尖刺应该是碰到开始算周期，而不是没人碰的时候就有周期”）：
        /// 碰上的那一下就扣；一直碰着，每隔武器的冷却再扣一下；离开了再碰上，又从碰上的那一下算起。key 分开记：人、车是实体编号，场上的实体是 -1 - 它的编号，挡横杆的实体是 int.MinValue。
        /// 每个 tick 对每个可能碰着的都要问一次（没碰着就不记），这样才知道是不是“刚碰上”。
        /// </summary>
        bool TrapHits(int k, int key, bool touching, int cooldown)
        {
            if (!touching) return false;
            var d = trapTouch[k]; if (d == null) d = trapTouch[k] = new Dictionary<int, TrapTouch>();
            TrapTouch t; bool known = d.TryGetValue(key, out t);
            bool hit = !known || t.Touched != Tick - 1 || Tick - t.Hit >= cooldown;
            t.Touched = Tick; if (hit) t.Hit = Tick;
            d[key] = t;
            return hit;
        }

        void StepHazard(int k)
        {
            var p = Terrain.Mech[k];
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            if (!active) return;
            var w = Rules.Weapons[p.Weapon]; int cd = Math.Max(1, Ticks(w.CooldownSec));   // 扣多少、隔多久再扣：取自它的武器（ARC-R180）
            var box = Solid.Aligned(Terrain.HazardCentre(k, Tick), p.Half);   // 在障碍自己的坐标系里（关卡坐标里的房间就是关卡坐标；球面房间是它那一处的切平面，ARC-R167 之后）
            bool moving = (p.Track.B - p.Track.A).Len > 1e-4f && p.Track.PeriodTicks > 0, blocked = false;
            int pass = moving ? (int)(2L * Tick / p.Track.PeriodTicks) + 1 : 0;   // 从一头到另一头算一趟
            if (ObjectCount > 0)
            {
                // 陷阱会消灭能量站（ARC-R113，用户 2026-12-12 15:27：“有生命值，会被陷阱或者守卫消灭”）：碰着它的站挨打
                for (int o = ObjectCount - 1; o >= 0; o--)
                    if (Objects[o].Room == mechRoom[k] && Objects[o].Kind == SecondaryKind.Station && Rules.IsHostile(Rules.WildFaction, Objects[o].Faction)
                        && TrapHits(k, -1 - Objects[o].Id, BlocksIn(box, Terrain.ToView(k, Objects[o].Pos, Objects[o].Y), Rules.Growth.ObjectBodyRadius, Objects[o].Lift * 2f), cd)) HitObject(o, w.Damage);
            }
            // 停着的车也挨陷阱（ARC-R95“被陷阱或者敌人攻击后掉血最后被破坏”）
            if (Rules.Inner.Cars > 0)
            {
                for (int c = 0; c < Count; c++)
                    if (E[c].IsCar && E[c].Alive && E[c].M.Room == mechRoom[k]
                        && TrapHits(k, c, BlocksIn(box, Terrain.ToView(k, E[c].M.Pos, E[c].M.Y), Rules.Units[E[c].Unit].Radius + Rules.Inner.HazardReach, Rules.Inner.CarTopHeight), cd))
                        Damage(-1, -1, 0, c, w, w.Damage, 0, 0, -1);
            }
            if (ObjectCount > 0)
            {
                // 会动的横杆碰到屏障、物理掩体就算被挡（ARC-R114，用户 2026-12-12 15:27：“横杆碰到屏障就算被挡”）：碰着的这段时间它不伤人，伤害记在挡它的实体上
                if (moving)
                {
                    // 横杆的两条中线换回房间的坐标（关卡坐标里的房间不变）
                    Vec2 x0, x1, z0, z1; float x0y, x1y, z0y, z1y;
                    Terrain.FromView(k, new Vec3(box.Min.X, box.Min.Y, box.Centre.Z), out x0, out x0y); Terrain.FromView(k, new Vec3(box.Max.X, box.Max.Y, box.Centre.Z), out x1, out x1y);
                    Terrain.FromView(k, new Vec3(box.Centre.X, box.Min.Y, box.Min.Z), out z0, out z0y); Terrain.FromView(k, new Vec3(box.Centre.X, box.Max.Y, box.Max.Z), out z1, out z1y);
                    bool touching = Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, x0, x0y, x1, x1y) || Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, z0, z0y, z1, z1y);
                    if (touching && hazardBlockedPass[k] != pass) { hazardBlockedPass[k] = pass; hazardBlockedFrom[k] = box.Centre; }
                    if (TrapHits(k, int.MinValue, touching, cd) && !ObjectStops(mechRoom[k], Rules.WildFaction, -1, x0, x0y, x1, x1y, w.Damage)) ObjectStops(mechRoom[k], Rules.WildFaction, -1, z0, z0y, z1, z1y, w.Damage);
                }
            }
            blocked = moving && hazardBlockedPass[k] == pass;   // 这一趟上碰到过屏障或掩体
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k]) continue;
                if (!TrapHits(k, i, BlocksIn(box, Terrain.ToView(k, E[i].M.Pos, E[i].M.Y), Rules.Units[E[i].Unit].Radius + Rules.Inner.HazardReach, Rules.BodyHeight), cd)) continue;
                // 横杆这一趟碰到过屏障（ARC-R114）：屏障只保护在它后面的人（ARC-R117，用户 2026-12-12 15:43：“屏障只能保护屏障之后的人，而不是任何一边的人”）——
                // 从横杆刚碰到屏障时的位置到这个人之间，还隔着挡它的实体，这个人这一趟就不挨打；和横杆在同一边的人照样挨打
                Vec2 fromAt; float fromY;
                Terrain.FromView(k, hazardBlockedFrom[k], out fromAt, out fromY);
                if (blocked && Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, fromAt, fromY, E[i].M.Pos, E[i].M.Y + Rules.SightHeight)) continue;
                // 陷阱算攻击（ARC-R112）：从障碍的中心到人的这一击，被屏障或物理掩体挡下了就不扣护盾（伤害记在实体上）
                Vec2 cAt; float cY;
                Terrain.FromView(k, box.Centre, out cAt, out cY);
                if (ObjectCount > 0 && ObjectStops(mechRoom[k], Rules.WildFaction, -1, cAt, cY, E[i].M.Pos, E[i].M.Y + Rules.SightHeight, w.Damage)) continue;
                Damage(-1, -1, 0, i, w, w.Damage, 0, 0, -1);
            }
        }

    }
}
