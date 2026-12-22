// 运输船落点的两个测试场景（用户 2026-12-15 20:49：“那先把没做完的先做完，生成需要的场景来测试”，STN-R44）。测试用，不是玩法。
// 都是游历（zone-visit）换上一座固定的产区堡垒：平原、固定的种子；堡垒用落地的那段代码（ZoneFort.Place）一件一件落下去，和玩家落的一样。
//   港口成了废墟（RuinRules）：能源设施两座、指挥室、港口；港口那一栋开局就是废墟 → 船落在堡垒外面的空地上（STN-R40、R43）。
//   产区建满了（FullRules）：能源设施两座、指挥室，四个角上各一段墙，把堡垒的外包范围撑到整个产区（真的建满要几千块零件，这里只撑满范围）
//     → 外包范围外正东南西北都在地图外面 → 船落在离建筑最近的空地（用户 2026-12-22；原来是落在产区边上那片沼泽森林里）。
// 港口完好、船落在高台上的情况不用场景：产区里有港口就是。
using System;

namespace StarStaker.Sim
{
    public static class LandingScene
    {
        public const string RuinRules = "landing-test-port-ruin", FullRules = "landing-test-zone-full";
        public const Landform Ground = Landform.Plain;
        public const int Seed = 20261215;
        /// <summary>四角的墙离产区的边多远（要不小于 FortRules.ZoneEdgeMargin 加墙的半长）。</summary>
        const float Corner = 16f;

        static Blueprint ruin, full;
        static string N(float v) { return v.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }

        const string Base = "blueprint landing-base 1\npart energy -1 -8 2 0 3 2 3 0 0 0\npart energy -1 0 2 0 3 2 3 0 0 0\npart command -1 8 2 0 3 2 3 0 0 0\n";
        const string Wall = "blueprint landing-wall 1\npart wall -1 0 3 0 4 3 1 0 0 0\n";
        static string PortPiece { get { var h = ZoneFort.PortHalf; return "blueprint landing-port 1\npart port -1 0 " + N(h.Y) + " 0 " + N(h.X) + " " + N(h.Y) + " " + N(h.Z) + " 0 0 0\n"; } }

        /// <summary>场景里的那座产区堡垒（坐标是产区里的位置）。两端各算一遍，结果一样；算过一次就留着。</summary>
        public static Blueprint Fort(bool zoneFull)
        {
            if ((zoneFull ? full : ruin) == null)
            {
                var rules = ZoneState.Rules(Ground, Seed); var ground = ZoneFort.Ground(rules);
                Vec2 at = Terrain.LandformSpawn(rules.Landform, rules.ArenaSize, rules.TerrainSeed, rules.Land);
                Blueprint bp = Put(null, Base, at.X, at.Z, rules, ground);
                if (zoneFull)
                {
                    float a = rules.ArenaSize;
                    float x0, z0, x1, z1; ZoneFort.LandingPatch(rules, out x0, out z0, out x1, out z1);
                    foreach (float cx in new[] { Corner, a - Corner })
                        foreach (float cz in new[] { Corner, a - Corner })
                        {
                            if (cx > x0 - 8f && cx < x1 + 8f && cz > z0 - 8f && cz < z1 + 8f) continue;   // 这个角在沼泽森林里：不能建
                            bp = Put(bp, Wall, cx, cz, rules, ground);
                        }
                    full = bp;
                }
                else ruin = Put(bp, PortPiece, at.X, at.Z - 22f, rules, ground);
            }
            return zoneFull ? full : ruin;
        }

        static Blueprint Put(Blueprint current, string piece, float x, float z, MatchRuleSet rules, Terrain ground)
        {
            var r = ZoneFort.Place(current, Blueprint.Parse(piece), x, z, 0, false, rules, ground);
            if (!r.Valid) throw new InvalidOperationException("landing test scene: a piece does not fit at (" + x + ", " + z + "): " + string.Join("; ", r.Problems.ToArray()));
            return r.Result;
        }

        /// <summary>港口成了废墟的那一局：每栋开局的耐久（港口那一栋 0，别的 1）。</summary>
        public static string RuinHealth()
        {
            var units = Bake.Run(Fort(false), new Vec3(0f, 0f, 0f)).Units; var list = new string[units.Length];
            for (int k = 0; k < units.Length; k++) list[k] = units[k].Kind == FacilityKind.Port ? "0" : "1";
            return string.Join(",", list);
        }
    }
}
