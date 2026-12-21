// 游历和柜台远程落下的建筑也要 20 秒建造（STN-R72.2“都要 20 秒，可加速”——游历、PvE 对局里落下都从一成血建 20 秒，站旁边 3 秒后加速；柜台远程落下也一样）：
// 游历里堡垒只是场地，没有建筑的实体——在建的只有“还要多少步”：没建成不算数（入口进不去、面板上的数不算它），没人在场也按时间往前建，
// 站定的人让它加快（STN-R72.3“每人加一倍，可叠加”），在场的客户端收到在建的进度（SBuildPace）自己往前推着画。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using Room = P0b.Sim.Tests.FortBuildNetTests.Room;
using NetT = P0b.Sim.Tests.FortBuildNetTests;

namespace StarStaker.Sim.Tests
{
    public class VisitBuildTests
    {
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static readonly Terrain Ground = ZoneFort.Ground(R);
        static Vec2 Spawn { get { return Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land); } }

        /// <summary>产区里立着的一座：一段墙、能源设施、指挥室。</summary>
        static ZoneState Zone()
        {
            var e = new VehicleEditor(true) { Name = "standing" };
            e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, e.ToBlueprint(), (float)Math.Round(Spawn.X), (float)Math.Round(Spawn.Z) + 30f, 0, true, R, Ground);
            Assert.True(placed.Result != null, string.Join("; ", placed.Problems));
            return new ZoneState { Landform = R.Landform, Seed = R.TerrainSeed, Materials = new int[R.Materials.Length], RepairOwed = new float[R.Materials.Length], Layout = placed.Result, Slot = new ZoneId(ColonyWorld.PlanetIndex("Enceladus"), 57) };
        }

        /// <summary>在堡垒北边的空地上加建一段墙（地主在柜台或地面上落的那一下）。</summary>
        static ZonePlacement AddWall(ZoneState z)
        {
            var e = new VehicleEditor(true) { Name = "one wall" }; e.PlaceOnGround(Piece("wall 8 m"), 0f, 0f, 0f, 0f, 0f);
            var placed = ZoneFort.Place(z.Layout, e.ToBlueprint(), (float)Math.Round(Spawn.X), (float)Math.Round(Spawn.Z) + 54f, 0, false, R, Ground);
            Assert.True(placed.Valid, string.Join("; ", placed.Problems));
            return placed;
        }

        static Room VisitRoom(ZoneState z, params string[] more)
        {
            var p = new MatchParams { Seed = 1, Landform = z.Landform, TerrainSeed = z.Seed, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(z.Layout, ZoneState.Rules(z.Landform, z.Seed)) }.Concat(more).ToArray() };
            return new Room { Host = new ArenaHost(MatchRuleSet.Create("zone-visit", p), 0) };
        }

        /// <summary>落下那段墙：新零件要 seconds 秒，旧的都是建好的。返回新墙是第几栋。</summary>
        static int SwapInWall(Room room, ZoneState z, float seconds, out ZonePlacement placed)
        {
            placed = AddWall(z);
            long now = 1000;
            var at = BuildPace.AfterPlacing(placed.OldIndex, null, now, new BuildRules { Seconds = seconds });
            var left = BuildPace.LeftTicks(BuildPace.LeftSeconds(at, now), room.Host.Rules.TickHz);
            Assert.True(room.Host.SwapZoneFort(placed.Result, null, room.Now, left));
            var sim = room.Host.Sim; int wall = -1;
            for (int b = 0; b < sim.Terrain.FortBuildings; b++) if (sim.UnderConstruction(b)) { Assert.Equal(-1, wall); wall = b; }
            Assert.True(wall >= 0, "nothing is under construction");
            return wall;
        }

        static void StandBy(Simulation sim, int who, int building, float away)
        {
            var u = sim.Terrain.Fort.Units[building];
            sim.E[who].M.Pos = new Vec2(u.Max.X + away, (u.Min.Z + u.Max.Z) * 0.5f); sim.E[who].M.Vel = new Vec2(0f, 0f);
        }

        [Fact]
        public void ABuildingPlacedDuringAVisitTakesTwentySecondsAndDoesNotCountUntilItIsBuilt()
        {
            var z = Zone();
            var room = VisitRoom(z, "Infiltration.InstantForTest=true");
            var a = room.Connect(NetT.Me, out int ida); room.Run(0.3);
            var sim = room.Host.Sim; int hz = sim.Rules.TickHz;
            int wall = SwapInWall(room, z, 20f, out var placed);
            Assert.Equal(4, sim.Terrain.FortBuildings);
            StandBy(sim, a.Core.Entity, wall, 30f);   // 离得远：不帮着建
            // 在建的：挡路（场地上已经有它），但不算数——入口进不去；建好的那几栋照常能进
            Assert.True(sim.Terrain.FortEntranceReachable(wall));
            Assert.False(sim.EntranceOpen(wall));
            Assert.Equal(3, Enumerable.Range(0, 4).Count(b => !sim.UnderConstruction(b)));
            Assert.InRange(sim.BuildingBuildLeft(wall), 20 * hz - 1, 20 * hz);
            room.Run(0.3);
            // 客户端收到了在建的进度：这一栋还要差不多 20 秒，旁边没人；别的栋不在建
            Assert.Equal(4, a.Core.BuildLeft.Length);
            Assert.InRange(a.Core.BuildLeft[wall], 19 * hz, 20 * hz);
            Assert.Equal(0, a.Core.BuildHelp[wall]);
            Assert.Equal(1, a.Core.BuildLeft.Count(l => l > 0));
            Assert.False(Simulation.EntranceOpenFor(a.Core.Rules, a.Core.Terrain, wall, true, BuildingDown.Constructing));
            // 之后进来的人也知道它在建
            var late = room.Connect(NetT.Other, out int idl); room.Run(0.3);
            StandBy(sim, late.Core.Entity, wall, 30f);
            Assert.InRange(late.Core.BuildLeft[wall], 18 * hz, 20 * hz);

            room.Run(10.0);
            Assert.True(sim.UnderConstruction(wall));   // 10 秒多：没人帮，还没建成
            Assert.InRange(sim.BuildingBuildLeft(wall), 8 * hz, 10 * hz);
            int paceBefore = a.Core.BuildPaceSeq;
            room.Run(10.0);
            Assert.False(sim.UnderConstruction(wall));  // 20 秒多：建成了
            Assert.Equal(0, sim.BuildingBuildLeft(wall));
            Assert.True(sim.EntranceOpen(wall));        // 建成了才算数
            Assert.True(a.Core.BuildPaceSeq > paceBefore);
            Assert.Equal(0, a.Core.BuildLeft.Count(l => l > 0));
            Assert.All(sim.FortPartBuildLeft(), l => Assert.Equal(0, l));
        }

        [Fact]
        public void StandingStillBesideItSpeedsItUpInAVisitToo()
        {
            var z = Zone();
            var room = VisitRoom(z);
            // STN-R75“访客是不能在地主产区里建造，但是可以帮建”：站定了算帮着建的不分地主、好友、访客——这里 a 是地主，b 是路过的访客
            room.Host.LandlordKey = NetT.Me;
            var a = room.Connect(NetT.Me, out int ida); var b = room.Connect(NetT.Other, out int idb); room.Run(0.3);
            var sim = room.Host.Sim; int hz = sim.Rules.TickHz;
            int wall = SwapInWall(room, z, 20f, out var placed);
            StandBy(sim, a.Core.Entity, wall, 1.5f); StandBy(sim, b.Core.Entity, wall, 30f);
            room.Run(2.5);
            Assert.Equal(0, sim.BuildHelpers(wall));   // 还没站满 3 秒
            room.Run(1.0);
            Assert.Equal(1, sim.BuildHelpers(wall));   // 地主站定了算一个
            Assert.Equal(1, a.Core.BuildHelp[wall]);   // 客户端也知道旁边站了一个人
            // 站满 3 秒以后 2 倍速：3.5 秒走了 3.5 秒的量，剩下 16.5 秒的量用 8.25 秒
            int left = sim.BuildingBuildLeft(wall);
            room.Run(4.0);
            Assert.InRange(left - sim.BuildingBuildLeft(wall), 2 * 4 * hz - 4, 2 * 4 * hz + 4);
            // 访客也站定：3 倍（访客不能建，但能帮着建）
            StandBy(sim, b.Core.Entity, wall, 2.0f);
            room.Run(3.3);
            Assert.Equal(2, sim.BuildHelpers(wall));
            Assert.Equal(2, b.Core.BuildHelp[wall]);
            room.Run(5.0);
            Assert.False(sim.UnderConstruction(wall));
        }

        // STN-R79“改成每个指挥室都能开菜单”：堡垒里加建出来的第二间指挥室也认得出是指挥室；复活点、储物箱那些还只在第一间
        [Fact]
        public void EveryCommandRoomInTheFortressCountsAsACommandRoom()
        {
            var z = Zone();
            var e = new VehicleEditor(true) { Name = "second command room" }; e.PlaceOnGround(Piece("command room"), 0f, 0f, 0f, 0f, 0f);
            var placed = ZoneFort.Place(z.Layout, e.ToBlueprint(), (float)Math.Round(Spawn.X), (float)Math.Round(Spawn.Z) + 60f, 0, false, R, Ground);
            Assert.True(placed.Result != null, string.Join("; ", placed.Problems));
            var room = VisitRoom(z); room.Run(0.1);
            Assert.True(room.Host.SwapZoneFort(placed.Result, null, room.Now));
            var t = room.Host.Sim.Terrain; int rooms = 0, first = 0, energy = 0;
            for (int i = 0; i < t.Fort.Parts.Length; i++)
            {
                int k = t.FortRoomOfPart[i];
                if (k < 0) continue;
                var c = new Vec2(t.Fort.Parts[i].Pos.X, t.Fort.Parts[i].Pos.Z); float y = t.FieldHeight(c.X, c.Z);
                Assert.Equal(k, t.FortRoomAt(Terrain.MainRoom, c, y));
                bool command = t.Fort.Parts[i].Kind == FacilityKind.Command;
                Assert.Equal(command, t.InCommandRoom(Terrain.MainRoom, c, y));
                if (command) { rooms++; if (t.CommandAt(Terrain.MainRoom, c, y) == 0) first++; } else energy++;
            }
            Assert.Equal(2, rooms); Assert.Equal(1, first); Assert.True(energy > 0);
            Assert.False(t.InCommandRoom(Terrain.MainRoom, new Vec2(Spawn.X, Spawn.Z), t.FieldHeight(Spawn.X, Spawn.Z)));
        }

        // 客户端画读条用的式子和服务器每一步走的是同一条
        [Fact]
        public void TheClientExtrapolatesProgressWithTheSameFormulaTheServerSteps()
        {
            var rules = MatchRuleSet.Create("zone-visit"); int hz = rules.TickHz; var b = rules.Pve.Build;
            Assert.Equal(20f, b.Seconds); Assert.True(b.Swap);
            Assert.Equal(1, BuildPace.StepsPerTick(b, 0)); Assert.Equal(2, BuildPace.StepsPerTick(b, 1)); Assert.Equal(5, BuildPace.StepsPerTick(b, 4));
            Assert.Equal(0f, BuildPace.Done01(rules, 20 * hz, 0, 0f), 3);
            Assert.Equal(0.5f, BuildPace.Done01(rules, 20 * hz, 0, 10f), 3);
            Assert.Equal(0.5f, BuildPace.Done01(rules, 20 * hz, 1, 5f), 3);     // 一个人站定：2 倍
            Assert.Equal(0.75f, BuildPace.Done01(rules, 10 * hz, 0, 5f), 3);
            Assert.Equal(1f, BuildPace.Done01(rules, 10 * hz, 4, 60f), 3);
        }

        // 存在产区上的是“每块零件什么时候建成”：没人在场时间也照走；留下的旧零件照原来的时间，新放的从落下那一刻起 20 秒
        [Fact]
        public void StoredBuildTimesRunOnTheClockWhileNobodyIsThere()
        {
            var b = new BuildRules();
            // 落之前：3 块零件，第 1 块还要 7.2 秒。落了以后：旧的 0、1、2 在新的 1、2、3，新的 0 和 4 是新放的
            var at = BuildPace.AfterPlacing(new[] { -1, 0, 1, 2, -1 }, new[] { 0f, 7.2f, 0f }, 5000, b);
            Assert.Equal(new long[] { 5020, 0, 5008, 0, 5020 }, at);
            string text = BuildPace.BuiltAtText(at, 5000);
            Assert.Equal("5020,0,5008,0,5020", text);
            Assert.Equal(at, BuildPace.ParseBuiltAt(text, 5));
            Assert.Throws<FormatException>(() => BuildPace.ParseBuiltAt(text, 4));
            Assert.Throws<FormatException>(() => BuildPace.ParseBuiltAt("5020,x", 2));
            Assert.Null(BuildPace.ParseBuiltAt("", 5));
            // 过了 10 秒：没人在场也走了 10 秒
            Assert.Equal(new[] { 10f, 0f, 0f, 0f, 10f }, BuildPace.LeftSeconds(at, 5010));
            Assert.Equal("5020,0,0,0,5020", BuildPace.BuiltAtText(at, 5010));
            // 过了 20 秒：都建好了，写成空的
            Assert.Null(BuildPace.LeftSeconds(at, 5020));
            Assert.Equal("", BuildPace.BuiltAtText(at, 5020));
            Assert.Null(BuildPace.LeftTicks(null, 30));
            Assert.Equal(new[] { 300, 0, 1 }, BuildPace.LeftTicks(new[] { 10f, 0f, 0.01f }, 30));
        }

        // 产区那份文字：有在建的才多一个词（每块零件还要多少秒）；都建好了的和原来一个样。面板上的数不算还在建的
        [Fact]
        public void TheZoneTextCarriesSecondsLeftAndThePanelDoesNotCountWhatIsStillBeingBuilt()
        {
            var z = Zone();
            string plain = z.ToText();
            Assert.Null(ZoneState.Parse(plain).BuildLeft); Assert.False(z.Building);
            var all = ZoneSummary.Of(z, R);
            Assert.Equal(0, all.BuildingParts); Assert.Equal(0f, all.BuildLeftSec);
            Assert.True(all.Supply > 0f); Assert.Empty(all.Missing);

            var placed = AddWall(z);
            var grown = new ZoneState { Landform = z.Landform, Seed = z.Seed, Materials = z.Materials, RepairOwed = z.RepairOwed, Layout = placed.Result, Slot = z.Slot };
            var built = ZoneSummary.Of(grown, R);
            grown.BuildLeft = new float[placed.Result.Parts.Length];
            int fresh = 0;
            for (int i = 0; i < grown.BuildLeft.Length; i++) if (placed.OldIndex[i] < 0) { grown.BuildLeft[i] = 12.5f; fresh++; }
            Assert.True(fresh > 0 && grown.Building);
            var back = ZoneState.Parse(grown.ToText());
            Assert.Equal(grown.BuildLeft, back.BuildLeft);
            Assert.Equal(grown.ToText(), back.ToText());
            var s = ZoneSummary.Of(back, R);
            Assert.Equal(fresh, s.BuildingParts); Assert.Equal(12.5f, s.BuildLeftSec);
            Assert.Equal(built.Walls - 1, s.Walls);             // 在建的那段墙不算
            Assert.Equal(all.Walls, s.Walls); Assert.Equal(all.Facilities, s.Facilities); Assert.Equal(all.Supply, s.Supply);

            // 整座都还在建：外墙、设施、发电都是 0
            for (int i = 0; i < grown.BuildLeft.Length; i++) grown.BuildLeft[i] = 20f;
            var none = ZoneSummary.Of(grown, R);
            Assert.True(none.Built); Assert.Equal(0, none.Walls); Assert.Equal(0, none.Facilities); Assert.Equal(0f, none.Supply);
            // 写错了块数的读不了
            string bad = grown.ToText().Replace(ZoneRepair.ListText(grown.BuildLeft), "1,2");
            Assert.Throws<FormatException>(() => ZoneState.Parse(bad));
        }
    }
}
