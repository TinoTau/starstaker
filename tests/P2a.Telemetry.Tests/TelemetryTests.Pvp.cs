// TelemetryTests 的产区 PvP 部分（V0.27.6 第一百零九节）：结算——损伤存回产区、进攻方接管换主人、放弃接管变成无主。
using System;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        // 产区 PvP 的结算（V0.27.6 第一百零九节）：损伤存回产区；进攻方接管——换主人，立着的那一座、损伤、留下的机器人和载具都跟着产区；
        // 接管时留在产区上的机器人和载具拆掉、素材还给原主人（TPL-R96）；放弃接管——这一号变回无主，上面的东西都没有了；不是主人放弃不了；仓库跟人走，不动
        [Fact]
        public void AZonePvpSettlementSavesTheDamageHandsTheZoneOverAndAnAbandonedZoneHasNoOwner()
        {
            using (var zones = new EstateStore(TempFile("zones-pvp.db"), new[] { "m0", "m1", "m2" }))
            {
                ZoneId g5 = ColonyWorld.Of("Ganymede", 5), g9 = ColonyWorld.Of("Ganymede", 9);
                string fort = Blueprints.Fort(MatchRuleSet.Create("pve-zone").Pve.Fort).ToText();
                var kept = new ZoneKeeps { Robots = new[] { "robot-melee" }, Vehicles = new string[0], Shown = -1 };
                zones.Claim(g5, "guest:a", fort, "", kept); zones.Claim(g9, "guest:b");
                zones.AddMaterials("guest:a", new[] { 7, 0, 0 });
                int buildings = Bake.Run(Blueprint.Parse(fort), new Vec3(0f, 0f, 0f)).Units.Length;
                var hp = new float[buildings]; for (int k = 0; k < hp.Length; k++) hp[k] = 1f; hp[0] = 0f; hp[1] = 0.5f;
                // 守方赢：主人不变，损伤存下来
                Assert.Equal("guest:a", zones.SettlePvp(g5, fort, hp, null));
                Assert.Equal("guest:a", zones.ColonyOwner(g5));
                string damaged = zones.Zone(g5).Health;
                Assert.NotEqual("", damaged);
                // 开局时立着的不是现在存着的这一座（中途被换过）：损伤不存
                Assert.Equal("guest:a", zones.SettlePvp(g5, "blueprint other 1\n", new[] { 0f }, null));
                Assert.Equal(damaged, zones.Zone(g5).Health);
                // 进攻方赢并接管：换主人；那一座、损伤、留下的机器人都还在；新主人的产区里它排在后面
                // 守方赢的那两次没动留在产区上的机器人
                Assert.Equal(new[] { "robot-melee" }, zones.Kept(g5).Robots);
                // 接管：留在产区上的机器人和载具拆掉，素材还进原主人的仓库（TPL-R96）
                Assert.Equal("guest:a", zones.SettlePvp(g5, fort, hp, "guest:b", new[] { 2, 1, 0 }));
                Assert.Equal("guest:b", zones.ColonyOwner(g5));
                Assert.Equal(fort, zones.Zone(g5).Layout); Assert.Equal(damaged, zones.Zone(g5).Health);
                Assert.Empty(zones.Kept(g5).Robots);
                Assert.Equal(new[] { 9, 1, 0 }, zones.Get("guest:a").Materials);
                Assert.Equal(new[] { 0, 0, 0 }, zones.Get("guest:b").Materials);
                var mine = zones.ZonesOf("guest:b");
                Assert.Equal(2, mine.Count); Assert.Equal(9, mine[0].Number); Assert.Equal(5, mine[1].Number);
                Assert.Empty(zones.ZonesOf("guest:a"));
                // 没有主人的产区：什么都不做
                Assert.Null(zones.SettlePvp(ColonyWorld.Of("Ganymede", 30), fort, hp, "guest:b"));
                Assert.Null(zones.ColonyOwner(ColonyWorld.Of("Ganymede", 30)));
                // 放弃：不是主人不行；主人放弃以后没有主人，留下的东西也没有了，可以再被占
                Assert.False(zones.Abandon(g5, "guest:a"));
                Assert.Equal("guest:b", zones.ColonyOwner(g5));
                Assert.True(zones.Abandon(g5, "guest:b"));
                Assert.Null(zones.ColonyOwner(g5)); Assert.Null(zones.Zone(g5));
                Assert.Equal("guest:b", zones.ColonyOwner(g9));
                zones.Claim(g5, "guest:a");
                Assert.Equal("guest:a", zones.ColonyOwner(g5));
            }
        }
    }
}
