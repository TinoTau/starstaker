// 进攻占领有土著堡垒的无主产区第二步：胜负（TPL-R04、R55）。
// 赢：土著的外墙每一段被毁或被渗透、土著的设施每一座被渗透或被毁（指挥室只能打毁）；输：运输船被打掉；不限时。
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class NativeClaimWinTests
    {
        static void Destroy(Simulation s, int b)
        {
            s.Damage(-1, -1, 0, s.FortBuildingEntity(b), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
        }

        static bool IsCommand(Simulation s, int b) { return s.Terrain.Fort.Units[b].IsCommand; }

        // 土著的建筑一栋一栋打毁：最后一栋倒下之前对局照常，倒下那一步就赢了；玩家自己没建东西也算（输赢不看玩家的建筑）
        [Fact]
        public void DestroyingEveryNativeBuildingTakesTheZone()
        {
            var s = NativeClaimTests.Claim(out int a);
            Assert.True(s.MatchRunning);
            int n = s.Terrain.FortBuildings; Assert.True(n > 1);
            for (int b = 0; b < n - 1; b++) Destroy(s, b);
            s.Step();
            Assert.True(s.MatchRunning); Assert.False(s.NativeFortTaken());
            Destroy(s, n - 1); s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase); Assert.Equal(s.Rules.Pve.Defenders, s.Winner);
        }

        // 渗透和打毁可以混着；指挥室渗透了不算（只能打毁），打毁了才赢
        [Fact]
        public void InfiltratedAndDestroyedMixButTheCommandRoomMustBeDestroyed()
        {
            var s = NativeClaimTests.Claim(out int a);
            int n = s.Terrain.FortBuildings, command = -1;
            for (int b = 0; b < n; b++) if (IsCommand(s, b)) command = b;
            Assert.True(command >= 0);   // 占位的土著堡垒有指挥室
            for (int b = 0; b < n; b++) { if (b % 2 == 0) s.InfiltrateFortBuilding(b); else if (b != command) Destroy(s, b); }
            if (command % 2 == 1) s.InfiltrateFortBuilding(command);   // 指挥室也渗透一下：不算
            s.Step();
            Assert.True(s.MatchRunning); Assert.False(s.NativeFortTaken());
            Destroy(s, command); s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase);
        }

        // 不限时：过了一局的时长对局照常；输只看运输船
        [Fact]
        public void ThereIsNoTimeLimitAndOnlyLosingTheShipLoses()
        {
            var s = NativeClaimTests.Claim(out int a);
            Assert.False(s.Rules.Pve.Timed);
            s.Rules.Pve.MatchSec = 2f;   // 一局的时长缩到 2 秒，看过了点也不 TimeUp
            for (int k = 0; k < 3 * s.Rules.TickHz; k++) s.Step();
            Assert.True(s.MatchRunning);
            s.Damage(-1, -1, 0, s.PveShipEntity, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase);
        }

        // 第七步：代打没有敌人可打时去拿下土著堡垒——先给入口开着的里最近的一栋；拿下的跳过；入口都没了才给指挥室（只能打毁，没有入口）
        [Fact]
        public void BotsAreSentToTheNearestBuildingStillToTake()
        {
            var s = NativeGarrisonTests.Claim(out int a, "Infiltration.InstantForTest=true");
            var view = new WorldView(s, s.Rules.Pve.Defenders);
            int n = s.Terrain.FortBuildings, command = -1;
            for (int b = 0; b < n; b++) if (IsCommand(s, b)) command = b;
            Assert.True(view.NativeObjective(s.E[a].M.Pos, out bool door, out Vec2 stand, out int building));
            Assert.True(door);
            int first = -1;
            for (int b = 0; b < n; b++) if (s.EntranceOpen(b) && s.FortEntrance[b].X == stand.X && s.FortEntrance[b].Z == stand.Z) first = b;
            Assert.True(first >= 0);
            s.InfiltrateFortBuilding(first);
            Assert.True(view.NativeObjective(s.E[a].M.Pos, out door, out Vec2 next, out building));
            Assert.False(next.X == stand.X && next.Z == stand.Z);   // 拿下的那一栋跳过
            for (int b = 0; b < n; b++) if (b != command && b != first) Destroy(s, b);
            Assert.True(view.NativeObjective(s.E[a].M.Pos, out door, out stand, out building));
            Assert.False(door);
            Assert.Equal(command, building);
            Destroy(s, command);
            Assert.False(view.NativeObjective(s.E[a].M.Pos, out door, out stand, out building));
            Assert.False(new WorldView(FortBuildTests.Claim(out int b2), 0).NativeObjective(new Vec2(0f, 0f), out door, out stand, out building));   // 空地的占领局：没有
        }

        // TPL-R71“都能打”（取代 TPL-R67 只打指挥室）：近战（剑）、激光贴着土著的指挥室、外墙出手，都掉血
        [Theory]
        [InlineData(MatchRuleSet.UnitSword)]
        [InlineData(MatchRuleSet.UnitLaser)]
        public void MeleeAndLaserHurtAnyEnemyBuilding(int unit)
        {
            var slot = ColonyWorld.FirstNative();
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            int a = s.JoinPlayer(-1, unit); s.Step();
            int command = -1, wall = -1, facility = -1;
            for (int b = 0; b < s.Terrain.FortBuildings; b++)
            {
                if (IsCommand(s, b)) command = b;
                else if (wall < 0 && s.Terrain.Fort.Units[b].Class == PartClass.Wall) wall = b;
                else if (facility < 0 && s.Terrain.Fort.Units[b].Class == PartClass.Facility) facility = b;
            }
            Assert.True(command >= 0 && wall >= 0 && facility >= 0);
            for (int j = 0; j < s.E.Length; j++) if (s.E[j].Kind == EntityKind.Monster) s.E[j].Alive = false;   // 驻军清走：激光照到人就停在人身上（首领守着指挥室）
            Assert.True(Hit(s, a, command) > 0f);
            Assert.True(Hit(s, a, wall) > 0f);
            Assert.True(Hit(s, a, facility) > 0f);
        }

        /// <summary>贴着第 b 栋西边 1 米站、朝东出手 1 秒：那一栋掉了多少血（建筑挨得近，站远了会先打到隔壁那栋）。</summary>
        static float Hit(Simulation s, int a, int b)
        {
            var u = s.Terrain.Fort.Units[b]; int e = s.FortBuildingEntity(b);
            s.E[a].M.Pos = new Vec2(u.Min.X - 1f, (u.Min.Z + u.Max.Z) * 0.5f); s.E[a].M.SafeLeft = 0; s.E[a].Shield = 1e6f;
            float before = s.E[e].Shield; uint seq = 1000;
            for (int k = 0; k < s.Rules.TickHz; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light, 0f), seq++, 0, -1f); s.Step(); }
            return before - s.E[e].Shield;
        }

        // TPL-R68：占土著堡垒那一局派兵和空地的占领局同一个节奏（r431 的低节奏撤掉了）；人少照人数比例打折，两边一样
        [Fact]
        public void TheNativeClaimSendsTroopsAtTheOpenGroundRhythm()
        {
            var native = NativeClaimTests.Claim(out int a).Rules.Pve;
            var open = FortBuildTests.Claim(out int b).Rules.Pve;
            Assert.Equal(open.SpawnBasePerSec, native.SpawnBasePerSec);
            Assert.Equal(open.SpawnRampPerMin, native.SpawnRampPerMin);
            Assert.Equal(open.EliteEverySec, native.EliteEverySec);
            Assert.Equal(open.MonsterCap, native.MonsterCap);
        }

        // 空地的占领局照旧限时；别的对局没有“拿下土著堡垒”这件事
        [Fact]
        public void AClaimOfOpenGroundIsStillTimed()
        {
            var s = FortBuildTests.Claim(out int a);
            Assert.True(s.Rules.Pve.Timed); Assert.False(s.NativeFortTaken());
        }
    }
}
