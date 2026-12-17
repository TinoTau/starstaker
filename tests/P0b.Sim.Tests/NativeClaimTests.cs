// 进攻占领有土著堡垒的无主产区（TPL-R03、R04、R55、R57）第一步：堡垒里的建筑分归属——土著的、玩家当场建的。
using System;
using StarStaker.Sim;
using Xunit;

namespace P0b.Sim.Tests
{
    public class NativeClaimTests
    {
        sealed class Log : IEventSink { public readonly System.Collections.Generic.List<MatchEvent> All = new System.Collections.Generic.List<MatchEvent>(); public void OnEvent(in MatchEvent e) { All.Add(e); } }
        static ZoneId FirstNative() { foreach (var z in ColonyWorld.All()) if (ColonyWorld.IsNative(z)) return z; throw new InvalidOperationException("no native zone"); }

        internal static Simulation Claim(out int player)
        {
            var slot = FirstNative();
            string name = ColonyWorld.ClaimName(slot);
            var p = MatchRuleSet.Create(name).Params; p.Seed = 3; p.DynamicJoin = true; p.CivLevel = ColonyWorld.CivLevelOf(slot); p.Party = 1;
            var s = new Simulation(MatchRuleSet.Create(name, p));
            player = s.JoinPlayer(-1, MatchRuleSet.UnitRifle); s.Step();
            var have = new int[s.Rules.Materials.Length];
            for (int m = 0; m < have.Length; m++) have[m] = 100;
            s.SetWarehouse(player, have);
            return s;
        }

        static int Entity(Simulation s, int building)
        {
            var c = s.Terrain.FortBuildingCorner(building, 0f);
            for (int e = 0; e < s.Count; e++) if (s.E[e].Kind == EntityKind.Structure && s.E[e].M.Pos.X == c.X && s.E[e].M.Pos.Z == c.Z) return e;
            return -1;
        }

        // 开局：土著堡垒立在产区上，每一栋都归土著阵营（墙上的武器打玩家、玩家打得到它）；土著不去拆自己的；运输船落在堡垒外面；玩家用不了它的指挥室
        [Fact]
        public void TheNativeFortressStandsAtTheStartAndEveryBuildingOfItIsTheNatives()
        {
            var s = Claim(out int a);
            var t = s.Terrain;
            Assert.True(t.HasFort); Assert.True(t.FortBuildings > 0);
            Assert.Equal(ColonyWorld.Fort(FirstNative()).Parts.Length, s.Rules.Pve.Fort.NativeParts);
            Assert.NotNull(s.FortLayout);
            for (int b = 0; b < t.FortBuildings; b++)
            {
                Assert.True(t.FortBuildingIsNative(b));
                Assert.Equal(s.Rules.WildFaction, s.E[Entity(s, b)].Faction);
            }
            Assert.True(t.FortSiegeMask.IsEmpty);          // 土著没有要拆的（玩家还没建）
            Assert.True(t.CommandBuilding < 0);            // 土著的指挥室不给玩家用
            Assert.Equal(ShipLandingKind.OpenGround, t.ShipLandingKind);
            Assert.True(s.Rules.IsHostile(s.E[a].Faction, s.Rules.WildFaction));
        }

        // 玩家当场建的：接在土著的零件后面、归玩家；土著的那几栋还归土著；土著拆的只是玩家的；土著的拆不了、也不能挨着建
        [Fact]
        public void WhatThePlayerBuildsIsTheirsAndTheNativeBuildingsCannotBeTakenDownOrTouched()
        {
            var s = Claim(out int a);
            int natives = s.Terrain.FortBuildings, nativeParts = s.Rules.Pve.Fort.NativeParts;
            var native = ColonyWorld.Fort(FirstNative());
            var piece = FortBuildTests.Piece(s, true); var at = FortBuildTests.Spot(s, a, piece);
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            var t = s.Terrain;
            Assert.Equal(natives + 1, t.FortBuildings);
            for (int i = 0; i < nativeParts; i++) Assert.Equal(native.Parts[i].Pos.X, s.FortLayout.Parts[i].Pos.X);   // 土著的零件仍排在最前面
            int mine = -1;
            for (int b = 0; b < t.FortBuildings; b++) if (!t.FortBuildingIsNative(b)) { Assert.Equal(-1, mine); mine = b; }
            Assert.True(mine >= 0);
            Assert.Equal(s.Rules.Pve.Defenders, s.E[Entity(s, mine)].Faction);
            Assert.True(t.FortSiegeMask.Has(mine));
            for (int b = 0; b < t.FortBuildings; b++) if (b != mine) Assert.False(t.FortSiegeMask.Has(b));
            int theirs = mine == 0 ? 1 : 0;
            Assert.NotNull(s.RemoveBuilding(a, theirs, out int[] back));
            // 贴着土著的外墙接一段不分组的墙：会和它连成一栋，不行（TPL-R57 第 6 条）。放的位置不吸附到格子上，才贴得正好
            s.Rules.Pve.Fort.PlaceSnap = 0f;
            int wall = -1;
            for (int b = 0; b < t.FortBuildings && wall < 0; b++) if (t.FortBuildingIsNative(b) && t.FortBuildingIsWall(b)) wall = b;
            var u = t.Fort.Units[wall];
            var stub = Blueprint.Parse("blueprint stub 1\npart wall -1 0 3 0 4 3 1 0 0 0\n");
            var funds = new int[s.Rules.Materials.Length]; for (int m = 0; m < funds.Length; m++) funds[m] = 999;
            float x = u.Max.X + 4f, z = (u.Min.Z + u.Max.Z) * 0.5f;
            Assert.Equal("it touches the natives' fortress", BuiltFort.Check(s.Rules, t, s.FortLayout, s.FortPartHealth(), stub, x, z, 0, new Vec2(x, z), funds, out ZonePlacement placed));
            Assert.Null(BuiltFort.Check(s.Rules, t, s.FortLayout, s.FortPartHealth(), stub, x + 1f, z, 0, new Vec2(x, z), funds, out placed));   // 离开一米就行
        }

