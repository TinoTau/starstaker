// InnerTests 的第 5 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheNewTrapsAreInTheEditorCatalogueAndSurviveTheRoundTrip、ALocalPlaytestRecordsAClearThatVerifies、PlayLevel、GuardOf、Use、GuardsStandWhereTheLevelPutsThemAttackPlayersAndCanBeKilled、GuardsAreInTheEditorCatalogueAndSurviveTheRoundTrip、TheGiantMineCoverIsAPlatformInTheInnerWorld、ASecondaryThrownFromASolidFloorFliesItsFullDistance、BarriersAndCoverHaveTheSameHeightInEveryMode……
using System;
using System.Collections.Generic;
using Xunit;
using static StarStaker.Sim.Tests.TestLevels;

namespace StarStaker.Sim.Tests
{
    public partial class InnerTests
    {
        // 四样新东西都在编辑器的目录里：放下、连线、变成蓝图再打开，一样不走样
        [Fact]
        public void TheNewTrapsAreInTheEditorCatalogueAndSurviveTheRoundTrip()
        {
            var ed = new LevelEditor { Name = "traps" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            var spikes = ed.Place(Piece("spikes"), 12f, 4.3f);
            var shooter = ed.Place(Piece("shooter"), 16f, 8f);
            var tele = ed.Place(Piece("teleporter"), 20f, 4.2f);
            var cd = ed.Place(Piece("plate (countdown)"), 9f, 4.1f);
            Assert.Equal(4f, spikes.Pos.Y, 3); Assert.Equal(4f, tele.Pos.Y, 3);                    // 底边吸到地板顶面
            ed.MoveEnd(tele.Id, 26f, 4f);
            ed.Rotate(shooter.Id); ed.Rotate(shooter.Id);                                         // 朝上
            Assert.Null(ed.Connect(cd.Id, spikes.Id)); Assert.Null(ed.Connect(cd.Id, shooter.Id)); Assert.Null(ed.Connect(cd.Id, tele.Id));
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(4, bp.Mech.Length);
            Assert.Equal(MechKind.Plate, bp.Mech[0].Kind); Assert.Equal(5f, bp.Mech[0].HoldSec);
            var hz = Array.Find(bp.Mech, m => m.Kind == MechKind.Hazard); Assert.Equal(hz.Track.A.X, hz.Track.B.X); Assert.Equal(4.2f, hz.Track.A.Y, 3);
            var sh = Array.Find(bp.Mech, m => m.Kind == MechKind.Shooter); Assert.Equal(90f, sh.Turn.Z); Assert.Equal(MatchRuleSet.WeaponTrapShooter, sh.Weapon); Assert.Equal(3f, MatchRuleSet.DefaultWeapons()[sh.Weapon].CooldownSec);   // 一般是间隔 3 秒一发（ARC-R152）：取自它的武器（ARC-R177）
            var tp = Array.Find(bp.Mech, m => m.Kind == MechKind.Teleport); Assert.True(tp.Return); Assert.Equal(26f, tp.Track.B.X);
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            Assert.Contains(again.Items, it => it.Kind == EditKind.Spikes); Assert.Contains(again.Items, it => it.Kind == EditKind.Teleporter && it.Return);
        }

        // ------------------------------------------------------------------ 本机试玩（ARC-09）：客户端 + 开在本进程里的房间，录下通关

        /// <summary>一个接在本机房间上的客户端：每个 tick 发一条输入、走一步、收消息。</summary>
        internal sealed class LocalPlayer
        {
            public readonly StarStaker.Sim.Net.LocalMatch Match; public readonly StarStaker.Sim.Net.ClientCore Core = new StarStaker.Sim.Net.ClientCore();
            readonly byte[] buf = new byte[4096]; double now;
            public LocalPlayer(LevelBlueprint bp, int from = -1)
            {
                Match = new StarStaker.Sim.Net.LocalMatch(bp, from);
                for (int k = 0; k < 7; k++) { now += 1000.0 / 30; Match.Step(now); }     // 房间先开了一会儿，人才进来
                Match.FromClient(buf, Core.WriteHello(buf, 0, StarStaker.Sim.Net.Proto.TierNone, "author"), 0);
                Run(5, 0f, 0);
                if (Core.Entity < 0) Match.FromClient(buf, Core.WriteJoin(buf, StarStaker.Sim.Net.Proto.SideAuto), now);
                Run(10, 0f, 0);
            }
            public void Run(int ticks, float moveX, byte buttons, float aim = 0f, float moveZ = 0f)
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / 30;
                    int n = Core.Tick(now, new Vec2(moveX, moveZ), aim, buttons, buf);
                    if (n > 0) Match.FromClient(buf, n, now);
                    Match.Step(now);
                    int len; while ((len = Match.ToClient(buf)) > 0) Core.OnMessage(buf, len, now);
                }
            }
            public Simulation Sim { get { return Match.Host.Sim; } }
        }

