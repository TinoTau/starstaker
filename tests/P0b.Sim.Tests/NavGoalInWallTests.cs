// 寻路场的终点落在墙里（V0.27.6 第一百二十二节；2026-12-19 在遗迹地貌的产区 PvP 上查出）：指挥机器人去的点贴着堡垒外墙、落在墙格里时，
// 原来整张场都是“到不了”，单位就直着走、顶在遗迹的残墙上不动。现在从终点周围最近的能走的格子起算。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class NavGoalInWallTests
    {
        static Simulation Ruins()
        {
            var rules = MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 1, Landform = Landform.Ruins, TerrainSeed = 2, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.Fort.WeaponsFire=false" } });
            return new Simulation(rules);
        }

        [Fact]
        public void AFieldWhoseGoalIsInsideAWallStillLeadsToTheWall()
        {
            var s = Ruins(); var t = s.Terrain;
            // 从堡垒西边往里找第一格走不了的（外墙）
            int cz = -1, cx = -1;   // 正中那一排可能是大门，偏开几米找
            foreach (float off in new[] { 12f, 8f, 16f, 4f, 0f })
            {
                cz = (int)((t.FortCentre.Z + off) / t.NavCell);
                for (int x = (int)((t.FortCentre.X - t.FortHalf - 6f) / t.NavCell); x < (int)(t.FortCentre.X / t.NavCell) && cx < 0; x++) if (!t.NavOpen(x, cz)) cx = x;
                if (cx >= 0) break;
            }
            Assert.True(cx >= 0, "found no wall cell on the fort's west side");
            var field = new DistanceField(t.NavN); field.Build(t, cx, cz);
            // 进攻方落点那么远的地方也走得到，方向不是零；隔着遗迹的残墙也有路
            Vec2 from = t.ShipLanding;
            Assert.True(field.Reached(from), "the landing cannot reach a goal that sits inside the outer wall");
            Assert.True(field.Direction(from).LenSq > 0f);
            // 终点四周都走不了、超出找的那几圈的（堡垒正中的屋里不一定），不要求；但终点本身能走的照旧
            var open = new DistanceField(t.NavN); int ox = (int)(from.X / t.NavCell), oz = (int)(from.Z / t.NavCell);
            Assert.True(t.NavOpen(ox, oz)); open.Build(t, ox, oz);
            Assert.True(open.Reached(new Vec2(t.FortCentre.X - t.FortHalf - 10f, t.FortCentre.Z)));
        }

        // 整件事：遗迹上进攻方的机器人奉命去贴着外墙的一点，隔着好几排残墙，40 秒里走到离堡垒 60 米以内（原来顶在第一排残墙上不动）
        [Fact]
        public void OnRuinsRobotsOrderedToAPointAtTheOuterWallWalkAroundTheRuinWalls()
        {
            var s = Ruins(); var t = s.Terrain; var p = s.Rules.Pve;
            int d = s.JoinPlayer(p.Defenders, MatchRuleSet.UnitRifle), a = s.JoinPlayer(p.Attackers, MatchRuleSet.UnitRifle); s.Step();
            Vec2 at = s.E[a].M.Pos; s.SubmitDeployPod(p.Attackers, at, at);
            for (int k = 0; k < (int)((s.Rules.Pods.DropDelaySec + 0.5f) * s.Rules.TickHz); k++) s.Step();
            var goal = new Vec2(t.FortCentre.X - t.FortHalf + 1f, t.FortCentre.Z + 12f);
            int robots = 0;
            for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == p.Attackers && s.E[e].Alive) { robots++; s.SubmitRobotOrder(p.Attackers, e, RobotOrderKind.Move, goal, goal, -1); }
            Assert.Equal(10, robots);
            float start = (at - t.FortCentre).Len;
            for (int k = 0; k < 75 * s.Rules.TickHz; k++) s.Step();
            int near = 0; float best = 1e9f;
            for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Robot && s.E[e].Faction == p.Attackers && s.E[e].Alive) { float dist = (s.E[e].M.Pos - t.FortCentre).Len; best = Math.Min(best, dist); if (dist < t.FortHalf + 40f) near++; }
            Assert.True(near >= 5, "after 75 s only " + near + " of the robots are near the fortress (nearest " + best + " m away; they started " + start + " m away)");
        }
    }
}
