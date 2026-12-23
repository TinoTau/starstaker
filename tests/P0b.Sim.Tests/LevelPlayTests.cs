// 拼装台的横版关卡：试玩、通关、上传（第 4 步，STN-R135；ARC-R72）：从检查点开始、走到终点不算；从起点通关才能上传，改了一点就要重来，改名不用；挂关卡的列表自己的在前。
using System;
using System.Collections.Generic;
using StarStaker.Sim.Net;
using Xunit;
using Player = StarStaker.Sim.Tests.InnerTests.LocalPlayer;

namespace StarStaker.Sim.Tests
{
    public class LevelPlayTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }

        /// <summary>一条 32 米的平路：起点在 3 米，检查点在 12、20 米（先放右边那个），终点在 29 米。</summary>
        static LevelEditor Road(string name = "my road")
        {
            var ed = new LevelEditor { Name = name };
            for (int k = 0; k < 4; k++) ed.Place(Piece("floor 8x2"), 4f + 8f * k, 3f);
            float top = 4f + 0.9f;
            ed.Place(Piece("START"), 3f, top); ed.Place(Piece("GOAL"), 29f, top);
            ed.Place(Piece("checkpoint"), 20f, top); ed.Place(Piece("checkpoint"), 12f, top);
            Assert.Empty(ed.Problems());
            return ed;
        }
        static bool Walk(Player lp, int ticks = 600)
        {
            for (int t = 0; t < ticks && lp.Sim.InnerClearedTick < 0; t++) lp.Run(1, 1f, 0);
            lp.Run(3, 0f, 0);
            return lp.Sim.InnerClearedTick >= 0;
        }
        static float X(Player lp) { return lp.Sim.E[lp.Core.Entity].M.Pos.X; }

        [Fact]
        public void PlayingFromACheckpointStartsThereAndIsNoClear()
        {
            var bp = Road().ToBlueprint(); string why;
            for (int from = 0; from < 2; from++)
            {
                var lp = new Player(bp, from);
                Assert.Equal(from == 0 ? 12f : 20f, X(lp), 1); Assert.Equal(from, lp.Match.From); Assert.Equal(from, lp.Core.InnerCheckpoint);   // 客户端也知道：镜头从那里闯入
                Assert.True(Walk(lp), "stopped at " + X(lp));
                Assert.False(lp.Match.Cleared); Assert.Null(lp.Match.Proof());
                Assert.False(new LevelClears().Keep(bp, lp.Match.Proof()));
            }
            var full = new Player(bp); Assert.Equal(3f, X(full), 1); Assert.Equal(-1, full.Match.From);
            Assert.True(Walk(full)); Assert.True(full.Match.Cleared); Assert.True(bp.VerifyClear(full.Match.Proof(), out why), why);
            Assert.Throws<ArgumentOutOfRangeException>(() => new LocalMatch(bp, 2)); Assert.Throws<ArgumentOutOfRangeException>(() => new LocalMatch(bp, -2));
        }

        [Fact]
        public void FallingAfterStartingFromACheckpointComesBackToIt()
        {
            var lp = new Player(Road().ToBlueprint(), 1); int e = lp.Core.Entity;
            lp.Run(20, 1f, 0); Assert.True(X(lp) > 21f, "at " + X(lp));
            lp.Sim.E[e].M.Y = -50f; lp.Run(1, 0f, 0); Assert.False(lp.Sim.E[e].Alive);
            lp.Run(90, 0f, 0); Assert.True(lp.Sim.E[e].Alive); Assert.Equal(20f, X(lp), 1);
        }

        [Fact]
        public void TheEditorAndTheBlueprintNumberCheckpointsAlike()
        {
            foreach (bool side in new[] { true, false })
            {
                var ed = new LevelEditor { Side = side };
                foreach (var at in new[] { new Vec2(20f, 9f), new Vec2(12f, 5f), new Vec2(20f, 5f), new Vec2(30f, 5f) }) ed.Place(Piece("checkpoint"), at.X, at.Z, side ? ed.PlaneZ : 8f);
                var bp = ed.ToBlueprint(); var seen = new HashSet<int>();
                foreach (var it in ed.Items) { int k = ed.CheckpointIndex(it); Assert.True(seen.Add(k)); Assert.Equal(it.Pos.X, bp.Checkpoints[k].X); Assert.Equal(it.Pos.Y, bp.Checkpoints[k].Y); }
                if (side) Assert.True(bp.Checkpoints[1].Y < bp.Checkpoints[2].Y);   // 一样靠左的：低的在前
            }
            var road = Road(); Assert.Equal(-1, road.CheckpointIndex(road.Items[0])); Assert.Equal(-1, road.CheckpointIndex(null));
        }

        [Fact]
        public void OnlyALevelClearedAsItIsNowGoesUpAndRenamingIsNoChange()
        {
            var disk = new Dictionary<string, string>(); int reads = 0;
            Func<LevelClears> open = () => new LevelClears(k => { reads++; string t; return disk.TryGetValue(k, out t) ? t : null; }, (k, t) => disk[k] = t);
            var ed = Road("draft"); var clears = open(); string why;
            Func<bool> has = () => clears.Has(LevelClears.KeyOf(ed.ToBlueprint()));
            Assert.False(has()); Assert.False(has()); Assert.Equal(1, reads);   // 没有的也记着，不每帧读盘
            Assert.Null(clears.Upload(ed.ToBlueprint(), out why)); Assert.Equal(LevelClears.NotCleared, why);
            var played = ed.ToBlueprint().Named("  first name "); Assert.Equal("first name", played.Name); Assert.Equal("my-level", played.Named(" ").Name);
            var lp = new Player(played); Assert.True(Walk(lp));
            var other = Road("other"); other.Place(Piece("block 1x1"), 60f, 30f);
            Assert.False(clears.Keep(other.ToBlueprint(), lp.Match.Proof())); Assert.Empty(disk);   // 录的不是这一关
            Assert.True(clears.Keep(played, lp.Match.Proof())); Assert.True(has()); Assert.Single(disk);
            // 改名以后照样能传，服务器那一头整份重放也认
            foreach (string name in new[] { "first name", "second name" })
            {
                string body = clears.Upload(ed.ToBlueprint().Named(name), out why); Assert.True(body != null, why);
                LevelProof proof; var got = LevelUpload.Check(body, out proof, out why);
                Assert.True(got != null, why); Assert.Equal(name, got.Name); Assert.Equal(got.Hash(), proof.LevelHash);
            }
            // 从检查点又走了一遍：原来的通关还算
            var again = new Player(played, 1); Assert.True(Walk(again)); Assert.False(clears.Keep(played, again.Match.Proof())); Assert.True(has());
            // 挪了一点：不算了；挪回来又算；关了游戏再开也算
            var cp = ed.Items.Find(it => it.Kind == EditKind.Checkpoint); var was = cp.Pos; cp.Pos = new Vec3(was.X + 0.25f, was.Y, was.Z);
            Assert.False(has()); Assert.Null(clears.Upload(ed.ToBlueprint(), out why)); Assert.Equal(LevelClears.NotCleared, why);
            cp.Pos = was; Assert.True(has());
            clears = open(); Assert.True(has()); Assert.NotNull(clears.Upload(ed.ToBlueprint(), out why));
            // 本机的文件坏了、录像被改过：前一种当作没通关，后一种核对时不收
            string file = new List<string>(disk.Keys)[0], good = disk[file];
            foreach (string bad in new[] { "junk", good.Replace("proof ", "proof zz"), good.Substring(0, good.Length / 2) }) { disk[file] = bad; clears = open(); Assert.False(has()); }
            var still = LevelProof.Parse(good); for (int k = 0; k < still.Inputs.Length; k++) still.Inputs[k].MoveX = 0;
            disk[file] = still.ToText(); clears = open(); Assert.True(has()); Assert.Null(clears.Upload(ed.ToBlueprint(), out why)); Assert.Contains("without reaching the goal", why);
        }

        [Fact]
        public void YourOwnLevelsComeFirstWhenHangingOneOnABuilding()
        {
            var served = new List<string[]>
            {
                new[] { "a1", "side", "-", "x" }, new[] { "m1", "side", "mine", "x" }, new[] { "b1", "box", "mine", "x" }, new[] { "a2", "side", "-", "x" }, new[] { "m2", "side", "mine", "x" }, new[] { "b2", "box", "-", "x" },
            };
            Assert.Equal(new[] { "m1", "m2", "side-test", "lift-test", "puzzle-test", "showcase", "a1", "a2" }, SolidLevels.Hangable(true, served));
            Assert.Equal(new[] { "b1", "box-test", "rooms-test", "b2" }, SolidLevels.Hangable(false, served));
            Assert.Equal(new[] { "box-test", "rooms-test" }, SolidLevels.Hangable(false, null));   // 服务器没回：内置的照样能挂
        }
    }
}
