// 占领成功的整条路（代码审查 12-17 第四节“最该补的”）：对局里打赢 → 房间交出结算（ArenaHost.PveSettled）→ 服务器同一笔结算里把这一号归他
// （EstateStore.Settle 的 claimBy，服务器 Rooms.AddRoom 接的就是这一句）→ 存下打完时立着的那一座、每块零件的损伤、留下的机器人和载具 → 下一局摆得回来。
using System;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Sim.Tests;
using StarStaker.Telemetry;
using Xunit;

namespace P0b.Sim.Tests
{
    public class ClaimChainTests
    {
        const string Me = FortBuildNetTests.Me, Other = FortBuildNetTests.Other, FortId = FortBuildNetTests.FortId;

        static string TempFile(string name) { string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "starstaker-claim-" + Guid.NewGuid().ToString("N")); System.IO.Directory.CreateDirectory(dir); return System.IO.Path.Combine(dir, name); }


        /// <summary>存着的那座堡垒里，种类是 kind 的那一栋（一栋只有这一种设施）。</summary>
        static int PieceOf(Blueprint bp, FacilityKind kind)
        {
            for (int u = 0; u < BuildPiece.Count(bp); u++) foreach (var part in BuildPiece.Of(bp, u).Parts) if (part.Class == PartClass.Facility && part.Kind == kind) return u;
            throw new InvalidOperationException("the test fortress has no " + kind);
        }

        static void Place(FortBuildNetTests.Room room, InnerTests.NetPipe a, int ida, int piece)
        {
            var bp = Blueprint.Parse(room.Host.FortSource(Me, FortId));
            var at = FortBuildTests.Spot(room.Host.Sim, a.Core.Entity, BuildPiece.Of(bp, piece));
            room.Host.Receive(ida, room.Buf, a.Core.WriteBuildPlace(room.Buf, FortId, piece, at.X, at.Z, 0), room.Now);
            Assert.True(a.Core.BuildOk, a.Core.BuildReason);
            room.Run(0.1);
        }

        [Fact]
        public void WinningAClaimStoresTheFortressItsDamageAndTheRobotsAndVehiclesLeftStanding()
        {
            var slot = ColonyWorld.FirstNative();
            using (var estates = new EstateStore(TempFile("zones.db"), MatchRuleSet.Create("pve-zone").Materials))
            {
                var room = FortBuildNetTests.Open(400, 400, slot);
                bool took = false;
                room.Host.PveSettled = s => { room.Settled = s; took = estates.Settle(null, null, s, slot, Me); };   // 和服务器 Rooms.AddRoom 接的同一句
                var a = room.Connect(Me, out int ida); room.Connect(Other, out int idb);
                room.Run(0.3);
                var sim = room.Host.Sim; int me = a.Core.Entity; int natives = sim.Terrain.FortBuildings;
                // 当场建：一段外墙、一座能源、一座载具车间；摆一台远程机器人；车间建好以后造一辆车
                FortBuildNetTests.PlaceWall(room, a, ida);
                var bp = Blueprint.Parse(room.Host.FortSource(Me, FortId));
                Place(room, a, ida, PieceOf(bp, FacilityKind.Energy));
                Place(room, a, ida, PieceOf(bp, FacilityKind.VehicleWorkshop));
                room.Run(sim.Rules.Pve.Build.Seconds + 1.0);
                var stock = new int[sim.Rules.Materials.Length]; for (int m = 0; m < stock.Length; m++) stock[m] = 100;
                sim.SetWarehouse(me, stock);   // 操纵杆要稀有素材（TPL-R32），这间房只带了普通、高级的
                const string CarId = "00000000000000cc";
                room.Host.VehicleSource = id => id == CarId ? Vehicles.Buggy().ToText() : null;
                room.Host.Receive(ida, room.Buf, a.Core.WriteBuildVehicle(room.Buf, CarId), room.Now);   // 和客户端同一条路造车（新的蓝图发给所有人）
                room.Run(0.1);
                Assert.Single(sim.KeptVehicleUnits(out int shown));
                var near = sim.E[me].M.Pos + new Vec2(-6f, 0f);
                Assert.Null(sim.PlaceRobot(me, MatchRuleSet.UnitRobotRanged, near.X, near.Z));
                room.Run(sim.Rules.Pve.Build.RobotSeconds + 0.5);
                Assert.Single(sim.KeptRobotUnits());
                // 玩家建的那段外墙打掉一半
                int wall = natives;
                sim.Damage(-1, -1, 0, sim.FortBuildingEntity(wall), sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], sim.E[sim.FortBuildingEntity(wall)].Shield * 0.5f, 0, 0, -1);
                // 拿下土著堡垒：一段外墙渗透，别的（指挥室在内）打毁
                int kept = -1;
                for (int b = 0; b < natives; b++)
                {
                    if (kept < 0 && sim.Terrain.Fort.Units[b].Class == PartClass.Wall) { sim.InfiltrateFortBuilding(b); kept = b; }
                    else sim.Damage(-1, -1, 0, sim.FortBuildingEntity(b), sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
                }
                room.Run(0.2);
                var done = room.Settled;
                Assert.NotNull(done); Assert.True(done.DefendersWon); Assert.True(took);
                // 归他了：存的就是打完时立着的那一座，每块零件的损伤照存
                Assert.Equal(Me, estates.ColonyOwner(slot));
                var z = estates.Get(Me, slot);
                Assert.Equal(done.BuiltLayout, z.Layout);
                var built = Blueprint.Parse(z.Layout);
                var health = ZoneRepair.ParseHealth(z.Health, built.Parts.Length);
                Assert.NotNull(health);
                Assert.Equal(done.BuiltPartHealth.Length, health.Length);
                for (int k = 0; k < health.Length; k++) Assert.Equal(done.BuiltPartHealth[k], health[k], 3);
                var baked = Bake.Run(built, new Vec3(0f, 0f, 0f));
                float ruin = 1f, half = 1f;
                for (int k = 0; k < health.Length; k++) { if (baked.UnitOfSolid[k] < natives && baked.UnitOfSolid[k] != kept) ruin = Math.Min(ruin, 1f - health[k]); if (baked.UnitOfSolid[k] == wall) half = Math.Min(half, health[k]); }
                Assert.Equal(1f, ruin, 3);           // 打毁的土著建筑存成废墟（耐久 0）
                Assert.InRange(half, 0.3f, 0.7f);    // 打掉一半的那段外墙带着损伤
                // 留下的机器人和载具
                var keeps = estates.Kept(slot);
                Assert.Equal(new[] { "robot-ranged" }, keeps.Robots);
                Assert.Single(keeps.Vehicles); Assert.Equal(Vehicles.Buggy().ToText(), keeps.Vehicles[0]);
                // 再开一局（守自己的产区）：机器人、车摆得回来
                var next = new ArenaHost(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = sim.Rules.Landform, TerrainSeed = sim.Rules.TerrainSeed, DynamicJoin = true,
                    Tuning = new[] { "Pve.Fort.Layout=" + Forts.RegisterZone(built, ZoneState.Rules(sim.Rules.Landform, sim.Rules.TerrainSeed)) } }), 0);
                Assert.Empty(next.PlaceKept(keeps));
                // 已经有主人的那一号：再赢一次也不换主人
                Assert.False(estates.Settle(null, null, done, slot, Other));
                Assert.Equal(Me, estates.ColonyOwner(slot));
            }
        }
    }
}
