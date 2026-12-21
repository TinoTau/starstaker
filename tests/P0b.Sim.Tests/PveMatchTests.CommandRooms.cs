// 一座堡垒里有几间指挥室（加建出来的）：每一间都是全功能（STN-R80，用户 2026-12-21：“加建的指挥室应该拥有全功能，并且可以让玩家选择复活在哪一间”）。
// 一间指挥室的堡垒和以前逐项相同，由原来的指挥室测试（PveMatchTests.Command.cs、CommandBox.cs）看着。
using System;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        static int FortPiece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }

        /// <summary>一段墙、一座能源设施、两间指挥室的堡垒，开一局安静的 PvE；p 是入场的守方玩家（在第 0 间里）。</summary>
        /// <summary>一段墙、一座能源设施、两间指挥室的堡垒：登记好的名字（Pve.Fort.Layout 用）。</summary>
        internal static string TwoCommandRoomFort()
        {
            var e = new VehicleEditor(true) { Name = "two command rooms" };
            e.PlaceOnGround(FortPiece("wall 8 m"), 0f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(FortPiece("energy facility"), 14f, -12f, 0f, 0f, 0f);
            e.PlaceOnGround(FortPiece("command room"), -14f, 12f, 0f, 0f, 0f);
            e.PlaceOnGround(FortPiece("command room"), 14f, 12f, 0f, 0f, 0f);
            return Forts.Register(e.ToBlueprint(), MatchRuleSet.Create("pve-zone"));
        }
        static MatchRuleSet TwoCommandRoomRules() { return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + TwoCommandRoomFort() } }); }

        static Simulation TwoCommandRooms(out MatchRuleSet r, out Log log, out int p)
        {
            r = Quiet(TwoCommandRoomRules());
            var s = Indoors(r, out log, out p);
            Assert.Equal(2, s.Terrain.CommandRooms.Length);
            Assert.NotEqual(s.Terrain.CommandBuildingOf(0), s.Terrain.CommandBuildingOf(1));
            Assert.Equal(0, s.CommandOf(p));
            return s;
        }

        /// <summary>把人放到第 room 间指挥室的复活点上（屋里）。</summary>
        static void PutInCommandRoom(Simulation s, int e, int room)
        {
            Vec2 at = s.Terrain.CommandRespawn(room);
            Put(s, e, at.X, at.Z);
            Assert.Equal(room, s.CommandOf(e));
        }

        static void Wreck(Simulation s, int building) { s.Damage(-1, -1, 0, s.FortBuildingEntity(building), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 2f, 0, 0, -1); }

        // STN-R80：加建的那一间里也有储物箱（换装、存素材）和传送门（绑同一批载具，每间一排）；每一间有传送门的指挥室各按扇数耗电（ARC-R366）
        [Fact]
        public void AnAddedCommandRoomHasItsOwnStorageBoxAndPortals()
        {
            MatchRuleSet r; Log log; int p;
            var s = TwoCommandRooms(out r, out log, out p);
            var t = s.Terrain; var c = r.Pve.Fort.Command; int q = s.SlotOf[p];
            Assert.True((t.CommandBox(0) - t.CommandBox(1)).Len > 10f);
            PutInCommandRoom(s, p, 1);
            // 第 1 间的储物箱：站到旁边能换装、能存素材；第 0 间箱子的位置和它无关
            s.MaterialsOf[q][2] = 7;
            Assert.False(s.AtCommandBox(p));
            WalkTo(s, p, t.CommandBox(1), () => s.AtCommandBox(p));
            Assert.True(s.AtCommandBox(p)); Assert.True(s.CanSwitchHere(p)); Assert.Equal(1, s.CommandOf(p));
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.Equal(0, s.MaterialsOf[q][2]); Assert.Equal(7, s.StoredOf[q][2]);
            // 传送门：第 1 个名额的载具在场——两间里的第 1 扇门都能用，两间各多耗一扇门的电
            int n = Simulation.VehicleSlotCount(r);
            Assert.True(n >= 2);
            Stand(s, p, 0.2);
            float before = s.PowerDemand;
            int car = s.VehicleFirst + 1;
            Vec2 front = t.FortCentre + new Vec2(t.FortHalf + 60f, 0f);
            Put(s, car, front.X, front.Z);
            Stand(s, p, 0.2);
            Assert.True(s.PortalWorks(0, 1)); Assert.True(s.PortalWorks(1, 1)); Assert.False(s.PortalWorks(1, 0)); Assert.Equal(1 << 1, s.PortalMask);
            Assert.Equal(before + 2f * c.PortalPower, s.PowerDemand);
            // 站在第 1 间的第 1 扇门上按交互键：到了车旁边
            WalkTo(s, p, t.CommandPortal(1, 1, n), () => s.PortalUnder(p) == 1);
            Assert.Equal(1, s.PortalUnder(p)); Assert.Equal(1, s.CommandOf(p));
            s.SubmitInteract(p); Stand(s, p, 0.1);
            Assert.False(s.Sheltered(p));
            Assert.True((s.E[p].M.Pos - front).Len <= c.PortalLanding + 1f);
            // 第 1 间被打成废墟：它的门不能用了，第 0 间的照常；只剩一间在耗传送门的电
            Wreck(s, t.CommandBuildingOf(1)); Stand(s, p, 0.2);
            Assert.False(s.PortalWorks(1, 1)); Assert.True(s.PortalWorks(0, 1)); Assert.Equal(1 << 1, s.PortalMask);
            Assert.Equal(before + c.PortalPower, s.PowerDemand);
        }

        // STN-R80：出生、复活后第一次从哪一间的大门走出来都有 30 秒无敌（ARC-R356、R373）；离那一间的大门远了就没了
        [Fact]
        public void WalkingOutOfAnAddedCommandRoomGivesTheFirstExitProtection()
        {
            MatchRuleSet r; Log log; int p;
            var s = TwoCommandRooms(out r, out log, out p);
            var t = s.Terrain; var room = t.CommandRoomOf(1);
            PutInCommandRoom(s, p, 1);
            Assert.True(s.Sheltered(p)); Assert.Equal(0, s.E[p].M.SafeLeft);
            WalkTo(s, p, t.CommandPoint(1, 0f, 0f)); WalkTo(s, p, room.Door); WalkTo(s, p, room.DoorOut);
            Assert.False(s.Sheltered(p));
            Assert.True(s.E[p].M.SafeLeft > 0);
            Assert.True(t.NearCommandRoom(Terrain.MainRoom, s.E[p].M.Pos, s.E[p].M.Y));
            // 走远（离两间的大门都超过 SafeRadius）：无敌没了
            Vec2 far = room.Point(room.Box.Half.X + r.Pve.Fort.Command.SafeRadius + 3f, 0f);
            Assert.True((far - t.CommandRoomOf(0).Door).Len > r.Pve.Fort.Command.SafeRadius);
            WalkTo(s, p, far);
            Assert.Equal(0, s.E[p].M.SafeLeft);
        }

        // STN-R80：问“指挥室还在不在”改成“还有任何一间”（ARC-R352“全部指挥室被毁就不能复活”）；没选过复活在哪一间是序号最小的那一间，它被打掉了退到还在的序号最小的一间
        [Fact]
        public void RespawnMovesToTheNextCommandRoomAndStopsOnlyWhenEveryOneIsGone()
        {
            MatchRuleSet r; Log log; int p;
            var s = TwoCommandRooms(out r, out log, out p);
            var t = s.Terrain;
            Assert.Equal(0, t.CommandToSpawn(0)); Assert.Equal(1, t.CommandToSpawn(1)); Assert.Equal(0, t.CommandToSpawn(7));
            Wreck(s, t.CommandBuildingOf(0)); Stand(s, p, 0.2);
            Assert.False(t.CommandAlive(0)); Assert.True(t.CommandAlive(1)); Assert.True(t.CommandRoomOpen);
            Assert.False(s.Sheltered(p)); Assert.Equal(1, t.CommandToSpawn(0));
            s.Damage(-1, -1, 0, p, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.False(s.E[p].Alive);
            Run(s, r.RespawnSec + 1);
            Assert.True(s.E[p].Alive); Assert.Equal(1, s.CommandOf(p));
            Assert.True((s.E[p].M.Pos - t.CommandRespawn(1)).Len < 1f);
            // 最后一间也没了：不能复活，对局不因此结束（ARC-R362）
            Wreck(s, t.CommandBuildingOf(1)); Stand(s, p, 0.2);
            Assert.False(t.CommandRoomOpen); Assert.Equal(-1, t.CommandToSpawn(0));
            s.Damage(-1, -1, 0, p, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Run(s, r.RespawnSec * 3 + 1);
            Assert.False(s.E[p].Alive);
            Assert.False(s.Ended); Assert.NotEqual(PvePhase.Lost, s.Phase);
        }

        static void Slay(Simulation s, int e) { Outdoors.Out(s, e); s.E[e].M.SafeLeft = 0; s.Damage(-1, -1, 0, e, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1); Assert.False(s.E[e].Alive); }

        // STN-R80：“可以让玩家选择复活在哪一间”——选了就一直用这一间（不选用上次的）；只能选还在的；选的那一间被打掉了退到还在的序号最小的一间；选“自动”回到序号最小的
        [Fact]
        public void APlayerRespawnsInTheCommandRoomTheyChose()
        {
            MatchRuleSet r; Log log; int p;
            var s = TwoCommandRooms(out r, out log, out p);
            var t = s.Terrain; int q = s.SlotOf[p];
            Assert.Equal(-1, s.SpawnChoiceOf(q));
            s.SubmitSpawnChoice(p, 7); Stand(s, p, 0.1); Assert.Equal(-1, s.SpawnChoiceOf(q));   // 没有这一间：不理
            s.SubmitSpawnChoice(p, 1); Stand(s, p, 0.1); Assert.Equal(1, s.SpawnChoiceOf(q));
            Slay(s, p); Run(s, r.RespawnSec + 1);
            Assert.True(s.E[p].Alive); Assert.Equal(1, s.CommandOf(p));
            // 不再选：下一次还是这一间
            Slay(s, p); Run(s, r.RespawnSec + 1);
            Assert.Equal(1, s.CommandOf(p));
            // 选“自动”：回到序号最小的那一间
            s.SubmitSpawnChoice(p, Simulation.AutoSpawn); Stand(s, p, 0.1); Assert.Equal(-1, s.SpawnChoiceOf(q));
            Slay(s, p); Run(s, r.RespawnSec + 1);
            Assert.Equal(0, s.CommandOf(p));
            // 选的那一间被打掉：退到还在的那一间；被打掉的那一间选不上
            s.SubmitSpawnChoice(p, 1); Stand(s, p, 0.1);
            Wreck(s, t.CommandBuildingOf(1)); Stand(s, p, 0.2);
            Slay(s, p); Run(s, r.RespawnSec + 1);
            Assert.True(s.E[p].Alive); Assert.Equal(0, s.CommandOf(p));
            s.SubmitSpawnChoice(p, Simulation.AutoSpawn); Stand(s, p, 0.1);
            s.SubmitSpawnChoice(p, 1); Stand(s, p, 0.1); Assert.Equal(-1, s.SpawnChoiceOf(q));
        }

        // 协议 v139：堡垒里有不止一间指挥室时，守方的客户端收到各间的复活点和自己选的是第几间；选用的是产区 PvP 选复活点的那一条消息（CSpawn）。只有一间的堡垒不发这一格
        [Fact]
        public void TheClientLearnsTheCommandRoomsAndItsOwnChoiceOverTheWire()
        {
            foreach (bool two in new[] { true, false })
            {
                var r = two ? TwoCommandRoomRules() : Pve(Landform.Plain, 1);
                var host = new ArenaHost(r, 0); var pipe = new Pipe(); var buf = new byte[64]; double now = 0;
                int id = host.Connect(pipe);
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
                host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), now);
                Action<double> run = sec => { for (int k = 0; k < (int)(sec * r.TickHz); k++) { now += 1000.0 / r.TickHz; pipe.Now = now; host.Tick(now); } };
                run(2.0);
                var t = host.Sim.Terrain; var g = pipe.Core.Growth;
                Assert.True(g.Seen);
                if (!two) { Assert.Single(t.CommandRooms); Assert.Null(pipe.Core.Growth.SpawnPoints); continue; }
                Assert.Equal(2, pipe.Core.Growth.SpawnPoints.Length); Assert.Equal(-1, pipe.Core.Growth.SpawnChoice);
                for (int k = 0; k < 2; k++) Assert.True((pipe.Core.Growth.SpawnPoints[k] - t.CommandRespawn(k)).Len < 0.1f);
                host.Receive(id, buf, pipe.Core.WriteSpawnChoice(buf, 1), now);
                run(1.0);
                Assert.Equal(1, pipe.Core.Growth.SpawnChoice);
                Assert.Equal(1, host.Sim.SpawnChoiceOf(host.Sim.SlotOf[pipe.Core.Entity]));
            }
        }
    }
}
