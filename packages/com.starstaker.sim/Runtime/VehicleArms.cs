// 载具的攻击组件（V2b；ARC-R264 至 R269、R271）：火炮、激光炮、锯齿、铁笼；风扇（V2c，ARC-R267）也在这里（开着车一直吹）。火箭跳、火箭冲刺在 PlayerMotor 里（ARC-R266、R281 至 R283），落地砸人在这里（RocketStomp）。
//
// 依据（用户原话见设计文档 V0.27.4 第九十五、九十六节）：
//   R264“增加火炮，激光炮，锯齿，铁笼等攻击组件，能够自动瞄准，能够轮流发射即可，伤害不用很高，让用户体验到边开边打就可以了”；
//   R268“铁笼抓能源动物时需要一个前摇，有判定范围，套住了才算抓住”；
//   R269“开火时所有组件各自瞄准轮流开火，锯齿可以随着运动机构摆动，碰到就伤害”；
//   R271“弹药需要装弹或者冷却时间”。
//
// 做法：
//   攻击组件就是蓝图里的零件，摆在车上哪里就从哪里出手；变形的过程中按机构走到几成摆（与画面同一个 VehicleRig.Pose），所以锯齿跟着机构摆。
//   按住攻击键：火炮、激光炮、铁笼各自找自己射程里的目标，轮流开火（每隔 VehicleRules.ArmTurnSec 轮到下一件；冷却没好、没有目标的让给下一件）。
//   锯齿不用按键，一直转着，碰到敌人就扣。
//   打的目标走的是原有的索敌（NearestHostile：看得见的、敌对的单位）和原有的伤害管线、弹道。
//   耗电（R271 后半句、ARC-R274）：整辆车开着时按零件耗堡垒的电（Simulation.StepFortPower），断了电攻击组件都停。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // 按“座位”记（ArmSeat：玩家是席位，自己开的车是席位数 + 实体编号）：每件零件什么时候冷却好、下一次什么时候轮到、上一次轮到的是哪一件；扔出去还没落地的铁笼
        int[][] armReady = new int[0][];
        int[] armTurnTick = new int[0], armTurn = new int[0];
        int[] cageLandTick = new int[0], cagePart = new int[0], cageAnimal = new int[0]; Vec2[] cageAt = new Vec2[0];

        void InitArms(int slots)
        {
            slots += Count;   // 自己开的车（CarBots.cs）每个实体一个座位
            armReady = new int[slots][]; armTurnTick = new int[slots]; armTurn = new int[slots];
            cageLandTick = new int[slots]; cagePart = new int[slots]; cageAnimal = new int[slots]; cageAt = new Vec2[slots];
            for (int q = 0; q < slots; q++) { armReady[q] = new int[0]; cageLandTick[q] = -1; }
        }

        /// <summary>i 的攻击组件记在哪个座位：开车的玩家是他的席位；自己开的车（没人开的装了核心的车）是席位数 + 实体编号。</summary>
        int ArmSeat(int i) { return SlotOf[i] >= 0 ? SlotOf[i] : SlotEntity.Length + i; }

        /// <summary>坐进车里：每件攻击组件都是好的（冷却清零），从第一件开始轮。</summary>
        void ResetArms(int q, int unit)
        {
            var bp = Rules.Units[unit].Posed;
            armReady[q] = new int[bp != null ? bp.Parts.Length : 0];
            armTurn[q] = -1; armTurnTick[q] = Tick; cageLandTick[q] = -1;
        }

        /// <summary>离开车：扔出去还没落地的铁笼不算。</summary>
        void DropArms(int q) { cageLandTick[q] = -1; }

        static bool Fires(VehicleKind k) { return k == VehicleKind.Cannon || k == VehicleKind.Laser || k == VehicleKind.Cage; }

        /// <summary>开着车的玩家 i 的车此刻零件摆在哪：不在变形时就是这一种形态的样子；变形当中按机构走到几成（与客户端画面同一个 VehicleRig.Pose）。</summary>
        Blueprint ArmPose(int i)
        {
            var def = Rules.Units[E[i].Unit];
            if (def.Rig == null) return def.Posed;
            float swing = def.Rig.HasSwing && !E[i].M.NoPower ? VehicleRig.SwingAt(Tick, Rules.TickHz, Rules.Vehicles.SwingPeriodSec) : 0f;   // 来回摆（ARC-R260），断了电不摆
            // 在摆、在变形的车每个 tick 都要摆一次：每个席位留一份工作区反复用（这一步里用完，不留到下一步）
            int q = ArmSeat(i);
            if (armPose.Length != armReady.Length) armPose = new VehicleRig.PoseBuffer[armReady.Length];
            if (armPose[q] == null) armPose[q] = new VehicleRig.PoseBuffer();
            if (E[i].FormTo == 0) return swing == 0f ? def.Posed : def.Rig.Pose(def.Form, swing, armPose[q]);
            int total = Math.Max(1, Ticks(def.TransformSec));
            float done = 1f - Math.Max(0, E[i].FormDoneTick - Tick) / (float)total;
            return def.Rig.Pose(def.Form == 0 ? done : 1f - done, swing, armPose[q]);
        }
        VehicleRig.PoseBuffer[] armPose = new VehicleRig.PoseBuffer[0];

        /// <summary>
        /// 零件 p 此刻在场上的位置：零件的位置相对车底中心（+x 朝车头），跟着车头转（与客户端 ArenaView.DrawVehicle 同一个换算）。
        /// 壳体、球面的房间里坐标不能直接加减：就从车的中心出手。
        /// </summary>
        void ArmAt(int i, BlueprintPart p, out Vec2 pos, out float y)
        {
            Vec3 at = TurnedPart(i, p.Pos);   // 翻倒的车：零件跟着车一起转了，炮口跟着走（STN-R96.3“翻倒的车照样能开火”）
            y = E[i].M.Y + at.Y;
            if (Terrain.ShapeOf(E[i].M.Room).Shell) { pos = E[i].M.Pos; return; }
            pos = E[i].M.Pos + new Vec2(at.X, at.Z).Turned(E[i].M.Facing);
        }

        /// <summary>车身坐标里的一点，按这辆车此刻的倒向转到车头坐标里（正着的原样；翻倒的转过去、再抬到贴地那一面上）。方向用 TurnedDir。</summary>
        Vec3 TurnedPart(int i, Vec3 v)
        {
            var lay = PlayerMotor.LayNow(Rules.Units[E[i].Unit], E[i].M);
            if (lay == null || E[i].M.Lay == Lay.Upright) return v;
            Vec3 t = VehicleLays.Turn(E[i].M.Lay, v);
            return new Vec3(t.X, t.Y + lay.Lift, t.Z);
        }
        Vec3 TurnedDir(int i, Vec3 v) { return Rules.Units[E[i].Unit].Lays != null ? VehicleLays.Turn(E[i].M.Lay, v) : v; }

        /// <summary>开着的车 i（座位 q，ArmSeat）这一步的攻击组件：锯齿碰到就扣；铁笼落地；扣着扳机（trigger：玩家按着攻击键，自己开的车一直扣着）时轮到的那一件开火。</summary>
        void StepArms(int i, int q, bool trigger)
        {
            if (MatchOver) trigger = false;   // 分出胜负以后不扣扳机了：结算画面后面不该看着还在打（人开的、自己开的车都是；和机器人同一条，Simulation.Units.cs）
            var def = Rules.Units[E[i].Unit];
            if (def.Posed == null || armReady[q].Length == 0) return;
            if (cageLandTick[q] >= 0 && Tick >= cageLandTick[q]) LandCage(i, q);   // 已经扔出去的铁笼照样落下
            if (E[i].M.NoPower) return;   // 断了电（ARC-R274）：锯齿不转，攻击组件不开火
            var bp = ArmPose(i);
            var vr = Rules.Vehicles;
            StepFans(i, bp);   // 风扇一直吹（ARC-R267）
            // 锯齿：一直转着，碰到的敌人每隔冷却扣一次（ARC-R269“碰到就伤害”）
            var saw = Rules.Weapons[MatchRuleSet.WeaponVehicleSaw];
            float sawHit = saw.Damage * (def.Form == 1 ? vr.SawTransformedMul : 1f) * vr.SawSizeMul[(int)def.VehicleSize];   // 变形以后大幅强化、越大越狠（ARC-R285）
            if (Tick % Math.Max(1, Ticks(saw.CooldownSec)) == 0)
                for (int k = 0; k < bp.Parts.Length; k++)
                {
                    var p = bp.Parts[k];
                    if (p.Vehicle != VehicleKind.Saw) continue;
                    Vec2 at; float ay; ArmAt(i, p, out at, out ay);
                    SawAt(i, E[i].M.Room, at, ay, p, sawHit);
                }
            // 轮流开火（ARC-R269）：按着攻击键、到了轮到下一件的时候
            if (!trigger || Tick < armTurnTick[q]) return;
            int n = bp.Parts.Length;
            for (int step = 1; step <= n; step++)
            {
                int k = ((armTurn[q] + step) % n + n) % n;
                if (!Fires(bp.Parts[k].Vehicle) || Tick < armReady[q][k]) continue;
                if (!FireArm(i, q, k, bp.Parts[k])) continue;
                armTurn[q] = k; armTurnTick[q] = Tick + Math.Max(1, Ticks(vr.ArmTurnSec));
                break;
            }
        }

        /// <summary>零件 k（火炮、激光炮、铁笼）找自己的目标出手一次；射程里没有目标返回假（让给下一件）。</summary>
        bool FireArm(int i, int q, int k, BlueprintPart p)
        {
            Vec2 at; float ay; ArmAt(i, p, out at, out ay);
            if (p.Vehicle == VehicleKind.Cage) return ThrowCage(i, q, k, at);
            int cd = ShootArm(i, E[i].Faction, E[i].M.Room, at, ay, p.Vehicle, Rules.Units[E[i].Unit].Form == 1 ? Rules.Vehicles.RangedBossMul : 1f, k);   // 变形以后打首领加强（ARC-R293）
            if (cd < 0) return false;
            armReady[q][k] = Tick + cd;   // 装弹、冷却（ARC-R271）
            return true;
        }

        /// <summary>
        /// 一件火炮或激光炮（在 room 号房间里的 at、高 ay）找射程里最近的敌人出手一次：激光炮出手即中（隔墙打不到），火炮发一颗炮弹。
        /// 载具的（出手的是开车的玩家）和堡垒的（出手的是那栋建筑，ARC-R298）走这同一段。bossMul：打首领乘几倍。
        /// 返回冷却几个 tick；射程里没有目标返回 -1（让给下一件）。VehicleFire 事件的 A 是出手者、B 是零件的下标。
        /// </summary>
        int ShootArm(int source, int visFaction, int room, Vec2 at, float ay, VehicleKind kind, float bossMul, int part)
        {
            int faction = E[source].Faction;
            int wid = kind == VehicleKind.Cannon ? MatchRuleSet.WeaponVehicleCannon : MatchRuleSet.WeaponVehicleLaser;
            var w = Rules.Weapons[wid];
            int t = NearestHostile(room, at, w.Range, faction, visFaction);
            if (t < 0) return -1;
            float ty = E[t].M.Y + Rules.SightHeight;   // 瞄身体中心（与机器人、怪物出手同一个高度）
            float amount = w.Damage * (Rules.Pve.Active && Rules.Pve.IsBoss(E[t].Unit) ? bossMul : 1f);
            if (kind == VehicleKind.Laser)
            {
                if (!Terrain.Los(room, at, ay, E[t].M.Pos, ty)) return -1;   // 光照不过墙：这件让给下一件
                Damage(source, faction, BandOf(source), t, w, amount, 0, 0, -1);
            }
            else
            {
                Vec2 h = E[t].M.Pos - at; float dy = ty - ay, l3 = (float)Math.Sqrt(h.LenSq + dy * dy);
                if (l3 < 1e-4f) SpawnProjectileFrom(source, room, at, ay, new Vec2(1f, 0f), 0f, w, wid, amount, 0);
                else SpawnProjectileFrom(source, room, at, ay, h * (1f / l3), dy / l3, w, wid, amount, 0);
            }
            Emit(MatchEventType.VehicleFire, source, part, at, t);
            return Math.Max(1, Ticks(w.CooldownSec));
        }

        /// <summary>一片锯齿（在 room 号房间里的 at、高 ay，零件 p）碰到的敌人各扣 amount（ARC-R269）：载具的、堡垒的同一段。</summary>
        void SawAt(int source, int room, Vec2 at, float ay, BlueprintPart p, float amount)
        {
            var saw = Rules.Weapons[MatchRuleSet.WeaponVehicleSaw];
            float reach = Math.Max(p.Half.X, Math.Max(p.Half.Y, p.Half.Z)) + Rules.Vehicles.SawReach;
            for (int j = 0; j < Count; j++)
            {
                if (j == source || !HostileBody(j, room, E[source].Faction)) continue;
                var u = Rules.Units[E[j].Unit];
                float r = reach + u.Radius, h = Rules.HeightOf(u);
                if (Vec2.DistSq(at, E[j].M.Pos) > r * r || ay < E[j].M.Y - reach || ay > E[j].M.Y + h + reach) continue;
                Damage(source, E[source].Faction, 0, j, saw, amount, 0, 0, PartNear(j, at, ay));   // 锯到哪个部位就记在哪个部位上（ARC-R466；只有玩家开的车算，见 Damage 里“只有玩家的攻击计入部位”）
            }
        }

        // ------------------------------------------------------------------ 堡垒上的攻击组件（ARC-R296 至 R298）
        // 用户 2026-12-13 23:47 选的：对局里堡垒上只有攻击组件动（墙、门、别的机构照 BLD-10 收着不动）；敌人靠近自动展开；攻击组件取代占位的炮台。
        // 一件攻击组件粘在哪栋建筑上就是那一栋的（Bake），那一栋在工作（没被毁、有电、没被渗透，ARC-06）它才出手；耗那一栋的电（FortPower）。
        // 每栋里的火炮、激光炮各自瞄准、轮流开火（与载具同一段 ShootArm）；锯齿碰到就扣（SawAt）。铁笼不放在堡垒上（没有人来算“谁抓到的”）。
        int[] fortArmReady = new int[0], fortTurnTick = new int[0], fortTurn = new int[0];
        // ARC-R300（用户 2026-12-14：“要有收起和展开”）：每栋的攻击组件平时收在墙里；射程里有敌人就展开，展开完了才出手；附近没敌人 ArmRetractDelaySec 以后收回去。
        // 一栋里的攻击组件一起展开、一起收（一栋一个进度）；断电、被渗透时停在原处不动（与载具断电一样开不动）。占位：收着时挡人的方块体不变，只是画面上收进墙里。
        int[] fortDeploy = new int[0], fortNearTick = new int[0];
        float[] fortReach = new float[0];

        /// <summary>第 b 栋的攻击组件展开了几成（0 收着、1 展开完）；没有攻击组件的建筑是 0。</summary>
        public float FortArmDeploy01(int b)
        {
            if ((uint)b >= (uint)fortDeploy.Length) return 0f;
            return Math.Min(1f, fortDeploy[b] / (float)Math.Max(1, Ticks(Rules.Pve.Fort.ArmDeploySec)));
        }

        void InitFortArms()
        {
            var f = Terrain.Fort;
            if (f == null) return;
            fortArmReady = new int[f.Parts.Length]; fortTurnTick = new int[f.Units.Length]; fortTurn = new int[f.Units.Length];
            for (int b = 0; b < fortTurn.Length; b++) fortTurn[b] = -1;
            fortDeploy = new int[f.Units.Length]; fortNearTick = new int[f.Units.Length]; fortReach = new float[f.Units.Length];
            for (int b = 0; b < f.Units.Length; b++)
            {
                fortNearTick[b] = int.MinValue / 2;
                foreach (int k in f.Units[b].Solids)
                {
                    var p = f.Parts[k];
                    if (!Bake.IsAttachment(p)) continue;
                    // 多近算“敌人靠近”：这一栋里够得最远的那件（火炮、激光炮按射程，锯齿按碰得到的距离；堡垒上没有铁笼）
                    float r = p.Vehicle == VehicleKind.Saw ? Math.Max(p.Half.X, Math.Max(p.Half.Y, p.Half.Z)) + Rules.Vehicles.SawReach : RangedReach(p.Vehicle);
                    fortReach[b] = Math.Max(fortReach[b], r);
                }
            }
        }

        /// <summary>第 b 栋的攻击组件够得着的范围里有没有敌人：从它每一件攻击组件量。</summary>
        bool EnemyNearFortArms(int b, int e, int room)
        {
            var f = Terrain.Fort;
            foreach (int k in f.Units[b].Solids)
            {
                if (!Bake.IsAttachment(f.Parts[k])) continue;
                var c = f.Solids.Items[k].Centre;
                if (NearestHostile(room, new Vec2(c.X, c.Z), fortReach[b], E[e].Faction, -1) >= 0) return true;
            }
            return false;
        }

        void StepFortArms()
        {
            var f = Terrain.Fort;
            if (f == null || !Rules.Pve.Fort.WeaponsFire || fortTurn.Length != f.Units.Length) return;
            var saw = Rules.Weapons[MatchRuleSet.WeaponVehicleSaw];
            bool sawTick = Tick % Math.Max(1, Ticks(saw.CooldownSec)) == 0;
            int full = Math.Max(1, Ticks(Rules.Pve.Fort.ArmDeploySec)), linger = Ticks(Rules.Pve.Fort.ArmRetractDelaySec);
            for (int b = 0; b < f.Units.Length; b++)
            {
                if (!FortBuildingWorking(b) || fortReach[b] <= 0f) continue;
                int e = FortBuildingEntity(b), room = E[e].M.Room;
                var parts = f.Units[b].Solids;
                if (EnemyNearFortArms(b, e, room)) fortNearTick[b] = Tick;
                if (Tick - fortNearTick[b] <= linger) { if (fortDeploy[b] < full) fortDeploy[b]++; }
                else if (fortDeploy[b] > 0) fortDeploy[b]--;
                if (fortDeploy[b] < full) continue;   // 还没展开完：不出手
                if (sawTick)
                    foreach (int k in parts)
                        if (f.Parts[k].Class == PartClass.Vehicle && f.Parts[k].Vehicle == VehicleKind.Saw)
                        {
                            var c = f.Solids.Items[k].Centre;
                            SawAt(e, room, new Vec2(c.X, c.Z), c.Y, f.Parts[k], saw.Damage);
                        }
                if (Tick < fortTurnTick[b]) continue;
                int n = parts.Length;
                for (int step = 1; step <= n; step++)
                {
                    int idx = ((fortTurn[b] + step) % n + n) % n, k = parts[idx];
                    var p = f.Parts[k];
                    if (p.Class != PartClass.Vehicle || (p.Vehicle != VehicleKind.Cannon && p.Vehicle != VehicleKind.Laser) || Tick < fortArmReady[k]) continue;
                    var s = f.Solids.Items[k];
                    // 从零件顶上一点出手：从零件正中出手的话，激光的视线、炮弹一出来就碰着自己这一块
                    int cd = ShootArm(e, -1, room, new Vec2(s.Centre.X, s.Centre.Z), s.Max.Y + 0.1f, p.Vehicle, 1f, k);
                    if (cd < 0) continue;
                    fortArmReady[k] = Tick + cd; fortTurn[b] = idx; fortTurnTick[b] = Tick + Math.Max(1, Ticks(Rules.Vehicles.ArmTurnSec));
                    break;
                }
            }
        }

        /// <summary>隔着距离出手的攻击组件够多远：火炮、激光炮按射程，铁笼按扔得多远；别的（锯齿要碰到）是 0。堡垒和自己开的车（CarBots.StandOff）同一段。</summary>
        float RangedReach(VehicleKind k)
        {
            return k == VehicleKind.Cannon ? Rules.Weapons[MatchRuleSet.WeaponVehicleCannon].Range
                : k == VehicleKind.Laser ? Rules.Weapons[MatchRuleSet.WeaponVehicleLaser].Range
                : k == VehicleKind.Cage ? Rules.Vehicles.CageReach : 0f;
        }

        /// <summary>扔铁笼（ARC-R268）：CageReach 以内最近的能源动物；落点按它此刻跑的方向往前算前摇那么久。扔着一只的时候不再扔。</summary>
        bool ThrowCage(int i, int q, int k, Vec2 at)
        {
            var vr = Rules.Vehicles;
            if (cageLandTick[q] >= 0) return false;
            int best = -1; float bestD = vr.CageReach * vr.CageReach;
            for (int j = 0; j < Count; j++)
            {
                if (!E[j].Alive || !E[j].Deployed || E[j].M.Room != E[i].M.Room || Rules.Units[E[j].Unit].Brain != UnitBrain.Animal) continue;
                float d = Vec2.DistSq(at, E[j].M.Pos);
                if (d <= bestD) { bestD = d; best = j; }
            }
            if (best < 0) return false;
            cageAt[q] = E[best].M.Pos + E[best].M.Vel * vr.CageWindupSec;
            cageLandTick[q] = Tick + Math.Max(1, Ticks(vr.CageWindupSec)); cagePart[q] = k; cageAnimal[q] = best;
            armReady[q][k] = Tick + Math.Max(1, Ticks(vr.CageCooldownSec));
            EmitCage(i, k, 0, best, cageAt[q]);
            return true;
        }

        /// <summary>铁笼落下：落点 CageCatchRadius 以内有能源动物（离落点最近的那只）就套住，算这名玩家抓到的；没有就落空。</summary>
        void LandCage(int i, int q)
        {
            var vr = Rules.Vehicles;
            Vec2 at = cageAt[q];
            cageLandTick[q] = -1;
            int best = -1; float bestD = vr.CageCatchRadius * vr.CageCatchRadius;
            for (int j = 0; j < Count; j++)
            {
                if (!E[j].Alive || !E[j].Deployed || E[j].M.Room != E[i].M.Room || Rules.Units[E[j].Unit].Brain != UnitBrain.Animal) continue;
                float d = Vec2.DistSq(at, E[j].M.Pos);
                if (d <= bestD) { bestD = d; best = j; }
            }
            EmitCage(i, cagePart[q], best >= 0 ? 1 : 2, best >= 0 ? best : cageAnimal[q], at);
            if (best >= 0) CaptureAnimal(best, i);
        }

        /// <summary>
        /// 风扇（ARC-R267）：每台朝它自己的 +x 吹（跟着车头转、跟着机构摆）。前面 FanReach 米、夹角 FanHalfAngleDeg 以内的敌方小怪被推开（挡着就推不动），
        /// 敌方的弹丸改朝吹的方向飞（速度不变，不再追踪）。小怪是机器人、土著里推得动的（Immovable 的首领不动，精英也不算小怪）。壳体、球面的房间里不吹（坐标不能直接加减）。
        /// </summary>
        void StepFans(int i, Blueprint bp)
        {
            int room = E[i].M.Room;
            if (Terrain.ShapeOf(room).Shell) return;
            var vr = Rules.Vehicles;
            float cosA = (float)Math.Cos(vr.FanHalfAngleDeg * Math.PI / 180.0), step = vr.FanPushSpeed * Dt, reach2 = vr.FanReach * vr.FanReach;
            for (int k = 0; k < bp.Parts.Length; k++)
            {
                var p = bp.Parts[k];
                if (p.Vehicle != VehicleKind.Fan) continue;
                var a = TurnedDir(i, VehicleSpec.Facing(p));   // 翻倒的车：风扇跟着转了
                Vec2 dir = new Vec2(a.X, a.Z).Turned(E[i].M.Facing);
                if (dir.LenSq < 0.01f) continue;   // 朝上、朝下吹的不推水平方向
                dir = dir.Normalized;
                Vec2 at; float ay; ArmAt(i, p, out at, out ay);
                for (int j = 0; j < Count; j++)
                {
                    if (j == i || !HostileBody(j, room, E[i].Faction)) continue;
                    if (E[j].Kind != EntityKind.Monster && E[j].Kind != EntityKind.Robot) continue;
                    var u = Rules.Units[E[j].Unit];
                    if (u.Immovable || E[j].Unit == Rules.Pve.NativeElite || Rules.Pve.IsBoss(E[j].Unit)) continue;
                    if (!InFan(at, ay, dir, cosA, reach2, E[j].M.Pos, E[j].M.Y)) continue;
                    Vec2 np = E[j].M.Pos + dir * step;
                    if (!Terrain.CircleBlocked(room, np.X, np.Z, u.Radius)) E[j].M.Pos = np;
                }
                for (int n = 0; n < ProjCount; n++)
                {
                    if (Proj[n].Room != room || !Rules.IsHostile(E[i].Faction, Proj[n].Faction) || !InFan(at, ay, dir, cosA, reach2, Proj[n].Pos, Proj[n].Y)) continue;
                    float speed = (float)Math.Sqrt(Proj[n].Vel.LenSq + Proj[n].VelY * Proj[n].VelY);
                    Proj[n].Vel = dir * speed; Proj[n].VelY = 0f; Proj[n].Lock = -1;
                }
            }
        }

        /// <summary>
        /// 火箭跳落地（ARC-R283，用户 2026-12-13 22:22：“跳跃之后可以越过障碍，可以对敌方单位造成碰撞伤害，具体伤害需要参考载具尺寸”）：
        /// 落点车身底盘（半径）以内碰得到的敌人各扣一下，按载具的大小（VehicleRules.StompDamage）。
        /// </summary>
        void RocketStomp(int i)
        {
            var def = Rules.Units[E[i].Unit];
            var w = Rules.Weapons[MatchRuleSet.WeaponVehicleStomp];
            float amount = Rules.Vehicles.StompDamage[(int)def.VehicleSize];
            for (int j = 0; j < Count; j++)
            {
                if (j == i || !HostileBody(j, E[i].M.Room, E[i].Faction)) continue;
                float r = def.Radius + Rules.Units[E[j].Unit].Radius + Rules.Vehicles.StompReach;
                if (Toward(i, E[j].M.Pos).LenSq > r * r || Math.Abs(E[j].M.Y - E[i].M.Y) > Rules.BodyHeight) continue;
                Damage(i, E[i].Faction, 0, j, w, amount, 0, 0, -1);
            }
        }

        // 这一次火箭跳、空中冲刺已经撞过谁（按玩家位置；一次只撞一下）
        bool[][] rocketHit = new bool[0][];

        /// <summary>
        /// 火箭撞人（ARC-R283、R284，用户 2026-12-13 22:28：“对于地面载具来说，火箭跳跃可以对空中单位造成碰撞伤害，对浮空载具来说，火箭的用途是在空中冲刺，可以对空中单位造成碰撞伤害”）。
        /// 起跳、冲刺开始时清掉“撞过谁”；地面载具火箭跳在空中、浮空载具空中冲刺当中，车身碰到的空中敌人各扣一下（这一次只扣一下，伤害按载具大小）；火箭跳落地再砸身边的敌人。
        /// </summary>
        void RocketHits(int i, MotorResult res)
        {
            int q = SlotOf[i];
            var def = Rules.Units[E[i].Unit];
            if (def.Vehicle == null) return;
            if (rocketHit.Length != SlotEntity.Length) rocketHit = new bool[SlotEntity.Length][];
            if (rocketHit[q] == null || rocketHit[q].Length != Count) rocketHit[q] = new bool[Count];
            if (res.Jumped || res.Dodged) Array.Clear(rocketHit[q], 0, Count);
            bool hover = def.OwnMobility && def.Mobility.Hover;
            if (E[i].M.RocketJump || (hover && E[i].M.DashLeft > 0)) RamAir(i, rocketHit[q]);
            if (res.RocketLanded) RocketStomp(i);
        }

        /// <summary>车身（底盘圆柱：半径、从脚底往上 Height）碰到的空中敌人（会飞的，或者离地超过 AirborneAbove）各扣一下；hit 里记过的不再扣。</summary>
        void RamAir(int i, bool[] hit)
        {
            var def = Rules.Units[E[i].Unit];
            var vr = Rules.Vehicles;
            var w = Rules.Weapons[MatchRuleSet.WeaponVehicleStomp];
            float amount = vr.StompDamage[(int)def.VehicleSize], top = E[i].M.Y + Rules.HeightOf(def);
            for (int j = 0; j < Count; j++)
            {
                if (j == i || hit[j] || !HostileBody(j, E[i].M.Room, E[i].Faction)) continue;
                var u = Rules.Units[E[j].Unit];
                bool air = u.FlyHeight > 0f || E[j].M.Y - Terrain.Ground(E[j].M.Room, E[j].M.Pos.X, E[j].M.Pos.Z, u.Radius, E[j].M.Y) > vr.AirborneAbove;
                if (!air) continue;
                float r = def.Radius + u.Radius + vr.StompReach, h = Rules.HeightOf(u);
                if (Toward(i, E[j].M.Pos).LenSq > r * r || E[j].M.Y > top + vr.StompReach || E[j].M.Y + h < E[i].M.Y - vr.StompReach) continue;
                hit[j] = true;
                Damage(i, E[i].Faction, 0, j, w, amount, 0, 0, -1);
            }
        }

        /// <summary>点 (p, y) 在不在风扇（在 at、高 ay，朝 dir 吹）吹得到的范围里：FanReach 以内、和吹的方向夹角不超过 FanHalfAngleDeg。</summary>
        static bool InFan(Vec2 at, float ay, Vec2 dir, float cosA, float reach2, Vec2 p, float y)
        {
            Vec2 d = p - at;
            float l2 = d.LenSq, dy = y - ay;
            if (l2 + dy * dy > reach2 || l2 < 1e-6f) return false;
            float l = (float)Math.Sqrt(l2);
            return (d.X * dir.X + d.Z * dir.Z) / l >= cosA;
        }

        void EmitCage(int i, int part, int stage, int animal, Vec2 at)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.VehicleCage, A = i, B = part, C = stage, D = animal, X = at.X, Z = at.Z };
            Events.OnEvent(in e);
        }
    }
}
