// 空中堡垒第四步（ARC-R417、R399）：光柱里站了几成随快照头下发（画人原地升起）；编辑器里看浮空组升起来的样子。
using System;
using Xunit;
using StarStaker.Sim.Net;

namespace StarStaker.Sim.Tests
{
    public class AirFortViewTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }

        static VehicleEditor Fort(out int energy, out int slab, out int lifter)
        {
            var e = new VehicleEditor(true) { Name = "air fort view" };
            energy = e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 6f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("command room"), slab, n, hit, 0f, 0f, 0f);
            Assert.Equal(slab, e.Ray(V(6f, 0.5f, 20f), V(0f, 0f, -1f), out hit, out n));
            lifter = e.Attach(Piece("float component (lifts what it is glued to)"), slab, n, hit, 0f, 0f, 0f);
            return e;
        }

        // ARC-R417：光柱吸人要有动画——谁在第几处光柱的哪一头站了几成，写进快照头，读出来一样；没人站着时名单是空的
        [Fact]
        public void TheSnapshotHeaderSaysWhoStandsInWhichLightColumnAndHowFar()
        {
            int energy, slab, lifter;
            string name = Forts.Register(Fort(out energy, out slab, out lifter).ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            for (int k = 0; k < 6; k++) s.Step();
            Func<SnapshotHeader> header = () =>
            {
                var w = new W(new byte[Proto.MaxMessage]);
                Proto.WriteSnapshot(ref w, s, me, s.E[me].Faction, null);
                var rd = new R(w.B, 0, w.N); rd.U8();
                return Proto.ReadSnapshotHeader(ref rd, false, false, true);
            };
            Assert.Empty(header().ColEntity);
            Vec2 down = s.Terrain.FortColumnBase(0);
            s.E[me].M.Pos = down; s.E[me].M.Y = s.Terrain.FieldHeight(down.X, down.Z); s.E[me].M.PeakY = s.E[me].M.Y; s.E[me].M.Vel = new Vec2(0f, 0f); s.E[me].M.VelY = 0f;
            for (int k = 0; k < s.Rules.TickHz; k++) s.Step();   // 站了 1 秒：一半
            var h = header();
            Assert.Single(h.ColEntity); Assert.Equal(me, h.ColEntity[0]); Assert.Equal(0, h.ColAt[0]); Assert.False(h.ColFromTop[0]);
            Assert.InRange(h.ColProgress[0], 0.4f, 0.6f);
            Assert.Equal(s.ColumnProgress01(s.SlotOf[me]), h.ColProgress[0], 2);
        }

        // ARC-R399：编辑器里看升起来的样子——只有浮空组里的零件变高，变高的就是对局里的高度；别的一丝不动，蓝图本身不变
        [Fact]
        public void TheEditorShowsTheFloatingGroupLiftedWithoutChangingTheBlueprint()
        {
            int energy, slab, lifter;
            var e = Fort(out energy, out slab, out lifter);
            var spec = e.FortSpec(R);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.Equal(e.Parts.Count, spec.LiftGroup.Length);
            float h = R.Pve.Fort.FloatHeight;
            var up = e.Lifted(spec.LiftGroup, spec.LiftHeight, 1f);
            Assert.Equal(e.Parts[slab].Pos.Y + h, up[slab].Pos.Y, 4); Assert.Equal(e.Parts[lifter].Pos.Y + h, up[lifter].Pos.Y, 4);
            Assert.Equal(e.Parts[energy].Pos.Y, up[energy].Pos.Y);
            Assert.Equal(e.Parts[slab].Pos.X, up[slab].Pos.X); Assert.Equal(e.Parts[slab].Pos.Z, up[slab].Pos.Z);
            Assert.Equal(spec.LiftGroup[slab], e.FortSpec(R).LiftGroup[slab]);   // 蓝图没变：再量一次还是原样
            Assert.True(e.Parts[slab].Pos.Y < 1f);
        }

        static void StandAt(Simulation s, int e, Vec2 at, float y)
        {
            s.E[e].M.Room = (byte)Terrain.MainRoom; s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0f, 0f);
            s.E[e].M.Y = y; s.E[e].M.PeakY = y; s.E[e].M.VelY = 0f;
        }
        static void Run(Simulation s, double sec) { for (int k = 0; k < (int)Math.Round(sec * s.Rules.TickHz); k++) s.Step(); }

        // ARC-R425：游历（安保测试）时站在光柱图案里，两样都行——不选就什么都不发生；选“进堡垒内部”才升上去，选“渗透”才开始数那 5 秒
        [Fact]
        public void OnASecurityTestThePlayerInTheLightColumnChoosesBetweenGoingInsideAndInfiltrating()
        {
            int energy, slab, lifter;
            var bp = Fort(out energy, out slab, out lifter).ToBlueprint();
            bp.Inner = new[] { new BuildingLevel { Part = slab, Entry = InnerEntry.WallPanel, Level = "side-test" } };
            string name = Forts.Register(bp, R);
            var r = MatchRuleSet.Create("pve-infiltration-test", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            r.Infiltration.Mode = InfiltrationMode.SecurityTest;
            var s = new Simulation(r);
            int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            var t = s.Terrain; int q = s.SlotOf[me];
            Run(s, 0.2);
            Vec2 down = t.FortColumnBase(0); float ground = t.FortColumnBaseY(0);
            Assert.Equal(t.FieldHeight(down.X, down.Z), ground, 3);
            // 站着不选：既不升上去，也不进内部世界
            StandAt(s, me, down, ground);
            int warps = s.E[me].M.Warps;
            Run(s, r.Infiltration.EnterSec + 1);
            Assert.True(s.ColumnAsks(q)); Assert.Equal(0, s.ColumnOf(q));
            Assert.Equal(warps, (int)s.E[me].M.Warps); Assert.False(s.IsAway(me)); Assert.Equal(0f, s.InfiltrateProgress01(q)); Assert.Equal(0f, s.ColumnProgress01(q));
            // 选“进堡垒内部”：2 秒以后到了上面
            s.SubmitColumnChoice(me, Simulation.ColumnEnter);
            Run(s, 1); Assert.False(s.ColumnAsks(q)); Assert.InRange(s.ColumnProgress01(q), 0.3f, 0.7f);
            Run(s, 1.3);
            Vec2 up; float upY; Assert.True(t.FortColumnTop(0, out up, out upY));
            Assert.Equal(upY, s.E[me].M.Y, 1); Assert.False(s.IsAway(me));
            // 回到地面那一头（先在别处站一下），这次选“渗透”：5 秒以后进了浮空的外墙
            StandAt(s, me, down + new Vec2(-8f, 0f), t.FieldHeight(down.X - 8f, down.Z)); Run(s, 0.2);
            StandAt(s, me, down, ground); Run(s, 0.2);
            Assert.True(s.ColumnAsks(q));
            warps = s.E[me].M.Warps;
            s.SubmitColumnChoice(me, Simulation.ColumnInfiltrate);
            Run(s, r.Infiltration.EnterSec + 0.3);
            Assert.True(s.IsAway(me)); Assert.Equal(t.Fort.UnitOfSolid[slab], s.InnerAway[q]);
            Assert.Equal(warps, (int)s.E[me].M.Warps);
            // 没在等着选的时候发来的选择不算数
            s.SubmitColumnChoice(me, Simulation.ColumnEnter); Run(s, 0.1);
            Assert.True(s.IsAway(me));
            // 游历里都是游客（ARC-R428）：不是守方阵营的人站进来也一样——不会自己开始渗透，也能选“进堡垒内部”
            s.ReturnFromInner(me, false);
            s.E[me].Faction = (byte)(r.Pve.Defenders == 0 ? 1 : 0);   // 这套规则里玩家阵营只有守方一个：硬改成另一个阵营，看的是“不看阵营”
            Assert.NotEqual(r.Pve.Defenders, (int)s.E[me].Faction);
            StandAt(s, me, down + new Vec2(-8f, 0f), t.FieldHeight(down.X - 8f, down.Z)); Run(s, 0.2);
            StandAt(s, me, down, ground);
            Run(s, r.Infiltration.EnterSec + 1);
            Assert.True(s.ColumnAsks(q)); Assert.False(s.IsAway(me)); Assert.Equal(0f, s.InfiltrateProgress01(q));
            s.SubmitColumnChoice(me, Simulation.ColumnEnter);
            Run(s, 2.3);
            Assert.Equal(upY, s.E[me].M.Y, 1);
            // r323（Unity 里看到的）：从上面那一头坐光柱下来，站在地面的圈里不动——不问、不升，也不会自己开始渗透（ARC-R428）
            StandAt(s, me, up + new Vec2(3f, 0f), upY); Run(s, 0.2);
            StandAt(s, me, up, upY); Run(s, 2.3);
            Assert.Equal(ground, s.E[me].M.Y, 1); Assert.Equal(0f, (s.E[me].M.Pos - down).Len, 2);
            Run(s, r.Infiltration.EnterSec + 1);
            Assert.False(s.ColumnAsks(q)); Assert.False(s.IsAway(me)); Assert.Equal(0f, s.InfiltrateProgress01(q)); Assert.Equal(ground, s.E[me].M.Y, 1);
            // 站在入口那一圈里、光柱圈外面：也不会自己开始渗透
            Assert.True(r.Infiltration.EntranceRadius > r.Pve.Fort.ColumnRadius + 0.2f);
            Vec2 rim = down + new Vec2(0f, -(r.Pve.Fort.ColumnRadius + 0.2f));
            StandAt(s, me, rim, t.FieldHeight(rim.X, rim.Z));
            Run(s, r.Infiltration.EnterSec + 1);
            Assert.False(s.IsAway(me)); Assert.Equal(0f, s.InfiltrateProgress01(q));
        }

        // ARC-R426：光柱地面那一头落在一栋没浮起来的建筑上时，图案在它的房顶上；站在房顶上的图案里照样升上去，站在旁边的地面上不算
        [Fact]
        public void TheLightColumnOverAGroundBuildingStartsOnItsRoof()
        {
            var e = new VehicleEditor(true) { Name = "air fort over roof" };
            e.PlaceOnGround(Piece("energy facility"), -14f, -8f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -14f, 8f, 0f, 0f, 0f);
            int post = e.PlaceOnGround(Piece("wall post 2 m"), 10f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(post, e.Ray(V(10f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));      // 墙柱顶上横一根梁
            int beam = e.Attach(Piece("beam 2 x 8 m"), post, n, hit, 0f, 0f, 0f);
            Assert.Equal(beam, e.Ray(V(30f, 6.5f, 0f), V(-1f, 0f, 0f), out hit, out n));     // 梁朝 +x 的那一头粘浮空组件（悬在半空）
            int lifter = e.Attach(Piece("float component (lifts what it is glued to)"), beam, n, hit, 0f, 0f, 0f);
            int low = e.PlaceOnGround(Piece("slab 4 x 4 m"), e.Parts[lifter].Pos.X, 0f, 0f, 0f, 0f);   // 浮空组件正下方的一块矮板（不挨着墙柱和梁）：留在地面上
            var spec = e.FortSpec(R);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.True(spec.LiftGroup[post] >= 0); Assert.Equal(-1, spec.LiftGroup[low]);
            string name = Forts.Register(e.ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            var t = s.Terrain;
            Run(s, 0.2);
            Assert.True(t.FortColumnOn(0));
            Vec2 down = t.FortColumnBase(0); var roof = t.Fort.Solids.Items[low];
            Assert.InRange(down.X, roof.Min.X, roof.Max.X); Assert.InRange(down.Z, roof.Min.Z, roof.Max.Z);
            Assert.Equal(roof.Max.Y, t.FortColumnBaseY(0), 3);                              // 图案在矮板的顶上
            Assert.True(t.FortColumnBaseY(0) > t.FieldHeight(down.X, down.Z) + 0.5f);
            // 站在房顶上的图案里：2 秒以后到了上面
            StandAt(s, me, down, roof.Max.Y); Run(s, 2.2);
            Vec2 up; float upY; Assert.True(t.FortColumnTop(0, out up, out upY));
            Assert.Equal(upY, s.E[me].M.Y, 1);
            Assert.Equal(t.Fort.Solids.Items[beam].Max.Y, upY, 3);                         // 梁的顶上
        }
    }
}
