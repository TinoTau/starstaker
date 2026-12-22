// 产区里现场拼建筑（STN-R126.2、R126.3 第 10 至 12 条、R126.4）：拼一件收一件、拿下来退给付的人、在场的人都看得到、抬起整体、粘到地上（冲突不让粘）、人都走了素材退给地主。
using System;
using System.Collections.Generic;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;
using NetT = P0b.Sim.Tests.FortBuildNetTests;
using At = StarStaker.Sim.Tests.AssemblyTests;
using static StarStaker.Sim.Tests.FortPieces;

namespace StarStaker.Sim.Tests
{
    public class LooseFortTests
    {
        static readonly int Wall = Piece("wall 8 m"), Energy = Piece("energy facility"), Command = Piece("command room"), Cannon = Piece("cannon");
        static BlueprintPart On(int piece, float x, float z, float yaw = 0f) { return new VehicleEditor(true).OnGround(piece, x, z, yaw, 0f, 0f); }

        /// <summary>一个游历的房间，加上一个照服务器规矩记账、落地的假服务器：地主是 Me，好友是 Other。</summary>
        sealed class Zone
        {
            public NetT.Room Room = At.Visit(); public Dictionary<string, int[]> Store = new Dictionary<string, int[]>(); public int[] Held; public int[] Back; public Blueprint Layout;
            public HashSet<string> Builders = new HashSet<string> { NetT.Me, NetT.Other };
            public MatchRuleSet Rules { get { return Room.Host.Rules; } }
            public Zone(int each = 100)
            {
                int n = Rules.Materials.Length; Held = new int[n];
                foreach (string who in new[] { NetT.Me, NetT.Other }) Store[who] = Enumerable.Repeat(each, n).ToArray();
                Room.Host.LooseBuilder = who => Builders.Contains(who) ? null : "only the landlord and the landlord's friends can build in this zone";
                Room.Host.LoosePay = (who, cost, back) =>
                {
                    for (int m = 0; m < n; m++) if (Store[who][m] + (back.ContainsKey(who) ? back[who][m] : 0) < cost[m]) return "not enough materials in your warehouse";
                    foreach (var kv in back) for (int m = 0; m < n; m++) { Store[kv.Key][m] += kv.Value[m]; Held[m] -= kv.Value[m]; }
                    for (int m = 0; m < n; m++) { Store[who][m] -= cost[m]; Held[m] += cost[m]; }
                    return null;
                };
                Room.Host.LooseReturned = sum => { Assert.Null(Back); Back = sum; for (int m = 0; m < n; m++) { Store[NetT.Me][m] += sum[m]; Held[m] -= sum[m]; } };
                Room.Host.LooseGlue = (who, bp, at) =>
                {
                    var p = ZoneFort.Place(Layout ?? new Blueprint { Name = "zone", Parts = new BlueprintPart[0] }, bp, at.X, at.Z, 0, false, Rules, Room.Host.Sim.Terrain);
                    if (p.Removed > 0) return ZoneFort.OverlapsStanding;
                    if (!p.Valid) return p.Problems[0];
                    for (int m = 0; m < n; m++) Held[m] -= p.Pay[m];
                    Layout = p.Result;
                    var left = p.OldIndex.Select(i => i < 0 ? (int)(Rules.Pve.Build.Seconds * Rules.TickHz) : 0).ToArray();
                    Room.Host.SwapZoneFort(p.Result, null, Room.Now, left);
                    return null;
                };
            }
            public InnerTests.NetPipe In(string key, float dz, out int id)
            {
                var p = Room.Connect(key, out id); Room.Run(0.3); At.Face(Room.Host.Sim, p, At.Open(Room.Host.Sim, dz)); Room.Run(0.1);
                return p;
            }
            public void Send(int id, int n) { At.Send(Room, id, n); }
            public byte[] Buf { get { return Room.Buf; } }
            public int Total(string who) { return Store[who].Sum(); }
        }
        static int Price(MatchRuleSet r, params BlueprintPart[] parts) { return PartCost.Sum(parts, r).Sum(); }

