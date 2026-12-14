// 堡垒的门（ARC-R305、R307 至 R310，用户 2026-12-14）：
//   R305“门要开着，己方单位走近自动开”；R307 另做一种门零件；R308“敌人靠近就关闭，但是可以通过隐形潜入”；R309 己方玩家、己方机器人；R310 别的机构先不动；
//   R312“门口有敌人时，己方机器人和载具也可以让门打开并出门迎战”。
using System;
using Xunit;
using StarStaker.Sim.Net;

namespace StarStaker.Sim.Tests
{
    public class FortDoorTests
    {
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static readonly MatchRuleSet Rules = MatchRuleSet.Create("pve-zone");

        /// <summary>南边一道墙，中间留一扇门：墙 A（x -9 到 -1）、门（x -1 到 3，粘在墙 A 的东头）、墙 B（x 3 到 11）；中间一座能源设施。</summary>
        static VehicleEditor DoorFort(bool workshop = false)
        {
            var e = new VehicleEditor(true) { Name = workshop ? "door fort with workshop" : "door fort" };
            if (workshop) e.PlaceOnGround(Piece("vehicle workshop"), 14f, 6f, 0f, 0f, 0f);   // 载具车间（造车用，ARC-R385）放在最前面：门仍是唯一一扇
            e.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            int a = e.PlaceOnGround(Piece("wall 8 m"), -5f, -10f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(a, e.Ray(V(5f, 4.7f, -10f), V(-1f, 0f, 0f), out hit, out n));   // 点在墙 A 东头的高处：门照样立在地面上
            e.Attach(Piece("door 4 m"), a, n, hit, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("wall 8 m"), 7f, -10f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -10f, 8f, 0f, 0f, 0f);   // 指挥室（ARC-R352 堡垒必须有）：放在最后，前面零件的序号不变
            return e;
        }

        // Unity 里试出来的（2026-12-14）：墙粘在门（或别的零件）的侧面上，按点的高度摆会沉到地下；现在底面对齐它粘的那一件
        [Fact]
        public void AWallStuckOnTheSideOfADoorStandsOnTheSameGround()
        {
            var e = DoorFort();
            Vec3 hit, n;
            int door = 2;
            Assert.Equal(door, e.Ray(V(10f, 0.6f, -10f), V(-1f, 0f, 0f), out hit, out n));   // 门的东面，点得很低
            int w = e.Attach(Piece("wall 4 m"), door, n, hit, 0f, 0f, 0f);
            Assert.Equal(3f, e.Parts[w].Pos.Y, 3);                                             // 底面在地面上（半高 3）
            Assert.Equal(e.Parts[door].Pos.X + 2f + 2f, e.Parts[w].Pos.X, 3);
            // 粘在顶面上照旧是摞上去
            Assert.Equal(1, e.Ray(V(-5f, 20f, -10f), V(0f, -1f, 0f), out hit, out n));
            int top = e.Attach(Piece("wall post 2 m"), 1, n, hit, 0f, 0f, 0f);
            Assert.Equal(9f, e.Parts[top].Pos.Y, 3);
        }

        static Simulation Match(VehicleEditor e, out int me)
        {
            string name = Forts.Register(e.ToBlueprint(), Rules);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name, "Vehicles.BuildCostScale=0" } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.Fort.WeaponsFire = false;
            var s = new Simulation(r);
            me = Outdoors.Out(s, s.JoinPlayer(0, MatchRuleSet.UnitRifle));
            Assert.True(me >= 0);
            return s;
        }

        static void Put(Simulation s, int e, float x, float z)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }

        static int Native(Simulation s, float x, float z)
        {
            for (int i = 0; i < s.BossEntity; i++)
            {
                if (s.E[i].Kind != EntityKind.Monster || s.E[i].Faction != s.Rules.WildFaction || s.E[i].Alive) continue;
                int unit = s.Rules.Pve.NativeGrunt;
                s.E[i].Unit = (short)unit; s.E[i].Shield = s.Rules.Units[unit].MaxShield; s.E[i].Target = -1; s.E[i].SiegeBuilding = -1;
                Put(s, i, x, z);
                s.E[i].M.StaggerLeft = 1000000;   // 只当靶子，不动
                return i;
            }
            throw new InvalidOperationException("no free native slot");
        }

        static void Run(Simulation s, double sec) { for (int k = 0, n = (int)Math.Round(sec * s.Rules.TickHz); k < n; k++) s.Step(); }

