// 蓝图库（TPL-R60：“一模一样的也是两份蓝图，根本不需要去重”）。
using System;
using StarStaker.Sim;
using StarStaker.Telemetry;
using Xunit;

namespace P2a.Telemetry.Tests
{
    public class TelemetryTests3
    {
        static string TempFile(string name) { string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "starstaker-tests-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(dir); return System.IO.Path.Combine(dir, name); }

        // 两个人各存一份一模一样的：各是各的一份，各自的列表里都有、都拿得到；编号每次都是新的
        [Fact]
        public void TwoIdenticalBlueprintsSavedByTwoPeopleAreTwoBlueprints()
        {
            using (var forts = new BlueprintStore(TempFile("forts-copies.db"), "fortress"))
            {
                string a = forts.NewId(), b = forts.NewId();
                Assert.NotEqual(a, b); Assert.Equal(16, a.Length);
                bool added;
                Assert.Null(forts.Add(a, "same", "guest:a", "same fort", DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Null(forts.Add(b, "same", "guest:b", "same fort", DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Single(forts.ListOf("guest:a")); Assert.Single(forts.ListOf("guest:b"));
                Assert.Equal("same fort", forts.BlueprintOf(a, "guest:a")); Assert.Equal("same fort", forts.BlueprintOf(b, "guest:b"));
                Assert.Null(forts.BlueprintOf(a, "guest:b"));
            }
        }

        // 看别人的产区（审查第三节：服务器原来手拼一份 Estate）：内容是那一号存着的，仓库、钱包是看的这个人的；没有主人的是 null
        [Fact]
        public void SomeoneElsesZoneIsSeenWithItsContentAndTheViewersOwnWarehouse()
        {
            var g5 = ColonyWorld.Of("Ganymede", 5);
            using (var zones = new EstateStore(TempFile("zones-seen.db"), new[] { "m0", "m1" }))
            {
                zones.Claim(g5, "guest:owner-0001", "blueprint seen 1\n", "0.5");
                zones.AddMaterials("guest:viewer-001", new[] { 7, 0 }); zones.AddCoins("guest:viewer-001", 30);
                var z = zones.Seen("guest:viewer-001", g5);
                Assert.Equal(g5, z.Slot); Assert.Equal("blueprint seen 1\n", z.Layout); Assert.Equal("0.5", z.Health);
                Assert.Equal(new[] { 7, 0 }, z.Materials); Assert.Equal(30, z.Coins); Assert.Equal("guest:viewer-001", z.Player);
                Assert.Null(zones.Seen("guest:viewer-001", ColonyWorld.Of("Ganymede", 6)));
            }
        }

        // 审查 r420 至 r440 B5：进局押仓库和读仓库在同一把锁里（HoldWarehouse）；押着的时候卖不了（Sell 自己在那把锁里问），别的对局押不上
        [Fact]
        public void AWarehouseHeldByAMatchCannotBeSoldFromOrTakenIntoAnotherMatch()
        {
            using (var zones = new EstateStore(TempFile("zones-held.db"), new[] { "m0", "m1" }))
            {
                string who = "guest:held-000001"; object a = new object(), b = new object();
                zones.AddMaterials(who, new[] { 9, 0 });
                Assert.Equal(new[] { 9, 0 }, zones.HoldWarehouse(who, a));
                Assert.Null(zones.HoldWarehouse(who, b));
                Assert.Throws<InvalidOperationException>(() => zones.Sell(who, 0, 1, 5));
                WarehouseLocks.Release(who, a);
                Assert.True(zones.Sell(who, 0, 1, 5) > 0);
            }
        }
    }
}
