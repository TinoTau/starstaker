// 产区 PvP 第一步：规则集和胜负（TPL-R10 至 R12、R78、R79；设计文档 V0.27.6 第九十一、九十二节）。
// 地主一方守、拥有堡垒；别的玩家一方乘运输船落在进攻方落点来攻。接在产区对局这一套上（和 PvE 同一座堡垒、同一艘船、同一个结束出口）。
//   胜负：外墙全毁攻方赢（只看外墙）；船被打掉守方赢；20 分钟进决战、之后不能复活、先被全灭的一方输；同一步里双方都够条件算守方赢。
//   复活：20 分钟前守方在指挥室、攻方在船边。关掉：仓库、当场建造、渗透；局内维修不花素材、按固定时间；地主留下的 PvE 机器人收着；进攻方开不了守方的车。
using System;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class ZonePvpTests
    {
        const int Def = 0, Att = 1;   // 模版里的次序：守方（地主）在前，进攻方在后
        const int Rifle = MatchRuleSet.UnitRifle;

        static MatchRuleSet Rules(int party, params string[] more)
        {
            var tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" }.Concat(more).ToArray();
            return MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = party, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
        }

        /// <summary>一个守方、一个进攻方入场，开战。守方挪到堡垒外面的出生点上（刚入场时在指挥室里）。</summary>
        static Simulation Match(out int d, out int a, params string[] more)
        {
            var s = new Simulation(Rules(1, more));
            d = Outdoors.Out(s, s.JoinPlayer(Def, Rifle)); a = s.JoinPlayer(Att, Rifle);
            Assert.True(d >= 0 && a >= 0);
            s.Step();
            Assert.True(s.MatchRunning);
            return s;
        }

        /// <summary>打倒（环境伤害）。刚入场、刚复活的人在自己的圈里无敌（TPL-R80）：先把无敌去掉。</summary>
        static void Kill(Simulation s, int e) { s.E[e].M.SafeLeft = 0; s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }
        static void Destroy(Simulation s, int b) { Kill(s, s.FortBuildingEntity(b)); }
        static void Run(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        static void Put(Simulation s, int e, float x, float z)
        {
            s.E[e].M.Room = (byte)Terrain.MainRoom; s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }
        static float Health(Simulation s, int k) { return s.E[s.FortBuildingEntity(k)].Shield / s.FortBuildingFull(k); }
        static string Repeat(string v, int n) { return string.Join(",", Enumerable.Repeat(v, n)); }
        static int Buildings { get { return Simulation.FortBuildingCount(MatchRuleSet.Create("pvp-zone")); } }

        // 模版：两方——守方拥有堡垒、在指挥室；进攻方乘船、在船边。船归进攻方，停在进攻方落点那块长方形里。没有土著；到齐了才开战
        [Fact]
        public void TheLandlordDefendsTheFortressAndTheAttackersLandByShipOnTheLandingGround()
        {
            var r = Rules(1);
            Assert.Equal(2, r.Factions.Length);
            Assert.Equal(SidePlace.CommandRoom, r.Factions[Def].Place); Assert.Equal(SidePlace.OwnShip, r.Factions[Att].Place);
            Assert.True(r.IsHostile(Def, Att));
            Assert.Equal(0, r.Pve.CivLevel);
            var s = new Simulation(r);
            Assert.True(s.Terrain.HasFort); Assert.True(s.Terrain.FortBuildings > 1);
            for (int k = 0; k < s.Terrain.FortBuildings; k++) { Assert.False(s.Terrain.FortBuildingIsNative(k)); Assert.Equal(Def, s.E[s.FortBuildingEntity(k)].Faction); }   // 堡垒全部归守方
            // 船归进攻方，在进攻方落点里
            Assert.True(s.PveShipEntity >= 0); Assert.Equal(Att, s.E[s.PveShipEntity].Faction); Assert.True(s.E[s.PveShipEntity].Alive);
            float x0, z0, x1, z1; ZoneFort.LandingPatch(r, out x0, out z0, out x1, out z1);
            Vec2 ship = s.Terrain.ShipLanding;
            Assert.True(ship.X >= x0 && ship.X <= x1 && ship.Z >= z0 && ship.Z <= z1, "the attackers' ship is not on the landing ground");
            Assert.Equal(ship.X, s.E[s.PveShipEntity].M.Pos.X); Assert.Equal(ship.Z, s.E[s.PveShipEntity].M.Pos.Z);
            // 只有守方到了：不开战；进攻方也到了才开战
            int d = s.JoinPlayer(Def, Rifle); Run(s, 1f);
            Assert.Equal(PvePhase.None, s.Phase);
            int a = s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.MatchRunning);
            Assert.True((s.E[a].M.Pos - ship).Len < 12f, "the attacker did not appear beside the ship");
            Assert.True(s.Sheltered(d) || (s.E[d].M.Pos - s.Terrain.FortCentre).Len <= r.Pve.Fort.HalfSize, "the defender did not appear in the fortress");
            // 没有土著、没有能源动物
            Run(s, 20f);
            Assert.Equal(0, s.MonstersAlive);
            for (int e = 0; e < s.Count; e++) Assert.False(s.E[e].Alive && (s.E[e].Faction == r.WildFaction || s.E[e].Faction == r.NeutralFaction), "a native or an animal is on the field");
            Assert.True(s.MatchRunning);
        }

        // 开不起来的照旧报错：产区 PvP 没有土著（不收文明等级）；每方 1 到 4 人（TPL-R80“双方人数必须一致，最多4v4”）。双方都到齐才开战
        [Fact]
        public void ItTakesNoCivilisationLevelAndBothSidesBringTheSameNumber()
        {
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 1, TerrainSeed = 1, CivLevel = 3, Party = 2, DynamicJoin = true }));
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 1, TerrainSeed = 1, Party = 5, DynamicJoin = true }));
            for (int n = 1; n <= 4; n++) Assert.Equal(n, Rules(n).Pve.Party);
            Assert.Equal(4, Rules(4).Factions[Def].Players); Assert.Equal(4, Rules(4).Factions[Att].Players);
            // 2 对 2：守方两个、进攻方一个——不开战；进攻方第二个到了才开战
            var s = new Simulation(Rules(2));
            s.JoinPlayer(Def, Rifle); s.JoinPlayer(Def, Rifle); s.JoinPlayer(Att, Rifle); Run(s, 0.5f);
            Assert.Equal(PvePhase.None, s.Phase);
            s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.MatchRunning);
            // 1 对 1：人都在一边不开战
            s = new Simulation(Rules(1));
            s.JoinPlayer(Def, Rifle); s.JoinPlayer(Def, Rifle); Run(s, 0.5f);
            Assert.Equal(PvePhase.None, s.Phase);
            s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.MatchRunning);
        }

        // 入场、复活后 30 秒无敌，按安全区的规矩（TPL-R80、R83）：在自己的安全区里才有，对方打不动；走出去就没了；在里面按攻击也解除、这一下照常打出去
        [Fact]
        public void PlayersAreInvulnerableInTheirOwnSafeZoneUntilTheyLeaveOrAttack()
        {
            Assert.Equal(30f, MatchRuleSet.Create("pvp-zone").SafeInvulnSec);
            var r = Rules(1); var s = new Simulation(r);
            int d = s.JoinPlayer(Def, Rifle), a = s.JoinPlayer(Att, Rifle); s.Step();
            Assert.True(s.E[a].M.SafeLeft > 0); Assert.True(s.E[d].M.SafeLeft > 0);
            Assert.True(PlayerMotor.InsideOwnSafeZone(s.E[a].M.Room, s.E[a].M.Pos, r.Zones, Att, s.Terrain));
            Assert.False(PlayerMotor.InsideOwnSafeZone(s.E[a].M.Room, s.E[a].M.Pos, r.Zones, Def, s.Terrain));   // 进攻方的安全区只是进攻方的
            float before = s.E[a].Shield; uint seq = 1;
            s.Damage(d, Def, 0, a, r.Weapons[r.Units[Rifle].Weapon], 50f, 0, 0, -1);
            Assert.Equal(before, s.E[a].Shield);                         // 无敌：打不动
            // 在圈里按攻击：无敌解除，这一下打出去了，人还在圈里
            Vec2 at = s.E[a].M.Pos; int shots = s.ProjCount;
            for (int k = 0; k < r.TickHz / 2; k++) { s.SubmitInput(a, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            Assert.Equal(0, s.E[a].M.SafeLeft); Assert.True(s.ProjCount > shots, "the attack pressed inside the safe zone did not go out");
            Assert.True((s.E[a].M.Pos - at).Len < 0.5f);
            s.Damage(d, Def, 0, a, r.Weapons[r.Units[Rifle].Weapon], 50f, 0, 0, -1);
            Assert.True(s.E[a].Shield < before);
            // 守方：从指挥室出来有无敌（原有的），走远了就没了
            d = Outdoors.Out(s, d); s.E[d].M.SafeLeft = 100;
            Put(s, d, s.Terrain.ShipLanding.X + 40f, s.Terrain.ShipLanding.Z);
            s.SubmitInput(d, InputCmd.From(new Vec2(0f, 0f), 0f, 0), 1, 0, -1f); s.Step();
            Assert.Equal(0, s.E[d].M.SafeLeft);
        }

        // 进攻方的复活（TPL-R80、R81）：船边 3 个固定复活点，各带一圈安全区；船在圈外（守方的近战够得着）；守方玩家走不进这些圈；
        // 复活去的是附近守方玩家最少的那个点
        [Fact]
        public void AttackersRespawnAtFixedPointsBesideTheShipInSafeZonesDefendersCannotEnter()
        {
            var s = Match(out int d, out int a);
            var r = s.Rules; var t = s.Terrain; Vec2 ship = t.ShipLanding;
            var pts = s.SquadSpawns[Att];
            Assert.Equal(3, pts.Length);
            for (int i = 0; i < 3; i++)
            {
                Assert.InRange((pts[i] - ship).Len, 5f, 14f); Assert.False(t.CircleBlocked(Terrain.MainRoom, pts[i].X, pts[i].Z, 1f));
                Assert.True(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, pts[i], r.Zones, Att, t)); Assert.False(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, pts[i], r.Zones, Def, t));
                for (int j = i + 1; j < 3; j++) Assert.True((pts[i] - pts[j]).Len > 2f * r.Pve.PvpSpawnSafeRadius, "two respawn zones overlap");
            }
            // 船心不在安全区里；站在船身旁边（够得着船的地方）守方走得到
            Assert.False(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, ship, r.Zones, Att, t));
            float radius = r.Units[Rifle].Radius; int reachable = 0;
            for (int k = 0; k < 12; k++)
            {
                double ang = k * Math.PI / 6; var q = new Vec2(ship.X + (float)Math.Cos(ang) * 4.5f, ship.Z + (float)Math.Sin(ang) * 4.5f);
                if (!PlayerMotor.Blocked(Terrain.MainRoom, q + new Vec2(0.01f, 0f), q.X, q.Z, radius, t, r.Zones, Def, t.FieldHeight(q.X, q.Z))) reachable++;
            }
            Assert.True(reachable >= 6, "a defender cannot get beside the ship to hit it");
            // 守方玩家走不进进攻方的安全区；进攻方自己走得进
            Vec2 edge = pts[0] + (pts[0] - ship).Normalized * (r.Pve.PvpSpawnSafeRadius + radius + 0.5f);
            float y = t.FieldHeight(pts[0].X, pts[0].Z);
            Assert.True(PlayerMotor.Blocked(Terrain.MainRoom, edge, pts[0].X, pts[0].Z, radius, t, r.Zones, Def, y));
            Assert.False(PlayerMotor.Blocked(Terrain.MainRoom, edge, pts[0].X, pts[0].Z, radius, t, r.Zones, Att, y));
            // 真走一遍：守方朝着圈心走 3 秒，停在圈外
            Put(s, d, edge.X, edge.Z); uint seq = 1; Vec2 dir = (pts[0] - edge).Normalized;
            for (int k = 0; k < 3 * r.TickHz; k++) { s.SubmitInput(d, InputCmd.From(dir, 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True((s.E[d].M.Pos - pts[0]).Len >= r.Pve.PvpSpawnSafeRadius + radius - 0.05f, "the defender walked into the attackers' safe zone");
            // 守方堵在第 1 个点外面：进攻方复活在别的点
            Put(s, a, t.FortCentre.X + t.FortHalf + 40f, t.FortCentre.Z); s.Step();
            Kill(s, a);
            for (int k = 0; k < (int)((r.RespawnSec + 0.5f) * r.TickHz); k++) { Put(s, d, edge.X, edge.Z); s.Step(); }
            Assert.True(s.E[a].Alive); Assert.True(s.E[a].M.SafeLeft > 0);
            Assert.True((s.E[a].M.Pos - pts[1]).Len < 3f || (s.E[a].M.Pos - pts[2]).Len < 3f, "the attacker respawned at the camped point");
        }

        // 守方的复活（TPL-R82“有指挥室就在指挥室复活，没有的话就把指挥室废墟变成安全区域”）：指挥室还在——在屋里复活，那块地这时不是场地上的安全区；
        // 被打毁——在废墟上复活、带无敌，废墟那块地是守方的安全区，进攻方玩家走不进来，已经站在里面的只能往外走
        [Fact]
        public void DefendersRespawnInTheCommandRoomAndOnItsRuinsOnceItIsDestroyed()
        {
            var s = Match(out int d, out int a);
            var r = s.Rules; var t = s.Terrain; float radius = r.Units[Rifle].Radius;
            Assert.True(t.HasCommandRoom); int command = t.CommandBuildingOf(0);
            var u = t.Fort.Units[command]; Vec2 mid = u.Centre;
            Assert.Single(s.SquadSpawns[Def]); Assert.Equal(mid.X, s.SquadSpawns[Def][0].X); Assert.Equal(mid.Z, s.SquadSpawns[Def][0].Z);
            // 指挥室还在：倒下以后在屋里复活
            Put(s, d, t.ShipLanding.X + 30f, t.ShipLanding.Z); s.Step();
            Kill(s, d); Run(s, r.RespawnSec + 0.5f);
            Assert.True(s.E[d].Alive); Assert.True(s.Sheltered(d));
            // 打毁指挥室：对局照常；这时进攻方正站在废墟中间
            Put(s, d, t.ShipLanding.X + 30f, t.ShipLanding.Z); s.Step();
            Put(s, a, mid.X, mid.Z);
            Destroy(s, command); s.Step();
            Assert.False(t.CommandRoomOpen); Assert.True(s.MatchRunning);
            Assert.True(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, mid, r.Zones, Def, t));
            // 站在里面的进攻方：往里（朝中心）走不动，往外走得动
            Vec2 inside = new Vec2(mid.X + 0.5f, mid.Z); float y = t.FieldHeight(mid.X, mid.Z);
            Assert.True(PlayerMotor.Blocked(Terrain.MainRoom, inside, mid.X + 0.2f, mid.Z, radius, t, r.Zones, Att, y));
            Assert.False(PlayerMotor.Blocked(Terrain.MainRoom, inside, mid.X + 0.8f, mid.Z, radius, t, r.Zones, Att, y) && !t.MoveBlocked(Terrain.MainRoom, inside.X, inside.Z, mid.X + 0.8f, mid.Z, radius, y));
            // 站在外面的进攻方走不进来
            Vec2 outside = new Vec2(u.Max.X + radius + 1f, mid.Z);
            Assert.True(PlayerMotor.Blocked(Terrain.MainRoom, outside, u.Max.X - 0.2f, mid.Z, radius, t, r.Zones, Att, y));
            // 守方倒下：在废墟上复活，带无敌；动一下无敌还在（在自己的安全区里）
            Put(s, a, t.ShipLanding.X, t.ShipLanding.Z + 8f);
            Kill(s, d); Run(s, r.RespawnSec + 0.5f);
            Assert.True(s.E[d].Alive); Assert.Equal(Terrain.MainRoom, (int)s.E[d].M.Room); Assert.False(s.Sheltered(d));
            Assert.True(s.E[d].M.Pos.X >= u.Min.X && s.E[d].M.Pos.X <= u.Max.X && s.E[d].M.Pos.Z >= u.Min.Z && s.E[d].M.Pos.Z <= u.Max.Z, "the defender did not respawn on the ruins of the command room");
            Assert.True(s.E[d].M.SafeLeft > 0);
            s.SubmitInput(d, InputCmd.From(new Vec2(0f, 0f), 0f, 0), 1, 0, -1f); s.Step();
            Assert.True(s.E[d].M.SafeLeft > 0, "the ruins of the command room are not a safe zone");
        }

        // 守方的堡垒里有两间指挥室（STN-R80）：每一间一个复活点、一块“成了废墟才有”的安全区，序号和指挥室对得上；还有一间在就在屋里复活，
        // 全打掉以后在废墟上复活——自己选的那一间的废墟（被打掉的在产区 PvP 里也选得上）
        [Fact]
        public void WithTwoCommandRoomsDefendersUseTheOneLeftAndThenTheRuinsTheyChose()
        {
            var s = Match(out int d, out int a, "Pve.Fort.Layout=" + PveMatchTests.TwoCommandRoomFort());
            var r = s.Rules; var t = s.Terrain;
            Assert.Equal(2, t.CommandRooms.Length); Assert.Equal(2, s.SquadSpawns[Def].Length);
            Vec2[] mid = { t.Fort.Units[t.CommandBuildingOf(0)].Centre, t.Fort.Units[t.CommandBuildingOf(1)].Centre };
            for (int n = 0; n < 2; n++) { Assert.Equal(mid[n].X, s.SquadSpawns[Def][n].X); Assert.Equal(mid[n].Z, s.SquadSpawns[Def][n].Z); }
            Assert.False(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, mid[0] + new Vec2(0f, 30f), r.Zones, Def, t));
            // 打掉第 0 间：它的废墟成了守方的安全区，第 1 间那块地还不是；守方倒下在第 1 间屋里复活
            Destroy(s, t.CommandBuildingOf(0)); s.Step();
            Assert.True(t.CommandRoomOpen); Assert.True(s.MatchRunning);
            Assert.True(t.SafeRingOn(Array.FindIndex(t.SafeRings, x => x.Ruin == t.CommandBuildingOf(0))));
            Assert.False(t.SafeRingOn(Array.FindIndex(t.SafeRings, x => x.Ruin == t.CommandBuildingOf(1))));
            Kill(s, d); Run(s, r.RespawnSec + 0.5f);
            Assert.True(s.E[d].Alive); Assert.Equal(1, s.CommandOf(d));
            // 两间都没了：选第 1 间的废墟（被打掉的也选得上），就在那里复活、带无敌
            Destroy(s, t.CommandBuildingOf(1)); s.Step();
            Assert.False(t.CommandRoomOpen);
            s.SubmitSpawnChoice(d, 1); s.Step();
            Assert.Equal(1, s.SpawnChoiceOf(s.SlotOf[d]));
            Put(s, a, t.ShipLanding.X, t.ShipLanding.Z + 8f);
            Kill(s, d); Run(s, r.RespawnSec + 0.5f);
            Assert.True(s.E[d].Alive); Assert.False(s.Sheltered(d));
            Assert.True((s.E[d].M.Pos - mid[1]).Len < 6f, "the defender did not respawn on the ruins of the room they chose");
            Assert.True(s.E[d].M.SafeLeft > 0);
            s.SubmitSpawnChoice(d, 0); s.Step();
            Kill(s, d); Run(s, r.RespawnSec + 0.5f);
            Assert.True((s.E[d].M.Pos - mid[0]).Len < 6f);
        }

        // 蓝图里没有指挥室的堡垒（测试用的）：守方在堡垒中心复活，那里一小圈是守方的安全区
        [Fact]
        public void AFortressWithoutACommandRoomGivesDefendersASafeZoneAtItsCentre()
        {
            var s = Match(out int d, out int a, "Pve.Fort.Layout=walls");
            var r = s.Rules; var t = s.Terrain;
            Assert.False(t.HasCommandRoom);
            Assert.Single(s.SquadSpawns[Def]);
            Assert.True((s.SquadSpawns[Def][0] - t.FortCentre).Len < 0.01f);
            Assert.True(PlayerMotor.InsideOwnSafeZone(Terrain.MainRoom, t.FortCentre, r.Zones, Def, t));
            Put(s, d, t.ShipLanding.X + 30f, t.ShipLanding.Z); s.Step();
            Kill(s, d); Run(s, r.RespawnSec + 0.5f);
            Assert.True(s.E[d].Alive); Assert.True((s.E[d].M.Pos - t.FortCentre).Len <= r.Pve.PvpSpawnSafeRadius); Assert.True(s.E[d].M.SafeLeft > 0);
        }

        // 决战里被飓风卷走的人不是倒下：他那一方不算全灭，到点照样出现在被吹到的地方（地貌事件在 PvP 里照常发生，WLD-77）
        [Fact]
        public void APlayerCarriedOffByTheHurricaneInTheShowdownIsNotWipedOut()
        {
            var s = Match(out int d, out int a, "Pve.MatchSec=2", "Pve.HurricaneEverySec=4");
            Run(s, 4.1f);
            Assert.True(s.Showdown); Assert.True(s.HurricaneOn);
            var c = s.Terrain.FortCentre; float half = s.Terrain.FortHalf;
            s.HurricanePos = new Vec2(c.X + half + 14f, c.Z);
            Put(s, a, s.HurricanePos.X + 10f, c.Z + 3f);     // 进攻方在风里的空地上
            Put(s, d, c.X + half + 3f, c.Z + 8f);            // 守方躲在墙边
            s.Step();
            Assert.False(s.E[a].Alive);                       // 被卷走了
            s.HurricanePos = new Vec2(-500f, -500f);
            s.Step();
            Assert.True(s.MatchRunning);                      // 不算全灭
            Run(s, s.Rules.Pve.CarrySec(ZoneEvent.Hurricane) + 0.2f);
            Assert.True(s.E[a].Alive); Assert.True(s.MatchRunning);
        }

        // 胜负一：外墙全毁，进攻方赢——功能设施还立着也算（只看外墙，TPL-R12）；最后一段外墙倒下的下一步结束
        [Fact]
        public void TheAttackersWinWhenEveryOuterWallIsDestroyedEvenWithFacilitiesStanding()
        {
            var s = Match(out int d, out int a);
            int n = s.Terrain.FortBuildings, last = -1, facilities = 0;
            for (int b = 0; b < n; b++) if (s.Terrain.FortBuildingIsWall(b)) last = b; else facilities++;
            Assert.True(last >= 0); Assert.True(facilities > 0);
            for (int b = 0; b < n; b++) if (s.Terrain.FortBuildingIsWall(b) && b != last) Destroy(s, b);
            Run(s, 1f);
            Assert.True(s.MatchRunning);
            Destroy(s, last);
            Assert.True(s.MatchRunning);   // 这一步里还没判（等这一步打完，看船是不是也没了）
            s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(Att, s.Winner);
            Assert.Equal(WinReason.WallsDown, s.WonBy);   // 怎么分出来的由模拟定、下发给客户端（审查 2026-12-20）
            for (int b = 0; b < n; b++) if (!s.Terrain.FortBuildingIsWall(b)) Assert.True(s.Terrain.FortBuildingAlive(b));
        }

        // 可以打任何设施，但不看它：功能设施全打掉、外墙还在，对局照常（TPL-R12）
        [Fact]
        public void DestroyingEveryFacilityDoesNotEndTheMatch()
        {
            var s = Match(out int d, out int a);
            for (int b = 0; b < s.Terrain.FortBuildings; b++) if (!s.Terrain.FortBuildingIsWall(b)) Destroy(s, b);
            Run(s, 2f);
            Assert.True(s.MatchRunning);
        }

        // 胜负二：船被打掉，守方赢（当场结束，不用等决战）
        [Fact]
        public void TheDefendersWinWhenTheAttackersShipIsDestroyed()
        {
            var s = Match(out int d, out int a);
            Kill(s, s.PveShipEntity);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase); Assert.Equal(Def, s.Winner);
        }

        // 胜负四：同一步里外墙全毁、船也被打掉——守方赢（TPL-R11 第 4 条），不管这一步里谁先谁后
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void WallsAndShipGoingDownInTheSameStepIsTheDefendersWin(bool wallsFirst)
        {
            var s = Match(out int d, out int a);
            if (!wallsFirst) { for (int b = 0; b < s.Terrain.FortBuildings; b++) if (b > 0) Destroy(s, b); }   // 先留一段，等会儿和船同一步打掉
            Action walls = () => { for (int b = 0; b < s.Terrain.FortBuildings; b++) if (s.Terrain.FortBuildingAlive(b)) Destroy(s, b); };
            if (wallsFirst) { walls(); Kill(s, s.PveShipEntity); } else { Kill(s, s.PveShipEntity); walls(); }
            s.Step();
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase); Assert.Equal(Def, s.Winner);
        }

        // 复活：20 分钟以前都能复活——进攻方在船边，守方在堡垒里（有指挥室就在指挥室）；一方的人都倒下了对局也照常
        [Fact]
        public void BeforeTheShowdownAttackersRespawnBesideTheShipAndDefendersInTheFortress()
        {
            var s = Match(out int d, out int a);
            Vec2 ship = s.Terrain.ShipLanding;
            Put(s, a, s.Terrain.FortCentre.X + s.Rules.Pve.Fort.HalfSize + 20f, s.Terrain.FortCentre.Z);   // 进攻方跑到堡垒边上倒下
            Put(s, d, ship.X + 20f, ship.Z);                                                                // 守方跑到船边倒下
            Kill(s, a); Kill(s, d);
            Assert.False(s.E[a].Alive); Assert.False(s.E[d].Alive);
            Run(s, s.Rules.RespawnSec + 0.5f);
            Assert.True(s.MatchRunning); Assert.False(s.Showdown);
            Assert.True(s.E[a].Alive); Assert.True(s.E[d].Alive);
            Assert.True((s.E[a].M.Pos - ship).Len < 12f, "the attacker did not respawn beside the ship");
            Assert.True(s.Sheltered(d) || (s.E[d].M.Pos - s.Terrain.FortCentre).Len <= s.Rules.Pve.Fort.HalfSize, "the defender did not respawn in the fortress");
        }

        // 胜负三：到点进决战（默认 20 分钟），之后不能复活，先被全灭的一方输；两边同一步全灭算守方赢
        [Theory]
        [InlineData(true, false, PvePhase.Won, Def)]
        [InlineData(false, true, PvePhase.Lost, Att)]
        [InlineData(true, true, PvePhase.Won, Def)]
        public void InTheShowdownNobodyRespawnsAndTheSideWipedOutFirstLoses(bool attackerFalls, bool defenderFalls, PvePhase phase, int winner)
        {
            Assert.Equal(1200f, MatchRuleSet.Create("pvp-zone").Pve.MatchSec);   // 20 分钟（TPL-R11）
            var s = Match(out int d, out int a, "Pve.MatchSec=2");
            Run(s, 1f);
            Assert.False(s.Showdown);
            Run(s, 1.5f);
            Assert.True(s.Showdown); Assert.True(s.MatchRunning);   // 进了决战，两边都有人：照常打
            if (attackerFalls) Kill(s, a);
            if (defenderFalls) Kill(s, d);
            s.Step();
            Assert.True(s.Ended); Assert.Equal(phase, s.Phase); Assert.Equal(winner, s.Winner);
            Run(s, s.Rules.RespawnSec + 1f);
            if (attackerFalls) Assert.False(s.E[a].Alive);   // 决战里倒下的不再复活
            if (defenderFalls) Assert.False(s.E[d].Alive);
        }

        // 决战里一方还有人站着就不算全灭：2 对 2，倒了一个还有一个，对局照常，倒下的那个不复活
        [Fact]
        public void ASideIsWipedOutOnlyWhenItsLastPlayerFalls()
        {
            var s = new Simulation(Rules(2, "Pve.MatchSec=1"));
            int d = Outdoors.Out(s, s.JoinPlayer(Def, Rifle)), d2 = Outdoors.Out(s, s.JoinPlayer(Def, Rifle)), a1 = s.JoinPlayer(Att, Rifle), a2 = s.JoinPlayer(Att, Rifle);
            Run(s, 1.5f);
            Assert.True(s.Showdown);
            Kill(s, a1); Run(s, s.Rules.RespawnSec + 1f);
            Assert.True(s.MatchRunning); Assert.False(s.E[a1].Alive);
            Kill(s, a2); s.Step();
            Assert.True(s.Ended); Assert.Equal(Def, s.Winner);
        }

        // 关掉的三样：仓库（带不进来、摆不了机器人、船边不能投素材）、当场建造、渗透
        [Fact]
        public void TheWarehouseBuildingOnTheSpotAndInfiltrationAreAllOff()
        {
            var s = Match(out int d, out int a);
            var r = s.Rules;
            // 仓库：PvP 禁用（TPL-R34）
            Assert.Throws<InvalidOperationException>(() => s.SetWarehouse(d, new int[r.Materials.Length]));
            Assert.Throws<InvalidOperationException>(() => s.SetWarehouse(a, new int[r.Materials.Length]));
            Assert.All(s.BuildFundsOf(s.SlotOf[d]), have => Assert.Equal(0, have));
            Assert.NotNull(s.PlaceRobot(d, MatchRuleSet.UnitRobotMelee, s.E[d].M.Pos.X + 3f, s.E[d].M.Pos.Z));
            Assert.NotNull(s.PlaceRobot(a, MatchRuleSet.UnitRobotMelee, s.E[a].M.Pos.X + 3f, s.E[a].M.Pos.Z));
            for (int e = 0; e < s.Count; e++) Assert.False(s.E[e].Kind == EntityKind.Robot && s.E[e].Alive);
            Assert.False(s.AtClaimShip(a));   // 进攻方站在自己船边：没有“投入”
            // 当场建造：没有
            Assert.False(r.Pve.Build.Enabled);
            int[] pay;
            Assert.NotNull(s.PlaceBuilding(d, Blueprints.Fort(r.Pve.Fort), s.E[d].M.Pos.X + 30f, s.E[d].M.Pos.Z, 0, out pay));
            Assert.NotNull(s.PlaceBuilding(a, Blueprints.Fort(r.Pve.Fort), s.E[a].M.Pos.X + 30f, s.E[a].M.Pos.Z, 0, out pay));
            // 渗透：不许（TPL-R12）
            Assert.Equal(InfiltrationMode.None, r.Infiltration.Mode); Assert.False(s.InfiltrationOn);
        }

        // 局内维修：守方玩家站在旁边才修，不花素材，一栋从零到满 25 秒（占位）；进攻方站在旁边不修
        [Fact]
        public void RepairDuringTheMatchCostsNothingAndTakesAFixedTime()
        {
            int n = Buildings;
            var s = Match(out int d, out int a, "Pve.Fort.StartHealth=" + Repeat("0.5", n));
            Assert.Equal(0.5f, Health(s, 0), 3);
            var u = s.Terrain.Fort.Units[0];
            float x = u.Max.X + 1f, z = (u.Min.Z + u.Max.Z) * 0.5f;
            Put(s, d, u.Max.X + 60f, z);
            for (int k = 0; k < s.Rules.TickHz; k++) { Put(s, a, x, z); s.Step(); }   // 进攻方在旁边：不修
            Assert.Equal(0.5f, Health(s, 0), 3); Assert.False(s.FortRepairMask.Has(0));
            Put(s, a, u.Max.X + 60f, z + 5f);
            for (int k = 0; k < s.Rules.TickHz; k++) { Put(s, d, x, z); s.Step(); }   // 守方在旁边：一秒修回 1/25
            Assert.Equal(0.5f + 1f / 25f, Health(s, 0), 3);   // 25 秒：Pve.Fort.PvpRepairSec 的占位数
            Assert.True(s.FortRepairMask.Has(0));
            Assert.Empty(s.RepairSpentOf);   // 没有那本账：不花素材
        }

        // 地主留下的：PvE 机器人收着不摆；车照样停在停车场，守方能开，进攻方坐不进去
        [Fact]
        public void KeptRobotsStayPutAwayAndOnlyDefendersDriveTheKeptVehicles()
        {
            var r = Rules(1); var s = new Simulation(r);
            s.PlaceKept(new[] { MatchRuleSet.UnitRobotMelee, MatchRuleSet.UnitRobotRanged });
            for (int e = 0; e < s.Count; e++) Assert.False(s.E[e].Kind == EntityKind.Robot && s.E[e].Alive, "a kept PvE robot was put on the field");
            s.ParkKept(new[] { r.AddVehicleUnit(Vehicles.Blueprint("buggy")) }, 0, true);
            int car = s.ParkedCar; Assert.True(car >= 0); Assert.Equal(Def, s.E[car].Faction);
            int d = Outdoors.Out(s, s.JoinPlayer(Def, Rifle)), a = s.JoinPlayer(Att, Rifle); s.Step();
            uint seq = 0;
            Action<int> jumpBeside = who =>
            {
                Put(s, who, s.E[car].M.Pos.X + r.Units[s.E[car].Unit].Radius + 0.8f, s.E[car].M.Pos.Z); s.E[who].M.Y = s.E[car].M.Y;
                for (int t = 0; t < 5; t++) { s.SubmitInput(who, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
                s.SubmitInput(who, InputCmd.From(new Vec2(0f, 0f), 0f, InputCmd.Jump), seq++, 0, -1f); s.Step();
                for (int t = 0; t < 2; t++) { s.SubmitInput(who, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step(); }
            };
            jumpBeside(a);
            Assert.False(s.IsDriving(a)); Assert.True(s.E[car].Alive);   // 进攻方：坐不进守方的车
            Put(s, a, s.Terrain.ShipLanding.X, s.Terrain.ShipLanding.Z + 8f);
            jumpBeside(d);
            Assert.True(s.IsDriving(d));                                   // 守方：能开产区里留着的车（TPL-R78）
        }

        // 船记着归谁：占领无主产区的那一局里船归玩家（守方），被打掉还是玩家输——和原来一样
        [Fact]
        public void InAClaimMatchTheShipIsStillThePlayersAndLosingItLoses()
        {
            var zone = new ZoneId(0, 1);
            for (int k = 1; k <= ColonyWorld.Zones && (ColonyWorld.IsNative(zone) || ColonyWorld.Fort(zone) != null); k++) zone = new ZoneId(0, k);   // 一块空地
            string name = ColonyWorld.ClaimName(zone);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(0); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            s.JoinPlayer(-1, Rifle); s.Step();
            Assert.Equal(s.Rules.Pve.Defenders, s.E[s.PveShipEntity].Faction);
            Kill(s, s.PveShipEntity);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(s.Rules.WildFaction, s.Winner);
        }
        // 过联网：服务器和两个客户端（一守一攻）握手、收快照都走得通（按名字和参数造出来的是同一份规则集）；打完走的是 PvE 的同一个结算出口
        [Fact]
        public void TheMatchRunsOverTheNetAndEndsThroughTheSameSettlement()
        {
            var host = new StarStaker.Sim.Net.ArenaHost(Rules(1), 0);
            StarStaker.Sim.Net.PveSettlement settled = null; host.PveSettled = x => settled = x;
            var buf = new byte[StarStaker.Sim.Net.Proto.MaxMessage]; double now = 0;
            Func<string, int, InnerTests.NetPipe> connect = (key, side) =>
            {
                var pipe = new InnerTests.NetPipe { Now = now };
                int id = host.Connect(pipe); host.SetSessionKey(id, key);
                host.Receive(id, buf, pipe.Core.WriteHello(buf, side, StarStaker.Sim.Net.Proto.TierNone, "p"), now);
                return pipe;
            };
            var landlord = connect("guest:aaaaaaaa", Def); var raider = connect("guest:bbbbbbbb", Att);
            for (int k = 0; k < 60; k++) { now += 1000.0 / host.Rules.TickHz; host.Tick(now); }
            Assert.True(landlord.Core.Entity >= 0); Assert.True(raider.Core.Entity >= 0);
            Assert.Equal(Def, host.Sim.E[landlord.Core.Entity].Faction); Assert.Equal(Att, host.Sim.E[raider.Core.Entity].Faction);
            Assert.True(host.Sim.MatchRunning);
            Assert.Null(MatchRuleSet.FirstDifference(host.Rules, raider.Core.Rules));
            Assert.Equal(PvePhase.Swarm, raider.Core.Pve.Phase);
            Assert.All(raider.Core.BuildFunds ?? new int[0], have => Assert.Equal(0, have));   // 没有仓库
            Kill(host.Sim, host.Sim.PveShipEntity);
            now += 1000.0 / host.Rules.TickHz; host.Tick(now);
            Assert.NotNull(settled); Assert.True(settled.DefendersWon);
            Assert.Equal(host.Sim.Terrain.FortBuildings, settled.BuildingHealth.Length);   // 损伤照存（D-G10）
            Assert.All(settled.Carried, c => Assert.Null(c.Spent));                        // 没有花素材的账
        }
    }
}
