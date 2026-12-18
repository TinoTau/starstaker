// TelemetryTests 的 PvP 机器人部分（V0.27.6 第一百一十四、一百一十七节）：每个人名下的机器人——造、强化、局外维修、拆解，都从他的仓库收或者退素材；修理包买了放在仓库里。
using System;
using StarStaker.Sim;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        [Fact]
        public void RobotsAreMadeEnhancedRepairedAndDismantledOutOfTheOwnersWarehouse()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            int core = MatchRuleSet.MatCore, hide = MatchRuleSet.MatHide, tail = MatchRuleSet.MatTail, crest = MatchRuleSet.MatCrest;
            string path = TempFile("zones-robots.db");
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; stock[core] = 20; stock[hide] = 5; stock[tail] = 2;
                zones.AddMaterials("guest:a", stock);
                Assert.Empty(zones.RobotsOf("guest:a"));
                // 造两台：各收 3 份高级素材
                var r1 = zones.MakeRobot("guest:a", "sword"); var r2 = zones.MakeRobot("guest:a", "rifle");
                Assert.NotEqual(r1.Id, r2.Id); Assert.Equal("sword", r1.Weapon); Assert.Equal("robot-melee", r1.Kind); Assert.Equal("robot-ranged", r2.Kind); Assert.False(r1.Enhanced); Assert.True(r1.Usable); Assert.Equal(-1, r1.Rog); Assert.Equal(-1, r1.Part);
                Assert.Equal(20 - 2 * RobotForge.MakeCore, zones.Get("guest:a").Materials[core]);
                Assert.Throws<ArgumentException>(() => zones.MakeRobot("guest:a", "bow"));
                // 没素材的人造不了，什么都不扣、不多出一台
                Assert.Throws<InvalidOperationException>(() => zones.MakeRobot("guest:b", "sword"));
                Assert.Empty(zones.RobotsOf("guest:b"));
                // 强化：收一份部位材料，随机出词条、肉鸽维度、主武器，记下用的是哪种；只能强化一次；别人的机器人动不了
                var e = zones.EnhanceRobot("guest:a", r1.Id, tail, 7);
                Assert.True(e.Enhanced); Assert.InRange(e.Rog, 0, Rog.Dims - 1); Assert.Equal("sword", e.Weapon); Assert.Equal(tail, e.Part);   // 强化不换主武器（TPL-R105）
                Assert.Equal(1, zones.Get("guest:a").Materials[tail]);
                Assert.Throws<InvalidOperationException>(() => zones.EnhanceRobot("guest:a", r1.Id, tail, 8));   // 手里还有一份部位材料，也不能再强化一次
                Assert.Equal(1, zones.Get("guest:a").Materials[tail]);
                Assert.Equal(e.Enhance, zones.RobotsOf("guest:a")[0].Enhance);
                Assert.Throws<InvalidOperationException>(() => zones.EnhanceRobot("guest:a", r2.Id, crest, 8));   // 这种部位材料一份都没有：不强化
                Assert.False(zones.RobotsOf("guest:a")[1].Enhanced);
                Assert.Throws<ArgumentException>(() => zones.EnhanceRobot("guest:b", r2.Id, tail, 8));
                Assert.Throws<ArgumentException>(() => zones.EnhanceRobot("guest:a", r2.Id, hide, 8));
                // 局外维修：有使用资格的不用修
                Assert.Throws<InvalidOperationException>(() => zones.RepairRobot("guest:a", r1.Id));
                // 拆解（TPL-R102“拆解是只退boss部位材料”）：强化过的退那一份部位材料，高级素材不退；没强化的什么都不退
                int coreLeft = zones.Get("guest:a").Materials[core];
                int[] back = zones.DismantleRobot("guest:a", r1.Id);
                Assert.Equal(1, back[tail]); Assert.Equal(0, back[core]);
                Assert.Equal(2, zones.Get("guest:a").Materials[tail]); Assert.Equal(coreLeft, zones.Get("guest:a").Materials[core]);
                var left = zones.RobotsOf("guest:a");
                Assert.Single(left); Assert.Equal(r2.Id, left[0].Id);
                Assert.Throws<ArgumentException>(() => zones.DismantleRobot("guest:a", r1.Id));
                var r3 = zones.MakeRobot("guest:a", "sword");
                var before = (int[])zones.Get("guest:a").Materials.Clone();
                Assert.All(zones.DismantleRobot("guest:a", r3.Id), v => Assert.Equal(0, v));
                Assert.Equal(before, zones.Get("guest:a").Materials);
            }
            using (var zones = new EstateStore(path, names))   // 再打开一次：机器人还在，强化用的哪种材料也还记着
            {
                var left = zones.RobotsOf("guest:a");
                Assert.Single(left); Assert.Equal("robot-ranged", left[0].Kind);
            }
        }

        // 修理包（TPL-R102）：买了放在仓库里（2 份高级素材一个），不是对局里的素材；打完一局用掉几个扣几个，没用上的还在；
        // 退出本局的机器人失去使用资格，修了才能再用；别人的、已经拆掉的跳过
        [Fact]
        public void RepairKitsAreBoughtIntoTheWarehouseAndAMatchTakesTheOnesItUsed()
        {
            string[] names = MatchRuleSet.Create("pve-zone").Materials;
            int core = MatchRuleSet.MatCore, hide = MatchRuleSet.MatHide;
            string path = TempFile("zones-robots-settle.db");
            using (var zones = new EstateStore(path, names))
            {
                var stock = new int[names.Length]; stock[core] = 30; stock[hide] = 5;
                zones.AddMaterials("guest:a", stock); zones.AddMaterials("guest:b", stock);
                Assert.Equal(0, zones.RepairKits("guest:a"));
                for (int k = 1; k <= 4; k++) Assert.Equal(k, zones.BuyRepairKit("guest:a"));
                Assert.Equal(30 - 4 * RobotForge.KitCore, zones.Get("guest:a").Materials[core]);
                Assert.Equal(names.Length, zones.Get("guest:a").Materials.Length);   // 修理包不是素材：仓库的素材表没有多出一栏
                Assert.Equal(1, zones.BuyRepairKit("guest:b"));
                var poor = new int[names.Length]; zones.AddMaterials("guest:c", poor);
                Assert.Throws<InvalidOperationException>(() => zones.BuyRepairKit("guest:c")); Assert.Equal(0, zones.RepairKits("guest:c"));
                var r1 = zones.MakeRobot("guest:a", "sword"); var r2 = zones.MakeRobot("guest:a", "rifle"); var r3 = zones.MakeRobot("guest:a", "sword");
                var other = zones.MakeRobot("guest:b", "sword");
                var gone = zones.MakeRobot("guest:a", "sword"); zones.DismantleRobot("guest:a", gone.Id);
                // r1 用了 1 个还在；r2 用了 1 个又被打掉；r3 没出事；别人的那台、拆掉的那台写在名单里：使用资格不动
                zones.SettleRobots("guest:a", new[] { r1.Id, r2.Id, r3.Id, other.Id, gone.Id }, new[] { 1, 1, 0, 0, 0 }, new[] { false, true, false, true, true });
                Assert.Equal(2, zones.RepairKits("guest:a")); Assert.Equal(1, zones.RepairKits("guest:b"));
                var mine = zones.RobotsOf("guest:a");
                Assert.Equal(3, mine.Count);
                Assert.True(mine[0].Usable); Assert.False(mine[1].Usable); Assert.True(mine[2].Usable);
                Assert.True(zones.RobotsOf("guest:b")[0].Usable);
                // 局外维修：2 份普通素材，修了又能用
                int before = zones.Get("guest:a").Materials[hide];
                Assert.True(zones.RepairRobot("guest:a", r2.Id).Usable);
                Assert.Equal(before - RobotForge.RepairCommon, zones.Get("guest:a").Materials[hide]);
                // 造一台不让挑（TPL-R104、R105）：随机一种主武器，身板跟着武器，同一个种子同一个结果，收的还是 3 份高级素材
                int coreBefore = zones.Get("guest:a").Materials[core];
                var any = zones.MakeRobot("guest:a", 5);
                Assert.Equal(RobotForge.RollWeapon(new Rng(5)), any.Weapon); Assert.Equal(RobotForge.KindFor(any.Weapon), any.Kind);
                Assert.Equal(coreBefore - RobotForge.MakeCore, zones.Get("guest:a").Materials[core]);
            }
            using (var zones = new EstateStore(path, names)) Assert.Equal(2, zones.RepairKits("guest:a"));   // 重开还在
        }
    }
}
