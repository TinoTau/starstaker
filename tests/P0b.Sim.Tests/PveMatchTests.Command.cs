// 指挥室（ARC-R350 至 R373，用户 2026-12-14）：外面世界里一座敞着大门的屋子。守方在里面出生、复活；在屋里人变小、只能走路、敌方看不到打不到；
// 别的单位进不来；出生、复活后第一次走出大门有 30 秒无敌（期间不能攻击，走远就没了）；被毁就不能复活。
// 做法见 CommandRoom.cs。这里的开场不用 Outdoors.Out：看的就是人在屋里的事。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public partial class PveMatchTests
    {
        static Simulation Indoors(MatchRuleSet r, out Log log, out int p)
        {
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            p = s.JoinPlayer(0, Rifle);
            Assert.True(p >= 0);
            return s;
        }

        /// <summary>朝 to 走，走到跟前或者超时为止。until 不为 null：它成立了也停。</summary>
        static void WalkTo(Simulation s, int e, Vec2 to, Func<bool> until = null, double maxSec = 20)
        {
            int n = (int)(maxSec * s.Rules.TickHz);
            for (int k = 0; k < n; k++)
            {
                Vec2 d = to - s.E[e].M.Pos;
                if (d.Len < 0.1f || (until != null && until())) break;
                s.SubmitInput(e, InputCmd.From(d.Normalized, (float)Math.Atan2(d.Z, d.X), 0), seq++, 0, -1f);
                s.Step();
            }
        }

        static void Stand(Simulation s, int e, double sec)
        {
            int n = (int)Math.Round(sec * s.Rules.TickHz);
            for (int k = 0; k < n; k++) { s.SubmitInput(e, InputCmd.From(new Vec2(0f, 0f), s.E[e].M.Facing, 0), seq++, 0, -1f); s.Step(); }
        }

        /// <summary>从屋里走出大门（到门外一步远）。</summary>
        static void WalkOut(Simulation s, int e) { WalkTo(s, e, s.Terrain.CommandPoint(0, 0f, 0f)); WalkTo(s, e, s.Terrain.CommandRoomOf(0).Door); WalkTo(s, e, s.Terrain.CommandRoomOf(0).DoorOut); }
        /// <summary>从门外走进屋里（到复活点）。</summary>
        static void WalkIn(Simulation s, int e) { WalkTo(s, e, s.Terrain.CommandRoomOf(0).DoorOut); WalkTo(s, e, s.Terrain.CommandRoomOf(0).Door); WalkTo(s, e, s.Terrain.CommandPoint(0, 0f, 0f)); }

        // ARC-R350、R351：“堡垒复活点是在指挥室里”“走出来才到外面”；ARC-R370：“帐篷一样敞开的大门……屋外的景色和单位仍然能从屋内看到”（同一个房间、同一套坐标）；
        // ARC-R371：“把视角拉近，人物变小”；ARC-R372：敌方的攻击“打不进来”；ARC-R354：“敌方玩家无法进入”
        [Fact]
        public void DefendersStartInsideTheCommandRoomSmallAndUntouchableAndNativesCannotComeIn()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain; var c = r.Pve.Fort.Command;
            Assert.True(t.CommandRoomOpen); Assert.Equal(FacilityKind.Command, t.Fort.Units[t.CommandBuildingOf(0)].Kind);
            // 入场就在屋里：还是外面那个房间、站在地面上，位置在指挥室这栋建筑的外形里面
            Assert.Equal(Terrain.MainRoom, s.E[p].M.Room);
            Assert.True(t.InCommandRoom(Terrain.MainRoom, s.E[p].M.Pos)); Assert.True(s.Sheltered(p));
            var u = t.Fort.Units[t.CommandBuildingOf(0)];
            Assert.InRange(s.E[p].M.Pos.X, u.Min.X, u.Max.X); Assert.InRange(s.E[p].M.Pos.Z, u.Min.Z, u.Max.Z);
            Assert.Equal(t.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z), s.E[p].M.Y, 3);
            Assert.Equal(0, s.E[p].M.SafeLeft);
            // 人变小：走得慢（速度乘 Scale）
            WalkTo(s, p, t.CommandPoint(0, 0f, 1.5f));
            Vec2 a = s.E[p].M.Pos; Vec2 along = (t.CommandPoint(0, 0f, -1.5f) - a).Normalized;
            for (int k = 0; k < r.TickHz; k++) { s.SubmitInput(p, InputCmd.From(along, 0f, 0), seq++, 0, -1f); s.Step(); }
            float walked = (s.E[p].M.Pos - a).Len;
            Assert.InRange(walked, r.Units[Rifle].Speed * c.Scale * 0.8f, r.Units[Rifle].Speed * c.Scale * 1.05f);
            // 墙挡得住：朝背面的墙一直走，出不去
            Vec2 back = t.CommandPoint(0, -10f, 0f);
            for (int k = 0; k < 15 * r.TickHz; k++) { Vec2 d = back - s.E[p].M.Pos; s.SubmitInput(p, InputCmd.From(d.Normalized, 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.Sheltered(p));
            // 在屋里不能攻击、不能跳
            Press(s, p, 0f, InputCmd.Light, 5);
            Assert.Equal(0, s.E[p].M.AttackCd); Assert.Equal(0, s.E[p].M.WindLeft); Assert.Equal(0, s.ProjCount);
            Press(s, p, 0f, InputCmd.Jump, 3);
            Assert.Equal(t.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z), s.E[p].M.Y, 3);
            // 门外的小怪：看不到他、打不到他，也走不进来（一直朝屋里走也进不来）
            int g = Native(s, r.Pve.NativeGrunt, t.CommandRoomOf(0).DoorOut.X, t.CommandRoomOf(0).DoorOut.Z);
            float full = s.E[p].Shield;
            WalkTo(s, p, t.CommandPoint(0, 1.5f, 0f));   // 走到门里面一点，离小怪很近
            for (int k = 0; k < 6 * r.TickHz; k++)
            {
                s.E[g].M.Vel = (t.CommandRespawn(0) - s.E[g].M.Pos).Normalized * r.Units[r.Pve.NativeGrunt].Speed;   // 朝屋里走
                s.SubmitInput(p, InputCmd.From(new Vec2(0f, 0f), 0f, 0), seq++, 0, -1f); s.Step();
                Assert.False(t.InCommandRoom(Terrain.MainRoom, s.E[g].M.Pos), "a native got into the command room");
            }
            Assert.NotEqual(p, s.E[g].Target); Assert.Equal(full, s.E[p].Shield);
            // 直接给伤害也不算（敌方的攻击打不进来）
            s.Damage(g, s.E[g].Faction, 0, p, W(s, MatchRuleSet.WeaponEnvironment), 100f, 0, 0, -1);
            Assert.Equal(full, s.E[p].Shield);
        }

        // ARC-R373：30 秒“从走出大门算”；ARC-R368：“在安全区域不能攻击”，离开以后再回来也不再无敌；ARC-R369：只有出生、复活后第一次
        [Fact]
        public void TheFirstWalkOutOfTheDoorGivesThirtySecondsWithoutAttackingAndOnlyOncePerLife()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain; var c = r.Pve.Fort.Command;
            float full = s.E[p].Shield;
            WalkOut(s, p);
            Assert.False(s.Sheltered(p));
            Assert.InRange(s.E[p].M.SafeLeft, s.Ticks(c.SafeSec) - 3 * r.TickHz, s.Ticks(c.SafeSec));
            var doors = log.Of(MatchEventType.CommandRoomDoor);
            Assert.Single(doors); Assert.Equal(p, doors[0].A); Assert.Equal(0, doors[0].B);
            // 出来以后恢复原来的大小：走得和平常一样快
            Vec2 a = s.E[p].M.Pos; Vec2 dir = (t.CommandRoomOf(0).DoorOut - t.CommandRoomOf(0).Door).Normalized;
            for (int k = 0; k < r.TickHz / 2; k++) { s.SubmitInput(p, InputCmd.From(dir, 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.InRange((s.E[p].M.Pos - a).Len, r.Units[Rifle].Speed * 0.5f * 0.8f, r.Units[Rifle].Speed * 0.5f * 1.05f);
            // 无敌期间：小怪打不动他（按攻击会解除无敌，TPL-R83：放到这条测试的最后看）
            int g = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X + dir.X * 1.2f, s.E[p].M.Pos.Z + dir.Z * 1.2f);
            Stand(s, p, 4);
            Assert.Equal(full, s.E[p].Shield); Assert.True(s.E[p].M.SafeLeft > 0);
            s.E[g].Alive = false;
            // 回屋里再出来：还是那一份接着数，不重新给
            int left = s.E[p].M.SafeLeft;
            WalkIn(s, p);
            Assert.True(s.Sheltered(p));
            WalkOut(s, p);
            Assert.InRange(s.E[p].M.SafeLeft, 1, left - 1);
            // 离开指挥室附近：不再无敌，这时才打得出去，小怪也打得动他
            Vec2 far = t.CommandRoomOf(0).Door + dir * (c.SafeRadius + 1.5f);
            WalkTo(s, p, far, () => s.E[p].M.SafeLeft == 0);
            Assert.Equal(0, s.E[p].M.SafeLeft);
            Press(s, p, 0f, InputCmd.Light, 5);
            Assert.True(s.E[p].M.AttackCd > 0 || s.E[p].M.WindLeft > 0 || s.ProjCount > 0, "outside the safety the attack goes out");
            g = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X + 1.2f, s.E[p].M.Pos.Z);
            Stand(s, p, 4);
            Assert.True(s.E[p].Shield < full, "outside the safety a grunt hurts him again");
            s.E[g].Alive = false;
            // 再回屋里、再出来：不再无敌（ARC-R368“就算再回安全区域也不是无敌了”）
            WalkIn(s, p);
            Assert.True(s.Sheltered(p));
            WalkOut(s, p);
            Assert.False(s.Sheltered(p)); Assert.Equal(0, s.E[p].M.SafeLeft);
            // 被打死、复活：在屋里复活，走出来又有 30 秒
            s.Damage(-1, -1, 0, p, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.False(s.E[p].Alive);
            Run(s, r.RespawnSec + 0.5);
            Assert.True(s.E[p].Alive); Assert.True(s.Sheltered(p));
            WalkOut(s, p);
            Assert.InRange(s.E[p].M.SafeLeft, s.Ticks(c.SafeSec) - 3 * r.TickHz, s.Ticks(c.SafeSec));
            // 还在门口的无敌里按攻击：无敌当场解除，这一下照常打出去（TPL-R83；原来这里查的是“按攻击打不出去”）
            int shots = s.ProjCount;
            Press(s, p, 0f, InputCmd.Light, 5);
            Assert.Equal(0, s.E[p].M.SafeLeft);
            Assert.True(s.E[p].M.AttackCd > 0 || s.E[p].M.WindLeft > 0 || s.ProjCount > shots, "attacking ends the protection and the attack goes out");
        }

        // ARC-R352：“全部指挥室被毁就不能复活”；ARC-R362：指挥室被毁、玩家全倒下“不算，继续到时间到”
        [Fact]
        public void ADestroyedCommandRoomSheltersNobodyAndEndsRespawningWithoutLosingTheMatch()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain;
            Assert.True(s.Sheltered(p));
            float eye = t.FieldHeight(t.CommandRespawn(0).X, t.CommandRespawn(0).Z) + 1f;
            // 壳在：背面的墙挡着视线；从大门看得出去（屋里屋外是同一个地方，ARC-R370）
            Assert.False(t.Los(Terrain.MainRoom, t.CommandPoint(0, 0f, 0f), eye, t.CommandPoint(0, -8f, 0f), eye));
            Assert.True(t.Los(Terrain.MainRoom, t.CommandPoint(0, 0f, 0f), eye, t.CommandRoomOf(0).DoorOut, eye));
            // 指挥室被打成废墟：壳没了，屋里的人不再受保护
            s.Damage(-1, -1, 0, s.FortBuildingEntity(t.CommandBuildingOf(0)), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 2f, 0, 0, -1);
            Stand(s, p, 0.2);
            Assert.False(t.CommandRoomOpen); Assert.False(s.Sheltered(p));
            Assert.True(t.Los(Terrain.MainRoom, t.CommandPoint(0, 0f, 0f), eye, t.CommandPoint(0, -8f, 0f), eye));
            // 被打死：不能复活；对局没有因此结束（别的建筑还在）
            s.Damage(-1, -1, 0, p, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.False(s.E[p].Alive);
            Run(s, r.RespawnSec * 3 + 1);
            Assert.False(s.E[p].Alive);
            Assert.False(s.Ended); Assert.NotEqual(PvePhase.Lost, s.Phase);
        }

        // 躲在屋里的人不算“在建筑旁边”（ARC-R328 只有己方玩家在建筑附近才修）：不然躲着就能修
        [Fact]
        public void APlayerShelteredInTheCommandRoomDoesNotRepairBuildings()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            int n = Simulation.FortBuildingCount(r);
            r.Pve.Fort.StartHealth = string.Join(",", System.Linq.Enumerable.Repeat("0.5", n));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            s.SetWarehouse(p, System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(1000, r.Materials.Length)));   // 修堡垒花的是他带进对局的仓库（TPL-R35）
            var t = s.Terrain;
            int cmd = s.FortBuildingEntity(t.CommandBuildingOf(0));
            Stand(s, p, 2);
            Assert.True(s.Sheltered(p));
            Assert.Equal(0.5f, s.E[cmd].Shield / WallFull, 3);
            Assert.True(s.FortRepairMask.IsEmpty);
            // 走出去站在指挥室门口：开始修
            WalkOut(s, p);
            Stand(s, p, 1);
            Assert.True(s.E[cmd].Shield / WallFull > 0.52f);
        }

        // 没有指挥室的堡垒（内置的 walls 那一份，只给测试用）：照旧在外面的出生点出生
        [Fact]
        public void AFortressWithoutACommandRoomSpawnsPlayersOutsideAsBefore()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.Fort.Layout = "walls";
            Log log; int p;
            var s = Indoors(r, out log, out p);
            Assert.False(s.Terrain.HasCommandRoom); Assert.False(s.Terrain.CommandRoomOpen); Assert.False(s.Sheltered(p));
            Assert.Equal(Terrain.MainRoom, s.E[p].M.Room);
            Assert.Equal(s.Terrain.FieldHeight(s.E[p].M.Pos.X, s.E[p].M.Pos.Z), s.E[p].M.Y, 3);
        }

        // 2026-12-14 用户在 Unity 里：“门口容易卡住”。变小的人贴着门边往外走，出了屋不能马上变回原样大小（会嵌进门两侧的墙里、卡死）：
        // 等原样大小的身体放得下的那一步才变回去（MotorState.CommandSmall）。
        [Theory]
        [InlineData(1.05f)]
        [InlineData(-1.05f)]
        [InlineData(0.9f)]
        public void WalkingOutAlongTheEdgeOfTheDoorDoesNotGetStuck(float side)
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain;
            Vec2 dir = (t.CommandRoomOf(0).DoorOut - t.CommandRoomOf(0).Door).Normalized;
            WalkTo(s, p, t.CommandPoint(0, 1.5f, side));          // 屋里，正对着门边
            Assert.True(s.Sheltered(p));
            for (int k = 0; k < 3 * r.TickHz; k++) { s.SubmitInput(p, InputCmd.From(dir, 0f, 0), seq++, 0, -1f); s.Step(); }   // 一直朝门外的方向走
            Assert.False(s.Sheltered(p));
            Assert.True(Vec2.Dot(s.E[p].M.Pos - t.CommandRoomOf(0).Door, dir) > 2f, "still at the door: " + Vec2.Dot(s.E[p].M.Pos - t.CommandRoomOf(0).Door, dir));
            // 再走回来：不用对正，贴着门的同一边直着往里走也进得去（到门口先变小）
            Vec2 startOut = t.CommandRoomOf(0).Door + dir * 3f + (t.CommandPoint(0, 0f, side) - t.CommandPoint(0, 0f, 0f));
            WalkTo(s, p, startOut);
            for (int k = 0; k < 3 * r.TickHz && !s.Sheltered(p); k++) { s.SubmitInput(p, InputCmd.From(dir * -1f, 0f, 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.Sheltered(p));
        }

        // ARC-R358：“其他设施也是一样，都需要一个入口，己方玩家可以随时进入设施”；2026-12-14 18:35：“其他设施把大门做出来就行，内部可以先空着”。
        // 每座功能设施都有一间带大门的室内：己方玩家走得进去（变小、敌方打不到），土著进不去；从别的设施出来不给 30 秒无敌（那是指挥室的，ARC-R356）。
        [Fact]
        public void EveryFacilityHasADoorAndARoomDefendersCanWalkInto()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log; int p;
            var s = Indoors(r, out log, out p);
            var t = s.Terrain;
            int facilities = 0;
            for (int i = 0; i < t.Fort.Parts.Length; i++) if (t.Fort.Parts[i].Class == PartClass.Facility) { facilities++; Assert.True(t.FortRoomOfPart[i] >= 0); } else Assert.Equal(-1, t.FortRoomOfPart[i]);
            Assert.Equal(facilities, t.FortRooms.Length);
            Assert.True(facilities >= 3);   // 能源、车间、指挥室
            WalkOut(s, p);
            s.E[p].M.SafeLeft = 0;          // 指挥室给的无敌先拿掉，下面看别的设施给不给
            for (int k = 0; k < t.FortRooms.Length; k++)
            {
                if (k == t.CommandRooms[0]) continue;
                var room = t.FortRooms[k];
                // 摆到这间屋的门外一步远，直着走进去
                s.E[p].M.Pos = room.DoorOut; s.E[p].M.Vel = new Vec2(0f, 0f); s.E[p].M.Y = t.FieldHeight(room.DoorOut.X, room.DoorOut.Z); s.E[p].M.Warps++;
                WalkTo(s, p, room.Point(0f, 0f));
                Assert.Equal(k, t.FortRoomAt(s.E[p].M.Room, s.E[p].M.Pos));
                Assert.True(s.Sheltered(p)); Assert.True(s.E[p].M.CommandSmall);
                Assert.False(t.InCommandRoom(s.E[p].M.Room, s.E[p].M.Pos));
                // 土著站不进来
                Assert.True(t.FortRoomKeepsOut(Terrain.MainRoom, room.Point(0f, 0f), r.Units[r.Pve.NativeGrunt].Radius));
                // 走出来：恢复原样大小，没有无敌
                WalkTo(s, p, room.Door); WalkTo(s, p, room.DoorOut);
                Stand(s, p, 0.2);
                Assert.False(s.Sheltered(p)); Assert.False(s.E[p].M.CommandSmall);
                Assert.Equal(0, s.E[p].M.SafeLeft);
            }
        }
    }
}