        // 仓库不够的说法只有一句（PartCost.Shortage，r614 合到一处）：每种差几份；不要的那种不说
        [Fact]
        public void AShortageNamesEachMaterialThatIsMissing()
        {
            var names = new[] { "iron", "core", "rare" };
            Assert.Null(PartCost.Shortage(new[] { 2, 0, 1 }, new[] { 2, 0, 5 }, names));
            Assert.Equal("not enough materials in your warehouse: 1 more iron, 3 more rare", PartCost.Shortage(new[] { 3, 1, 3 }, new[] { 2, 1, 0 }, names));
            Assert.Equal("not enough materials in your warehouse: 2 more core", PartCost.Shortage(new[] { 0, 2, -1 }, null, names));   // 已经算好差多少的
            Assert.Equal("not enough materials in your warehouse: 1 more material 1", PartCost.Shortage(new[] { 0, 1, 0 }, new[] { 0, 0, 0 }, null));
        }

        // 自己坐标里的 (前, 左) 换到场地里（Vec2.Turned，r614 合到一处）：和朝向同一个方向，反着转就换回来
        [Fact]
        public void AVectorTurnsTheWayFacingDoes()
        {
            var v = new Vec2(2f, 1f).Turned((float)Math.PI / 2f);
            Assert.Equal(-1f, v.X, 4); Assert.Equal(2f, v.Z, 4);
            var back = new Vec2(3f, -4f).Turned(0.7f).Turned(-0.7f); Assert.Equal(3f, back.X, 4); Assert.Equal(-4f, back.Z, 4);
            // 停着的运输船转了一个角度：船头前面够得着，镜像的那一边够不着（ZoneFort.AtShip）
            var ship = new Vec2(100f, 80f); var nose = new Vec2(ZoneFort.ShipHalfLong + ZoneFort.ShipReach * 0.5f, 0f);
            Assert.True(ZoneFort.AtShip(ship + nose.Turned(0.8f), ship, 0.8f)); Assert.False(ZoneFort.AtShip(ship + nose.Turned(-0.8f), ship, 0.8f));
        }