        [Fact]
        public void TheDoorIsItsOwnPartThatStandsOnTheGroundBelongsToTheWallItTouchesAndDrawsPower()
        {
            var e = DoorFort();
            var door = e.Parts[2];
            Assert.Equal(PartClass.Door, door.Class);
            Assert.Equal(1f, door.Pos.X, 3); Assert.Equal(-10f, door.Pos.Z, 3);
            Assert.Equal(3f, door.Pos.Y, 3);                                   // 立在地面上（半高 3）
            Assert.False(e.GroundPiece(Piece("door 4 m")));                  // 门要粘在墙上
            var spec = e.FortSpec(Rules);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems));
            Assert.Equal(1, spec.Doors);
            Assert.Equal(4, spec.Buildings);                                  // 门不把两段墙连成一栋：墙 A（连门）、墙 B、能源设施，再加指挥室（ARC-R352）
            Assert.Equal(Rules.Pve.Fort.DoorPower, spec.Demand);              // 门也耗电（ARC-R273）
            var baked = Bake.Run(e.ToBlueprint(), V(0f, 0f, 0f));
            Assert.Equal(baked.UnitOfSolid[1], baked.UnitOfSolid[2]);         // 门算它粘着的墙 A 那一栋
            // 存进蓝图读回来还是门
            var back = Blueprint.Parse(e.ToBlueprint().ToText());
            Assert.Equal(PartClass.Door, back.Parts[2].Class);
            Assert.Contains("part door ", e.ToBlueprint().ToText());
            // 悬空的门不行
            var parts = back.Parts; parts[2].Pos = V(1f, 3f, -20f);
            Assert.Contains(FortSpec.Of(back, Rules).Problems, p => p.Contains("door") && p.Contains("not attached"));
        }

        [Fact]
        public void TheDoorOpensForOwnPlayersAndRobotsAndShutsWhenAVisibleEnemyComesNear()
        {
            int me;
            var s = Match(DoorFort(), out me);
            var t = s.Terrain; var f = s.Rules.Pve.Fort;
            Assert.Single(t.FortDoorPart);
            var door = t.Fort.Solids.Items[t.FortDoorPart[0]];
            var c = new Vec2(door.Centre.X, door.Centre.Z);
            Vec3 inDoor = V(c.X, door.Centre.Y, c.Z);
            // 没人在旁边：关着，挡路
            Put(s, me, c.X, c.Z + 15f);
            Run(s, 0.2);
            Assert.False(t.FortDoorIsOpen(0)); Assert.True(t.Solids.Contains(inDoor));
            // 寻路一直把门当成能走（门开不开看谁在旁边）
            Assert.True(t.NavOpen((int)Math.Floor(c.X / t.NavCell), (int)Math.Floor(c.Z / t.NavCell)));
            // 己方玩家走近：开，不挡路
            Put(s, me, c.X, c.Z + f.DoorOpenReach - 0.5f);
            Run(s, 0.1);
            Assert.True(t.FortDoorIsOpen(0)); Assert.False(t.Solids.Contains(inDoor));
            // 敌人靠近（门外 6 米）：关上，己方的人还在旁边也关；关着就一直关着（不会因为门挡住了视线又打开）
            int native = Native(s, c.X, c.Z - 6f);
            Run(s, 0.1);
            Assert.False(t.FortDoorIsOpen(0)); Assert.True(t.Solids.Contains(inDoor));
            Run(s, 1.0);
            Assert.False(t.FortDoorIsOpen(0));
            // 隐形潜入（R308）：同样的敌人身上有了隐身（迷彩），门不当它在，照旧为己方开着
            Assert.NotNull(s.Status);
            s.Afflict(native, StatusKind.Cloak, s.Rules.WildFaction, native, false, 0f, 0, 60f);
            Assert.True(s.StealthedFrom(s.Rules.Pve.Defenders, native));
            Run(s, 0.1);
            Assert.True(t.FortDoorIsOpen(0));
            s.E[native].Alive = false; s.Status[(int)StatusKind.Cloak][native].UntilTick = 0;   // 撤掉，隐身也清掉（这个名额下面还会再用）
            // 己方机器人走近也开（R309）
            Put(s, me, c.X, c.Z + 15f);
            Run(s, 0.1);
            Assert.False(t.FortDoorIsOpen(0));
            int robot = s.Pods[s.Rules.Pve.Defenders].First;
            Put(s, robot, c.X, c.Z + f.DoorOpenReach - 0.5f);
            s.E[robot].Order = RobotOrderKind.Repair; s.E[robot].OrderPos = s.E[robot].M.Pos;
            Run(s, 0.1);
            Assert.True(t.FortDoorIsOpen(0));
            // R312：门口有敌人时，己方机器人照样让门开，出门迎战；机器人走了，步行的玩家开不了，门关上
            native = Native(s, c.X, c.Z - 6f);
            Run(s, 0.2);
            Assert.True(t.FortDoorIsOpen(0));
            s.E[robot].Alive = false;
            Put(s, me, c.X, c.Z + f.DoorOpenReach - 0.5f);
            Run(s, 0.1);
            Assert.False(t.FortDoorIsOpen(0));
            s.E[native].Alive = false;
            robot = s.Pods[s.Rules.Pve.Defenders].First;
            // 门里正站着人：敌人来了也不关，等他走开
            s.E[robot].Alive = false;
            Put(s, me, c.X, c.Z);
            native = Native(s, c.X, c.Z - 6f);
            Run(s, 0.5);
            Assert.True(t.FortDoorIsOpen(0));
            Put(s, me, c.X, c.Z + f.DoorOpenReach + 3f);
            Run(s, 0.1);
            Assert.False(t.FortDoorIsOpen(0));
        }

        // R312：门口有敌人时，开着的己方载具照样让门开
        [Fact]
        public void AnOwnVehicleOpensTheDoorEvenWithAnEnemyOutside()
        {
            int me;
            var s = Match(DoorFort(true), out me);
            var t = s.Terrain; var f = s.Rules.Pve.Fort;
            s.Step();
            int unit = s.Rules.AddVehicleUnit(Vehicles.Buggy());
            int car = s.BuildVehicle(me, unit);
            Assert.True(car >= 0);
            Run(s, 10.2);
            s.E[me].M.Pos = s.E[car].M.Pos + new Vec2(s.Rules.Units[unit].Radius + 0.8f, 0f); s.E[me].M.Y = s.E[car].M.Y; s.E[me].M.VelY = 0f; s.E[me].M.PeakY = s.E[me].M.Y;
            uint seq = 1;
            for (int k = 0; k < 5; k++) { s.SubmitInput(me, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            s.SubmitInput(me, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step();
            for (int k = 0; k < 10; k++) { s.SubmitInput(me, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.IsDriving(me));
            var door = t.Fort.Solids.Items[t.FortDoorPart[0]];
            var c = new Vec2(door.Centre.X, door.Centre.Z);
            int native = Native(s, c.X, c.Z - 6f);
            Put(s, me, c.X, c.Z + f.DoorOpenReach + s.Rules.Units[unit].Radius - 0.5f);   // 车停在门里面一点
            Run(s, 0.2);
            Assert.True(t.FortDoorIsOpen(0));
            // 车开远了：门口有敌人，门关上
            Put(s, me, c.X, c.Z + 20f);
            Run(s, 0.2);
            Assert.False(t.FortDoorIsOpen(0));
            Assert.True(s.E[native].Alive);
        }

        [Fact]
        public void AnUnpoweredDoorStaysAsItIsAndTheClientGetsTheDoorStateInTheSnapshot()
        {
            int me;
            var s = Match(DoorFort(), out me);
            var t = s.Terrain;
            var door = t.Fort.Solids.Items[t.FortDoorPart[0]];
            var c = new Vec2(door.Centre.X, door.Centre.Z);
            Put(s, me, c.X, c.Z + 1.5f);
            Run(s, 0.1);
            Assert.True(t.FortDoorIsOpen(0));
            // 快照头里带着开着的门（v83）；客户端读出来设到自己的地形上
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s, me, s.E[me].Faction, null);
            var rd = new R(w.B, 0, w.N); rd.U8();
            var h = Proto.ReadSnapshotHeader(ref rd, false, false, true);
            Assert.Equal(1, h.FortDoors);
            Assert.True(s.Rules.HasFortress); Assert.False(MatchRuleSet.PublicArena().HasFortress);
            // 能源设施被毁（断电）：门停在原样——开着的一直开着
            int energy = -1;
            for (int b = 0; b < t.FortBuildings; b++) if (t.Fort.Units[b].Kind == FacilityKind.Energy) energy = b;
            s.Damage(-1, -1, 0, s.FortBuildingEntity(energy), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            Put(s, me, c.X, c.Z + 20f);
            Run(s, 0.3);
            Assert.False(s.FortBuildingWorking(t.Fort.UnitOfSolid[t.FortDoorPart[0]]));
            Assert.True(t.FortDoorIsOpen(0));
            // 门所在的墙被毁：门跟着没了，不挡路
            s.Damage(-1, -1, 0, s.FortBuildingEntity(t.Fort.UnitOfSolid[t.FortDoorPart[0]]), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            s.Step();
            Assert.False(t.Solids.Contains(V(c.X, door.Centre.Y, c.Z)));
        }
    }
}
