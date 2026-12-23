// InnerTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：AKeyCardIsCarriedToItsDoorAndStaysOnItsCarrierThroughAFailure、APeriodicHazardTakesShieldEachTimeItTouchesYouAndOnlyAnEmptyShieldIsAFailure、ABeamWeaponStrikesASwitchToo、AGoAndReturnLiftTravelsWhileItsPlateIsHeldStopsAtTheFarEndAndComesBackWhenReleased、Play、Box、Flat、ALevelBlueprintSurvivesBeingWrittenAsTextAndReadBack、AnInvalidLevelBlueprintSaysWhatIsWrongAndCannotBeBuilt、AnUploadCarriesTheLevelAndItsRecordingAndIsCheckedLikeSaving……
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // ARC-R68（用户 2026-12-12 08:30 前后）：碰到就捡起、带着走，带到对应的门前门就开；
        // ARC-R131、R134（用户 2026-12-12 18:06、18:26）：“失败回到检查点时没用掉的钥匙卡留在身上”“掉落和归位作废”
        [Fact]
        public void AKeyCardIsCarriedToItsDoorAndStaysOnItsCarrierThroughAFailure()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var t = s.Terrain; var key = t.Mech[KeyK]; var door = t.DoorSolid(LockK); float floor = door.Min.Y, rad = r.Units[s.E[p].Unit].Radius;
            // 没有钥匙：走到门跟前门也不开，过不去
            Put(s, p, door.Min.X - 1f, floor);
            for (int k = 0; k < 2 * r.TickHz; k++) Step(s, p, 1f, 0f, k % 15 == 0);
            Assert.Equal(0, s.MechState[LockK]); Assert.True(s.E[p].M.Pos.X < door.Min.X);
            // 碰到钥匙：带上了，钥匙跟着人走
            Put(s, p, key.Pos.X, t.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Put(s, p, door.Min.X - 6f, floor + 0f); Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
            Assert.Equal(38.6f, s.KeyAt[KeyK].X, 1);
            // 带着钥匙卡的人在这里被打倒：钥匙卡留在他身上，跟着他回检查点
            Kill(s, p); Idle(s, p, 0.1);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Idle(s, p, 2);                                   // 他回到了检查点
            Assert.True(s.E[p].Alive); Assert.Equal(t.Course.Checkpoints[0].X, s.E[p].M.Pos.X, 1);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(t.Course.Checkpoints[0].X, s.KeyAt[KeyK].X, 1);
            // 过多久都还在身上（原来 20 秒归位的规则作废）
            Idle(s, p, 25);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            Put(s, p, 38.6f, floor); Idle(s, p, 0.2);
            // 带到门跟前：门开，钥匙用掉；之后人走开、被打倒，门都还开着
            Put(s, p, door.Min.X - 1f, floor); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Used, s.MechState[KeyK]); Assert.Equal(1, s.MechState[LockK]);
            Assert.False(t.Solids.BlocksBody((door.Min.X + door.Max.X) * 0.5f, t.Course.PlaneZ, rad, floor + 0.05f, r.BodyHeight));
            Kill(s, p); Idle(s, p, 25);
            Assert.Equal(KeyState.Used, s.MechState[KeyK]); Assert.Equal(1, s.MechState[LockK]);
        }

        // ARC-R69（用户）：周期障碍“扣护盾，护盾扣光才算失败”
        [Fact]
        public void APeriodicHazardTakesShieldEachTimeItTouchesYouAndOnlyAnEmptyShieldIsAFailure()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            var bar = s.Terrain.Mech[BarK]; float full = r.Units[s.E[p].Unit].MaxShield, floor = bar.Track.A.Y - bar.Half.Y;
            Assert.Equal(300f, full); Assert.Equal(60f, r.Weapons[bar.Weapon].Damage);   // 伤害取自它的武器（ARC-R180）
            // 站在杆扫过的那一段的正中：它一个来回（3 秒）碰到人两次，每次扣 60；它不挡路，人没有被推走
            float mid = (bar.Track.A.X + bar.Track.B.X) * 0.5f;
            Put(s, p, mid, floor);
            float least = full; int hits = 0;
            for (int t = 0; t < 3 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); if (s.E[p].Shield < least - 1f) { hits++; Assert.InRange(least - s.E[p].Shield, 50f, 60.5f); least = s.E[p].Shield; } }   // 每次 60，减去两次之间护盾自己回的一点
            Assert.Equal(2, hits); Assert.Equal(mid, s.E[p].M.Pos.X, 1); Assert.Equal(0, s.InnerFails[0]);
            // 一直站着：扣到第五下护盾空了，这才算一次失败，回到检查点（这里是起点）
            for (int t = 0; t < 12 * r.TickHz && s.InnerFails[0] == 0; t++) { Step(s, p, 0f, 0f, false); s.E[p].Shield = Math.Min(s.E[p].Shield, least); least = s.E[p].Shield; }
            Assert.Equal(1, s.InnerFails[0]);
            Idle(s, p, 1.2);
            Assert.True(s.E[p].Alive); Assert.Equal(s.Terrain.Course.Start.X, s.E[p].M.Pos.X, 1); Assert.Equal(full, s.E[p].Shield);
            // 站在它扫不到的地方：不扣
            Put(s, p, bar.Track.B.X + 1.2f, floor); Idle(s, p, 4);
            Assert.Equal(full, s.E[p].Shield);
        }

        // 激光这类出手即到的武器也拨得动开关（ARC-R65 的补充：第一批只接了近战与子弹）
        [Fact]
        public void ABeamWeaponStrikesASwitchToo()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p, MatchRuleSet.UnitLaser);
            var sw = s.Terrain.Mech[SwitchK];
            Put(s, p, sw.Pos.X + 3f, s.Terrain.Course.Checkpoints[0].Y);
            aim = 0f;                                              // 先背对着照：不算
            for (int t = 0; t < 10; t++) { Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Light)); s.Step(); }
            Assert.Equal(0, s.MechState[SwitchK]);
            aim = 3.14159265f;                                     // 转过来照它一小会儿（比“同一下只算一次”的 0.4 秒短）：切换一次
            for (int t = 0; t < 8; t++) { Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Light)); s.Step(); }
            Idle(s, p, 0.1);
            Assert.Equal(1, s.MechState[SwitchK]);
        }

        // 自己回位的升降机（MechPart.Return）：通了升到另一头停住，断了自己降回来；半路上换了通断，从所在的地方掉头
        [Fact]
        public void AGoAndReturnLiftTravelsWhileItsPlateIsHeldStopsAtTheFarEndAndComesBackWhenReleased()
        {
            var r = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true });
            r.SolidLevel = "lift-test";
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, MatchRuleSet.UnitRifle);
            var t = s.Terrain; var plate = t.Mech[0]; var track = t.Movers[0].Track;
            Func<float> liftY = () => t.Movers[0].Group.Pose.Pos.Y;
            // 没人踩：停在底下不动
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 2);
            Assert.Equal(track.A.Y, liftY());
            // 踩着：升到顶（半个周期，3 秒），然后停在顶上，不往回走
            Put(s, p, plate.Pos.X, plate.Pos.Y); Idle(s, p, 1.5);
            Assert.InRange(liftY(), track.A.Y + 1.2f, track.A.Y + 1.8f);
            Idle(s, p, 2);
            Assert.Equal(track.B.Y, liftY(), 3);
            Idle(s, p, 5);
            Assert.Equal(track.B.Y, liftY(), 3);
            // 走开：自己降回来；降到一半再踩上去，从那里掉头往上
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 1.5);
            float half = liftY();
            Assert.InRange(half, track.A.Y + 1.2f, track.A.Y + 1.8f);
            Put(s, p, plate.Pos.X, plate.Pos.Y); Idle(s, p, 0.5);
            Assert.InRange(liftY(), half + 0.3f, half + 0.7f);
            // 再走开：降到底，停在底下
            Put(s, p, plate.Pos.X - 3f, plate.Pos.Y); Idle(s, p, 6);
            Assert.Equal(track.A.Y, liftY(), 3);
        }

        // ------------------------------------------------------------------ 关卡是数据：关卡蓝图（ARC-R18、ARC-R71；IW-028、029；IWA-08）

        static Simulation Play(LevelBlueprint bp, out MatchRuleSet r, out int p, int unit = MatchRuleSet.UnitRifle)
        {
            r = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true });
            r.SolidLevel = SolidLevels.Register(bp); r.ArenaSize = bp.Size;
            var s = new Simulation(r);
            p = s.JoinPlayer(0, unit);
            return s;
        }

        static BlueprintPart Box(float x0, float x1, float y0, float y1)
        {
            return new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, 32f), Half = new Vec3((x1 - x0) * 0.5f, (y1 - y0) * 0.5f, 1.5f) };
        }

        /// <summary>一段平地，上面按需要立几扇门（每扇是一块方块体）：试机关用。</summary>
        static LevelBlueprint Flat(MechPart[] mech, params float[] doorsAt)
        {
            var solids = new List<BlueprintPart> { Box(4f, 60f, 0f, 2f) };
            foreach (float x in doorsAt) solids.Add(Box(x, x + 0.6f, 2f, 5.5f));
            return new LevelBlueprint { Name = "flat", Side = true, PlaneZ = 32f, FailBelowY = 0.5f, Start = new Vec3(6f, 2f, 32f), Goal = new Vec3(58f, 2f, 32f), Solids = solids.ToArray(), Mech = mech };
        }

        // BLD-07、IW-029：蓝图保存形状与全部配置。存成文本、读回来逐字相同；从文本读回来的关卡定型出来与原来的是同一个
        [Fact]
        public void ALevelBlueprintSurvivesBeingWrittenAsTextAndReadBack()
        {
            var bp = Levels.SideTest();
            Assert.Empty(bp.Validate());
            string text = bp.ToText();
            var back = LevelBlueprint.Parse(text);
            Assert.Equal(text, back.ToText()); Assert.Equal(bp.Hash(), back.Hash());
            Assert.Empty(back.Validate());
            var a = bp.Build(30); var b = back.Build(30);
            Assert.Equal(a.Statics.Items.Length, b.Statics.Items.Length); Assert.Equal(a.Mech.Length, b.Mech.Length); Assert.Equal(a.Movers[0].Track.PeriodTicks, b.Movers[0].Track.PeriodTicks);
            for (int i = 0; i < a.Statics.Items.Length; i++) { Assert.Equal(a.Statics.Items[i].Min.X, b.Statics.Items[i].Min.X); Assert.Equal(a.Statics.Items[i].Max.Y, b.Statics.Items[i].Max.Y); Assert.Equal(a.Statics.Items[i].AxisX.Y, b.Statics.Items[i].AxisX.Y); }
            Assert.Equal(a.Mech[6].Track.PeriodTicks, b.Mech[6].Track.PeriodTicks); Assert.Equal(3 * 30, b.Mech[6].Track.PeriodTicks);
            // 改一个数，指纹就变
            back.Goal = new Vec3(back.Goal.X - 1f, back.Goal.Y, back.Goal.Z);
            Assert.NotEqual(bp.Hash(), back.Hash());
            // 读不懂的文本说明是哪一行
            Assert.Throws<FormatException>(() => LevelBlueprint.Parse("solid 0,0,0 1,1,1 0 0 0\n"));
            Assert.Contains("line 2", Assert.Throws<FormatException>(() => LevelBlueprint.Parse("level x 1 side 32 0.5 64\nmech lever radius=1\n")).Message);
        }

        // 玩家自己搭的关卡可以很复杂，也可以搭错：每一处不合规矩的地方给一句话，一处都没有才能定型、登记（ARC-R71）
        [Fact]
        public void AnInvalidLevelBlueprintSaysWhatIsWrongAndCannotBeBuilt()
        {
            Func<Action<LevelBlueprint>, string> wrong = change => { var bp = Levels.SideTest(); change(bp); return string.Join(" | ", bp.Validate().ToArray()); };
            Assert.Contains("names solid 99", wrong(bp => bp.Mech[3].Solid = 99));
            Assert.Contains("both the door for solid 8", wrong(bp => bp.Mech[5].Solid = 8));
            Assert.Contains("does not come before it", wrong(bp => bp.Mech[1].Inputs = new[] { 2 }));                 // 读排在后面的：连成环的也是这一条
            Assert.Contains("gives no on/off", wrong(bp => bp.Mech[5].Inputs = new[] { 3 }));                         // 门读门
            Assert.Contains("senses the world and cannot read", wrong(bp => bp.Mech[2].Inputs = new[] { 0 }));
            Assert.Contains("reads no other part", wrong(bp => bp.Mech[3].Inputs = new int[0]));
            Assert.Contains("the start does not stand on top of a solid", wrong(bp => bp.Start = new Vec3(13f, 2f, 32f)));   // 在缺口上方
            Assert.Contains("checkpoint 0 is not on the side-scroller's plane", wrong(bp => bp.Checkpoints[0] = new Vec3(27.5f, 4f, 33f)));
            Assert.Contains("the goal is below the fail line", wrong(bp => bp.Goal = new Vec3(57f, 0.2f, 32f)));
            Assert.Contains("solid 0 has no size", wrong(bp => bp.Solids[0].Half = new Vec3(0f, 1f, 1f)));
            Assert.Contains("needs a hold time", wrong(bp => { bp.Mech[6] = new MechPart { Kind = MechKind.Timer, Inputs = new[] { 0 } }; }));
            Assert.Contains("at most 30", wrong(bp => { var many = new List<MechPart>(bp.Mech); while (many.Count < 31) many.Add(new MechPart { Kind = MechKind.Sensor, Pos = new Vec3(6f, 3f, 32f), Radius = 1f }); bp.Mech = many.ToArray(); }));
            var bad = Levels.SideTest(); bad.Mech[3].Solid = 99;
            Assert.Throws<InvalidOperationException>(() => bad.Build(30));
            Assert.Throws<ArgumentException>(() => SolidLevels.Register(bad));
        }

        // ARC-R186（用户 2026-12-13 11:03）：“留好换成账号的接口就行，开始做4吧”——玩家关卡传上服务器：蓝图和通关录像拼成一份，服务器用与保存同一个核对收下
        [Fact]
        public void AnUploadCarriesTheLevelAndItsRecordingAndIsCheckedLikeSaving()
        {
            var bp = LevelBlueprint.Parse(Levels.SideTest().ToText());
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(s, p, bp.Goal.X + 5f, 120) >= 0 && s.InnerClearedTick >= 0);
            var proof = new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            string text = LevelUpload.Pack(bp.ToText(), proof.ToText()), why;
            LevelProof got;
            var back = LevelUpload.Check(text, out got, out why);
            Assert.True(back != null, why);
            Assert.Equal(bp.ToText(), back.ToText()); Assert.Equal(proof.ToText(), got.ToText());
            Assert.NotNull(LevelUpload.Check(text.Replace("\n", "\r\n"), out got, out why));                     // Windows 的换行也认
            // 录像没走到终点、只有蓝图、乱写的、太长的：都不收，并说出原因
            var cut = new LevelProof { LevelHash = proof.LevelHash, Unit = proof.Unit, TickHz = proof.TickHz, Inputs = new InputCmd[proof.Inputs.Length - 2 * r.TickHz] };
            Array.Copy(proof.Inputs, cut.Inputs, cut.Inputs.Length);
            Assert.Null(LevelUpload.Check(LevelUpload.Pack(bp.ToText(), cut.ToText()), out got, out why)); Assert.Contains("without reaching the goal", why);
            Assert.Null(LevelUpload.Check(bp.ToText(), out got, out why)); Assert.Contains(LevelUpload.Divider, why);
            Assert.Null(LevelUpload.Check("level\n" + LevelUpload.Divider + "\nproof\n", out got, out why)); Assert.NotEqual("", why);
            Assert.Null(LevelUpload.Check(new string('x', LevelUpload.MaxChars + 1), out got, out why)); Assert.Contains("longer than", why);
        }

        // ARC-R188（用户 2026-12-13 12:00）：“由于存在多人模式，且只要一个玩家抵达终点就算通关，所以应给后面的玩家继续抵达终点的机会，
        // 这里就在通关以给出提示，玩家可以继续游玩，然后给出手动退出关卡的按钮即可”
        // 原来通关那一刻对局就结束了、关卡规则全停：走出地板不算掉下去，站在看不见的地面上一直走（Unity 里联网试玩时看到的）
        [Fact]
        public void ReachingTheGoalClearsTheLevelButPlayGoesOnForEveryoneElse()
        {
            var bp = LevelBlueprint.Parse("level my-leveldraft-test 1 side 32 0.5 64\nstart 6.153579,0.70146275,32\ngoal 12.844302,0.70146275,32\nsolid 9.294302,-0.29853725,32 4,1,1.5 0 0 0\n");
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            var log = new Log(); s.Events = log;
            int q = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.True(q >= 0);
            for (int t = 0; t < 5 * r.TickHz && s.InnerClearedTick < 0; t++) Step(s, p, 1f, 0f, false);
            Assert.True(s.InnerClearedTick >= 0); Assert.False(s.Ended);
            var reached = log.Of(MatchEventType.InnerCleared);
            Assert.Single(reached); Assert.Equal(p, reached[0].A); Assert.Equal(1, (int)reached[0].C);   // 第一个到的：关卡通关
            Assert.Equal(s.InnerClearedTick / (float)r.TickHz, reached[0].V, 3);   // 用时从进来那一刻算（ARC-R191）：甲在第 0 个 tick 进来
            Assert.Equal(0, reached[0].D);   // 乙在房间里：不是单人闯关（ARC-R195）
            // 接着往右走出地板：照样算掉下去一次，回到起点（关卡规则没停）
            int fails = s.InnerFails[s.SlotOf[p]];
            for (int t = 0; t < 6 * r.TickHz && s.InnerFails[s.SlotOf[p]] == fails; t++) Step(s, p, 1f, 0f, false);
            Assert.Equal(fails + 1, s.InnerFails[s.SlotOf[p]]);
            Idle(s, p, r.Inner.RetrySec + 0.2);
            Assert.True(s.E[p].Alive); Assert.Equal(bp.Start.X, s.E[p].M.Pos.X, 2);
            // 再走到终点：同一个人不再报
            for (int t = 0; t < 5 * r.TickHz && s.E[p].M.Pos.X < bp.Goal.X; t++) Step(s, p, 1f, 0f, false);
            Idle(s, p, 0.5);
            Assert.Single(log.Of(MatchEventType.InnerCleared));
            // 后面的人到终点：报一次（不是第一个）
            Put(s, q, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            reached = log.Of(MatchEventType.InnerCleared);
            Assert.Equal(2, reached.Count); Assert.Equal(q, reached[1].A); Assert.Equal(0, (int)reached[1].C);
            Assert.Equal((reached[1].Tick - 0) / (float)r.TickHz, reached[1].V, 3);   // 乙也是第 0 个 tick 进来的
            Assert.False(s.Ended);
            // 他离开、又有人进来坐同一个位置：新来的人到了也报
            s.LeavePlayer(q); int q2 = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Put(s, q2, bp.Goal.X, bp.Goal.Y); Idle(s, p, 0.2);
            Assert.Equal(3, log.Of(MatchEventType.InnerCleared).Count);
        }

        // 2026-12-13 在 Unity 里上传时发现：Unity（Mono）和服务器（.NET 8）把同一个 float 写成不同的文字，关卡指纹对不上，服务器说录像对的是别的版本。
        // 现在由 FloatText 自己写：最短、读得回同一个数、排版和 .NET 8 的 "R" 一样（Mono 上另外对过 40 万个数，逐字相同）
        [Fact]
        public void NumbersInLevelTextAreWrittenTheSameEverywhereAndReadBackExactly()
        {
            Assert.Equal("0.1", FloatText.Of(0.1f)); Assert.Equal("-0", FloatText.Of(-0f)); Assert.Equal("0", FloatText.Of(0f));
            Assert.Equal("1E+09", FloatText.Of(1e9f)); Assert.Equal("100000000", FloatText.Of(1e8f));
            Assert.Equal("0.0001", FloatText.Of(0.0001f)); Assert.Equal("1E-05", FloatText.Of(1e-5f));
            Assert.Equal("-0.053256635", FloatText.Of(-0.053256635f));   // Mono 的 "R" 写成 -0.0532566346
            Assert.Equal("1E-45", FloatText.Of(float.Epsilon)); Assert.Equal("3.4028235E+38", FloatText.Of(float.MaxValue));
            var r = new Random(7); var b = new byte[4];
            for (int i = 0; i < 20000; i++)
            {
                r.NextBytes(b); float v = BitConverter.ToSingle(b, 0);
                if (float.IsNaN(v) || float.IsInfinity(v)) continue;
                string t = FloatText.Of(v);
                Assert.Equal(v, float.Parse(t, System.Globalization.CultureInfo.InvariantCulture));
                Assert.Equal(v.ToString("R", System.Globalization.CultureInfo.InvariantCulture), t);   // 测试跑在 .NET 8 上：和它的 "R" 一样，已有的关卡文字不变
            }
        }

        // ARC-R187（用户 2026-12-13 11:15）：“应该允许用户建造内部世界以后不提交，暂存草稿，只是自己未通关时不能上传”
        [Fact]
        public void ADraftCanBeKeptAtAnyTimeButOnlyAClearedLevelGoesUp()
        {
            // 搭了一半：没有起点、没有终点，也能存，读回来还是这一份；但它不能试玩、上传、开房间
            var ed = new LevelEditor { Name = "half-done" };
            ed.Place(Piece("floor 8x2"), 10f, 3f);
            var d = ed.Place(Piece("door"), 12f, 5.75f); var pl = ed.Place(Piece("plate (stays)"), 9f, 4.07f);
            Assert.Null(ed.Connect(pl.Id, d.Id));
            string proofText, why;
            string text = ed.SaveDraft(null, out proofText, out why);
            Assert.NotNull(text); Assert.Null(proofText); Assert.Contains("needs a start", why);
            var bp = LevelBlueprint.Parse(text);
            Assert.True(bp.NoStart && bp.NoGoal);
            Assert.Equal(new[] { "the level needs a start", "the level needs a goal" }, bp.Validate().ToArray());
            var back = LevelEditor.FromBlueprint(bp);
            Assert.Equal(text, back.ToBlueprint().ToText());
            Assert.Equal(ed.Problems(), back.Problems());
            Assert.Throws<ArgumentException>(() => SolidLevels.Register(bp));
            string level; LevelProof got;
            Assert.False(back.TrySave(null, out level, out proofText, out why));
            Assert.Null(LevelUpload.Check(LevelUpload.Pack(text, "proof 0 0 0\n"), out got, out why));
            // 放上起点、终点之后照样读得回来；名字中间可以有空格（STN-R135），两头不行，这时什么也不存
            back.Place(Piece("START"), 7f, 5f); back.Place(Piece("GOAL"), 13f, 5f);
            string text2 = back.SaveDraft(null, out proofText, out why);
            Assert.False(LevelBlueprint.Parse(text2).NoStart); Assert.Null(proofText);
            back.Name = "has  two spaces";
            Assert.Equal("has  two spaces", LevelBlueprint.Parse(back.SaveDraft(null, out proofText, out why)).Name);
            foreach (string bad in new[] { "", " front", "back ", "a\tb", "a\nb" }) { back.Name = bad; Assert.Null(back.SaveDraft(null, out proofText, out why)); Assert.Equal(LevelBlueprint.NeedsName, why); }

            // 通关过的：存的时候录像一起给出（之后可以上传）；改了一下再存，录像就不给了（要再通关一遍才能上传）
            var side = LevelEditor.FromBlueprint(LevelBlueprint.Parse(Levels.SideTest().ToText()));
            var sbp = side.ToBlueprint();
            MatchRuleSet r; int p;
            var sim = Play(sbp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(sim, p, sbp.Goal.X + 5f, 120) >= 0 && sim.InnerClearedTick >= 0);
            var proof = new LevelProof { LevelHash = sbp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            Assert.Equal(sbp.ToText(), side.SaveDraft(proof, out proofText, out why));
            Assert.Equal(proof.ToText(), proofText);
            side.Place(Piece("floor 8x2"), 60f, 20f);
            Assert.NotNull(side.SaveDraft(proof, out proofText, out why));
            Assert.Null(proofText); Assert.Contains("different version", why);
        }

        // ARC-R71（用户 2026-12-12 08:58）：“必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”；IWA-08：通关验证存成一份输入录像，重放确认
        [Fact]
        public void ARecordingOfTheAuthorClearingTheLevelProvesItAndNothingElseDoes()
        {
            var bp = LevelBlueprint.Parse(Levels.SideTest().ToText());      // 从文本读回来的那一份
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p, MatchRuleSet.UnitSword);
            record = new List<InputCmd>();
            Assert.True(RunRight(s, p, bp.Goal.X + 5f, 120) >= 0 && s.InnerClearedTick >= 0);
            var proof = new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitSword, TickHz = r.TickHz, Inputs = record.ToArray() };
            record = null;
            string why;
            Assert.True(bp.VerifyClear(proof, out why), why);
            Assert.True(bp.VerifyClear(proof, out why), why);                // 重放几遍都一样
            // 录像没走到终点（少了最后两秒）：不算
            var cut = new LevelProof { LevelHash = proof.LevelHash, Unit = proof.Unit, TickHz = proof.TickHz, Inputs = new InputCmd[proof.Inputs.Length - 2 * r.TickHz] };
            Array.Copy(proof.Inputs, cut.Inputs, cut.Inputs.Length);
            Assert.False(bp.VerifyClear(cut, out why)); Assert.Contains("without reaching the goal", why);
            // 通关之后又改了关卡：原来的录像不算（哪怕只是把终点挪近）
            var edited = LevelBlueprint.Parse(bp.ToText()); edited.Goal = new Vec3(edited.Goal.X - 0.5f, edited.Goal.Y, edited.Goal.Z);
            Assert.False(edited.VerifyClear(proof, out why)); Assert.Contains("different version", why);
            // 冒充是在改过的那一份上录的：重放一遍，走得到就算、走不到就不算——这里把锁着的门的钥匙挪到够不着的高处，走不到
            var locked = LevelBlueprint.Parse(bp.ToText()); locked.Mech[4].Pos = new Vec3(28.8f, 12f, 32f);
            var forged = new LevelProof { LevelHash = locked.Hash(), Unit = proof.Unit, TickHz = proof.TickHz, Inputs = proof.Inputs };
            Assert.False(locked.VerifyClear(forged, out why)); Assert.Contains("without reaching the goal", why);
            // 不是玩家能用的单位、帧率不对、没有录像、关卡本身不合规矩
            Assert.False(bp.VerifyClear(new LevelProof { LevelHash = bp.Hash(), Unit = MatchRuleSet.UnitMonster, TickHz = r.TickHz, Inputs = proof.Inputs }, out why));
            Assert.False(bp.VerifyClear(new LevelProof { LevelHash = bp.Hash(), Unit = proof.Unit, TickHz = 60, Inputs = proof.Inputs }, out why));
            Assert.False(bp.VerifyClear(null, out why));
            var broken = LevelBlueprint.Parse(bp.ToText()); broken.Mech[3].Solid = 99;
            Assert.False(broken.VerifyClear(proof, out why)); Assert.Contains("not valid", why);
        }

        // 机关第三批：感应器、线路（能源传导）、定时器。连接可以一件接一件：感应器 → 线路（反过来）→ 门；感应器 → 延时 → 门；自己循环的定时器 → 门
        [Fact]
        public void SensorsRelaysAndTimersChainInOneTickWithoutLoops()
        {
            var mech = new[]
            {
                new MechPart { Kind = MechKind.Sensor, Pos = new Vec3(10f, 3.5f, 32f), Radius = 2f },             // 0：10 米处的感应器，范围伸到空中
                new MechPart { Kind = MechKind.Relay, Inputs = new[] { 0 }, Invert = true },                       // 1：线路，反过来：没人的时候通
                new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } },                            // 2：没人靠近感应器时开着的门
                new MechPart { Kind = MechKind.Timer, Inputs = new[] { 0 }, HoldSec = 2f },                        // 3：延时 2 秒
                new MechPart { Kind = MechKind.Door, Solid = 2, Inputs = new[] { 3 } },                            // 4：感应到之后开、人走了再开 2 秒
                new MechPart { Kind = MechKind.Timer, OnSec = 1f, OffSec = 1f },                                   // 5：自己循环，通 1 秒断 1 秒
                new MechPart { Kind = MechKind.Relay, Inputs = new[] { 5, 0 }, All = true },                       // 6：循环通着、并且有人
                new MechPart { Kind = MechKind.Door, Solid = 3, Inputs = new[] { 6 } },                            // 7
            };
            var bp = Flat(mech, 20f, 30f, 40f);
            Assert.Empty(bp.Validate());
            MatchRuleSet r; int p;
            var s = Play(bp, out r, out p);
            var log = new Log(); s.Events = log;
            Put(s, p, 15f, 2f); Idle(s, p, 0.5);
            Assert.Equal(new byte[] { 0, 1, 1 }, new[] { s.MechState[0], s.MechState[1], s.MechState[2] });   // 没人：线路通、门开
            Assert.Equal(0, s.MechState[4]);
            // 走进感应器的范围：同一个 tick 里线路断、那扇门关（门框里没人），延时的那扇开
            log.All.Clear();
            Put(s, p, 10f, 2f); Step(s, p, 0f, 0f, false);
            Assert.Equal(new byte[] { 1, 0, 0, 1, 1 }, new[] { s.MechState[0], s.MechState[1], s.MechState[2], s.MechState[3], s.MechState[4] });
            var chain = log.Of(MatchEventType.MechChanged).FindAll(e => e.A <= 4);
            Assert.Equal(5, chain.Count); foreach (var e in chain) Assert.Equal(chain[0].Tick, e.Tick);
            // 在范围里跳起来（脚离地）：感应器仍然通（它不用踩着）
            for (int t = 0; t < 12; t++) { Step(s, p, 0f, 0f, t == 0); Assert.Equal(1, s.MechState[0]); }
            // 走开：线路立刻通；延时的那扇门再开 2 秒才关
            Put(s, p, 15f, 2f); Step(s, p, 0f, 0f, false);
            Assert.Equal(0, s.MechState[0]); Assert.Equal(1, s.MechState[1]); Assert.Equal(1, s.MechState[4]);
            Idle(s, p, 1.8); Assert.Equal(1, s.MechState[4]);
            Idle(s, p, 0.4); Assert.Equal(0, s.MechState[4]);
            // 自己循环的定时器：每 2 秒里通 1 秒；“全部通了才算”的线路只在循环通着、并且有人的时候通
            int onTicks = 0;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); onTicks += s.MechState[5]; Assert.Equal(0, s.MechState[6]); }
            Assert.Equal(2 * r.TickHz, onTicks);
            Put(s, p, 10f, 2f);
            int both = 0;
            for (int t = 0; t < 4 * r.TickHz; t++) { Step(s, p, 0f, 0f, false); both += s.MechState[7]; Assert.Equal(s.MechState[5], s.MechState[6]); }
            Assert.InRange(both, 2 * r.TickHz - 2, 2 * r.TickHz + 2);
        }

        // ARC-R131、R135：“多人时一人拿到就行”——一个人带着钥匙卡，队里另一个人走到门跟前门也开；带着的人离开对局，钥匙卡回到原处
        [Fact]
        public void AKeyCardHeldByOnePlayerOpensTheDoorForATeammateAndGoesHomeIfItsCarrierLeaves()
        {
            MatchRuleSet r; Log log; int p;
            var s = Start(out r, out log, out p);
            int mate = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            var t = s.Terrain; var key = t.Mech[KeyK]; var door = t.DoorSolid(LockK); float floor = door.Min.Y;
            Put(s, p, key.Pos.X, t.Course.Checkpoints[0].Y); Idle(s, p, 0.2);
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(p, s.KeyCarrier[KeyK]);
            // 带着的人离开对局：钥匙卡回到原处
            s.LeavePlayer(p);
            s.Step();
            Assert.Equal(KeyState.Home, s.MechState[KeyK]); Assert.Equal(key.Pos.X, s.KeyAt[KeyK].X);
            // 队友捡起来；第三个人（新加入的）走到门跟前，门开，钥匙卡用掉
            Put(s, mate, key.Pos.X, t.Course.Checkpoints[0].Y); for (int k = 0; k < 6; k++) s.Step();
            Assert.Equal(KeyState.Carried, s.MechState[KeyK]); Assert.Equal(mate, s.KeyCarrier[KeyK]);
            int third = s.JoinPlayer(0, MatchRuleSet.UnitSword);
            Assert.Equal(0, s.MechState[LockK]);
            Put(s, third, door.Min.X - 0.8f, floor); for (int k = 0; k < 6; k++) s.Step();
            Assert.Equal(KeyState.Used, s.MechState[KeyK]); Assert.NotEqual(0, s.MechState[LockK]);
        }

        // ------------------------------------------------------------------ 箱子与能源光束（ARC-R73、R74，用户 2026-12-12 09:13）

        static Vec3 CrateAt(Simulation s, int k) { return s.Terrain.FreePos[s.Terrain.Mech[k].Mover]; }
        void Walk(Simulation s, int p, float dir, double sec) { for (int t = 0; t < sec * s.Rules.TickHz; t++) Step(s, p, dir, 0f, false); }
        static MechPart Crate(float x, float y = 2f) { return new MechPart { Kind = MechKind.Crate, Pos = new Vec3(x, y, 32f), Half = new Vec3(0.5f, 0.5f, 0.5f) }; }
    }
}
