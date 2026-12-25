// 召集来的 PvE、占领局（STN-R160“人数和难度照实际进去的人算”，PVE-51“开战后不能再进”）：等的人数开局时给（Pve.Party）；
// 有人答应了没来，不再等了就照到了的人数开战（Simulation.StartWithThosePresent、PartySize）；先坐队员，代打补空位。
using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace P0b.Sim.Tests
{
    public class SummonedMatchTests
    {
        static MatchRuleSet Pve(int party) { return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 7, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 3, Party = party, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.EliteEverySec=20", "Growth.ElementDropChance=1" } }); }
        static void Run(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        static FortBuildNetTests.Room Room(int party, int bots) { return new FortBuildNetTests.Room { Host = new ArenaHost(Pve(party), bots) }; }
        static int Seated(ArenaHost h) { int n = 0; foreach (int e in h.Sim.SlotEntity) if (h.Sim.E[e].Deployed) n++; return n; }

        static int Elites(Simulation s) { int n = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Unit == s.Rules.Pve.NativeElite) n++; return n; }
        static void KillAll(Simulation s)
        {
            int p = -1; foreach (int e in s.SlotEntity) if (s.E[e].Deployed) { p = e; break; }
            for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Monster && s.E[i].Faction == s.Rules.WildFaction) s.Damage(p, s.E[p].Faction, 0, i, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e6f, 0, 0, -1);
        }

        [Fact]
        public void TheMatchCountsThoseWhoReallyCame()
        {
            // 说好四个人，来了一个：一直等着；不等了就照一个人开战——之后和一开始就是一个人的那一局一模一样（来多少怪都一样）
            Simulation few = new Simulation(Pve(4)), one = new Simulation(Pve(1)), full = new Simulation(Pve(3));
            Assert.Equal(4, few.PartySize); Assert.Equal(1, one.PartySize);
            Assert.True(few.JoinPlayer(-1, MatchRuleSet.UnitRifle) >= 0);
            Run(few, 2f);
            Assert.Equal(PvePhase.None, few.Phase); Assert.Equal(0, few.MatchTick);
            few = new Simulation(Pve(4));
            few.JoinPlayer(-1, MatchRuleSet.UnitRifle); one.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 3; k++) full.JoinPlayer(-1, MatchRuleSet.UnitRifle);
            few.StartWithThosePresent();
            Assert.Equal(1, few.PartySize);
            Run(few, 60f); Run(one, 60f); Run(full, 60f);
            Assert.Equal(PvePhase.Swarm, few.Phase);
            Assert.Equal(one.StateHash(), few.StateHash()); Assert.Equal(one.MonstersAlive, few.MonstersAlive);
            Assert.True(full.MonstersAlive > one.MonstersAlive, full.MonstersAlive + " monsters for three players, " + one.MonstersAlive + " for one");
            // 精英、肉鸽元素的上限也照到了的人数：把场上的怪都打死，掉出来的一样多，三个人的那一局多
            Assert.True(Elites(one) > 0); Assert.Equal(Elites(one), Elites(few)); Assert.True(Elites(full) > Elites(one));
            foreach (var s in new[] { few, one, full }) KillAll(s);
            Assert.True(one.ElementsDropped > 0); Assert.Equal(one.ElementsDropped, few.ElementsDropped); Assert.True(full.ElementsDropped > one.ElementsDropped);
            // 开战以后再叫它不管用：人走了难度不变
            full.StartWithThosePresent(); Assert.Equal(3, full.PartySize);
            foreach (int e in full.SlotEntity) if (full.E[e].Deployed) { full.LeavePlayer(e); break; }
            full.StartWithThosePresent(); Assert.Equal(3, full.PartySize);
            // 一个人都还没到：按一个人算，来了就开
            var nobody = new Simulation(Pve(4)); nobody.StartWithThosePresent();
            Assert.Equal(1, nobody.PartySize); Run(nobody, 1f); Assert.Equal(PvePhase.None, nobody.Phase);
            nobody.JoinPlayer(-1, MatchRuleSet.UnitRifle); Run(nobody, 0.2f); Assert.Equal(PvePhase.Swarm, nobody.Phase);
        }

        [Fact]
        public void TheGarrisonIsForThoseWhoReallyCame()
        {
            // 有土著堡垒的占领局：驻军的位置按说好的四个人留，上岗的按到了的人数（一个人是 8 只，含首领）
            var slot = ColonyWorld.FirstNative(); string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 4;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            Assert.Equal(19, s.GarrisonCount);
            s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.StartWithThosePresent(); s.Step();
            Assert.Equal(PvePhase.Swarm, s.Phase); Assert.Equal(7, s.GarrisonCount); Assert.Equal(1, s.BossCount);
            for (int k = 0; k < 19; k++) Assert.Equal(k < 7, s.E[s.GarrisonFirst + k].Alive);
        }

        static ArenaHost Pvp(int perSide, int humans)
        {
            var r = MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 5, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" } });
            return new ArenaHost(r, 0) { PvpHumanSide = r.Pve.Defenders, PvpFoe = OpponentProfiles.Find("skilled"), PvpAlly = OpponentProfiles.Find("skilled"), PvpHumans = humans };
        }
        static string Sides(ArenaHost h)
        {
            int mine = 0, bots = 0, foes = 0;
            foreach (int e in h.Sim.SlotEntity) if (h.Sim.E[e].Deployed) { if (h.Sim.E[e].Faction != h.PvpHumanSide) foes++; else if (h.Sim.E[e].Bot) bots++; else mine++; }
            return mine + "+" + bots + " v " + foes;
        }

        [Fact]
        public void ShipPvpStopsWaitingForThoseWhoDidNotCome()
        {
            // 三个人说好一起打，来了两个：一直等着，双方都没有代打；不等了就开战——一方还是三个人，空着的那个由代打补，晚到的进不去
            var room = new FortBuildNetTests.Room { Host = Pvp(3, 3) }; int id, idb;
            var a = room.Connect("a", out id); var b = room.Connect("b", out idb); room.Run(2);
            Assert.Equal(PvePhase.None, room.Host.Sim.Phase); Assert.Equal("2+0 v 0", Sides(room.Host));
            room.Host.StartWithThosePresent(); room.Run(0.5);
            Assert.NotEqual(PvePhase.None, room.Host.Sim.Phase); Assert.Equal("2+1 v 3", Sides(room.Host));
            Assert.Equal(a.Core.Faction, b.Core.Faction);
            var late = room.Connect("c", out id); room.Run(0.5);
            Assert.Equal(Proto.RejectInProgress, late.Core.Rejected);
            // 打到一半走了一个：位子空着，不换成代打；这时再叫也不管用
            room.Host.Disconnect(idb); room.Run(0.5); Assert.Equal("1+1 v 3", Sides(room.Host));
            room.Host.StartWithThosePresent(); room.Run(0.5); Assert.Equal("1+1 v 3", Sides(room.Host));
            // 一个都没到：不自己开打，头一个到了就开
            room = new FortBuildNetTests.Room { Host = Pvp(2, 2) };
            room.Host.StartWithThosePresent(); room.Run(1); Assert.Equal(PvePhase.None, room.Host.Sim.Phase); Assert.Equal("0+0 v 0", Sides(room.Host));
            room.Connect("a", out id); room.Run(0.5); Assert.NotEqual(PvePhase.None, room.Host.Sim.Phase); Assert.Equal("1+1 v 2", Sides(room.Host));
            // 观战的不算到了的人
            room = new FortBuildNetTests.Room { Host = Pvp(2, 2) }; room.Connect("a", out id); room.Connect("w", out id, true); room.Run(1); Assert.Equal(PvePhase.None, room.Host.Sim.Phase); Assert.Equal("1+0 v 0", Sides(room.Host));
            // PvE 走这里也是照到了的人数
            room = Room(3, 0); room.Connect("a", out id); room.Run(1); room.Host.StartWithThosePresent(); room.Run(0.2);
            Assert.Equal(PvePhase.Swarm, room.Host.Sim.Phase); Assert.Equal(1, room.Host.Sim.PartySize);
        }

        [Fact]
        public void ALevelIsPlayedTogetherAndLatecomersStillGetIn()
        {
            // 关卡没有开战这回事：先到的先玩，晚到的照样进得来，和先到的在同一关、同一方
            var room = new FortBuildNetTests.Room { Host = new ArenaHost(MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f }), 0) }; int id;
            var a = room.Connect("a", out id); room.Run(2);
            room.Host.StartWithThosePresent(); room.Run(1);
            var b = room.Connect("b", out id); room.Run(1);
            Assert.True(a.Core.Entity >= 0); Assert.True(b.Core.Entity >= 0); Assert.Equal(0, b.Core.Rejected); Assert.Equal(a.Core.Faction, b.Core.Faction); Assert.Equal(2, Seated(room.Host));
        }

        [Fact]
        public void TheOneWhoClearedTheLevelIsStillNamedAfterLeaving()
        {
            // 甲到终点、离开，席位换了丙来坐：乙看到的仍是甲的昵称；丙没看到那一刻，不知道是谁（不会把自己当成通关的人）
            var room = new FortBuildNetTests.Room { Host = new ArenaHost(MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f }), 0) }; int ida, idb, idc;
            var a = room.Connect("a", out ida); var b = room.Connect("b", out idb); room.Host.SetSessionName(ida, "Ann"); room.Host.SetSessionName(idb, "Bob"); room.Run(0.5);
            Assert.Null(b.Core.InnerClearedName);
            int seat = a.Core.Entity; var goal = room.Host.Sim.Terrain.Course.Goal;
            room.Host.Sim.E[seat].M.Pos = new Vec2(goal.X, goal.Z); room.Host.Sim.E[seat].M.Y = goal.Y; room.Run(0.5);
            Assert.Equal(seat, b.Core.InnerClearedBy); Assert.Equal("Ann", b.Core.InnerClearedName); Assert.False(b.Core.InnerClearedByMe);
            Assert.True(a.Core.InnerClearedByMe);
            room.Host.Disconnect(ida); room.Run(0.5);
            Assert.Null(b.Core.NameOf(seat)); Assert.Equal("Ann", b.Core.InnerClearedName);
            var c = room.Connect("c", out idc); room.Host.SetSessionName(idc, "Cat"); room.Run(0.5);
            Assert.Equal(seat, c.Core.Entity); Assert.Equal(seat, c.Core.InnerClearedBy); Assert.False(c.Core.InnerClearedByMe); Assert.Null(c.Core.InnerClearedName);
            Assert.Equal("Cat", b.Core.NameOf(seat)); Assert.Equal("Ann", b.Core.InnerClearedName);
        }

        [Fact]
        public void TeammatesSitFirstAndBotsFillTheRest()
        {
            // 两个人、要 3 个代打：头一个到了还等着（代打也不进来，不占队友的位子）；第二个到了开战，代打只补剩下的两个空位
            var room = Room(2, 3);
            var a = room.Connect("a", out int ida); room.Run(3);
            Assert.True(a.Core.Entity >= 0); Assert.Equal(PvePhase.None, room.Host.Sim.Phase); Assert.Equal(1, Seated(room.Host));
            var b = room.Connect("b", out int idb); room.Run(1);
            Assert.True(b.Core.Entity >= 0); Assert.Equal(a.Core.Faction, b.Core.Faction);
            Assert.Equal(PvePhase.Swarm, room.Host.Sim.Phase); Assert.Equal(4, Seated(room.Host));
            // 开战以后来的进不去（PVE-51）
            var late = room.Connect("c", out int idc); room.Run(1);
            Assert.Equal(Proto.RejectInProgress, late.Core.Rejected); Assert.True(late.Core.Entity < 0);
            // 第二个没来：不等了，照一个人开战，代打补三个
            room = Room(2, 3);
            a = room.Connect("a", out ida); room.Run(1);
            room.Host.Sim.StartWithThosePresent(); room.Run(1.0 / 30);
            Assert.Equal(PvePhase.Swarm, room.Host.Sim.Phase); Assert.Equal(1, room.Host.Sim.PartySize); Assert.Equal(4, Seated(room.Host));
        }
    }
}
