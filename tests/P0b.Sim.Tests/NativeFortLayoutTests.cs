// 土著堡垒的样子（TPL-R71 第 1 条“甲”）：生成时入口前要留够空地——每个有土著堡垒的产区，每一栋有入口的土著建筑，
// 从玩家落地的地方按寻路走得到入口旁边（离入口 EntranceRadius 以内有一格走得到的地）。
// 原来土卫二 9 号有一座能源设施的入口朝着两座设施之间 2 米的缝，寻路格是 2 米，缝里一格都走不了，代打停在缝口进不去。
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class NativeFortLayoutTests
    {
        [Fact]
        public void EveryNativeEntranceCanBeWalkedToFromTheLanding()
        {
            int checkedZones = 0;
            foreach (var z in ColonyWorld.NativeZones())
            {
                string name = ColonyWorld.ClaimName(z);
                var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(z); p.Party = 1;
                var s = new Simulation(MatchRuleSet.Create(name, p));
                int a = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
                var t = s.Terrain; var field = new DistanceField(t.NavN);
                Vec2 land = new WorldView(s, 0).NearestWalkable(s.E[a].M.Pos);
                field.Build(t, (int)System.Math.Floor(land.X / t.NavCell), (int)System.Math.Floor(land.Z / t.NavCell));
                for (int b = 0; b < t.FortBuildings; b++)
                    if (s.EntranceOpen(b))   // 指挥室没有入口（只能打毁）
                        Assert.True(NearReached(field, t, s.FortEntrance[b], s.Rules.Infiltration.EntranceRadius), z + " building " + b + " (" + t.Fort.Units[b].Kind + "): nothing walkable within reach of its entrance at (" + s.FortEntrance[b].X + ", " + s.FortEntrance[b].Z + ")");
                checkedZones++;
            }
            Assert.True(checkedZones > 0);
        }

        /// <summary>离 e 不超过 r 的地方有一格（格子中心）是寻路走得到的。</summary>
        static bool NearReached(DistanceField field, Terrain t, Vec2 e, float r)
        {
            float c = t.NavCell;
            for (float dz = -r; dz <= r; dz += c * 0.5f)
                for (float dx = -r; dx <= r; dx += c * 0.5f)
                {
                    if (dx * dx + dz * dz > r * r) continue;
                    Vec2 q = new Vec2(e.X + dx, e.Z + dz), centre = new Vec2(((float)System.Math.Floor(q.X / c) + 0.5f) * c, ((float)System.Math.Floor(q.Z / c) + 0.5f) * c);
                    if ((centre - e).LenSq <= r * r && field.Reached(centre)) return true;
                }
            return false;
        }
    }
}
