// PveMatchTests.Giant.cs 的后一半（代码文件不超过 500 行）：卡肉、变大不卡墙、爆头、首领小队只有最后三只巨大化、代打队友。
using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public sealed partial class PveMatchTests
    {
        // ARC-R456、R458、R471、R489：模拟卡肉——玩家的近战打中巨大化的首领，这一下的攻击动作在半路停一小段（出手间隔、出手后的停顿不走），首领不停；
        // 重的一下停得久、护甲还在再乘 1.3；远程不卡；打没巨大化的首领、精英不卡；机器人不卡；正定着不再叠
        [Fact]
        public void AMeleeHitOnTheGrownChiefPausesTheAttackersSwingForAMomentAndNotTheChief()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword, Rifle);
            var r = s.Rules; int p = s.SlotEntity[0], gun = s.SlotEntity[1]; int hz = r.TickHz;
            var sword = r.Weapons[MatchRuleSet.WeaponSword];
            Put(s, p, s.E[boss].M.Pos.X + 30f, s.E[boss].M.Pos.Z); Put(s, gun, s.E[boss].M.Pos.X + 30f, s.E[boss].M.Pos.Z + 5f);
            Run(s, 0.3);
            // 轻的一下（40）、打在护甲还在的部位：max(0.06, 0.05 + 0.0012 × 40) × 1.3 秒
            s.Damage(p, 0, 0, boss, sword, 40f, 0, 0, MatchRuleSet.PartChest);
            int want = PlayerMotor.Ticks(Math.Max(0.06f, 0.05f + 0.0012f * 40f) * 1.3f, hz);
            Assert.Equal(want, s.E[p].M.PendStop);
            s.Damage(p, 0, 0, boss, sword, 400f, 0, 0, MatchRuleSet.PartChest);   // 已经约好要定：不叠
            Assert.Equal(want, s.E[p].M.PendStop);
            // 停的那几个 tick：攻击动作的计时不走（出手间隔、出手后的停顿）；之后计时接着走。人能不能走照这把武器出手后的停顿原来的规矩，卡肉没有另加限制
            s.E[p].M.AttackCd = 20; s.E[p].M.StallLeft = 9;
            int held = 0, cdWas = 20;
            for (int k = 0; k < want + 6; k++)
            {
                s.SubmitInput(p, InputCmd.From(new Vec2(1, 0), 0f, 0), seq++, 0, -1f); s.Step();
                if (s.E[p].M.AttackCd == cdWas) held++;
                cdWas = s.E[p].M.AttackCd;
            }
            Assert.Equal(want, held);
            Assert.Equal(20 - 6, s.E[p].M.AttackCd); Assert.Equal(9 - 6, s.E[p].M.StallLeft);
            Assert.Equal(0, s.E[p].M.StopLeft); Assert.Equal(0, s.E[p].M.PendStop);
            // 首领不停
            Assert.Equal(0, s.E[boss].M.StopLeft); Assert.Equal(0, s.E[boss].M.PendStop);
            // 重的一下（200）：到上限 0.18 秒，护甲还在 ×1.3
            s.Damage(p, 0, 0, boss, sword, 200f, 0, 0, MatchRuleSet.PartHead);
            Assert.Equal(PlayerMotor.Ticks(0.18f * 1.3f, hz), s.E[p].M.PendStop);
            for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step(); }   // 定完
            // 打在已经破坏的部位：不乘 1.3
            s.Parts[boss][MatchRuleSet.PartChest].Stage = PartState.Broken;
            s.Damage(p, 0, 0, boss, sword, 200f, 0, 0, MatchRuleSet.PartChest);
            Assert.Equal(PlayerMotor.Ticks(0.18f, hz), s.E[p].M.PendStop);
            // 远程不卡；机器人不卡
            s.Damage(gun, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponRifle], 200f, 0, 0, MatchRuleSet.PartHead);
            Assert.Equal(0, s.E[gun].M.PendStop);
            int robot = s.Pods[0].First;
            s.Damage(robot, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponClaw], 200f, 0, 0, -1);
            Assert.Equal(0, s.E[robot].M.PendStop);
            // 打精英不卡
            int elite = Native(s, r.Pve.NativeElite, s.E[boss].M.Pos.X + 40f, s.E[boss].M.Pos.Z, true);
            s.Damage(gun, 0, 0, elite, sword, 200f, 0, 0, -1);
            Assert.Equal(0, s.E[gun].M.PendStop);
        }

        // 没巨大化的首领没有方块体：近战打它不卡
        [Fact]
        public void HittingTheChiefBeforeItGrowsDoesNotFreezeTheAttacker()
        {
            Log log; int boss;
            var s = GrowFight(1, out log, out boss);
            int p = s.SlotEntity[0];
            s.Damage(p, 0, 0, boss, s.Rules.Weapons[MatchRuleSet.WeaponSword], 200f, 0, 0, -1);
            Assert.Equal(0, s.E[p].M.PendStop); Assert.Equal(0, s.E[p].M.StopLeft);
        }

        // 2026-12-15 Unity 里看到的：玩家站在堡垒的墙里面，墙外的首领盯着他站着不动、也不拆墙。隔着墙够不着的玩家不算目标，照旧去拆墙
        [Fact]
        public void TheChiefDoesNotStareAtAPlayerBehindTheFortressWall()
        {
            Log log;
            var s = Start(Quiet(Pve(Landform.Desert, 1)), out log);
            int p = s.SlotEntity[0], boss = s.BossEntity; var t = s.Terrain; var c = t.FortCentre;
            float wallOut = c.X + t.FortHalf, z = c.Z + t.FortHalf * 0.6f;
            Put(s, p, wallOut - s.Rules.Pve.Fort.WallThickness - 1.5f, z); s.E[p].M.SafeLeft = 0; s.E[p].Shield = 1e6f;
            Boss(s, wallOut + 12f, z, false);
            float wall0 = s.E[s.FortBuildingEntity(0)].Shield + s.E[s.FortBuildingEntity(1)].Shield + s.E[s.FortBuildingEntity(2)].Shield + s.E[s.FortBuildingEntity(3)].Shield;
            Run(s, 12);
            Assert.NotEqual(p, s.E[boss].Target);
            float wall1 = s.E[s.FortBuildingEntity(0)].Shield + s.E[s.FortBuildingEntity(1)].Shield + s.E[s.FortBuildingEntity(2)].Shield + s.E[s.FortBuildingEntity(3)].Shield;
            Assert.True(wall1 < wall0, "the chief stood outside the wall and did not attack it");
            Assert.Equal(1e6f, s.E[p].Shield);
        }

        // 贴着堡垒外墙读条的首领，变大的那一刻挪到放得下的地方，不卡在墙里
        [Fact]
        public void AChiefThatGrowsNextToAWallMovesToWhereItsBigBodyFits()
        {
            Log log; int boss;
            var s = GrowFight(1, out log, out boss);
            var r = s.Rules; int p = s.SlotEntity[0]; var t = s.Terrain; var c = t.FortCentre;
            float wallOut = c.X + t.FortHalf, z = c.Z + t.FortHalf * 0.6f;
            Put(s, boss, wallOut + r.Units[r.Pve.NativeBoss].Radius + 0.2f, z);   // 小身体贴着东墙外沿
            Put(s, p, wallOut + 60f, z);
            var big = r.Units[r.Pve.NativeBossGiant];
            Assert.True(t.BlocksBodyAt(Terrain.MainRoom, s.E[boss].M.Pos.X, s.E[boss].M.Pos.Z, big.Radius, s.E[boss].M.Y, r.HeightOf(big)));   // 大身体在这里放不下
            ToTheBrink(s, p, boss);
            Run(s, r.Pve.Boss.GrowCastSec + 0.2);
            Assert.Equal(r.Pve.NativeBossGiant, s.E[boss].Unit);
            Assert.False(t.BlocksBodyAt(Terrain.MainRoom, s.E[boss].M.Pos.X, s.E[boss].M.Pos.Z, big.Radius, s.E[boss].M.Y, r.HeightOf(big)), "the grown chief is stuck in the wall");
            Assert.True(s.E[boss].M.Pos.X > wallOut + big.Radius - 0.05f);
        }

        // ARC-R487：自己抬枪瞄、打在巨大化首领的头上算爆头（×1.5）；自动俯仰（俯视视角）不算
        [Fact]
        public void AManuallyAimedShotAtTheGrownChiefsHeadIsAHeadshot()
        {
            foreach (bool manual in new[] { true, false })
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Rifle);
                var r = s.Rules; int p = s.SlotEntity[0];
                s.E[boss].M.StaggerLeft = 0; r.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
                var b = s.E[boss].M.Pos;
                Put(s, p, b.X + 14f, b.Z);
                float pitch = (float)Math.Atan2(3.9f - r.SightHeight, 14f - 5f);
                for (int k = 0; k < 40; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, InputCmd.Light).WithVertical(0f, pitch, !manual), seq++, 0, -1f); s.Step(); }
                for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, 0), seq++, 0, -1f); s.Step(); }
                Assert.True(s.Parts[boss][MatchRuleSet.PartHead].BreakDamage > 0f || s.Parts[boss][MatchRuleSet.PartHead].Stage != PartState.Intact || !manual, "no shot reached the head");
                if (manual) Assert.True(s.E[p].Headshots > 0, "a manually aimed hit on the head was not a headshot");
                else Assert.Equal(0, s.E[p].Headshots);
            }
        }

        // ARC-R498：首领小队里只有最后 3 只有巨大化的能力——4 只时先被打到濒死的那一只直接死，剩下 3 只才读条
        [Fact]
        public void OnlyTheLastThreeChiefsOfASquadCanGrow()
        {
            var r = Quiet(Pve(Landform.Plain, 5));
            r.Pve.MatchSec = 60f; r.Pve.BossLastSec = 30f; r.Pve.BossEntryDist = 0f; r.Pve.BossSquad = 4;
            Assert.Equal(3, r.Pve.Boss.GrowMax);
            Log log;
            var s = Start(r, out log, Sword);
            int p = s.SlotEntity[0];
            Run(s, 31);
            var bosses = new System.Collections.Generic.List<int>();
            for (int k = 0; k < s.BossCount; k++) if (s.BossAt(k) >= 0 && s.E[s.BossAt(k)].Alive) bosses.Add(s.BossAt(k));
            Assert.Equal(4, bosses.Count);
            foreach (int b in bosses) { s.E[b].M.StaggerLeft = 1000000; }
            var sword = r.Weapons[MatchRuleSet.WeaponSword];
            // 第一只：还有 4 只活着，没有巨大化的能力，直接被打死
            for (int k = 0; k < 10 && s.E[bosses[0]].Alive; k++) { Assert.False(s.Growing(bosses[0])); s.Damage(p, 0, 0, bosses[0], sword, s.MaxShieldOf(bosses[0]), 0, 0, -1); }
            Assert.False(s.E[bosses[0]].Alive);
            // 剩下 3 只：都读条
            for (int i = 1; i < 4; i++) { ToTheBrink(s, p, bosses[i]); }
        }

        // ARC-R501：代打队友在首领读条时停手；巨大化的首领出招时走开（躲招）
        [Fact]
        public void StandInsSeeTheCastAndTheGrownChiefsMovesComing()
        {
            Log log; int boss;
            var s = GrowFight(1, out log, out boss);
            var r = s.Rules; int p = s.SlotEntity[0];
            var view = new WorldView(s, r.Pve.Defenders);
            Assert.False(view.Growing(boss));
            ToTheBrink(s, p, boss);
            Assert.True(view.Growing(boss));
            // 巨大化以后出一招：前摇、生效期间，这一招够得着的距离以内算“有招要来”；收招期间不算；够不着的距离不算
            Run(s, r.Pve.Boss.GrowCastSec + 0.2);
            var body = r.Units[s.E[boss].Unit].Body; var claw = body.Moves[BossBodies.MoveClawR];
            s.E[boss].M.StaggerLeft = 0; s.E[boss].Target = -1; r.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
            Vec2 b = s.E[boss].M.Pos;
            Assert.Equal(-1, view.NearestWindingHostile(Terrain.MainRoom, b + new Vec2(5f, 0f), 4f));
            s.E[boss].BossMove = (byte)(BossBodies.MoveClawR + 1); s.E[boss].BossMoveTick = s.Tick;
            Assert.Equal(boss, view.NearestWindingHostile(Terrain.MainRoom, b + new Vec2(5f, 0f), 4f));
            Assert.Equal(-1, view.NearestWindingHostile(Terrain.MainRoom, b + new Vec2(claw.MaxDist + 3f, 0f), 4f));
            s.E[boss].BossMoveTick = s.Tick - BossBody.TicksOf(claw.WindupSec + claw.ActiveSec, r.TickHz) - 1;   // 已经在收招
            Assert.Equal(-1, view.NearestWindingHostile(Terrain.MainRoom, b + new Vec2(5f, 0f), 4f));
        }
    
        // ARC-R499：延迟补偿也回溯首领的姿势与朝向——首领刚转了身，带着“我的画面还停在它没转身的那个 tick”的一枪打在它当时的头上；
        // 不带画面时间的按现在的朝向判，这一枪落在转过来的后半身上，头没有进度
        [Fact]
        public void LagCompensationRewindsTheGrownChiefsFacingAndPoseToo()
        {
            foreach (bool compensated in new[] { true, false })
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Rifle);
                var r = s.Rules; int p = s.SlotEntity[0];
                s.E[boss].M.StaggerLeft = 0; r.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
                var b = s.E[boss].M.Pos;
                Put(s, p, b.X + 14f, b.Z);
                Run(s, 0.5);
                int sawAt = s.Tick;                                // 这个 tick 结束时首领还朝东（头朝着枪手）
                s.E[boss].M.Facing = 3.14159265f;                  // 然后一下子转了身：尾巴朝着枪手
                float pitch = (float)Math.Atan2(3.9f - r.SightHeight, 14f - 5f);
                for (int k2 = 0; k2 < 8; k2++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, InputCmd.Light).WithVertical(0f, pitch, false), seq++, 0, compensated ? sawAt : -1f); s.Step(); }
                for (int k2 = 0; k2 < 20; k2++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, 0), seq++, 0, -1f); s.Step(); }
                float head = s.Parts[boss][MatchRuleSet.PartHead].BreakDamage;
                if (compensated) Assert.True(head > 0f, "the shot aimed at the head the shooter still saw did not count on the head");
                else Assert.Equal(0f, head);
            }
        }

        // ARC-R497、R502 至 R505、R513 至 R519：巨大化首领身上的方块挡人——走不进它的腿；够不着底的地方（肚子底下）走得过去；从上面落下来站在它背上；
        // 它走，站在背上的被带着走；它一下动得太快，人带不住、掉下来；小怪、机器人也按方块挡（不再按圆身体挤开）；方块不挡打它的攻击
        [Fact]
        public void TheGrownChiefsBlocksStopBodiesByTheirOwnHeightAndCarryWhoeverStandsOnThem()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Rifle);
            var r = s.Rules; int p = s.SlotEntity[0];
            s.E[boss].M.StaggerLeft = 0; r.Units[s.E[boss].Unit].Brain = UnitBrain.Inert;
            var b = s.E[boss].M.Pos; float ground = s.E[boss].M.Y, face = s.E[boss].M.Facing;
            Func<float, float, Vec2> at = (fwd, side) => { Vec2 c; float cy; HitGeometry.VolumeCentre(new PartVolume { Forward = fwd, Side = side }, s.E[boss].M.Pos, ground, s.E[boss].M.Facing, out c, out cy); return c; };
            Vec2 sideways = at(0f, 1f) - at(0f, 0f);   // 它的侧面朝哪
            Action<Vec2, int> walk = (dir, ticks) => { for (int k2 = 0; k2 < ticks; k2++) { s.SubmitInput(p, InputCmd.From(dir, 0f, 0), seq++, 0, -1f); s.Step(); } };
            // 1. 从外侧朝它的前腿走（前腿在身前 2 米、侧面 1.7 米，半径 0.55 至 0.7）：停在腿外面，走不进去
            var from1 = at(2f, 6.5f); Put(s, p, from1.X, from1.Z);
            walk(sideways * -1f, 90);
            float off = Vec2.Dot(s.E[p].M.Pos - at(2f, 1.7f), sideways);
            Assert.InRange(off, 0.3f, 1.2f);
            // 2. 从两条腿中间朝肚子底下走（胸的方块底在 1.9 米，人高 1.8 米）：按方块自己的高度算，走得过去（原来柱子立到地面，走不过去）
            var from2 = at(0f, 6f); Put(s, p, from2.X, from2.Z);
            walk(sideways * -1f, 120);
            Assert.True(Vec2.Dot(s.E[p].M.Pos - at(0f, 0f), sideways) < -3f, "the player could not walk under the belly");
            // 2b. 在肚子底下往上跳得再高也撞头（ARC-R520）：顶到胸的方块底为止，穿不进去、上不了背
            var under = at(1f, 0f); Put(s, p, under.X, under.Z);
            walk(new Vec2(0, 0), 5);
            s.E[p].M.VelY = 15f; float peak = 0f;
            for (int k2 = 0; k2 < 40; k2++) { walk(new Vec2(0, 0), 1); peak = Math.Max(peak, s.E[p].M.Y - ground); }
            Assert.InRange(peak, 0.05f, 0.15f);   // 胸底 1.9 米减身高 1.8 米
            // 3. 从它背上方落下来：站在背上（背高 4 米半上下），不掉到地上
            var back = at(1f, 0f); Put(s, p, back.X, back.Z, 7f);
            walk(new Vec2(0, 0), 60);
            Assert.InRange(s.E[p].M.Y - ground, 3.8f, 5.2f);
            // 站在背上打它：照常打得中（方块不挡攻击）
            float hp = s.E[boss].Shield;
            s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponRifle], 50f, 0, 0, MatchRuleSet.PartChest);
            Assert.True(s.E[boss].Shield < hp);
            // 4. 它走起来（每 tick 0.1 米，每秒 3 米）：站在背上的被带着走，还在背上（ARC-R514；原来不带着走、掉到地上）
            Vec2 was = s.E[p].M.Pos;
            for (int k2 = 0; k2 < 30; k2++) { Put(s, boss, s.E[boss].M.Pos.X + 0.1f, s.E[boss].M.Pos.Z); walk(new Vec2(0, 0), 1); }
            Assert.InRange(s.E[p].M.Pos.X - was.X, 2.7f, 3.1f);
            Assert.InRange(s.E[p].M.Y - ground, 3.8f, 5.2f);
            // 5. 它一下动得太快（比 GripSpeed 快）：人带不住，留在原地，掉到地上（ARC-R517）
            was = s.E[p].M.Pos;
            Put(s, boss, s.E[boss].M.Pos.X + 30f, s.E[boss].M.Pos.Z);
            walk(new Vec2(0, 0), 60);
            Assert.InRange(s.E[p].M.Y - ground, -0.2f, 0.3f);
            Assert.Equal(was.X, s.E[p].M.Pos.X, 1);
            // 6. 小怪也按方块挡（ARC-R513）：站在它的圆身体里面、方块外面的小怪不再被挤出去；朝腿里走的一步被挡，在它头顶上面的不挡，它自己不被自己挡
            r.Units[r.Pve.NativeGrunt].Brain = UnitBrain.Inert;
            var gp = at(0f, 2.9f);
            int g = Native(s, r.Pve.NativeGrunt, gp.X, gp.Z, true);
            for (int k2 = 0; k2 < 10; k2++) s.Step();
            Assert.True((s.E[g].M.Pos - gp).Len < 0.2f, "the grunt was pushed out by the chief's round body");
            float gh = r.HeightOf(r.Units[r.Pve.NativeGrunt]); ground = s.E[boss].M.Y;   // 它挪到了别处，脚下的地面高度可能不一样
            Assert.True(s.Field.BodyStopsUnit(Terrain.MainRoom, at(2f, 3f), at(2f, 1.7f), ground, gh, g));
            Assert.False(s.Field.BodyStopsUnit(Terrain.MainRoom, at(2f, 3f), at(2f, 1.7f), ground + 6f, gh, g));
            Assert.False(s.Field.BodyStopsUnit(Terrain.MainRoom, at(2f, 3f), at(2f, 1.7f), ground, gh, boss));
            Assert.False(s.Field.BodyStopsUnit(Terrain.MainRoom, at(0f, 3f), at(0f, 0f), ground, gh, g));   // 肚子底下：小怪也走得过去
        }

        // ARC-R508：在场的每一只首领各一条血条（小队里排第几、实体、血量）随对局状态发给客户端；死了的不发
        [Fact]
        public void EveryChiefOnTheFieldHasItsOwnHealthBar()
        {
            var r = Quiet(Pve(Landform.Plain, 5));
            r.Pve.MatchSec = 60f; r.Pve.BossLastSec = 30f; r.Pve.BossEntryDist = 0f; r.Pve.BossSquad = 3; r.Pve.Boss.GrowAt = 0f;
            Log log;
            var s = Start(r, out log, Sword);
            int p = s.SlotEntity[0];
            Run(s, 31);
            int b0 = s.BossAt(0), b1 = s.BossAt(1), b2 = s.BossAt(2);
            s.E[b1].Shield = s.MaxShieldOf(b1) * 0.5f;
            s.Damage(p, 0, 0, b0, r.Weapons[MatchRuleSet.WeaponSword], 1e7f, 0, 0, -1); for (int k2 = 0; k2 < 10 && s.E[b0].Alive; k2++) s.Damage(p, 0, 0, b0, r.Weapons[MatchRuleSet.WeaponSword], 1e7f, 0, 0, -1);
            Assert.False(s.E[b0].Alive);
            var buf = new byte[Proto.MaxMessage];
            var w = new W(buf);
            Proto.WriteSnapshot(ref w, s, p, 0, null);
            var rd = new R(buf, 0, w.N);
            Assert.Equal(Proto.SSnapshot, rd.U8());
            Proto.ReadSnapshotHeader(ref rd, false, false, r.HasFortress);
            for (int kind = 0; kind < Proto.KindCount; kind++) { int n = rd.U16(); for (int k2 = 0; k2 < n; k2++) { int id; Proto.ReadEntity(ref rd, r.ArenaSize, (EntityKind)kind, out id); } }
            int pn = rd.U16(); for (int k2 = 0; k2 < pn; k2++) Proto.ReadProjectile(ref rd, r.ArenaSize);
            Assert.Equal(0, rd.U16());
            var pve = new PveView();
            Assert.True(Proto.ReadPve(ref rd, r.ArenaSize, 0, ref pve));
            Assert.Equal(2, pve.Bars);
            Assert.Equal(1, pve.BarIndex[0]); Assert.Equal(b1, pve.BarId[0]); Assert.Equal(0.5f, pve.Bar01[0], 2);
            Assert.Equal(2, pve.BarIndex[1]); Assert.Equal(b2, pve.BarId[1]); Assert.Equal(1f, pve.Bar01[1], 2);
        }
}
}
