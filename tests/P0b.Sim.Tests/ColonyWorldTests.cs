// 殖民星球上的产区：每颗 60 个，用“星球 + 1 到 60 的编号”来指（STN-R45、TPL-R05、R06）。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ColonyWorldTests
    {
        static Simulation Open(ZoneId slot)
        {
            string name = ColonyWorld.RuleName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true;
            return new Simulation(MatchRuleSet.Create(name, p));
        }

        // 每一号都开得出来：地貌、种子按号数；坐船来，船有落点
        [Fact]
        public void EveryZoneOnThePlanetCanBeVisited()
        {
            Assert.Equal(60, ColonyWorld.Zones);
            int count = 0;
            foreach (var slot in ColonyWorld.All())
            {
                count++;
                Assert.Equal(ColonyWorld.RulePrefix + slot.PlanetName + ":" + slot.Number, ColonyWorld.RuleName(slot));
                Assert.Equal(slot, ColonyWorld.Parse(slot.ToString())); Assert.InRange(slot.Number, 1, 60);
                var r = MatchRuleSet.Create(ColonyWorld.RuleName(slot));
                Assert.Equal(ColonyWorld.LandformOf(slot), r.Landform); Assert.Equal(ColonyWorld.SeedOf(slot), r.TerrainSeed);
                Assert.True(r.ArriveByShip); Assert.False(r.Pve.Enabled);
                Assert.Equal(ColonyWorld.IsPlaceholder(slot) || ColonyWorld.IsNative(slot), !Forts.IsNone(r.Pve.Fort.Layout));
            }
            Assert.Equal(120, count);
            // TPL-R06：产区按“星球 + 编号 1 到 60”来指，没有连着排的号
            foreach (string bad in new[] { "60", "x", "Ganymede:0", "Ganymede:61", "Enceladus:61", "Titan:1", "Ganymede", "Ganymede:x" })
                Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(ColonyWorld.RulePrefix + bad));
        }

        // 空地：没有堡垒，船落在地图的出生点，人出现在船旁边
        [Fact]
        public void AnEmptyZoneHasNoFortressAndTheShipLandsOnOpenGround()
        {
            var slot = new ZoneId(0, 2);
            Assert.False(ColonyWorld.IsPlaceholder(slot));
            var s = Open(slot); var t = s.Terrain;
            Assert.False(t.HasFort);
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            Assert.True(a >= 0);
            Assert.True(t.AtShip(s.E[a].M.Pos));
        }

        // 测试开关 start-land.txt（STN-R79）：写的那一点落不了整艘船时，落在它周围最近的一处空地；本来就落得下的原样。玩家自己挑落点的规矩不变（落不了照自动的，下一项）
        [Fact]
        public void TheTestSwitchLandsOnTheNearestOpenGroundAroundItsPoint()
        {
            ZoneId plain = ZoneId.None;
            foreach (int n in ColonyWorld.PlaceholderNumbers) { var slot = new ZoneId(0, n); if (Open(slot).Terrain.PortRoom < 0) plain = slot; }
            var t = Open(plain).Terrain;
            var auto = t.SpotFor(default(Vec2), false);
            var open = new Vec2(auto.Pos.X + 40f, auto.Pos.Z);
            Assert.Equal(open, t.NearestLanding(open, Terrain.TestLandingReach));
            Assert.Equal(ShipLandingKind.None, t.LandingAt(t.FortCentre));
            Vec2 near = t.NearestLanding(t.FortCentre, Terrain.TestLandingReach);
            Assert.Equal(ShipLandingKind.OpenGround, t.LandingAt(near));
            Assert.True((near - t.FortCentre).Len <= Terrain.TestLandingReach + 0.01f);
            Assert.True((near - t.FortCentre).Len < (auto.Pos - t.FortCentre).Len, "the nearest open ground is no nearer than the automatic landing");
            Assert.Equal(near, t.SpotFor(near, true).Pos);
            // 够不着的（reach 太小）：原样还给他，照自动的落
            Assert.Equal(t.FortCentre, t.NearestLanding(t.FortCentre, 2f));
            Assert.Equal(auto.Pos, t.SpotFor(t.FortCentre, true).Pos);
        }

        // STN-R50、R51：玩家开着船自己找地方落，各有各的船，同在一场游历里——
        // 挑的空地放得下就落在那；挑的地方落不了（压着堡垒、地图外面）照自动的；挑在港口的台面上落港口；有港口也可以挑旁边的空地；没挑的照自动的
        [Fact]
        public void EachPlayerPicksWhereTheirOwnShipLands()
        {
            ZoneId port = ZoneId.None, plain = ZoneId.None;
            foreach (int n in ColonyWorld.PlaceholderNumbers) { var slot = new ZoneId(0, n); var t0 = Open(slot).Terrain; if (t0.PortRoom >= 0) port = slot; else plain = slot; }
            var s = Open(plain); var t = s.Terrain;
            var auto = t.SpotFor(default(Vec2), false);
            Assert.Equal(ShipLandingKind.OpenGround, auto.Kind);
            var want = new Vec2(auto.Pos.X + 40f, auto.Pos.Z);
            Assert.Equal(ShipLandingKind.OpenGround, t.LandingAt(want));
            Assert.Equal(ShipLandingKind.None, t.LandingAt(t.FortCentre));       // 压着堡垒
            Assert.Equal(ShipLandingKind.None, t.LandingAt(new Vec2(2f, 2f)));   // 地图外面
            // 三个人进同一场：一个挑了空地，一个挑了落不了的地方，一个没挑
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle, want), b = s.JoinPlayer(-1, MatchRuleSet.UnitRifle, t.FortCentre), c = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            s.Step();
            Assert.True(a >= 0 && b >= 0 && c >= 0 && a != b && b != c);
            Assert.Equal(want.X, s.ShipOf(a).Pos.X, 2); Assert.Equal(want.Z, s.ShipOf(a).Pos.Z, 2);
            Assert.True(s.ShipOf(a).Near(s.E[a].M.Pos), "a is not beside their own ship");
            Assert.False(auto.Near(s.E[a].M.Pos));
            Assert.Equal(auto.Pos.X, s.ShipOf(b).Pos.X, 3); Assert.Equal(auto.Pos.X, s.ShipOf(c).Pos.X, 3);
            Assert.True(auto.Near(s.E[b].M.Pos)); Assert.True(auto.Near(s.E[c].M.Pos));
            // 走了再进来的人不带着上一个人挑的落点
            s.LeavePlayer(a); int again = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            Assert.Equal(auto.Pos.X, s.ShipOf(again).Pos.X, 3);
            // 有港口的那一座：挑在台面上落港口；挑旁边的空地就落空地，不硬去港口
            var sp = Open(port); var tp = sp.Terrain; var deck = tp.SpotFor(default(Vec2), false);
            Assert.Equal(ShipLandingKind.Port, deck.Kind);
            Assert.Equal(ShipLandingKind.Port, tp.LandingAt(deck.Pos));
            Assert.Equal(ShipLandingKind.Port, tp.SpotFor(deck.Pos, true).Kind);
            var beside = new Vec2(deck.Pos.X + 60f, deck.Pos.Z);
            Assert.Equal(ShipLandingKind.OpenGround, tp.LandingAt(beside));
            int d = sp.JoinPlayer(-1, MatchRuleSet.UnitRifle, beside); sp.Step();
            Assert.Equal(ShipLandingKind.OpenGround, sp.ShipOf(d).Kind); Assert.Equal(beside.X, sp.ShipOf(d).Pos.X, 2);
        }

        // STN-R51、R52：占领无主产区的那一局——这一号的地貌和种子，没有堡垒，是一局 PvE；文明等级是星球定的；打完不自动再开；地上没捡的不归谁
        [Fact]
        public void TheFightForAnEmptyZoneIsAPveMatchOnItsOwnGroundWithNoFortress()
        {
            var slot = new ZoneId(0, 2);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var r = MatchRuleSet.Create(name, p);
            Assert.True(r.Pve.Active); Assert.Equal(ColonyWorld.CivLevelOf(slot), r.Pve.CivLevel);
            Assert.Equal(ColonyWorld.LandformOf(slot), r.Landform); Assert.Equal(ColonyWorld.SeedOf(slot), r.TerrainSeed);
            Assert.True(Forts.IsNone(r.Pve.Fort.Layout)); Assert.False(r.Pve.HasLandlord); Assert.Equal(0f, r.Pve.RematchAfterSec);
            Assert.True(r.ArriveByShip); Assert.True(r.Pve.Ship);   // STN-R56、TPL-R16：占领的人带着一艘运输船（原来这里断言没有船）
            var s = new Simulation(r);
            Assert.False(s.Terrain.HasFort);
            Assert.True(s.JoinPlayer(-1, MatchRuleSet.UnitRifle) >= 0);
        }

        // 占位堡垒的那几号：有堡垒；有港口的船落在港口上，没有的落在堡垒外面的空地上；每次造出来是同一份
        [Fact]
        public void ThePlaceholderZonesHaveFortresses()
        {
            int ports = 0;
            foreach (int n in ColonyWorld.PlaceholderNumbers)
            {
                var slot = new ZoneId(0, n);
                var s = Open(slot); var t = s.Terrain;
                Assert.True(t.HasFort);
                Assert.Equal(t.PortRoom >= 0 ? ShipLandingKind.Port : ShipLandingKind.OpenGround, t.ShipLandingKind);
                if (t.PortRoom >= 0) ports++;
                Assert.Equal(s.Rules.Pve.Fort.Layout, Open(slot).Rules.Pve.Fort.Layout);
            }
            Assert.True(ports > 0 && ports < ColonyWorld.PlaceholderNumbers.Length);
        }

        // TPL-R04、R05：土卫二 5 级文明，60 个产区里有几个无主产区立着土著堡垒（不是每个都有）；木卫三（1 级）上没有。
        // 土著堡垒的产区能降落参观，船落在堡垒外的空地上（土著堡垒没有港口）；占领它的那一局开得出来，土著堡垒开局就在（TPL-R55，NativeClaimTests）。
        [Fact]
        public void EnceladusIsLevelFiveAndSomeOfItsEmptyZonesHoldNativeFortresses()
        {
            Assert.Equal(new[] { "Ganymede", "Enceladus" }, ColonyWorld.Planets);
            int natives = 0;
            Assert.Equal(new ZoneId(1, 17), ColonyWorld.Of("Enceladus", 17)); Assert.Equal("Enceladus:17", new ZoneId(1, 17).ToString());
            foreach (var slot in ColonyWorld.All())
            {
                bool second = slot.Planet == 1;
                Assert.Equal(second ? 5 : 1, ColonyWorld.CivLevelOf(slot));
                if (!second) { Assert.False(ColonyWorld.IsNative(slot)); continue; }
                Assert.False(ColonyWorld.IsPlaceholder(slot));
                if (!ColonyWorld.IsNative(slot)) { Assert.Null(ColonyWorld.Fort(slot)); continue; }
                natives++;
                var t = Open(slot).Terrain;
                Assert.True(t.FortBuildings > 0, "zone " + slot + ": the native fortress has no buildings");
                Assert.True(t.PortRoom < 0, "zone " + slot + ": a native fortress has no port");
                Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
                Assert.Equal(ColonyWorld.Fort(slot).Parts.Length, MatchRuleSet.Create(ColonyWorld.ClaimName(slot)).Pve.Fort.NativeParts);
            }
            Assert.InRange(natives, 3, 20);
        }

        static string More(Simulation s, int ship)
        {
            int near = 0; string g = "";
            for (int i = 0; i < s.E.Length; i++)
            {
                if (!s.E[i].Alive || s.E[i].Faction != s.Rules.WildFaction) continue;
                float dx = s.E[i].M.Pos.X - s.E[ship].M.Pos.X, dz = s.E[i].M.Pos.Z - s.E[ship].M.Pos.Z; float d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d < 12f) { near++; if (g.Length < 300) g += " [u" + s.E[i].Unit + " d" + d.ToString("0.0") + " t" + s.E[i].Target + " los" + s.Terrain.Los(s.E[i].M.Room, s.E[i].M.Pos, s.E[i].M.Y + 1f, s.E[ship].M.Pos, s.E[ship].M.Y + 1f) + " y" + s.E[i].M.Y.ToString("0.0") + "/" + s.E[ship].M.Y.ToString("0.0") + " r" + s.Rules.Weapons[s.Rules.Units[s.E[i].Unit].Weapon].Range + " ps" + s.Rules.Weapons[s.Rules.Units[s.E[i].Unit].Weapon].ProjectileSpeed + "]"; }
            }
            return " near " + near + g;
        }
        static string Dbg;
        static float Nearest(Simulation s, int ship)
        {
            float best = float.MaxValue;
            for (int i = 0; i < s.E.Length; i++)
                if (s.E[i].Alive && s.E[i].Faction == s.Rules.WildFaction) { float dx = s.E[i].M.Pos.X - s.E[ship].M.Pos.X, dz = s.E[i].M.Pos.Z - s.E[ship].M.Pos.Z; float d = (float)Math.Sqrt(dx * dx + dz * dz); if (d < best) { best = d; Dbg = "native " + i + " unit " + s.E[i].Unit + " target " + s.E[i].Target + " ship " + ship + " atShip " + s.Terrain.AtShip(s.E[i].M.Pos) + " shipDeployed " + s.E[ship].Deployed + " kind " + s.E[ship].Kind + " weapon " + s.Rules.Units[s.E[i].Unit].Weapon; } }
            return best;
        }

        // 占领无主产区时的运输船（STN-R56“玩家只有一个飞船”，TPL-R16“运输船被土著打掉算占领失败”，TPL-R17 第 3 条血量先用双船的数）：
        // 船是场上一个有血量的东西，土著会来打它；被打掉这一局就输了。别的对局里没有这艘船。
        [Fact]
        public void TheClaimersShipCanBeDestroyedAndThatLosesTheClaim()
        {
            var slot = ZoneId.None;   // 一块平原上的空地
            foreach (var z in ColonyWorld.All()) if (!ColonyWorld.IsPlaceholder(z) && !ColonyWorld.IsNative(z) && ColonyWorld.LandformOf(z) == Landform.Plain) { slot = z; break; }
            Assert.True(slot.Valid);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            int ship = s.PveShipEntity;
            Assert.True(ship >= 0); Assert.Equal(MatchRuleSet.UnitShip, s.E[ship].Unit); Assert.Equal(s.Rules.Pve.Defenders, s.E[ship].Faction);
            Assert.Equal(8000f, s.E[ship].Shield);
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            Assert.True(a >= 0);
            // 土著来了会打船：两分钟里船掉过血
            float least = s.E[ship].Shield;
            for (int t = 0; t < 60 * 300 && (s.Phase == PvePhase.None || s.MatchRunning) && least >= 8000f; t++) { s.Step(); least = Math.Min(least, s.E[ship].Shield); }
            Assert.True(least < 8000f, "no native hurt the ship in five minutes on " + slot + " (" + ColonyWorld.LandformOf(slot) + "): tick " + s.Tick + " running " + s.MatchRunning + " phase " + s.Phase + " monsters " + s.MonstersAlive + " player alive " + s.E[a].Alive + " nearest native " + Nearest(s, ship) + " " + Dbg + More(s, ship));
            // 船被打掉：占领失败
            Assert.True(s.MatchRunning);
            s.Damage(-1, -1, 0, ship, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 100000f, 0, 0, -1);
            s.Step();
            Assert.False(s.E[ship].Alive); Assert.False(s.MatchRunning); Assert.Equal(PvePhase.Lost, s.Phase);
            // 别的对局里没有这艘船
            Assert.Equal(-1, new Simulation(MatchRuleSet.Create("pve-zone")).PveShipEntity);
            Assert.False(MatchRuleSet.Create("pve-zone").Pve.Ship); Assert.False(MatchRuleSet.Create(ColonyWorld.RuleName(slot)).Pve.Ship);
        }

        // 群岛上的无主产区（木卫三 2 号）：来的都是会飞的土著，飞在十米高处；它们也打得到停在岛上的船（r388 修：远程按真实距离算够不够得着）
        [Fact]
        public void FlyingNativesCanHurtAShipOnAnIsland()
        {
            var slot = new ZoneId(0, 2);
            Assert.Equal(Landform.Archipelago, ColonyWorld.LandformOf(slot));
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            int ship = s.PveShipEntity, a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            float least = s.E[ship].Shield;
            for (int t = 0; t < 60 * 300 && (s.Phase == PvePhase.None || s.MatchRunning) && least >= 8000f; t++) { s.Step(); least = Math.Min(least, s.E[ship].Shield); }
            Assert.True(least < 8000f, "no native hurt the ship on the island in five minutes: " + Nearest(s, ship) + " " + Dbg + More(s, ship));
            Assert.True(a >= 0);
        }

        // 素材的类别（TPL-R19、R20）：小怪掉的是普通素材，小怪少量掉、精英掉的是高级素材，首领掉的是稀有素材，首领被破坏的部位掉的是部位材料
        [Fact]
        public void MaterialsFallIntoTheFourClasses()
        {
            var r = MatchRuleSet.Create("pve-zone");
            Assert.Equal(r.Materials.Length, r.MaterialClasses.Length);
            Assert.Equal("native-hide", r.Materials[MatchRuleSet.MatHide]); Assert.Equal(MaterialClass.Common, r.MaterialClasses[MatchRuleSet.MatHide]);
            Assert.Equal("native-core", r.Materials[MatchRuleSet.MatCore]); Assert.Equal(MaterialClass.Advanced, r.MaterialClasses[MatchRuleSet.MatCore]);
            Assert.Equal("native-heart", r.Materials[MatchRuleSet.MatHeart]); Assert.Equal(MaterialClass.Rare, r.MaterialClasses[MatchRuleSet.MatHeart]);
            for (int m = 0; m < MatchRuleSet.MatHide; m++) Assert.Equal(MaterialClass.BossPart, r.MaterialClasses[m]);
            Assert.True(r.Growth.BossRareDrops >= 1);
        }

        // 运输船的投入键（TPL-R20）：站在船旁按交互键，背包里的素材全都投进去（和储物箱是同一件事：带回自己的仓库）；离开船边按了不起作用
        [Fact]
        public void TheInteractKeyBesideTheShipPutsEverythingInTheBagIntoIt()
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            int q = s.SlotOf[a];
            Assert.True(s.AtClaimShip(a));
            s.MaterialsOf[q][MatchRuleSet.MatHide] = 5; s.MaterialsOf[q][MatchRuleSet.MatCore] = 2; s.MaterialsOf[q][MatchRuleSet.MatHeart] = 1;
            s.SubmitInteract(a); s.Step();
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatHide]); Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatCore]); Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatHeart]);
            Assert.Equal(5, s.StoredOf[q][MatchRuleSet.MatHide]); Assert.Equal(2, s.StoredOf[q][MatchRuleSet.MatCore]); Assert.Equal(1, s.StoredOf[q][MatchRuleSet.MatHeart]);
            var home = s.TakeHomeMaterials(q);
            Assert.Equal(5, home[MatchRuleSet.MatHide]); Assert.Equal(1, home[MatchRuleSet.MatHeart]);
            // 走开以后按了不起作用
            var m = s.E[a].M; m.Pos = new Vec2(m.Pos.X + 60f, m.Pos.Z); s.E[a].M = m;
            Assert.False(s.AtClaimShip(a));
            s.MaterialsOf[q][MatchRuleSet.MatHide] = 3;
            s.SubmitInteract(a); s.Step();
            Assert.Equal(3, s.MaterialsOf[q][MatchRuleSet.MatHide]); Assert.Equal(5, s.StoredOf[q][MatchRuleSet.MatHide]);
        }

        // TPL-R23“还是给30秒无敌吧，和安全区逻辑一样”：占领无主产区时，人在船边入场、复活后 30 秒无敌——在船周围那一圈里才算；
        // 走出去就没有了；时间到也没有了。别的产区对局不受影响。
        [Fact]
        public void ClaimersAreSafeBesideTheirShipForThirtySecondsAfterArrivingOrRespawning()
        {
            var slot = new ZoneId(0, 4);
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var rules = MatchRuleSet.Create(name, p);
            Assert.Equal(30f, rules.SafeInvulnSec); Assert.Equal(0f, MatchRuleSet.Create("pve-zone").SafeInvulnSec);
            var s = new Simulation(rules);
            int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            Assert.True(s.E[a].M.SafeLeft > 0);
            float shield = s.E[a].Shield;
            s.Damage(-1, -1, s.Rules.WildFaction, a, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 50f, 0, 0, -1);
            Assert.Equal(shield, s.E[a].Shield);   // 无敌：打不动
            // 30 秒到了就没有了
            for (int t = 0; t < 31 * s.Rules.TickHz && s.E[a].M.SafeLeft > 0; t++) s.Step();
            Assert.Equal(0, s.E[a].M.SafeLeft); Assert.True(s.Tick >= 29 * s.Rules.TickHz, "the protection ended after " + s.Tick + " ticks");
            // 只有船周围那一圈算安全区（走出去，人的移动那一步就把无敌清掉——和八角笼的安全区是同一句判断）
            var ship = s.Terrain.ShipLanding; int f = s.Rules.Pve.Defenders;
            Assert.True(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, new Vec2(ship.X + 5f, ship.Z), s.Rules.Zones, f, s.Terrain));
            Assert.False(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, new Vec2(ship.X + s.Rules.Pve.ShipSafeRadius + 2f, ship.Z), s.Rules.Zones, f, s.Terrain));
            Assert.False(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, new Vec2(ship.X + 5f, ship.Z), s.Rules.Zones, s.Rules.WildFaction, s.Terrain));   // 土著不算
            Assert.False(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, new Vec2(ship.X + 5f, ship.Z), s.Rules.Zones, f, new Simulation(MatchRuleSet.Create("pve-zone")).Terrain));
        }

        // TPL-R37：产区的内容按“星球 + 编号”存。客户端取回的那一份写着是哪一号、是不是自己的；还没有产区的人那一份没有号
        [Fact]
        public void AStoredZoneSaysWhichNumberItIsAndWhoseItIs()
        {
            var z = new ZoneState { Landform = Landform.Desert, Seed = 41, Materials = new[] { 3, 0 }, RepairOwed = new float[2], Layout = new Blueprint { Name = "zone" }, Slot = ColonyWorld.Of("Enceladus", 17), Mine = false };
            var back = ZoneState.Parse(z.ToText());
            Assert.Equal(z.Slot, back.Slot); Assert.False(back.Mine); Assert.Equal(Landform.Desert, back.Landform); Assert.Equal(41, back.Seed); Assert.Equal(3, back.Materials[0]);
            z.Mine = true; Assert.True(ZoneState.Parse(z.ToText()).Mine);
            z.Slot = ZoneId.None;   // 还没有产区：只有仓库和钱包
            Assert.False(ZoneState.Parse(z.ToText()).Slot.Valid);
            Assert.Throws<FormatException>(() => ZoneState.Parse(z.ToText().Replace("zone desert 41", "zone desert 41 Enceladus:17")));   // 有号就要说是谁的
            Assert.Throws<ArgumentException>(() => ZoneState.Parse(z.ToText().Replace("zone desert 41", "zone desert 41 Enceladus:99 mine")));
        }

        // 占下来、里面还什么都没有的产区也能游历（TPL-R37：有主人的产区按存着的地貌和种子搭战场，不按编号现算）：就是一片空地，坐船来、船边能走
        [Fact]
        public void AnOwnedZoneWithNothingBuiltCanStillBeVisited()
        {
            var r = MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 1, Landform = Landform.Canyon, TerrainSeed = 77, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + Forts.None, "Infiltration.Mode=None" } });   // 服务器开这种房间时带的两条（ZonePick）：没有建筑，也就没有入口可进
            var s = new Simulation(r);
            int e = s.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            Assert.True(e >= 0);
            for (int k = 0; k < 90; k++) s.Step();
            Assert.True(s.E[e].Alive); Assert.False(s.Terrain.HasFort); Assert.Equal(Landform.Canyon, s.Rules.Landform); Assert.Equal(77, s.Rules.TerrainSeed);
            Assert.NotEqual(ShipLandingKind.None, s.Terrain.ShipLandingKind);   // 没有堡垒：船落在出生点那片空地上（STN-R35）
        }
    }
}
