// 摆位（对局模版第三步，TPL-R01：“把对应的玩家或者土著放在对应的进攻或者防御位置上”；TPL-R09：“如果有必要的话就生成一些堡垒和玩家来测试pve和PvP的战场建立流程”）。
// 每种摆位各搭一个战场、放进玩家，看人出现在该在的地方。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class PlacementTests
    {
        const int Rifle = MatchRuleSet.UnitRifle;
        static float Dist(Vec2 a, Vec2 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dz * dz); }
        static Vec2 At(Simulation s, int i) { var p = s.E[i].M.Pos; return new Vec2(p.X, p.Z); }

        /// <summary>木卫三 8 号那一座占位堡垒（有指挥室）搬到一局主动 PvE 里：和客户端用自己的产区开 PvE 是同一条路（调参给堡垒，参数给地貌和种子）。</summary>
        static Simulation PveWithFort(int party)
        {
            var z = new ZoneId(0, ColonyWorld.PlaceholderNumbers[0]);
            var p = MatchRuleSet.Create("pve-zone").Params; p.Seed = 5; p.DynamicJoin = true; p.CivLevel = 1; p.Party = party;
            p.Landform = ColonyWorld.LandformOf(z); p.TerrainSeed = ColonyWorld.SeedOf(z);
            p.Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(ColonyWorld.Fort(z), ZoneState.Rules(p.Landform, p.TerrainSeed)) };
            return new Simulation(MatchRuleSet.Create("pve-zone", p));
        }

        // 表：每个名字的每一方摆在哪
        [Fact]
        public void TheFlowDecidesWhereEachSideIsPlaced()
        {
            Func<string, int, SidePlace> place = (name, f) => MatchRuleSet.Create(name).Factions[f].Place;
            Assert.Equal(SidePlace.CommandRoom, place("pve-zone", 0));
            Assert.Equal(SidePlace.CommandRoom, place("pve-infiltration-test", 0));
            Assert.Equal(SidePlace.OwnShip, place(ColonyWorld.ClaimName(new ZoneId(0, 2)), 0));   // 占领无主产区：带着一艘运输船，在船边（TPL-R16）
            Assert.Equal(SidePlace.OwnShip, place("zone-visit", 0));
            Assert.Equal(SidePlace.OwnShip, place(ColonyWorld.RuleName(new ZoneId(1, 4)), 0));
            Assert.Equal(SidePlace.OwnShip, place(LandingScene.RuinRules, 0));
            Assert.Equal(SidePlace.OwnShip, place("pvp-squad", 0)); Assert.Equal(SidePlace.OwnShip, place("pvp-squad", 1));   // 小队：和双船一样在自己船边（r503；老写法的 SquadSpawn 这一种摆位删了）
            Assert.Equal(SidePlace.OwnShip, place("pvp-dualship", 0)); Assert.Equal(SidePlace.OwnShip, place("pvp-dualship", 1));   // 双船：两边都在自己船边（r494；原来是老写法的 SquadSpawn）
            Assert.Equal(SidePlace.LevelMark, place("inner-side-test", 0));
            for (int f = 0; f < 4; f++) { Assert.Equal(SidePlace.SafeZone, place("shell-arena", f)); Assert.Equal(SidePlace.SafeZone, place("mini-planet", f)); }
            Assert.Equal(SidePlace.SafeZone, place("cylinder-arena", 0)); Assert.Equal(SidePlace.SafeZone, place("cylinder-arena", 1));
            Assert.Equal(SidePlace.Spawn, place("station", 0)); Assert.Equal(SidePlace.SafeZone, place("station", StationLayout.Red)); Assert.Equal(SidePlace.SafeZone, place("station", StationLayout.Blue));
            foreach (string name in new[] { "arena-4v4", "arena-4v4v4v4", "raid-12v4", "zone-4v4", "solid-yard", "vehicle-yard" })
                for (int f = 0; f < MatchRuleSet.Create(name).Factions.Length; f++) Assert.Equal(SidePlace.Spawn, place(name, f));
            // 带参数再造一遍，摆位不变
            var p = MatchRuleSet.Create("zone-visit").Params; p.Seed = 9;
            Assert.Equal(SidePlace.OwnShip, MatchRuleSet.Create("zone-visit", p).Factions[0].Place);
        }

        // PvE，守方，堡垒有指挥室：两个玩家都在指挥室里出生，各站各的位置；死了也回指挥室
        [Fact]
        public void PveDefendersStartInsideTheCommandRoomOfTheirFortress()
        {
            var s = PveWithFort(2); var t = s.Terrain;
            Assert.True(t.HasFort); Assert.True(t.CommandRoomOpen);
            int a = s.JoinPlayer(-1, Rifle), b = s.JoinPlayer(-1, Rifle); s.Step();
            Assert.True(a >= 0 && b >= 0 && a != b);
            float reach = s.Rules.Pve.Fort.Command.RespawnSpread + 1.5f;
            Assert.True(Dist(At(s, a), t.CommandRespawn(0)) <= reach, "defender a is " + Dist(At(s, a), t.CommandRespawn(0)) + " m from the command room's respawn point");
            Assert.True(Dist(At(s, b), t.CommandRespawn(0)) <= reach);
            Assert.True(Dist(At(s, a), At(s, b)) > 0.5f, "the two defenders stand on the same spot");
        }

        // PvE，守方，没有堡垒、带着一艘运输船（占领无主产区的那一局，STN-R56、TPL-R16）：船停在产区的出生点那片空地上，人在船边
        [Fact]
        public void ClaimersStartBesideTheirTransportShip()
        {
            var z = new ZoneId(0, 2);
            string name = ColonyWorld.ClaimName(z);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(z); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            Assert.False(s.Terrain.HasFort);
            int a = s.JoinPlayer(-1, Rifle); s.Step();
            Assert.True(s.PveShipEntity >= 0 && s.E[s.PveShipEntity].Alive);
            var ship = s.E[s.PveShipEntity].M.Pos;
            Assert.True(Dist(new Vec2(ship.X, ship.Z), s.Rules.Factions[0].Spawn) <= 1f, "the ship is not on the zone's spawn point");
            Assert.True(s.ShipOf(a).Near(s.E[a].M.Pos), "the claimer is not beside the ship");
            int b = s.JoinPlayer(-1, Rifle); s.Step();
            Assert.True(b < 0 || s.ShipOf(b).Near(s.E[b].M.Pos));   // 一队共用一艘：第二个人也在这艘船边
        }

        // 游历，访客：在有指挥室的堡垒里也不进指挥室，出现在自己的船旁边
        [Fact]
        public void VisitorsStartBesideTheirOwnShipNotInTheCommandRoom()
        {
            var z = new ZoneId(0, ColonyWorld.PlaceholderNumbers[0]);
            string name = ColonyWorld.RuleName(z);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true;
            var s = new Simulation(MatchRuleSet.Create(name, p)); var t = s.Terrain;
            Assert.True(t.CommandRoomOpen);
            int a = s.JoinPlayer(-1, Rifle); s.Step();
            Assert.True(s.ShipOf(a).Near(s.E[a].M.Pos));
            Assert.True(Dist(At(s, a), t.CommandRespawn(0)) > 5f);
        }

        // 对等的两方、四方（性能与网络测试用的场景：墙段平地，没有堡垒；zone-4v4 的名字是历史叫法，不是产区的 PvP）：各在各的出生点，离对面的出生点远
        [Fact]
        public void SymmetricPvpSidesStartAtTheirOwnSpawnPoints()
        {
            foreach (string name in new[] { "arena-4v4", "arena-4v4v4v4", "zone-4v4" })
            {
                var r = MatchRuleSet.Create(name); var p = r.Params; p.Seed = 4; p.DynamicJoin = true; p.Monsters = 0;
                var s = new Simulation(MatchRuleSet.Create(name, p));
                for (int f = 0; f < r.Factions.Length; f++)
                {
                    int i = s.JoinPlayer(f, Rifle); Assert.True(i >= 0, name + ": side " + f + " has no seat");
                    s.Step();
                    Assert.True(Dist(At(s, i), s.Rules.Factions[f].Spawn) <= s.Rules.SpawnSpread + 3f, name + ": side " + f + " is " + Dist(At(s, i), s.Rules.Factions[f].Spawn) + " m from its spawn point");
                    for (int g = 0; g < r.Factions.Length; g++) if (g != f) Assert.True(Dist(At(s, i), s.Rules.Factions[g].Spawn) > 20f);
                }
            }
        }

        // PvP，八角笼（单独的一只）：红方在红门那片安全区里，蓝方在蓝门那片
        [Fact]
        public void CageSidesStartInTheirOwnSafeZones()
        {
            var r = MatchRuleSet.Create(new MatchTemplate { Name = "cage-alone", Ground = GroundKind.Cage, Size = 48f, Contest = ContestKind.Pvp, Win = WinKind.CageRounds, OpenJoin = true });
            Assert.Equal(SidePlace.SafeZone, r.Factions[0].Place); Assert.Equal(SidePlace.SafeZone, r.Factions[1].Place);
            var s = new Simulation(r);
            for (int f = 0; f < 2; f++)
            {
                int i = s.JoinPlayer(f, Rifle); s.Step();
                var zv = r.Zones[f]; var at = At(s, i);
                Assert.Equal(f, zv.Owner);
                Assert.True(at.X >= zv.Min.X && at.X <= zv.Max.X && at.Z >= zv.Min.Z && at.Z <= zv.Max.Z, "side " + f + " is at (" + at.X + ", " + at.Z + "), outside its safe zone");
            }
        }

        // PvP，战术小队：在自己那一方船边的出生点（场地给的）旁边
        [Fact]
        public void SquadSidesStartAtASquadSpawnOfTheirOwn()
        {
            var p = MatchRuleSet.Create("pvp-squad").Params; p.Seed = 6; p.DynamicJoin = true;
            var s = new Simulation(MatchRuleSet.Create("pvp-squad", p));
            for (int f = 0; f < 2; f++)
            {
                int i = s.JoinPlayer(f, Rifle); s.Step();
                Assert.True(s.SquadSpawns[f] != null && s.SquadSpawns[f].Length > 0);
                float best = float.MaxValue, other = float.MaxValue;
                foreach (var sp in s.SquadSpawns[f]) best = Math.Min(best, Dist(At(s, i), sp));
                foreach (var sp in s.SquadSpawns[1 - f]) other = Math.Min(other, Dist(At(s, i), sp));
                Assert.True(best <= s.Rules.Squad.SpawnClear + 1f, "side " + f + " is " + best + " m from its nearest squad spawn");
                Assert.True(other > best);
            }
        }

        // 关卡：在起点
        [Fact]
        public void LevelPlayersStartAtTheLevelsMark()
        {
            var p = MatchRuleSet.Create("inner-side-test").Params; p.Seed = 2; p.DynamicJoin = true;
            var s = new Simulation(MatchRuleSet.Create("inner-side-test", p));
            int i = s.JoinPlayer(0, Rifle); s.Step();
            Assert.True(Dist(At(s, i), s.InnerMark(i).Pos) <= 2.5f);
        }

        // 进攻的土著：从产区的边上进来（WLD-46），不出现在堡垒里
        [Fact]
        public void AttackingNativesComeInFromTheEdgeOfTheZone()
        {
            var s = PveWithFort(1); var t = s.Terrain;
            int a = s.JoinPlayer(-1, Rifle);
            float size = s.Rules.ArenaSize; int seen = 0;
            var known = new System.Collections.Generic.HashSet<int>();
            for (int tick = 0; tick < 60 * 40 && seen < 5; tick++)
            {
                s.Step();
                for (int i = 0; i < s.E.Length; i++)
                {
                    if (!s.E[i].Alive || s.E[i].Kind != EntityKind.Monster) { known.Remove(i); continue; }
                    if (!known.Add(i)) continue;   // 这一步新出现的
                    var at = At(s, i); float edge = Math.Min(Math.Min(at.X, size - at.X), Math.Min(at.Z, size - at.Z));
                    Assert.True(edge < 40f, "a native appeared " + edge + " m from the edge of the zone");
                    Assert.True(Dist(at, t.FortCentre) > 100f);
                    seen++;
                }
            }
            Assert.True(seen > 0, "no native appeared in 40 seconds");
            Assert.True(a >= 0);
        }
    }
}
