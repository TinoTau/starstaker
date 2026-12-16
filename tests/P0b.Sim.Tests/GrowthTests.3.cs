// GrowthTests 的第 3 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：ARobotWithTheFlightEnhancementJumpsAcrossWaterAndOneWithoutNeverJumps、AnExplosionDamagesHostileFortressWallsByItsFixedDamageAndATriMineByThreePercent、ARobotOrderedByAPlayerAcrossASeaItCannotJumpHopsOnTheSpotOnce、NobodyStartsWithEquipmentAttributesOrASecondaryUntilTheyWearSomething、TheGrowthStateTravelsInTheSnapshotAndTheClientReadsBackWhatTheServerHas、TwoRunsOfTheSameMatchWithGrowthAreIdentical
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class GrowthTests
    {
        [Fact]
        public void ARobotWithTheFlightEnhancementJumpsAcrossWaterAndOneWithoutNeverJumps()
        {
            // PVE-132（用户 2026-12-11）：机器人的滞空强化“就是玩家的跳跃滞空，也就是失重效果，在群岛里可以利用失重跳到另一个岛，而不是必须飞行”
            Func<string, Simulation> world = enhance =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Archipelago, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pods.PodEnhance=" + enhance, "Pods.ProduceEverySec=0.05" } });
                r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f;
                var sim = new Simulation(r);
                int pl = sim.JoinPlayer(0, Rifle);
                for (int k = 0; k < 8 * r.TickHz; k++) { sim.E[pl].Shield = 300f; sim.Step(); }
                return sim;
            };
            var probe = world("flight8");
            var rules = probe.Rules;
            // 跳跃的物理和玩家同一套：0 级在空中 0.63 秒；6 级重力只剩四成，在空中 1.58 秒；8 级 3.16 秒
            Assert.Equal(0.632f, rules.JumpAirSec(0), 2); Assert.Equal(1.581f, rules.JumpAirSec(6), 2);
            float speed = rules.Units[MatchRuleSet.UnitRobotMelee].Speed;
            float reach6 = speed * rules.JumpAirSec(8), reach0 = speed * rules.JumpAirSec(0); // 8 级跳得到 15.8 米
            // 群岛开局涨潮，岛与岛隔着一两百米，谁也跳不过去；退潮途中（第 5 到第 10 分钟）水面变窄。
            // 找一个时刻和一处地方：沿 X 方向，一块陆地、接着一段水（中间有过不去的深水；整段比 0 级跳得过的宽、比 8 级跳得过的窄）、对岸又是陆地
            float ax = -1f, az = -1f, width = 0f; int atTick = -1;
            Func<Simulation, bool> find = sim =>
            {
                var t = sim.Terrain;
                Func<float, float, bool> land = (x, z) => t.WaterDepth(x, z) <= rules.ShallowWaterDepth && !t.Steep(x, z) && !t.CircleBlocked(0, x, z, 0.8f);
                for (float z = 10f; z < rules.ArenaSize - 10f; z += 1f)
                {
                    float shore = -1f; bool deep = false;
                    for (float x = 10f; x < rules.ArenaSize - 10f; x += 0.5f)
                    {
                        bool wet = t.WaterDepth(x, z) > rules.ShallowWaterDepth;
                        if (!wet)
                        {
                            float w = shore > 0f ? x - shore : 0f;
                            if (deep && w > reach0 + 1.5f && w < reach6 - 2.5f && land(shore - 0.5f, z) && land(shore - 2f, z) && land(x, z) && land(x + 2f, z)) { ax = shore - 0.5f; az = z; width = w + 0.5f; return true; }
                            shore = land(x, z) ? x + 0.5f : -1f; deep = false;
                        }
                        else if (t.WaterDepth(x, z) > rules.DeepWaterDepth) deep = true;
                    }
                }
                return false;
            };
            for (float minute = 5.5f; minute <= 9.5f && atTick < 0; minute += 0.5f)
            {
                probe.MatchTick = probe.Ticks(minute * 60f);
                probe.Step();
                if (find(probe)) atTick = probe.MatchTick;
            }
            Assert.True(atTick > 0, "no water gap of a suitable width at any point of the ebb tide");
            Func<string, Simulation> at = enhance => { var sim = world(enhance); sim.MatchTick = atTick - 1; sim.Step(); return sim; };
            var s = at("flight8");
            Func<Simulation, int> robotOf = sim => { for (int i = 0; i < sim.Count; i++) if (sim.E[i].Kind == EntityKind.Robot && sim.E[i].Alive && sim.E[i].Deployed && sim.E[i].Unit == MatchRuleSet.UnitRobotMelee) return i; return -1; };
            Func<Simulation, float> cross = sim =>
            {
                int rb = robotOf(sim);
                Assert.True(rb >= 0, "no robot on the field");
                sim.E[rb].M.Pos = new Vec2(ax - 1f, az); sim.E[rb].M.Y = sim.Terrain.FieldHeight(ax - 1f, az); sim.E[rb].M.Vel = new Vec2(0, 0);
                sim.SubmitRobotOrder(0, rb, RobotOrderKind.Move, new Vec2(ax + width + 2f, az), new Vec2(0, 0), -1);
                float top = 0f; var jl = new Log(); sim.Events = jl;
                for (int k = 0; k < 12 * sim.Rules.TickHz; k++) { sim.Step(); top = Math.Max(top, sim.E[rb].M.Y - sim.Terrain.WaterLevel); }
                lastJumps = jl.Count(MatchEventType.RobotJumped);
                Assert.True(sim.Terrain.WaterDepth(sim.E[rb].M.Pos.X, sim.E[rb].M.Pos.Z) <= sim.Rules.DeepWaterDepth, "the robot ended up in deep water at x " + sim.E[rb].M.Pos.X);
                lastTop = top;
                return sim.E[rb].M.Pos.X;
            };
            // 8 级滞空：跳过去了，落在对岸的陆地上；途中离开过水面
            float x6 = cross(s);
            Assert.True(x6 > ax + width, "the robot with flight 8 did not cross a " + width + " m gap (reach " + reach6 + "): x " + x6 + ", far shore at " + (ax + width));
            Assert.True(lastTop > 0.5f, "the robot never left the ground: highest " + lastTop + " m above the water; jumps " + lastJumps + "; gap " + width + " at x " + ax + " z " + az + "; ended x " + x6);
            Assert.Equal(1, lastJumps);
            // 没有滞空强化：不会跳（这处水湾绕陆路也走得到对岸，所以不比位置，只看它一直在地面上）
            cross(at("speed1"));
            Assert.Equal(0, lastJumps); Assert.True(lastTop < 1f, "a robot without the flight enhancement left the ground: " + lastTop);
            // 滞空 1 级：这段水比它跳得到的宽，不跳，不会跳进水里（cross 里已经检查它没有落在深水里）
            float reach1 = speed * rules.JumpAirSec(1);
            Assert.True(width > reach1 + 1f);
            cross(at("flight1"));
            Assert.Equal(0, lastJumps);
        }
        static float lastTop; static int lastJumps;

        // EQP-70（用户 2026-12-11 15:31）：“榴弹炮爆炸也应该能炸敌方的墙，按固定伤害来算”；SQD-08：三角雷按比例的伤害对建筑是 3%
        [Fact]
        public void AnExplosionDamagesHostileFortressWallsByItsFixedDamageAndATriMineByThreePercent()
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.EliteEverySec = 5e4f;
            var s = new Simulation(r);
            s.JoinPlayer(0, Rifle);
            for (int k = 0; k < 5; k++) s.Step();
            var t = s.Terrain;
            Assert.True(t.HasFort);
            int near = s.Terrain.FortBuildingAt(false, false), far = s.Terrain.FortBuildingAt(true, true);   // 西南角下层；东北角下层
            int ne = s.FortBuildingEntity(near), fe = s.FortBuildingEntity(far);
            float full = s.MaxShieldOf(ne);
            for (int k = 0; k < s.Terrain.FortBuildings; k++) s.E[s.FortBuildingEntity(k)].Shield = s.MaxShieldOf(s.FortBuildingEntity(k));
            Vec2 at = t.FortBuildingCorner(near, 0.5f); float y = t.FortBase + 0.5f;
            var grenade = r.Weapons[MatchRuleSet.WeaponGrenade]; var mine = r.Weapons[MatchRuleSet.WeaponTriMine];
            int enemy = r.WildFaction, own = r.Pve.Defenders;
            // 自己人的爆炸：墙没事
            s.BlastAt(0, -1, own, 0, grenade, grenade.Damage, 3f, 0, 0, at, y);
            Assert.Equal(full, s.E[ne].Shield);
            // 敌方的榴弹：炸到的那一角吃固定伤害，一次；对角的墙没事
            s.BlastAt(0, -1, enemy, 0, grenade, grenade.Damage, 3f, 0, 0, at, y);
            Assert.Equal(full - grenade.Damage, s.E[ne].Shield, 1);
            Assert.Equal(s.MaxShieldOf(fe), s.E[fe].Shield);
            // 炸在墙够不着的地方：没事
            s.BlastAt(0, -1, enemy, 0, grenade, grenade.Damage, 3f, 0, 0, t.FortBuildingCorner(near, 6f), y);
            Assert.Equal(full - grenade.Damage, s.E[ne].Shield, 1);
            // 敌方的三角雷：按比例的伤害对建筑是 3%
            s.E[ne].Shield = full;
            s.BlastAt(0, -1, enemy, 0, mine, 0f, mine.BlastRadius, 0, 0, at, y);
            Assert.Equal(full * 0.97f, s.E[ne].Shield, 1);
        }


        // PVE-137（用户 2026-12-11）：“机器人涨潮不过海，如果玩家指挥机器人去跳海，就应该让机器人原地起跳落下，提醒用户这个距离跳不过去”；
        // 15:29 改：“机器人跳不过去不需要提醒，原地降落本身就很滑稽，提醒反而破坏了这种感觉”
        [Fact]
        public void ARobotOrderedByAPlayerAcrossASeaItCannotJumpHopsOnTheSpotOnce()
        {
            Func<string, Simulation> world = enhance =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Archipelago, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pods.PodEnhance=" + enhance, "Pods.ProduceEverySec=0.05" } });
                r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f;
                var sim = new Simulation(r);
                int pl = sim.JoinPlayer(0, Rifle);
                for (int k = 0; k < 8 * r.TickHz; k++) { sim.E[pl].Shield = 300f; sim.Step(); }
                return sim;
            };
            var s = world("flight9");
            var t = s.Terrain; var rules = s.Rules;
            int rb = -1;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Deployed && s.E[i].Unit == MatchRuleSet.UnitRobotMelee) { rb = i; break; }
            Assert.True(rb >= 0, "no robot on the field");
            float speed = rules.Units[MatchRuleSet.UnitRobotMelee].Speed, reach = speed * rules.JumpAirSec(9);
            // 涨潮：从机器人所在的岛往四个方向找岸，要岸外是比一跳宽得多的海（一路没有落脚的地方）
            Vec2 home = s.E[rb].M.Pos, shoreAt = home, far = home; bool found = false;
            foreach (var dir in new[] { new Vec2(1, 0), new Vec2(-1, 0), new Vec2(0, 1), new Vec2(0, -1) })
            {
                for (float d = 0f; d < 200f && !found; d += 0.5f)
                {
                    Vec2 q = home + dir * d;
                    if (t.WaterDepth(q.X, q.Z) <= 0f) continue;
                    bool open = true;
                    for (float w = 3f; w <= reach + 15f && open; w += 0.5f)
                    {
                        Vec2 o = q + dir * w;
                        if (o.X < 5f || o.Z < 5f || o.X > rules.ArenaSize - 5f || o.Z > rules.ArenaSize - 5f || t.WaterDepth(o.X, o.Z) <= rules.ShallowWaterDepth) open = false;
                    }
                    if (!open) break;
                    found = true; shoreAt = home + dir * (d - 1f); far = q + dir * (reach + 12f);
                }
                if (found) break;
            }
            Assert.True(found, "no shore facing open sea around the robot at " + home.X + ", " + home.Z);
            s.E[rb].M.Pos = shoreAt; s.E[rb].M.Y = t.FieldHeight(shoreAt.X, shoreAt.Z); s.E[rb].M.Vel = new Vec2(0, 0);
            var log = new Log(); s.Events = log;
            s.SubmitPlayerRobotOrder(0, rb, RobotOrderKind.Move, far, -1);
            float top = 0f, startY = 0f; Vec2 hopAt = new Vec2(0, 0); bool hopped = false;
            for (int k = 0; k < 40 * rules.TickHz; k++)
            {
                s.Step();
                if (!hopped && log.Count(MatchEventType.RobotJumpTooFar) > 0) { hopped = true; hopAt = s.E[rb].M.Pos; startY = s.E[rb].M.Y; }
                if (hopped) top = Math.Max(top, s.E[rb].M.Y - startY);
            }
            // 原地跳了一下：只一次，离了地，落回原处（没有跳进海里），没有真的起跳过海
            Assert.Equal(1, log.Count(MatchEventType.RobotJumpTooFar));
            Assert.Equal(0, log.Count(MatchEventType.RobotJumped));
            Assert.True(top > 0.5f, "the robot never left the ground: " + top);
            Assert.True((s.E[rb].M.Pos - hopAt).Len < 1.5f, "the robot did not come down where it took off: " + (s.E[rb].M.Pos - hopAt).Len + " m away");
            Assert.True(t.WaterDepth(s.E[rb].M.Pos.X, s.E[rb].M.Pos.Z) <= rules.DeepWaterDepth);
            MatchEvent ev = default(MatchEvent); foreach (var x in log.All) if (x.Type == MatchEventType.RobotJumpTooFar) { ev = x; break; }
            Assert.Equal(rb, ev.A); Assert.Equal(9, ev.B);
            // 再下一次指令，再跳一次
            s.SubmitPlayerRobotOrder(0, rb, RobotOrderKind.Move, far, -1);
            for (int k = 0; k < 20 * rules.TickHz; k++) s.Step();
            Assert.Equal(2, log.Count(MatchEventType.RobotJumpTooFar));
            // 指挥 AI 下的同一条指令：不跳（留在岸边）
            var ai = world("flight9");
            ai.E[rb].M.Pos = shoreAt; ai.E[rb].M.Y = ai.Terrain.FieldHeight(shoreAt.X, shoreAt.Z);
            var aiLog = new Log(); ai.Events = aiLog;
            ai.SubmitRobotOrder(0, rb, RobotOrderKind.Move, far, far, -1);
            for (int k = 0; k < 40 * rules.TickHz; k++) ai.Step();
            Assert.Equal(0, aiLog.Count(MatchEventType.RobotJumpTooFar));
        }


        [Fact]
        public void NobodyStartsWithEquipmentAttributesOrASecondaryUntilTheyWearSomething() // EQP-60
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, Rifle); int q = s.SlotOf[p];
            Assert.Equal(-1, s.SecKind[q]); Assert.Null(s.Worn[q]);
            for (int a = 0; a < Attr.Count; a++) Assert.Equal(0, s.Attrs[q][a]);
            // 规则集里已经没有“开局属性、副武器、套装件数”的数值覆盖：写了就报错，不会悄悄不起作用
            foreach (string gone in new[] { "Equip.StartShield=3", "Growth.DefaultSecondary=1", "Growth.SetA=2" })
                Assert.ThrowsAny<Exception>(() => MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, Tuning = new[] { gone } }));
        }

        [Fact]
        public void TheGrowthStateTravelsInTheSnapshotAndTheClientReadsBackWhatTheServerHas()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Barrier, 3, 2);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Press(s, p, InputCmd.Secondary);
            s.Carry[q][Rog.Track] = true;
            s.Pickups[s.PickupCount++] = new Pickup { Pos = new Vec2(s.E[p].M.Pos.X + 20f, s.E[p].M.Pos.Z), Dim = 1, DieTick = s.Tick + 3000 };
            s.MaterialsOf[q][MatchRuleSet.MatCore] = 7;
            while (s.Tick % r.Pve.StateEverySnapshots != 0) Press(s, p, 0);
            foreach (int viewer in new[] { p, -1 })
            {
                var buf = new byte[Proto.MaxMessage];
                var w = new W(buf);
                Proto.WriteSnapshot(ref w, s, viewer, viewer >= 0 ? 0 : -1, null);
                var rd = new R(buf, 0, w.N);
                Assert.Equal(Proto.SSnapshot, rd.U8());
                var h = Proto.ReadSnapshotHeader(ref rd, false, false, r.HasFortress);   // v83：有堡垒的局快照头里多了门的位掩码（ARC-R305）
                if (viewer >= 0) Assert.Equal(3, h.Motor.RogSpeed);
                for (int kind = 0; kind < Proto.KindCount; kind++) { int n = rd.U16(); for (int k = 0; k < n; k++) { int id; Proto.ReadEntity(ref rd, r.ArenaSize, (EntityKind)kind, out id); } }
                int pn = rd.U16(); for (int k = 0; k < pn; k++) Proto.ReadProjectile(ref rd, r.ArenaSize);
                Assert.Equal(0, rd.U16());
                var pve = new PveView(); var g = new GrowthView();
                Assert.True(Proto.ReadPve(ref rd, r.ArenaSize, 0, ref pve));
                Proto.ReadGrowth(ref rd, r.ArenaSize, ref g);
                rd.Done();
                Assert.Equal(viewer >= 0, g.Own);
                if (viewer >= 0)
                {
                    Assert.Equal((int)SecondaryKind.Barrier, g.SecKind); Assert.Equal(0, g.Charges);
                    Assert.InRange(g.ReadyTicks, 1, 60 * 30);
                    for (int d = 0; d < Rog.Dims; d++) { Assert.Equal(3, g.Main[d]); Assert.Equal(2, g.Sec[d]); Assert.Equal(d == Rog.Track, g.Carry[d]); }
                }
                Assert.Equal(1, g.Pickups); Assert.Equal(1, g.PickupDim[0]);
                Assert.InRange(g.PickupPos[0].X, s.Pickups[0].Pos.X - 0.02f, s.Pickups[0].Pos.X + 0.02f);
                Assert.Equal(1, g.Objects);
                var o = g.Obj[0];
                Assert.Equal(SecondaryKind.Barrier, o.Kind); Assert.Equal(0, o.Faction); Assert.Equal(1f, o.Hp01);
                Assert.InRange(o.Width, s.Objects[0].Width - 0.01f, s.Objects[0].Width + 0.01f);
                Assert.InRange(o.Arc, s.Objects[0].Arc - 0.02f, s.Objects[0].Arc + 0.02f);
                Assert.InRange(o.TicksLeft, 1, 30 * 30);
                Assert.Equal(viewer >= 0 ? 7 : 0, g.Materials[MatchRuleSet.MatCore]); // 自己背包里的；观战的没有背包（协议 40，EQP-65）
            }
        }

        [Fact]
        public void TwoRunsOfTheSameMatchWithGrowthAreIdentical()
        {
            Func<ulong> run = () =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 2, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.ElementDropChance=0.5" } });
                var s = new Simulation(r);
                int p = s.JoinPlayer(0, Rifle);
                s.Equip(p, (int)SecondaryKind.Mine, 0, 0);
                uint q = 1;
                for (int k = 0; k < 60 * 30; k++)
                {
                    s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), k * 0.01f, (byte)(InputCmd.Light | (k % 200 == 0 ? InputCmd.Secondary : 0))), q++, 0, -1f);
                    if (k % 90 == 0) s.SubmitUseElement(p, k / 90 % Rog.Dims, false);
                    s.Step();
                }
                ulong h = s.StateHash();
                for (int d = 0; d < Rog.Dims; d++) h = h * 31 + s.RogMain[0][d];
                return h * 31 + (ulong)s.PickupCount * 7 + (ulong)s.ObjectCount;
            };
            Assert.Equal(run(), run());
        }
    }
}
