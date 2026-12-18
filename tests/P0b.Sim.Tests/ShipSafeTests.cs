// 审查 12-17 第四节缺的两条：船边无敌（TPL-R22、R23：在船边入场、复活后 30 秒无敌，和安全区一样——走出去就没有了、无敌时不能出手）；
// 土著的建筑压着的地方不能放（TPL-R57 第 6 条：玩家的建筑不能和土著的连成一栋、也不能压着它）。
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class ShipSafeTests
    {
        static void Hold(Simulation s, int p, Vec2 move, byte buttons, int ticks, ref uint seq)
        {
            for (int t = 0; t < ticks; t++) { s.SubmitInput(p, InputCmd.From(move, 0f, buttons, 0f), seq++, 0, -1f); s.Step(); }
        }

        [Fact]
        public void BesideTheShipAPlayerIsSafeLosesItOnWalkingOutOrAttackingAndComesBackWithItAfterARespawn()
        {
            var s = FortBuildTests.Claim(out int p); uint seq = 1;
            var r = s.Rules; Vec2 ship = s.E[s.PveShipEntity].M.Pos;
            Assert.True(r.Pve.ShipSafeRadius > 0f);
            Assert.True(s.E[p].M.SafeLeft > 0, "joining beside the ship is safe");
            // 不按攻击键站着：无敌一直在
            int shots = s.ProjCount;
            Hold(s, p, new Vec2(0f, 0f), 0, r.TickHz / 2, ref seq);
            Assert.True(s.E[p].M.SafeLeft > 0); Assert.Equal(shots, s.ProjCount);
            // 挨打不掉血
            float shield = s.E[p].Shield;
            s.Damage(-1, -1, 0, p, r.Weapons[MatchRuleSet.WeaponEnvironment], 10f, 0, 0, -1);
            Assert.Equal(shield, s.E[p].Shield);
            // 走出安全区：无敌没了，出得了手
            Vec2 away = s.E[p].M.Pos - ship; away = away.LenSq > 1e-4f ? away.Normalized : new Vec2(1f, 0f);
            s.E[p].M.Pos = ship + away * (r.Pve.ShipSafeRadius + 2f); s.E[p].M.Y = s.Terrain.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z);
            Hold(s, p, new Vec2(0f, 0f), 0, 2, ref seq);
            Assert.Equal(0, s.E[p].M.SafeLeft);
            shots = s.ProjCount;
            Hold(s, p, new Vec2(0f, 0f), InputCmd.Light, r.TickHz / 2, ref seq);
            Assert.True(s.ProjCount > shots, "outside the safe ring the player shoots");
            // 打死、复活在船边：又有无敌
            s.Damage(-1, -1, 0, p, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Assert.False(s.E[p].Alive);
            for (int t = 0; t < r.TickHz * 60 && !s.E[p].Alive; t++) s.Step();
            Assert.True(s.E[p].Alive, "the player comes back");
            Assert.True(s.E[p].M.SafeLeft > 0, "coming back beside the ship is safe again");
            Assert.True((s.E[p].M.Pos - ship).Len <= r.Pve.ShipSafeRadius + 1f);
            // 在圈里按攻击：无敌当场解除，这一下照常打出去（TPL-R83；原来是“无敌时不能出手”，要先走出圈）；之后挨打掉血
            shots = s.ProjCount;
            Hold(s, p, new Vec2(0f, 0f), InputCmd.Light, r.TickHz / 2, ref seq);
            Assert.Equal(0, s.E[p].M.SafeLeft); Assert.True(s.ProjCount > shots, "attacking inside the ring ends the protection and the shot goes out");
            Assert.True((s.E[p].M.Pos - ship).Len <= r.Pve.ShipSafeRadius + 1f);   // 人还在圈里
            shield = s.E[p].Shield;
            s.Damage(-1, -1, 0, p, r.Weapons[MatchRuleSet.WeaponEnvironment], 10f, 0, 0, -1);
            Assert.True(s.E[p].Shield < shield);
        }

        // 玩家的建筑不能压着土著的建筑放（也就占不了土著的位置）
        [Fact]
        public void APlayerBuildingCannotBePlacedOnANativeBuilding()
        {
            var s = NativeClaimTests.Claim(out int a); var t = s.Terrain;
            int native = -1;
            for (int b = 0; b < t.FortBuildings && native < 0; b++) if (t.FortBuildingIsNative(b)) native = b;
            Assert.True(native >= 0);
            var u = t.Fort.Units[native];
            var wall = FortBuildTests.Piece(s, true);
            float x = (u.Min.X + u.Max.X) * 0.5f - wall.Parts[0].Pos.X, z = (u.Min.Z + u.Max.Z) * 0.5f - wall.Parts[0].Pos.Z;
            s.E[a].M.Pos = new Vec2(x, z - 8f);   // 站在 20 米以内（离得远会先报太远）
            string why = s.PlaceBuilding(a, wall, x, z, 0, out int[] pay);
            Assert.NotNull(why);
            Assert.Contains("overlaps a building that is already there", why);
            Assert.Equal(CountNative(t), s.Terrain.FortBuildings);   // 一栋都没多出来
        }

        static int CountNative(Terrain t) { int n = 0; for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsNative(b)) n++; return n; }

        // 测试开关“玩家不受伤害”（用户 2026-12-18“有必要的话让玩家无敌来打完”）：客户端那一条测试情况的数值原样拿来；
        // 走出船边的安全区，挨什么都不掉血、还出得了手；别的单位照常挨打。没开开关时同一下会掉血。
        [Fact]
        public void TheUnhurtTestSwitchKeepsThePlayerWholeWhileTheyStillAttack()
        {
            foreach (bool on in new[] { false, true })
            {
                var tuning = on ? new[] { "PlayersUnhurtForTest=true", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Pve.NativeFortHealth=3000", "Infiltration.InstantForTest=true" } : new string[0];
                var s = NativeGarrisonTests.Claim(out int p, tuning); uint seq = 1; var r = s.Rules;
                Assert.Equal(on, r.PlayersUnhurtForTest);
                Vec2 ship = s.E[s.PveShipEntity].M.Pos;
                Vec2 away = s.E[p].M.Pos - ship; away = away.LenSq > 1e-4f ? away.Normalized : new Vec2(1f, 0f);
                s.E[p].M.Pos = ship + away * (r.Pve.ShipSafeRadius + 2f); s.E[p].M.Y = s.Terrain.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z);
                Hold(s, p, new Vec2(0f, 0f), 0, 2, ref seq);
                Assert.Equal(0, s.E[p].M.SafeLeft);
                float shield = s.E[p].Shield;
                s.Damage(-1, -1, p, r.Weapons[MatchRuleSet.WeaponEnvironment], 50f, 0, 0);
                if (on) Assert.Equal(shield, s.E[p].Shield); else Assert.True(s.E[p].Shield < shield);
                int shots = s.ProjCount;
                Hold(s, p, new Vec2(0f, 0f), InputCmd.Light, r.TickHz / 2, ref seq);
                Assert.True(s.ProjCount > shots, "the player still shoots");
                float ship0 = s.E[s.PveShipEntity].Shield;
                s.Damage(-1, -1, s.PveShipEntity, r.Weapons[MatchRuleSet.WeaponEnvironment], 50f, 0, 0);
                Assert.True(s.E[s.PveShipEntity].Shield < ship0, "everything else still takes damage");
            }
        }
    }
}
