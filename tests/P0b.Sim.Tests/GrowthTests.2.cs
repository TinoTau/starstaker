// GrowthTests 的第 2 部分（2026-12-14 原样拆出：代码文件不超过 500 行）。测试：TheBarrierCurvesWithTheSpeedLevelUntilItSurroundsAndLastsLongerWithTheTrackLevel、TheStationGivesEveryLevelPlusOneOncePerPlayerUntilTheyDie、NativesAttackTheStationAndTheBarrierUntilTheirShieldIsGone、Equipped、EquipmentAttributesFollowTheRuleBookFivePercentSpeedTenPercentShieldOnePercentRegenPerLevel、ChargeCountAndChargeSpeedFollowTheFormulaOfTheRuleBook、MaterialsAreTalliedForTheMatchAndOnlyKillsByTheDefendersDrop、GearCanBeThrownOnTheGroundAndPickedUpBySomeoneElse、ThePackHasAFixedSizeAndAFullPackPicksNothingUp、AStackHoldsNinetyNineAndElementsAndPickedUpGearTakeSlotsToo……
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class GrowthTests
    {
        [Fact]
        public void TheBarrierCurvesWithTheSpeedLevelUntilItSurroundsAndLastsLongerWithTheTrackLevel()
        {
            var b = new BarrierRules();
            Assert.Equal(1, BarrierShape.Segments(0f, b)); Assert.Equal(b.Segments, BarrierShape.Segments(1f, b));
            var centre = new Vec2(100f, 100f);
            // 平直：正面过来的被挡，侧面绕过去的不挡
            Assert.True(BarrierShape.Crossed(centre, 0f, 6f, 0f, b, new Vec2(105f, 100f), new Vec2(95f, 100f)));
            Assert.False(BarrierShape.Crossed(centre, 0f, 6f, 0f, b, new Vec2(105f, 104f), new Vec2(95f, 104f)));
            // 一整圈：从任何方向打向圈里的人都被挡
            float rb = BarrierShape.Radius(6f, 6.2831853f, b);
            Assert.Equal(b.SurroundMinRadius, rb);
            var inside = new Vec2(centre.X - rb, centre.Z);
            for (int k = 0; k < 8; k++)
            {
                float a = k * 0.7853982f;
                Assert.True(BarrierShape.Crossed(centre, 0f, 6f, 6.2831853f, b, new Vec2(inside.X + (float)Math.Cos(a) * 9f, inside.Z + (float)Math.Sin(a) * 9f), inside), "open at " + k);
            }
            // 追踪 1 级 10 秒、满级 30 秒（GDD-03-R016.4）；0 级是占位的 8 秒
            Assert.Equal(8f, GrowthRules.Stepped(0, 5, b.LifeSec, b.LifeMinSec, b.LifeMaxSec));
            Assert.Equal(10f, GrowthRules.Stepped(1, 5, b.LifeSec, b.LifeMinSec, b.LifeMaxSec));
            Assert.Equal(30f, GrowthRules.Stepped(5, 5, b.LifeSec, b.LifeMinSec, b.LifeMaxSec));
            // 放出来的屏障带着放出时的等级
            Log log; int p;
            var r = Rules((int)SecondaryKind.Barrier, 0, 5);
            var s = Start(r, out log, out p);
            Press(s, p, InputCmd.Secondary);
            Assert.InRange(s.Objects[0].Arc, 6.28f, 6.29f);
            Assert.Equal(s.Tick + 30 * 30, s.Objects[0].DieTick);
        }

        [Fact]
        public void TheStationGivesEveryLevelPlusOneOncePerPlayerUntilTheyDie()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Station, 2);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(SecondaryKind.Station, s.Objects[0].Kind); Assert.Equal(6, s.Objects[0].Uses);
            // 站立在面前 2 米，触碰范围 1.6 米：走过去才领得到
            Assert.Equal(2, s.MainLevel(p, Rog.Speed));
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(1, log.Count(MatchEventType.StationBuff)); Assert.Equal(5, s.Objects[0].Uses);
            for (int d = 0; d < Rog.Dims; d++) { Assert.Equal(3, s.MainLevel(p, d)); Assert.Equal(1, s.SecLevel(p, d)); Assert.Equal(2, s.RogMain[q][d]); }
            Assert.Equal(3, s.E[p].M.RogSpeed);                                       // 出手间隔按增益后的等级
            Wait(s, p, 2);
            Assert.Equal(1, log.Count(MatchEventType.StationBuff));                   // 同一座站每人一次
            // 死亡后重置资格（GDD-03-R019.3）
            s.Objects[0].DieTick = s.Tick + 100000;
            Kill(s, Native(s, p, Grunt, 30f), p);
            Wait(s, p, r.RespawnSec + 0.5);
            Assert.True(s.E[p].Alive);
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(2, log.Count(MatchEventType.StationBuff)); Assert.Equal(4, s.Objects[0].Uses);
            // 增益到时间结束（两次叠加的是时长：15 + 15 秒）
            Wait(s, p, r.Growth.Station.BuffMinSec * 2 + 1);
            Assert.Equal(2, s.MainLevel(p, Rog.Speed));
        }

        [Fact]
        public void NativesAttackTheStationAndTheBarrierUntilTheirShieldIsGone()
        {
            foreach (var kind in new[] { SecondaryKind.Station, SecondaryKind.Barrier })
            {
                Log log; int p;
                var r = Rules((int)kind);
                var s = Start(r, out log, out p);
                Press(s, p, InputCmd.Secondary);
                float full = s.Objects[0].Hp;
                Vec2 at = s.Objects[0].Pos;
                Put(s, p, at.X - 300f, at.Z);                                         // 玩家走远：附近只剩这个实体
                s.Objects[0].DieTick = int.MaxValue;
                int n = Native(s, p, Grunt, 0f, 0f, false);
                Put(s, n, at.X + 6f, at.Z); s.E[n].M.StaggerLeft = 0;
                Wait(s, p, 4);
                Assert.True(s.ObjectCount == 1 && s.Objects[0].Hp < full, kind + " was not attacked");
                Assert.True(Vec2.DistSq(s.E[n].M.Pos, at) < 3.5f * 3.5f, "the native did not walk up to the " + kind);
                s.Objects[0].Hp = 1f;
                Wait(s, p, 2);
                Assert.Equal(0, s.ObjectCount);                                       // 打空了：消失
            }
        }

        static MatchRuleSet Equipped(string set, int secondary = -1)
        {
            var r = Outfitted("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f }, set, secondary);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f;
            return r;
        }

        [Fact]
        public void EquipmentAttributesFollowTheRuleBookFivePercentSpeedTenPercentShieldOnePercentRegenPerLevel()
        {
            // GDD-05-R006。没有属性时：恢复是每秒 1% 最大护盾
            Log log; int p;
            var s = Start(Equipped(""), out log, out p);
            Assert.Equal(300f, s.MaxShieldOf(p));
            s.E[p].Shield = 100f; Wait(s, p, 10);
            Assert.Equal(130f, s.E[p].Shield, 1);
            // 护盾上限 10 级 = 200%，恢复 10 级 = 每秒 11%；单次伤害上限也按放大后的护盾算
            s = Start(Equipped("Attr.Shield=10 Attr.Regen=10 Attr.Speed=10"), out log, out p);
            Assert.Equal(600f, s.MaxShieldOf(p)); Assert.Equal(600f, s.E[p].Shield);
            s.E[p].Shield = 100f; Wait(s, p, 2);
            Assert.Equal(100f + 2f * 66f, s.E[p].Shield, 1);
            int n = Native(s, p, Grunt, 3f);
            s.E[p].Shield = 600f;
            s.Damage(n, s.E[n].Faction, 0, p, s.Rules.Weapons[MatchRuleSet.WeaponBossFist], 5000f, 0, 0, -1);
            Assert.Equal(600f - 600f * s.Rules.MeleeCapFraction, s.E[p].Shield, 1);
            // 移动速度 10 级 = 150%
            Func<int, float> walked = level =>
            {
                Log l2; int q;
                var sim = Start(Equipped("Attr.Speed=" + level), out l2, out q);
                float x0 = sim.E[q].M.Pos.X;
                for (int k = 0; k < 30; k++) { sim.SubmitInput(q, InputCmd.From(new Vec2(1, 0), 0f, 0), seq++, 0, -1f); sim.Step(); }
                return sim.E[q].M.Pos.X - x0;
            };
            float plain = walked(0), fast = walked(10);
            Assert.Equal(6f, plain, 1); Assert.Equal(9f, fast, 1);
        }

        [Fact]
        public void ChargeCountAndChargeSpeedFollowTheFormulaOfTheRuleBook()
        {
            var e = new EquipRules();
            // 容量 floor(C0 × (1 + 0.1 × 次数等级))：三角雷 1 次，10 级 2 次；真眼 2 次，5 级 3 次、10 级 4 次
            Assert.Equal(1, e.Capacity(1, 0)); Assert.Equal(1, e.Capacity(1, 9)); Assert.Equal(2, e.Capacity(1, 10));
            Assert.Equal(3, e.Capacity(2, 5)); Assert.Equal(4, e.Capacity(2, 10));
            // 冷却 T0 ÷ (1 + 0.05 × 速度等级 + 0.25 × 容量的小数部分)
            Assert.Equal(30f, e.ChargeSec(30f, 1, 0, 0));
            Assert.Equal(30f / 1.5f, e.ChargeSec(30f, 1, 10, 0), 3);
            Assert.Equal(30f / (1f + 0.25f * 0.5f), e.ChargeSec(30f, 1, 0, 5), 3);
            Log log; int p;
            var s = Start(Equipped("Attr.ChargeCount=10 Attr.ChargeSpeed=10", (int)SecondaryKind.Mine), out log, out p);
            int q = s.SlotOf[p];
            Assert.Equal(2, s.SecCharges[q]); Assert.Equal(2, s.SecCapacity(q)); Assert.Equal(20f, s.SecChargeSec(q), 3);
        }

        [Fact]
        public void MaterialsAreTalliedForTheMatchAndOnlyKillsByTheDefendersDrop()
        {
            Log log; int p;
            var r = Rules();
            r.Growth.CommonDropChance = 1f; r.Growth.ElementDropChance = 1f;
            var s = Start(r, out log, out p);
            Kill(s, p, Native(s, p, Grunt, 12f));
            // 素材掉在地上（PVE-128）：一个元素、一堆皮；还没人捡，不算数
            Func<int> hides = () => { int n2 = 0; for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial && s.Pickups[k].Material == MatchRuleSet.MatHide) n2 += s.Pickups[k].Count; return n2; };
            Assert.Equal(0, s.MaterialsOf[s.SlotOf[p]][MatchRuleSet.MatHide]); Assert.Equal(2, s.PickupCount); Assert.Equal(1, hides());
            // 环境打死的（沙虫）不掉
            int n = Native(s, p, Grunt, 15f);
            s.Damage(-1, -1, 0, n, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e7f, 0, 0, -1);
            Assert.False(s.E[n].Alive);
            Assert.Equal(2, s.PickupCount); Assert.Equal(1, hides());
            Assert.Equal(1, log.Count(MatchEventType.MaterialDrop));
            Assert.Equal(9, r.Materials.Length);   // TPL-R19：多了首领掉的稀有素材（原来是 8 种）
            // 同一种素材掉在近处叠成一堆，不另起一个
            Kill(s, p, Native(s, p, Grunt, 13f));
            int piles = 0;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial) piles++;
            Assert.Equal(1, piles); Assert.Equal(2, hides());
            // 走过去：整堆捡走，归捡的人；光柱按稀有程度分（皮 0、核心 1、首领的部位 2、斩下的尾巴 3）
            int pile = -1;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial) pile = k;
            Put(s, p, s.Pickups[pile].Pos.X, s.Pickups[pile].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(2, s.MaterialsOf[s.SlotOf[p]][MatchRuleSet.MatHide]); Assert.Equal(0, hides());
            Assert.Equal(0, s.MaterialsLost);
            Assert.Equal(0, r.MaterialRarity[MatchRuleSet.MatHide]); Assert.Equal(1, r.MaterialRarity[MatchRuleSet.MatCore]); Assert.Equal(r.Materials.Length, r.MaterialRarity.Length);
        }

        [Fact]
        public void GearCanBeThrownOnTheGroundAndPickedUpBySomeoneElse() // EQP-60：“道具和装备都允许直接扔在地上，和暗黑系列一样”
        {
            Log log; int p;
            var r = Rules();
            r.Pve.Party = 2;
            var s = Start(r, out log, out p);
            int other = s.JoinPlayer(r.Pve.Defenders, Rifle);
            s.Step();
            int q = s.SlotOf[p], q2 = s.SlotOf[other];
            string text = "helmet:A:shield4+speed1:-";
            int item = r.Equip.CatalogueIndex(text);
            Assert.True(item >= 0); Assert.Equal(-1, r.Equip.CatalogueIndex("weapon:sword:9-9-9"));
            Assert.Equal(1, s.Bag[q][item]); Assert.True(s.Owns(p, text));
            { Vec2 box = s.Terrain.HasCommandRoom ? s.Terrain.CommandBox(0) : s.Terrain.FortCentre; Put(s, p, box.X, box.Z); }   // 站到能换装的地方（储物箱旁，或没有指挥室的堡垒里）
            Put(s, other, s.E[p].M.Pos.X + 20f, s.E[p].M.Pos.Z);
            int serial = s.BagSerial[q];
            // 仓库里的不在身边（TPL-R150、R151）：直接扔，扔不掉；在堡垒里（能换装的地方）拿进背包、占一格，再扔
            s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(1, s.Bag[q][item]); Assert.Equal(0, s.PickupCount); Assert.Equal(serial, s.BagSerial[q]);
            Assert.True(s.CanSwitchHere(p));
            s.SubmitMoveGear(p, item, true); s.Step();
            Assert.Equal(0, s.Bag[q][item]); Assert.Equal(1, s.Pack[q][item]); Assert.Equal(1, s.PackUsed(q)); Assert.True(s.Owns(p, text));
            s.SubmitMoveGear(p, item, false); s.Step();                // 放回仓库：格子空出来
            Assert.Equal(1, s.Bag[q][item]); Assert.Equal(0, s.PackUsed(q));
            s.SubmitMoveGear(p, item, true); s.Step();
            s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(0, s.Bag[q][item]); Assert.Equal(0, s.Pack[q][item]); Assert.False(s.Owns(p, text)); Assert.True(s.BagSerial[q] > serial);
            int at = -1;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].Dim == Pickup.Gear) at = k;
            Assert.True(at >= 0); Assert.Equal(item, s.Pickups[at].Item);
            Assert.Equal(1, log.Count(MatchEventType.LootDropped));
            // 没有了：再扔一次什么也不发生
            s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(1, log.Count(MatchEventType.LootDropped));
            // 扔的人站在原地不会又捡回去
            Wait(s, p, 0.5);
            Assert.Equal(0, s.Bag[q][item]);
            // 扔在地上的装备不会消失（EQP-65）
            Wait(s, p, 300);
            Assert.Equal(Pickup.Gear, s.Pickups[at].Dim);
            // 另一个人走过来捡走，进他的背包，占一格（他带进来的那一件不占格子）
            Assert.Equal(0, s.PackUsed(q2));
            Put(s, other, s.Pickups[at].Pos.X, s.Pickups[at].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(1, s.Bag[q2][item]); Assert.Equal(1, s.Pack[q2][item]); Assert.Equal(1, s.PackUsed(q2)); Assert.True(s.Owns(other, text));
            for (int k = 0; k < s.PickupCount; k++) Assert.NotEqual(Pickup.Gear, s.Pickups[k].Dim);
            Assert.Equal(1, log.Count(MatchEventType.LootTaken));
            // 正穿在身上的唯一一件不能扔
            s.Wear(other, Loadout.Parse(text));
            s.SubmitDropGear(other, item); s.Step();                 // 两件：扔得掉一件，先扔捡来的那一件（腾出背包的格子）
            Assert.Equal(1, s.Bag[q2][item]); Assert.Equal(0, s.Pack[q2][item]); Assert.Equal(0, s.PackUsed(q2));
            Put(s, other, s.E[other].M.Pos.X + 10f, s.E[other].M.Pos.Z);
            s.SubmitDropGear(other, item); s.Step();                 // 只剩身上这一件：不扔
            Assert.Equal(1, s.Bag[q2][item]);
            Assert.InRange(r.Equip.GearRarity(item), 0, 3);
        }

        [Fact]
        public void ThePackHasAFixedSizeAndAFullPackPicksNothingUp() // EQP-65：“每个人背包固定大小，拿不下了就捡不起来”
        {
            Log log; int p;
            var r = Rules();
            r.Equip.PackSlots = 2;
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Vec2 at = s.E[p].M.Pos;
            Func<int, int, Pickup> gear = (item, dx) => new Pickup { Pos = new Vec2(at.X + dx, at.Z), Dim = Pickup.Gear, Item = (ushort)item, Count = 1, DieTick = int.MaxValue };
            Func<int, int, int, Pickup> mat = (m, n, dx) => new Pickup { Pos = new Vec2(at.X + dx, at.Z), Dim = (byte)(Pickup.MaterialBase + m), Count = (byte)n, DieTick = int.MaxValue };
            // 一件装备一格，一种素材一格
            s.Pickups[s.PickupCount++] = gear(0, 0); s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 3, 0);
            Wait(s, p, 0.1);
            Assert.Equal(0, s.PickupCount); Assert.Equal(2, s.PackUsed(q)); Assert.Equal(1, s.Pack[q][0]); Assert.Equal(3, s.MaterialsOf[q][MatchRuleSet.MatHide]);
            // 满了：另一件装备、另一种素材都捡不起来，留在地上，并告诉他；已经有的那一种素材照样叠上去（不占新的格子）
            s.Pickups[s.PickupCount++] = gear(1, 0); s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatCore, 1, 0); s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 2, 0);
            Wait(s, p, 0.5);
            Assert.Equal(2, s.PickupCount); Assert.Equal(2, s.PackUsed(q)); Assert.Equal(0, s.Pack[q][1]); Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatCore]);
            Assert.Equal(5, s.MaterialsOf[q][MatchRuleSet.MatHide]);
            Assert.Equal(1, log.Count(MatchEventType.LootRefused));        // 每秒最多说一次
            MatchEvent refused = default(MatchEvent);
            foreach (var e in log.All) if (e.Type == MatchEventType.LootRefused) refused = e;
            Assert.Equal(p, refused.A); Assert.Equal((int)LootRefusal.PackFull, (int)refused.C);
            // 把那一种素材整堆扔掉：腾出一格，地上多一堆 5 份的；扔的人站着不动不会又捡回去，也不会把别的捡起来之前先被它占住
            s.SubmitDropMaterial(p, MatchRuleSet.MatHide); s.Step();
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatHide]);
            int pile = -1;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial && s.Pickups[k].Material == MatchRuleSet.MatHide) pile = k;
            Assert.True(pile >= 0); Assert.Equal(5, s.Pickups[pile].Count);
            Wait(s, p, 0.2);
            Assert.Equal(2, s.PackUsed(q));                                 // 空出来的那一格被脚下等着的另一样东西占了
            Assert.Equal(1, s.Pack[q][1] + s.MaterialsOf[q][MatchRuleSet.MatCore]);
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatHide]);
        }

        [Fact]
        public void AStackHoldsNinetyNineAndElementsAndPickedUpGearTakeSlotsToo() // EQP-67：“每种素材最大堆叠数量99，超过了就另占一格，肉鸽元素和放在包里的装备也占用格子”
        {
            Log log; int p;
            var r = Rules();
            r.Equip.PackSlots = 3;
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Vec2 at = s.E[p].M.Pos;
            Func<int, int, Pickup> mat = (m, n) => new Pickup { Pos = at, Dim = (byte)(Pickup.MaterialBase + m), Count = (byte)n, DieTick = int.MaxValue };
            Assert.Equal(99, r.Equip.MaterialStack);
            // 90 份皮：一格。再来 20 份：叠满 99，剩下 11 份另占一格
            s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 90);
            Wait(s, p, 0.1);
            Assert.Equal(1, s.PackUsed(q)); Assert.Equal(9 + 2 * 99, s.MaterialRoom(q, MatchRuleSet.MatHide));
            s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 20);
            Wait(s, p, 0.1);
            Assert.Equal(110, s.MaterialsOf[q][MatchRuleSet.MatHide]); Assert.Equal(2, s.PackUsed(q));
            // 一个肉鸽元素：也占一格（第三格）
            s.Pickups[s.PickupCount++] = new Pickup { Pos = at, Dim = (byte)Rog.Speed, Count = 1, DieTick = int.MaxValue };
            Wait(s, p, 0.1);
            Assert.True(s.Carry[q][Rog.Speed]); Assert.Equal(3, s.PackUsed(q)); Assert.Equal(0, s.PickupCount);
            // 满了：别的元素、装备捡不起来；皮只放得下没叠满的那一格里剩的 88 份，多出来的留在地上
            s.Pickups[s.PickupCount++] = new Pickup { Pos = at, Dim = (byte)Rog.Range, Count = 1, DieTick = int.MaxValue };
            s.Pickups[s.PickupCount++] = new Pickup { Pos = at, Dim = Pickup.Gear, Item = 0, Count = 1, DieTick = int.MaxValue };
            s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 100);
            Wait(s, p, 0.1);
            Assert.False(s.Carry[q][Rog.Range]); Assert.Equal(0, s.Pack[q][0]);
            Assert.Equal(198, s.MaterialsOf[q][MatchRuleSet.MatHide]); Assert.Equal(3, s.PackUsed(q)); Assert.Equal(3, s.PickupCount);
            int left = 0;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial) left += s.Pickups[k].Count;
            Assert.Equal(12, left);
            Assert.True(log.Count(MatchEventType.LootRefused) >= 1);
            // 把元素用掉：空出一格，脚下等着的东西里有一样进来
            s.SubmitUseElement(p, Rog.Speed, false); s.Step();
            Wait(s, p, 0.1);
            Assert.Equal(3, s.PackUsed(q)); Assert.Equal(2, s.PickupCount);
        }

        [Fact]
        public void ABotTeammateWearsFourPiecesOfOneSetOfItsSecondaryAndATraitNecklaceForItsMainWeapon() // EQP-67、EQP-68：“与主武器相符是指特性项链，其他防具只有与副武器相符”
        {
            var r = Rules();
            foreach (int unit in MatchRuleSet.PlayerUnits)
                for (int sec = 0; sec <= (int)SecondaryKind.Station; sec++)
                    for (int side = 0; side < 2; side++)
                        for (int first = 0; first < 5; first++)
                        {
                            var lo = r.Equip.BotOutfit(unit, sec, side, first, first + sec);
                            Assert.Null(r.Equip.Check(lo, r.Growth));
                            int a, b; r.Equip.SetPieces(lo, sec, out a, out b);
                            Assert.Equal(side == 0 ? 4 : 0, a); Assert.Equal(side == 1 ? 4 : 0, b);
                            Assert.Equal(sec, lo.Secondary); Assert.Equal(unit, lo.Items[(int)Slot.Weapon].Unit); // 手上的主武器也是清单里的一件实物
                            var neck = lo.Items[(int)Slot.Necklace];
                            Assert.NotNull(neck); Assert.False(neck.SetNecklace);
                            MainWeapon host0, donor; CrossRules.Decode(neck.CrossTrait, out host0, out donor);
                            Assert.Equal(CrossRules.OfUnit(unit), host0);                      // 这条特性项链指定的正是他手上的主武器
                            foreach (string item in lo.ItemTexts()) Assert.True(r.Equip.CatalogueIndex(item) >= 0);
                        }
            // 服务器补进来的代打队友：带一种副武器，身上是它的 4 件套
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 2);
            var pipe = new GearPipe();
            int id = host.Connect(pipe);
            var buf = new byte[1024];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            for (int k = 1; k <= 30; k++) host.Tick(k * 1000.0 / rules.TickHz);
            int me = host.GetSession(id).Entity, bots = 0;
            for (int q = 0; q < host.Sim.SlotEntity.Length; q++)
            {
                int e = host.Sim.SlotEntity[q];
                if (e == me || !host.Sim.E[e].Deployed) continue;
                bots++;
                Assert.NotNull(host.Sim.Worn[q]); Assert.InRange(host.Sim.SecKind[q], 0, (int)SecondaryKind.Station);
                int a, b; rules.Equip.SetPieces(host.Sim.Worn[q], host.Sim.SecKind[q], out a, out b);
                Assert.Equal(4, a + b); Assert.True(a == 0 || b == 0);
                Assert.True(host.Sim.CrossTrait[q] >= 0, "the bot's trait necklace does not match its main weapon"); // 特性生效：项链与主武器相符
            }
            Assert.Equal(2, bots);
            Assert.Equal("weapon:rifle:1-0-0;sec:none", host.Sim.Worn[host.Sim.SlotOf[me]].ToString());   // 真人进场时穿的是服务器存着的那一身（这里只有一把步枪）
        }

        [Fact]
        public void WhatIsLeftOnTheGroundGoesToTheLandlordWhenTheDefendersWinAndVanishesWhenTheyLose() // EQP-65
        {
            foreach (bool win in new[] { true, false })
            {
                Log log; int p;
                var r = Rules();
                r.Pve.MatchSec = 30f;
                var s = Start(r, out log, out p);
                Vec2 far = new Vec2(s.E[p].M.Pos.X + 30f, s.E[p].M.Pos.Z);
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = Pickup.Gear, Item = 4, Count = 1, DieTick = int.MaxValue };
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 6, DieTick = int.MaxValue };
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = (byte)Rog.Speed, Count = 1, DieTick = int.MaxValue }; // 元素不在此列
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = Pickup.Coins, Item = 35, Count = 1, DieTick = int.MaxValue };   // 没捡的钱：和没捡的素材同一条规矩（ARC-R345）
                if (!win)
                {
                    var env = r.Weapons[MatchRuleSet.WeaponEnvironment];
                    for (int k = 0; k < s.Terrain.FortBuildings; k++) s.Damage(-1, -1, 0, s.FortBuildingEntity(k), env, 1e9f, 0, 0, -1);
                }
                for (int t = 0; t < 60 * r.TickHz && !s.Ended; t++) { s.E[p].Shield = 300f; s.Step(); }
                Assert.True(s.Ended); Assert.Equal(win ? PvePhase.TimeUp : PvePhase.Lost, s.Phase); // 守到时间到也是守方胜（PVE-58）
                Assert.Equal(1, s.PickupCount); Assert.Equal((byte)Rog.Speed, s.Pickups[0].Dim);
                Assert.Equal(win ? 1 : 0, s.LandlordGear[4]); Assert.Equal(win ? 6 : 0, s.LandlordMaterials[MatchRuleSet.MatCore]);
                Assert.Equal(win ? 0 : 7, s.LootVanished);
                Assert.Equal(win ? 35 : 0, s.LandlordCoins); Assert.Equal(win ? 0 : 35, s.CoinsVanished);
                MatchEvent settled = default(MatchEvent);
                Assert.Equal(1, log.Count(MatchEventType.LootSettled));
                foreach (var e in log.All) if (e.Type == MatchEventType.LootSettled) settled = e;
                Assert.Equal(win ? 1 : 0, settled.A); Assert.Equal(1, settled.B); Assert.Equal(6, (int)settled.C);
            }
        }

        [Fact]
        public void RobotsRegenerateTwoPercentASecondAndAPodsEnhancementRaisesSpeedShieldAndRegen()
        {
            // GDD-06-R005.1：机器人基础护盾恢复每秒 2%，可以靠恢复属性强化。GDD-06-R003、R004：强化是四项属性（移速、滞空、护盾上限、护盾恢复）合计最多 15 点、单项上限 10（TPL-R91、R92；原来是六项 20 点）。
            // 运兵舱按投放次序循环取强化：三舱一轮，第一舱 移速 4、护盾上限 6、护盾恢复 10，后两舱没有强化（兵种是两舱一轮，这样两种配置里都有同一种机器人）
            Func<string, MatchRuleSet> rules = enhance =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pods.PodEnhance=" + enhance, "Pods.ProduceEverySec=0.05", "Pods.TotalUnits=30" } });
                r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f;
                return r;
            };
            var rs = rules("speed4+shield6+regen5;;");   // 合计 15 点（TPL-R92；原来 regen10、合计 20）
            var s = new Simulation(rs);
            int p = s.JoinPlayer(0, Rifle);
            for (int k = 0; k < 20 * rs.TickHz; k++) { s.E[p].Shield = 300f; s.Step(); }
            var strong = new List<int>(); var plain = new List<int>();
            for (int i = 0; i < s.Count; i++)
                if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Deployed) (s.AttrOf(i, Attr.Regen) == 5 ? strong : plain).Add(i);
            Assert.True(strong.Count >= rs.Pods.PodSize, "the enhanced pod never landed"); Assert.True(plain.Count > rs.Pods.PodSize, "the third pod never landed: strong " + strong.Count + ", plain " + plain.Count + ", cap " + rs.Pods.TotalUnits);
            int a = strong[0], b = -1;
            foreach (int i in plain) if (s.E[i].Unit == s.E[a].Unit) b = i;
            Assert.True(b >= 0, "no plain robot of the same kind to compare with");
            Assert.Equal(4, s.AttrOf(a, Attr.Speed)); Assert.Equal(6, s.AttrOf(a, Attr.Shield)); Assert.Equal(0, s.AttrOf(b, Attr.Shield));
            // 护盾上限每级 +10%（与装备同一条换算）
            Assert.Equal(s.MaxShieldOf(b) * 1.6f, s.MaxShieldOf(a), 2);
            // 恢复：没强化的每秒 2% 最大护盾；恢复 5 级每秒 7%
            float maxA = s.MaxShieldOf(a), maxB = s.MaxShieldOf(b);
            s.E[a].Shield = maxA * 0.2f; s.E[b].Shield = maxB * 0.2f;
            for (int k = 0; k < rs.TickHz; k++) s.Step();
            Assert.Equal(maxB * 0.22f, s.E[b].Shield, 1);
            Assert.Equal(maxA * 0.27f, s.E[a].Shield, 1);
            // 移速每级 +5%：同样的移动指令，强化过的那台走得快两成（比的是走起来之后的速度；路上绕不绕别的机器人不算在内）
            Vec2 a0 = s.E[a].M.Pos, b0 = s.E[b].M.Pos;
            s.SubmitRobotOrder(0, a, RobotOrderKind.Move, new Vec2(a0.X, a0.Z - 60f), new Vec2(0, 0), -1);
            s.SubmitRobotOrder(0, b, RobotOrderKind.Move, new Vec2(b0.X, b0.Z - 60f), new Vec2(0, 0), -1);
            float va = 0f, vb = 0f;
            for (int k = 0; k < rs.TickHz; k++) { s.Step(); va = Math.Max(va, s.E[a].M.Vel.Len); vb = Math.Max(vb, s.E[b].M.Vel.Len); }
            Assert.Equal(rs.Units[s.E[b].Unit].Speed, vb, 2);
            Assert.Equal(rs.Units[s.E[a].Unit].Speed * 1.2f, va, 2);
            // 带强化的机器人随机一个肉鸽维度 3 级（用户 2026-12-11：“是随机一个维度3级”），那一舱里三个维度都有机器人抽到；
            // 没有强化的机器人没有肉鸽维度（TPL-R93、R98“pve和双船的机器人都去掉3级肉鸽”；原来每台都有，GDD-06-R002.3）
            var dims = new int[Rog.Dims];
            foreach (int i in strong) dims[s.RobotRogDim(i)]++;
            foreach (int i in plain) Assert.Equal(-1, s.RobotRogDim(i));
            Assert.Equal(3, rs.RobotRogLevel);
            for (int d = 0; d < Rog.Dims; d++) Assert.True(dims[d] > 0, "no enhanced robot got level 3 in " + Rog.Names[d]);

            // 充能速度、充能次数是副武器的属性，机器人用不了副武器：不是强化的词条，写了报错（TPL-R91）
            Assert.Throws<ArgumentException>(() => new Simulation(rules("chargespeed5+speed10")));
            Assert.Throws<ArgumentException>(() => new Simulation(rules("chargecount5")));
            new Simulation(rules("speed5+shield10"));   // 正好 15 点：可以
            // 不合规的强化：报错，不悄悄截断
            foreach (string bad in new[] { "speed10+shield5+regen1", "shield11", "speed2+speed3" })   // 16 点（超过 15）、单项超过 10、同一项写两遍
                Assert.Throws<ArgumentException>(() => new Simulation(rules(bad)));
        }
    }
}
