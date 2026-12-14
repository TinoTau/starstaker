// 机关：感应器、尖刺、射击装置（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：SomeoneNear、StepMech、Strike、Strikable、CrateLost、MechMelee、MechBlast、MechShot
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>感应器的范围里有没有它认的人（身体的中心离球心不超过半径）。</summary>
        bool SomeoneNear(int k)
        {
            var p = Terrain.Mech[k]; int room = mechRoom[k];
            for (int i = 0; i < Count; i++)
            {
                if (!Present(i, room) || E[i].Kind == EntityKind.Structure) continue;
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
