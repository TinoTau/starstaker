// 产区堡垒的粗略轮廓（ZoneOutline；STN-R48、TPL-R38、R42、R43）：16×16 格，每格记最高的零件有多高、港口另记；写成文字再读回来一样。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZoneOutlineTests
    {
        [Fact]
        public void AnOutlineMarksTheTallestPartPerCellAndThePortAndRoundTripsAsText()
        {
            Assert.True(ZoneOutline.Empty(ZoneOutline.Of(null)));
            Assert.True(ZoneOutline.Empty(ZoneOutline.Of(new Blueprint { Name = "zone" })));
            var fort = MatchRuleSet.Create("pve-zone").Pve.Fort;
            var bp = Blueprints.Fort(fort);
            var cells = ZoneOutline.Of(bp);
            Assert.Equal(ZoneOutline.Grid * ZoneOutline.Grid, cells.Length);
            Assert.False(ZoneOutline.Empty(cells));
            // 每个零件都落在某一格里，那一格不比它矮（港口那格另记）
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            float cell = ZoneState.Rules(Landform.Plain, 0).ArenaSize / ZoneOutline.Grid;
            bool anyPort = false;
            for (int s = 0; s < baked.Solids.Items.Length; s++)
            {
                var sd = baked.Solids.Items[s];
                int x = Math.Max(0, Math.Min(ZoneOutline.Grid - 1, (int)Math.Floor(sd.Min.X / cell))), z = Math.Max(0, Math.Min(ZoneOutline.Grid - 1, (int)Math.Floor(sd.Min.Z / cell)));
                byte c = cells[z * ZoneOutline.Grid + x];
                bool port = baked.Parts[s].Class == PartClass.Facility && baked.Parts[s].Kind == FacilityKind.Port;
                if (port) { anyPort = true; Assert.Equal(ZoneOutline.Port, c); }
                else if (c != ZoneOutline.Port) Assert.True(ZoneOutline.Height(c) >= sd.Max.Y - sd.Min.Y - 0.25f);
            }
            Assert.Equal(anyPort, Array.IndexOf(cells, ZoneOutline.Port) >= 0);
            Assert.Equal(cells, ZoneOutline.Parse(ZoneOutline.ToText(cells)));
            Assert.Throws<FormatException>(() => ZoneOutline.Parse("00"));
        }
    }
}
