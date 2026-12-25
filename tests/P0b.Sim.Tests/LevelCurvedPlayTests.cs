// 星球和壳的拼装第 4 步“连成关，走通”（STN-R151）：在拼装台上从空的拼出“平地 → 星球 → 壳”，试玩、从检查点练、通关、上传、挂到功能设施，别人进得去、也走得通。
// 只用台子上有的操作：举起、点画面、摆上、接着摆另一头、连线（PadHand 照客户端 P0cApp.AssemblyLevel.cs 那样一步步来）。
using System;
using System.Linq;
using Xunit;
using Player = StarStaker.Sim.Tests.InnerTests.LocalPlayer;

namespace StarStaker.Sim.Tests
{
    public class LevelCurvedPlayTests
    {
        static int Piece(string name) { int k = Array.FindIndex(LevelEditor.Catalogue, c => c.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly Vec3 Planet = new Vec3(60f, 30f, 60f), Shell = new Vec3(110f, 30f, 60f);
        const float R = 15f, Rs = 14f;

        /// <summary>拼装台上的手：点画面就过去，摆上就是现在这样。</summary>
        sealed class PadHand
        {
            public readonly LevelEditor Ed = new LevelEditor { Name = "three worlds", Side = false }; public LevelHand H = LevelHand.On(new Vec3(8f, 5f, 8f)); float rest = float.NaN;
            static bool Room(EditItem it) { return it != null && it.Kind == EditKind.Room; }
            /// <summary>举着 hold（怎么举由手决定），从 from 往 to 那一点看过去点一下，再摆上。</summary>
            EditItem Settle(Func<LevelHand, EditItem> hold, Vec3 from, Vec3 to)
            {
                var held = hold(H); bool room = Room(held); Vec3 at; Assert.True(Ed.Tapped(from, to - from, held, H.At, out at, ref rest, Ed.InTheWay(from, to, room)), "nothing there to tap");
                H = Ed.Settled(Ed.Moved(Ed.Carried(H, at, room), 0, 0f, 0f, 0f, room), room); held = hold(H);
                if (!float.IsNaN(rest)) { H.At = Ed.AtHeight(H.At, rest + Ed.HalfTall(held), room); held = hold(H); }
                Assert.Null(Ed.WhyNotHere(held)); return held;
            }
            public EditItem Put(string piece, Vec3 from, Vec3 to) { int k = Piece(piece); H = Ed.Faced(Ed.Settled(H, false), false); return Ed.Put(Settle(h => Ed.Held(k, h, LevelEditor.FirstRoll(k), 0f), from, to)); }
            /// <summary>两头的：摆好这一头接着摆另一头（客户端 LevelTakeEnd）。</summary>
            public EditItem Put(string piece, Vec3 from, Vec3 to, Vec3 from2, Vec3 to2)
            {
                var it = Put(piece, from, to); Assert.True(Ed.AsksForEnd(it)); H = Ed.Settled(Ed.Carried(H, Ed.Middle(it, true), false), false); rest = float.NaN;
                var held = Ed.HeldEnd(it.Id, H.At, false); Vec3 at; Assert.True(Ed.Tapped(from2, to2 - from2, held, H.At, out at, ref rest, Ed.InTheWay(from2, to2, false))); H = Ed.Settled(Ed.Carried(H, at, false), false); Ed.PutEnd(Ed.HeldEnd(it.Id, H.At, false)); return it;
            }
            public EditItem Ball(string piece, Vec3 centre, float r)
            {
                H = LevelHand.On(centre); var it = Ed.Put(Ed.Held(Piece(piece), H, 0f, 0f)); Ed.ResizeBall(it.Id, (int)r - 10); H = Ed.Settled(H, false); return it;
            }
        }
        static Vec3 On(Vec3 c, float r, Vec3 d) { return c + d * (r / d.Len); }
        /// <summary>镜头那样看着球面上的一点：沿那里的“上”退 23 米，再偏一些（壳：镜头在球外面，隔着近的那半边）。</summary>
        static Vec3 Eye(Vec3 c, Vec3 p) { var up = (p - c) * ((c - Shell).Len < 0.01f ? -1f : 1f); up = up * (1f / up.Len); var side = Math.Abs(up.Y) < 0.9f ? new Vec3(0f, 1f, 0f) : new Vec3(0f, 0f, 1f); return p + up * 23f - side * 12f; }
        static Vec3 Above(Vec3 p) { return p + new Vec3(0.2f, 25f, -8f); }

        /// <summary>平地：起点、一块踩过就一直通的压力板、上星球的传送；星球：检查点、远处一个巡逻的守卫、进壳的传送；壳：压力板开的门，门后面是终点。</summary>
        static LevelEditor Three()
        {
            var p = new PadHand(); var e = p.Ed; e.Grow(6);
            var a = p.Put("floor 8x2", new Vec3(8f, 40f, 8f), new Vec3(8f, 5f, 8f)); e.Put(e.Held(Piece("floor 8x2"), e.NextTo(a, p.H, 0f), 0f, 0f)); float top = a.Pos.Y + 1f;
            p.Ball("planet room (radius 10)", Planet, R); p.Ball("shell room (radius 10)", Shell, Rs);
            Func<float, float, Vec3> flat = (x, z) => new Vec3(x, top, z);
            p.Put("START", Above(flat(6f, 8f)), flat(6f, 8f)); var plate = p.Put("plate (stays)", Above(flat(10f, 8f)), flat(10f, 8f));
            Vec3 land = On(Planet, R, new Vec3(-1f, 0f, 0f)), leave = On(Planet, R, new Vec3(-0.6f, 0f, 0.8f)), mid = On(Planet, R, new Vec3(-1f, 0f, 0.4f)), into = On(Shell, Rs, new Vec3(0f, -1f, 0f)), gate = On(Shell, Rs, new Vec3(0f, -1f, 0.45f)), end = On(Shell, Rs, new Vec3(0f, -1f, 0.9f));
            p.Put("teleporter", Above(flat(15f, 8f)), flat(15f, 8f), Eye(Planet, land), land);
            p.Put("checkpoint", Eye(Planet, mid), mid); p.Put("teleporter", Eye(Planet, leave), leave, Eye(Shell, into), into);
            Vec3 g0 = On(Planet, R, new Vec3(1f, 0f, 0f)), g1 = On(Planet, R, new Vec3(1f, 0.4f, 0f)); p.Put("guard patrol (melee)", Eye(Planet, g0), g0, Eye(Planet, g1), g1);
            var door = p.Put("door", Eye(Shell, gate), gate); Assert.Null(e.Link(plate.Id, door.Id)); p.Put("GOAL", Eye(Shell, end), end);
            Assert.True(e.Problems().Count == 0, string.Join(" | ", e.Problems()));
            return e;
        }

        static Spot Where(Player lp) { var m = lp.Sim.E[lp.Core.Entity].M; return new Spot(m.Room, m.Pos, m.Y); }
        static float Far(Player lp, Spot to) { var at = Where(lp); return at.Room != to.Room ? float.MaxValue : lp.Sim.Terrain.ShapeOf(at.Room).GroundDist(at.Pos, to.Pos); }
        /// <summary>朝关卡里的那一点走，走到 near 米以内、换了房间或者通关为止。</summary>
        static bool Go(Player lp, Vec3 level, float near = 0.5f, int ticks = 600)
        {
            var to = lp.Sim.Terrain.Rooms.ToRoom(level); int room = Where(lp).Room; Assert.Equal(to.Room, room);
            for (int t = 0; t < ticks && Where(lp).Room == room && lp.Sim.InnerClearedTick < 0 && Far(lp, to) > near; t++)
            {
                var at = Where(lp); Vec2 d; float y; lp.Sim.Terrain.ShapeOf(room).Local(at.Pos, at.Y, to.Pos, to.Y, out d, out y); float l = (float)Math.Sqrt(d.LenSq); lp.Run(1, d.X / l, 0, moveZ: d.Z / l);
            }
            lp.Run(5, 0f, 0); return Where(lp).Room != room || lp.Sim.InnerClearedTick >= 0 || Far(lp, to) <= near + 0.3f;
        }
        static Vec3 Of(LevelEditor e, EditKind k, int n = 0, bool far = false) { var it = e.Items.Where(i => i.Kind == k).ElementAt(n); return far ? it.PosB : it.Pos; }
        static void Clear(LevelEditor e, Player lp)
        {
            Assert.True(Go(lp, Of(e, EditKind.Plate))); Assert.True(Go(lp, Of(e, EditKind.Teleporter))); Assert.Equal(1, Where(lp).Room);
            Assert.True(Far(lp, lp.Sim.Terrain.Rooms.ToRoom(Of(e, EditKind.Teleporter, 0, true))) < 1f);
            FromPlanet(e, lp);
        }
        static void FromPlanet(LevelEditor e, Player lp)
        {
            Assert.True(Go(lp, Of(e, EditKind.Checkpoint))); Assert.Equal(0, lp.Sim.InnerCheckpoint); Assert.True(Go(lp, Of(e, EditKind.Teleporter, 1))); Assert.Equal(2, Where(lp).Room);
        }

        [Fact]
        public void ThreeWorldsBuiltOnThePadFromNothingAreClearedUploadedHungAndPlayedByOthers()
        {
            var e = Three(); var bp = e.ToBlueprint().Named("my worlds"); var clears = new LevelClears(); string why;
            string text = e.ToBlueprint().ToText(); Assert.Equal(text, LevelEditor.FromBlueprint(LevelBlueprint.Parse(text)).ToBlueprint().ToText());
            LevelBlueprint read; Assert.Null(AssemblyDraft.ReadLevel(text, AssemblyKind.BoxLevel, out read));
            // 从起点走到终点：算通关
            var lp = new Player(bp); Assert.Equal(0, Where(lp).Room); Clear(e, lp); Assert.True(Go(lp, Of(e, EditKind.Goal), 0.1f)); Assert.True(lp.Sim.InnerClearedTick >= 0, "the goal was not reached"); Assert.True(clears.Keep(bp, lp.Match.Proof()));
            // 没踩压力板：门关着，走不到
            var shut = new Player(bp); Assert.True(Go(shut, Of(e, EditKind.Start) + new Vec3(0f, 0f, 2.5f))); Assert.True(Go(shut, Of(e, EditKind.Teleporter) + new Vec3(0f, 0f, 2.5f))); Assert.True(Go(shut, Of(e, EditKind.Teleporter))); FromPlanet(e, shut);
            Go(shut, Of(e, EditKind.Goal), 0.1f, 200); Assert.True(shut.Sim.InnerClearedTick < 0);
            // 从星球上的检查点开始：站在星球上那里；走到终点不算
            var from = new Player(bp, 0); Assert.Equal(1, Where(from).Room); Assert.True(Far(from, from.Sim.Terrain.Rooms.ToRoom(Of(e, EditKind.Checkpoint))) < 1f); Assert.Null(from.Match.Proof());
            // 上传：服务器重放一遍也认
            string body = clears.Upload(bp, out why); Assert.True(body != null, why); LevelProof proof; var got = LevelUpload.Check(body, out proof, out why); Assert.True(got != null, why); Assert.Equal("my worlds", got.Name);
            // 挂到功能设施上
            string id = SolidLevels.Register(got); var rules = MatchRuleSet.Create("pve-zone"); var fort = FortEditorTests.SmallFort(); fort.SetInner(1, InnerEntry.HiddenDoor, id); Assert.Empty(fort.FortSpec(rules, SolidLevels.Blueprint).Problems);
            Assert.Equal(id, Bake.Run(fort.ToBlueprint(), new Vec3(0f, 0f, 0f)).Units.Single(u => u.InnerLevel != null).InnerLevel);
            // 别人进去（照服务器上存的那一份）：走得通
            var other = new Player(LevelBlueprint.Parse(got.ToText())); Clear(e, other); Assert.True(Go(other, Of(e, EditKind.Goal), 0.1f)); Assert.True(other.Sim.InnerClearedTick >= 0);
        }

        // 拼装台“打开存过的”里那张“平地、星球、壳连成一关”（STN-R156）：收得下、合规、走得通、传得了；不踩压力板过不去
        [Fact]
        public void TheThreeWorldsSampleOpensOnThePadAndCanBeCleared()
        {
            var bp = Levels.ThreeWorlds(); var d = new AssemblyDraft(AssemblyKind.BoxLevel); Assert.Null(d.Set(bp.ToText())); Assert.Empty(bp.Validate()); var e = LevelEditor.FromBlueprint(d.Level); Assert.Equal(bp.ToText(), e.ToBlueprint().ToText());
            var lp = new Player(bp); Clear(e, lp); Assert.True(Go(lp, Of(e, EditKind.Goal), 0.1f)); Assert.True(lp.Sim.InnerClearedTick >= 0); string why; Assert.True(LevelUpload.Of(bp, lp.Match.Proof(), out why) != null, why);
            var shut = new Player(bp); Assert.True(Go(shut, Of(e, EditKind.Start) + new Vec3(0f, 0f, 2.5f))); Assert.True(Go(shut, Of(e, EditKind.Teleporter) + new Vec3(0f, 0f, 2.5f))); Assert.True(Go(shut, Of(e, EditKind.Teleporter))); FromPlanet(e, shut);
            Go(shut, Of(e, EditKind.Goal), 0.1f, 200); Assert.True(shut.Sim.InnerClearedTick < 0);
        }

        // STN-R157：一个人挑战别人的关卡在本机玩，录像交给服务器在它存着的那一份上重放；用时是重放出来的，和玩的时候报的一样
        [Fact]
        public void ASoloChallengeIsPlayedLocallyAndJudgedByReplayingItOnTheStoredLevel()
        {
            Assert.False(LevelChallenge.InServerRoom(1)); Assert.True(LevelChallenge.InServerRoom(2)); Assert.True(LevelChallenge.InServerRoom(4)); Assert.Throws<ArgumentOutOfRangeException>(() => LevelChallenge.InServerRoom(0));
            var stored = LevelBlueprint.Parse(Levels.ThreeWorlds().ToText()); var e = LevelEditor.FromBlueprint(stored); var lp = new Player(stored);
            lp.Run(40, 0f, 0); Clear(e, lp); Assert.True(Go(lp, Of(e, EditKind.Goal), 0.1f)); Assert.True(lp.Sim.InnerClearedTick >= 0);
            var proof = lp.Match.Proof(); string sent = proof.ToText(), why; LevelProof got; float sec;
            Assert.True(LevelChallenge.Judge(stored, sent, out got, out sec, out why), why); Assert.Equal(sent, got.ToText());
            Assert.Equal((lp.Sim.InnerClearedTick - lp.Sim.InnerJoinTick[lp.Sim.SlotOf[lp.Core.Entity]]) / (float)lp.Sim.Rules.TickHz, sec, 4); Assert.True(sec > 40f / lp.Sim.Rules.TickHz);
            // 别的关的、没走到终点的、读不懂的、空的：都不认
            Assert.False(LevelChallenge.Judge(Levels.PlanetsTest(), sent, out got, out sec, out why)); Assert.Contains("different version", why); Assert.Equal(-1f, sec);
            var half = new LevelProof { LevelHash = proof.LevelHash, Unit = proof.Unit, TickHz = proof.TickHz, JoinTick = proof.JoinTick, Inputs = proof.Inputs.Take(proof.Inputs.Length / 2).ToArray() };
            Assert.False(LevelChallenge.Judge(stored, half.ToText(), out got, out sec, out why)); Assert.Contains("without reaching the goal", why);
            foreach (string bad in new[] { null, "", "hello", "proof x 1 30 0\ncounts -\ninputs AAAA", "proof 1 99999999999 30 0\ncounts -\ninputs ", new string('a', LevelUpload.MaxChars + 1) }) Assert.False(LevelChallenge.Judge(stored, bad, out got, out sec, out why), bad);
        }

        [Fact]
        public void ABallBetweenTheCameraAndTheHandIsNeitherDrawnNorTapped()
        {
            var p = new PadHand(); var e = p.Ed; e.Grow(6); var a = p.Ball("planet room (radius 10)", Planet, R); e.Put(e.Held(Piece("switch"), new Vec3(5f, 5f, 5f), 0f, 0f)); var b = p.Ball("shell room (radius 10)", Shell, Rs); var on = e.Put(e.Held(Piece("block 2x2"), On(Shell, Rs - 1f, new Vec3(0f, -1f, 0f)), 0f, 0f));
            Vec3 hand = On(Planet, R, new Vec3(1f, 0f, 0f)), eye = hand + new Vec3(60f, 0.5f, 0f), dir = hand - eye; bool end; float rest = float.NaN; Vec3 at;   // 壳正好隔在中间
            var gone = e.InTheWay(eye, hand, false); Assert.Equal(new[] { false, false, true }, gone); Assert.Equal((1, 2, 0), (e.RoomNumber(a), e.RoomNumber(b), e.RoomNumber(on)));
            Assert.NotSame(a, e.AtRay(eye, dir, out end)); Assert.Same(a, e.AtRay(eye, dir, out end, gone)); Assert.True(e.Tapped(eye, dir, null, hand, out at, ref rest, gone)); Assert.True((at - hand).Len < 0.1f);
            Assert.True(e.Covers(on, e.CurvedTable(), eye, false, gone)); Assert.True(e.Unseen(on, e.CurvedTable(), eye, gone)); Assert.Same(b, e.AtRay(Shell + new Vec3(0f, 60f, 0f), new Vec3(0f, -1f, 0.1f), out end));
            // 星球挡着平地上的手：一样；挡不着的（在旁边、在手的后面、手就在它上面）照画
            var flat = Planet + new Vec3(0f, -29f, -40f); var over = Planet + new Vec3(0f, 20f, 30f); gone = e.InTheWay(over, flat, false); Assert.Equal(new[] { false, true, false }, gone); Assert.False(LevelEditor.Behind(flat, e.CurvedTable(), over, gone)); Assert.True(LevelEditor.Behind(flat, e.CurvedTable(), over));
            Assert.Null(e.InTheWay(hand + new Vec3(3f, 30f, 0f), hand, false)); Assert.Null(e.InTheWay(flat + new Vec3(0f, 30f, -20f), flat, false)); Assert.Null(new LevelEditor { Side = false }.InTheWay(over, flat, false));
            Assert.Null(e.InTheWay(new Vec3(60f, 30f, -40f), new Vec3(60f, 30f, 20f), false));   // 球在手的正后面
            Assert.Equal(new[] { false, true, true }, e.InTheWay(eye, Planet, true));   // 举着的是房间：两个球都可能挡
        }

        [Fact]
        public void AShellHidesWhatIsBehindItsFarWall()
        {
            // 实的壳挡住后面的星球：那边的标签不写；壳里面的、壳前面的、壳只画线的时候照写
            var p = new PadHand(); var e = p.Ed; e.Grow(6); p.Ball("planet room (radius 10)", Planet, R); p.Ball("shell room (radius 10)", Shell, Rs); var t = e.CurvedTable();
            var way = Shell - Planet; way = way * (1f / way.Len); var onPlanet = Planet + way * (R + 0.1f); var eye = Shell + way * (Rs + 30f); var inside = Shell - way * (Rs - 0.1f);
            Assert.True(LevelEditor.Behind(onPlanet, t, eye)); Assert.False(LevelEditor.Behind(onPlanet, t, eye, new[] { false, false, true }));
            Assert.False(LevelEditor.Behind(inside, t, eye)); Assert.False(LevelEditor.Behind(Shell - way * Rs, t, eye)); Assert.False(LevelEditor.Behind(Shell, t, eye)); Assert.False(LevelEditor.Behind(Shell + way * (Rs + 5f), t, eye));
            Assert.False(LevelEditor.Behind(Planet + way * R, t, Planet + way * (R + 3f)));   // 贴着星球这一面的：看得到
            var cp = e.Put(e.Held(Piece("checkpoint"), LevelHand.On(onPlanet), 0f, 0f)); Assert.True(e.Unseen(cp, t, eye)); Assert.False(e.Unseen(cp, t, onPlanet + new Vec3(0f, 0.5f, 0f) + way * 1f));
        }

        [Fact]
        public void TheHandJumpsFromBallToBall()
        {
            var p = new PadHand(); var e = p.Ed; e.Grow(6); var h = LevelHand.On(new Vec3(5f, 5f, 5f)); Assert.Null(e.NextBall(ref h)); Assert.Equal(5f, h.At.X);
            var a = p.Ball("planet room (radius 10)", Planet, R); Assert.Same(a, e.NextBall(ref h)); Assert.True((h.At - On(Planet, R, new Vec3(0f, 1f, 0f))).Len < 0.01f); Assert.Null(e.NextBall(ref h));   // 只有一个、已经在上面了
            e.Put(e.Held(Piece("room 24x10"), new Vec3(15f, 60f, 15f), 0f, 0f)); var b = p.Ball("shell room (radius 10)", Shell, Rs); Assert.Same(b, e.NextBall(ref h)); Assert.True((h.At - On(Shell, Rs, new Vec3(0f, -1f, 0f))).Len < 0.01f); Assert.Equal(1f, e.UpAt(h.At, false).Y, 3);
            var c = p.Ball("planet room (radius 10)", new Vec3(60f, 30f, 125f), 10f); Assert.Same(c, e.NextBall(ref h)); Assert.Same(a, e.NextBall(ref h)); Assert.Same(b, e.NextBall(ref h)); Assert.Same(c, e.NextBall(ref h)); Assert.Same(a, e.NextBall(ref h)); var in24 = LevelHand.On(new Vec3(15f, 60f, 15f)); Assert.Same(a, e.NextBall(ref in24));   // 转一圈回来；在平的房间里：到第一个
        }

        [Fact]
        public void APadOnAnotherWorldStaysOnItsOwnGround()
        {
            // 传送装置的两头差不多一样高、一样左右，也不对平：各在各的地面上
            var p = new PadHand(); var e = p.Ed; e.Grow(6); p.Ball("planet room (radius 10)", Planet, R); var side = On(Planet, R, new Vec3(0f, 0f, -1f)); var it = e.Put(e.Held(Piece("teleporter"), LevelHand.On(side), 0f, 0f));
            var hand = new Vec3(side.X + 0.2f, side.Y + 0.2f, 8f); var far = e.HeldEnd(it.Id, hand, false).PosB; Assert.Equal(hand.X, far.X, 3); Assert.Equal(hand.Y - it.HalfY, far.Y, 3);
            // 壳的顶上（倒挂着的一头）：还算在壳里
            var b = p.Ball("shell room (radius 10)", Shell, Rs); var cp = e.Put(e.Held(Piece("checkpoint"), On(Shell, Rs, new Vec3(0f, 1f, 0f)), 0f, 0f)); Assert.Equal(1, e.RoomOf(cp));
        }

        [Fact]
        public void GuardsOnlyThreatenPlacesInTheirOwnWorldAndWalkTheirRoundOnTheBall()
        {
            Func<LevelEditor, bool> near = x => x.Problems().Any(m => m.Contains("can chase players to")); var e = Three(); var guard = e.Items.Single(i => i.Kind == EditKind.GuardPatrol); var cp = e.Items.Single(i => i.Kind == EditKind.Checkpoint);
            Vec3 was = guard.Pos, wasB = guard.PosB; guard.Pos = On(Planet, R, new Vec3(-1f, 0f, 0.7f)); guard.PosB = On(Planet, R, new Vec3(-1f, 0.3f, 0.7f)); Assert.True(near(e));   // 同一个星球上太近：不行
            // 离得近、但隔着球面：追不过去
            guard.Pos = was; guard.PosB = wasB; Assert.False(near(e)); var flat = e.Items.First(i => i.Kind == EditKind.Block); flat.Pos = Planet + new Vec3(28f, -5f, 0f); var start = e.Items.Single(i => i.Kind == EditKind.Start); start.Pos = flat.Pos + new Vec3(0f, 1f, 0f);
            foreach (var g in new[] { guard }) { g.Pos = On(Planet, R + 11f, new Vec3(1f, -0.1f, 0f)); g.PosB = On(Planet, R + 11f, new Vec3(1f, 0f, 0f)); } Assert.False(near(e));
            // 对局里：沿球面在两头之间来回走，不离开星球
            var lp = new Player(Three().ToBlueprint()); int u = Enumerable.Range(0, lp.Sim.Count).Single(i => lp.Sim.E[i].Posted); var rooms = lp.Sim.Terrain.Rooms; float a = float.MaxValue, b = float.MaxValue;
            for (int t = 0; t < 900; t++) { lp.Run(1, 0f, 0); var m = lp.Sim.E[u].M; Assert.Equal(1, m.Room); Assert.InRange(m.Y, -0.3f, 0.3f); a = Math.Min(a, rooms.Shape(1).GroundDist(m.Pos, rooms.ToRoom(was).Pos)); b = Math.Min(b, rooms.Shape(1).GroundDist(m.Pos, rooms.ToRoom(wasB).Pos)); }
            Assert.True(a < 2.2f && b < 2.2f, a + " " + b);
        }
    }
}