        [Fact]
        public void AnEmptyOneIsNeitherLiftedNorGlued()
        {
            var z = new Zone(); int ida; var a = z.In(NetT.Me, 0f, out ida);
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort));
            foreach (var send in new Func<int>[] { () => a.Core.WriteAsmLift(z.Buf), () => a.Core.WriteAsmGlue(z.Buf) })
            {
                a.Core.AsmNote = ""; z.Send(ida, send());
                Assert.Equal("nothing is assembled yet", a.Core.AsmNote); Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Single(z.Room.Host.Loose);   // 接着拼着
            }
        }

        // 不拼了以后再发“拼上”：那一座不变、也不收素材（不然留在原地的那一座能白拼）
        [Fact]
        public void NothingGoesOnAfterYouStopAssembling()
        {
            var z = new Zone(); int ida; var a = z.In(NetT.Me, 0f, out ida);
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f))); z.Send(ida, a.Core.WriteAsmClose(z.Buf));
            int had = z.Total(NetT.Me);
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 1, On(Energy, 0f, 10f)));
            Assert.Single(Assert.Single(z.Room.Host.Loose).Draft.Parts); Assert.Equal(had, z.Total(NetT.Me)); Assert.Equal(0, z.Room.Host.BadMessages);
        }

        // 刚进场的人收到整张表，已经在场的人不用再收一遍（ArenaHost.SendAll 的 only）
        [Fact]
        public void OnlyTheNewcomerIsSentWhatIsAlreadyThere()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida);
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f))); z.Send(ida, a.Core.WriteAsmClose(z.Buf));
            int seq = Assert.Single(a.Core.Loose).Seq;
            var b = z.In(NetT.Other, 60f, out idb);
            Assert.Single(Assert.Single(b.Core.Loose).Parts); Assert.Equal(seq, a.Core.Loose[0].Seq);
        }

        [Fact]
        public void EachPieceIsPaidByWhoeverPutsItOnAndGoesBackToThemWhenTakenOff()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida); var b = z.In(NetT.Other, 60f, out idb);
            var off = At.Open(z.Room.Host.Sim, 0f); At.Face(z.Room.Host.Sim, a, new Vec2(off.X + 0.3f, off.Z + 0.4f)); z.Room.Run(0.1);   // 人不站在格子上
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort));
            Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.False(a.Core.AsmAt.Lab); Assert.Equal(AssemblyKind.Fort, a.Core.AsmDraft.Kind);
            Assert.Equal(a.Core.AsmAt.Centre.X, (float)Math.Round(a.Core.AsmAt.Centre.X)); Assert.Equal(a.Core.AsmAt.Centre.Z, (float)Math.Round(a.Core.AsmAt.Centre.Z));   // 原点总在 1 米的格子上
            var wall = On(Wall, 0f, 0f); var energy = On(Energy, 0f, 10f); int all = 100 * z.Rules.Materials.Length;
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, wall));
            Assert.Equal(all - Price(z.Rules, wall), z.Total(NetT.Me)); Assert.True(Price(z.Rules, wall) > 0);
            // 60 米外的人也看得到（不是只看一个人拼的那种旁观）：零件、在哪、谁在用
            var seen = Assert.Single(b.Core.Loose);
            Assert.Single(seen.Parts); Assert.Equal(a.Core.AsmAt.Centre.X, seen.Centre.X); Assert.Equal(a.Core.Entity, seen.User); Assert.Equal(Proto.AsmNone, b.Core.AsmMode);
            // 地主不拼了，好友走过来接着拼同一座：他拼的那件是他付的
            z.Send(ida, a.Core.WriteAsmClose(z.Buf));
            Assert.Equal(-1, b.Core.Loose[0].User); Assert.Single(b.Core.Loose[0].Parts);
            At.Face(z.Room.Host.Sim, b, new Vec2(seen.Centre.X - 5f, seen.Centre.Z)); z.Room.Run(0.1);
            z.Send(idb, b.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort));
            Assert.Equal(Proto.AsmOwn, b.Core.AsmMode); Assert.Single(b.Core.AsmDraft.Parts); Assert.Single(z.Room.Host.Loose);
            z.Send(idb, b.Core.WriteAsmAdd(z.Buf, 1, energy));
            Assert.Equal(all - Price(z.Rules, wall), z.Total(NetT.Me)); Assert.Equal(all - Price(z.Rules, energy), z.Total(NetT.Other));
            // 好友拿下地主付的墙：退给地主，不退给动手的人
            z.Send(idb, b.Core.WriteAsmRemove(z.Buf, 0));
            Assert.Equal(all, z.Total(NetT.Me)); Assert.Equal(all - Price(z.Rules, energy), z.Total(NetT.Other));
            // 撤销（放回去）：这回是他付的；清空：全退给他；账上一份不剩
            z.Send(idb, b.Core.WriteAsmAdd(z.Buf, 0, wall));
            Assert.Equal(all - Price(z.Rules, energy, wall), z.Total(NetT.Other)); Assert.Equal(Price(z.Rules, energy, wall), z.Held.Sum());
            z.Send(idb, b.Core.WriteAsmClear(z.Buf));
            Assert.Equal(all, z.Total(NetT.Other)); Assert.Equal(0, z.Held.Sum());
            Assert.Equal(Proto.AsmOwn, b.Core.AsmMode);
            // 一件都没有、不拼了：这一座没了
            z.Send(idb, b.Core.WriteAsmClose(z.Buf)); Assert.Empty(z.Room.Host.Loose); Assert.Empty(a.Core.Loose);
        }

        [Fact]
        public void WithoutTheMaterialsThePieceDoesNotGoOn()
        {
            var z = new Zone(0); int ida; var a = z.In(NetT.Me, 0f, out ida);
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f)));
            Assert.Contains("not enough materials", a.Core.AsmNote); Assert.Empty(a.Core.AsmDraft.Parts); Assert.Empty(z.Room.Host.Loose[0].Draft.Parts); Assert.Equal(0, z.Held.Sum());
        }

        [Fact]
        public void AVisitorNeitherAssemblesNorLiftsNorGlues()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida); var b = z.In("guest:cccccccc", 60f, out idb);
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f))); z.Send(ida, a.Core.WriteAsmClose(z.Buf));
            At.Face(z.Room.Host.Sim, b, new Vec2(a.Core.Loose[0].Centre.X - 5f, a.Core.Loose[0].Centre.Z)); z.Room.Run(0.1);
            foreach (var send in new Func<int>[] { () => b.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort), () => b.Core.WriteAsmLift(z.Buf), () => b.Core.WriteAsmGlue(z.Buf) })
            {
                b.Core.AsmNote = ""; z.Send(idb, send());
                Assert.Equal(Proto.AsmNone, b.Core.AsmMode); Assert.Contains("only the landlord", b.Core.AsmNote);
            }
            Assert.Null(b.Core.LooseCarried); Assert.Single(b.Core.Loose);
            // 好友关系断了：正在拼的人下一步就不行了，也不收他的
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); int had = z.Total(NetT.Me); z.Builders.Clear();
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 1, On(Wall, 0f, 12f)));
            Assert.Contains("only the landlord", a.Core.AsmNote); Assert.Single(a.Core.AsmDraft.Parts); Assert.Equal(had, z.Total(NetT.Me));
        }

        [Fact]
        public void ALiftedBuildingFollowsTheCarrierTurnsAndIsSetDownWhereItLooks()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida); var b = z.In(NetT.Other, 60f, out idb); var sim = z.Room.Host.Sim;
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort));
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 4f, 0f))); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 1, On(Wall, 12f, 0f)));   // 正中在原点东边 8 米
            var was = a.Core.AsmAt.Centre;
            z.Send(ida, a.Core.WriteAsmLift(z.Buf));
            Assert.Equal(Proto.AsmNone, a.Core.AsmMode);   // 不在拼了，是抬着
            var mine = a.Core.LooseCarried; Assert.NotNull(mine); Assert.Null(b.Core.LooseCarried); Assert.True(b.Core.Loose[0].Carried);
            // 原点挪到正中，零件在产区里没动
            Assert.Equal(was.X + 8f, mine.Centre.X); Assert.Equal(-4f, mine.Parts[0].Pos.X, 3); Assert.Equal(4f, mine.Parts[1].Pos.X, 3);
            // 人往北走 10 米：它跟着走 10 米，别人看到的一样
            var p = sim.E[a.Core.Entity].M.Pos; var c = mine.Centre;
            At.Face(sim, a, new Vec2(p.X, p.Z + 10f)); z.Room.Run(0.1);
            Assert.Equal(c.Z + 10f, a.Core.LooseCarried.Centre.Z); Assert.Equal(c.Z + 10f, b.Core.Loose[0].Centre.Z);
            // 推到离人 (12, 3) 的地方、转 47 度：吸到 45 度；太远的只到够得着的最远处
            p = sim.E[a.Core.Entity].M.Pos;
            z.Send(ida, a.Core.WriteAsmMove(z.Buf, new Vec2(12f, 3f), 47f));
            Assert.Equal((float)Math.Round(p.X + 12f), a.Core.LooseCarried.Centre.X); Assert.Equal(45f, b.Core.Loose[0].Yaw);
            z.Send(ida, a.Core.WriteAsmMove(z.Buf, new Vec2(500f, 0f), 45f));
            Assert.True(a.Core.LooseCarried.Centre.X - p.X < 8f + LooseFort.CarryReach + 2f);
            z.Send(ida, a.Core.WriteAsmMove(z.Buf, new Vec2(12f, 3f), 45f));
            // 别人抬不走、也拼不了
            At.Face(sim, b, a.Core.LooseCarried.Centre); z.Room.Run(0.1); z.Send(idb, b.Core.WriteAsmLift(z.Buf)); Assert.Contains("someone else", b.Core.AsmNote);
            z.Send(idb, b.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); Assert.Contains("someone else", b.Core.AsmNote);
            // 放下：角度并进零件里，看上去没变
            var at = a.Core.LooseCarried.Centre;
            z.Send(ida, a.Core.WriteAsmDown(z.Buf));
            Assert.Null(a.Core.LooseCarried); var l = b.Core.Loose[0];
            Assert.Equal(0f, l.Yaw); Assert.False(l.Carried); Assert.Equal(-1, l.User); Assert.Equal(at.X, l.Centre.X); Assert.Equal(45f, l.Parts[0].Yaw, 3);
            Assert.Equal(4f * Math.Sqrt(0.5), Math.Abs(l.Parts[0].Pos.X), 3); Assert.Equal(-l.Parts[0].Pos.X, l.Parts[1].Pos.X, 3);
            Assert.Equal(100 * z.Rules.Materials.Length - 2 * Price(z.Rules, On(Wall, 0f, 0f)), z.Total(NetT.Me));   // 抬、转、放下不花素材
        }

        [Fact]
        public void WhenTheCarrierIsGoneItGoesBackWhereItWasLifted()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida); var b = z.In(NetT.Other, 60f, out idb); var sim = z.Room.Host.Sim;
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f))); z.Send(ida, a.Core.WriteAsmLift(z.Buf));
            var home = a.Core.LooseCarried.Centre; var p = sim.E[a.Core.Entity].M.Pos;
            At.Face(sim, a, new Vec2(p.X, p.Z + 20f)); z.Room.Run(0.1); z.Send(ida, a.Core.WriteAsmMove(z.Buf, new Vec2(5f, 0f), 90f));
            Assert.NotEqual(home.Z, b.Core.Loose[0].Centre.Z);
            z.Room.Host.Disconnect(ida); z.Room.Run(0.1);
            var l = Assert.Single(b.Core.Loose);
            Assert.Equal(home.X, l.Centre.X); Assert.Equal(home.Z, l.Centre.Z); Assert.Equal(0f, l.Yaw); Assert.Equal(0f, l.Parts[0].Yaw); Assert.False(l.Carried); Assert.Equal(-1, l.User);
            Assert.Null(z.Back);   // 还有人在：不收走
        }

        [Fact]
        public void GluedItStandsInTheZoneUnderConstructionAndAConflictingOneStaysAPlaceholder()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida); var b = z.In(NetT.Other, 60f, out idb); var sim = z.Room.Host.Sim;
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort));
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f)));
            int before = sim.Terrain.FortBuildings;
            Assert.False(sim.Terrain.CircleBlocked(Terrain.MainRoom, a.Core.AsmAt.Centre.X, a.Core.AsmAt.Centre.Z, 0.5f));   // 没粘地的不挡人
            // 产区里一座能源设施、一间指挥室都没有：不合规，不让粘，写明为什么；还在拼
            z.Send(ida, a.Core.WriteAsmGlue(z.Buf));
            Assert.Contains("needs an energy facility", a.Core.AsmNote); Assert.Equal(Proto.AsmOwn, a.Core.AsmMode); Assert.Single(z.Room.Host.Loose); Assert.Equal(before, sim.Terrain.FortBuildings);
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 1, On(Energy, 0f, 10f, 45f))); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 2, On(Command, 0f, 24f)));
            var at = a.Core.AsmAt.Centre; int paid = z.Held.Sum(); Assert.True(paid > 0);
            z.Send(ida, a.Core.WriteAsmGlue(z.Buf));
            Assert.Contains("20 s", a.Core.AsmNote); Assert.Equal(Proto.AsmNone, a.Core.AsmMode); Assert.Empty(z.Room.Host.Loose); Assert.Empty(a.Core.Loose); Assert.Empty(b.Core.Loose);
            Assert.Equal(0, z.Held.Sum());   // 押着的正好是这一座的价钱，不另收
            Assert.Equal(3, sim.Terrain.FortBuildings); Assert.True(sim.UnderConstruction(0)); Assert.Equal(3, z.Layout.Parts.Length);
            Assert.Equal(at.X, z.Layout.Parts[0].Pos.X, 3); Assert.Equal(at.Z, z.Layout.Parts[0].Pos.Z, 3); Assert.Equal(45f, z.Layout.Parts[1].Yaw, 3);   // 看到在哪就粘在哪，5 度一档的角度也留着
            Assert.True(sim.Terrain.CircleBlocked(Terrain.MainRoom, at.X, at.Z, 0.5f));
            z.Room.Run(z.Rules.Pve.Build.Seconds + 0.5); Assert.False(sim.UnderConstruction(0));
            // 第二座：一段墙，抬到第一段墙身上：冲突，不让粘，还抬着；挪开就行，抬着直接粘
            At.Face(sim, a, new Vec2(at.X - 30f, at.Z)); z.Room.Run(0.1);
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f))); z.Send(ida, a.Core.WriteAsmLift(z.Buf));
            At.Face(sim, a, new Vec2(at.X - 12f, at.Z)); z.Room.Run(0.1); var me = sim.E[a.Core.Entity].M.Pos;
            z.Send(ida, a.Core.WriteAsmMove(z.Buf, new Vec2(at.X - me.X, at.Z - me.Z), 0f)); z.Send(ida, a.Core.WriteAsmGlue(z.Buf));
            Assert.Contains(ZoneFort.OverlapsStanding, a.Core.AsmNote); Assert.NotNull(a.Core.LooseCarried); Assert.Equal(3, z.Layout.Parts.Length);
            z.Send(ida, a.Core.WriteAsmMove(z.Buf, new Vec2(at.X - me.X, at.Z - me.Z - 12f), 30f)); z.Send(ida, a.Core.WriteAsmGlue(z.Buf));
            Assert.Contains("20 s", a.Core.AsmNote); Assert.Null(a.Core.LooseCarried); Assert.Empty(b.Core.Loose);
            Assert.Equal(4, z.Layout.Parts.Length); Assert.Equal(30f, z.Layout.Parts[3].Yaw, 3); Assert.Equal(at.Z - 12f, z.Layout.Parts[3].Pos.Z, 3);
        }

        [Fact]
        public void WhenEverybodyLeavesOrAMatchStartsTheMaterialsGoToTheLandlord()
        {
            var z = new Zone(); int ida, idb; var a = z.In(NetT.Me, 0f, out ida); var b = z.In(NetT.Other, 60f, out idb); int all = 100 * z.Rules.Materials.Length;
            z.Send(idb, b.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); var wall = On(Wall, 0f, 0f); z.Send(idb, b.Core.WriteAsmAdd(z.Buf, 0, wall));
            z.Room.Host.Disconnect(ida); Assert.Null(z.Back); Assert.Single(z.Room.Host.Loose);
            // 后进来的人也看得到早就在那里的
            int idc; var c = z.In("guest:cccccccc", 30f, out idc); Assert.Single(c.Core.Loose); Assert.Single(c.Core.Loose[0].Parts);
            z.Room.Host.Disconnect(idc); z.Room.Host.Disconnect(idb);
            Assert.Empty(z.Room.Host.Loose); Assert.Equal(Price(z.Rules, wall), z.Back.Sum());
            Assert.Equal(all - Price(z.Rules, wall), z.Total(NetT.Other)); Assert.Equal(all + Price(z.Rules, wall), z.Total(NetT.Me)); Assert.Equal(0, z.Held.Sum());   // 退给地主，不是退给好友
            // 产区开打了：人还在，也收走，正在拼的人不拼了
            z.Back = null; b = z.In(NetT.Other, 60f, out idb);
            z.Send(idb, b.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(idb, b.Core.WriteAsmAdd(z.Buf, 0, wall));
            z.Room.Host.ReturnLoose(); z.Room.Run(0.1);
            Assert.NotNull(z.Back); Assert.Equal(Proto.AsmNone, b.Core.AsmMode); Assert.Contains("match", b.Core.AsmNote); Assert.Empty(b.Core.Loose);
        }

        [Fact]
        public void SomeoneInsideAnInnerLevelStillCountsAsBeingInTheZone()
        {
            var z = new Zone(); int ida; var a = z.In(NetT.Me, 0f, out ida); var sim = z.Room.Host.Sim;
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f))); z.Send(ida, a.Core.WriteAsmLift(z.Buf));
            // 抬着进了内部关卡：先放回去；外面这条连接断开、身体停放着——没粘地的还在；等不到他了才收走
            sim.InnerAway[sim.SlotOf[a.Core.Entity]] = 0; z.Room.Run(0.1);
            Assert.Null(a.Core.LooseCarried); Assert.Contains("you let go", a.Core.AsmNote);
            z.Room.Host.Disconnect(ida); Assert.Equal(1, z.Room.Host.ParkedCount); Assert.Single(z.Room.Host.Loose); Assert.Null(z.Back);
            z.Room.Run(ArenaHost.ParkWaitInnerSec + 1); Assert.Equal(0, z.Room.Host.ParkedCount); Assert.Empty(z.Room.Host.Loose); Assert.NotNull(z.Back);
        }

        [Fact]
        public void TakingALargeOneApartDoesNotCountAsWalkingAway()
        {
            var z = new Zone(); int ida; var a = z.In(NetT.Me, 0f, out ida); var sim = z.Room.Host.Sim;
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); var c = a.Core.AsmAt.Centre;
            z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 30f)));
            At.Face(sim, a, new Vec2(c.X, c.Z + 25f)); z.Room.Run(0.1); Assert.Equal(Proto.AsmOwn, a.Core.AsmMode);   // 站在那一头，离原点 25 米
            z.Send(ida, a.Core.WriteAsmClear(z.Buf)); z.Room.Run(0.3); Assert.Equal(Proto.AsmOwn, a.Core.AsmMode);   // 清空了还在拼：撤销得回来
            z.Send(ida, a.Core.WriteAsmClose(z.Buf)); Assert.Empty(z.Room.Host.Loose);
        }

        [Fact]
        public void ItsOwnDraftFromTheProvingGroundIsLeftAlone()
        {
            var z = new Zone(); int ida; var a = z.In(NetT.Me, 0f, out ida); int loads = 0, saves = 0;
            z.Room.Host.DraftLoad = (who, kind) => { loads++; return null; }; z.Room.Host.DraftSave = (who, kind, text) => { if (kind == AssemblyKind.Fort) saves++; };
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Fort)); z.Send(ida, a.Core.WriteAsmAdd(z.Buf, 0, On(Wall, 0f, 0f)));
            Assert.Equal(0, loads); Assert.Equal(0, saves);
            // 换成拼载具：建筑留在原地没人用，载具是自己存着的那一份
            z.Send(ida, a.Core.WriteAsmOpen(z.Buf, AssemblyKind.Vehicle));
            Assert.Equal(AssemblyKind.Vehicle, a.Core.AsmDraft.Kind); Assert.Equal(1, loads); Assert.Equal(-1, a.Core.Loose[0].User); Assert.Single(a.Core.Loose[0].Parts);
        }

        [Fact]
        public void TurningTheWholeThingKeepsThePiecesTogether()
        {
            // 在自己 x 轴方向上 5 米、z 轴方向上 3 米的一件：整个转多少度都还是这样（位置和朝向往同一边转；反了的话斜着的建筑会散开）
            foreach (float deg in new[] { 5f, 30f, 45f, 90f, 135f, 180f, 270f, -35f, -90f })
            {
                var p = On(Wall, 5f, 3f); var t = ZoneFort.Turned(p, deg); var s = Solid.Of(t);
                Assert.Equal(5f * s.AxisX.X + 3f * s.AxisZ.X, t.Pos.X, 3); Assert.Equal(5f * s.AxisX.Z + 3f * s.AxisZ.Z, t.Pos.Z, 3); Assert.Equal(p.Pos.Y, t.Pos.Y);
            }
        }

        [Fact]
        public void ChangingTheWholeDraftOnlyChargesTheDifference()
        {
            var r = MatchRuleSet.Create("zone-visit"); var wall = On(Wall, 0f, 0f); var moved = On(Wall, 20f, 0f); var energy = On(Energy, 0f, 10f); int[] cost; Dictionary<string, int[]> back;
            // 两段一样的墙，一段 a 付的、一段 b 付的：拿掉 b 那段，退的是 b
            var by = LooseFort.Settle(new List<BlueprintPart> { wall, moved }, new List<string> { "a", "b" }, new List<BlueprintPart> { wall }, "c", r, out cost, out back);
            Assert.Equal(new[] { "a" }, by); Assert.Equal(0, cost.Sum()); Assert.Equal(new[] { "b" }, back.Keys); Assert.Equal(PartCost.Sum(new[] { moved }, r), back["b"]);
            // 反过来拿掉 a 那段
            LooseFort.Settle(new List<BlueprintPart> { wall, moved }, new List<string> { "a", "b" }, new List<BlueprintPart> { moved }, "c", r, out cost, out back); Assert.Equal(new[] { "a" }, back.Keys);
            // 只是挪了：不收不退；多了一座能源设施：只收它
            by = LooseFort.Settle(new List<BlueprintPart> { wall }, new List<string> { "a" }, new List<BlueprintPart> { moved, energy }, "c", r, out cost, out back);
            Assert.Equal(new[] { "a", "c" }, by); Assert.Empty(back); Assert.Equal(PartCost.Sum(new[] { energy }, r), cost);
            // 游历里算的价钱和产区落地的价目是同一张：账上押着的正好够粘
            Assert.Equal(PartCost.Sum(new[] { wall, energy, On(Command, 0f, 0f), new BlueprintPart { Class = PartClass.Door } }, r), PartCost.Sum(new[] { wall, energy, On(Command, 0f, 0f), new BlueprintPart { Class = PartClass.Door } }, ZoneState.Rules(Landform.Plain, 1)));
        }
    }
}