        // 电分两张网（TPL-R57 第 2 条）：玩家的电只算玩家的能源设施；土著的能源只给土著的建筑
        [Fact]
        public void PowerIsTwoGridsTheNativesAndThePlayers()
        {
            var s = Claim(out int a);
            Assert.Equal(0f, s.PowerSupply);   // 土著有能源设施，玩家这边还没有：玩家的网上没有电
            for (int b = 0; b < s.Terrain.FortBuildings; b++) Assert.True(s.FortBuildingWorking(b), "native building " + b + " should be powered by the natives' own energy");
            var piece = FortBuildTests.Piece(s, false); var at = FortBuildTests.Spot(s, a, piece);
            Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay));
            for (int k = 0; k < 20 * s.Rules.TickHz + 5; k++) s.Step();
            Assert.True(s.PowerSupply > 0f);
        }

        static float Full(Simulation s, int b) { return s.FortBuildingFull(b); }

        // TPL-R58：“土著堡垒就属于土著阵营，拥有独立的血量，分摊给每个土著建筑”——玩家建多少栋，土著每栋的血都不变；玩家这边按自己的栋数分
        [Fact]
        public void TheNativeFortressHasItsOwnHealthSharedOnlyAmongNativeBuildings()
        {
            var s = Claim(out int a);
            int natives = s.Terrain.FortBuildings; int e0 = Entity(s, 0);
            float each = s.Rules.Pve.NativeFortHealth / natives;
            Assert.Equal(each, Full(s, 0), 2); Assert.Equal(each, s.E[e0].Shield, 2); Assert.Equal(each, s.MaxShieldOf(e0), 2);
            var piece = FortBuildTests.Piece(s, false);
            for (int k = 0; k < 2; k++) { var at = FortBuildTests.Spot(s, a, piece, 10f + 3f * k); Assert.Null(s.PlaceBuilding(a, piece, at.X, at.Z, 0, out int[] pay)); }
            var t = s.Terrain; int mine = 0;
            for (int b = 0; b < t.FortBuildings; b++)
            {
                if (t.FortBuildingIsNative(b)) { Assert.Equal(each, Full(s, b), 2); Assert.Equal(each, s.E[Entity(s, b)].Shield, 2); }
                else { mine++; Assert.Equal(s.Rules.Pve.FortHealth / 2f, Full(s, b), 2); }
            }
            Assert.Equal(2, mine); Assert.Equal(natives, t.FortBuildings - mine);
        }

        // TPL-R58：土著外墙上有武器，打玩家；玩家的子弹打得掉土著建筑的血；土著建筑被打毁不算守方损失的建筑
        [Fact]
        public void NativeWallsCarryWeaponsThatHitThePlayerAndThePlayerCanDamageNativeBuildings()
        {
            var s = Claim(out int a); var log = new Log(); s.Events = log;
            var t = s.Terrain; int wall = -1, arms = 0;
            foreach (var p in t.Fort.Parts) if (Bake.IsAttachment(p)) arms++;
            Assert.True(arms > 0, "the native fortress carries no weapons");
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b) && (wall < 0 || t.Fort.Units[b].Max.Z > t.Fort.Units[wall].Max.Z)) wall = b;   // 最外面的一排（里面那排被它挡着）
            Assert.True(s.FortBuildingWorking(wall), "the natives' own energy should power their wall weapons");
            // 人站到墙外 12 米：墙上的武器展开、开火，人掉血
            var u = t.Fort.Units[wall]; var near = new Vec2((u.Min.X + u.Max.X) * 0.5f, u.Max.Z + 12f);
            s.E[a].M.Pos = near; s.E[a].M.SafeLeft = 0;   // 测试里直接把人挪过去，船边入场的 30 秒无敌（TPL-R23）手动去掉（正常是走出船边那一圈就没有）
            float before = s.E[a].Shield; bool hurt = false;
            for (int k = 0; k < 20 * s.Rules.TickHz && !hurt; k++) { s.Step(); if (!s.E[a].Alive || s.E[a].Shield < before) hurt = true; s.E[a].M.Pos = near; }
            Assert.True(hurt, "the native wall weapons never hit a player standing 12 m away");
            int fired = 0; foreach (var ev in log.All) if (ev.Type == MatchEventType.VehicleFire) fired++;
            Assert.True(fired > 0);
            // 玩家的伤害落得到土著建筑上
            int e = Entity(s, wall); float hp = s.E[e].Shield; int src = a;
            s.Damage(src, s.E[src].Faction, 0, e, s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitRifle].Weapon], 500f, 0, 0, -1);
            Assert.True(s.E[e].Shield < hp, "a player's hit did not damage the native building");
            for (int k = 0; k < 200 && s.E[e].Alive; k++) { s.Damage(src, s.E[src].Faction, 0, e, s.Rules.Weapons[s.Rules.Units[MatchRuleSet.UnitRifle].Weapon], 500f, 0, 0, -1); s.Step(); s.E[a].M.Pos = new Vec2(near.X, near.Z + 60f); }   // 人挪远，不让墙上的武器把人打死
            Assert.False(s.Terrain.FortBuildingAlive(wall), "alive " + s.E[e].Alive + " shield " + s.E[e].Shield + " phase " + s.Phase + " ended " + s.Ended); Assert.Equal(0, s.FortBuildingsLost);
        }
    }
}
