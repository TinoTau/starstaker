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

        // 封闭阶段（WLD-105、106、108）：PvP 里换了主人的产区封闭一个狂潮周期（30 小时），这段时间不能再被打；守住了的不封闭、立即可以再打；
        // 放弃接管（变回无主）就不封闭了；过了 30 小时自己解开
        [Fact]
        public void AZoneThatChangedHandsIsClosedForOneSwarmCycleAndADefendedOneIsNot()
        {
            using (var zones = new EstateStore(TempFile("zones-pvp-closed.db"), new[] { "m0", "m1", "m2" }))
            {
                var now = new DateTime(2026, 12, 19, 8, 0, 0, DateTimeKind.Utc); zones.Clock = () => now;
                ZoneId g5 = ColonyWorld.Of("Ganymede", 5), g6 = ColonyWorld.Of("Ganymede", 6);
                string fort = Blueprints.Fort(MatchRuleSet.Create("pve-zone").Pve.Fort).ToText();
                zones.Claim(g5, "guest:a", fort, "", new ZoneKeeps { Robots = new string[0], Vehicles = new string[0], Shown = -1 });
                zones.Claim(g6, "guest:a", fort, "", new ZoneKeeps { Robots = new string[0], Vehicles = new string[0], Shown = -1 });
                Assert.False(zones.PvpClosed(g5));
                zones.SettlePvp(g5, fort, null, null);                       // 守住了：不封闭
                Assert.False(zones.PvpClosed(g5)); Assert.Equal(DateTime.MinValue, zones.ClosedUntil(g5));
                zones.SettlePvp(g5, fort, null, "guest:b", new[] { 0, 0, 0 });   // 换了主人：封闭 30 小时
                Assert.Equal(30f, ColonyWorld.PvpClosedHours);
                Assert.True(zones.PvpClosed(g5)); Assert.Equal(now.AddHours(30), zones.ClosedUntil(g5));
                Assert.False(zones.PvpClosed(g6));                           // 别的产区不受影响
                now = now.AddHours(29.9); Assert.True(zones.PvpClosed(g5));
                now = now.AddHours(0.2); Assert.False(zones.PvpClosed(g5));  // 过了一个周期：解开
                // 再换一次主人又封闭；新主人放弃接管（变回无主）：不封闭了
                zones.SettlePvp(g5, fort, null, "guest:a", new[] { 0, 0, 0 }); Assert.True(zones.PvpClosed(g5));
                Assert.True(zones.Abandon(g5, "guest:a")); Assert.False(zones.PvpClosed(g5));
            }
        }

        // STN-R70“另一种是用户自己重命名的”：地主给产区起的名字存在这一号上、别人看这一号也看得到；只改名字别的不动；换了主人名字不跟着走；重开库还在
        [Fact]
        public void AZoneKeepsTheNameItsOwnerGaveItUntilItChangesHands()
        {
            string file = TempFile("zones-name.db");
            ZoneId g5 = ColonyWorld.Of("Ganymede", 5);
            using (var zones = new EstateStore(file, new[] { "m0", "m1", "m2" }))
            {
                zones.Claim(g5, "guest:a");
                Assert.Equal("", EstateStore.State(zones.Get("guest:a", g5)).Name);
                zones.Change("guest:a", z => { z.Name = "老家 one"; return true; }, g5);
                var mine = EstateStore.State(zones.Get("guest:a", g5));
                Assert.Equal("老家 one", mine.Name);
                Assert.Equal("老家 one", ZoneState.Parse(mine.ToText()).Name);          // 发给客户端的那份文字里带着
                Assert.Equal("老家 one", EstateStore.State(zones.Seen("guest:b", g5)).Name);   // 别人来游历也看得到
                zones.Change("guest:a", z => { z.AutoRepair = true; return true; }, g5);       // 改别的：名字还在
                Assert.Equal("老家 one", zones.Get("guest:a", g5).Name);
            }
            using (var zones = new EstateStore(file, new[] { "m0", "m1", "m2" }))
            {
                Assert.Equal("老家 one", zones.Get("guest:a", g5).Name);
                zones.SettlePvp(g5, null, null, "guest:b");                                  // 换了主人
                Assert.Equal("guest:b", zones.ColonyOwner(g5));
                Assert.Equal("", zones.Get("guest:b", g5).Name);
            }
        }
    }
}
