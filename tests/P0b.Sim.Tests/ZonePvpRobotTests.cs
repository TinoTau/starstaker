// 产区 PvP 第三步（设计文档 V0.27.6 第九十六节）：机器人和运兵舱。每方 100 台、10 个运兵舱分批投（GDD-06-R001.3、R027、R028）；
// 进攻方第一批落在进攻方落点、之后只能在己方机器人旁（WLD-63、64），围墙里不能投；守方从堡垒发射（R030）；决战时报废（R011）；
// 对方的机器人被打掉时掉肉鸽元素（TPL-R78、R79）；进攻方的机器人到了外墙跟前就拆墙（GDD-12“产区攻墙”）。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZonePvpRobotTests
    {
        const int Def = 0, Att = 1;
        const int Rifle = MatchRuleSet.UnitRifle;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public List<MatchEvent> Of(MatchEventType t) { return All.Where(e => e.Type == t).ToList(); }
        }

        static MatchRuleSet Rules(int perSide, params string[] more)
        {
            var tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" }.Concat(more).ToArray();
            return MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
        }
        static Simulation Match(out int d, out int a, out Log log, params string[] more)
        {
            var s = new Simulation(Rules(1, more)); log = new Log(); s.Events = log;
            d = s.JoinPlayer(Def, Rifle); a = s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.MatchRunning);
            return s;
        }
        static void Run(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        static List<int> Robots(Simulation s, int f) { var l = new List<int>(); for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == f && s.E[e].Alive && s.E[e].Deployed) l.Add(e); return l; }
        static void Kill(Simulation s, int e) { s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }
        /// <summary>进攻方落点里、离船远一些的一处（船身那里放不下）。</summary>
        static Vec2 OnLanding(Simulation s) { return s.SquadSpawns[Att][0]; }
        static Vec2 BesideFort(Simulation s) { var t = s.Terrain; return new Vec2(t.FortCentre.X, t.FortCentre.Z - t.FortHalf - 12f); }
        /// <summary>投一舱，等它落地；返回这一下有没有被拒绝（拒绝的原因在 why）。</summary>
        static bool Drop(Simulation s, Log log, int f, Vec2 at, out int why)
        {
            int refused = log.Of(MatchEventType.PodRefused).Count;
            s.SubmitDeployPod(f, at, at); s.Step();
            var now = log.Of(MatchEventType.PodRefused);
            why = now.Count > refused ? now[now.Count - 1].B : 0;
            if (why == 0) Run(s, s.Rules.Pods.DropDelaySec + 0.2f);
            return why != 0;
        }

        // 规则集：双方都有运兵舱；每方 100 台、一舱 10 台；开局 2 次、最多攒 5 次、60 秒充一次；直接投放、没有车间持续生产
        [Fact]
        public void BothSidesHaveAHundredRobotsInPodsOfTen()
        {
            var r = Rules(1);
            Assert.True(r.Factions[Def].HasPods); Assert.True(r.Factions[Att].HasPods);
            Assert.Equal(100, r.Pods.TotalUnits); Assert.Equal(10, r.Pods.PodSize);
            Assert.Equal(2, r.Pods.StartCharges); Assert.Equal(5, r.Pods.MaxCharges); Assert.Equal(60f, r.Pods.ChargeIntervalSec);
            Assert.Equal(0f, r.Pods.ProduceEverySec);
            var s = new Simulation(r);
            Assert.Equal(200, Enumerable.Range(0, s.Count).Count(e => s.E[e].Kind == EntityKind.Robot));
            Assert.Empty(Robots(s, Def)); Assert.Empty(Robots(s, Att));
            // PvE 的规矩没有变：守自己的产区还是 50 台、车间 8 秒出一台
            var pve = MatchRuleSet.Create("pve-zone");
            Assert.Equal(50, pve.Pods.TotalUnits); Assert.Equal(8f, pve.Pods.ProduceEverySec);
        }

        // 运兵光标只能放在己方单位附近，己方单位就是玩家和机器人（TPL-R86）。进攻方：人在落点，第一批落在落点；光标离己方的人和机器人都远——不行；
        // 己方机器人旁、己方玩家旁——都行；围墙里不能投；次数用完要等充能；对方的单位旁边不算
        [Fact]
        public void AttackersDropPodsOnlyBesideTheirOwnPlayersOrRobots()
        {
            var s = Match(out int d, out int a, out Log log);
            var t = s.Terrain; int why; float near = s.Rules.Pods.MaxDistFromFriendly;
            Assert.True((s.E[a].M.Pos - OnLanding(s)).Len <= near);   // 进攻方的人在落点
            Assert.True(Drop(s, log, Att, BesideFort(s), out why)); Assert.Equal(Simulation.RefusedNoFriendly, why);   // 堡垒外面：那里只有对方的人，没有己方单位
            Assert.Empty(Robots(s, Att));
            Assert.False(Drop(s, log, Att, OnLanding(s), out why));
            var first = Robots(s, Att);
            Assert.Equal(10, first.Count);
            // 运兵舱里投下来的是临时机器人：没有强化，也没有随机 3 级的肉鸽维度（TPL-R89、R93）
            foreach (int e in first) { Assert.Equal(-1, s.RobotRogDim(e)); Assert.Equal(0, s.AttrOf(e, Attr.Speed) + s.AttrOf(e, Attr.Shield) + s.AttrOf(e, Attr.Regen)); }
            foreach (int e in first) Assert.True((s.E[e].M.Pos - OnLanding(s)).Len < 12f);
            // 落点上离己方的人和机器人都远的一处：不行
            float x0, z0, x1, z1; ZoneFort.LandingPatch(s.Rules, out x0, out z0, out x1, out z1);
            Func<Vec2, float> fromMine = p => Math.Min(first.Min(e => (s.E[e].M.Pos - p).Len), (s.E[a].M.Pos - p).Len);
            Vec2 farCorner = new Vec2[] { new Vec2(x0 + 3f, z0 + 3f), new Vec2(x1 - 3f, z1 - 3f), new Vec2(x0 + 3f, z1 - 3f), new Vec2(x1 - 3f, z0 + 3f) }
                .Where(p => !t.CircleBlocked(Terrain.MainRoom, p.X, p.Z, s.Rules.SpawnClearRadius)).OrderByDescending(fromMine).First();
            Assert.True(fromMine(farCorner) > near);
            Assert.True(Drop(s, log, Att, farCorner, out why)); Assert.Equal(Simulation.RefusedNoFriendly, why);
            // 把一台机器人带到堡垒外面：在它旁边投得下
            int scout = first[0];
            s.E[scout].M.Pos = BesideFort(s); s.E[scout].Order = RobotOrderKind.Move; s.E[scout].OrderPos = BesideFort(s);
            Assert.False(Drop(s, log, Att, BesideFort(s) + new Vec2(4f, -2f), out why));
            Assert.Equal(20, Robots(s, Att).Count);
            // 次数用完了（开局 2 次）
            Assert.True(Drop(s, log, Att, BesideFort(s) + new Vec2(-4f, -2f), out why)); Assert.Equal(Simulation.RefusedNoCharge, why);
            Run(s, s.Rules.Pods.ChargeIntervalSec * 2f);
            // 围墙里面：不行（己方机器人就在旁边也不行）
            Vec2 inside = t.FortCentre + new Vec2(0f, 4f);
            s.E[scout].M.Pos = inside; s.E[scout].OrderPos = inside;
            int before = Robots(s, Att).Count;
            Assert.True(Drop(s, log, Att, inside + new Vec2(3f, 0f), out why)); Assert.True(why == Simulation.RefusedZone || why == Simulation.RefusedBlocked);
            Assert.Equal(before, Robots(s, Att).Count);
            // 机器人都没了：己方玩家旁边照样投得下（玩家也是己方单位）；离玩家远的地方不行
            foreach (int e in Robots(s, Att)) Kill(s, e);
            Vec2 west = new Vec2(t.FortCentre.X - t.FortHalf - 40f, t.FortCentre.Z);
            Assert.True(Drop(s, log, Att, west, out why)); Assert.Equal(Simulation.RefusedNoFriendly, why);
            s.E[a].M.Room = (byte)Terrain.MainRoom; s.E[a].M.Pos = west + new Vec2(5f, 0f); s.E[a].M.Y = t.FieldHeight(s.E[a].M.Pos.X, s.E[a].M.Pos.Z);
            Assert.False(Drop(s, log, Att, west, out why));
            Assert.Equal(10, Robots(s, Att).Count);
        }

        // 守方（TPL-R85“玩家放了光标就把运兵舱投放到光标位置，没有光标就从车间走出来”，TPL-R86 光标只能放在己方单位附近）：没放光标——机器人当场出现在机器人车间门口，不用等；
        // 放了光标——己方玩家旁、己方机器人旁可以；堡垒旁但没有己方单位的地方、远处（进攻方落点）都不行
        [Fact]
        public void DefendersRobotsWalkOutOfTheWorkshopOrDropAtACursorBesideTheirOwnUnits()
        {
            var s = Match(out int d, out int a, out Log log);
            var t = s.Terrain; int why;
            int shop = t.StandingFacility(FacilityKind.Workshop); Assert.True(shop >= 0);
            var u = t.Fort.Units[shop];
            // 放了光标，但旁边没有己方单位（守方的人在指挥室里，离南墙外 12 米的这一处超过 15 米）：不行
            d = Outdoors.Out(s, d); s.E[d].M.Pos = t.FortCentre + new Vec2(t.FortHalf + 30f, 0f); s.E[d].M.Y = t.FieldHeight(s.E[d].M.Pos.X, s.E[d].M.Pos.Z);
            Assert.True(Drop(s, log, Def, BesideFort(s), out why)); Assert.Equal(Simulation.RefusedNoFriendly, why);
            // 没有光标：从车间走出来
            int refused = log.Of(MatchEventType.PodRefused).Count;
            s.SubmitDeployPod(Def, Simulation.FromWorkshop, Simulation.FromWorkshop); s.Step();
            Assert.Equal(refused, log.Of(MatchEventType.PodRefused).Count);
            var mine = Robots(s, Def);
            Assert.Equal(10, mine.Count);   // 当场就在，没有运兵舱飞过来的那几秒
            foreach (int e in mine)
            {
                float dx = Math.Max(0f, Math.Max(u.Min.X - s.E[e].M.Pos.X, s.E[e].M.Pos.X - u.Max.X)), dz = Math.Max(0f, Math.Max(u.Min.Z - s.E[e].M.Pos.Z, s.E[e].M.Pos.Z - u.Max.Z));
                Assert.True(dx * dx + dz * dz < 10f * 10f, "a robot did not come out beside the workshop");
            }
            // 光标放在己方玩家旁：可以
            Vec2 byPlayer = s.E[d].M.Pos + new Vec2(4f, 0f);
            Assert.False(Drop(s, log, Def, byPlayer, out why));
            Assert.Equal(20, Robots(s, Def).Count);
            Assert.True(Robots(s, Def).Count(e => (s.E[e].M.Pos - byPlayer).Len < 10f) >= 10);
            // 光标在远处（进攻方落点，那里只有对方的人）：不行
            Run(s, s.Rules.Pods.ChargeIntervalSec * 2f);
            Assert.True(Drop(s, log, Def, OnLanding(s) + new Vec2(0f, 6f), out why)); Assert.Equal(Simulation.RefusedNoFriendly, why);
            // 光标放在己方机器人旁：可以
            Vec2 far = t.FortCentre + new Vec2(0f, -(t.FortHalf + 90f));
            Assert.True(Drop(s, log, Def, far, out why));
            s.E[mine[0]].M.Pos = far + new Vec2(3f, 0f); s.E[mine[0]].Order = RobotOrderKind.Move; s.E[mine[0]].OrderPos = s.E[mine[0]].M.Pos;
            Assert.False(Drop(s, log, Def, far, out why));
            Assert.Equal(30, Robots(s, Def).Count);
            // 进攻方不能“从车间走出来”
            s.SubmitDeployPod(Att, Simulation.FromWorkshop, Simulation.FromWorkshop); s.Step();
            Assert.Empty(Robots(s, Att));
        }

        // 产区 PvP 里机器人的血量比基础数值厚（TPL-R106“血量应该都增加，让机器人死的慢一点”，占位 1.5 倍）；五种主武器的机器人身板也是这个数；
        // 机器人拿的是玩家的主武器（TPL-R105），伤害和玩家那一把一样、不打折；别的规则集（主动 PvE）的数不跟着变
        // 激光枪的重击（横扫）伤害（TPL-R120，V0.27.6 第一百四十二节）：从 20 提到 60——对一群机器人激光枪是五种主武器里最弱的；所有对局同一个数
        [Fact]
        public void TheLaserSweepHitsForSixty()
        {
            foreach (string set in new[] { "pvp-zone", "pve-zone", "station" })
                Assert.Equal(60f, MatchRuleSet.Create(set).Weapons[MatchRuleSet.WeaponLaser].HeavyDamage);
        }

        // 调平衡（V0.27.6 第一百三十六节）：产区 PvP 里机器人出手，打人减半、打建筑一成；玩家出手不变；别的规则集两个倍率都是 1
        [Fact]
        public void RobotHitsAreScaledByWhatTheyHitInZonePvp()
        {
            int d, a; Log log; var s = Match(out d, out a, out log);
            int why; Drop(s, log, Att, OnLanding(s), out why);
            int robot = Robots(s, Att)[0];
            var w = s.Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            Func<int, int, float> hit = (src, target) => { float before = s.E[target].Shield; s.Damage(src, s.E[src].Faction, 0, target, w, 10f, 0, 0, -1); return before - s.E[target].Shield; };
            int wall = s.FortBuildingEntity(0);
            float byPlayerOnWall = hit(a, wall), byRobotOnWall = hit(robot, wall);
            Assert.True(byPlayerOnWall > 0f);
            Assert.Equal(byPlayerOnWall * MatchRuleSet.PvpRobotVsBuilding, byRobotOnWall, 3);
            Assert.False(Drop(s, log, Def, Simulation.FromWorkshop, out why));
            int foe = Robots(s, Def)[0];   // 打对方的一台机器人（守方的人开局在安全区里，打不动）
            float byPlayerOnUnit = hit(a, foe), byRobotOnUnit = hit(robot, foe);
            Assert.True(byPlayerOnUnit > 0f);
            Assert.Equal(byPlayerOnUnit * MatchRuleSet.PvpRobotVsUnit, byRobotOnUnit, 3);
            Assert.True(MatchRuleSet.PvpRobotVsUnit < 1f && MatchRuleSet.PvpRobotVsBuilding < MatchRuleSet.PvpRobotVsUnit);
            var pve = MatchRuleSet.Create("pve-zone");
            Assert.Equal(1f, pve.Pve.RobotVsUnitMul); Assert.Equal(1f, pve.Pve.RobotVsBuildingMul);
        }

        [Fact]
        public void RobotsAreSturdierInZonePvpAndOtherRuleSetsKeepTheirNumbers()
        {
            var pve = MatchRuleSet.Create("pve-zone"); var pvp = MatchRuleSet.Create("pvp-zone"); var again = MatchRuleSet.Create("pve-zone");
            foreach (int u in new[] { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged })
            {
                Assert.Equal(pve.Units[u].MaxShield * MatchRuleSet.PvpRobotShield, pvp.Units[u].MaxShield, 3);
                Assert.Equal(pve.Units[u].MaxShield, again.Units[u].MaxShield);
            }
            foreach (string w in RobotForge.Weapons)
            {
                var unit = pvp.Units[pvp.UnitNamed(RobotForge.UnitFor(w))];
                Assert.Equal(pve.Units[pve.UnitNamed(RobotForge.KindFor(w))].MaxShield * MatchRuleSet.PvpRobotShield, unit.MaxShield, 3);
                Assert.Equal(pve.Weapons[MatchRuleSet.WeaponNamed(w)].Damage, pvp.Weapons[unit.Weapon].Damage);
            }
            foreach (int w in new[] { MatchRuleSet.WeaponClaw, MatchRuleSet.WeaponBolter }) Assert.Equal(pve.Weapons[w].Damage, pvp.Weapons[w].Damage);
            Assert.True(MatchRuleSet.PvpRobotShield > 1f);
        }

        // 决战：在场的机器人报废，没投的运兵舱和充能作废，之后投不了（GDD-06-R011）
        [Fact]
        public void AtTheShowdownRobotsAreScrappedAndNoMorePodsDrop()
        {
            var s = Match(out int d, out int a, out Log log, "Pve.MatchSec=8");
            int why;
            Assert.False(Drop(s, log, Att, OnLanding(s), out why)); Assert.False(Drop(s, log, Def, Simulation.FromWorkshop, out why));
            Assert.Equal(10, Robots(s, Att).Count); Assert.Equal(10, Robots(s, Def).Count);
            Run(s, 3f);
            Assert.True(s.Showdown); Assert.True(s.MatchRunning);
            Assert.Empty(Robots(s, Att)); Assert.Empty(Robots(s, Def));
            Assert.Equal(0, s.Pods[Att].Charges); Assert.Equal(0, s.Pods[Def].Charges);
            Run(s, s.Rules.Pods.ChargeIntervalSec + 1f);
            Assert.True(Drop(s, log, Att, OnLanding(s), out why));
            Assert.Empty(Robots(s, Att));
        }

        // 肉鸽是机器人掉的（TPL-R78、R79、R85）：对方的机器人被己方打掉，地上掉一个元素；只有打掉它的那一方能捡，那一方每个人各捡一次，都捡过了才消失；
        // 自己人打掉的、环境弄坏的不掉；概率是 0 就不掉
        [Theory]
        [InlineData("1", true)]
        [InlineData("0", false)]
        public void AnEnemyRobotDestroyedDropsAnElementEachPlayerOfTheKillersSideTakesOnce(string chance, bool drops)
        {
            Assert.Equal(0.1f, MatchRuleSet.Create("pvp-zone").Growth.RobotElementChance);   // 占位：掉落速度靠测试调
            var s = new Simulation(Rules(2, "Growth.RobotElementChance=" + chance)); var log = new Log(); s.Events = log;
            int d = s.JoinPlayer(Def, Rifle), d2 = s.JoinPlayer(Def, Rifle), a = s.JoinPlayer(Att, Rifle), a2 = s.JoinPlayer(Att, Rifle); s.Step();
            foreach (int p in new[] { d, d2, a, a2 }) s.E[p].M.SafeLeft = 0;
            int why;
            Assert.False(Drop(s, log, Def, Simulation.FromWorkshop, out why));
            var bots = Robots(s, Def);
            var rifle = s.Rules.Weapons[s.Rules.Units[Rifle].Weapon];
            Kill(s, bots[0]);                                           // 环境弄坏的：不掉
            for (int k = 0; k < 200; k++) s.Damage(d, Def, 0, bots[1], rifle, 1e9f, 0, 0, -1);   // 自己人打的：伤害不算
            Assert.True(s.E[bots[1]].Alive);
            Assert.Empty(log.Of(MatchEventType.ElementDropped));
            Vec2 at = s.E[bots[2]].M.Pos;
            for (int k = 0; k < 200 && s.E[bots[2]].Alive; k++) s.Damage(a, Att, 0, bots[2], rifle, 1e9f, 0, 0, -1);   // 进攻方打掉守方的机器人（单次伤害有上限，多打几下）
            Assert.False(s.E[bots[2]].Alive);
            Assert.Equal(drops ? 1 : 0, log.Of(MatchEventType.ElementDropped).Count);
            if (!drops) return;
            Assert.Equal(1, s.PickupCount); Assert.True((s.Pickups[0].Pos - at).Len < 0.01f);
            Action<int> stand = p => { s.E[p].M.Room = (byte)Terrain.MainRoom; s.E[p].M.Pos = at; s.E[p].M.Y = s.Terrain.FieldHeight(at.X, at.Z); Run(s, 0.3f); };
            Func<int, bool> carries = p => Enumerable.Range(0, Rog.Dims).Any(dim => s.Carry[s.SlotOf[p]][dim]);
            Action<int> empty = p => { for (int dim = 0; dim < Rog.Dims; dim++) s.Carry[s.SlotOf[p]][dim] = false; };
            Vec2 away = at + new Vec2(40f, 0f);
            // 守方（被打掉机器人的那一方）走上去：捡不了，代打也不把它当成能捡的
            stand(d);
            Assert.False(carries(d)); Assert.Equal(1, s.PickupCount);
            Assert.False(new WorldView(s, Def).NearestPickup(d, 2000f, out Vec2 seen));
            s.E[d].M.Pos = away;
            // 进攻方第一个人：捡到了；元素还在（队友还没捡）；他自己不能再捡第二次
            Assert.True(new WorldView(s, Att).NearestPickup(a, 2000f, out seen));
            stand(a);
            Assert.True(carries(a)); Assert.Equal(1, s.PickupCount);
            empty(a); Run(s, 0.3f);
            Assert.False(carries(a));
            Assert.False(new WorldView(s, Att).NearestPickup(a, 2000f, out seen));
            s.E[a].M.Pos = away;
            // 进攻方第二个人：也捡到了；这一方都捡过了，元素消失
            stand(a2);
            Assert.True(carries(a2)); Assert.Equal(0, s.PickupCount);
        }

        // PvP 的机器人是临时的，不留在产区上（和 PvE 的机器人是两类）；地主留下的 PvE 机器人也不摆进来
        [Fact]
        public void PvpRobotsAreNotKeptOnTheZoneAndKeptPveRobotsAreNotFielded()
        {
            var r = Rules(1); var s = new Simulation(r); var log = new Log(); s.Events = log;
            s.PlaceKept(new[] { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged });
            Assert.Empty(Robots(s, Def));
            s.JoinPlayer(Def, Rifle); s.JoinPlayer(Att, Rifle); s.Step();
            int why; Assert.False(Drop(s, log, Def, Simulation.FromWorkshop, out why));
            Assert.Equal(10, Robots(s, Def).Count);
            Assert.Empty(s.KeptRobotUnits());
        }

        // 攻城（GDD-12“产区攻墙”）：进攻方只有代打指挥（投舱、调度机器人），人不动——机器人一批批落在落点、走到外墙跟前把墙拆光
        [Fact]
        public void TheAttackersRobotsMarchToTheWallsAndTearThemDown()
        {
            var s = new Simulation(Rules(1, "Pve.FortHealth=4000")); var log = new Log(); s.Events = log;
            int d = s.JoinPlayer(Def, Rifle), a = s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.Sheltered(d));   // 守方的人留在指挥室里不动
            var brains = new List<IController> { new BotCommander(-1, s.Terrain.FortCentre), new RobotCommander() };
            var views = new List<WorldView> { new WorldView(s, Att), new WorldView(s, Att) };
            int ticks = 900 * s.Rules.TickHz;
            for (int k = 0; k < ticks && !s.Ended; k++) { for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s); s.Step(); }
            Assert.True(s.Ended, "the robots did not finish in fifteen minutes; outer walls standing: " + s.OuterWallsStanding + ", attackers' robots alive: " + Robots(s, Att).Count + ", pods called: " + log.Of(MatchEventType.PodCalled).Count + ", refused: " + log.Of(MatchEventType.PodRefused).Count);
            Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(Att, s.Winner);
            Assert.True(log.Of(MatchEventType.PodCalled).Count >= 2);
        }
    }
}
