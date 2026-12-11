// 机关在模拟里的那一半（统一架构 A4 第二步；IW-020、IW-037、IWA-05、IWA-06；ARC-R65、R66）。
// 每件机关一个字节的状态：触发器是“通 / 断”，门是“开 / 关”，平台是“走 / 停”。每个 tick 先算触发器，再算被控制的东西。
// 状态进快照；门开没开、平台走到哪由 Terrain 记着，客户端的预测用的是同一份（IWA-06）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>每件机关的状态：0 或 1（没有机关时为空）。</summary>
        public byte[] MechState = new byte[0];
        int[] mechHitTick = new int[0];
        int[] mechRate = new int[0];        // 受控的平台此刻的速率（1 往前、0 停、-1 往回）
        int[] mechHoldUntil = new int[0];   // 延时的定时器通到哪个 tick
        /// <summary>钥匙：谁带着（实体编号，没人带是 -1）、此刻在哪、什么时候掉在地上的。</summary>
        public int[] KeyCarrier = new int[0]; public Vec3[] KeyAt = new Vec3[0];
        int[] keyDropTick = new int[0]; float[] keyFeetY = new float[0]; bool[] keyLost = new bool[0];
        int[][] hazardHitTick = new int[0][]; // 周期障碍：每个席位上一次被它碰到的 tick

        void InitMech()
        {
            var parts = Terrain.Mech; int n = parts.Length;
            MechState = new byte[n]; mechHitTick = new int[n]; mechRate = new int[n]; mechHoldUntil = new int[n];
            KeyCarrier = new int[n]; KeyAt = new Vec3[n]; keyDropTick = new int[n]; keyFeetY = new float[n]; keyLost = new bool[n]; hazardHitTick = new int[n][];
            for (int k = 0; k < n; k++)
            {
                mechHitTick[k] = int.MinValue / 2; KeyCarrier[k] = -1; KeyAt[k] = parts[k].Pos;
                if (parts[k].Kind == MechKind.Platform) mechRate[k] = parts[k].Return ? -1 : 0;
                if (parts[k].Kind == MechKind.Hazard) { hazardHitTick[k] = new int[SlotEntity.Length]; for (int q = 0; q < SlotEntity.Length; q++) hazardHitTick[k][q] = int.MinValue / 2; }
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
        /// 钥匙（ARC-R68）：在原处或掉在地上时，碰到它的玩家把它带走；带着的人被打倒或掉下去，钥匙掉在他倒下的地方，
        /// KeyReturnSec 之内没人再捡就回到原处；带着它走到读它的门跟前，门开，钥匙用掉。
        /// </summary>
        void StepKey(int k)
        {
            var p = Terrain.Mech[k]; byte st = MechState[k];
            if (st == KeyState.Used) return;
            if (st == KeyState.Carried)
            {
                int c = KeyCarrier[k];
                if (!E[c].Alive || !E[c].Deployed)
                {
                    // 掉在他倒下的地方：用的是他还活着的最后一刻脚底的高度（倒下之后身体的高度会被改掉）；离地的高度与它在原处时一样
                    KeyCarrier[k] = -1; keyDropTick[k] = Tick; KeyAt[k] = new Vec3(E[c].M.Pos.X, keyFeetY[k] + p.Pos.Y - Terrain.StandHeight(p.Pos.X, p.Pos.Z), E[c].M.Pos.Z);
                    keyLost[k] = !KeyReachable(KeyAt[k]);
                    SetMechByte(k, KeyState.Dropped);
                    return;
                }
                KeyAt[k] = new Vec3(E[c].M.Pos.X, E[c].M.Y + Rules.BodyHeight + 0.3f, E[c].M.Pos.Z);   // 跟在头顶上
                keyFeetY[k] = E[c].M.Y;
                for (int d = 0; d < Terrain.Mech.Length; d++)
                {
                    var door = Terrain.Mech[d];
                    if (door.Kind != MechKind.Door || Array.IndexOf(door.Inputs, k) < 0) continue;
                    var box = Terrain.DoorSolid(d);
                    float x = E[c].M.Pos.X, dx = x < box.Min.X ? box.Min.X - x : x > box.Max.X ? x - box.Max.X : 0f;
                    float z = E[c].M.Pos.Z, dz = z < box.Min.Z ? box.Min.Z - z : z > box.Max.Z ? z - box.Max.Z : 0f;
                    if (dx * dx + dz * dz > Rules.Inner.KeyUseReach * Rules.Inner.KeyUseReach || E[c].M.Y > box.Max.Y || E[c].M.Y + Rules.BodyHeight < box.Min.Y) continue;
                    KeyCarrier[k] = -1; KeyAt[k] = new Vec3((box.Min.X + box.Max.X) * 0.5f, (box.Min.Y + box.Max.Y) * 0.5f, (box.Min.Z + box.Max.Z) * 0.5f);
                    SetMechByte(k, KeyState.Used);
                    return;
                }
                return;
            }
            // 掉在地上的钥匙没人捡就回到原处（ARC-R68：20 秒）；掉到够不着的地方的更快（ARC-R70：5 秒）
            if (st == KeyState.Dropped && Tick - keyDropTick[k] >= Ticks(keyLost[k] ? Rules.Inner.KeyLostReturnSec : Rules.Inner.KeyReturnSec)) { KeyAt[k] = p.Pos; SetMechByte(k, KeyState.Home); }
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed) continue;
                float dx = E[i].M.Pos.X - KeyAt[k].X, dz = E[i].M.Pos.Z - KeyAt[k].Z, dy = E[i].M.Y + Rules.BodyHeight * 0.5f - KeyAt[k].Y;
                if (dx * dx + dz * dz > p.Radius * p.Radius || Math.Abs(dy) > Rules.BodyHeight) continue;
                KeyCarrier[k] = i; keyFeetY[k] = E[i].M.Y; SetMechByte(k, KeyState.Carried);
                return;
            }
        }

        /// <summary>
        /// 掉在这里的钥匙还够不够得着（ARC-R70，用户 2026-12-12 08:58：“钥匙归位本来就是为了避免玩家无法再次取得钥匙，如果掉到够不着的地方能够立即被识别出来，就设定5秒归位”）。
        /// 够得着：它的正下方有一块静止的方块体顶面可以站，那个顶面在失败线以上，而且站在上面的人够得到它（不比顶面高出“身高 + 跳跃高度”）。
        /// 掉进缺口底下、掉在会动的板上（板会开走）都算够不着。
        /// </summary>
        bool KeyReachable(Vec3 at)
        {
            float ground;
            if (Terrain.Solids == null || !Terrain.Solids.GroundBelow(at.X, at.Z, at.Y + 0.1f, out ground)) return false;
            return ground >= Terrain.Course.FailBelowY && at.Y - ground <= Rules.BodyHeight + Rules.JumpHeight;
        }

        /// <summary>周期障碍（ARC-R69）：此刻碰到它的玩家扣一次护盾（走同一条伤害管线；扣光了就是被打倒，算一次失败）。不挡路。</summary>
        void StepHazard(int k)
        {
            var p = Terrain.Mech[k];
            bool active = p.Inputs.Length == 0 || MechInput(p);
            SetMech(k, active);
            if (!active) return;
            var box = Solid.Aligned(p.Track.At(Tick).Pos, p.Half);
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Alive || !E[i].Deployed || Tick - hazardHitTick[k][q] < Ticks(Rules.Inner.HazardRearmSec)) continue;
                if (!box.BlocksBody(E[i].M.Pos.X, E[i].M.Pos.Z, Rules.Units[E[i].Unit].Radius + Rules.Inner.HazardReach, E[i].M.Y, Rules.BodyHeight)) continue;
                hazardHitTick[k][q] = Tick;
                Damage(-1, -1, 0, i, Rules.Weapons[MatchRuleSet.WeaponEnvironment], p.Damage, 0, 0, -1);
            }
        }

        /// <summary>有没有一个活着、在场的单位踩在这块压力板上：水平离板心不超过它的半径，脚底贴着板面。</summary>
        bool SomeoneOn(MechPart p)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure) continue;
                float dx = E[i].M.Pos.X - p.Pos.X, dz = E[i].M.Pos.Z - p.Pos.Z;
                if (dx * dx + dz * dz <= p.Radius * p.Radius && Math.Abs(E[i].M.Y - p.Pos.Y) <= Rules.Inner.PlateReach) return true;
            }
            return false;
        }

        bool SomeoneInDoor(int k)
        {
            var door = Terrain.DoorSolid(k);
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure) continue;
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

        /// <summary>感应器的范围里有没有它认的人（身体的中心离球心不超过半径）。</summary>
        bool SomeoneNear(MechPart p)
        {
            for (int i = 0; i < Count; i++)
            {
                if (!E[i].Alive || !E[i].Deployed || E[i].Kind == EntityKind.Structure) continue;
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
            int doors = Terrain.DoorsOpen;
            for (int k = 0; k < parts.Length; k++)
            {
                var p = parts[k];
                switch (p.Kind)
                {
                    case MechKind.Plate: SetMech(k, SomeoneOn(p) || (p.Latch && MechState[k] != 0)); break;
                    case MechKind.Switch: break;                       // 状态由 StrikeSwitch 改
                    case MechKind.Key: StepKey(k); break;
                    case MechKind.Sensor: SetMech(k, SomeoneNear(p)); break;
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
                        bool open = MechInput(p) || (MechState[k] != 0 && SomeoneInDoor(k));
                        SetMech(k, open);
                        if (open) doors |= 1 << k; else doors &= ~(1 << k);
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
        }

        /// <summary>开关挨了一下：切换一次。同一下攻击（一次挥砍扫过、一发子弹连着几个 tick 都在它旁边）只算一次。</summary>
        void StrikeSwitch(int k)
        {
            if (Tick - mechHitTick[k] < Ticks(Rules.Inner.SwitchRearmSec)) return;
            mechHitTick[k] = Tick;
            SetMech(k, MechState[k] == 0);
        }

        /// <summary>一次近战出手（ARC-R65）：正面、够得着的开关都挨一下。from、fromY 是出手者的位置与脚底高度。</summary>
        void MechMelee(Vec2 from, float fromY, Vec2 dir, float reach)
        {
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                if (parts[k].Kind != MechKind.Switch) continue;
                var p = parts[k];
                float dx = p.Pos.X - from.X, dz = p.Pos.Z - from.Z, dy = p.Pos.Y - (fromY + Rules.SightHeight);
                float flat = (float)Math.Sqrt(dx * dx + dz * dz);
                if (flat > reach + p.Radius || Math.Abs(dy) > Rules.BodyHeight) continue;
                if (flat > p.Radius && (dx * dir.X + dz * dir.Z) / flat < Rules.MeleeArcCos) continue;   // 不在正面的扇形里（贴着它时不论朝向）
                StrikeSwitch(k);
            }
        }

        /// <summary>一次爆炸（ARC-R65 的补充）：炸到的开关都挨一下。</summary>
        void MechBlast(Vec2 at, float y, float radius)
        {
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                if (parts[k].Kind != MechKind.Switch) continue;
                float dx = parts[k].Pos.X - at.X, dy = parts[k].Pos.Y - y, dz = parts[k].Pos.Z - at.Z, reach = radius + parts[k].Radius;
                if (dx * dx + dy * dy + dz * dz <= reach * reach) StrikeSwitch(k);
            }
        }

        /// <summary>一发弹道这一个 tick 走过的一小段（a 到 b）：经过哪个开关的范围，那个开关就挨一下。弹道不因此停下。</summary>
        void MechShot(Vec2 a, float ay, Vec2 b, float by)
        {
            var parts = Terrain.Mech;
            for (int k = 0; k < parts.Length; k++)
            {
                if (parts[k].Kind != MechKind.Switch) continue;
                var p = parts[k];
                float sx = b.X - a.X, sy = by - ay, sz = b.Z - a.Z, len2 = sx * sx + sy * sy + sz * sz;
                float t = len2 > 1e-9f ? ((p.Pos.X - a.X) * sx + (p.Pos.Y - ay) * sy + (p.Pos.Z - a.Z) * sz) / len2 : 0f;
                t = t < 0f ? 0f : t > 1f ? 1f : t;
                float dx = a.X + sx * t - p.Pos.X, dy = ay + sy * t - p.Pos.Y, dz = a.Z + sz * t - p.Pos.Z;
                if (dx * dx + dy * dy + dz * dz <= p.Radius * p.Radius) StrikeSwitch(k);
            }
        }
    }
}
