// 指挥室（ARC-R350 至 R363，用户 2026-12-14）第一步：它是一种功能设施，每座堡垒必须有；不是内部世界、不能挂关卡；
// 没有指挥室的旧堡垒补建以后才能开局。室内、复活、储物箱、传送门在后面几步。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 有指挥室的堡垒，守方玩家入场就在指挥室里（ARC-R350、R351）：变小、只能走路、打不到。指挥室以前写的测试看的都是外面的事（打怪、修墙、造车……），
    /// 它们的开场用这个把刚入场的人放到外面原来出生的地方（堡垒的出生点），其余原样；看指挥室本身的测试不用它。
    /// </summary>
    internal static class Outdoors
    {
        public static int Out(Simulation s, int e)
        {
            if (e < 0 || !s.Sheltered(e)) return e;
            Vec2 at = s.Rules.Factions[s.E[e].Faction].Spawn;
            float r = s.Rules.Units[s.E[e].Unit].Radius;
            // 出生点上已经站了人、或者放不下，就往旁边挪（固定的几个方位，不用随机数）
            for (int k = 0; k < 64; k++)
            {
                Vec2 q = at + new Vec2((k % 8) * 1.5f, (k / 8) * 1.5f);
                bool taken = s.Terrain.CircleBlocked(Terrain.MainRoom, q.X, q.Z, r);
                for (int j = 0; j < s.Count && !taken; j++)
                    taken = j != e && s.E[j].Deployed && s.E[j].Alive && s.E[j].M.Room == Terrain.MainRoom && Vec2.DistSq(s.E[j].M.Pos, q) < 1.5f * 1.5f;
                if (!taken) { at = q; break; }
            }
            s.E[e].M.Room = (byte)Terrain.MainRoom; s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0f, 0f);
            s.E[e].M.Y = s.Terrain.FieldHeight(at.X, at.Z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
            return e;
        }
    }

    public class CommandRoomTests
    {
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static readonly Terrain Ground = ZoneFort.Ground(R);

        /// <summary>一段墙、一座能源设施；要不要指挥室。</summary>
        static VehicleEditor Fort(bool command)
        {
            var e = new VehicleEditor(true) { Name = command ? "with command" : "without command" };
            e.PlaceOnGround(Piece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            if (command) e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);
            return e;
        }

        static Vec2 Site()
        {
            Vec2 s = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            return new Vec2((float)Math.Round(s.X) + 60f, (float)Math.Round(s.Z));
        }

        // ARC-R352：“堡垒必须有指挥室”
        [Fact]
        public void AFortressNeedsACommandRoomAndItIsAFacilityThatSurvivesTheText()
        {
            var no = Fort(false).FortSpec(R);
            Assert.False(no.Valid); Assert.Equal(0, no.Commands); Assert.Contains(FortSpec.NeedsCommandRoom, no.Problems);
            Assert.Throws<ArgumentException>(() => Forts.Register(Fort(false).ToBlueprint(), R));
            var e = Fort(true);
            var yes = e.FortSpec(R);
            Assert.True(yes.Valid, string.Join("; ", yes.Problems)); Assert.Equal(1, yes.Commands); Assert.Equal(2, yes.Facilities);
            // 存成文本是 command 这个词，读回来还是指挥室；价钱按设施的价目（占位）
            var bp = e.ToBlueprint();
            Assert.Contains("part command ", bp.ToText());
            var back = Blueprint.Parse(bp.ToText());
            Assert.Equal(FacilityKind.Command, back.Parts[2].Kind); Assert.Equal(PartClass.Facility, back.Parts[2].Class);
            int m, c; PartCost.Of(back.Parts[2], R, out m, out c);
            Assert.Equal(R.Pve.Fort.CostFacilityMaterial[(int)FacilityKind.Command], m); Assert.Equal(R.Pve.Fort.CostFacilityCount[(int)FacilityKind.Command], c);
            // 第一步里指挥室自己不耗电（传送门的电到第四步再接）
            PowerClass cls;
            Assert.Equal(0f, Simulation.BuildingPower(Bake.Run(bp, new Vec3(0f, 0f, 0f)), 2, R, out cls));
        }

        // ARC-R354：“指挥室就是一个单独的房间，不是内部世界……敌方玩家无法进入或者渗透”——所以不能挂内部关卡（渗透走的就是挂的关卡）
        [Fact]
        public void ACommandRoomCannotCarryAnInnerWorld()
        {
            var e = Fort(true);
            e.SetInner(2, InnerEntry.HiddenDoor, "box-test");
            Assert.Contains(e.FortSpec(R, SolidLevels.Blueprint).Problems, p => p.Contains("command room cannot carry an inner world"));
        }

        // ARC-R360：没有指挥室的旧堡垒“必须补建才能开局”；补建就是再落一份带指挥室的（ARC-R317 加建）
        [Fact]
        public void AnOldZoneFortressWithoutACommandRoomCannotStartAMatchUntilOneIsAdded()
        {
            var at = Site();
            // 旧的那一座（指挥室这条规矩之前落下的）：把一座合规的落下去，再拿掉指挥室，得到存着的旧样子
            var placed = ZoneFort.Place(null, Fort(true).ToBlueprint(), at.X, at.Z, 0, true, R, Ground);
            Assert.True(placed.Valid, string.Join("; ", placed.Problems));
            var old = Blueprint.Parse(placed.Result.ToText());
            old.Parts = Array.FindAll(old.Parts, p => p.Kind != FacilityKind.Command);
            var ex = Assert.Throws<ArgumentException>(() => Forts.RegisterZone(old, R));
            Assert.Contains(FortSpec.NeedsCommandRoom, ex.Message);
            // 加建一份带指挥室的小堡垒（落在旁边，不压着旧的）：合起来就能开局了
            var add = new VehicleEditor(true) { Name = "command annex" };
            add.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            add.PlaceOnGround(Piece("command room"), 8f, 0f, 0f, 0f, 0f);
            Assert.True(add.FortSpec(R).Valid);
            var more = ZoneFort.Place(old, add.ToBlueprint(), at.X + 20f, at.Z + 20f, 0, false, R, Ground);
            Assert.True(more.Valid, string.Join("; ", more.Problems));
            Assert.Equal(1, more.Spec.Commands);
            Assert.StartsWith(Forts.ZonePrefix, Forts.RegisterZone(more.Result, R));
        }

        // 内置的那一座也有（ARC-R352）。满耐久的一栋发给客户端不能是 0 那一条由 PveMatchTests.TheMatchStartsWhenThePartyOfFourIsIn… 逐栋比着
        [Fact]
        public void TheBuiltInFortressHasOneCommandRoomWithoutAnInnerWorld()
        {
            var spec = FortSpec.Of(Blueprints.Fort(R.Pve.Fort), R, SolidLevels.Blueprint);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems)); Assert.Equal(1, spec.Commands);
            var s = new Simulation(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, DynamicJoin = true, CivLevel = 1, Party = 1 }));
            Assert.Equal(FacilityKind.Command, s.Terrain.Fort.Units[6].Kind); Assert.Null(s.Terrain.Fort.Units[6].InnerLevel);
            Assert.True(s.FortBuildingWorking(6));
        }
    }
}
