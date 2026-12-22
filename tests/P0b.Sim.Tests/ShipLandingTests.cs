// 运输船默认落在堡垒外的空地上（NPC-29）：正东南西北都放不下、或者离建筑很远时（水、迷宫墙、分散的据点），落在离建筑最近的空地，
// 不再直接去产区边上的沼泽森林（STN-R120.4；用户 2026-12-22 08:53“堡垒整体就是主基地”，选“离建筑最近的空地”）。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ShipLandingTests
    {
        [Fact]
        public void WhenNoStraightSideFitsTheShipLandsOnTheNearestOpenGroundAroundTheFort()
        {
            // 群岛第 1 张图，堡垒摆在出生点西南：正东南西北四处要么在水里、要么压着东西（找出来的一处，测试里固定下来）
            var R = ZoneState.Rules(Landform.Archipelago, 1);
            Vec2 sp = Terrain.LandformSpawn(R.Landform, R.ArenaSize, R.TerrainSeed, R.Land);
            var placed = ZoneFort.Place(new Blueprint { Name = "none", Parts = new BlueprintPart[0] }, ZonePowerTests.Zone().Layout, (float)Math.Round(sp.X) - 40f, (float)Math.Round(sp.Z) + 30f - 120f, 0, true, R, ZoneFort.Ground(R));
            Assert.True(placed.Result != null && placed.Valid, string.Join("; ", placed.Problems));
            var p = new MatchParams { Seed = 1, Landform = Landform.Archipelago, TerrainSeed = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(placed.Result, R) } };
            var t = new Simulation(MatchRuleSet.Create("zone-visit", p)).Terrain;
            float straight = t.FortHalf + ZoneFort.LandingGap + ZoneFort.ShipHalfLong + 16f;   // 正东南西北那几处最远到这里
            float d = (t.ShipLanding - t.FortCentre).Len;
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            Assert.True(d > straight, "this layout should need the search for the open ground nearest the buildings, landed " + d + " m away");
            Assert.True(d < straight + 8f * 8f, "landed " + d + " m from the fort");
        }

        // 几处带指挥室的据点分散在产区里（用户自己的木卫三 1 号产区，遗迹地貌，照存档原样）：整座的外包范围几乎撑满整张图，
        // 船不落在地图边上（Unity 第二十二次查看：落在 (714, 376)，离最近的建筑约 330 米），落在离建筑最近的空地
        // （这块产区上是在 361 到 407 那一块旁边）
        [Fact]
        public void WithOutpostsTheShipLandsOnTheOpenGroundNearestTheBuildings()
        {
            var R = ZoneState.Rules(Landform.Ruins, 211454239);
            var p = new MatchParams { Seed = 1, Landform = Landform.Ruins, TerrainSeed = 211454239, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(Blueprint.Parse(OutpostZone), R) } };
            var t = new Simulation(MatchRuleSet.Create("zone-visit", p)).Terrain;
            var main = new Vec2(373f, 395f);   // 361 到 407 那一块里的指挥室
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            Assert.True((t.ShipLanding - main).Len < 90f, "landed at " + t.ShipLanding.X + ", " + t.ShipLanding.Z + ": " + (t.ShipLanding - main).Len + " m from the base at 361 to 407");
        }

        const string OutpostZone =
            "blueprint zone 1\n" +
            "part wall -1 370.5 3.1194537 361 10.5 3 1 0 0 0\n" +
            "part wall -1 361 3.1194537 371.5 1 3 9.5 0 0 0\n" +
            "part wall -1 397.5 3.1182106 361 10.5 3 1 0 0 0\n" +
            "part wall -1 407 3.1182106 371.5 1 3 9.5 0 0 0\n" +
            "part wall -1 370.5 3.0727868 407 10.5 3 1 0 0 0\n" +
            "part wall -1 361 3.0727868 396.5 1 3 9.5 0 0 0\n" +
            "part wall -1 397.5 3.0515459 407 10.5 3 1 0 0 0\n" +
            "part wall -1 407 3.0515459 396.5 1 3 9.5 0 0 0\n" +
            "part cannon -1 361 6.3694534 361 0.5 0.25 0.2 0 0 0\n" +
            "part laser -1 362.3 6.3194532 361 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 363.6 6.3194532 361 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 364.9 6.3194532 361 0.3 0.2 0.2 0 0 0\n" +
            "part cannon -1 407 6.3682103 361 0.5 0.25 0.2 0 0 0\n" +
            "part laser -1 405.7 6.31821 361 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 404.4 6.31821 361 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 403.1 6.31821 361 0.3 0.2 0.2 0 0 0\n" +
            "part cannon -1 361 6.322787 407 0.5 0.25 0.2 0 0 0\n" +
            "part laser -1 362.3 6.2727866 407 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 363.6 6.2727866 407 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 364.9 6.2727866 407 0.3 0.2 0.2 0 0 0\n" +
            "part cannon -1 407 6.301546 407 0.5 0.25 0.2 0 0 0\n" +
            "part laser -1 405.7 6.251546 407 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 404.4 6.251546 407 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 403.1 6.251546 407 0.3 0.2 0.2 0 0 0\n" +
            "part energy -1 373 2.1473434 373 3 2 3 0 0 0\n" +
            "part workshop -1 395 2.0515459 395 3 2 3 0 0 0\n" +
            "part command -1 373 2.081971 395 3 2 3 0 0 0\n" +
            "part vehicle-workshop -1 395 2.139007 373 3 2 3 0 0 0\n" +
            "part wall -1 227 3.2056458 158 3 3 1 0 0 0\n" +
            "part wall -1 237 3.1797934 158 3 3 1 0 0 0\n" +
            "part cannon -1 237 6.4297934 158 0.5 0.25 0.2 0 0 0\n" +
            "part wall -1 247 3.1751065 158 3 3 1 0 0 0\n" +
            "part laser -1 246 6.3751063 158 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 248 6.3751063 158 0.3 0.2 0.2 0 0 0\n" +
            "part wall -1 233 3.148578 182 6 3 1 0 0 0\n" +
            "part energy -1 231 2.2162123 170 3 2 3 0 0 0\n" +
            "part command -1 247 2.1852417 170 3 2 3 0 0 0\n" +
            "part wall -1 520 3.1297023 617 3 3 1 0 0 0\n" +
            "part wall -1 530 3.0929563 617 3 3 1 0 0 0\n" +
            "part cannon -1 530 6.3429565 617 0.5 0.25 0.2 0 0 0\n" +
            "part wall -1 540 3.0855613 617 3 3 1 0 0 0\n" +
            "part laser -1 539 6.285561 617 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 541 6.285561 617 0.3 0.2 0.2 0 0 0\n" +
            "part wall -1 526 3.0873103 641 6 3 1 0 0 0\n" +
            "part energy -1 524 2.080967 629 3 2 3 0 0 0\n" +
            "part wall -1 607 3.1641953 98 3 3 1 0 0 0\n" +
            "part wall -1 617 3.114918 98 3 3 1 0 0 0\n" +
            "part cannon -1 617 6.3649178 98 0.5 0.25 0.2 0 0 0\n" +
            "part wall -1 627 3.0922985 98 3 3 1 0 0 0\n" +
            "part laser -1 626 6.2922983 98 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 628 6.2922983 98 0.3 0.2 0.2 0 0 0\n" +
            "part wall -1 613 3.1556692 122 6 3 1 0 0 0\n" +
            "part energy -1 611 2.1588364 110 3 2 3 0 0 0\n" +
            "part command -1 627 2.1316762 110 3 2 3 0 0 0\n" +
            "part wall -1 531 3.097284 612 3 3 1 0 0 0\n" +
            "part wall -1 541 3.0915658 612 3 3 1 0 0 0\n" +
            "part cannon -1 541 6.3415656 612 0.5 0.25 0.2 0 0 0\n" +
            "part wall -1 551 3.115589 612 3 3 1 0 0 0\n" +
            "part laser -1 550 6.315589 612 0.3 0.2 0.2 0 0 0\n" +
            "part laser -1 552 6.315589 612 0.3 0.2 0.2 0 0 0\n" +
            "part wall -1 537 3.0737638 636 6 3 1 0 0 0\n" +
            "part energy -1 535 2.0649555 624 3 2 3 0 0 0\n" +
            "part command -1 551 2.101382 624 3 2 3 0 0 0\n" +
            "inner 0 panel side-test\n" +
            "inner 2 door side-test\n" +
            "inner 4 blast side-test\n" +
            "inner 6 panel side-test\n" +
            "inner 24 door box-test\n" +
            "inner 25 blast box-test\n" +
            "inner 27 door box-test\n";
    }
}