        // 在本机房间里把箱子与光束测试关打通：录像交给 VerifyClear 重放，通过；存成文本读回来还是通过。没通关拿不到录像
        [Fact]
        public void ALocalPlaytestRecordsAClearThatVerifies()
        {
            var bp = Levels.PuzzleTest();
            var lp = new LocalPlayer(bp);
            Assert.True(lp.Core.Entity >= 0);
            var sim = lp.Sim; int e = lp.Core.Entity; int crate = sim.Terrain.Mech[0].Mover;
            Assert.Null(lp.Match.Proof());
            for (int t = 0; t < 600 && sim.Terrain.FreePos[crate].X < 15.9f; t++) lp.Run(1, 1f, 0);          // 推箱子上板
            Assert.Equal(1, sim.MechState[2]);
            for (int t = 0; t < 900 && sim.E[e].M.Pos.X < 28.6f; t++)                                          // 跳过箱子，走到开关跟前
            {
                bool wall = sim.Terrain.Ground(0, sim.E[e].M.Pos.X + 0.85f, 32f, 0.2f, sim.E[e].M.Y + 1.15f) > sim.E[e].M.Y + 0.3f;
                lp.Run(1, 1f, wall ? InputCmd.Jump : (byte)0);
            }
            Assert.True(sim.E[e].M.Pos.X >= 28.6f, "stuck at " + sim.E[e].M.Pos.X);
            lp.Run(20, 0f, 0); lp.Run(1, 0f, InputCmd.Light); lp.Run(45, 0f, 0);                               // 打开关
            Assert.Equal(1, sim.MechState[3]);
            for (int t = 0; t < 900 && !lp.Match.Cleared; t++) lp.Run(1, 1f, 0);
            Assert.True(lp.Match.Cleared, "not cleared; at " + sim.E[e].M.Pos.X);
            var proof = lp.Match.Proof();
            Assert.NotNull(proof); Assert.True(proof.JoinTick >= 7, "join tick " + proof.JoinTick); Assert.True(MatchRuleSet.IsPlayerUnit(proof.Unit), "unit " + proof.Unit);
            string why;
            Assert.True(bp.VerifyClear(proof, out why), why);
            var back = LevelProof.Parse(proof.ToText());
            Assert.Equal(proof.Inputs.Length, back.Inputs.Length); Assert.Equal(proof.Counts, back.Counts);
            Assert.True(bp.VerifyClear(back, out why), why);
            // 改一条输入里的方向：重放走不到终点
            for (int k = 0; k < back.Inputs.Length; k++) back.Inputs[k].MoveX = 0;
            Assert.False(bp.VerifyClear(back, out why));
        }

        // ------------------------------------------------------------------ 编辑器的模型（ARC-R78 至 R80；IW-028；ARC-R71）

        // ------------------------------------------------------------------ 副武器、套装效果、守卫带进内部世界（ARC-R103 至 R105）

