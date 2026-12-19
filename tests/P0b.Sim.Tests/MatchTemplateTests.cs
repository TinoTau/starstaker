// 对局模版（TPL-R01、R03、R06；V0.27.6）：每个规则集的名字是一张模版，经“搭战场”的流程造出来。
// 第二步的验收之一：造出来的规则集和原来一个名字一个函数时逐项相同——那是重构当时把 31 个规则集整份写成文字、前后对比做的（一次性的，不在这里）；
// 这里守的是表和造出来的规则集对得上：表上写的地形、对抗、双方、产区数据，就是规则集里的那些开关。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class MatchTemplateTests
    {
        // 每个名字都有一张模版；模版的名字就是规则集的名字；按名字取和按模版搭是同一份
        [Fact]
        public void EveryRuleSetNameIsATemplateAndBuildsTheSameRules()
        {
            foreach (string name in MatchRuleSet.Names)
            {
                var t = MatchRuleSet.TemplateOf(name);
                Assert.Equal(name, t.Name);
                var r = MatchRuleSet.Create(t);
                Assert.Equal(name, r.Name);
                Assert.Null(MatchRuleSet.FirstDifference(r, MatchRuleSet.Create(name)));
            }
            Assert.Throws<ArgumentException>(() => MatchRuleSet.TemplateOf("no-such-match"));
        }

        // 一 地形：表上写的形状就是规则集里的那些开关
        [Fact]
        public void TheGroundColumnIsWhatTheRulesSay()
        {
            foreach (string name in MatchRuleSet.Names)
            {
                var t = MatchRuleSet.TemplateOf(name); var r = MatchRuleSet.Create(name);
                bool sphere = r.SphereRadius > 0f, tube = r.ShellCirc > 0f;
                Assert.Equal(t.Ground == GroundKind.ShellInside, sphere && !r.SphereOuter);
                Assert.Equal(t.Ground == GroundKind.MiniPlanet, sphere && r.SphereOuter);
                Assert.Equal(t.Ground == GroundKind.Cylinder || (t.Ground == GroundKind.Cage && t.InStation), tube);
                Assert.Equal(t.Ground == GroundKind.Cage && t.InStation, r.StationCage);
                Assert.Equal(t.Ground == GroundKind.Level, r.Inner.Enabled);
                Assert.Equal(t.Ground == GroundKind.Yard && t.Vehicles, r.Yard.Enabled);
                Assert.Equal(t.Ground == GroundKind.Zone || t.Ground == GroundKind.Mirrored || (t.Ground == GroundKind.Yard && t.Vehicles), r.LandformTerrain);
                if (t.Ground == GroundKind.Zone) Assert.Equal(768f, r.ArenaSize);
                if (t.Ground != GroundKind.Level && !(t.Ground == GroundKind.Cage && t.InStation)) Assert.Equal(t.Size, r.ArenaSize);
            }
        }

        // 二 对抗、三 双方、四 产区数据、附加项
        [Fact]
        public void TheContestSidesZoneAndExtrasColumnsAreWhatTheRulesSay()
        {
            foreach (string name in MatchRuleSet.Names)
            {
                var t = MatchRuleSet.TemplateOf(name); var r = MatchRuleSet.Create(name);
                bool shipPvp = t.Contest == ContestKind.Pvp && t.Win == WinKind.Default && Array.Exists(t.Sides, side => side.Ship);   // 坐船来打的 PvP：产区 PvP（r442），双船的新写法 pvp-dualship（r494）
                Assert.Equal(shipPvp, name == "pvp-zone" || name == "pvp-dualship" || name == "pvp-squad");   // 小队的新写法（r499）
                Assert.Equal(t.Contest == ContestKind.Pve || shipPvp, r.Pve.Enabled);   // 产区对局：主动 PvE，和坐船来打的 PvP（同一套）
                if (t.Win == WinKind.None) Assert.Equal("none", r.WinEvaluator);
                if (t.Win == WinKind.CageRounds) { Assert.Equal(180f, r.RoundSec); Assert.Equal(10, r.RoundsPerTerrain); }
                Assert.Equal(t.OpenJoin, r.DynamicJoin);
                Assert.Equal(t.Growth != GrowthKind.Off, r.Growth.Enabled);
                Assert.Equal(t.ArriveByShip, r.ArriveByShip);
                if (t.Infiltration.HasValue) Assert.Equal(t.Infiltration.Value, r.Infiltration.Mode);
                if (t.Sides.Length > 0)
                {
                    Assert.Equal(t.Sides.Length, r.Factions.Length);
                    for (int f = 0; f < t.Sides.Length; f++) Assert.Equal(t.Sides[f].Seats, r.Factions[f].Players);
                }
                else Assert.True(t.Ground == GroundKind.Cage || t.Ground == GroundKind.ShellInside || t.Ground == GroundKind.MiniPlanet || t.Ground == GroundKind.Cylinder, name + ": no sides in the table");
                // 游历都是访客、坐船来、没有对抗；主动 PvE 是玩家守、堡垒归玩家
                foreach (var side in t.Sides)
                {
                    Assert.Equal(side.Who == SideWho.Visitors, side.Role == SideRole.Visit);
                    if (side.Who == SideWho.Visitors) { Assert.Equal(ContestKind.None, t.Contest); Assert.True(t.ArriveByShip); }
                    if (t.Contest == ContestKind.Pve) { Assert.Equal(SideRole.Defend, side.Role); Assert.True(side.OwnsFort); }
                    Assert.False(side.CanBuild);   // 对局里建堡垒的那种还没有（TPL-R03、R06）
                }
            }
        }

        // 带前缀的名字也是模版：星球上的产区（游历、占领）
        [Fact]
        public void PlanetZonesAreTemplatesToo()
        {
            var z = ColonyWorld.Of("Enceladus", 5);
            var visit = MatchRuleSet.TemplateOf(ColonyWorld.RuleName(z)); var claim = MatchRuleSet.TemplateOf(ColonyWorld.ClaimName(z));
            Assert.Equal(ZoneSource.Planet, visit.Zone); Assert.Equal(z, visit.ZoneId); Assert.Equal(ContestKind.None, visit.Contest); Assert.Equal(SideWho.Visitors, visit.Sides[0].Who);
            Assert.Equal(ZoneSource.Planet, claim.Zone); Assert.Equal(z, claim.ZoneId); Assert.Equal(ContestKind.Pve, claim.Contest); Assert.Equal(SideRole.Defend, claim.Sides[0].Role);
            Assert.Equal(GroundKind.Zone, visit.Ground); Assert.Equal(GroundKind.Zone, claim.Ground);
        }

        // 单独的一只八角笼搭得出来（TPL-R03：要放到游轮比赛和团队副本；现在还没有哪个名字用它）：48 米八边形、红蓝各 4、分回合、两片安全区
        [Fact]
        public void AStandaloneCageCanBeBuilt()
        {
            var r = MatchRuleSet.Create(new MatchTemplate { Name = "cage-alone", Ground = GroundKind.Cage, Size = 48f, Contest = ContestKind.Pvp, Win = WinKind.CageRounds, OpenJoin = true });
            Assert.True(r.Octagon); Assert.False(r.StationCage); Assert.Equal(48f, r.ArenaSize);
            Assert.Equal(2, r.Factions.Length); Assert.Equal(4, r.Factions[0].Players); Assert.Equal(4, r.Factions[1].Players);
            Assert.Equal(180f, r.RoundSec); Assert.Equal(2, r.Zones.Count);
            var s = new Simulation(r);
            Assert.True(s.JoinPlayer(0, MatchRuleSet.UnitRifle) >= 0);
        }

        // TPL-R10（归档 DSH-07、WLD-52、57）：一个产区只有一座堡垒、一个主人；产区上的 PvP 只能是地主守、别人乘运输船登陆进攻——
        // 两个或四个堡垒对抗、对等的几方，这样的模版搭不出来
        [Fact]
        public void PvpOnAZoneIsTheLandlordDefendingAgainstPlayersLandingFromShips()
        {
            Func<TemplateSide[], MatchTemplate> zonePvp = sides => new MatchTemplate { Name = "zone-pvp-try", Ground = GroundKind.Zone, Size = 768f, Contest = ContestKind.Pvp, OpenJoin = true, Zone = ZoneSource.BuiltIn, Sides = sides };
            Func<TemplateSide> landlord = () => new TemplateSide { Who = SideWho.Players, Role = SideRole.Defend, Seats = 4, OwnsFort = true };
            Func<bool, TemplateSide> attacker = ship => new TemplateSide { Who = SideWho.Players, Role = SideRole.Attack, Seats = 4, Ship = ship, Pods = true };
            Func<TemplateSide> equal = () => new TemplateSide { Who = SideWho.Players, Role = SideRole.Symmetric, Seats = 4 };
            // 对等的两方、四方
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { equal(), equal() })));
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { equal(), equal(), equal(), equal() })));
            // 两座堡垒、两个主人
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { landlord(), landlord() })));
            // 进攻方不坐运输船
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { landlord(), attacker(false) })));
            // 只有地主、没有进攻方
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { landlord() })));
            // 堡垒的主人却是进攻方
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { new TemplateSide { Who = SideWho.Players, Role = SideRole.Attack, Seats = 4, Ship = true, OwnsFort = true }, attacker(true) })));
            // 两方进攻（r442：产区 PvP 是地主一方对进攻的一方）
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create(zonePvp(new[] { landlord(), attacker(true), attacker(true) })));
            // 地主守、别人乘运输船进攻：模版是成立的（对局本身见 ZonePvpTests）
            var r = MatchRuleSet.Create(zonePvp(new[] { landlord(), attacker(true) }));
            Assert.Equal(2, r.Factions.Length); Assert.Equal(SidePlace.CommandRoom, r.Factions[0].Place); Assert.Equal(SidePlace.OwnShip, r.Factions[1].Place);
            // 现有的名字里产区上的 PvP 只有 pvp-zone 一个（r442 以前一个都没有）；名字里带 zone 的那三个测试场景不是产区
            foreach (string name in MatchRuleSet.Names)
            {
                var t = MatchRuleSet.TemplateOf(name);
                Assert.Equal(name == "pvp-zone", t.Ground == GroundKind.Zone && t.Contest == ContestKind.Pvp);
                if (name.StartsWith("zone-4v4")) { Assert.Equal(GroundKind.Walls, t.Ground); Assert.False(MatchRuleSet.Create(name).LandformTerrain); }
            }
        }

        // 第四步：入口 → 模版。每个入口的词不重样；名字固定的入口指向一个认识的规则集；
        // 能换产区数据（自己的产区、自己存的堡垒）的正好是产区数据为“内置的那一座”的那三个；调参文件只管其中的主动 PvE
        [Fact]
        public void EveryEntryPicksATemplate()
        {
            var keys = new System.Collections.Generic.HashSet<string>();
            var swappable = new System.Collections.Generic.List<string>(); var zonePve = new System.Collections.Generic.List<string>();
            foreach (var e in MatchEntries.All)
            {
                Assert.True(keys.Add(e.Key), "entry '" + e.Key + "' is listed twice");
                if (e.Name == EntryName.Fixed || e.Name == EntryName.VehicleYard)
                {
                    Assert.True(Array.IndexOf(MatchRuleSet.Names, e.RuleSet) >= 0, "entry '" + e.Key + "' points at '" + e.RuleSet + "', which is not a rule set");
                    Assert.Equal(e.RuleSet, e.RuleSetFor(null, null, ZoneId.None));
                    Assert.Equal(e.RuleSet, e.Template.Name);
                }
                if (e.ZoneSwappable) swappable.Add(e.Key);
                if (e.ZonePve) zonePve.Add(e.Key);
            }
            Assert.Equal(new[] { "pve", "pvp", "infiltration", "visit" }, swappable.ToArray());   // 产区 PvP 也换得了产区数据（zone=：打的是地主存着的那一座）
            Assert.Equal(new[] { "pve", "infiltration" }, zonePve.ToArray());
            var z = ColonyWorld.Of("Enceladus", 5);
            Assert.Equal(ColonyWorld.RuleName(z), MatchEntries.Find("colony").RuleSetFor(null, null, z));
            Assert.Equal(ColonyWorld.ClaimName(z), MatchEntries.Find("claim").RuleSetFor(null, null, z));
            Assert.Equal(MatchRuleSet.InnerLevelPrefix + "abc", MatchEntries.Find("level").RuleSetFor("abc", null, ZoneId.None));
            Assert.Equal(MatchRuleSet.VehicleYardPrefix + "car", MatchEntries.Find("vehicleyard").RuleSetFor(null, "car", ZoneId.None));
            Assert.Throws<ArgumentException>(() => MatchEntries.Find("level").RuleSetFor(null, null, ZoneId.None));
            Assert.Throws<ArgumentException>(() => MatchEntries.Find("fortinner").RuleSetFor(null, null, ZoneId.None));
            Assert.Null(MatchEntries.Find("no-such-entry"));
            Assert.False(MatchEntries.Find("cylinder").Room); Assert.DoesNotContain("cylinder", MatchEntries.RoomKeys);
            // 客户端大厅里的那些词都在表里
            foreach (string k in new[] { "shell", "planet", "pve", "squad", "dualship", "solidyard", "innerside", "innerpuzzle", "innerbox", "level", "visit", "vehicleyard", "airfort", "landruin", "landfull", "station", "colony", "claim" })
                Assert.True(MatchEntries.Find(k) != null && MatchEntries.Find(k).Room, k);
        }
    }
}
