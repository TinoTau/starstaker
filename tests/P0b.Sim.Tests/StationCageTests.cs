// 空间站公共大厅里的八角笼（V0.27.5 第三步，STN-R15、R16、R20）：从门走进去就成了红方或蓝方、能互相打；笼子外面的人伤不到也被伤不到；
// 出来变回访客；每方最多 4 人；死了在己方入口复活；自己的阵营随快照下发。
using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class StationCageTests
    {
        [Fact]
        public void WalkingInFromTheSecondRingPassageDoesNotEnterTheCage()
        {
            // Unity 查看（r518）里子代理说“从休闲街的通道一出来就进了八角笼”：通道口到笼子的围栏之间是走道，一路都不算进了笼子；笼子的门只在沿圆环的两头
            var c = StationLayout.Centre(0, 1);
            float edge = c.Z + StationLayout.CageSize * 0.5f;
            for (float x = c.X - StationLayout.DoorHalf; x <= c.X + StationLayout.DoorHalf; x += 1f)
                for (float z = edge + 1.5f; z <= StationLayout.RingMin(1); z += 0.5f)
                    Assert.False(StationLayout.InCageOrGate(new Vec2(x, z)), "(" + x + ", " + z + ") on the way in from the passage counts as inside the cage");
            Assert.True(StationLayout.InCage(new Vec2(c.X, edge - 2f)));
        }

        static uint seq = 1;

        static Simulation Open(int players, out int[] e)
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            e = new int[players];
            for (int k = 0; k < players; k++) e[k] = s.JoinPlayer(0, 0);
            s.Step(); s.Step();
            return s;
        }

        static void Walk(Simulation s, int e, Vec2 dir, int ticks)
        {
            for (int k = 0; k < ticks; k++) { s.SubmitInput(e, InputCmd.From(dir, 0f, 0, 0f), seq++, 0, -1f); s.Step(); }
        }

        static Vec2 Mid { get { var m = StationLayout.CageMin; return new Vec2(m.X + StationLayout.CageSize * 0.5f, m.Z + StationLayout.CageSize * 0.5f); } }

        static float Hit(Simulation s, int from, int to)
        {
            s.E[from].M.SafeLeft = 0; s.E[to].M.SafeLeft = 0;
            float before = s.E[to].Shield;
            s.Damage(from, s.E[from].Faction, 0, to, s.Rules.Weapons[MatchRuleSet.WeaponRifle], 50f, 0, 0, -1);
            return before - s.E[to].Shield;
        }

        // STN-R15：笼子放在公共大厅正中；围栏只在红门、蓝门两处开口；笼子的规则数值照 ARE、MAP 归档
        [Fact]
        public void TheCageSitsInTheMiddleOfTheHallWithTheSameRulesAsThePublicOctagon()
        {
            // 八角笼的规则数值（ARE-02、04、06、18、21，MAP-04）：笼子 48 米、每方 4 人、10 秒复活、30 秒无敌、180 秒回合、每 10 回合换地形、连续金边移出、三张掩体模板
            var st = MatchRuleSet.Create(StationLayout.Name);
            Assert.Equal(48f, StationLayout.CageSize); Assert.Equal(4, StationLayout.CageSeats);
            Assert.Equal(10f, st.RespawnSec); Assert.Equal(30f, st.SafeInvulnSec); Assert.Equal(180f, st.RoundSec);
            Assert.Equal(10, st.RoundsPerTerrain); Assert.True(st.RemoveOnConsecutiveGolden);
            Assert.Equal(3, st.TerrainTemplates.Length);
            var m = StationLayout.CageMin;
            // 红蓝出生点在笼子两头正中，各在自己的安全区里；安全区 8×10 米，贴着各自的门
            Assert.Equal(5f, st.Factions[StationLayout.Red].Spawn.X - m.X); Assert.Equal(43f, st.Factions[StationLayout.Blue].Spawn.X - m.X);
            Assert.Equal(0f, st.Zones[0].Min.X - m.X); Assert.Equal(8f, st.Zones[0].Max.X - m.X); Assert.Equal(StationLayout.Red, st.Zones[0].Owner);
            Assert.Equal(40f, st.Zones[1].Min.X - m.X); Assert.Equal(48f, st.Zones[1].Max.X - m.X); Assert.Equal(StationLayout.Blue, st.Zones[1].Owner);
            Assert.Equal(10f, st.Zones[1].Max.Z - st.Zones[1].Min.Z);
            int ring, room;
            Assert.True(StationLayout.RoomAt(Mid, out ring, out room)); Assert.Equal(StationRoomKind.Hall, StationLayout.KindOf(ring, room));
            Assert.True(StationLayout.InCage(Mid)); Assert.False(StationLayout.InCage(new Vec2(m.X + 1f, m.Z + 1f)));   // 八角形切掉了四个角
            var s = new Simulation(st);
            int gates = 0, fence = 0;
            for (int z = (int)m.Z - 1; z <= (int)(m.Z + StationLayout.CageSize); z++)
                for (int x = (int)m.X - 1; x <= (int)(m.X + StationLayout.CageSize); x++)
                {
                    bool edge = !StationLayout.InCage(new Vec2(x + 0.5f, z + 0.5f)) && (StationLayout.InCage(new Vec2(x + 1.5f, z + 0.5f)) || StationLayout.InCage(new Vec2(x - 0.5f, z + 0.5f)) || StationLayout.InCage(new Vec2(x + 0.5f, z + 1.5f)) || StationLayout.InCage(new Vec2(x + 0.5f, z - 0.5f)));
                    if (!edge) continue;
                    if (s.Terrain.Kind(x, z) == 1) fence++; else gates++;
                }
            Assert.True(fence > 100, "the cage has no fence");
            Assert.Equal((int)(StationLayout.CageGateHalf * 2f) * 2, gates);   // 两道门，各 6 米宽
            // STN-R21：笼子不撑满房间——围栏外面四周各有至少 4 米宽的走道，绕一圈不被看台、桌椅堵住；走道外面还有看台、记分板、公共空间的家具
            Assert.True(StationLayout.RoomLen >= StationLayout.CageSize + 40f && StationLayout.RingWidth >= StationLayout.CageSize + 24f, "the cage fills the hall");
            foreach (float off in new[] { 1.6f, 3f, 4.6f })
            {
            float lo = m.Z - 1f - off, hi = m.Z + StationLayout.CageSize + 1f + off, west = m.X - 1f - off, east = m.X + StationLayout.CageSize + 1f + off;
            for (float x = west; x <= east; x += 0.5f) { Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, x, lo, 0.4f), "walkway blocked at " + x + "," + lo); Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, x, hi, 0.4f), "walkway blocked at " + x + "," + hi); }
            for (float z = lo; z <= hi; z += 0.5f) { Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, west, z, 0.4f), "walkway blocked at " + west + "," + z); Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, east, z, 0.4f), "walkway blocked at " + east + "," + z); }
            }
            int stands = 0, boards = 0, bar = 0, tables = 0;
            foreach (var p in StationProps.All)
            {
                if (StationLayout.KindOf(p.Ring, p.Room) != StationRoomKind.Hall) continue;
                if (p.Name.StartsWith("spectator stand")) stands++; else if (p.Name == "scoreboard") { boards++; Assert.True(p.HalfAlong >= 10f && p.Height >= 5f, "the scoreboard is not a big screen"); }
                else if (p.Name == "bar counter") bar++; else if (p.Name == "bar table") tables++;
                if (p.Name != "octagon floor") Assert.False(StationLayout.InCageOrGate(p.Centre), p.Name + " is inside the cage");
            }
            Assert.True(stands >= 4 && boards >= 2 && bar >= 2 && tables >= 8, "the hall lacks stands, scoreboards or public furniture");
        }

        // STN-R15、R16：从机库那一侧的门走进去是红方，从对面进去是蓝方；笼子里互相打得到；笼子外面的访客伤不到人、也不被伤到；围栏翻不过去
        [Fact]
        public void WalkingInThroughAGateMakesYouRedOrBlueAndOnlyThoseInsideCanFight()
        {
            int[] e; var s = Open(3, out e);
            int a = e[0], b = e[1], c = e[2];
            var m = StationLayout.CageMin; float midZ = Mid.Z;
            s.E[a].M.Pos = new Vec2(m.X - 4f, midZ); s.E[b].M.Pos = new Vec2(m.X + StationLayout.CageSize + 4f, midZ); s.E[c].M.Pos = new Vec2(m.X - 6f, midZ + 12f);
            Walk(s, a, new Vec2(1, 0), 60); Walk(s, b, new Vec2(-1, 0), 60);
            Assert.True(StationLayout.InCage(s.E[a].M.Pos) && StationLayout.InCage(s.E[b].M.Pos), "a " + s.E[a].M.Pos.X + "," + s.E[a].M.Pos.Z + " b " + s.E[b].M.Pos.X + "," + s.E[b].M.Pos.Z);
            Assert.Equal(StationLayout.Red, s.E[a].Faction); Assert.Equal(StationLayout.Blue, s.E[b].Faction); Assert.Equal(StationLayout.Visitors, s.E[c].Faction);
            Assert.True(s.E[a].M.SafeLeft > 0);   // 入场有安全区里的无敌（ARE-18）
            s.E[a].M.Pos = new Vec2(Mid.X - 3f, midZ); s.E[b].M.Pos = new Vec2(Mid.X + 3f, midZ); s.Step();
            Assert.True(Hit(s, a, b) > 0f, "red could not hurt blue inside the cage");
            Assert.Equal(0f, Hit(s, a, c)); Assert.Equal(0f, Hit(s, c, a));
            // 不对着门的地方：围栏挡住
            Walk(s, c, new Vec2(1, 0), 80);
            Assert.False(StationLayout.InCage(s.E[c].M.Pos)); Assert.Equal(StationLayout.Visitors, s.E[c].Faction);
        }

        // ARE-10：走出笼子变回访客，战绩清掉；再进去从头记
        [Fact]
        public void WalkingOutMakesYouAVisitorAgainAndClearsTheRecord()
        {
            int[] e; var s = Open(1, out e); int a = e[0];
            var m = StationLayout.CageMin;
            s.E[a].M.Pos = new Vec2(m.X + 3f, Mid.Z); s.Step();
            Assert.Equal(StationLayout.Red, s.E[a].Faction);
            s.E[a].Kills = 3; s.E[a].RoundKills = 2; s.E[a].Shield *= 0.5f;
            Walk(s, a, new Vec2(-1, 0), 60);
            Assert.False(StationLayout.InCageOrGate(s.E[a].M.Pos));
            Assert.Equal(StationLayout.Visitors, s.E[a].Faction);
            Assert.Equal(0, s.E[a].Kills); Assert.Equal(0, s.E[a].RoundKills);
            Assert.Equal(s.MaxShieldOf(a), s.E[a].Shield);
        }

        // ARE-02：每方最多 4 人；第五个从同一侧进来被挡回门外，还是访客
        [Fact]
        public void AFifthPlayerOnOneSideIsTurnedBackAtTheGate()
        {
            int[] e; var s = Open(5, out e);
            var m = StationLayout.CageMin;
            for (int k = 0; k < 4; k++) s.E[e[k]].M.Pos = new Vec2(m.X + 4f + k, Mid.Z);
            s.Step();
            Assert.Equal(4, s.CageCount(StationLayout.Red));
            s.E[e[4]].M.Pos = new Vec2(m.X + 2f, Mid.Z); s.Step();
            Assert.Equal(StationLayout.Visitors, s.E[e[4]].Faction);
            Assert.False(StationLayout.InCageOrGate(s.E[e[4]].M.Pos));
            // 对面那一侧还有位置
            s.E[e[4]].M.Pos = new Vec2(m.X + StationLayout.CageSize - 3f, Mid.Z); s.Step();
            Assert.Equal(StationLayout.Blue, s.E[e[4]].Faction);
        }

        // ARE-04：在笼子里被打死，10 秒后在己方入口复活，还是原来那一方
        [Fact]
        public void DyingInTheCageRespawnsAtYourOwnGateTenSecondsLater()
        {
            int[] e; var s = Open(2, out e); int a = e[0], b = e[1];
            s.E[a].M.Pos = new Vec2(Mid.X - 3f, Mid.Z); s.E[b].M.Pos = new Vec2(Mid.X + 3f, Mid.Z); s.Step();
            for (int k = 0; k < 200 && s.E[b].Alive; k++) Hit(s, a, b);
            Assert.False(s.E[b].Alive);
            Assert.Equal(1, s.E[a].Kills);
            for (int k = 0; k < (int)(s.Rules.TickHz * 9.5f); k++) s.Step();
            Assert.False(s.E[b].Alive);
            for (int k = 0; k < s.Rules.TickHz; k++) s.Step();
            Assert.True(s.E[b].Alive);
            Assert.Equal(StationLayout.Blue, s.E[b].Faction);
            Vec2 min = s.Rules.Zones[1].Min, max = s.Rules.Zones[1].Max;
            var at = s.E[b].M.Pos;
            Assert.True(at.X >= min.X && at.X <= max.X && at.Z >= min.Z && at.Z <= max.Z, "respawned outside the blue safe zone");
        }

        // 协议 v114：快照头里带自己此刻的阵营（客户端的预测与索敌跟着换）
        [Fact]
        public void TheSnapshotTellsEachPlayerWhichSideTheyAreOnNow()
        {
            int[] e; var s = Open(1, out e); int a = e[0];
            var buf = new byte[65536];
            Func<int> side = () => { var w = new W(buf); Proto.WriteSnapshot(ref w, s, a, s.E[a].Faction, null); var r = new R(buf, 0, w.N); r.U8(); return Proto.ReadSnapshotHeader(ref r).Faction; };
            Assert.Equal(StationLayout.Visitors, side());
            s.E[a].M.Pos = new Vec2(StationLayout.CageMin.X + StationLayout.CageSize - 3f, Mid.Z); s.Step();
            Assert.Equal(StationLayout.Blue, side());
        }

        // MAP-01、02、05：笼子里有公共八角笼的掩体模板；每 10 回合换一张——只换笼子里面，笼子里的人回己方安全区，笼子外面的人和墙都不动
        [Fact]
        public void TheCageHasCoverTemplatesAndRotatingThemTouchesOnlyTheCage()
        {
            int[] e; var s = Open(2, out e); int a = e[0], b = e[1];
            var m = StationLayout.CageMin; int size = (int)StationLayout.CageSize;
            Func<int> cover = () => { int n = 0; for (int z = (int)m.Z; z < (int)m.Z + size; z++) for (int x = (int)m.X; x < (int)m.X + size; x++) if (StationLayout.InCage(new Vec2(x + 0.5f, z + 0.5f)) && s.Terrain.Kind(x, z) == 1) n++; return n; };
            Func<int> outside = () => { int n = 0; for (int z = 0; z < (int)StationLayout.Width; z++) for (int x = 0; x < (int)StationLayout.Circ; x++) if (!StationLayout.InCage(new Vec2(x + 0.5f, z + 0.5f)) && s.Terrain.Kind(x, z) == 1) n++; return n; };
            Assert.True(cover() > 20, "no cover inside the cage");
            foreach (var zv in s.Rules.Zones) for (float x = zv.Min.X + 0.5f; x < zv.Max.X; x += 1f) for (float z = zv.Min.Z + 0.5f; z < zv.Max.Z; z += 1f) Assert.NotEqual(1, s.Terrain.Kind((int)x, (int)z));
            s.E[a].M.Pos = new Vec2(Mid.X - 1f, Mid.Z + 14f); s.Step();
            Assert.Equal(StationLayout.Red, s.E[a].Faction);
            var bAt = s.E[b].M.Pos; int before = cover(), walls = outside(), index = s.TerrainIndex;
            s.RotateTerrain();
            Assert.NotEqual(index, s.TerrainIndex);
            Assert.NotEqual(before, cover());
            Assert.Equal(walls, outside());
            Assert.Equal(bAt.X, s.E[b].M.Pos.X); Assert.Equal(StationLayout.Visitors, s.E[b].Faction);
            var red = s.Rules.Zones[0];
            Assert.True(s.E[a].M.Pos.X >= red.Min.X && s.E[a].M.Pos.X <= red.Max.X, "the fighter was not sent back to the red safe zone");
        }

        // ARE-21、22、23、29、32：连续两个回合结束时都有金边——移出笼子（人还在站里，在自己那道门外），带着金边、变大，10 分钟；再进笼子就没了
        [Fact]
        public void TwoGoldenRoundsInARowSendsYouOutOfTheCageGoldenAndBigger()
        {
            int[] e; var s = Open(2, out e); int a = e[0], b = e[1];
            s.E[a].M.Pos = new Vec2(Mid.X - 1f, Mid.Z + 14f); s.E[b].M.Pos = new Vec2(Mid.X + 1f, Mid.Z + 14f); s.Step();
            int round = s.RoundIndex;
            for (int r = 0; r < 2; r++)
            {
                s.E[a].RoundKills = 1; s.E[a].Golden = true;
                int guard = 0; while (s.RoundIndex == round + r && guard++ < 100000) { s.E[a].RoundKills = 1; s.E[a].Golden = true; s.Step(); }
                if (r == 0) Assert.Equal(StationLayout.Red, s.E[a].Faction);
            }
            Assert.Equal(StationLayout.Visitors, s.E[a].Faction);
            Assert.True(s.E[a].Deployed && s.E[a].Alive);
            Assert.False(StationLayout.InCageOrGate(s.E[a].M.Pos));
            Assert.True(s.E[a].M.Pos.X < StationLayout.CageMin.X, "not put outside the red gate");
            Assert.True(s.E[a].Golden && s.CageHonored(a));
            Assert.Equal(StationLayout.Blue, s.E[b].Faction);   // 别人不受影响
            for (int k = 0; k < 200; k++) s.Step();
            Assert.True(s.CageHonored(a));   // 过了回合边界、别人有击杀，都不会丢
            // 立刻能再进；进去金边与变大就没了
            s.E[a].M.Pos = new Vec2(StationLayout.CageMin.X + 3f, Mid.Z); s.Step();
            Assert.Equal(StationLayout.Red, s.E[a].Faction); Assert.False(s.E[a].Golden);
            s.E[a].M.Pos = new Vec2(StationLayout.CageMin.X - 4f, Mid.Z); s.Step(); s.Step();
            Assert.Equal(StationLayout.Visitors, s.E[a].Faction); Assert.False(s.CageHonored(a));
        }

        // STN-R24、MAP-01、ARE-05：笼子里的掩体和公共八角笼的一样矮（跳得上去），站里别的墙和围栏到顶；笼子里飞行限高照八角笼，笼子外面是站里的顶高
        [Fact]
        public void CoverInsideTheCageIsLowAndTheFlightCeilingThereIsTheOctagons()
        {
            int[] e; var s = Open(1, out e);
            var m = StationLayout.CageMin; int size = (int)StationLayout.CageSize;
            float arena = Terrain.ArenaCoverHeight;   // 八角笼掩体的高度（跳得上去）
            int low = 0;
            for (int z = (int)m.Z; z < (int)m.Z + size; z++)
                for (int x = (int)m.X; x < (int)m.X + size; x++)
                    if (StationLayout.InCage(new Vec2(x + 0.5f, z + 0.5f)) && s.Terrain.Kind(x, z) == 1) { low++; Assert.Equal(arena, s.Terrain.Height(x, z)); }
            Assert.True(low > 20);
            Assert.Equal(StationLayout.Ceiling, s.Terrain.Height((int)m.X - 1, (int)m.Z + 16));          // 围栏到顶
            Assert.Equal(StationLayout.Ceiling, s.Terrain.Height((int)StationLayout.RoomLen, 10));        // 隔墙到顶
            Assert.Equal(MatchRuleSet.OctagonCeiling, s.Terrain.CeilingAt(Mid, s.Rules.Ceiling));
            Assert.Equal(StationLayout.Ceiling, s.Terrain.CeilingAt(new Vec2(m.X - 5f, Mid.Z), s.Rules.Ceiling));
            // 客户端收到场地时走同一处（UseShellTemplate）：两边的高度一样
            var t = new Terrain((int)StationLayout.Circ); t.UseShellTemplate(s.Rules.TerrainTemplates[0]);
            Assert.Equal(arena, t.CoverTop((int)Mid.X, (int)Mid.Z)); Assert.Equal(StationLayout.Ceiling, t.CoverTop(10, 10));
        }

        // ARE-03、ARE-10、ARE-12、STN-R25：进站穿着自己那一身；笼子里主武器肉鸽全 6 级、副武器全 5 级，出来回到装备自带的；
        // 只有在笼子外面、站在公共大厅的储物箱跟前才能换装备，笼子里不能换；储物箱是固定的功能物件，在公共空间里、不在笼子里
        [Fact]
        public void GearIsYourOwnRogueIsMaxedInsideTheCageAndGearChangesOnlyAtTheStorageBox()
        {
            int[] e; var s = Open(1, out e); int a = e[0], q = s.SlotOf[a];
            Assert.True(s.GrowthOn);
            var mine = Loadout.Parse("weapon:rifle:2-1-0;sec:mine");
            s.Wear(a, mine);
            Assert.Equal(2, s.RogMain[q][Rog.Range]); Assert.Equal(0, s.RogSec[q][Rog.Range]);
            int box = Array.FindIndex(StationProps.All, p => p.Use == StationUse.Storage);
            Assert.True(box >= 0 && StationProps.All[box].Functional && StationProps.All[box].Solid);
            Assert.Equal(StationRoomKind.Hall, StationLayout.KindOf(StationProps.All[box].Ring, StationProps.All[box].Room));
            Assert.False(StationLayout.InCageOrGate(StationProps.All[box].Centre));
            var other = Loadout.Parse("weapon:sword:1-0-0;sec:smoke");
            string why;
            // 不在储物箱跟前：换不了
            s.E[a].M.Pos = new Vec2(StationLayout.CageMin.X - 4f, Mid.Z); s.Step();
            Assert.Equal(WearResult.NotInFort, s.TryWear(a, other, out why));
            // 进笼子：全满
            s.E[a].M.Pos = new Vec2(StationLayout.CageMin.X + 3f, Mid.Z); s.Step();
            Assert.Equal(StationLayout.Red, s.E[a].Faction);
            for (int d = 0; d < Rog.Dims; d++) { Assert.Equal(s.Rules.Growth.MainMax, s.RogMain[q][d]); Assert.Equal(s.Rules.Growth.SecMax, s.RogSec[q][d]); }
            Assert.Equal(s.Rules.Growth.MainMax, s.E[a].M.RogSpeed);
            Assert.Equal(WearResult.NotInFort, s.TryWear(a, other, out why));   // 笼子里不能换（ARE-12）
            // 出来：回到装备自带的
            s.E[a].M.Pos = new Vec2(StationLayout.CageMin.X - 4f, Mid.Z); s.Step(); s.Step();
            Assert.Equal(StationLayout.Visitors, s.E[a].Faction);
            Assert.Equal(2, s.RogMain[q][Rog.Range]); Assert.Equal(1, s.RogMain[q][Rog.Speed]); Assert.Equal(0, s.RogSec[q][Rog.Range]);
            Assert.Equal(1, s.E[a].M.RogSpeed);
            // 站到储物箱跟前：能换，没有冷却
            var c = StationProps.All[box].Centre;
            s.E[a].M.Pos = new Vec2(c.X + StationProps.All[box].HalfAlong + 1.5f, c.Z); s.Step();
            Assert.Equal(WearResult.Ok, s.TryWear(a, other, out why));
            Assert.Equal(WearResult.Ok, s.TryWear(a, mine, out why));
        }
    }
}
