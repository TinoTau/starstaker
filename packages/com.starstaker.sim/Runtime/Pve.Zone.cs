// PvE：土著拆堡垒、信标、地貌的招牌事件、能源动物（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：WeakestFortBuilding、NativeAdvance、DefaultBeacon、BeaconValid、PlaceBeacon、StepZoneEvent、SetWater、Shore、Displace、StepHurricane……
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        // ------------------------------------------------------------------ 土著拆堡垒（PVE-08、PVE-10）
        /// <summary>堡垒此刻最薄弱的象限：还在的里面耐久最少的；都没了返回 -1。每 tick 只算一次。</summary>
        int WeakestFortBuilding()
        {
            if (weakTick == Tick) return weakWall;
            weakTick = Tick; weakWall = -1;
            float least = float.MaxValue;
            int among = Terrain.FortSiegeMask; // 先外墙、后功能设施（ARC-R43）
            for (int k = 0; k < Terrain.FortBuildings; k++)
                if ((among & (1 << k)) != 0 && E[octFirst + k].Alive && E[octFirst + k].Shield < least) { least = E[octFirst + k].Shield; weakWall = k; }
            return weakWall;
        }

        /// <summary>
        /// 没有可打的单位时，一个土著朝哪里走、要不要出手（返回移动方向）。
        /// 远处：朝进攻点去——堡垒中心；4 级文明起是最薄弱象限的那一角；飞行怪物 5 级之前各打各的，只去中心（CivBehaviour）。
        /// 离要拆的墙不到 SiegeApproach：直接朝最近的那格墙去，够得着就停下来打。近战拆最下面还在的一层，投射从远处打上层。
        /// </summary>
        Vec2 NativeAdvance(int i, UnitDef def)
        {
            var p = Rules.Pve;
            var civ = p.Behaviour;
            var w = Rules.Weapons[def.Weapon];
            bool melee = w.ProjectileSpeed <= 0f, flying = def.FlyHeight > 0f;
            int corner = civ.TargetWeakest && (!flying || civ.AirGroundCoordinated) ? WeakestFortBuilding() : -1;
            if ((Tick + i) % retargetTicks == 0 || (E[i].SiegeBuilding >= 0 && (Terrain.FortSiegeMask & (1 << E[i].SiegeBuilding)) == 0))
                E[i].SiegeBuilding = Terrain.NearestSiegeBuilding(E[i].M.Pos, p.SiegeApproach, corner, out E[i].SiegePos);
            if (E[i].SiegeBuilding < 0)
            {
                if (corner < 0) return SteerTo(i, Terrain.FortCentre, fortField);
                return SteerTo(i, Terrain.FortBuildingCorner(corner, p.Fort.WeakPointOutside));
            }
            Vec2 to = E[i].SiegePos - E[i].M.Pos;
            float d = to.Len, range = w.Range;
            E[i].M.Facing = (float)Math.Atan2(to.Z, to.X);
            float reach = melee ? range + def.Radius + p.SiegeReach : range;
            int aloft;
            if (!melee && Terrain.FortLift.Length > 0 && Terrain.FortBuildingAloft(E[i].SiegeBuilding, out aloft))
            {
                // 空中的建筑（ARC-R401 远程的能打）：射程按到它的直线距离量——平着量够得着、抬头却够不着的，要再走近一些（r318：原来停在平着量的射程上，子弹飞不到 12 米高）
                float up = Terrain.FortBuildingAimHeight(E[i].SiegeBuilding) - (E[i].M.Y + Rules.SightHeight);
                reach = (float)Math.Sqrt(Math.Max(0f, range * range - up * up)) * p.AloftRangeMargin;
                if (reach <= 0f && d < def.Radius) return new Vec2(0, 0);   // 走到正底下也够不着：站着，不出手
            }
            if (d > reach) return to.Normalized;
            // 空中的建筑（ARC-R414）：近战要够得着它的底——从头顶到建筑底的这一截不超过攻击范围（体型大的、攻击范围大的打得到）；够不着就站在底下，不出手
            if (melee && Terrain.Fort.Units[E[i].SiegeBuilding].Min.Y - (E[i].M.Y + Rules.HeightOf(def)) > range + p.SiegeReach) return new Vec2(0, 0);
            if (Tick < E[i].NextAttackTick) return new Vec2(0, 0);
            E[i].NextAttackTick = Tick + Ticks(w.CooldownSec);
            StatusOnAttack(i);
            // 外墙挨打了：记下时间和地点（那一格墙朝外 WallStandOff 处），自动指挥据此把没有指令的机器人都调过去（PVE-124）
            Vec2 outward = E[i].SiegePos - Terrain.FortCentre;
            BuildingHitTick[E[i].SiegeBuilding] = Tick;
            BuildingHitAt[E[i].SiegeBuilding] = E[i].SiegePos + (outward.Len > 1e-3f ? outward.Normalized : new Vec2(1, 0)) * p.WallStandOff;
            float amount = w.Damage * PartMul(i, PartEffect.DamageMul);
            if (melee) Damage(i, E[i].Faction, BandOf(i), octFirst + E[i].SiegeBuilding, w, amount, 0, 0, -1);
            else Shoot(i, E[i].SiegePos, Terrain.FortBuildingAimHeight(E[i].SiegeBuilding) - (E[i].M.Y + Rules.SightHeight), w, def.Weapon, amount);
            return new Vec2(0, 0);
        }

        // ------------------------------------------------------------------ 信标（GDD-06-R037、R052 至 R054）
        /// <summary>默认落点：堡垒旁（南墙外）；没有堡垒的规则集是阵营出生点。</summary>
        Vec2 DefaultBeacon(int f)
        {
            if (!Terrain.HasFort) return Rules.Factions[f].Spawn;
            // 产区里的堡垒可以贴着边落（ARC-R316）：落点不出场地
            float edge = Rules.EdgeBuffer, a = Rules.ArenaSize;
            return new Vec2(Math.Max(edge, Math.Min(a - edge, Terrain.FortCentre.X)), Math.Max(edge, Math.Min(a - edge, Terrain.FortCentre.Z - Terrain.FortHalf - Rules.Pods.DefaultBeaconOutside)));
        }

        /// <summary>信标只能在堡垒旁，或己方机器人附近。</summary>
        bool BeaconValid(int f, Vec2 pos)
        {
            var pr = Rules.Pods;
            if (Terrain.HasFort && Vec2.DistSq(pos, Terrain.FortCentre) <= pr.BeaconFortDist * pr.BeaconFortDist) return true;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits; i++)
                if (E[i].Alive && Vec2.DistSq(E[i].M.Pos, pos) <= pr.BeaconRobotDist * pr.BeaconRobotDist) return true;
            return false;
        }

        /// <summary>放信标（指令 SubmitDeployPod 在 PvE 里的含义）：位置不合法就拒绝并说明原因；rally 是机器人落地后去的集合点（R052：两者是两个东西）。</summary>
        void PlaceBeacon(int f, Vec2 pos, Vec2 rally)
        {
            int refuse = Terrain.CircleBlocked(Terrain.MainRoom, pos.X, pos.Z, Rules.SpawnClearRadius) ? RefusedBlocked : !BeaconValid(f, pos) ? RefusedNoFriendly : 0;
            if (refuse != 0) { Emit(MatchEventType.PodRefused, f, refuse, pos); return; }
            Beacon[f] = pos; Rally[f] = rally; Pods[f].RallySet = true;
            Emit(MatchEventType.BeaconPlaced, f, 0, pos);
        }

        // ------------------------------------------------------------------ 地貌的招牌事件（PVE-13、WLD-114 至 117）
        // 事件对玩家、机器人、怪物一视同仁：挪位置走 Displace，伤害走伤害管线（来源是环境：没有阵营，不分敌我）。
        void StepZoneEvent(float t)
        {
            var p = Rules.Pve;
            var land = p.Lands[(int)Rules.Landform];
            if (land.Event == ZoneEvent.Flood || land.Event == ZoneEvent.Tide)
                for (int i = 0; i < Count; i++)
                    if (Body(i) && Terrain.WaterLevel - E[i].M.Y <= Terrain.DeepWaterDepth && Terrain.WaterDepth(E[i].M.Pos.X, E[i].M.Pos.Z) <= Terrain.DeepWaterDepth) E[i].LastDry = E[i].M.Pos;
            switch (land.Event)
            {
                case ZoneEvent.Hurricane: StepHurricane(); break;
                case ZoneEvent.Sandworm: StepSandworm(t); break;
                case ZoneEvent.Flood: StepFlood(t); break;
                case ZoneEvent.Tide:
                {
                    SetWater(Rules.Land.TideLevel(t));
                    bool open = t >= land.GroundFromSec && t < land.GroundUntilSec; // 退潮：沙脊露出水面，各岛连通
                    if (open != LandBridges) { LandBridges = open; EmitZone(ZoneEvent.Tide, open ? ZoneStage.Start : ZoneStage.End, Terrain.FortCentre, 0f); }
                    break;
                }
                case ZoneEvent.RoofBreak:
                    if (!RoofBroken && t >= land.FlyersFromSec)
                    {
                        RoofBroken = true;
                        EmitZone(ZoneEvent.RoofBreak, ZoneStage.Start, Terrain.RoofHole, p.RoofBreakRadius); // 只通知客户端画特效，不造成伤害（PVE-60）
                    }
                    break;
            }
        }

        /// <summary>水位按 WaterStep 的台阶变（每变一次寻路格要重算）；回到开局的水位时取原值。</summary>
        void SetWater(float level)
        {
            float step = Rules.Pve.WaterStep;
            float q = (float)Math.Round(level / step) * step;
            float next = Math.Abs(q - baseWater) < step * 0.5f ? baseWater : q, before = Terrain.WaterLevel;
            if (next == before) return;
            Terrain.SetWaterLevel(next);
            if (next < before) return;
            // 水涨上来漫过了站着的单位（PVE-55）：送回最近站过的岸上。飞着的、悬停的脚不在水里，不受影响
            var cause = Rules.Pve.Lands[(int)Rules.Landform].Event;
            for (int i = 0; i < Count; i++)
                if (Body(i) && Tick >= E[i].CarryEndTick && next - E[i].M.Y > Terrain.DeepWaterDepth) Displace(i, Shore(E[i].LastDry, Rules.Units[E[i].Unit].Radius), cause);
        }

        /// <summary>离 p 最近、放得下一个单位的干地：p 自己就行时返回 p；否则一圈一圈往外找（步长与圈数是 Pve.ShoreStep、ShoreRings）。</summary>
        Vec2 Shore(Vec2 p, float radius)
        {
            var r = Rules.Pve;
            if (!Terrain.CircleBlocked(Terrain.MainRoom, p.X, p.Z, radius)) return p;
            for (int ring = 1; ring <= r.ShoreRings; ring++)
                for (int k = 0; k < r.ShoreDirections; k++)
                {
                    float a = 6.2831853f * k / r.ShoreDirections;
                    float x = p.X + (float)Math.Cos(a) * ring * r.ShoreStep, z = p.Z + (float)Math.Sin(a) * ring * r.ShoreStep;
                    if (x > r.SpawnEdgeInset && z > r.SpawnEdgeInset && x < Rules.ArenaSize - r.SpawnEdgeInset && z < Rules.ArenaSize - r.SpawnEdgeInset && !Terrain.CircleBlocked(Terrain.MainRoom, x, z, radius)) return new Vec2(x, z);
                }
            throw new InvalidOperationException("no dry ground within " + r.ShoreRings * r.ShoreStep + " m of (" + p.X + ", " + p.Z + ") to put a unit swept by the water");
        }

        /// <summary>
        /// 把一个单位卷到 to（飓风、暴雨、涨水；PVE-55、61）：用 DisplaceSec 这么久，期间不能行动。没有伤害，不计死亡。
        /// 机器人、怪物在这段时间里沿直线贴地被带过去；玩家这段时间不在场上、到点出现在目的地
        /// （这样他的客户端不必预测一次自己没做的移动，与复活走同一条路），途中的样子由客户端按 Displaced 事件画。
        /// </summary>
        void Displace(int i, Vec2 to, ZoneEvent cause)
        {
            if (Tick < E[i].CarryEndTick) return; // 已经在被卷走的路上：不重新起算
            if (E[i].Kind == EntityKind.Player)
            {
                int q = SlotOf[i];
                displaced[q] = true; displaceTo[q] = to;
                E[i].Alive = false; E[i].M.Vel = new Vec2(0, 0);
                E[i].RespawnTick = Tick + Ticks(Rules.Pve.CarrySec(cause));
            }
            else
            {
                E[i].CarryFrom = E[i].M.Pos; E[i].CarryTo = to; E[i].CarryStartTick = Tick; E[i].CarryEndTick = Tick + Ticks(Rules.Pve.CarrySec(cause));
                E[i].M.Vel = new Vec2(0, 0); E[i].M.VelY = 0f;
                E[i].Target = -1; E[i].SiegeBuilding = -1;
                if (E[i].Kind == EntityKind.Robot) { E[i].Order = RobotOrderKind.Move; E[i].OrderPos = to; } // 留在被吹到、冲到的地方，等新的指令
            }
            Emit(MatchEventType.Displaced, i, (int)cause, to);
        }

        /// <summary>飓风（WLD-114）：每隔一阵横穿产区一次，路线随机。罩住的单位没躲在墙边（PVE-09）就被吹到最近的边界；罩住堡垒时拆墙。首领吹不动。</summary>
        void StepHurricane()
        {
            var p = Rules.Pve;
            float c = Rules.ArenaSize * 0.5f;
            if (!HurricaneOn && MatchTick >= nextHurricaneTick)
            {
                nextHurricaneTick += Ticks(p.HurricaneEverySec);
                float a = rng.Range(0f, 6.2831853f), b = a + 3.14159265f + rng.Range(-p.HurricaneTurnRad, p.HurricaneTurnRad), r = c * p.HurricanePathFrac;
                HurricanePos = new Vec2(c + (float)Math.Cos(a) * r, c + (float)Math.Sin(a) * r);
                hurricaneEnd = new Vec2(c + (float)Math.Cos(b) * r, c + (float)Math.Sin(b) * r);
                HurricaneOn = true;
                EmitZone(ZoneEvent.Hurricane, ZoneStage.Start, HurricanePos, p.HurricaneRadius);
            }
            if (!HurricaneOn) return;
            Vec2 d = hurricaneEnd - HurricanePos;
            float step = p.HurricaneSpeed * Dt;
            if (d.Len <= step) { HurricaneOn = false; EmitZone(ZoneEvent.Hurricane, ZoneStage.End, HurricanePos, p.HurricaneRadius); return; }
            HurricanePos = HurricanePos + d.Normalized * step;
            float r2 = p.HurricaneRadius * p.HurricaneRadius, edge = p.HurricaneEdgeInset;
            for (int i = 0; i < Count; i++)
            {
                if (!Body(i) || Rules.Units[E[i].Unit].Immovable || Vec2.DistSq(E[i].M.Pos, HurricanePos) > r2 || Terrain.NearWall(E[i].M.Pos, p.ShelterDist)) continue;
                Vec2 at = E[i].M.Pos;
                if (Math.Abs(at.X - c) >= Math.Abs(at.Z - c)) at.X = at.X >= c ? Rules.ArenaSize - edge : edge;
                else at.Z = at.Z >= c ? Rules.ArenaSize - edge : edge;
                Displace(i, FindFree(Terrain.MainRoom, at, p.HurricaneEdgeSpread), ZoneEvent.Hurricane);
            }
            if (Terrain.HasFort && Math.Abs(HurricanePos.X - Terrain.FortCentre.X) < Terrain.FortHalf + p.HurricaneRadius && Math.Abs(HurricanePos.Z - Terrain.FortCentre.Z) < Terrain.FortHalf + p.HurricaneRadius)
            {
                var env = Rules.Weapons[MatchRuleSet.WeaponEnvironment];
                for (int k = 0; k < Terrain.FortBuildings; k++)
                    if (E[octFirst + k].Alive) Damage(-1, -1, 0, octFirst + k, env, p.HurricaneFortDps * Dt, 0, 0, -1);
            }
        }

        /// <summary>
        /// 沙虫（WLD-76、81 至 83）：每一轮在流沙带上随机取一段，先是沙面隆起的预兆，然后虫头从这一段的一头穿到另一头。
        /// 虫身经过处，站在流沙上的单位不分敌我都被吃掉；首领每一轮只被咬一口，扣总血量的 WormBossFraction（PVE-59）；飞着的、跳在半空的没事。
        /// </summary>
        void StepSandworm(float t)
        {
            var p = Rules.Pve;
            int cycle = (int)(t / p.WormCycleSec);
            float phase = t - cycle * p.WormCycleSec, c = Rules.ArenaSize * 0.5f;
            if (cycle != wormCycle)
            {
                wormCycle = cycle;
                WormCentreX = c + rng.Range(-1f, 1f) * (c - p.WormStretch);
                WormStage = ZoneStage.Warning; WormHeadX = WormCentreX - p.WormStretch;
                EmitZone(ZoneEvent.Sandworm, ZoneStage.Warning, new Vec2(WormCentreX, Terrain.Curve(0, WormCentreX)), p.WormStretch);
            }
            if (phase < p.WormWarnSec) return;
            if (phase >= p.WormWarnSec + p.WormPassSec)
            {
                if (WormStage == ZoneStage.Start) { WormStage = ZoneStage.End; EmitZone(ZoneEvent.Sandworm, ZoneStage.End, new Vec2(WormHeadX, Terrain.Curve(0, WormCentreX)), p.WormStretch); }
                return;
            }
            WormHeadX = WormCentreX - p.WormStretch + (phase - p.WormWarnSec) / p.WormPassSec * (2f * p.WormStretch + p.WormBody);
            if (WormStage == ZoneStage.Warning) { WormStage = ZoneStage.Start; EmitZone(ZoneEvent.Sandworm, ZoneStage.Start, new Vec2(WormHeadX, Terrain.Curve(0, WormCentreX)), p.WormStretch); }
            var env = Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            for (int i = 0; i < Count; i++)
            {
                if (!Body(i) || Rules.Units[E[i].Unit].FlyHeight > 0f) continue;
                Vec2 at = E[i].M.Pos;
                if (at.X > WormHeadX + p.WormHead || at.X < WormHeadX - p.WormBody || !Terrain.Quicksand(at.X, at.Z)) continue;
                if (E[i].M.Y > Terrain.FieldHeight(at.X, at.Z) + p.WormAirClear) continue;
                if (!IsBoss(i)) { Damage(-1, -1, 0, i, env, p.WormDamage, 0, 0, -1); continue; }
                if (wormBitBossCycle == wormCycle) continue;
                wormBitBossCycle = wormCycle;
                Damage(-1, -1, 0, i, env, p.WormBossFraction * MaxShieldOf(i), 0, 0, -1);
            }
        }
        int wormBitBossCycle = -1; // 这一轮沙虫已经咬过首领

        /// <summary>暴雨（WLD-115）：到点时所有单位（连飞行的）被冲到各自最近那条峡谷的出口；谷底的水涨起来，停一阵，再退下去。</summary>
        void StepFlood(float t)
        {
            var p = Rules.Pve;
            if (!Flooded && t >= p.FloodAtSec)
            {
                Flooded = true;
                EmitZone(ZoneEvent.Flood, ZoneStage.Start, Terrain.FortCentre, 0f);
                for (int i = 0; i < Count; i++)
                {
                    if (!Body(i)) continue;
                    int curve = Terrain.NearestCurve(E[i].M.Pos.X, E[i].M.Pos.Z);
                    float x = Rules.ArenaSize - p.FloodMouthInset - rng.Next01() * p.FloodMouthSpread;
                    Displace(i, FindFree(Terrain.MainRoom, new Vec2(x, Terrain.Curve(curve, x) + p.FloodBankOffset + rng.Next01() * p.FloodBankSpread), p.LandingSpread), ZoneEvent.Flood);
                }
            }
            if (!Flooded) return;
            float rise = t < p.FloodAtSec + p.FloodRiseSec ? (t - p.FloodAtSec) / p.FloodRiseSec
                       : t < p.FloodHoldUntilSec ? 1f
                       : t < p.FloodFallUntilSec ? 1f - (t - p.FloodHoldUntilSec) / (p.FloodFallUntilSec - p.FloodHoldUntilSec) : 0f;
            float floor = baseWater > Terrain.NoWater ? baseWater : 0f;
            SetWater(rise > 0f ? floor + rise * p.FloodRise : baseWater);
        }

        // ------------------------------------------------------------------ 能源动物（PVE-12、SPC-18 至 21）
        void SpawnAnimal()
        {
            var a = Rules.Pve.Animals;
            int free = -1, players = 0;
            for (int k = 0; k < animalCount && free < 0; k++) if (!E[animalFirst + k].Alive) free = animalFirst + k;
            for (int q = 0; q < SlotEntity.Length; q++) if (E[SlotEntity[q]].Alive) players++;
            if (free < 0 || players == 0) return;
            // 出现在随机一名玩家周围
            int pick = rng.Range(0, players), near = -1;
            for (int q = 0; q < SlotEntity.Length && near < 0; q++) if (E[SlotEntity[q]].Alive && pick-- == 0) near = SlotEntity[q];
            float ang = rng.Range(0f, 6.2831853f), dist = rng.Range(a.SpawnDistMin, a.SpawnDistMax), max = Rules.ArenaSize - a.EdgeMargin;
            var at = new Vec2(E[near].M.Pos.X + (float)Math.Cos(ang) * dist, E[near].M.Pos.Z + (float)Math.Sin(ang) * dist);
            at.X = Math.Max(a.EdgeMargin, Math.Min(max, at.X)); at.Z = Math.Max(a.EdgeMargin, Math.Min(max, at.Z));
            bool high = rng.Next01() < a.HighShare;
            Place(free, high ? MatchRuleSet.UnitAnimalHigh : MatchRuleSet.UnitAnimalLow, FindFree(Terrain.MainRoom, at, Rules.Pve.LandingSpread));
            // 要紧跟这么久才抓得到（PVE-12：10 到 20 秒；低级短，高级长）
            float need = high ? rng.Range(a.HighNeedMinSec, a.HighNeedMaxSec) : rng.Range(a.LowNeedMinSec, a.LowNeedMaxSec);
            animals[free - animalFirst] = new AnimalState { NeedTicks = Ticks(need), LeaveTick = MatchTick + Ticks(a.LifeSec) };
            Emit(MatchEventType.AnimalAppeared, free, high ? 1 : 0, E[free].M.Pos);
        }

        /// <summary>能源动物 i 被玩家 by 抓到了（紧跟着追满了进度，或者被他车上的铁笼套住，ARC-R268）。</summary>
        void CaptureAnimal(int i, int by)
        {
            E[i].Alive = false;
            AnimalsCaptured++;
            if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.AnimalCaptured, A = by, B = i, C = E[i].Unit == MatchRuleSet.UnitAnimalHigh ? 1 : 0, X = E[i].M.Pos.X, Z = E[i].M.Pos.Z }; Events.OnEvent(in e); }
        }

        /// <summary>
        /// 能源动物的个体行为：玩家靠近到 FleeRange 就背着他跑（走的是与别的单位同一条移动规则，跑不过水和崖壁）；
        /// 有玩家紧跟在 FollowRange 以内，进度每 tick 加一，否则按 LoseMul 倍往回掉；进度满了被那名玩家捕获。太久没人抓到就离开。
        /// </summary>
        void AnimalBrain(int i, UnitDef def)
        {
            var a = Rules.Pve.Animals;
            int k = i - animalFirst, near = -1;
            float best = float.MaxValue;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int pl = SlotEntity[q];
                if (!E[pl].Alive || !E[pl].Deployed || Sheltered(pl)) continue;   // 躲在指挥室里的人不算（追不到、也吓不跑外面的动物）
                float d2 = Vec2.DistSq(E[pl].M.Pos, E[i].M.Pos);
                if (d2 < best) { best = d2; near = pl; }
            }
            Vec2 run = new Vec2(0, 0);
            if (near >= 0 && best < a.FleeRange * a.FleeRange)
            {
                run = (E[i].M.Pos - E[near].M.Pos).Normalized;
                if (run.LenSq > 0f) E[i].M.Facing = (float)Math.Atan2(run.Z, run.X);
            }
            E[i].M.Vel = run * def.Speed;
            if (near >= 0 && best <= a.FollowRange * a.FollowRange) animals[k].Near += 1f;
            else animals[k].Near = Math.Max(0f, animals[k].Near - a.LoseMul);
            if (animals[k].Near >= animals[k].NeedTicks) CaptureAnimal(i, near);
            else if (MatchTick >= animals[k].LeaveTick)
            {
                E[i].Alive = false;
                Emit(MatchEventType.AnimalLeft, i, 0, E[i].M.Pos);
            }
        }
    }
}
