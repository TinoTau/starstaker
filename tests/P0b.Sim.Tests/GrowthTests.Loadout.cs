using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>装备与词条（V0.27.2，GDD-05）：合不合规、合起来是多少、穿上之后生效，以及词条与套装效果的表现有没有数对（EQP-26）。</summary>
    public partial class GrowthTests
    {
        // 五件防具：A 档 5 点两件、B 档 4 点两件、C 档 3 点一件，共 21 点；三角雷 A 套四件、B 套一件，加一条 B 套的套装项链 → 4+2
        const string Full = "helmet:A:speed2+shield3:mine-A;necklace:set:mine-B;armor:A:shield4+regen1:mine-A;gloves:B:regen4:mine-A;legs:B:chargecount4:mine-A;shoes:C:speed3:mine-B;weapon:rifle:1-1-0;sec:mine";

        [Fact]
        public void ALoadoutIsCheckedAgainstTheEquipmentRulesAndReadsBackAsItWasWritten()
        {
            var e = new EquipRules(); var g = new GrowthRules();
            var lo = Loadout.Parse(Full);
            Assert.Equal(Full, lo.ToString());
            Assert.Null(e.Check(lo, g));
            Assert.Equal(new[] { 5, 7, 5, 0, 4, 0 }, e.Totals(lo));                                   // 移速、护盾、恢复、充能速度、充能次数、滞空
            int a, b;
            e.SetPieces(lo, (int)SecondaryKind.Mine, out a, out b); Assert.Equal(4, a); Assert.Equal(2, b);   // 套装项链算一件（R004.3）
            e.SetPieces(lo, (int)SecondaryKind.Smoke, out a, out b); Assert.Equal(0, a + b);                  // 只对当前副武器的套装计件（R010.1）
            Func<string, string> why = text => e.Check(Loadout.Parse(text), g);
            Assert.Contains("exactly 5", why("helmet:A:speed2+shield2:-"));                          // A 档必须正好 5 点（R002.1）
            Assert.Contains("1 to 4", why("helmet:A:speed5:-"));                                     // 单个词条最高 4 级（R002.2）
            Assert.Contains("at most 10", why("helmet:A:shield4+speed1:-;armor:A:shield4+speed1:-;gloves:C:shield3:-")); // 单项合计最高 10 级（R002.3）
            Assert.Contains("two different attributes", why("necklace:trait:speed2+regen2:3"));      // 特性项链：1 级加 2 级（R003.1）
            Assert.Null(why("necklace:trait:speed1+regen2:3"));
            Assert.Contains("1 to 3", why("weapon:rifle:2-2-0"));                                    // 主武器自带 1 到 3 级（R005）
            Assert.Contains("two shield", why("helmet:A:shield2+shield3:-"));
            Assert.Throws<ArgumentException>(() => Loadout.Parse("hat:A:speed5:-"));
            Assert.Throws<ArgumentException>(() => Loadout.Parse("helmet:A:luck5:-"));
            Assert.Throws<ArgumentException>(() => Loadout.Parse("necklace:set:mine-C"));
        }

        [Fact]
        public void WearingALoadoutAppliesItsAffixesSetPiecesAndWeaponLevels()
        {
            Log log; int p;
            var r = WithSet(SecondaryKind.Eye, 0, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            float baseShield = r.Units[Rifle].MaxShield;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 1); Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);       // 先扔两只真眼
            Assert.Equal(2, s.ObjectCount);
            s.E[p].Shield = 10f;
            Assert.Throws<ArgumentException>(() => s.Wear(p, Loadout.Parse("helmet:A:speed5:-")));                  // 不合规的穿不上，什么都不变
            Assert.Equal(10f, s.E[p].Shield); Assert.Null(s.Worn[q]);
            s.Wear(p, Loadout.Parse(Full));
            Assert.Equal(5, s.Attrs[q][Attr.Speed]); Assert.Equal(7, s.Attrs[q][Attr.Shield]); Assert.Equal(5, s.Attrs[q][Attr.Regen]); Assert.Equal(4, s.Attrs[q][Attr.ChargeCount]);
            Assert.Equal(baseShield * 1.7f, s.MaxShieldOf(p), 2); Assert.Equal(s.MaxShieldOf(p), s.E[p].Shield);   // 护盾上限 +70%，合法切换后全满（R008.3）
            Assert.Equal((int)SecondaryKind.Mine, s.SecKind[q]);
            Assert.Equal(Trait.MineGiant | Trait.MineSplit | Trait.MineStealth, s.SecTraits[q]);                    // 4+2
            Assert.Equal(0, s.ObjectCount);                                                                          // 换了副武器：原来的真眼全部销毁（GDD-04-R015.3）
            Assert.Equal(s.SecCapacity(q), s.SecCharges[q]);                                                         // 新副武器满充能（R009.1）
            Assert.Equal(1, s.RogMain[q][Rog.Range]); Assert.Equal(1, s.RogMain[q][Rog.Speed]); Assert.Equal(0, s.RogMain[q][Rog.Track]); // 主武器自带的肉鸽等级（R005）
            // 只换别的装备：副武器的充能不动（R009.4），但场上的实体随这次切换消失（EQP-58：“切换之前的套装增益随着切换消失，副武器实体也直接消失”）；属性随之变
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);
            Wait(s, p, 1);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.2);
            int charges = s.SecCharges[q];
            Assert.Equal(1, s.ObjectCount);
            s.Wear(p, Loadout.Parse(Full.Replace("shoes:C:speed3:mine-B", "shoes:C:flight3:-")));
            Assert.Equal(charges, s.SecCharges[q]); Assert.Equal(0, s.ObjectCount);
            Assert.Equal(2, s.Attrs[q][Attr.Speed]); Assert.Equal(3, s.E[p].M.Flight);
            Assert.Equal(Trait.MineGiant | Trait.MineSplit, s.SecTraits[q]);                                         // B 套只剩项链一件：B2 没了
        }

        [Fact]
        public void GearIsSwitchedOnlyInsideTheFortressOnASixtySecondCooldownAndTheWeaponItemPicksTheWeapon()
        {
            // EQP-68：主武器、防具带出堡垒是“未充能激活”的，在野外只能放在背包里、扔在地上给别人，“必须回堡垒才能装备”
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 0, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            string why;
            var sword = Loadout.Parse("helmet:A:speed2+shield3:-;weapon:sword:0-1-0;sec:barrier");
            Vec2 inside = s.Terrain.FortCentre + new Vec2(-10f, 0f);
            Put(s, p, inside.X - 40f, inside.Z);                                                       // 堡垒外面
            Assert.False(s.CanSwitchHere(p));
            Assert.Equal(WearResult.NotInFort, s.TryWear(p, sword, out why)); Assert.Contains("inside your fortress", why);   // R008.1
            Assert.Equal(WearResult.NotInFort, s.TryWear(p, Loadout.Parse("shoes:C:flight3:-;sec:mine"), out why));          // 只换防具也不行
            Assert.Equal(Rifle, s.E[p].Unit); Assert.Null(s.Worn[q]); Assert.Equal(0, s.E[p].M.Flight);
            // ARC-R353（用户 2026-12-14）“储物箱：换装改到指挥室”：在堡垒里但不在储物箱旁，也不行；站到指挥室的储物箱旁才行
            Put(s, p, inside.X, inside.Z);
            Assert.False(s.CanSwitchHere(p));
            Put(s, p, s.Terrain.CommandBox(0).X, s.Terrain.CommandBox(0).Z);
            Assert.True(s.CanSwitchHere(p));
            Assert.Equal(WearResult.Invalid, s.TryWear(p, Loadout.Parse("helmet:A:speed5:-;weapon:rifle:1-0-0"), out why)); Assert.Contains("1 to 4", why);
            Assert.Equal(WearResult.Invalid, s.TryWear(p, Loadout.Parse("helmet:A:speed2+shield3:-;sec:mine"), out why)); Assert.Contains("need a main weapon", why); // 武器格不能空着（EQP-69）
            s.E[p].Shield = 20f; s.E[p].M.Ammo = 3;
            Assert.Equal(WearResult.Ok, s.TryWear(p, sword, out why));
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit); Assert.Equal(0, s.E[p].M.Ammo);        // 主武器换成剑：弹匣等出手状态清零
            Assert.Equal((int)SecondaryKind.Barrier, s.SecKind[q]); Assert.Equal(1, s.RogMain[q][Rog.Speed]);
            Assert.Equal(s.MaxShieldOf(p), s.E[p].Shield);
            // PvE：在堡垒里随时切换，没有冷却（EQP-58）
            Assert.Equal(WearResult.Ok, s.TryWear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"), out why));
            Assert.Equal(Rifle, s.E[p].Unit);
            // PvP：在己方安全区里换，主副武器与全部装备共享 60 秒冷却（R008.2、EQP-58）
            var arena = new Simulation(MatchRuleSet.Create("shell-arena", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.Enabled=true" } }));   // 一种有己方安全区的 PvP：壳中斗（原来用的独立八角笼已删，STN-R28；空间站的笼子里不能换装备，ARE-12）
            int a = arena.JoinPlayer(0, Rifle);
            arena.Step();
            Assert.True(arena.CanSwitchHere(a));                                                       // 刚出生：在己方安全区里
            Assert.Equal(WearResult.Ok, arena.TryWear(a, sword, out why));
            Assert.Equal(WearResult.Cooldown, arena.TryWear(a, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"), out why)); Assert.Contains("wait 60 s", why);
            Assert.Equal(MatchRuleSet.UnitSword, arena.E[a].Unit);
            for (int k = 0; k < (int)((arena.Rules.Equip.SwitchCooldownSec + 0.1f) * arena.Rules.TickHz); k++) arena.Step();
            Assert.Equal(WearResult.Ok, arena.TryWear(a, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"), out why));
            Assert.Equal(Rifle, arena.E[a].Unit);
            Assert.Equal(110, EquipRules.TestCatalogue().Length);                                       // 15 把主武器、十套各 5 件防具加 1 条项链、15 件散件、20 条特性项链
            foreach (string item in EquipRules.TestCatalogue()) Assert.Null(r.Equip.Check(Loadout.Parse(item), r.Growth));                             // 清单里每一件单独都合规
        }

        sealed class GearPipe : StarStaker.Sim.Net.IOutbox
        {
            public StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            public void Send(byte[] data, int len) { Core.OnMessage(data, len, 0); }
        }

        [Theory]
        [InlineData(2, 0)]
        [InlineData(3, 1)]
        [InlineData(4, 3)]
        public void NativesCarryRoguelikeLevelsFromCivilisationThreeOnRangeSpeedAndTracking(int civ, int level)
        {
            // PVE-110：1、2 级文明的小怪不带肉鸽等级；3 级起带，范围、速度、追踪都落在它们的武器上（与玩家同一套算法）
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 0, 0);
            r.Pve.CivLevel = civ; r.Pve.NativeLockPerLevel = 1f;                           // 每一发都锁定，免得测试看运气
            Assert.Equal(level, r.Pve.NativeRog);
            var s = Start(r, out log, out p);
            Put(s, p, s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);          // 远离堡垒：投射角色够得着墙时会去射墙
            var sling = r.Weapons[MatchRuleSet.WeaponNativeSling];
            float reach = sling.Range * r.Growth.RangeMul(level);
            int shooter = Native(s, p, Shooter, sling.Range + 4.5f, 0f, false);
            float firstAt = -1f; int shots = 0, firstTick = 0, secondTick = 0, seenId = 0;
            for (int k = 0; k < 30 * 12 && secondTick == 0; k++)
            {
                s.E[p].Shield = s.MaxShieldOf(p);
                s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step();
                for (int j = 0; j < s.ProjCount; j++)
                {
                    if (s.Proj[j].Owner != shooter || s.Proj[j].Id == seenId) continue;
                    seenId = s.Proj[j].Id; shots++;
                    Assert.Equal(level > 0 ? p : -1, s.Proj[j].Lock);                      // 追踪：弹道锁定目标
                    if (shots == 1) { firstAt = (s.E[shooter].M.Pos - s.E[p].M.Pos).Len; firstTick = s.Tick; } else if (secondTick == 0) secondTick = s.Tick;
                }
            }
            Assert.True(secondTick > 0, "the shooter never fired twice");
            Assert.InRange(firstAt, reach - 1.5f, reach + 0.01f);                          // 范围：射程按等级放大，走到够得着就开火
            Assert.InRange(secondTick - firstTick, PlayerMotor.Ticks(r.Growth.Cooldown(sling.CooldownSec, level), 30), PlayerMotor.Ticks(r.Growth.Cooldown(sling.CooldownSec, level), 30) + 2); // 速度
            // 近战的追踪是吸能：打中人，自己的护盾回来一点
            s.E[shooter].Alive = false;
            int grunt = Native(s, p, Grunt, 1.5f, 0f, false);
            s.E[grunt].Shield = 30f;
            for (int k = 0; k < 150; k++) { s.E[p].Shield = s.MaxShieldOf(p); s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }
            float claw = r.Weapons[MatchRuleSet.WeaponNativeClaw].Damage;
            if (level == 0) Assert.Equal(30f, s.E[grunt].Shield);
            else Assert.True(s.E[grunt].Shield >= 30f + claw * r.Growth.LifestealPerLevel * level - 0.01f, "no lifesteal: " + s.E[grunt].Shield);
        }

        [Fact]
        public void AClientGivesTheFiveRobotOrdersThroughTheServer()
        {
            // GDD-06-R012：移动、攻击、跟随、巡逻、维修；己方参战玩家都能下，以服务器最后收到的为准；别人的机器人指挥不动
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new GearPipe();
            int id = host.Connect(pipe);
            var buf = new byte[1024];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            int me = Outdoors.Out(host.Sim, host.GetSession(id).Entity);   // 入场在指挥室里（ARC-R350）：放到外面，机器人摆在他旁边
            var s = host.Sim;
            int robot = s.Pods[0].First;
            Put(s, robot, s.E[me].M.Pos.X + 3f, s.E[me].M.Pos.Z);
            double now = 0;
            Action<RobotOrderKind, int[], Vec2, int> order = (k, who, a, t) =>
            {
                host.Receive(id, buf, pipe.Core.WriteRobotOrder(buf, k, who, a, t), now);
                now += 1000.0 / rules.TickHz; host.Tick(now);
            };
            int other = robot + 1;
            Put(s, other, s.E[me].M.Pos.X + 5f, s.E[me].M.Pos.Z);
            Vec2 p1 = new Vec2(s.E[me].M.Pos.X + 30f, s.E[me].M.Pos.Z), p2 = new Vec2(s.E[me].M.Pos.X, s.E[me].M.Pos.Z + 30f);
            // 选中的几台（这里只选一台）听令，没选中的不动
            order(RobotOrderKind.Move, new[] { robot }, p1, -1);
            Assert.Equal(RobotOrderKind.Move, s.E[robot].Order); Assert.Equal(p1.X, s.E[robot].OrderPos.X); Assert.Equal(p1.Z, s.E[robot].OrderPos.Z);
            Assert.NotEqual(p1.X, s.E[other].OrderPos.X);
            // 不带名单：己方全部
            order(RobotOrderKind.Follow, null, p1, me);
            Assert.Equal(RobotOrderKind.Follow, s.E[robot].Order); Assert.Equal(me, s.E[robot].OrderTarget); Assert.Equal(RobotOrderKind.Follow, s.E[other].Order);
            // 巡逻：在机器人此刻所在的位置与指定的那一点之间来回（PVE-113）
            Vec2 was = s.E[robot].M.Pos;
            order(RobotOrderKind.Patrol, new[] { robot, other }, p2, -1);
            Assert.Equal(RobotOrderKind.Patrol, s.E[robot].Order); Assert.Equal(p2.X, s.E[robot].OrderPos2.X); Assert.Equal(p2.Z, s.E[robot].OrderPos2.Z);
            Assert.InRange(Vec2.DistSq(was, s.E[robot].OrderPos), 0f, 0.01f); Assert.True(Vec2.DistSq(s.E[robot].OrderPos, s.E[other].OrderPos) > 1f);
            order(RobotOrderKind.Attack, new[] { robot }, p1, s.BossEntity);
            Assert.Equal(RobotOrderKind.Attack, s.E[robot].Order); Assert.Equal(s.BossEntity, s.E[robot].OrderTarget);
            // 维修：走到指定位置（途中不作战），到了原地每秒恢复 4%（GDD-06 主动维修）
            Vec2 near = new Vec2(s.E[robot].M.Pos.X + 4f, s.E[robot].M.Pos.Z);
            s.E[robot].Shield = s.MaxShieldOf(robot) * 0.5f;
            order(RobotOrderKind.Repair, new[] { robot }, near, -1);
            Assert.Equal(RobotOrderKind.Repair, s.E[robot].Order);
            for (int k = 0; k < 30 * 4; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            Assert.True(Vec2.DistSq(s.E[robot].M.Pos, near) <= rules.RobotArriveDist * rules.RobotArriveDist + 0.5f, "the robot did not walk to the repair spot");
            float mid = s.E[robot].Shield; Vec2 stood = s.E[robot].M.Pos;
            for (int k = 0; k < 30 * 2; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            Assert.True(s.E[robot].Shield - mid >= s.MaxShieldOf(robot) * rules.RobotRepairPerSec * 2f * 0.9f, "repair restored only " + (s.E[robot].Shield - mid)); // 另有平时的自动恢复，所以只看下限
            Assert.InRange(Vec2.DistSq(stood, s.E[robot].M.Pos), 0f, 0.01f);
            // PVE-121（2026-12-10 在 Unity 里实测发现）：玩家指挥过的机器人，指挥 AI 再下令也不改它的指令；没被玩家指挥过的照常听 AI 的
            int third = other;
            Assert.True(s.E[third].PlayerOrdered);   // 前面“不带名单”的那次跟随指令把它也指挥过了
            s.E[third].PlayerOrdered = false;        // 当作一台玩家没指挥过的
            s.SubmitRobotOrder(rules.Pve.Defenders, -1, RobotOrderKind.Move, p1, p1, -1);
            now += 1000.0 / rules.TickHz; host.Tick(now);
            Assert.Equal(RobotOrderKind.Repair, s.E[robot].Order);
            Assert.Equal(RobotOrderKind.Move, s.E[third].Order); Assert.Equal(p1.X, s.E[third].OrderPos.X);
            // 玩家自己再下令，照常生效
            order(RobotOrderKind.Repair, new[] { robot }, near, -1);
            Assert.Equal(RobotOrderKind.Repair, s.E[robot].Order);
            // 不是己方机器人的实体（这里拿自己）：指令不生效，也不出错
            order(RobotOrderKind.Move, new[] { me }, p2, -1);
            Assert.Equal(RobotOrderKind.Repair, s.E[robot].Order);
            // 不存在的指令：协议错误
            int n = pipe.Core.WriteRobotOrder(buf, RobotOrderKind.Move, null, p1, -1); buf[1] = 9;
            int bad = host.BadMessages; host.Receive(id, buf, n, now);
            Assert.Equal(bad + 1, host.BadMessages); Assert.Contains("robot order kind 9", host.LastBadMessage);
        }

        [Fact]
        public void AClientSwitchesGearThroughTheServerWhichChecksOwnershipPlaceAndCooldown()
        {
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var pipe = new GearPipe();
            int id = host.Connect(pipe);
            var buf = new byte[1024];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            // 进场时身上的就是服务器存着的那一身（EQP-69）：这里是步枪加三角雷
            host.SetSavedLoadout(id, "weapon:rifle:1-0-0;sec:mine");
            var saved = new System.Collections.Generic.List<string>();
            host.LoadoutChanged = (session, text) => { Assert.Equal(id, session); saved.Add(text); };
            host.Receive(id, buf, pipe.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            int me = host.GetSession(id).Entity;
            Assert.Equal(Rifle, host.Sim.E[me].Unit); Assert.Equal((int)SecondaryKind.Mine, host.Sim.SecKind[host.Sim.SlotOf[me]]);
            Assert.Equal(110, pipe.Core.Inventory.Length); Assert.Equal("weapon:rifle:1-0-0;sec:mine", pipe.Core.Worn); Assert.Equal(1, pipe.Core.GearSeq);
            Func<string, WearResult> wear = text => { host.Receive(id, buf, pipe.Core.WriteWear(buf, text), 0); return pipe.Core.GearResult; };
            // 站到指挥室的储物箱旁（ARC-R353）：可以换。仓库里没有的装备不行
            Put(host.Sim, me, host.Sim.Terrain.CommandBox(0).X, host.Sim.Terrain.CommandBox(0).Z);
            Assert.Equal(WearResult.NotOwned, wear("helmet:A:speed4+shield1:-;sec:mine")); Assert.Contains("do not own", pipe.Core.GearReason);
            Assert.Equal(WearResult.Invalid, wear("hat:A:speed5:-"));
            const string set = "helmet:A:speed2+shield3:mine-A;necklace:set:mine-B;armor:A:shield4+regen1:mine-A;weapon:sword:0-1-0;sec:mine";
            Assert.Equal(WearResult.Ok, wear(set));
            Assert.Equal(set, pipe.Core.Worn); Assert.Equal(MatchRuleSet.UnitSword, host.Sim.E[me].Unit); Assert.Equal(MatchRuleSet.UnitSword, host.GetSession(id).Unit);
            // 这是 PvE 对局：在堡垒里随时切换，没有冷却（EQP-58）；PvP 的 60 秒冷却在上面那条测试里
            Assert.Equal(WearResult.Ok, wear("weapon:rifle:1-0-0;sec:smoke")); Assert.Equal("weapon:rifle:1-0-0;sec:smoke", pipe.Core.Worn);
            Assert.Equal(WearResult.Ok, wear(set)); Assert.Equal(set, pipe.Core.Worn);
            // 每次换成了，服务器都拿到新的一身去存（下一次对局直接用）；没换成的不存
            Assert.Equal(new[] { set, "weapon:rifle:1-0-0;sec:smoke", set }, saved.ToArray());
            // 下一次进场（这里是另一条连接交进同一身）：直接穿着它
            {
                var again = new GearPipe(); int id2 = host.Connect(again);
                host.SetSavedLoadout(id2, saved[saved.Count - 1]);
                Assert.Equal(MatchRuleSet.UnitSword, host.GetSession(id2).Unit);
            }
            // 快照里带着自己的属性、能不能换、冷却
            for (int k = 1; k <= 10; k++) host.Tick(k * 1000.0 / rules.TickHz);
            Assert.True(pipe.Core.Growth.Own);
            Assert.Equal(2, pipe.Core.Growth.Attrs[Attr.Speed]); Assert.Equal(7, pipe.Core.Growth.Attrs[Attr.Shield]);
            Assert.True(pipe.Core.Growth.CanSwitch); Assert.Equal(0, pipe.Core.Growth.SwitchTicks);
            // 扔一件装备（EQP-60）：背包少一件（服务器把新的背包发过来），地上多一件，快照里带着它是清单里的哪一件
            int had = pipe.Core.Inventory.Length, bagSeq = pipe.Core.BagSeq;
            const string loose = "gloves:B:regen4:-";
            int thrown = rules.Equip.CatalogueIndex(loose);
            // 仓库里的不在身边（TPL-R150、R151）：直接扔，扔不掉；在储物箱跟前拿进背包（占一格），再扔
            host.Receive(id, buf, pipe.Core.WriteDropGear(buf, loose), 0);
            host.Tick(10.5 * 1000.0 / rules.TickHz);
            Assert.Equal(0, host.Sim.PickupCount); Assert.Empty(pipe.Core.PackGear);
            host.Receive(id, buf, pipe.Core.WriteMoveGear(buf, loose, true), 0);
            host.Tick(10.7 * 1000.0 / rules.TickHz);
            Assert.Equal(new[] { loose }, pipe.Core.PackGear); Assert.Equal(1, pipe.Core.PackUsed); Assert.Equal(had, pipe.Core.Inventory.Length);
            host.Receive(id, buf, pipe.Core.WriteDropGear(buf, loose), 0);
            for (int k = 11; k <= 20; k++) host.Tick(k * 1000.0 / rules.TickHz);
            Assert.Equal(had - 1, pipe.Core.Inventory.Length); Assert.True(pipe.Core.BagSeq > bagSeq);
            Assert.DoesNotContain(loose, pipe.Core.Inventory);
            bool onGround = false;
            for (int k = 0; k < pipe.Core.Growth.Pickups; k++) onGround |= pipe.Core.Growth.PickupDim[k] == Pickup.Gear && pipe.Core.Growth.PickupExtra[k] == thrown;
            Assert.True(onGround, "the thrown item is not among the pickups in the snapshot");
            Assert.Equal(WearResult.NotOwned, wear(loose + ";weapon:sword:0-1-0;sec:mine"));   // 扔掉了就不能再穿
            Assert.Equal(0, pipe.Core.Growth.StatusTicks[(int)StatusKind.Poison]);
            // 扔的人走开再回来才捡得回去：这里把地上那一件挪远，免得下面数背包时被它占一格
            for (int k = 0; k < host.Sim.PickupCount; k++) if (host.Sim.Pickups[k].Dim == Pickup.Gear) host.Sim.Pickups[k].Pos = new Vec2(host.Sim.Pickups[k].Pos.X + 60f, host.Sim.Pickups[k].Pos.Z);
            // 背包（协议 40，EQP-65）：一共几格、用了几格、里面捡到的装备和素材都发给本人；素材从背包里整堆扔掉
            Assert.Equal(rules.Equip.PackSlots, pipe.Core.PackSlots); Assert.Equal(0, pipe.Core.PackUsed); Assert.Empty(pipe.Core.PackGear);
            Vec2 feet = host.Sim.E[host.GetSession(id).Entity].M.Pos; byte here = host.Sim.E[host.GetSession(id).Entity].M.Room;   // 他还在指挥室的室内（刚入场，ARC-R350）：东西摆在他所在的房间里
            int other = rules.Equip.CatalogueIndex("legs:C:flight3:-");
            host.Sim.Pickups[host.Sim.PickupCount++] = new Pickup { Room = here, Pos = new Vec2(feet.X + 0.5f, feet.Z), Dim = Pickup.Gear, Item = (ushort)other, Count = 1, DieTick = int.MaxValue };
            host.Sim.Pickups[host.Sim.PickupCount++] = new Pickup { Room = here, Pos = new Vec2(feet.X + 0.5f, feet.Z), Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 4, DieTick = int.MaxValue };
            for (int k = 21; k <= 30; k++) host.Tick(k * 1000.0 / rules.TickHz);
            Assert.Equal(2, pipe.Core.PackUsed); Assert.Equal(new[] { "legs:C:flight3:-" }, pipe.Core.PackGear);
            Assert.Equal(4, pipe.Core.Growth.Materials[MatchRuleSet.MatCore]);
            host.Receive(id, buf, pipe.Core.WriteDropMaterial(buf, MatchRuleSet.MatCore), 0);
            for (int k = 31; k <= 40; k++) host.Tick(k * 1000.0 / rules.TickHz);
            Assert.Equal(1, pipe.Core.PackUsed); Assert.Equal(0, pipe.Core.Growth.Materials[MatchRuleSet.MatCore]);
        }

        [Fact]
        public void TheFlaskHealsAfterAShortWindupWithNoCooldownAndGruntsDropCharges()
        {
            // EQP-33：魂系的血瓶。3 次、没有冷却；前摇走完回血，后摇走完才能做别的；喝的时候不能出手，只能慢走；挨打不打断（EQP-38）
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 0, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            var f = r.Growth.Flask;
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);
            Assert.Equal(3, s.E[p].M.FlaskCharges);
            float max = s.MaxShieldOf(p);
            // EQP-51：满护盾时按血瓶不算数，不耗次数、不进动作
            s.E[p].Shield = max;
            Press(s, p, InputCmd.Flask);
            Assert.Equal(3, s.E[p].M.FlaskCharges); Assert.Equal(0, s.E[p].M.FlaskLeft);
            s.E[p].Shield = 30f;
            Press(s, p, InputCmd.Flask);
            Assert.Equal(2, s.E[p].M.FlaskCharges); Assert.True(s.E[p].M.FlaskLeft > 0);
            Wait(s, p, f.WindupSec - 0.1);
            Assert.True(s.E[p].Shield < 40f, "healed before the windup was over");
            int ammo = s.E[p].M.Ammo; float x = s.E[p].M.Pos.X;
            for (int k = 0; k < 6; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(1, 0), 0f, (byte)(InputCmd.Light | InputCmd.Dodge | InputCmd.Secondary)), seq++, 0, -1f); s.Step(); }
            Assert.InRange(s.E[p].Shield, 30f + max * f.HealFraction, 30f + max * f.HealFraction + 5f);   // 前摇走完：回 40%（另加这一秒的自动恢复）
            Assert.Equal(ammo, s.E[p].M.Ammo); Assert.Equal(0, s.ObjectCount); Assert.Equal(0, s.E[p].M.DodgeCd);   // 喝的时候按出手、闪避、副武器都没用
            Assert.InRange(s.E[p].M.Pos.X - x, 0.1f, 6 / 30f * r.Units[Rifle].Speed * f.MoveMul + 0.05f);  // 只能慢慢走
            Wait(s, p, f.RecoverSec + 0.1);
            Assert.Equal(0, s.E[p].M.FlaskLeft);
            // 没有冷却：后摇一完马上可以再喝
            Press(s, p, InputCmd.Flask);
            Assert.Equal(1, s.E[p].M.FlaskCharges);
            // EQP-38：挨打出硬直不打断这一口，照常回血（“和魂系游戏一样”）；硬直里不能开始喝
            s.E[p].Shield = 30f; s.E[p].M.StaggerLeft = 5; float before = s.E[p].Shield;
            Wait(s, p, f.WindupSec + f.RecoverSec + 0.3);
            Assert.InRange(s.E[p].Shield, before + max * f.HealFraction, before + max * f.HealFraction + 8f);
            Assert.Equal(2, s.FlaskUses[q]); Assert.Equal(0, s.E[p].M.FlaskLeft);
            s.E[p].M.StaggerLeft = 5; Press(s, p, InputCmd.Flask);
            Assert.Equal(1, s.E[p].M.FlaskCharges); Assert.Equal(0, s.E[p].M.FlaskLeft);
            Wait(s, p, 0.3);
            // 小怪掉的充能：走过去加一次，到上限为止
            for (int k = 0; k < 4; k++)
            {
                s.Pickups[s.PickupCount++] = new Pickup { Pos = s.E[p].M.Pos, Dim = Pickup.FlaskCharge, DieTick = s.Tick + 300 };
                Wait(s, p, 0.1);
            }
            Assert.Equal(3, s.E[p].M.FlaskCharges); Assert.Equal(2, s.PickupCount);                        // 满了的捡不起来，留在地上
            // 概率掉落：把概率调到 1，打死一只小怪就掉
            r.Growth.Flask.DropChance = 1f; s.PickupCount = 0; s.E[p].M.FlaskCharges = 0;
            int grunt = Native(s, p, Grunt, 10f);
            Kill(s, p, grunt);
            Assert.Equal(1, s.PickupCount); Assert.Equal(Pickup.FlaskCharge, s.Pickups[0].Dim);
        }

        [Fact]
        public void TheSimulationCountsWhatEachSetEffectAndAffixDid()
        {
            Log log; int p;
            // 分裂雷：放出一颗（带巨大化与分裂两个效果），母雷和六颗子雷的爆炸伤害都记在“分裂”名下，special 是子雷数
            var r = WithSet(SecondaryKind.Mine, 4, 0);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Put(s, p, s.E[p].M.Pos.X - 20f, s.E[p].M.Pos.Z);
            int near = Native(s, p, Grunt, r.Growth.Mine.ThrowDist + 1f);
            Press(s, p, InputCmd.Secondary);
            Wait(s, p, r.Growth.SetNumbers.GiantSec + r.Growth.Mine.FlightSec + r.Growth.Mine.FuseSec + 0.5);
            var split = s.Effects[q][1]; var giant = s.Effects[q][0];                                                // 位 0 巨大化，位 1 分裂
            Assert.Equal(1, split.Uses); Assert.Equal(1, giant.Uses); Assert.Equal(6f, split.Special);
            Assert.True(split.Dealt > 0f, "the blasts of the split mine were not credited");
            Assert.Equal(1, s.SecondaryUses[q]);
            Assert.False(s.E[near].Alive);
            // 毒素：中毒的怪物本该恢复的护盾记在放毒的人名下；护盾恢复词条恢复了多少也在数
            r = WithSet(SecondaryKind.Smoke, 2, 0);
            s = Start(r, out log, out p);
            q = s.SlotOf[p];
            int m = Native(s, p, Monster, r.Growth.Smoke.ThrowDist);
            s.E[m].Shield = 20f; s.E[p].Shield = 100f;
            Press(s, p, InputCmd.Secondary); Wait(s, p, 5);
            Assert.InRange(s.Effects[q][4].Special, 2f * 3f, 2f * 5.2f);                                             // 位 4 毒素：怪物每秒恢复 2，约 4 秒被禁
            Assert.InRange(s.Regenerated[q], 14f, 16.5f);                                                            // 玩家 300 盾、每秒 1%：5 秒约 15
            // 屏障分发：给出去多少护盾
            r = WithSet(SecondaryKind.Barrier, 4, 0);
            s = Start(r, out log, out p);
            q = s.SlotOf[p];
            s.E[p].Shield = 100f;
            Press(s, p, InputCmd.Secondary);
            Assert.InRange(s.Effects[q][13].Special, 199f, 201f);                                                    // 位 13 分发：玩家从 100 回到 300
            float before = s.Effects[q][13].Blocked;
            Assert.True(s.ObjectStops(0, r.WildFaction, s.Objects[0].Pos + new Vec2(1.5f, 0f), s.Objects[0].Pos - new Vec2(1.5f, 0f), 40f));
            Assert.Equal(before + 40f, s.Effects[q][13].Blocked);                                                    // 带着它的屏障挡下的伤害
        }
    }
}
