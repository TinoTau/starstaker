// 空间站装备制造中心的试验箱（V0.27.6 第一百七十五、一百七十六节；TPL-R149、R156、R158、R165）：一件一件领临时装备（每个部位自己挑，防具 A 档、词条随机），领到的在背包里、同一个部位可以领好几件；
// 手动点肉鸽等级；临时装备不是自己的（放不进仓库、拆不了卖不了、扔就没了、不存成自己的那一身），离开装备制造中心这间房就没了、换回自己的那一身。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class StationTrialKitTests
    {
        static readonly string[] Weapons = { "rifle", "sword", "laser", "grenade", "hammer" };
        static Vec2 AtBox { get { int i = Array.FindIndex(StationProps.All, p => p.Use == StationUse.TrialBox); var c = StationProps.All[i].Centre; return new Vec2(c.X, c.Z + StationProps.All[i].HalfBack + 1.5f); } }
        static Vec2 InHall { get { return StationLayout.Centre(0, 1) + new Vec2(0f, -35f); } }
        static void Put(Simulation s, int e, Vec2 at) { s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0f, 0f); }

        [Fact]
        public void TheTrialBoxStandsBesideTheStripAndCountsAsAPlaceToChangeGear()
        {
            int n = 0, box = -1;
            for (int k = 0; k < StationProps.All.Length; k++) if (StationProps.All[k].Use == StationUse.TrialBox) { n++; box = k; }
            Assert.Equal(1, n);
            var p = StationProps.All[box];
            Assert.Equal(StationRoomKind.Forge, StationLayout.KindOf(p.Ring, p.Room)); Assert.True(p.Functional && p.Solid);
            Assert.False(StationLayout.InTrial(p.Centre)); Assert.False(StationLayout.InTrial(AtBox));   // 在试验区外面：站在它跟前不会被送进去
            Assert.True(StationProps.NearGearSpot(AtBox));                                               // 连着仓库：在这里能换装（TPL-R158）
            Assert.True((AtBox - StationLayout.TrialExit).Len > 3f, "the box does not sit on the spot where people get up");
            // 地上标出试验区范围的那一层不挡人、盖住那一条
            int floor = Array.FindIndex(StationProps.All, x => x.Name == "trial floor");
            Assert.True(floor >= 0 && !StationProps.All[floor].Solid);
            var f = StationProps.All[floor]; Vec2 a = StationLayout.TrialMin, b = StationLayout.TrialMax;
            Assert.Equal(a.X, f.Centre.X - f.HalfAlong, 2); Assert.Equal(b.X, f.Centre.X + f.HalfAlong, 2); Assert.InRange(f.Centre.Z - f.HalfBack - a.Z, 0f, 0.6f); Assert.Equal(b.Z, f.Centre.Z + f.HalfBack, 2);   // 贴墙那一边留半米
        }

        // TPL-R149、R165：一件一件领，订单的写法和造装备一样；防具一定是 A 档、词条随机，每一件都合规；再领一次不一样
        [Fact]
        public void ATrialPieceIsRolledLikeAForgedOneButAlwaysGradeA()
        {
            var r = MatchRuleSet.Create(StationLayout.Name);
            string[] orders = { "weapon:hammer", "helmet:-", "armor:mine-A", "gloves:smoke-B", "legs:station-A", "shoes:-", "necklace:trait:laser", "necklace:set:eye-B" };
            foreach (string order in orders)
            {
                var seen = new HashSet<string>();
                for (int seed = 1; seed <= 60; seed++)
                {
                    string text = GearForge.RollTrial(order, r.Equip, r.Growth, new Rng(seed));
                    var it = EquipRules.OneItem(text); var lo = new Loadout(); lo.Items[(int)it.Slot] = it;
                    Assert.Null(r.Equip.Check(lo, r.Growth));
                    if (it.Slot != Slot.Weapon && it.Slot != Slot.Necklace) Assert.Equal(0, it.Grade);
                    seen.Add(text);
                }
                if (order != "necklace:set:eye-B") Assert.True(seen.Count > 3, order + " rolls differently each time");
            }
            Assert.Throws<ArgumentException>(() => GearForge.RollTrial("spoon:-", r.Equip, r.Growth, new Rng(1)));
        }

        [Fact]
        public void TemporaryGearSitsInThePackIsNotYoursAndIsGoneOnceYouLeaveTheForge()
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            int a = s.JoinPlayer(0, 0); s.Step(); s.Step();
            int q = s.SlotOf[a]; var g = s.Rules.Growth; var e = s.Rules.Equip;
            var own = Loadout.Parse("weapon:rifle:2-1-0;sec:mine"); s.Wear(a, own);
            string helmet1 = "helmet:A:shield4+speed1:mine-A", helmet2 = "helmet:A:regen3+flight2:-", hammer = "weapon:hammer:0-2-1";
            foreach (string t in new[] { helmet1, helmet2, hammer }) Assert.False(s.Owns(a, t), t + " should not be in the test list for this test");
            string why;
            // 不在试验箱跟前：领不了、点不了等级
            Put(s, a, InHall); s.Step();
            Assert.False(s.AtTrialBox(a));
            Assert.Equal(WearResult.NotInFort, s.TryTrialPiece(a, helmet1, out why)); Assert.Contains("trial box", why);
            Assert.False(s.SetTrialRogue(a, new[] { 6, 6, 6 }, new[] { 5, 5, 5 }));
            Assert.Equal(0, s.TrialGearCount(a)); Assert.Equal(0, s.PackUsed(q));
            // 在试验箱跟前领一件：进背包（占一格），当场换到那个部位
            Put(s, a, AtBox); s.Step();
            Assert.True(s.AtTrialBox(a)); Assert.True(s.CanSwitchHere(a));
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, helmet1, out why)); Assert.Equal("", why);
            Assert.Equal(1, s.TrialGearCount(a)); Assert.Equal(1, s.PackUsed(q)); Assert.Equal(1, s.Pack[q][e.CatalogueIndex(helmet1)]); Assert.Equal(0, s.Bag[q][e.CatalogueIndex(helmet1)]);
            Assert.True(s.WearsTrialGear(a)); Assert.Equal(helmet1, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Helmet]));
            Assert.Equal("weapon:rifle:2-1-0", EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Weapon]));   // 别的部位没动
            // 同一个部位再领一件：两件都在背包里，身上换成新的这一件；主武器也能领
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, helmet2, out why));
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, hammer, out why));
            Assert.Equal(3, s.TrialGearCount(a)); Assert.Equal(3, s.PackUsed(q));
            Assert.Equal(helmet2, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Helmet])); Assert.Equal(hammer, EquipRules.TextOf(s.Worn[q].Items[(int)Slot.Weapon]));
            Assert.True(s.Owns(a, helmet1));   // 背包里的那一件还能换回来穿
            // 不是一件装备、不合规的：不发
            Assert.Equal(WearResult.Invalid, s.TryTrialPiece(a, "helmet:A:shield4+speed4:-", out why));
            Assert.Equal(WearResult.Invalid, s.TryTrialPiece(a, "sec:mine", out why));
            Assert.Equal(3, s.TrialGearCount(a));
            // 临时装备不是他的：放不进仓库（就是在储物箱跟前也不行——这里直接问模拟）、拆和卖拿不走；扔就是没了，不落到地上
            Assert.False(s.TakeGear(a, helmet1));
            s.SubmitMoveGear(a, e.CatalogueIndex(helmet1), false); s.Step();
            Assert.Equal(1, s.Pack[q][e.CatalogueIndex(helmet1)]); Assert.Equal(0, s.Bag[q][e.CatalogueIndex(helmet1)]);
            int drops = s.PickupCount;
            s.SubmitDropGear(a, e.CatalogueIndex(helmet2)); s.Step();                       // 身上穿着的唯一一件：不扔
            Assert.Equal(3, s.TrialGearCount(a));
            s.SubmitDropGear(a, e.CatalogueIndex(helmet1)); s.Step();                       // 没穿着的那一件：没了
            Assert.Equal(2, s.TrialGearCount(a)); Assert.Equal(drops, s.PickupCount); Assert.False(s.Owns(a, helmet1));
            // 手动点肉鸽等级：超过上限的按上限
            Assert.True(s.SetTrialRogue(a, new[] { 6, 3, 99 }, new[] { 5, 0, 99 }));
            Assert.Equal(6, s.RogMain[q][Rog.Range]); Assert.Equal(3, s.RogMain[q][Rog.Speed]); Assert.Equal(g.MainMax, s.RogMain[q][Rog.Track]);
            Assert.Equal(5, s.RogSec[q][Rog.Range]); Assert.Equal(0, s.RogSec[q][Rog.Speed]); Assert.Equal(g.SecMax, s.RogSec[q][Rog.Track]);
            Assert.Equal(3, s.E[a].M.RogSpeed);
            // 背包满了：领不了
            int room = e.PackSlots - s.PackUsed(q);
            for (int k = 0; k < room; k++) Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, "shoes:A:speed" + (1 + k % 4) + "+shield" + (4 - k % 4) + ":-", out why));
            Assert.Equal(WearResult.NotInFort, s.TryTrialPiece(a, helmet1, out why)); Assert.Contains("pack is full", why);
            // 走进试验区、在房间里走动：都还在
            Put(s, a, StationLayout.TrialCentre); s.Step(); s.Step();
            Assert.True(s.WearsTrialGear(a)); Assert.Equal(e.PackSlots, s.PackUsed(q));
            // 就算一步到了公共大厅的储物箱跟前、当场要把它放进仓库：放不进去（TPL-R165“临时装备不许放入仓库”），这一步过完它也没了
            { int box = Array.FindIndex(StationProps.All, x => x.Use == StationUse.Storage); var c = StationProps.All[box].Centre; Put(s, a, new Vec2(c.X + StationProps.All[box].HalfAlong + 1.5f, c.Z)); }
            s.SubmitMoveGear(a, e.CatalogueIndex(helmet2), false); s.Step();
            Assert.Equal(0, s.Bag[q][e.CatalogueIndex(helmet2)]);
            // 离开装备制造中心：背包里的临时装备都没了，换回自己那一身，肉鸽等级回到装备自带的
            Assert.False(s.WearsTrialGear(a)); Assert.Equal(0, s.TrialGearCount(a)); Assert.Equal(0, s.PackUsed(q));
            Assert.Equal(own.ToString(), s.Worn[q].ToString());
            Assert.Equal(2, s.RogMain[q][Rog.Range]); Assert.Equal(1, s.RogMain[q][Rog.Speed]); Assert.Equal(0, s.RogMain[q][Rog.Track]); Assert.Equal(0, s.RogSec[q][Rog.Range]);
            Assert.False(s.Owns(a, helmet2)); Assert.False(s.Owns(a, hammer));
            // 只点了等级、没领装备的：离开以后等级也回去
            Put(s, a, AtBox); s.Step();
            Assert.True(s.SetTrialRogue(a, new[] { 6, 6, 6 }, new[] { 5, 5, 5 }));
            Put(s, a, InHall); s.Step();
            Assert.Equal(2, s.RogMain[q][Rog.Range]); Assert.Equal(own.ToString(), s.Worn[q].ToString());
            // 领一整身（收藏的那一身）：自己没有的那几件是临时的、进背包，自己有的穿自己的；换上以后整身不合规的一件留在背包里、不换
            Put(s, a, AtBox); s.Step();
            Assert.True(s.Owns(a, "weapon:rifle:1-0-0"));
            var kit = Loadout.Parse("weapon:rifle:1-0-0;" + helmet1 + ";armor:A:shield4+speed1:mine-A;sec:mine");
            Assert.Equal(WearResult.Ok, s.TryTrialKit(a, kit, out why));
            Assert.Equal(kit.ToString(), s.Worn[q].ToString()); Assert.Equal(2, s.TrialGearCount(a));   // 头盔、护甲是临时的；步枪是他自己的
            // 超过上限就超过上限（TPL-R166）：护盾上限合计 12、超了 10，照样换上；实际按 10 算，界面上写 12/10
            Assert.Equal(WearResult.Ok, s.TryTrialPiece(a, "gloves:A:shield4+speed1:-", out why)); Assert.Equal("", why);
            Assert.NotNull(s.Worn[q].Items[(int)Slot.Gloves]); Assert.Equal(3, s.TrialGearCount(a));
            Assert.Equal(12, e.Totals(s.Worn[q])[Attr.Shield]); Assert.Equal(e.AttrMax, s.AttrOf(a, Attr.Shield)); Assert.Equal(3, s.AttrOf(a, Attr.Speed));
            Assert.NotNull(e.Check(s.Worn[q], g)); Assert.Null(e.Check(s.Worn[q], g, true));   // 平常的规矩不认这一身；带着临时装备才放行
            var over = Loadout.Parse(s.Worn[q].ToString());
            Assert.Equal(WearResult.Ok, s.TryWear(a, over, out why));                           // 自己在装备界面里换成这一身（带着临时装备）：也行
            // 一身都是自己的装备，超上限还是不行
            var mineOver = Loadout.Parse("weapon:rifle:1-0-0;helmet:A:shield4+regen1:-;armor:A:shield4+regen1:-;gloves:A:shield4+regen1:-;sec:mine");
            Assert.Equal(WearResult.Invalid, s.TryWear(a, mineOver, out why)); Assert.Contains("at most", why);
            // 走出房间：换回自己那一身，属性回到不超的
            Put(s, a, InHall); s.Step();
            Assert.Equal(own.ToString(), s.Worn[q].ToString()); Assert.Equal(0, s.AttrOf(a, Attr.Shield));
            Put(s, a, AtBox); s.Step();
            Assert.Equal(WearResult.Invalid, s.TryTrialKit(a, Loadout.Parse("sec:mine"), out why));
        }

        sealed class Pipe : IOutbox { public ClientCore Core = new ClientCore(); public void Send(byte[] data, int len) { Core.OnMessage(data, len, 0); } }

        // 宿主：领的这一身不存成他的（LoadoutChanged 不响）；带着临时装备自己换装也不存；走出房间以后客户端收到换回来的那一身
        [Fact]
        public void TheHostNeverSavesALoadoutThatHoldsTemporaryGear()
        {
            var rules = MatchRuleSet.Create(StationLayout.Name);
            var host = new ArenaHost(rules, 0);
            var p = new Pipe(); int id = host.Connect(p); var buf = new byte[4096];
            var saved = new List<string>();
            host.LoadoutChanged = (who, text) => saved.Add(text);
            const string mine = "weapon:rifle:1-0-0", spare = "helmet:A:shield4+speed1:-";
            host.SetOwnedGear(id, new[] { mine, spare });
            host.SetSavedLoadout(id, mine + ";sec:mine");
            host.Receive(id, buf, p.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "a"), 0);
            int e = host.GetSession(id).Entity; double now = 0;
            Action tick = () => { now += 1000.0 / rules.TickHz; host.Tick(now); };
            string own = p.Core.Worn;
            Assert.Equal(mine + ";sec:mine", own);
            Put(host.Sim, e, AtBox); tick();
            var kit = Loadout.Parse("weapon:sword:1-0-0;helmet:A:regen3+flight2:smoke-A;armor:A:shield4+speed1:smoke-A;sec:smoke");
            string why;
            Assert.Equal(WearResult.Ok, host.TakeTrialGear(id, null, kit, now, out why));   // 一整身（收藏的那一身）
            Assert.Equal(kit.ToString(), p.Core.Worn); Assert.Equal(kit.ToString(), host.WornText(id));
            Assert.Empty(saved);
            Assert.Equal(WearResult.Ok, host.TakeTrialGear(id, "gloves:A:regen2+flight3:-", null, now, out why));   // 再单领一件
            tick();
            Assert.Contains("gloves:A:regen2+flight3:-", p.Core.PackGear); Assert.Contains("gloves:A:regen2+flight3:-", p.Core.Worn);
            // 客户端知道背包里哪几件是临时的（v132；界面上要标出来，TPL-R166）
            Assert.Equal(p.Core.PackGear.Length, p.Core.PackTemp.Length); Assert.Equal(4, p.Core.PackGear.Length);   // 单手剑、头盔、护甲、手套
            foreach (bool temp in p.Core.PackTemp) Assert.True(temp);
            Assert.Empty(saved);
            kit = Loadout.Parse(p.Core.Worn);
            // 客户端自己换装：把自己的那顶头盔换上、别的还是临时的——还是不存
            var mixed = Loadout.Parse(kit.ToString()); mixed.Items[(int)Slot.Helmet] = EquipRules.OneItem(spare);
            if (rules.Equip.Check(mixed, rules.Growth) == null)
            {
                host.Receive(id, buf, p.Core.WriteWear(buf, mixed.ToString()), now); tick();
                Assert.Equal(WearResult.Ok, p.Core.GearResult); Assert.Equal(mixed.ToString(), p.Core.Worn);
                Assert.Empty(saved);
            }
            Assert.True(host.SetTrialRogue(id, new[] { 6, 6, 6 }, new[] { 5, 5, 5 }));
            // 走出装备制造中心：客户端看到换回了自己那一身；存着的还是自己那一身（没被改过）
            Put(host.Sim, e, InHall); tick(); tick();
            Assert.Equal(own, p.Core.Worn); Assert.Empty(saved);
            Assert.DoesNotContain(EquipRules.TextOf(kit.Items[(int)Slot.Armor]), p.Core.Inventory); Assert.Empty(p.Core.PackGear);
            // 不在站里的连接、没入场的连接
            Assert.Equal(WearResult.NotInMatch, host.TakeTrialGear(id + 99, null, kit, now, out why)); Assert.Null(host.WornText(id + 99)); Assert.False(host.SetTrialRogue(id + 99, new[] { 1, 1, 1 }, new[] { 1, 1, 1 }));
        }
    }
}
