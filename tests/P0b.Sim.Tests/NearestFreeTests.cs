// “最近的空地”只有一处（Simulation.NearestFree；r436 把涨水送回岸上的 Shore 并进来，用户 2026-12-18“那就合并吧，合并完做好测试”）：
// 涨水漫过的单位、留下来的机器人、落点被压住的机器人都用它。这里直接测它的几条规矩。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class NearestFreeTests
    {
        static Simulation Zone(Landform lf)
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = lf, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true });
            var s = new Simulation(r);
            s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            return s;
        }

        static bool InFacility(Simulation s, Vec2 p, float r)
        {
            foreach (var u in s.Terrain.Fort.Units)
                if (u.Class == PartClass.Facility && p.X > u.Min.X - r && p.X < u.Max.X + r && p.Z > u.Min.Z - r && p.Z < u.Max.Z + r) return true;
            return false;
        }

        // 站得下的地方：就是它自己
        [Fact]
        public void AFreeSpotIsItself()
        {
            var s = Zone(Landform.Plain); float r = s.Rules.SpawnClearRadius;
            var near = s.E[s.SlotEntity[0]].M.Pos;
            Vec2 free = near;
            for (int k = 0; k < 64 && (s.Terrain.CircleBlocked(Terrain.MainRoom, free.X, free.Z, r) || InFacility(s, free, r)); k++) free = near + new Vec2(k * 2f, 0f);
            Assert.Equal(free.X, s.NearestFree(free, r).X); Assert.Equal(free.Z, s.NearestFree(free, r).Z);
        }

        // 在功能设施的屋子里：挪到屋外最近的地方（屋子只有玩家本人进得去）
        [Fact]
        public void FromInsideAFacilityItIsTheNearestSpotOutside()
        {
            var s = Zone(Landform.Plain); float r = s.Rules.SpawnClearRadius;
            BuildingUnit room = null;
            foreach (var u in s.Terrain.Fort.Units) if (u.Class == PartClass.Facility) { room = u; break; }
            Assert.NotNull(room);
            var p = s.NearestFree(room.Centre, r);
            Assert.False(InFacility(s, p, r));
            Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, p.X, p.Z, r));
            float half = Math.Max(room.Max.X - room.Min.X, room.Max.Z - room.Min.Z) * 0.5f;
            Assert.True((p - room.Centre).Len <= half + r + 2f, "it went " + (p - room.Centre).Len + " m from the middle of a " + half * 2f + " m room");
        }

        // 深水里（涨水漫过）：送到最近的干地——不是深水、离起点不比旧的粗找法（每圈 4 米、16 个方向）找到的远
        [Fact]
        public void FromDeepWaterItIsTheNearestDryGround()
        {
            var s = Zone(Landform.Canyon); var t = s.Terrain; float r = 0.7f;
            float x = 300f, z = t.Curve(0, x);
            t.SetWaterLevel(t.FieldHeight(x, z) + s.Rules.DeepWaterDepth + 2f);   // 谷底那一点深水
            Assert.True(t.WaterDepth(x, z) > s.Rules.DeepWaterDepth);
            var from = new Vec2(x, z);
            var p = s.NearestFree(from, r);
            Assert.True(t.WaterDepth(p.X, p.Z) <= s.Rules.DeepWaterDepth, "still in deep water");
            Assert.False(t.CircleBlocked(Terrain.MainRoom, p.X, p.Z, r));
            float coarse = float.MaxValue;
            for (int ring = 1; ring <= 64 && coarse == float.MaxValue; ring++)
                for (int k = 0; k < 16; k++)
                {
                    float a = 6.2831853f * k / 16, cx = x + (float)Math.Cos(a) * ring * 4f, cz = z + (float)Math.Sin(a) * ring * 4f;
                    if (!t.CircleBlocked(Terrain.MainRoom, cx, cz, r)) { coarse = ring * 4f; break; }
                }
            Assert.True((p - from).Len <= coarse + 1f, "nearest dry ground " + (p - from).Len + " m away; the coarse search found some " + coarse + " m away");
        }

        // 已经摆下的（taken：x、z、半径）不叠上去
        [Fact]
        public void ItKeepsClearOfWhatIsAlreadyPlaced()
        {
            var s = Zone(Landform.Plain); float r = 1f;
            var near = s.E[s.SlotEntity[0]].M.Pos;
            var first = s.NearestFree(near, r);
            var taken = new List<Vec3> { new Vec3(first.X, first.Z, r) };
            var second = s.NearestFree(near, r, taken);
            Assert.True((second - first).Len >= 2f * r - 1e-3f);
        }
    }
}
