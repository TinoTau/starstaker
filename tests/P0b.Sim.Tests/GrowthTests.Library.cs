// 每个人自己的装备库（设计文档 V0.27.6 第一百六十九节；TPL-R148、R150、R151）：清单之外的装备（玩家自己造的，词条随机）进得了对局的装备表；
// 进对局只带身上穿的，别的在仓库里——只有储物箱跟前拿得出来；在野外能扔的只有背包里的；别人的客户端认得落在地上的清单之外的装备。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class GrowthTests
    {
        const string Crafted = "helmet:B:regen1+flight3:-";   // 清单上没有的一件（清单里 B 档的散件是 regen4）

        [Fact]
        public void TheGearCountGrowsWithTheTableAndKeepsItsTotal()
        {
            var c = new GearCount();
            Assert.Equal(0, c[500]); Assert.Equal(0, c.Total); Assert.Equal(0, c.Length);
            c[7]++; c[7]++; c[2] = 3;
            Assert.Equal(2, c[7]); Assert.Equal(3, c[2]); Assert.Equal(5, c.Total); Assert.Equal(8, c.Length);
            c[7]--; Assert.Equal(4, c.Total);
            c.Clear(); Assert.Equal(0, c[7]); Assert.Equal(0, c.Total);
        }

        [Fact]
        public void AnItemOutsideTheListJoinsTheTableOnceAndMustBeExactlyOneItem()
        {
            var e = new EquipRules();
            int list = e.Catalogue.Length;
            Assert.Equal(list, e.ListCount); Assert.Equal(-1, e.CatalogueIndex(Crafted));
            Assert.Equal(list, e.AddItem(Crafted)); Assert.Equal(list, e.AddItem(Crafted));            // 第二次是同一个序号
            Assert.Equal(list + 1, e.Catalogue.Length); Assert.Equal(list, e.ListCount);
            Assert.Equal(3, e.AddItem(e.Catalogue[3])); Assert.Equal(list + 1, e.Catalogue.Length);   // 清单上的不会再加一遍
            Assert.Equal(e.GearRarity(list), EquipRules.RarityOf(Crafted)); Assert.Equal(1, EquipRules.RarityOf(Crafted));   // B 档散件
            foreach (string bad in new[] { "sec:mine", Crafted + ";weapon:rifle:1-0-0", Crafted + ";", Crafted + ";sec:none", "" })
                Assert.Throws<ArgumentException>(() => e.AddItem(bad));
            Assert.Equal(list + 1, e.Catalogue.Length);
        }

        [Fact]
        public void TheTestKitIsASmallLegalSetFromTheList()
        {
            // TPL-R153：“够测试对局就可以了，不要弄那么多占位装备”——五种主武器各一把，一套三角雷 A 套的五件防具和套装项链
            var e = new EquipRules(); var g = new GrowthRules();
            string[] kit = EquipRules.TestKit();
            Assert.Equal(11, kit.Length); Assert.Equal(11, new HashSet<string>(kit).Count);
            int weapons = 0; var worn = new Loadout { Secondary = (int)SecondaryKind.Mine };
            foreach (string text in kit)
            {
                Assert.True(e.CatalogueIndex(text) >= 0, text + " is not on the list");
                var it = EquipRules.OneItem(text);
                if (it.Slot == Slot.Weapon) weapons++; else worn.Items[(int)it.Slot] = it;
            }
            Assert.Equal(MatchRuleSet.PlayerUnits.Length, weapons);
            worn.Items[(int)Slot.Weapon] = EquipRules.OneItem(kit[0]);
            Assert.Null(e.Check(worn, g));                                   // 整套穿得上
            int a, b; e.SetPieces(worn, worn.Secondary, out a, out b);
            Assert.Equal(e.SetPiecesMax, a); Assert.Equal(0, b);             // 是一整套 A 套
        }

        [Fact]
        public void APlayerEntersWithOnlyTheirOwnGearAndTheStorageStaysAtTheBox()
        {
            Log log; int p;
            var r = Rules();
            r.Pve.Party = 2;
            var s = Start(r, out log, out p);
            int other = s.JoinPlayer(r.Pve.Defenders, Rifle);
            s.Step();
            int q = s.SlotOf[p], q2 = s.SlotOf[other], list = r.Equip.ListCount;
            const string weapon = "weapon:rifle:0-1-0";
            s.Wear(p, Loadout.Parse(weapon));
            // 没交自己那份的（测试、代打）：仓库里是整张清单。交了的：只有他自己的那几件，清单之外的加进这一局的装备表
            Assert.Equal(1, s.Bag[q][0]); Assert.Equal(list, s.Bag[q].Total);
            s.SetOwned(p, new[] { Crafted, Crafted });
            int item = r.Equip.CatalogueIndex(Crafted);
            Assert.Equal(list, item); Assert.Equal(2, s.Bag[q][item]); Assert.Equal(2, s.Bag[q].Total); Assert.Equal(0, s.Bag[q][0]);
            Assert.True(s.Owns(p, Crafted)); Assert.False(s.Owns(p, "helmet:A:shield4+speed1:-"));
            Assert.Equal(list, s.Bag[q2].Total);                                     // 别人的仓库不受影响
            // 身上穿着而他没有的主武器、他又一把主武器都没有（第一次来）：发第一次来的那一把，只发一次（审查 X1：原来是穿着什么补什么）
            Assert.Equal(new[] { r.Equip.FirstLoadout }, s.FitWornToOwned(p).ToArray()); Assert.Empty(s.FitWornToOwned(p)); Assert.Equal(3, s.Bag[q].Total);
            s.GiveGear(p, weapon);
            // 穿得上，词条生效
            s.Wear(p, Loadout.Parse(weapon + ";" + Crafted));
            Assert.Equal(3, s.E[p].M.Flight); Assert.Equal(1, s.Attrs[q][Attr.Regen]);
            // 在野外：仓库里的拿不出来、扔不掉
            Vec2 box = s.Terrain.HasCommandRoom ? s.Terrain.CommandBox(0) : s.Terrain.FortCentre;
            Put(s, p, s.Terrain.FortCentre.X + s.Terrain.FortHalf + 15f, s.Terrain.FortCentre.Z);
            Assert.False(s.CanSwitchHere(p));
            s.SubmitMoveGear(p, item, true); s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(2, s.Bag[q][item]); Assert.Equal(0, s.Pack[q][item]); Assert.Equal(0, s.PickupCount);
            // 回到能换装的地方：拿一件进背包（占一格）；穿着的那一件拿不了
            Put(s, p, box.X, box.Z);
            Assert.True(s.CanSwitchHere(p));
            s.SubmitMoveGear(p, item, true); s.Step();
            Assert.Equal(1, s.Bag[q][item]); Assert.Equal(1, s.Pack[q][item]); Assert.Equal(1, s.PackUsed(q));
            s.SubmitMoveGear(p, item, true); s.Step();
            Assert.Equal(1, s.Bag[q][item]); Assert.Equal(1, s.Pack[q][item]);
            // 人在场时要从他的装备库里拿掉一件（拆了）：仓库里有多余的才拿得掉；只剩身上穿着的那一件、或者带在背包里的，拿不掉
            Assert.False(s.TakeGear(p, Crafted)); Assert.Equal(1, s.Bag[q][item]);            // 仓库里那一件正穿着，另一件在背包里
            s.GiveGear(p, Crafted); Assert.Equal(2, s.Bag[q][item]);
            Assert.True(s.TakeGear(p, Crafted)); Assert.Equal(1, s.Bag[q][item]); Assert.False(s.TakeGear(p, Crafted));
            Assert.False(s.TakeGear(p, "helmet:A:shield4+speed1:-"));                         // 他没有的
            // 带到野外扔下，别人捡走：进他的背包；他回到储物箱跟前才放得进仓库
            Put(s, p, s.Terrain.FortCentre.X + s.Terrain.FortHalf + 15f, s.Terrain.FortCentre.Z);
            s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(0, s.Pack[q][item]); Assert.Equal(1, s.Bag[q][item]); Assert.Equal(1, s.PickupCount); Assert.Equal(item, s.Pickups[0].Item);
            Put(s, p, box.X, box.Z);
            Put(s, other, s.Pickups[0].Pos.X, s.Pickups[0].Pos.Z);
            s.Step(); s.Step();
            Assert.Equal(0, s.PickupCount); Assert.Equal(1, s.Pack[q2][item]); Assert.True(s.Owns(other, Crafted));
            s.SubmitMoveGear(other, item, false); s.Step();
            Assert.Equal(1, s.Pack[q2][item]); Assert.Equal(0, s.Bag[q2][item]);     // 在野外放不回去
            Put(s, other, box.X, box.Z);
            s.SubmitMoveGear(other, item, false); s.Step();
            Assert.Equal(0, s.Pack[q2][item]); Assert.Equal(1, s.Bag[q2][item]); Assert.Equal(0, s.PackUsed(q2));
        }

        [Fact]
        public void TheServerHandsEachPlayerTheirOwnGearAndOtherClientsLearnWhatLiesOnTheGround()
        {
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 3, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 0);
            var a = new GearPipe(); var b = new GearPipe(); var c = new GearPipe();
            int ida = host.Connect(a), idb = host.Connect(b);
            var buf = new byte[1024];
            var moved = new List<string>();
            host.GearChanged = (id, text, delta) => moved.Add(id + (delta > 0 ? "+" : "-") + text);
            const string sword = "weapon:sword:1-0-0";
            // 交进去的每一件都得是一件合规的装备
            Assert.Throws<ArgumentException>(() => host.SetOwnedGear(ida, new[] { "helmet:A:speed4+shield4:-" }));
            Assert.Throws<ArgumentException>(() => host.SetOwnedGear(ida, new[] { Crafted + ";" + sword }));
            host.SetOwnedGear(ida, new[] { Crafted });
            host.Receive(ida, buf, a.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "a"), 0);
            host.Receive(idb, buf, b.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "b"), 0);
            int ea = host.GetSession(ida).Entity, eb = host.GetSession(idb).Entity;
            int list = rules.Equip.ListCount, item = rules.Equip.CatalogueIndex(Crafted);
            // 甲：仓库里只有他自己的那一件，加上身上那把第一次来的单手剑（服务器被告知多了这一件）；乙没交，是整张清单
            Assert.Equal(list, item);
            Assert.Equal(new[] { sword, Crafted }, a.Core.Inventory); Assert.Equal(new[] { ida + "+" + sword }, moved.ToArray());
            Assert.Equal(list, b.Core.Inventory.Length);
            Assert.Null(b.Core.GearText(item)); Assert.Equal(rules.Equip.Catalogue[5], b.Core.GearText(5));
            // 甲在储物箱跟前把它拿进背包、扔下：甲少一件；乙的客户端这才知道那个序号是什么
            Put(host.Sim, ea, host.Sim.Terrain.CommandBox(0).X, host.Sim.Terrain.CommandBox(0).Z);
            host.Receive(ida, buf, a.Core.WriteMoveGear(buf, Crafted, true), 0);
            host.Receive(ida, buf, a.Core.WriteDropGear(buf, Crafted), 0);
            for (int k = 1; k <= 10; k++) host.Tick(k * 1000.0 / rules.TickHz);
            Assert.Equal(new[] { ida + "+" + sword, ida + "-" + Crafted }, moved.ToArray());
            Assert.Equal(new[] { sword }, a.Core.Inventory); Assert.Empty(a.Core.PackGear);
            Assert.Equal(Crafted, b.Core.GearText(item));
            bool seen = false;
            for (int k = 0; k < b.Core.Growth.Pickups; k++) seen |= b.Core.Growth.PickupDim[k] == Pickup.Gear && b.Core.Growth.PickupExtra[k] == item;
            Assert.True(seen, "the crafted item is not among the pickups the other client sees");
            // 中途进来的丙：定义补给他
            int idc = host.Connect(c);
            host.Receive(idc, buf, c.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "c"), 0);
            Assert.Equal(Crafted, c.Core.GearText(item));
            // 乙走过去捡起来：乙多一件，在他的背包里
            Vec2 at = new Vec2(0f, 0f);
            for (int k = 0; k < host.Sim.PickupCount; k++) if (host.Sim.Pickups[k].Dim == Pickup.Gear) at = host.Sim.Pickups[k].Pos;
            Put(host.Sim, ea, at.X + 30f, at.Z);
            Put(host.Sim, eb, at.X, at.Z);
            for (int k = 11; k <= 20; k++) host.Tick(k * 1000.0 / rules.TickHz);
            Assert.Equal(new[] { ida + "+" + sword, ida + "-" + Crafted, idb + "+" + Crafted }, moved.ToArray());
            Assert.Equal(new[] { Crafted }, b.Core.PackGear); Assert.Contains(Crafted, b.Core.Inventory); Assert.Equal(list + 1, b.Core.Inventory.Length);
            // 甲那份装备的名单跟着改了：重开一局再进场，仓库里没有那一件
            Assert.Equal(new[] { sword }, host.GetSession(ida).Owned.ToArray());
        }
    }
}
