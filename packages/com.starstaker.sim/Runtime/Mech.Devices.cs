// 机关：倒计时板、传送、门等各种装置的每一步（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：StepCountdownPlate、StepShooter、StepTeleport、Stepped、OnPad、PlayersPresent、SomeoneOn、SomeoneInDoor、MechInput、SetMech……
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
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
    }
}
