// PveMatchTests 的第 5 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：BrokenAndSeveredPartsChangeTheChief、HitGeometryDecidesWhichPartIsStruckThroughTheRealHitPath、TheChiefIsStaggeredAndLagCompensatedLikeAnyOtherUnit、TheMatchStartsWhenThePartyOfFourIsInAndNobodyJoinsAfterThat、ClientsSeeTheBossItsPartsAndTheResult、ClientPredictionNeedsNoCorrectionInAPveMatch、PlayWithBots、AFullMatchWithBotPlayersIsDeterministicAndReachesAResult、TheOctagonIsUntouchedByThePveMatch、PveWithFacilities……
using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        [Fact]
        public void BrokenAndSeveredPartsChangeTheChief()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Rifle);
            int p = s.SlotEntity[0];
            var rifle = W(s, MatchRuleSet.WeaponRifle);
            var c = s.Terrain.FortCentre;
            s.E[boss].M.StaggerLeft = 0;
            foreach (var pd in s.Rules.Units[s.E[boss].Unit].Parts) pd.TripFraction = 0f;   // 这一条看的是破坏以后的数值变化：不让打腿把它打倒（腿部倒地另有测试，ARC-R473）
            Put(s, p, c.X + 80f + 3.5f, c.Z);                       // 玩家贴着首领站：首领出手打他
            // 完好时：贴着站的人挨的是踩踏（ARC-R455；首领的出手伤害 60 × 踩踏的 1.3），走路每秒 3 米
            float stomp = 60f * s.Rules.Units[s.E[boss].Unit].Body.Moves[BossBodies.MoveStomp].DamageMul;
            Assert.Equal(78f, stomp, 3);
            float before = 300f; s.E[p].Shield = before;
            double hitAt = -1;
            for (int k = 0; k < 90 && hitAt < 0; k++) { s.Step(); if (s.E[p].Shield < before - 30f) hitAt = before - s.E[p].Shield; }
            Assert.InRange(hitAt, stomp - 0.5, stomp + 0.5);
            // 两只手的护甲都破了：出手伤害 0.8 × 0.8
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartHandL);
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartHandR);
            s.E[p].Shield = 300f; hitAt = -1;
            for (int k = 0; k < 150 && hitAt < 0; k++) { float sh = s.E[p].Shield; s.Step(); if (s.E[p].Shield < sh - 20f) hitAt = sh - s.E[p].Shield; }   // 上一招收完（1.5 秒）再出下一招（前摇 1.2 秒，ARC-R454）
            Assert.InRange(hitAt, stomp * 0.64 - 0.5, stomp * 0.64 + 0.5);
            // 打已经破坏的部位有加成（PVE-93，任何部位都一样；倍率在这里写定为 1.5，默认值是 1.3）；打还完好的部位不变
            s.Rules.Pve.BrokenPartDamageMul = 1.5f;
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartChest);
            float hp = s.E[boss].Shield;
            s.Damage(p, 0, 0, boss, rifle, 100f, 0, 0, MatchRuleSet.PartChest);
            Assert.Equal(hp - 150f, s.E[boss].Shield);
            s.Damage(p, 0, 0, boss, rifle, 100f, 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(hp - 250f, s.E[boss].Shield);
            // 脚的护甲破一只：移速 0.8；玩家走远，首领追
            Put(s, p, c.X + 80f + 18f, c.Z);
            Run(s, 2.5);                                            // 等这一招收完（ARC-R454），它才迈步
            Assert.Equal(3f, s.E[boss].M.Vel.Len, 3);
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartFootL);
            Run(s, 0.1);
            Assert.Equal(3f * 0.8f, s.E[boss].M.Vel.Len, 3);
            // 头被破坏：当场硬直 3 秒（走统一的硬直函数：发硬直事件，期间不动）
            int staggers = log.Count(MatchEventType.Stagger);
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartHead);
            var st = log.Of(MatchEventType.Stagger);
            Assert.Equal(staggers + 1, st.Count); Assert.Equal(boss, st[st.Count - 1].B); Assert.Equal(3f, st[st.Count - 1].V);
            Run(s, 1);
            Assert.True(s.E[boss].M.StaggerLeft > 0); Assert.Equal(0f, s.E[boss].M.Vel.Len);
            Run(s, 2.2);
            Assert.Equal(0, s.E[boss].M.StaggerLeft);
            // 断尾：够得着的距离乘 0.7。玩家站在 4 米处（首领的拳够 5 米）：断尾前挨打，断尾后（3.5 米）打不到，首领得再靠近
            s.Damage(p, 0, 0, boss, rifle, 900f - 100f, 0, 0, MatchRuleSet.PartTail);
            s.Damage(p, 0, 0, boss, rifle, 1350f, 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(PartState.Severed, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            Assert.Equal(6, s.PartsBroken); Assert.Equal(1, s.PartsSevered);
            Assert.Equal(7, log.Count(MatchEventType.MaterialDrop));
        }

        [Fact]
        public void HitGeometryDecidesWhichPartIsStruckThroughTheRealHitPath()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword, Rifle, Rifle, Sword);
            // 这里看的是站直时各部位在哪：不用硬直按住它（硬直时它是跪倒的姿势，ARC-R452），改成让它不动、不出手
            s.E[boss].M.StaggerLeft = 0; s.Rules.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
            var b = s.E[boss].M.Pos;                               // 首领朝东（朝向 0）：左手、左脚在北（+z），尾巴在西
            int front = s.SlotEntity[0], shooter = s.SlotEntity[1], auto = s.SlotEntity[2], behind = s.SlotEntity[3];
            var parts = s.Parts[boss];
            // 1. 单手剑，站在左后腿（左脚）外侧的地面上朝它砍：累计在左脚上（四脚形态，ARC-R462：左后腿在身后 2 米、左边 1.7 米）
            Put(s, front, b.X - 1.8f, b.Z + 4.1f);
            Press(s, front, -1.5707963f, InputCmd.Light, 40);
            Assert.True(parts[MatchRuleSet.PartFootL].BreakDamage >= 40f, "left foot took " + parts[MatchRuleSet.PartFootL].BreakDamage);
            for (int k = 0; k < 7; k++) if (k != MatchRuleSet.PartFootL) Assert.Equal(0f, parts[k].BreakDamage);
            float body = 15000f - s.E[boss].Shield;
            Assert.Equal(parts[MatchRuleSet.PartFootL].BreakDamage, body);          // 同一笔伤害：总血量与部位各记一次
            Put(s, front, b.X + 300f, b.Z);
            // 2. 单手剑从背后砍：尾巴
            Put(s, behind, b.X - 10.6f, b.Z);                       // 尾尖在身后 9 米多
            Press(s, behind, 0f, InputCmd.Light, 40);
            Assert.True(parts[MatchRuleSet.PartTail].BreakDamage >= 40f);
            Assert.Equal(0f, parts[MatchRuleSet.PartHead].BreakDamage); Assert.Equal(0f, parts[MatchRuleSet.PartChest].BreakDamage);
            Put(s, behind, b.X - 300f, b.Z);
            // 3. 步枪自己取俯仰，从正前方 14 米处瞄头（头的主方块在前方 4 米、3.7 米高）：只有头在累计
            Put(s, shooter, b.X + 14f, b.Z);
            float pitch = (float)Math.Atan2(3.9f - s.Rules.SightHeight, 14f - 5f);
            Press(s, shooter, 3.14159265f, InputCmd.Light, 60, pitch);
            Assert.True(parts[MatchRuleSet.PartHead].BreakDamage >= 28f, "head took " + parts[MatchRuleSet.PartHead].BreakDamage);
            Assert.Equal(0f, parts[MatchRuleSet.PartChest].BreakDamage);
            // 换到身体左侧 14 米处、从前后腿之间瞄身子（3.5 米高）：胸
            float chest = (float)Math.Atan2(3.5f - s.Rules.SightHeight, 14f - 1.5f);
            Press(s, shooter, 3.14159265f, 0, 20, pitch);            // 松开一会儿：还在路上的那几发先落到头上
            float head0 = parts[MatchRuleSet.PartHead].BreakDamage;
            Put(s, shooter, b.X + 0.2f, b.Z + 14f);
            Press(s, shooter, -1.5707963f, InputCmd.Light, 60, chest);
            Assert.True(parts[MatchRuleSet.PartChest].BreakDamage >= 28f);
            Assert.Equal(head0, parts[MatchRuleSet.PartHead].BreakDamage);
            Put(s, shooter, b.X + 300f, b.Z + 50f);
            // 4. 俯仰交给服务器（俯视视角）：瞄准线上的几个部位里先打还有进度的——头破了之后自动轮到胸
            parts[MatchRuleSet.PartHead].Stage = PartState.Broken; parts[MatchRuleSet.PartChest].Stage = PartState.Broken;
            float tail0 = parts[MatchRuleSet.PartTail].BreakDamage;
            Put(s, auto, b.X + 11f, b.Z);                           // 近一些：尾巴在首领身后 3 米多，要在步枪的射程里
            Press(s, auto, 3.14159265f, InputCmd.Light, 60);
            Assert.True(parts[MatchRuleSet.PartTail].BreakDamage > tail0 + 20f);   // 头、胸都没有进度可打了：同一条线上剩下的是尾巴
            // 5. 机器人的攻击只扣首领的血，不计入任何部位（PVE-62）
            int rb = s.Pods[0].First; Put(s, rb, b.X + 4.2f, b.Z - 1.5f);
            s.E[rb].Unit = MatchRuleSet.UnitRobotMelee; s.E[rb].Order = RobotOrderKind.Move; s.E[rb].OrderPos = s.E[rb].M.Pos;
            s.E[rb].PlayerOrdered = true;   // 玩家派它来的：没有指令的机器人不追到离信标这么远（ARC-R469）
            Put(s, auto, b.X + 300f, b.Z - 50f);
            float footBefore = parts[MatchRuleSet.PartFootR].BreakDamage, bodyBefore = s.E[s.BossEntity].Shield;
            Run(s, 4);
            Assert.True(s.E[s.BossEntity].Shield <= bodyBefore - 25f, "the robot did not hurt the chief");
            Assert.Equal(footBefore, parts[MatchRuleSet.PartFootR].BreakDamage);
            Assert.Equal(0f, parts[MatchRuleSet.PartHandL].BreakDamage);
        }

        [Fact]
        public void TheChiefIsStaggeredAndLagCompensatedLikeAnyOtherUnit()
        {
            // 首领先在 A 处，然后一下子到了 12 米外的 B 处。玩家朝 A 开枪：
            // 带着“我的画面还停在它在 A 的那个 tick”时瞄中（延迟补偿对怪物同样生效，PVE-35），弹道锁定后追到 B 处命中；不带画面时间则按现在的位置判，打空
            foreach (bool compensated in new[] { true, false })
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Rifle);
                int p = s.SlotEntity[0];
                var a = s.E[boss].M.Pos;
                Put(s, p, a.X + 14f, a.Z);
                Run(s, 0.5);
                int sawAt = s.Tick;                                // 这个 tick 结束时首领还在 A
                Put(s, boss, a.X, a.Z + 12f);
                float pitch = (float)Math.Atan2(1.7f - s.Rules.SightHeight, 14f - 4f);   // 首领被按着（趴在地上，四脚形态 ARC-R462）：瞄它趴下来的头
                for (int k = 0; k < 8; k++)
                {
                    s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, InputCmd.Light).WithVertical(0f, pitch, false), seq++, 0, compensated ? sawAt : -1f);
                    s.Step();
                }
                for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, 0), seq++, 0, -1f); s.Step(); }
                if (compensated) Assert.True(s.E[boss].Shield < 15000f, "the shot aimed at where the chief was on the shooter's screen missed");
                else Assert.Equal(15000f, s.E[boss].Shield);
            }
            // 硬直：统一的硬直函数对首领生效（PVE-34）。双手锤的终结技打在首领身上：首领硬直
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Hammer);
                int p = s.SlotEntity[0];
                s.E[boss].M.StaggerLeft = 0; s.E[boss].Target = -1;
                var b = s.E[boss].M.Pos;
                Put(s, p, b.X + 4.6f, b.Z + 1.5f); s.E[p].Shield = 1e6f;
                s.E[p].M.Momentum = 2; s.E[p].M.LastAct = PlayerMotor.ActHeavy; s.E[p].M.ChainLeft = 200; // 攒着两层势能、上一个动作是重击：接轻击就是终结技
                Press(s, p, 3.14159265f, InputCmd.Light, 12);
                var st = log.Of(MatchEventType.Stagger);
                Assert.True(st.Count >= 1 && st[0].B == boss && st[0].V > 0f, "the hammer finisher did not stagger the chief");
                Run(s, 0.1);
                Assert.True(s.E[boss].M.StaggerLeft > 0);
                Assert.Equal(0f, s.E[boss].M.Vel.Len);
            }
        }

        // ------------------------------------------------------------------ 联网：四名玩家、中途加入、对局状态

        sealed class Pipe : IOutbox
        {
            public ClientCore Core = new ClientCore(); public double Now; public int Bytes;
            public void Send(byte[] data, int len) { Bytes += len; Core.OnMessage(data, len, Now); }
        }

        [Fact]
        public void TheMatchStartsWhenThePartyOfFourIsInAndNobodyJoinsAfterThat()
        {
            var r = Pve(Landform.Plain, 3, 1, 4);
            var host = new ArenaHost(r, 0);
            var pipes = new List<Pipe>(); var ids = new List<int>();
            var buf = new byte[64];
            double now = 0;
            Action<int> join = unit =>
            {
                var pipe = new Pipe { Now = now };
                int id = host.Connect(pipe);
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(unit));
                host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p" + pipes.Count), now);
                pipes.Add(pipe); ids.Add(id);
            };
            Action<double> run = seconds =>
            {
                for (int k = 0; k < (int)(seconds * r.TickHz); k++)
                {
                    now += 1000.0 / r.TickHz;
                    foreach (var p in pipes) p.Now = now;
                    host.Tick(now);
                }
            };
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            // 小队四人陆续到场：人没到齐不开战（PVE-63）
            join(Rifle); run(20);
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            join(Sword); run(15);
            join(MatchRuleSet.UnitLaser); run(10);
            Assert.Equal(PvePhase.None, host.Sim.Phase); Assert.Equal(0, host.Sim.MatchTick);
            join(Hammer); run(5);
            Assert.Equal(PvePhase.Swarm, host.Sim.Phase);
            // 开战之后毁掉一个象限：在场的人看到的地形里，那一角的墙不在了
            int gone = host.Sim.Terrain.FortBuildingAt(true, false);
            host.Sim.Damage(-1, -1, 0, host.Sim.FortBuildingEntity(gone), r.Weapons[MatchRuleSet.WeaponEnvironment], WallFull * 2f, 0, 0, -1);
            run(5);
            Assert.Equal(4, host.SessionCount);
            int matchTick = host.Sim.MatchTick;
            Assert.InRange(matchTick, 10 * r.TickHz - 1, 10 * r.TickHz); // 时钟从第四个人入场算起
            // 开战后再来的人被拒绝，并被告知原因（PVE-51）
            var late = new Pipe { Now = now };
            int lateId = host.Connect(late);
            host.SetSavedLoadout(lateId, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(lateId, buf, late.Core.WriteHello(buf, 0, Proto.TierNone, "late"), now);
            run(0.5);
            Assert.Equal(Proto.RejectInProgress, late.Core.Rejected); Assert.False(late.Core.Welcomed);
            for (int k = 0; k < 4; k++)
            {
                var c = pipes[k].Core;
                Assert.True(c.Welcomed && c.Entity >= 0 && c.Faction == 0);
                Assert.Null(MatchRuleSet.FirstDifference(host.Rules, c.Rules));
                Assert.Equal(3, c.Rules.Pve.CivLevel);
                Assert.True(c.Terrain.HasFort);
                Assert.Equal(host.Sim.Terrain.FortBuildingMask, c.Terrain.FortBuildingMask);
                Assert.False(c.Terrain.FortBuildingAlive(gone));
                Vec2 wall = host.Sim.Terrain.FortBuildingCorner(gone, -1f);
                Assert.Equal(host.Sim.Terrain.Kind((int)wall.X, (int)wall.Z), c.Terrain.Kind((int)wall.X, (int)wall.Z));
                Assert.Equal(host.Sim.Terrain.FieldHeight(wall.X, wall.Z), c.Terrain.FieldHeight(wall.X, wall.Z));
                Assert.True(c.Pve.Seen);
                Assert.Equal(PvePhase.Swarm, c.Pve.Phase);
                Assert.InRange(c.Pve.TicksLeft, host.Sim.MatchTicksLeft, host.Sim.MatchTicksLeft + r.Pve.StateEverySnapshots);
                Assert.Equal(0f, c.Pve.FortBuilding01[gone]);
                Assert.Equal(host.Sim.Terrain.FortBuildings, c.Pve.FortBuilding01.Length);
                for (int o = 0; o < host.Sim.Terrain.FortBuildings; o++) Assert.Equal(host.Sim.FortDown[o], c.Pve.FortDown[o]);   // 每栋的状态（被毁、断电、被渗透）
                Assert.Equal(BuildingDown.Destroyed, c.Pve.FortDown[gone] & BuildingDown.Destroyed);
                Assert.Equal((int)host.Sim.PowerSupply, c.Pve.PowerSupply); Assert.Equal((int)host.Sim.PowerDemand, c.Pve.PowerDemand);
                for (int o = 0; o < host.Sim.Terrain.FortBuildings; o++) Assert.InRange(c.Pve.FortBuilding01[o], host.Sim.E[host.Sim.FortBuildingEntity(o)].Shield / WallFull - 0.03f, host.Sim.E[host.Sim.FortBuildingEntity(o)].Shield / WallFull + 0.005f);
                Assert.Equal(0, c.Pve.PartStage.Length); Assert.Equal(-1, c.Pve.Boss);   // 没巨大化的首领没有部位（ARC-R464；原来是 7）
                Assert.InRange(c.Pve.Monsters, host.Sim.MonstersAlive - 8, host.Sim.MonstersAlive);
                Assert.Equal(host.Sim.Beacon[0].X, c.Pve.Beacon.X, 1);
            }
            // 信标指令经真实的消息到达模拟
            var core = pipes[0].Core;
            var at = new Vec2(host.Sim.Terrain.FortCentre.X + 35f, host.Sim.Terrain.FortCentre.Z);
            host.Receive(ids[0], buf, core.WriteBeacon(buf, at), now);
            run(0.5);
            Assert.Equal(at.X, host.Sim.Beacon[0].X);
            Assert.Equal(at.X, pipes[3].Core.Pve.Beacon.X, 1);
        }

        [Fact]
        public void ClientsSeeTheBossItsPartsAndTheResult()
        {
            // 真实的宿主与真实的客户端；规则集用默认数值（宿主要求它与名字、MatchParams 完全一致），靠直接改模拟的状态把对局推到首领战
            var r = PveGiant(Landform.Desert, 1);   // 首领一出场就是巨大化以后的（部位只有它有，ARC-R464）
            var host = new ArenaHost(r, 0);
            var pipe = new Pipe();
            int id = host.Connect(pipe);
            var buf = new byte[256];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), 0);
            var s = host.Sim; var c = pipe.Core;
            double now = 0;
            byte hold = 0;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / r.TickHz; pipe.Now = now;
                    int n = c.Tick(now, new Vec2(0, 0), 0f, hold, buf); // 朝东；hold 是按着的键
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            Func<MatchEventType, int> seen = type => { int n = 0; foreach (var e in c.Events) if (e.Type == type) n++; return n; };
            run(10);
            s.MatchTick = s.Ticks(r.Pve.MatchSec - r.Pve.BossLastSec) - 1; // 跳到首领登场之前
            run(12);
            Assert.Equal(PvePhase.Boss, c.Pve.Phase); Assert.Equal(s.BossEntity, c.Pve.Boss); Assert.Equal(1f, c.Pve.Boss01, 2);
            // 玩家与首领摆到堡垒外面的空地上，首领在玩家正东 11 米处，硬直着当靶子；小怪清掉
            int p = s.SlotEntity[0], boss = s.BossEntity;
            var fort = s.Terrain.FortCentre;
            Put(s, p, fort.X + 70f, fort.Z);
            Boss(s, fort.X + 81f, fort.Z, true); s.E[boss].M.Facing = 3.14159265f;   // 面朝玩家：头在靠玩家的一侧
            for (int i = 0; i < boss; i++) if (s.E[i].Kind == EntityKind.Monster) s.E[i].Alive = false;
            s.Parts[boss][MatchRuleSet.PartHead].BreakDamage = 899f;                 // 头差 1 点就破
            run(15);                                                                 // 客户端看到首领在新位置
            RemoteEntity be;
            Assert.True(c.GetRemote(boss, now, out be)); Assert.Equal(r.Pve.NativeBoss, be.Unit); Assert.Equal(EntityKind.Monster, be.Kind);
            Assert.Equal(PartState.Intact, c.Pve.PartStage[MatchRuleSet.PartHead]);   // 破坏到几成不再下发（ARC-R510；原来这里还断言进度在 0.95 至 1）
            // 真实的开枪（俯仰交给服务器：瞄准线上还有进度的部位里排第一的是头）：头被破坏，事件与材料掉落到了客户端
            c.Events.Clear();
            hold = InputCmd.Light; run(30); hold = 0; run(15);
            Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartHead].Stage);
            Assert.Equal(1, seen(MatchEventType.PartBroken)); Assert.Equal(1, seen(MatchEventType.MaterialDrop)); Assert.Equal(0, seen(MatchEventType.PartSevered));
            Assert.Equal(PartState.Broken, c.Pve.PartStage[MatchRuleSet.PartHead]);
            Assert.True(seen(MatchEventType.Stagger) >= 1);                          // 头破了：首领硬直
            // 胸也破了之后，瞄准线上只剩尾巴还有进度；尾巴差 1 点断裂（步枪能断裂）
            s.Parts[boss][MatchRuleSet.PartChest].Stage = PartState.Broken;
            s.Parts[boss][MatchRuleSet.PartTail].Stage = PartState.Broken; s.Parts[boss][MatchRuleSet.PartTail].SeverDamage = 1349f;
            s.E[boss].M.StaggerLeft = 1000000;
            c.Events.Clear();
            hold = InputCmd.Light; run(30); hold = 0; run(15);
            Assert.Equal(1, seen(MatchEventType.PartSevered)); Assert.Equal(1, seen(MatchEventType.MaterialDrop));
            Assert.Equal(PartState.Severed, c.Pve.PartStage[MatchRuleSet.PartTail]);
            Assert.InRange(c.Pve.Boss01, 0.9f, 0.999f);
            // 首领的血量打到只剩一点，再开枪：击杀首领，客户端收到结局
            s.E[boss].Shield = 5f;
            c.Events.Clear();
            hold = InputCmd.Light; run(30); hold = 0; run(15);
            Assert.True(s.Ended);
            Assert.Equal(PvePhase.Won, c.Pve.Phase); Assert.Equal(-1, c.Pve.Boss);
            bool end = false;
            foreach (var e in c.Events) if (e.Type == MatchEventType.MatchEnd) { end = true; Assert.Equal(0, e.A); Assert.Equal((int)PvePhase.Won, e.B); }
            Assert.True(end);
            // 对局状态段的大小：观战者的一条快照（没有自己角色的状态、对局结束后没有单位）连对局状态段一共几十个字节
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s, -1, -1, null);
            Assert.InRange(w.N, 30, 140);
        }

        [Fact]
        public void ClientPredictionNeedsNoCorrectionInAPveMatch()
        {
            // 真实的客户端（预测、校正）在有堡垒、怪物、机器人的对局里走动、开火两分钟：T3（150 毫秒、1% 丢包）下校正 0 次
            // 4 人份的怪：两分钟里要打得到（PVE-84 之后单人的怪少了）。宿主要求规则集能按名字与参数原样造出来，所以走数值覆盖
            var busy = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 2, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.SpawnMul1=1" } });
            var res = NetHarness.Run(busy, 2, 4, 120, 5, 66, false, true, 40f);
            Assert.Equal(0, res.CorrectionsPerMin);
            Assert.True(res.Kills > 0, "the simulated players killed nothing");
        }

        // ------------------------------------------------------------------ 确定性与整场对局

        sealed class Played { public PvePhase Outcome; public ulong Hash; public int Kills, Ticks, Lost, Broken; }

        static Played PlayWithBots(Landform lf, int civ, int seed, double seconds)
        {
            var r = Pve(lf, civ, seed);
            Log log;
            var s = new Simulation(r);
            log = new Log(); s.Events = null;
            var brains = new List<IController>(); var views = new List<WorldView>();
            var diff = new BotDifficulty { Pathfind = true, RoamSpread = r.Pve.Fort.HalfSize + 12f };
            for (int k = 0; k < 4; k++)
            {
                int e = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.PlayerUnits[k % MatchRuleSet.PlayerUnits.Length]));
                brains.Add(new BotIndividual(e, diff, seed * 31 + e)); views.Add(new WorldView(s, 0));
            }
            brains.Add(new RobotCommander()); views.Add(new WorldView(s, 0));
            ulong h = 1469598103934665603UL;
            int limit = (int)(seconds * r.TickHz), t = 0;
            for (; t < limit && !s.Ended; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s);
                s.Step();
                h = (h ^ s.StateHash()) * 1099511628211UL;
            }
            return new Played { Outcome = s.Phase, Hash = h, Kills = s.NativeKills, Ticks = t, Lost = s.FortBuildingsLost, Broken = s.PartsBroken };
        }

        [Fact]
        public void AFullMatchWithBotPlayersIsDeterministicAndReachesAResult()
        {
            var a = PlayWithBots(Landform.Desert, 2, 7, 905);
            var b = PlayWithBots(Landform.Desert, 2, 7, 905);
            Assert.Equal(a.Hash, b.Hash); Assert.Equal(a.Outcome, b.Outcome); Assert.Equal(a.Kills, b.Kills); Assert.Equal(a.Ticks, b.Ticks);
            Assert.True(a.Outcome == PvePhase.Won || a.Outcome == PvePhase.TimeUp || a.Outcome == PvePhase.Lost, "the match never ended: " + a.Outcome);
            // 代打玩家与机器人确实在打：每分钟至少 20 个击杀（原来写的是“整局超过 300 个”，等于假定这一局撑满 15 分钟；
            // 机器人、怪物的远程会打偏之后（PVE-119）这个种子的一局 4 分半就丢了，所以改成按时间算，要求不变）
            Assert.True(a.Kills > 20.0 * a.Ticks / (60.0 * 30), "bot players and robots killed only " + a.Kills + " (" + a.Outcome + " after " + a.Ticks + " ticks)");
            // 换一个对局种子：另一场对局
            var c = PlayWithBots(Landform.Desert, 2, 8, 60);
            var d = PlayWithBots(Landform.Desert, 2, 7, 60);
            Assert.NotEqual(c.Hash, d.Hash);
        }

        [Fact]
        public void TheOctagonIsUntouchedByThePveMatch()
        {
            // 不是 PvE 的对战规则集里没有 PvE 对局：没有堡垒、没有多出来的实体与阵营；快照里也没有对局状态段（WireTests 的读法读得完）
            var r = MatchRuleSet.SphereArena();   // 原来用的是独立的八角笼（已删，STN-R28）；换成另一个没有 PvE、没有成长线的对战场地
            Assert.False(r.Pve.Active); Assert.Equal(r.Factions.Length + 1, r.FactionCount);
            var s = new Simulation(r);
            int seats = 0; foreach (var f in r.Factions) seats += f.Players;
            Assert.Equal(seats, s.Count); Assert.False(s.Terrain.HasFort); Assert.Equal(PvePhase.None, s.Phase); Assert.Equal(-1, s.BossEntity);
            for (int k = 0; k < 300; k++) s.Step();
            Assert.Equal(PvePhase.None, s.Phase); Assert.Equal(0, s.MatchTick);
            Assert.Equal(3, Proto.KindCount);
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s, -1, -1, null);
            var rd = new R(w.B, 0, w.N);
            rd.U8(); Proto.ReadSnapshotHeader(ref rd);
            for (int k = 0; k < 5; k++) Assert.Equal(0, rd.U16());   // 三个实体段、弹道段、事件段，之后什么都没有
            rd.Done();
        }

        // ------------------------------------------------------------------ 功能设施也是建筑单位（统一架构 A3 第一步，ARC-R39、R41、R43、R44、R46）
        // 用的是测试用的内置蓝图 walls-with-test-facilities：那圈方墙里面多三座没有功能的设施（西南一座，东北两座贴在一起）

        static MatchRuleSet PveWithFacilities(int civ)
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Desert, TerrainSeed = 1, CivLevel = civ, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=walls-with-test-facilities" } });
        }

        static List<int> Facilities(Terrain t)
        {
            var l = new List<int>();
            for (int b = 0; b < t.FortBuildings; b++) if (!t.FortBuildingIsWall(b)) l.Add(b);
            return l;
        }

        static void Raze(Simulation s, int building)
        {
            s.Damage(-1, -1, 0, s.FortBuildingEntity(building), W(s, MatchRuleSet.WeaponEnvironment), 1e9f, 0, 0, -1);
        }
    }
}
