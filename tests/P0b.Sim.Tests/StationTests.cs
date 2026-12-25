// 星系空间站（V0.27.5）的测试：布局的数、墙与门洞、两圈之间的通道、绕一圈回到原地、全站谁也伤不到谁。
using System;
using System.Linq;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class StationTests
    {
        static uint seq = 1;

        static Simulation Open(out int a, out int b)
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            a = s.JoinPlayer(0, 0); b = s.JoinPlayer(0, 0);
            s.Step(); s.Step();
            return s;
        }

        static void Walk(Simulation s, int e, Vec2 dir, int ticks)
        {
            for (int k = 0; k < ticks; k++) { s.SubmitInput(e, InputCmd.From(dir, 0f, 0, 0f), seq++, 0, -1f); s.Step(); }
        }

        // STN-R02、R05、R18、R58：两圈各五间；每间放得下八角笼（48 米）；第一圈是机库、公共大厅、内部世界安保测试房间、蓝图试验场、指挥室；
        // 第二圈正对着的依次是银行、休闲街、装备制造中心、机器人制造中心、拍卖行（拍卖行对着指挥室）
        [Fact]
        public void TwoRingsOfFiveRoomsEachBigEnoughForTheOctagon()
        {
            float cage = StationLayout.CageSize;
            Assert.True(StationLayout.RoomLen >= cage + 10f && StationLayout.RingWidth >= cage + 10f);
            var first = new[] { StationRoomKind.Hangar, StationRoomKind.Hall, StationRoomKind.Security, StationRoomKind.Blueprint, StationRoomKind.Bridge };
            var second = new[] { StationRoomKind.Bank, StationRoomKind.Leisure, StationRoomKind.Forge, StationRoomKind.RobotWorks, StationRoomKind.Auction };
            for (int k = 0; k < 5; k++) { Assert.Equal(first[k], StationLayout.KindOf(0, k)); Assert.Equal(second[k], StationLayout.KindOf(1, k)); }
            Assert.Equal(StationRoomKind.Hangar, StationLayout.KindOf(0, 5));   // 首尾相接：指挥室的隔壁是机库
            Assert.Equal(StationRoomKind.Auction, StationLayout.KindOf(1, -1));  // 机器人制造中心隔壁是拍卖行，拍卖行隔壁是银行
            int ring, room;
            Assert.True(StationLayout.RoomAt(StationLayout.Centre(1, 3), out ring, out room)); Assert.Equal(1, ring); Assert.Equal(3, room);
            Assert.False(StationLayout.RoomAt(new Vec2(StationLayout.RoomLen * 0.5f, StationLayout.RingMax(0) + 1f), out ring, out room));   // 两圈之间的通道里
            var r = MatchRuleSet.Create(StationLayout.Name);
            Assert.Equal(StationLayout.Circ, r.ShellCirc); Assert.Equal(StationLayout.Width, r.ShellWidth); Assert.Equal(StationLayout.Ceiling, r.Ceiling);
        }

        // STN-R01、R30：进站出现在指挥室；穿过门洞走到隔壁的公共大厅；不对着门洞的地方被隔墙挡住；沿着圆环一直走会绕回来
        [Fact]
        public void PlayersArriveInTheBridgeAndWalkFromRoomToRoomThroughTheDoorways()
        {
            int a, b; var s = Open(out a, out b);
            int ring, room;
            Assert.True(StationLayout.RoomAt(s.E[a].M.Pos, out ring, out room));
            Assert.Equal(StationRoomKind.Bridge, StationLayout.KindOf(ring, room));   // STN-R30：进入游戏直接出现在指挥室
            float mid = StationLayout.RingWidth * 0.5f;
            // 对着门洞（圆环宽度的正中）往前走：进了公共大厅
            s.E[a].M.Pos = new Vec2(StationLayout.RoomLen - 10f, mid);
            Walk(s, a, new Vec2(1, 0), 120);
            Assert.True(StationLayout.RoomAt(s.E[a].M.Pos, out ring, out room));
            Assert.Equal(StationRoomKind.Hall, StationLayout.KindOf(ring, room));
            // 不对着门洞：被隔墙挡在机库里
            s.E[b].M.Pos = new Vec2(StationLayout.RoomLen - 10f, 10f);
            Walk(s, b, new Vec2(1, 0), 120);
            Assert.True(s.E[b].M.Pos.X < StationLayout.RoomLen - 0.3f, "walked through the partition wall");
            // 绕一圈：从机库往回走（X 减小），穿过门洞到了第五间（指挥室）
            s.E[b].M.Pos = new Vec2(10f, mid);
            Walk(s, b, new Vec2(-1, 0), 120);
            Assert.True(StationLayout.RoomAt(s.E[b].M.Pos, out ring, out room));
            Assert.Equal(StationRoomKind.Bridge, StationLayout.KindOf(ring, room));
        }

        // STN-R18、R58：两个圆环之间只有通道走得过去——从内部世界安保测试房间正中往第二圈走，到了装备制造中心；偏开通道的地方被挡住
        [Fact]
        public void TheSecondRingIsReachedOnlyThroughTheConnectingPassages()
        {
            int a, b; var s = Open(out a, out b);
            var from = StationLayout.Centre(0, 2);
            s.E[a].M.Pos = new Vec2(from.X, StationLayout.RingMax(0) - 6f);
            Walk(s, a, new Vec2(0, 1), 150);
            int ring, room;
            Assert.True(StationLayout.RoomAt(s.E[a].M.Pos, out ring, out room));
            Assert.Equal(1, ring); Assert.Equal(StationRoomKind.Forge, StationLayout.KindOf(ring, room));
            s.E[b].M.Pos = new Vec2(from.X + 20f, StationLayout.RingMax(0) - 6f);
            Walk(s, b, new Vec2(0, 1), 150);
            Assert.True(s.E[b].M.Pos.Z < StationLayout.RingMax(0), "walked through the wall between the rings");
        }

        // STN-R16：全站是安全区——站里的人互相伤不到
        [Fact]
        public void NobodyCanBeHurtAnywhereInTheStation()
        {
            int a, b; var s = Open(out a, out b);
            s.E[a].M.SafeLeft = 0; s.E[b].M.SafeLeft = 0;
            float before = s.E[b].Shield;
            s.Damage(a, s.E[a].Faction, 0, b, s.Rules.Weapons[MatchRuleSet.WeaponRifle], 50f, 0, 0, -1);
            Assert.Equal(before, s.E[b].Shield);
            Assert.False(s.Rules.IsHostile(s.E[a].Faction, s.E[b].Faction));
        }

        // STN-R03、R09、R10、R14、R18：每间有功能的房里都摆了东西；机库停着不少于三艘运输船、挡人的东西占地不到一成（空旷）；
        // 每件都在自己那间房里；门洞、通道、进站的地方没有被摆设堵住
        [Fact]
        public void EveryWorkingRoomIsFurnishedAndNothingBlocksTheDoorways()
        {
            var per = new System.Collections.Generic.Dictionary<StationRoomKind, int>();
            int ships = 0; float hangarSolid = 0f;
            foreach (var p in StationProps.All)
            {
                var kind = StationLayout.KindOf(p.Ring, p.Room);
                int n; per.TryGetValue(kind, out n); per[kind] = n + 1;
                if (p.Use == StationUse.Ship) { ships++; Assert.True(p.Functional && p.Solid); }
                if (kind == StationRoomKind.Hangar && p.Solid) hangarSolid += 4f * p.HalfAlong * p.HalfBack;
                Assert.True(Math.Abs(p.Along) + p.HalfAlong <= StationLayout.RoomLen * 0.5f - 1f, p.Name + " sticks out of its room along the ring");
                Assert.True(Math.Abs(p.Back) + p.HalfBack <= StationLayout.RingWidth * 0.5f - 0.5f, p.Name + " sticks out of its room across the ring");
                if (p.Use != StationUse.None) Assert.True(p.Functional, p.Name);
            }
            foreach (var kind in new[] { StationRoomKind.Hangar, StationRoomKind.Hall, StationRoomKind.Bank, StationRoomKind.Auction, StationRoomKind.Bridge, StationRoomKind.Forge, StationRoomKind.RobotWorks })
                Assert.True(per.ContainsKey(kind) && per[kind] >= 6, kind + " is not furnished");
            Assert.True(ships >= 3, "the hangar should hold several transport ships");
            Assert.True(hangarSolid < 0.1f * StationLayout.RoomLen * StationLayout.RingWidth, "the hangar is not spacious");
            // 路都通：每间房里，从一道门洞到另一道门洞的那条线、从房间正中到通往另一圈的通道的那条线，都没有被堵
            var t = new Simulation(MatchRuleSet.Create(StationLayout.Name)).Terrain;
            for (int ring = 0; ring < StationLayout.Rings; ring++)
                for (int k = 0; k < StationLayout.RoomsPerRing; k++)
                {
                    var c = StationLayout.Centre(ring, k);
                    // 公共大厅：门洞正对着笼子的红门、蓝门，笼子里面有掩体（MAP-01），所以这一间只量门洞到笼门的那两段
                    bool hall = StationLayout.KindOf(ring, k) == StationRoomKind.Hall;
                    for (float d = -StationLayout.RoomLen * 0.5f; d <= StationLayout.RoomLen * 0.5f; d += 1f) if (!hall || Math.Abs(d) > StationLayout.CageSize * 0.5f) Assert.False(t.CircleBlocked(Terrain.MainRoom, c.X + d, c.Z, 0.4f), "door lane blocked in ring " + ring + " room " + k);
                    // 门洞正对着的那一段（门洞有多宽就多宽）往房间里 12 米都不能有摆设：不然一进门就被堵住（r506：拍卖行的询价柜台堵过）
                    foreach (float side in new[] { -1f, 1f })
                        for (float d = 1f; d <= 12f; d += 1f)
                            for (float z = -StationLayout.DoorHalf + 0.5f; z <= StationLayout.DoorHalf - 0.5f; z += 1f)
                                Assert.False(t.CircleBlocked(Terrain.MainRoom, c.X + side * (StationLayout.RoomLen * 0.5f - 2f - d), c.Z + z, 0.4f), "something stands in front of a doorway in ring " + ring + " room " + k);
                    float toOther = ring == 0 ? 1f : -1f;
                    // 公共大厅的正中是八角笼（STN-R15）：那一间从笼子的围栏外面量起
                    float from = StationLayout.KindOf(ring, k) == StationRoomKind.Hall ? StationLayout.CageSize * 0.5f + 1.5f : 0f;
                    for (float d = from; d <= StationLayout.RingWidth * 0.5f + StationLayout.Gap * 0.5f; d += 1f) Assert.False(t.CircleBlocked(Terrain.MainRoom, c.X, c.Z + d * toOther, 0.4f), "passage lane blocked in ring " + ring + " room " + k);
                }
            Assert.False(t.CircleBlocked(Terrain.MainRoom, StationLayout.Arrival.X, StationLayout.Arrival.Z, 1f));
        }

        // STN-R06：走到运输船跟前才够得着它；挡人的摆设走不进去
        [Fact]
        public void TheTransportShipsAreSolidAndUsableOnlyFromCloseBy()
        {
            int a, b; var s = Open(out a, out b);
            int ship = Array.FindIndex(StationProps.All, p => p.Use == StationUse.Ship);
            var c = StationProps.All[ship].Centre; float edge = StationProps.All[ship].HalfBack;
            Assert.Equal(-1, StationProps.UsableNear(StationLayout.Arrival, 3f));                       // 进站的地方不挨着任何功能物件
            Assert.Equal(ship, StationProps.UsableNear(new Vec2(c.X, c.Z + edge + 2f), 3f));            // 走到船边 2 米
            // 朝着船走：停在船外面
            s.E[a].M.Pos = new Vec2(c.X, c.Z + edge + 6f);
            Walk(s, a, new Vec2(0, -1), 90);
            Assert.True(s.E[a].M.Pos.Z >= c.Z + edge - 0.1f, "walked into the transport ship");
            Assert.Equal(ship, StationProps.UsableNear(s.E[a].M.Pos, 3f));
        }

        // TPL-R136、R137：机器人制造中心里有一只制造箱、一只空的运兵舱（各一件、固定的功能物件）；公共大厅的储物箱还是只有那一只；
        // 站在装配架、制造箱、运兵舱哪一件跟前，够着的就是哪一件（按交互键不会开错界面）
        [Fact]
        public void TheRobotWorksHoldsARobotBoxAndAnEmptyDropPodAndTheHallKeepsItsOneStorageBox()
        {
            int box = 0, pod = 0, storage = 0;
            foreach (var p in StationProps.All)
            {
                var kind = StationLayout.KindOf(p.Ring, p.Room);
                if (p.Use == StationUse.RobotBox) { box++; Assert.Equal(StationRoomKind.RobotWorks, kind); Assert.True(p.Functional && p.Solid); }
                if (p.Use == StationUse.PodBay) { pod++; Assert.Equal(StationRoomKind.RobotWorks, kind); Assert.True(p.Functional && p.Solid); }
                if (p.Use == StationUse.Storage) { storage++; Assert.Equal(StationRoomKind.Hall, kind); }
            }
            Assert.Equal(1, box); Assert.Equal(1, pod); Assert.Equal(1, storage);
            foreach (var use in new[] { StationUse.RobotWorks, StationUse.RobotBox, StationUse.PodBay })
            {
                int i = Array.FindIndex(StationProps.All, p => p.Use == use);
                var c = StationProps.All[i].Centre;
                var at = new Vec2(c.X, c.Z - StationProps.All[i].HalfBack - 1f);   // 朝房间正中那一侧、离它的边 1 米
                Assert.Equal(i, StationProps.UsableNear(at, StationProps.Reach));
                Assert.True(new Simulation(MatchRuleSet.Create(StationLayout.Name)).Terrain.CircleBlocked(Terrain.MainRoom, c.X, c.Z, 0.4f), StationProps.All[i].Name + " should block the way");
            }
        }

        // TPL-R140、R141：三间新房间里各有能用的东西——蓝图试验场一台试验台（蓝图台和旧编辑器一起拿走了，STN-R156）；
        // 内部世界安保测试房间一台操作台；休闲街一道入口。都是固定的功能物件、挡人
        [Fact]
        public void TheThreeNewRoomsHoldTheirWorkingObjects()
        {
            var want = new[] { StationUse.BlueprintTest, StationUse.Challenge, StationUse.Leisure };
            var where = new[] { StationRoomKind.Blueprint, StationRoomKind.Security, StationRoomKind.Leisure };
            for (int w = 0; w < want.Length; w++)
            {
                int n = 0;
                foreach (var p in StationProps.All)
                    if (p.Use == want[w]) { n++; Assert.Equal(where[w], StationLayout.KindOf(p.Ring, p.Room)); Assert.True(p.Functional && p.Solid); }
                Assert.Equal(1, n);
            }
            var lab = StationProps.All.Where(p => p.Use != StationUse.None && StationLayout.KindOf(p.Ring, p.Room) == StationRoomKind.Blueprint).Select(p => p.Use).OrderBy(u => u); Assert.Equal(new[] { StationUse.BlueprintTest, StationUse.Assembly }, lab);   // 试验场里能用的只剩试验台和拼装台
        }

        // STN-R145：“一个操作台，中间是建造区，和建筑载具的建造区一样”——两间房各一块拼装台，一样大、在房间里一样的位置；安保测试房间里能用的就是台子和操作台；
        // 站在各自跟前够得着的就是它，中间走得过去；两圈走通、门洞走得过去由别的测试管
        [Fact]
        public void TheSecurityRoomHasOneConsoleAndABuildingPadJustLikeTheProvingGrounds()
        {
            var pads = StationProps.All.Where(p => p.Use == StationUse.Assembly).ToArray(); Assert.Equal(2, pads.Length);
            var lab = pads.Single(p => StationLayout.KindOf(p.Ring, p.Room) == StationRoomKind.Blueprint); var sec = pads.Single(p => StationLayout.KindOf(p.Ring, p.Room) == StationRoomKind.Security);
            Assert.Equal((lab.Along, lab.Back, lab.HalfAlong, lab.HalfBack, lab.Height), (sec.Along, sec.Back, sec.HalfAlong, sec.HalfBack, sec.Height)); Assert.True(sec.Functional && sec.Solid);
            var use = StationProps.All.Where(p => p.Use != StationUse.None && StationLayout.KindOf(p.Ring, p.Room) == StationRoomKind.Security).Select(p => p.Use).OrderBy(u => u); Assert.Equal(new[] { StationUse.Challenge, StationUse.Assembly }, use);
            Assert.Equal(sec.Centre, AssemblyPad.Levels.Centre); Assert.Equal(lab.Centre, AssemblyPad.Lab.Centre); Assert.Equal(sec.HalfAlong, AssemblyPad.Levels.Half); Assert.True(AssemblyPad.Levels.Lab);
            foreach (AssemblyKind k in Enum.GetValues(typeof(AssemblyKind))) Assert.Equal(AssemblyDraft.IsLevel(k) ? sec.Centre : lab.Centre, AssemblyPad.For(k).Centre);
            var console = StationProps.All.Single(p => p.Use == StationUse.Challenge); var rig = StationProps.All.Single(p => p.Use == StationUse.BlueprintTest); Assert.Equal((rig.Along, rig.Back, rig.HalfAlong, rig.HalfBack, rig.Height), (console.Along, console.Back, console.HalfAlong, console.HalfBack, console.Height));   // 操作台和那边的试验台一样（STN-R146.2）
            float front = console.Centre.Z + console.HalfBack + 1f, back = sec.Centre.Z - sec.HalfBack - 1f;
            Assert.Equal(StationUse.Challenge, StationProps.All[StationProps.UsableNear(new Vec2(console.Centre.X, front), StationProps.Reach)].Use); Assert.Equal(StationUse.Assembly, StationProps.All[StationProps.UsableNear(new Vec2(sec.Centre.X, back), StationProps.Reach)].Use);
            var t = new Simulation(MatchRuleSet.Create(StationLayout.Name)).Terrain; Assert.True(t.CircleBlocked(Terrain.MainRoom, sec.Centre.X, sec.Centre.Z, 0.4f)); for (float f = 0f; f <= 1f; f += 0.02f) Assert.False(t.CircleBlocked(Terrain.MainRoom, sec.Centre.X + (console.Centre.X - sec.Centre.X) * f, front + (back - front) * (1f - f), 0.6f), "the way from the pad to the console is blocked at " + f);
            Assert.True(AssemblyPad.InLevelRoom(StationLayout.EntryOf(StationRoomKind.Security))); Assert.False(AssemblyPad.InLevelRoom(StationLayout.EntryOf(StationRoomKind.Blueprint)));
        }

        // TPL-R141：进站可以指定出现在哪一间（从编辑器、内部关卡、休闲街回来，回到出去的那一间）；每一间的那个位置都在那一间里、没被挡住；不指定还是指挥室
        [Fact]
        public void APlayerCanArriveInANamedRoomInsteadOfTheBridge()
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            foreach (StationRoomKind kind in Enum.GetValues(typeof(StationRoomKind)))
            {
                var p = StationLayout.EntryOf(kind); int ring, room;
                Assert.True(StationLayout.RoomAt(p, out ring, out room)); Assert.Equal(kind, StationLayout.KindOf(ring, room));
                Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, p.X, p.Z, 1f), kind + " entry is blocked");
            }
            int a = s.JoinPlayer(StationLayout.Visitors, 0, StationLayout.EntryOf(StationRoomKind.Leisure)), b = s.JoinPlayer(StationLayout.Visitors, 0);
            s.Step();
            int r2, k2;
            Assert.True(StationLayout.RoomAt(s.E[a].M.Pos, out r2, out k2)); Assert.Equal(StationRoomKind.Leisure, StationLayout.KindOf(r2, k2));
            Assert.True(StationLayout.RoomAt(s.E[b].M.Pos, out r2, out k2)); Assert.Equal(StationRoomKind.Bridge, StationLayout.KindOf(r2, k2));
        }

        // 每一道门洞都走得过去，而且不只是正中那一条线：两圈各五道门洞，离中线 0、±2、±3 米各走一遍，都进了隔壁那一间（r509：Unity 里说拍卖行去机器人制造中心的门走不过去）
        [Fact]
        public void EveryDoorwayCanBeWalkedThroughAcrossItsWidth()
        {
            foreach (float off in new[] { 0f, 2f, -2f, 3f, -3f })
                for (int ring = 0; ring < StationLayout.Rings; ring++)
                    for (int k = 0; k < StationLayout.RoomsPerRing; k++)
                        foreach (int dir in new[] { 1, -1 })
                        {
                            int a, b; var s = Open(out a, out b);
                            var c = StationLayout.Centre(ring, k);
                            s.E[a].M.Pos = new Vec2(c.X + dir * (StationLayout.RoomLen * 0.5f - 5f), c.Z + off);
                            Walk(s, a, new Vec2(dir, 0), 150);
                            int r2, k2;
                            Assert.True(StationLayout.RoomAt(s.E[a].M.Pos, out r2, out k2));
                            int want = ((k + dir) % StationLayout.RoomsPerRing + StationLayout.RoomsPerRing) % StationLayout.RoomsPerRing;
                            Assert.True(r2 == ring && k2 == want, "ring " + ring + " room " + k + " dir " + dir + " offset " + off + ": ended at x " + s.E[a].M.Pos.X + " z " + s.E[a].M.Pos.Z);
                        }
        }

        // TPL-R143：银行、拍卖行里用占位方块当 NPC——银行有职员、拍卖行有拍卖师，是一人高的固定功能物件；能用的只有他们（柜台、拍卖台只是摆设）；
        // 站在每一位面前（朝房间正中那一侧 1 米）够得着的就是他
        [Fact]
        public void TheBankAndTheAuctionHouseAreStaffedByPlaceholderNpcs()
        {
            int tellers = 0, auctioneers = 0;
            for (int i = 0; i < StationProps.All.Length; i++)
            {
                var p = StationProps.All[i];
                if (p.Use != StationUse.Bank && p.Use != StationUse.Auction) continue;
                bool bank = p.Use == StationUse.Bank;
                Assert.Equal(bank ? StationProps.TellerName : StationProps.AuctioneerName, p.Name);
                Assert.Equal(bank ? StationRoomKind.Bank : StationRoomKind.Auction, StationLayout.KindOf(p.Ring, p.Room));
                Assert.True(p.Functional && p.Solid); Assert.True(p.Height >= 1.6f && p.Height <= 2f && p.HalfAlong <= 0.5f && p.HalfBack <= 0.5f, "an NPC is a person-sized block");
                if (bank) tellers++; else auctioneers++;
                var c = p.Centre; float inward = p.Ring == 0 ? 1f : -1f;   // 朝另一圈的那一侧是房间靠里（背墙的反面）
                Assert.Equal(i, StationProps.UsableNear(new Vec2(c.X, c.Z + inward * (p.HalfBack + 1f)), StationProps.Reach));
            }
            Assert.True(tellers >= 2, "the bank has tellers"); Assert.True(auctioneers >= 3, "the auction house has auctioneers");
        }

        // TPL-R145（旧档 D-G11、D-W12）：产区换主人，原主人拿回建筑价值的 80%——整座堡垒每块零件的价钱加起来，每种素材各取八成、零头不算；没有堡垒什么都不退
        [Fact]
        public void ATakenOverZonePaysEightyPercentOfItsBuildingsBackToTheOldLandlord()
        {
            var rules = MatchRuleSet.Create("pve-zone");
            var fort = Blueprints.Fort(rules.Pve.Fort);
            int[] full = PartCost.Sum(fort.Parts, rules), back = PartCost.TakeoverRefund(fort, rules);
            Assert.Equal(80, ColonyWorld.TakeoverRefundPercent);
            int some = 0;
            for (int m = 0; m < full.Length; m++) { Assert.Equal(full[m] * 80 / 100, back[m]); some += back[m]; }
            Assert.True(some > 0, "the built-in fortress is worth something");
            foreach (int n in PartCost.TakeoverRefund(new Blueprint { Parts = new BlueprintPart[0] }, rules)) Assert.Equal(0, n);
        }
    }
}
