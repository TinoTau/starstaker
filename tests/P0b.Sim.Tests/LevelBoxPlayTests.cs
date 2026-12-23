// 拼装台上的箱庭第 4 步“试玩、上传、挂到设施上”（STN-R142）：和横版走同一条路（LevelPlayTests 管细的），这里从拼到挂走一遍箱庭的——
// 拐个弯走到终点、从检查点开始不算、改了一点就不算、传上去服务器认是箱庭、只能挂在功能设施上，闯入方式照挂的那一栋（STN-R146.3）。
using System;
using System.Linq;
using Xunit;
using Player = StarStaker.Sim.Tests.InnerTests.LocalPlayer;

namespace StarStaker.Sim.Tests
{
    public class LevelBoxPlayTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }

        /// <summary>照拼装台那样摆的（举着、点顶面、再来一件）：两块地往右、两块往里，拐角一个检查点，终点在里头。</summary>
        static LevelEditor Corner()
        {
            var ed = new LevelEditor { Name = "corner", Side = false };
            var a = ed.Put(ed.Held(Piece("floor 8x2"), new Vec3(6f, 3f, 10f), 0f, 0f)); ed.Put(ed.Held(Piece("floor 8x2"), LevelEditor.NextTo(a), 0f, 0f));   // 左右 2 到 18
            foreach (float z in new[] { 18f, 26f }) ed.Put(ed.Held(Piece("floor 8x2"), new Vec3(14f, 3f, z), 0f, 0f));
            foreach (var (n, x, z) in new[] { ("START", 4f, 10f), ("checkpoint", 14f, 10f), ("GOAL", 14f, 28f) })
            {
                float rest = float.NaN; Vec3 at; var h = ed.Held(Piece(n), new Vec3(0f, 0f, 0f), 0f, 0f);
                Assert.True(ed.Tapped(new Vec3(x, 30f, z), new Vec3(0f, -1f, 0f), h, 0f, out at, ref rest)); ed.Put(ed.Held(Piece(n), at, 0f, 0f));
            }
            Assert.Empty(ed.Problems());
            return ed;
        }
        static Vec2 Pos(Player lp) { return lp.Sim.E[lp.Core.Entity].M.Pos; }
        static bool Walk(Player lp)
        {
            for (int t = 0; t < 300 && Pos(lp).X < 13.8f; t++) lp.Run(1, 1f, 0);
            for (int t = 0; t < 300 && lp.Sim.InnerClearedTick < 0; t++) lp.Run(1, 0f, 0, moveZ: 1f);
            lp.Run(3, 0f, 0);
            return lp.Sim.InnerClearedTick >= 0;
        }

        [Fact]
        public void ABoxBuiltOnThePadIsClearedUploadedAndHungOnAFacility()
        {
            var ed = Corner(); var bp = ed.ToBlueprint().Named("my corner"); var clears = new LevelClears(); string why;
            Func<bool> has = () => clears.Has(LevelClears.KeyOf(ed.ToBlueprint()));
            // 从检查点开始：站在那里，走到终点也不算通关
            var from = new Player(bp, 0); Assert.Equal(14f, Pos(from).X, 1); Assert.Equal(10f, Pos(from).Z, 1);
            Assert.True(Walk(from), "stopped at " + Pos(from).X + ", " + Pos(from).Z); Assert.Null(from.Match.Proof()); Assert.False(has()); Assert.Null(clears.Upload(bp, out why)); Assert.Equal(LevelClears.NotCleared, why);
            // 从起点：算
            var lp = new Player(bp); Assert.False(lp.Match.Level.Side); Assert.Equal(4f, Pos(lp).X, 1); Assert.True(Walk(lp), "stopped at " + Pos(lp).X + ", " + Pos(lp).Z); Assert.True(clears.Keep(bp, lp.Match.Proof())); Assert.True(has());
            // 只往里挪了 0.25 米：不算了；挪回来又算
            var cp = ed.Items.Single(i => i.Kind == EditKind.Checkpoint); var was = cp.Pos; cp.Pos = new Vec3(was.X, was.Y, was.Z + 0.25f); Assert.False(has()); cp.Pos = was; Assert.True(has());
            // 服务器那一头：重放认、是箱庭
            string body = clears.Upload(bp, out why); Assert.True(body != null, why); LevelProof proof; var got = LevelUpload.Check(body, out proof, out why); Assert.True(got != null, why); Assert.False(got.Side); Assert.Equal("my corner", got.Name);
            // 挂上：功能设施收，外墙不收；闯入方式照挂的
            string id = SolidLevels.Register(got); var rules = MatchRuleSet.Create("pve-zone");
            foreach (var entry in new[] { InnerEntry.HiddenDoor, InnerEntry.WallPanel, InnerEntry.Blast })
            {
                var fort = FortEditorTests.SmallFort(); fort.SetInner(1, entry, id); Assert.Empty(fort.FortSpec(rules, SolidLevels.Blueprint).Problems);
                var unit = Bake.Run(fort.ToBlueprint(), new Vec3(0f, 0f, 0f)).Units.Single(u => u.InnerLevel != null); Assert.Equal((id, entry, PartClass.Facility), (unit.InnerLevel, unit.InnerEntry, unit.Class));
            }
            var wall = FortEditorTests.SmallFort(); wall.SetInner(0, InnerEntry.HiddenDoor, id); Assert.Contains(wall.FortSpec(rules, SolidLevels.Blueprint).Problems, p => p.Contains("ARC-R14"));
        }
    }
}
