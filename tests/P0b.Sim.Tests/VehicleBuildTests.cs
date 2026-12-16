// 对局里造载具（ARC-R250 至 R258）：自家堡垒的车间门口组装，PvE 花素材（占位数字），10 秒后才坐得进去；PvP 里没有自家堡垒造不了；
// 联网时服务器按编号取蓝图、加成单位、发给客户端，客户端加出来的编号一样。
using System;
using System.Collections.Generic;
using Xunit;
using StarStaker.Sim.Net;

namespace StarStaker.Sim.Tests
{
    public class VehicleBuildTests
    {
        static MatchRuleSet Pve(params string[] tuning)
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = tuning.Length > 0 ? tuning : new[] { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000" } });
        }

        [Fact]
        public void InAPveMatchAVehicleIsAssembledAtTheWorkshopDoorForMaterialsAndCanBeDrivenAfterFiveSeconds()
        {
            var r = Pve(); var s = new Simulation(r);
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            int unit = r.AddVehicleUnit(Vehicles.Buggy());
            Assert.Equal(unit, r.AddVehicleUnit(Blueprint.Parse(Vehicles.Buggy().ToText())));   // 同一份内容只加一次
            // 价钱（TPL-R32）：每个零件收普通素材（份数是占位数字），外加一根稀有素材做的操纵杆；别的素材都不收
            var cost = r.VehicleCost(Vehicles.Buggy());
            int parts = 0; foreach (var part in Vehicles.Buggy().Parts) parts += r.Vehicles.CostCount[(int)part.Vehicle];
            for (int m = 0; m < cost.Length; m++) Assert.Equal(m == MatchRuleSet.MatHide ? parts : m == MatchRuleSet.MatHeart ? 1 : 0, cost[m]);
            // 仓库里没素材：造不了。背包里有也不算——要从带进对局的仓库扣（TPL-R34；原来是从背包扣，ARC-R251）
            int q = s.SlotOf[p];
            for (int m = 0; m < cost.Length; m++) s.MaterialsOf[q][m] = cost[m] + 1;
            Assert.Equal(-1, s.BuildVehicle(p, unit));
            // 仓库里有了：造得了，记在建造的账上（打完时从仓库扣），背包没动
            var stock = new int[cost.Length]; for (int m = 0; m < cost.Length; m++) stock[m] = cost[m] + 1;
            s.SetWarehouse(p, stock);
            int car = s.BuildVehicle(p, unit);
            Assert.True(car >= s.VehicleFirst);
            for (int m = 0; m < cost.Length; m++) { Assert.Equal(1, s.BuildFundsOf(q)[m]); Assert.Equal(cost[m], s.BuildSpentOf[q][m]); Assert.Equal(cost[m] + 1, s.MaterialsOf[q][m]); }
            Assert.True(s.E[car].IsCar && s.E[car].Alive && s.E[car].Unit == unit);
            // 在车间门口：堡垒里面、离车间不远
            var fort = s.Terrain.Fort; Vec2 shop = new Vec2(0f, 0f);
            foreach (var b in fort.Units) if (b.Kind == FacilityKind.VehicleWorkshop) shop = new Vec2((b.Min.X + b.Max.X) * 0.5f, (b.Min.Z + b.Max.Z) * 0.5f);
            Assert.InRange((s.E[car].M.Pos - shop).Len, 2f, 12f);
            Assert.True((s.E[car].M.Pos - s.Terrain.FortCentre).Len < (shop - s.Terrain.FortCentre).Len);   // 往堡垒里面挪出来
            // 组装 5 秒（TPL-R32）：之前在车旁跳也坐不进去，之后坐得进去
            uint seq = 0;
            Action<int, byte> run = (ticks, buttons) => { for (int t = 0; t < ticks; t++) { s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, buttons), seq++, 0, -1f); s.Step(); } };
            Action putBeside = () => { s.E[p].M.Pos = s.E[car].M.Pos + new Vec2(r.Units[unit].Radius + 0.8f, 0f); s.E[p].M.Y = s.E[car].M.Y; s.E[p].M.VelY = 0f; s.E[p].M.PeakY = s.E[p].M.Y; };
            putBeside(); run(5, 0); run(1, InputCmd.Jump); run(2, 0);
            Assert.False(s.IsDriving(p));
            run(r.TickHz * 5, 0);
            putBeside(); run(5, 0); run(1, InputCmd.Jump); run(2, 0);
            Assert.True(s.IsDriving(p));
            Assert.Equal(unit, s.E[p].Unit);
        }

        // ARC-R252：在堡垒车间里造好再开出来——没有正常工作的车间就造不了（代码审查 2026-12-14 B1）
        [Fact]
        public void WithoutAWorkingWorkshopNoVehicleIsBuiltAndNothingIsPaid()
        {
            var r = Pve("Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Vehicles.BuildCostScale=0"); var s = new Simulation(r);
            int p = Outdoors.Out(s, s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle)); s.Step();
            int unit = r.AddVehicleUnit(Vehicles.Buggy());
            Assert.True(s.MayBuildVehicles(p));
            int shop = -1;
            int robots = -1;
            for (int b = 0; b < s.Terrain.Fort.Units.Length; b++) { if (s.Terrain.Fort.Units[b].Kind == FacilityKind.VehicleWorkshop) shop = b; if (s.Terrain.Fort.Units[b].Kind == FacilityKind.Workshop) robots = b; }
            s.InfiltrateFortBuilding(robots);   // ARC-R385：机器人车间停摆不耽误造车（载具只看载具车间）
            Assert.True(s.MayBuildVehicles(p));
            s.InfiltrateFortBuilding(shop);   // 载具车间被渗透：照样占电，但不出结果（ARC-R56）
            Assert.False(s.MayBuildVehicles(p));
            Assert.Equal(-1, s.BuildVehicle(p, unit));
            Assert.False(s.MayBuildVehicles(-1)); Assert.Equal(-1, s.BuildVehicle(-1, unit));   // 不存在的玩家：不报错
        }

        // ARC-R255：PvP 的进攻方没有自家堡垒，造不了（现在 PvP 里还没有自家堡垒）；ARC-R257：PvP 不花素材
        [Fact]
        public void APvpMatchWithoutOwnFortressCannotBuildAndPvpCostsNothing()
        {
            var r = MatchRuleSet.Create("arena-4v4");
            Assert.Equal(0, Simulation.VehicleSlotCount(r));
            var s = new Simulation(MatchRuleSet.Create("arena-4v4", r.Params));
            int p = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle)); s.Step();
            Assert.Equal(-1, s.BuildVehicle(p, s.Rules.AddVehicleUnit(Vehicles.Buggy())));
            foreach (int c in s.Rules.VehicleCost(Vehicles.Buggy())) Assert.Equal(0, c);
            // PvE 里不花素材的测试开关（BuildCostScale=0）
            foreach (int c in Pve("Vehicles.BuildCostScale=0").VehicleCost(Vehicles.Buggy())) Assert.Equal(0, c);
        }

        // 联网：客户端发编号，服务器从宿主取蓝图、加成单位、发给客户端，两边编号一样；VehicleBuilt 事件到了客户端
        [Fact]
        public void OverTheNetworkTheClientLearnsTheNewVehicleUnitAndSeesItAssembled()
        {
            var host = new ArenaHost(Pve("Vehicles.BuildCostScale=0", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000"), 0);
            string id = Vehicles.Crawler().ContentId();
            host.VehicleSource = want => want == id ? Vehicles.Crawler().ToText() : null;
            var box = new Box(); int session = host.Connect(box);
            var core = new ClientCore(); var buf = new byte[Proto.MaxMessage]; double now = 0;
            bool built = false, refused = false;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / 30;
                    int n = core.Tick(now, new Vec2(0f, 0f), 0f, 0, buf);
                    if (n > 0) host.Receive(session, buf, n, now);
                    host.Tick(now);
                    while (box.Out.Count > 0) { var m = box.Out.Dequeue(); core.OnMessage(m, m.Length, now); }
                    foreach (var e in core.Events) { if (e.Type == MatchEventType.VehicleBuilt) built = true; if (e.Type == MatchEventType.VehicleRefused) refused = true; }
                }
            };
            for (int k = 0; k < 5; k++) { now += 1000.0 / 30; host.Tick(now); }
            host.Receive(session, buf, core.WriteHello(buf, 0, Proto.TierNone, "builder"), now);
            run(5);
            if (core.Entity < 0) host.Receive(session, buf, core.WriteJoin(buf, Proto.SideAuto), now);
            run(20);
            int before = core.Rules.Units.Length;
            host.Receive(session, buf, core.WriteBuildVehicle(buf, id), now);
            run(5);
            Assert.True(built, "no VehicleBuilt event reached the client");
            Assert.Equal(before + 1, core.Rules.Units.Length);
            Assert.Equal(host.Rules.Units.Length, core.Rules.Units.Length);
            Assert.Equal(Vehicles.Crawler().ToText(), core.Rules.Units[before].Vehicle.ToText());
            // 不认识的编号：造不了
            host.Receive(session, buf, core.WriteBuildVehicle(buf, "0123456789abcdef"), now);
            run(3);
            Assert.True(refused);
        }

        // ARC-R289：别人的车也看得见——降落伞、火箭跳往上冲、火箭冲刺、断电四样跟着快照里的实体标志发给客户端
        [Fact]
        public void ParachutesRocketsAndPowerReachOtherClientsInTheSnapshot()
        {
            var host = new ArenaHost(Pve("Vehicles.BuildCostScale=0", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000"), 0);
            var box = new Box(); int session = host.Connect(box);
            var core = new ClientCore(); var buf = new byte[Proto.MaxMessage]; double now = 0;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / 30;
                    int n = core.Tick(now, new Vec2(0f, 0f), 0f, 0, buf);
                    if (n > 0) host.Receive(session, buf, n, now);
                    host.Tick(now);
                    while (box.Out.Count > 0) { var m = box.Out.Dequeue(); core.OnMessage(m, m.Length, now); }
                }
            };
            for (int k = 0; k < 5; k++) { now += 1000.0 / 30; host.Tick(now); }
            host.Receive(session, buf, core.WriteHello(buf, 0, Proto.TierNone, "watcher"), now);
            run(5);
            if (core.Entity < 0) host.Receive(session, buf, core.WriteJoin(buf, Proto.SideAuto), now);
            run(20);
            Assert.True(core.Entity >= 0);
            // 看的人是自己：标志写在每个实体的行里，自己的那一行一样有
            Func<RemoteEntity> me = () => { RemoteEntity e; Assert.True(core.GetRemote(core.Entity, now + 1000.0, out e)); return e; };
            Assert.False(me().Chute || me().RocketUp || me().RocketDash || me().NoPower);
            int p = core.Entity;
            host.Sim.E[p].M.Chute = true; host.Sim.E[p].M.NoPower = true; host.Sim.E[p].M.RocketJump = true; host.Sim.E[p].M.VelY = 5f;
            for (int k = 0; k < 2; k++)
            {
                now += 1000.0 / 30;
                host.Sim.E[p].M.Chute = true; host.Sim.E[p].M.NoPower = true; host.Sim.E[p].M.RocketJump = true; host.Sim.E[p].M.VelY = 5f;
                host.Tick(now);
                while (box.Out.Count > 0) { var m = box.Out.Dequeue(); core.OnMessage(m, m.Length, now); }
            }
            var seen = me();
            Assert.True(seen.Chute); Assert.True(seen.NoPower); Assert.True(seen.RocketUp);
            Assert.False(seen.RocketDash);   // 没开着车：冲刺那一位不算
        }

        sealed class Box : IOutbox
        {
            public readonly Queue<byte[]> Out = new Queue<byte[]>();
            public void Send(byte[] data, int len) { var c = new byte[len]; Array.Copy(data, c, len); Out.Enqueue(c); }
        }
    }
}
