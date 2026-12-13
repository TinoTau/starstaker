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
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != room || Rules.Weapons[Rules.Units[E[i].Unit].Weapon].Class != DamageClass.Melee) continue;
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

        /// <summary>
        /// 触发倒计时的压力板（ARC-R82、R83，用户 2026-12-12 11:01“触发倒计时的压力板”、倒计时走完“机关断开”）：
        /// 踩上去的那一下开始通 HoldSec 秒，时间到了就断；一直站在上面不会续，走下来再踩才重新开始。状态是剩下的时间分成 CountdownSteps 档（0 是断着）。
        /// </summary>
        void StepCountdownPlate(int k)
        {
            var p = Terrain.Mech[k];
            bool pressed = SomeoneOn(k);
            if (pressed && !mechPressed[k]) mechHoldUntil[k] = Tick + Ticks(p.HoldSec);
            mechPressed[k] = pressed;
            int left = mechHoldUntil[k] - Tick, total = Math.Max(1, Ticks(p.HoldSec));
            SetMechByte(k, left <= 0 ? (byte)0 : (byte)Math.Max(1, (left * InnerRules.CountdownSteps + total - 1) / total));
        }

        readonly List<Vec3> boltNow = new List<Vec3>(), boltPrev = new List<Vec3>();

        /// <summary>定期射击的装置（ARC-R82、R85“都扣护盾”）：弹丸这一个 tick 走过的那一小段碰到谁，谁扣武器的伤害；同一台装置一秒内对同一个人只算一次（与周期障碍同一个数）。弹丸不因为打中人停下（占位）。</summary>
        void StepShooter(int k)
        {
            var p = Terrain.Mech[k]; var w = Rules.Weapons[p.Weapon];   // 开的那件武器：攻击范围、伤害、几秒一发、弹速（ARC-R177）
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            if (!active) return;
            {
                // 开火的这个 tick：武器的攻击范围（沿地面量）里有没有玩家（ARC-R174、R175、R177）；没有就这一发不开火。
                // 箱庭里瞄离它最近的那个，只定水平方向（ARC-R138、R140）；横版沿装置自己的朝向
                int period = Math.Max(1, Ticks(w.CooldownSec));
                if (Tick % period == 0)
                {
                    float[] shots = Terrain.ShotsOf(k); int slot = Tick / period % Terrain.ShotSlots;
                    bool aims = Terrain.Aims(k);
                    shots[slot] = float.NaN;
                    float best = w.Range * w.Range;
                    for (int q = 0; q < SlotEntity.Length; q++)
                    {
                        int i = SlotEntity[q];
                        if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k]) continue;
                        float dx, dy0, dz; Rel(k, E[i].M.Pos, E[i].M.Y, out dx, out dy0, out dz);   // 在装置的坐标系里（球面上按弧，ARC-R169）
                        float d2 = dx * dx + dz * dz;
                        if (d2 <= best && d2 > 1e-4f) { best = d2; shots[slot] = aims ? (float)Math.Atan2(dz, dx) : 0f; }
                    }
                }
            }
            Bolts.At(Terrain, k, Tick, Rules, boltNow, boltPrev);
            for (int b = 0; b < boltNow.Count; b++)
            {
                // 陷阱算攻击（ARC-R112）：弹丸这一个 tick 走的这一段撞上了挡它的实体——伤害记在实体上（打空了它消失），这一发没了；
                // 之前已经被挡下的（从装置到它此刻的位置之间有实体挡着）不再出现
                if (ObjectCount > 0)
                {
                    // 弹丸的位置在装置的坐标系里：换回房间的坐标再和实体比（关卡坐标里的房间不变）
                    Vec2 from, was, at2; float fromY, wasY, atY;
                    Terrain.FromView(k, p.Pos, out from, out fromY); Terrain.FromView(k, boltPrev[b], out was, out wasY); Terrain.FromView(k, boltNow[b], out at2, out atY);
                    if (Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, from, fromY, at2, atY))
                    {
                        if (!Field.StopsAttack(Rules, mechRoom[k], Rules.WildFaction, from, fromY, was, wasY)) ObjectStops(mechRoom[k], Rules.WildFaction, -1, from, fromY, at2, atY, w.Damage);   // 刚撞上的这一个 tick：记一次伤害（屏障、能量站挨这一下）
                        continue;
                    }
                }
                Vec3 mid = (boltNow[b] + boltPrev[b]) * 0.5f;
                // 停着的车：弹丸打到它身上（同一辆车一个间隔里只算一次）
                if (Rules.Inner.Cars > 0)
                    for (int c = 0; c < Count; c++)
                    {
                        if (!E[c].IsCar || !E[c].Alive || E[c].M.Room != mechRoom[k] || Tick - E[c].TrapHitTick < Ticks(w.CooldownSec)) continue;
                        var cq = Terrain.ToView(k, E[c].M.Pos, E[c].M.Y);   // 车在装置坐标系里的位置
                        float cr = Rules.Units[E[c].Unit].Radius + Rules.ProjectileHitPad, cdx = boltNow[b].X - cq.X, cdz = boltNow[b].Z - cq.Z;
                        if (cdx * cdx + cdz * cdz > cr * cr || boltNow[b].Y < cq.Y - Rules.ProjectileHitPad || boltNow[b].Y > cq.Y + Rules.Inner.CarTopHeight + Rules.ProjectileHitPad) continue;
                        E[c].TrapHitTick = Tick;
                        Damage(-1, -1, 0, c, w, w.Damage, 0, 0, -1);
                    }
                for (int q = 0; q < SlotEntity.Length; q++)
                {
                    int i = SlotEntity[q];
                    if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != mechRoom[k] || Tick - hazardHitTick[k][q] < Ticks(w.CooldownSec)) continue;   // 同一台装置一发之内对同一个人只算一次
                    float reach = Rules.Units[E[i].Unit].Radius + Rules.ProjectileHitPad;
                    bool hit = false;
                    var eq = Terrain.ToView(k, E[i].M.Pos, E[i].M.Y);   // 人在装置坐标系里的位置
                    foreach (var at in new[] { boltNow[b], mid, boltPrev[b] })
                    {
                        float dx = at.X - eq.X, dz = at.Z - eq.Z;
                        if (dx * dx + dz * dz <= reach * reach && at.Y >= eq.Y - Rules.ProjectileHitPad && at.Y <= eq.Y + Rules.BodyHeight + Rules.ProjectileHitPad) { hit = true; break; }
                    }
                    if (!hit) continue;
                    hazardHitTick[k][q] = Tick;
                    Damage(-1, -1, 0, i, w, w.Damage, 0, 0, -1);
                }
            }
        }

        /// <summary>
        /// 传送装置（ARC-R82）：踩上一头的人出现在另一头，速度清零。只传送玩家，不传送箱子（占位）。
        /// 踩上去的那一下才送（与尖刺“碰到才开始算”同一个道理，ARC-R181、R183）：站在落点上不会被送回去，要走下来再踩上去才回。
        /// 原来是“送过之后 1.5 秒内不再送”，站着不动过了 1.5 秒就被送回去（2026-12-13 在多星球测试关里看到）。
        /// 两头的房间可以不同（多星球之间穿梭，ARC-R129、R185）：和跨房间的联动一样，同一份关卡、同一份模拟，房间跟着位置一起换。
        /// </summary>
        void StepTeleport(int k)
        {
            var p = Terrain.Mech[k];
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed) continue;
                bool onA = OnPad(i, teleA[k], p.Radius), onB = OnPad(i, teleB[k], p.Radius);
                bool freshA = Stepped(k, 2 * i, onA), freshB = Stepped(k, 2 * i + 1, onB);   // 关着的时候也记着谁站在上面：通了之后站着的人不算“刚踩上”
                if (!active) continue;
                Spot to; int arrive;
                if (freshA) { to = teleB[k]; arrive = 2 * i + 1; }
                else if (p.Return && freshB) { to = teleA[k]; arrive = 2 * i; }
                else continue;
                // 换到另一头所在的房间（ARC-R157）：房间与位置一起换，这是单位换房间的唯一一处
                E[i].M.Room = (byte)to.Room; E[i].M.Pos = to.Pos; E[i].M.Y = to.Y; E[i].M.PeakY = to.Y; E[i].M.Vel = new Vec2(0, 0); E[i].M.VelY = 0f;
                E[i].M.Warps = (byte)((E[i].M.Warps + 1) & MotorState.WarpMask);   // 客户端预测不做传送：靠这个认出是服务器送走的（不算预测错了）
                Stepped(k, arrive, true);   // 落在另一头上：算已经站着，不是刚踩上
                Emit(MatchEventType.MechChanged, k, MechState[k], to.Pos);
            }
        }

        /// <summary>传送装置的一头：这个人这一 tick 是不是刚踩上（上一 tick 不在上面）。记录与陷阱碰着谁同一份（TrapTouch.Touched）。</summary>
        bool Stepped(int k, int key, bool on)
        {
            if (!on) return false;
            var d = trapTouch[k]; if (d == null) d = trapTouch[k] = new Dictionary<int, TrapTouch>();
            TrapTouch t; bool known = d.TryGetValue(key, out t);
            bool fresh = !known || t.Touched != Tick - 1;
            t.Touched = Tick; d[key] = t;
            return fresh;
        }

        /// <summary>实体 i 是不是踩在传送装置的这一头上：在这一头的房间里，按那个房间的形状量（地面内离它不超过 radius，脚底贴着它）。</summary>
        bool OnPad(int i, Spot pad, float radius)
        {
            if (E[i].M.Room != pad.Room) return false;
            Vec2 rel; float relY;
            Terrain.ShapeOf(pad.Room).ArcLocal(pad.Pos, pad.Y, E[i].M.Pos, E[i].M.Y, out rel, out relY);   // 传送垫是机关：按地面坐标量（ARC-R170）
            return rel.LenSq <= radius * radius && Math.Abs(relY) <= Rules.Inner.PlateReach;
        }

        /// <summary>这一局里在场的玩家人数（倒下等着复活的也算在场）。</summary>
        int PlayersPresent()
        {
            int n = 0;
            for (int q = 0; q < SlotEntity.Length; q++) if (E[SlotEntity[q]].Deployed) n++;
            return n;
        }

        /// <summary>有没有一个活着、在场的单位踩在这块压力板上：水平离板心不超过它的半径，脚底贴着板面。</summary>
        bool SomeoneOn(int k)
        {
            var p = Terrain.Mech[k]; int room = mechRoom[k];
            int players = 0;
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != room || E[i].Kind == EntityKind.Structure) continue;
                float dx, dy, dz;
                Rel(k, E[i].M.Pos, E[i].M.Y, out dx, out dy, out dz);
                if (dx * dx + dz * dz > p.Radius * p.Radius || Math.Abs(dy) > Rules.Inner.PlateReach) continue;
                if (p.People <= 0) return true;
                if (E[i].Kind == EntityKind.Player) players++;
            }
            // 要几个人同时踩的板（ARC-R86“多人同时触发”）：只数玩家，箱子不算；
            // 要的人数不超过这一局里的玩家人数（ARC-R199、R195：一个人也能过——一个人时踩上去就开）
            if (p.People > 0) return players >= Math.Min(p.People, PlayersPresent());
            // 箱子压在上面也算（ARC-R73）
            var parts = Terrain.Mech;
            for (int m = 0; m < parts.Length; m++)
            {
                if (parts[m].Kind != MechKind.Crate || CrateLost(m) || mechRoom[m] != room) continue;
                Vec3 c;   // 箱子的底面中心换进这块板的坐标系（关卡坐标里的房间不变）
                if (!Terrain.LevelToView(k, Terrain.ViewToLevel(m, Terrain.FreePos[parts[m].Mover]), out c)) continue;
                float dx = c.X - p.Pos.X, dz = c.Z - p.Pos.Z;
                if (dx * dx + dz * dz <= p.Radius * p.Radius && Math.Abs(c.Y - p.Pos.Y) <= Rules.Inner.PlateReach) return true;
            }
            return false;
        }

        bool SomeoneInDoor(int k)
        {
            Terrain.BoxObj curvedDoor; int doorRoom;
            if (Terrain.DoorCurved(k, out doorRoom, out curvedDoor))
            {
                for (int i = 0; i < Count; i++)
                    if (E[i].Alive && E[i].Deployed && E[i].M.Room == mechRoom[k] && E[i].Kind != EntityKind.Structure
                        && Terrain.CurvedBody(mechRoom[k], in curvedDoor, E[i].M.Pos, E[i].M.Y, Rules.Units[E[i].Unit].Radius, Rules.BodyHeight)) return true;
                return false;
            }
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
            if (!Terrain.ViewCurved(k) && Terrain.FreePos[m].Y < Terrain.Course.FailBelowY) { mechLostTick[k] = Tick; SetMechByte(k, CrateState.Lost); }   // 球面上掉不下去
        }

        /// <summary>感应器的范围里有没有它认的人（身体的中心离球心不超过半径）。</summary>
        bool SomeoneNear(int k)
        {
            var p = Terrain.Mech[k]; int room = mechRoom[k];
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].M.Room != room || E[i].Kind == EntityKind.Structure) continue;
                bool player = E[i].Kind == EntityKind.Player;
                if (p.Who == SensorWho.Players && !player) continue;
                if (p.Who == SensorWho.Hostiles && (player || !Rules.IsHostile(0, E[i].Faction))) continue;   // 内部关卡里玩家是第 0 方
                float dx, dy, dz;
                Rel(k, E[i].M.Pos, E[i].M.Y + Rules.BodyHeight * 0.5f, out dx, out dy, out dz);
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
                        else SetMech(k, SomeoneOn(k) || (p.Latch && MechState[k] != 0));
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
                    case MechKind.Sensor: SetMech(k, SomeoneNear(k)); break;
                    case MechKind.MagnetSwitch:   // 磁性开关（ARC-R100“磁性开关吸上去就通”）：带近战武器的人在它跟前就通；人走开之后再保持一会儿（ARC-R127）
                        if (MeleeNear(k)) mechHoldUntil[k] = Tick + Ticks(Rules.Inner.MagnetSwitchHoldSec);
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
            centre = Terrain.ViewToLevel(k, new Vec3(at.X, at.Y + p.Half.Y, at.Z));   // 关卡里的一点（球面上的箱子换回来）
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
                float dx, dy, dz;
                RelFrom(k, room, from, fromY + Rules.SightHeight, c, out dx, out dy, out dz);   // 球面房间里按出手者脚下的坐标系量（ARC-R167；那里只有开关挨得了打）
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
                    Terrain.BoxObj curvedWall; int wallRoom;
                    if (Terrain.DoorCurved(k, out wallRoom, out curvedWall)) { if (Terrain.CurvedDistSq(room, in curvedWall, at, y) <= radius * radius) SetMech(k, true); continue; }   // 星球、壳房间里的墙（ARC-R167）
                    var wall = Terrain.DoorSolid(k);
                    float nx = Math.Max(wall.Min.X, Math.Min(at.X, wall.Max.X)) - at.X, nyy = Math.Max(wall.Min.Y, Math.Min(y, wall.Max.Y)) - y, nz = Math.Max(wall.Min.Z, Math.Min(at.Z, wall.Max.Z)) - at.Z;
                    if (nx * nx + nyy * nyy + nz * nz <= radius * radius) SetMech(k, true);
                    continue;
                }
                Vec3 c; float rad;
                if (!Strikable(k, out c, out rad)) continue;
                float dx, dy, dz, reach = radius + rad;
                RelFrom(k, room, at, y, c, out dx, out dy, out dz);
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
                // 球面房间：这一小段与开关都换到真实空间里量（ARC-R167）；关卡坐标里就是原来的坐标
                float ax = a.X, ayy = ay, az = a.Z, bx = b.X, byy = by, bz = b.Z, cx = c.X, cy = c.Y, cz = c.Z;
                if (!Terrain.LevelSpace(room))
                {
                    var shape = Terrain.ShapeOf(room);
                    V3 wa = shape.World(a, ay), wb = shape.World(b, by), wc; { var cs = Terrain.Rooms.ToRoom(c); wc = shape.World(cs.Pos, cs.Y); }
                    ax = wa.X; ayy = wa.Y; az = wa.Z; bx = wb.X; byy = wb.Y; bz = wb.Z; cx = wc.X; cy = wc.Y; cz = wc.Z;
                }
                float sx = bx - ax, sy = byy - ayy, sz = bz - az, len2 = sx * sx + sy * sy + sz * sz;
                float t = len2 > 1e-9f ? ((cx - ax) * sx + (cy - ayy) * sy + (cz - az) * sz) / len2 : 0f;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                float dx = ax + sx * t - cx, dy = ayy + sy * t - cy, dz = az + sz * t - cz;
                if (dx * dx + dy * dy + dz * dz <= rad * rad) Strike(k);
            }
        }
    }
}