        /// <summary>按关卡蓝图开一局（规则集从关卡的名字建出来：守卫的数量跟着蓝图走）。</summary>
        static Simulation PlayLevel(LevelBlueprint bp, out MatchRuleSet r, out int p, int unit = MatchRuleSet.UnitRifle)
        {
            r = MatchRuleSet.Create("inner-level:" + SolidLevels.Register(bp), new MatchParams { Seed = 1, DynamicJoin = true });
            var s = new Simulation(r);
            p = s.JoinPlayer(0, unit);
            return s;
        }

        static int GuardOf(Simulation s, int nth) { for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Monster && nth-- == 0) return i; return -1; }

        void Use(Simulation s, int p, float toward) { aim = toward; Send(s, p, InputCmd.From(new Vec2(0f, 0f), aim, InputCmd.Secondary)); s.Step(); }

        const string MineA2 = "helmet:A:speed2+shield3:mine-A;armor:A:shield4+regen1:mine-A;weapon:rifle:1-0-0;sec:mine";
        const string SmokeB2 = "helmet:A:speed2+shield3:smoke-B;armor:A:shield4+regen1:smoke-B;weapon:rifle:1-0-0;sec:smoke";

        // ARC-R105（用户 2026-12-12 13:01）：“巡逻单位可以使用占位机器人，用于测试主副武器的攻击和套装效果”
        // 守卫写在关卡蓝图里：存成文本读回来不变；开局时站在蓝图写的地方、是敌对的机器人；看见人就过来打；被主武器打得死
        [Fact]
        public void GuardsStandWhereTheLevelPutsThemAttackPlayersAndCanBeKilled()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "guards";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(16f, 2f, 32f) }, new LevelGuard { Pos = new Vec3(50f, 2f, 32f), Kind = GuardKind.Ranged } };
            string text = bp.ToText();
            Assert.Contains("guard 16,2,32 melee", text); Assert.Contains("guard 50,2,32 ranged", text);
            Assert.Equal(text, LevelBlueprint.Parse(text).ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.Equal(2, r.Monsters);
            int g0 = GuardOf(s, 0), g1 = GuardOf(s, 1);
            Assert.Equal(MatchRuleSet.UnitRobotMelee, s.E[g0].Unit); Assert.Equal(MatchRuleSet.UnitRobotRanged, s.E[g1].Unit);
            Assert.Equal(16f, s.E[g0].M.Pos.X, 3); Assert.Equal(2f, s.E[g0].M.Y, 3); Assert.Equal(50f, s.E[g1].M.Pos.X, 3);
            Assert.True(r.IsHostile(s.E[p].Faction, s.E[g0].Faction));
            // ARC-R106（用户 2026-12-12 13:29）：“守卫应该有追踪距离，不应该追到重生点”
            // 人在起点（离它的岗位 10 米，追踪距离 8 米）：它不动、不打
            float full = s.E[p].Shield;
            Idle(s, p, 4);
            Assert.Equal(full, s.E[p].Shield); Assert.Equal(16f, s.E[g0].M.Pos.X, 3);
            // 走进它的追踪距离：它过来打人；它一直在横版的那个平面上
            Put(s, p, 16f - r.Inner.GuardLeash + 1f, 2f);
            Idle(s, p, 4);
            Assert.True(s.E[p].Shield < full, "the melee guard never hurt the player");
            Assert.Equal(32f, s.E[g0].M.Pos.Z, 3);
            // 人回到起点：它不追过来，走回岗位；人不再掉护盾
            Put(s, p, 6f, 2f);
            Idle(s, p, 6);
            Assert.InRange(s.E[g0].M.Pos.X, 16f - r.RobotArriveDist - 0.01f, 16f + r.RobotArriveDist + 0.01f);   // 回到岗位（到了“算到达”的距离就停，和机器人的移动指令同一个数）
            float after = s.E[p].Shield; Idle(s, p, 2); Assert.True(s.E[p].Shield >= after);
            Put(s, p, 16f - r.Inner.GuardLeash + 1f, 2f);
            // 用主武器把它打死
            for (int t = 0; t < 30 * 30 && s.E[g0].Alive; t++) Attack(s, p, s.E[g0].M.Pos.X > s.E[p].M.Pos.X ? 0f : 3.14159274f);
            Assert.False(s.E[g0].Alive, "the guard survived 30 s of rifle fire: shield " + s.E[g0].Shield);
            // 守卫不在横版平面上的关卡：不合格
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(16f, 2f, 30f) } };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 is not on the side-scroller's plane"));
            // 守卫离起点、检查点太近（追得到重生的地方）：不合格
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(6f + r.Inner.GuardLeash - 1f, 2f, 32f) } };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 can chase players to the start"));
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(40f, 2f, 32f) } }; bp.Checkpoints = new[] { new Vec3(36f, 2f, 32f) };
            Assert.Contains(bp.Validate(), x => x.Contains("guard 0 can chase players to checkpoint 0"));
        }

        // 守卫在编辑器的目录里：放下、变成蓝图、再打开，不走样
        [Fact]
        public void GuardsAreInTheEditorCatalogueAndSurviveTheRoundTrip()
        {
            var ed = new LevelEditor { Name = "guard-ed" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 21f, 5f);
            var near = ed.Place(Piece("guard (melee)"), 12f, 5f);
            Assert.Contains(ed.Problems(), x => x.Contains("can chase players to the start"));   // 离起点太近：编辑器里就说出来
            ed.Remove(near.Id);
            var a = ed.Place(Piece("guard (melee)"), 16f, 5f); var b = ed.Place(Piece("guard (ranged)"), 19f, 5f);
            Assert.Equal(4f, a.Pos.Y, 3);                                          // 脚底吸到地板顶面
            Assert.Equal(GuardKind.Melee, a.Guard); Assert.Equal(GuardKind.Ranged, b.Guard);
            Assert.Empty(ed.Problems());
            var bp = ed.ToBlueprint();
            Assert.Equal(2, bp.Guards.Length); Assert.Equal(GuardKind.Melee, bp.Guards[0].Kind); Assert.Equal(GuardKind.Ranged, bp.Guards[1].Kind);
            var again = LevelEditor.FromBlueprint(LevelBlueprint.Parse(bp.ToText()));
            Assert.Equal(bp.ToText(), again.ToBlueprint().ToText());
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.Equal(16f, s.E[GuardOf(s, 0)].M.Pos.X, 3); Assert.Equal(4f, s.E[GuardOf(s, 0)].M.Y, 3);
        }

        // ARC-R104（用户 2026-12-12 13:01）：“套装效果也应该能带进内部世界，使套装效果参与解谜，比如三角类掩体能够作为高台使用”
        // 三角雷 A 套 2 件：巨大化成物理掩体。平地上走不进去；跳得上它的顶面、站得住；从顶面再跳，上得了平地起跳够不着的台子；到时间它消失，人落回地面
        [Fact]
        public void TheGiantMineCoverIsAPlatformInTheInnerWorld()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "cover-step";
            var solids = new List<BlueprintPart>(bp.Solids); solids.Add(Box(24f, 32f, 2f, 4f)); bp.Solids = solids.ToArray();   // 2 米高的台子：平地起跳（1.2 米）上不去
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            float top = 2f + r.Growth.SetNumbers.CoverTopHeight, body = r.Growth.SetNumbers.GiantRadius, mineX = 24f - body, edge = mineX - body;
            // 没有掩体：一路跳也上不了台子
            for (int t = 0; t < 150; t++) Step(s, p, 1f, 0f, true);
            Assert.True(s.E[p].M.Pos.X < 24f && s.E[p].M.Y < 4f, "climbed the ledge without help");
            // 换上 A 套 2 件的三角雷（在起点换），朝台子前面扔一颗：落地就巨大化，立在它落下的那层地板上
            Put(s, p, 6f, 2f);
            Assert.Equal(WearResult.Ok, s.TryWear(p, Loadout.Parse(MineA2), out string why));
            Assert.Equal(Trait.MineGiant, s.SecTraits[s.SlotOf[p]]);
            Put(s, p, mineX - r.Growth.Mine.ThrowDist, 2f);
            Use(s, p, 0f); Idle(s, p, 0.2);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(body, s.Objects[0].Body);
            Assert.Equal(mineX, s.Objects[0].Pos.X, 3); Assert.Equal(2f, s.Objects[0].Y, 3);
            // 从平地走过去：被挡在它边上
            for (int t = 0; t < 60; t++) Step(s, p, 1f, 0f, false);
            Assert.InRange(s.E[p].M.Pos.X, edge - 0.25f, edge + 0.05f);       // 挡在边上（一步 0.2 米）
            Assert.True(s.E[p].M.Pos.X < edge + 0.05f, "walked into the cover at ground level: x=" + s.E[p].M.Pos.X);
            // 跳上去：站在顶面上
            for (int t = 0; t < 60 && !(Math.Abs(s.E[p].M.Y - top) < 1e-3f && s.E[p].M.VelY == 0f); t++) Step(s, p, 1f, 0f, s.E[p].M.Y <= 2.001f);
            Assert.Equal(top, s.E[p].M.Y, 3);
            Idle(s, p, 0.5); Assert.Equal(top, s.E[p].M.Y, 3);                       // 站得住
            // 从顶面起跳：上了台子
            for (int t = 0; t < 90 && !(s.E[p].M.Pos.X > 24.5f && Math.Abs(s.E[p].M.Y - 4f) < 1e-3f); t++) Step(s, p, 1f, 0f, true);
            Assert.True(s.E[p].M.Pos.X > 24.5f && Math.Abs(s.E[p].M.Y - 4f) < 1e-3f, "did not reach the ledge from the cover: " + s.E[p].M.Pos.X + "," + s.E[p].M.Y);
            // 回到掩体顶上等它消失：人落回地面
            Put(s, p, mineX, top); Idle(s, p, 0.2); Assert.Equal(top, s.E[p].M.Y, 3);
            Idle(s, p, r.Growth.SetNumbers.GiantSec + 1);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(2f, s.E[p].M.Y, 3);
        }

        // 站在方块体搭的地板上扔副武器：按人所在的那一层看路上有没有东西挡着（原来按地面那一层看，地板内部算“挡住”，东西落在脚下）
        [Fact]
        public void ASecondaryThrownFromASolidFloorFliesItsFullDistance()
        {
            var bp = Flat(new MechPart[0]);   // 地板是 y 从 0 到 2 的一整块：地面那一层全在它里面
            bp.Name = "throw";
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"));
            Put(s, p, 10f, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount);
            Assert.Equal(10f + r.Growth.Mine.ThrowDist, s.Objects[0].Pos.X, 3); Assert.Equal(2f, s.Objects[0].Y, 3);
        }

        // ARC-R120（用户 2026-12-12 15:59）：“外部世界的屏障和掩体也要改高度设定，允许跳上巨大化的三角雷”
        // 所有模式里屏障、掩体的高度是同一个数（原来这里核对的是“外面的掩体没有顶面”，被 R120 取代）
        [Fact]
        public void BarriersAndCoverHaveTheSameHeightInEveryMode()
        {
            var inner = MatchRuleSet.Create("inner-side-test");
            foreach (string name in new[] { "pve-zone", "pvp-squad", "pvp-dualship", "inner-side-test" })
            {
                var r = MatchRuleSet.Create(name);
                Assert.True(r.Growth.SetNumbers.CoverTopHeight > 0f && r.Growth.Barrier.Height > 0f, name);
                Assert.Equal(inner.Growth.SetNumbers.CoverTopHeight, r.Growth.SetNumbers.CoverTopHeight);
                Assert.Equal(inner.Growth.Barrier.Height, r.Growth.Barrier.Height);
                Assert.True(r.Growth.SetNumbers.CoverTopHeight < r.JumpHeight, name + ": the cover is too tall to jump onto");   // 跳得上去
            }
            Assert.Equal(3f + inner.Growth.SetNumbers.CoverTopHeight, ObjectShape.TopOf(inner, 3f, 2.5f));
            Assert.Equal(0f, ObjectShape.TopOf(inner, 3f, 0f));                      // 没有实体半径的不是掩体
            Assert.Equal(3f + inner.Growth.Barrier.Height, ObjectShape.TopOf(inner, SecondaryKind.Barrier, 3f, 0f));
        }

        // ARC-R104：“隐形烟雾可以让玩家持续潜行，因为内部世界的敌人逻辑和外部一样”
        // 烟雾弹 B 套 2 件：烟里的自己人隐形。守卫在旁边：没有烟就过来打；人在烟里，它不过来、不打
        [Fact]
        public void TheCloakingSmokeHidesThePlayerFromGuards()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "sneak";
            bp.Guards = new[] { new LevelGuard { Pos = new Vec3(20f, 2f, 32f) } };
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            int g = GuardOf(s, 0);
            s.Wear(p, Loadout.Parse(SmokeB2));
            Assert.Equal(Trait.SmokeCloak, s.SecTraits[s.SlotOf[p]]);
            // 往脚下放烟（朝正上方瞄不了——横版里就朝右放，然后走进烟里）
            Use(s, p, 0f);
            float full = s.E[p].Shield;
            for (int t = 0; t < 90 && s.ObjectCount == 0; t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(1, s.ObjectCount);
            Put(s, p, s.Objects[0].Pos.X, 2f);
            float guardAt = s.E[g].M.Pos.X;
            Idle(s, p, 3);
            Assert.True(s.HasStatus(p, StatusKind.Cloak), "the player in the smoke is not cloaked");
            Assert.Equal(full, s.E[p].Shield);
            Assert.Equal(guardAt, s.E[g].M.Pos.X, 1);
            // 烟散了：守卫过来打
            for (int t = 0; t < 60 * 30 && s.E[p].Shield >= full; t++) Step(s, p, 0f, 0f, false);
            Assert.True(s.E[p].Shield < full, "the guard never attacked after the smoke was gone");
        }

        // ARC-R101、ARC-R103（用户 2026-12-12 13:01：“榴弹也可以破坏特殊墙壁”）：真的打一发榴弹、真的扔一颗三角雷，墙都开
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void GrenadesAndMinesBothOpenABreakableWall(bool grenade)
        {
            var ed = new LevelEditor { Name = grenade ? "wall-g" : "wall-m" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 28f, 5f);
            ed.Place(Piece("breakable wall"), 18f, 5.9f);
            var bp = ed.ToBlueprint();
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p, grenade ? MatchRuleSet.UnitGrenade : MatchRuleSet.UnitRifle);
            int k = Array.FindIndex(s.Terrain.Mech, m => m.Kind == MechKind.Door);
            // 步枪打它没用
            if (!grenade) { Put(s, p, 12f, 4f); for (int t = 0; t < 60; t++) Attack(s, p, 0f); Assert.Equal(0, s.MechState[k]); }
            if (grenade)
            {
                Put(s, p, 12f, 4f);
                for (int t = 0; t < 30 * 8 && s.MechState[k] == 0; t++) Attack(s, p, 0f);
            }
            else
            {
                s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"));
                Put(s, p, 18f - r.Growth.Mine.ThrowDist, 4f);
                Use(s, p, 0f);
                for (int t = 0; t < 30 * 5 && s.MechState[k] == 0; t++) Step(s, p, 0f, 0f, false);
            }
            Assert.Equal(1, s.MechState[k]);
        }

        // ARC-R89（用户 2026-12-12）：换装“只在起点和检查点”——起点跟前、自己到过的检查点跟前能换；别处、还没到过的检查点都不能。没有冷却（合作闯关按 PvE 的“随时切换”）
        [Fact]
        public void GearIsChangedOnlyAtTheStartOrAtACheckpointYouHaveReached()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "switch-place"; bp.Checkpoints = new[] { new Vec3(30f, 2f, 32f) };
            MatchRuleSet r; int p; string why;
            var s = PlayLevel(bp, out r, out p);
            var mine = Loadout.Parse("weapon:rifle:1-0-0;sec:mine"); var smoke = Loadout.Parse("weapon:sword:1-0-0;sec:smoke");
            Assert.True(s.CanSwitchHere(p));
            Assert.Equal(WearResult.Ok, s.TryWear(p, mine, out why));
            Assert.Equal(WearResult.Ok, s.TryWear(p, smoke, out why));                // 马上再换：没有冷却
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit); Assert.Equal((int)SecondaryKind.Smoke, s.SecKind[s.SlotOf[p]]);
            Put(s, p, 6f + r.Inner.SwitchRadius + 0.5f, 2f);
            Assert.Equal(WearResult.NotInFort, s.TryWear(p, mine, out why)); Assert.Contains("start or at a checkpoint", why);
            Assert.Equal(MatchRuleSet.UnitSword, s.E[p].Unit);                        // 没换成
            // 还没碰过的检查点：把人直接放到它旁边一点（没碰到），不能换
            Put(s, p, 30f + r.Inner.SwitchRadius - 0.2f, 2f);
            Assert.Equal(-1, s.InnerCheckpoint);
            Assert.False(s.CanSwitchHere(p));
            // 碰到了：能换
            Put(s, p, 30f, 2f); Idle(s, p, 0.2);
            Assert.Equal(0, s.InnerCheckpoint);
            Assert.Equal(WearResult.Ok, s.TryWear(p, mine, out why));
            Assert.Equal(MatchRuleSet.UnitRifle, s.E[p].Unit);
        }

        // 客户端预测“站在掩体顶上”用的是同一段规则：跳上去、站着、走下来，一路不被校正
        [Fact]
        public void TheClientPredictsStandingOnTheCover()
        {
            var ed = new LevelEditor { Name = "cover-net" };
            ed.Place(Piece("floor 8x2"), 10f, 3f); ed.Place(Piece("floor 8x2"), 18f, 3f); ed.Place(Piece("floor 8x2"), 26f, 3f);
            ed.Place(Piece("START"), 7f, 5f); ed.Place(Piece("GOAL"), 29f, 5f);
            var lp = new LocalPlayer(ed.ToBlueprint());
            var sim = lp.Sim; int e = lp.Core.Entity;
            sim.Wear(e, Loadout.Parse(MineA2));
            lp.Run(1, 0f, InputCmd.Secondary); lp.Run(10, 0f, 0);
            Assert.Equal(1, sim.ObjectCount);
            float top = sim.Objects[0].Y + sim.Rules.Growth.SetNumbers.CoverTopHeight, edge = sim.Objects[0].Pos.X - sim.Objects[0].Body;
            int corrections = lp.Core.M.Corrections;
            for (int t = 0; t < 60; t++) lp.Run(1, 1f, 0);                                           // 从平地走过去：被挡住
            Assert.InRange(sim.E[e].M.Pos.X, edge - 0.25f, edge + 0.05f);   // 挡在边上（一步 0.2 米）
            bool stood = false;
            for (int t = 0; t < 90 && !stood; t++) { lp.Run(1, 1f, sim.E[e].M.Y <= sim.Objects[0].Y + 0.001f ? InputCmd.Jump : (byte)0); stood = Math.Abs(sim.E[e].M.Y - top) < 1e-3f && sim.E[e].M.VelY == 0f; }
            Assert.True(stood, "never stood on the cover: " + sim.E[e].M.Pos.X + "," + sim.E[e].M.Y);
            lp.Run(15, 0f, 0);
            Assert.Equal(top, lp.Core.Predicted.Y, 2);
            for (int t = 0; t < 60; t++) lp.Run(1, -1f, 0);                                          // 走下来
            Assert.Equal(sim.E[e].M.Y, lp.Core.Predicted.Y, 2);
            Assert.Equal(corrections, lp.Core.M.Corrections);
        }

        // ------------------------------------------------------------------ 能量站当复活点、陷阱算攻击、隐形的守卫与平台（ARC-R109 至 R112）

        const float Pi = 3.14159274f;

        /// <summary>让玩家失败一次（掉出关卡），等他重新出现。</summary>
        void FailOnce(Simulation s, int p)
        {
            int fails = s.InnerFails[s.SlotOf[p]];
            Put(s, p, 2f, 1f);   // 地板左边缘之外：掉下去
            for (int t = 0; t < 30 * 20 && (s.InnerFails[s.SlotOf[p]] == fails || !s.E[p].Alive || s.E[p].M.Y < s.Terrain.Course.FailBelowY); t++) Step(s, p, 0f, 0f, false);
            Assert.Equal(fails + 1, s.InnerFails[s.SlotOf[p]]); Assert.True(s.E[p].Alive);
        }

        // ARC-R109（用户 2026-12-12 14:49）：“能量站在内部世界起到临时复活点的作用即可，但是移除时间限制，让玩家能够给自己准备一个缩短跑路时间的选择”
        // 放一座能量站：失败之后回到站那里，不回起点；碰它不给增益、不加肉鸽；过了外面的最长持续时间它还在；再放一座，旧的没了，复活点跟着挪
        [Fact]
        public void TheEnergyStationIsAPersonalRespawnPointInTheInnerWorld()
        {
            var bp = Flat(new MechPart[0]);
            bp.Name = "station";
            var solids = new List<BlueprintPart>(bp.Solids); solids.Add(Box(36f, 46f, 6f, 6.5f)); bp.Solids = solids.ToArray();   // 40 米处头顶上还有一层
            MatchRuleSet r; int p;
            var s = PlayLevel(bp, out r, out p);
            Assert.True(r.Growth.Station.RespawnPoint);
            Assert.False(MatchRuleSet.Create("pve-zone").Growth.Station.RespawnPoint);      // 外面不变
            s.Wear(p, Loadout.Parse("weapon:rifle:1-0-0;sec:station"));
            // 没有站：失败回起点
            Put(s, p, 30f, 2f); FailOnce(s, p);
            Assert.Equal(6f, s.E[p].M.Pos.X, 1);
            // 在 40 米处（头顶有一层）放一座
            Put(s, p, 40f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(SecondaryKind.Station, s.Objects[0].Kind);
            Assert.Equal(40f, s.Objects[0].Pos.X, 2); Assert.Equal(2f, s.Objects[0].Y, 3);
            // 碰它：没有增益，肉鸽等级不变
            Put(s, p, 40f, 2f); Idle(s, p, 1);
            Assert.Equal(0, s.BuffUntilTick[s.SlotOf[p]]); Assert.Equal(0, s.MainLevel(p, Rog.Range)); Assert.Equal(1, s.ObjectCount);
            // 过了外面的最长持续时间：还在
            Idle(s, p, r.Growth.Station.LifeMaxSec + 5);
            Assert.Equal(1, s.ObjectCount);
            // 失败：回到站那里，站在站的那一层（不是头顶上那一层）
            FailOnce(s, p);
            Assert.Equal(40f, s.E[p].M.Pos.X, 1); Assert.Equal(2f, s.E[p].M.Y, 2);
            // 充能好了再放一座（50 米处）：旧的没了，复活点挪过去
            Idle(s, p, r.Growth.Station.ChargeSec + 1);
            Put(s, p, 50f - r.Growth.Station.Ahead, 2f);
            Use(s, p, 0f);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(50f, s.Objects[0].Pos.X, 2);
            FailOnce(s, p);
            Assert.Equal(50f, s.E[p].M.Pos.X, 1);
            // 站被打掉了：回到检查点、起点那一套
            s.RemoveObject(0);
            FailOnce(s, p);
            Assert.Equal(6f, s.E[p].M.Pos.X, 1);
        }
    }
}
