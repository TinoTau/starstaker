// 测试用的小工具：在空间站公共大厅的八角笼里开一局（STN-R27、R28：八角笼就在空间站里，战斗的测试都在这只笼子里跑）。
// 规则就是空间站的规则，只打开基线开关（进笼子不给满级肉鸽：不穿装备、肉鸽 0 级）；坐标用笼子自己的 0 到 48（At 换成站里的坐标）。
using StarStaker.Sim;

namespace StarStaker.Sim.Tests
{
    static class Cage
    {
        public const int Red = StationLayout.Red, Blue = StationLayout.Blue;

        /// <summary>空间站的规则，基线开关打开。template 不为空时笼子里只用这一张掩体模板（如 "open"）。</summary>
        public static MatchRuleSet Rules(string template = null)
        {
            var r = MatchRuleSet.Station();
            r.StationCageBare = true;
            if (template != null) r.TerrainTemplates = new[] { StationLayout.TemplateOf(template) };
            return r;
        }

        /// <summary>笼子自己坐标里的一点（0 到 48，和原来独立八角笼的坐标一样）在站里的位置。</summary>
        public static Vec2 At(float x, float z) { var m = StationLayout.CageMin; return new Vec2(m.X + x, m.Z + z); }
        public static float X(float x) { return StationLayout.CageMin.X + x; }
        public static float Z(float z) { return StationLayout.CageMin.Z + z; }

        /// <summary>在笼子自己坐标的一格上放或拿掉一块掩体。</summary>
        public static void Set(Simulation s, int x, int z, bool on) { var m = StationLayout.CageMin; s.Terrain.Set((int)m.X + x, (int)m.Z + z, on); }

        /// <summary>进站、直接进笼子的某一方（Red 或 Blue）：在那一方的出生点，和自己走进门一样入场。</summary>
        public static int Join(Simulation s, int side, int unit)
        {
            int e = s.JoinPlayer(StationLayout.Visitors, unit);
            Xunit.Assert.True(e >= 0 && s.EnterCage(e, side), "could not enter the cage");
            return e;
        }
    }
}
