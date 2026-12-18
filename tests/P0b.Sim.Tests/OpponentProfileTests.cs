// 产区 PvP 第二步（设计文档 V0.27.6 第九十节、第九十五节；TPL-R77）：对手档案（一张表：主武器、肉鸽等级、一身装备、打法）、每个席位各自的肉鸽起始等级、
// 攻城和守城的代打打法（进攻方有人拆外墙、有人护船；守方守墙、看准了出去打船）。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class OpponentProfileTests
    {
        const int Def = 0, Att = 1;
        const int Rifle = MatchRuleSet.UnitRifle;

        static MatchRuleSet Rules(int perSide, params string[] more)
        {
            var tuning = new[] { "Pve.Fort.WeaponsFire=false", "Pve.HurricaneEverySec=100000" }.Concat(more).ToArray();
            return MatchRuleSet.Create("pvp-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning });
        }
        static void Put(Simulation s, int e, float x, float z)
        {
            s.E[e].M.Room = (byte)Terrain.MainRoom; s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }
        static BotDifficulty Base() { return new BotDifficulty { UseGrowth = true, Pathfind = true }; }

        // 表：六档，名字不重样；每一档配五种主武器都穿得上（合规）；穿上以后肉鸽等级、副武器、套装件数照表
        [Fact]
        public void EveryProfileDressesASeatWithItsLevelsSecondaryAndSet()
        {
            Assert.Equal(new[] { "novice", "beginner", "skilled", "veteran", "maxed", "raider" }, OpponentProfiles.All.Select(p => p.Name).ToArray());
            Assert.Throws<ArgumentException>(() => OpponentProfiles.Find("nobody"));
            foreach (var p in OpponentProfiles.All)
                foreach (int unit in MatchRuleSet.PlayerUnits)
                {
                    var s = new Simulation(Rules(1));
                    int e = s.JoinPlayer(Att, Rifle);
                    var worn = OpponentProfiles.Dress(s, e, p, unit, new Rng(unit * 31 + 7));
                    Assert.Null(s.Rules.Equip.Check(worn, s.Rules.Growth));
                    Assert.Equal(p.Weapon >= 0 ? p.Weapon : unit, (int)s.E[e].Unit);   // 档案定了主武器的用它定的（偷家：榴弹）
                    var weapon = worn.Items[(int)Slot.Weapon];
                    int[] own = { weapon.RogRange, weapon.RogSpeed, weapon.RogTrack };
                    for (int d = 0; d < Rog.Dims; d++) Assert.Equal(Math.Max(p.Main[d], own[d]), s.MainLevel(e, d));   // 档案的等级和武器自带的取大的
                    int q = s.SlotOf[e];
                    if (p.Secondary == -1) { Assert.Equal(-1, s.SecKind[q]); continue; }
                    Assert.True(s.SecKind[q] >= 0); if (p.Secondary >= 0) Assert.Equal(p.Secondary, s.SecKind[q]);
                    for (int d = 0; d < Rog.Dims; d++) Assert.Equal(p.Sec, (int)s.RogSec[q][d]);
                    int a, b; s.Rules.Equip.SetPieces(worn, worn.Secondary, out a, out b);
                    Assert.Equal(p.SetPieces, a + b);
                    if (p.SetSide >= 0) Assert.Equal(p.SetPieces, p.SetSide == 0 ? a : b);
                    Assert.Equal(p.Necklace, worn.Items[(int)Slot.Necklace] != null);
                }
            var raider = OpponentProfiles.Find("raider");   // DSH-08：“烟雾弹套装B四件套+攻速6榴弹炮”
            Assert.Equal(MatchRuleSet.UnitGrenade, raider.Weapon); Assert.Equal((int)SecondaryKind.Smoke, raider.Secondary); Assert.Equal(6, raider.Main[Rog.Speed]); Assert.Equal(1, raider.SetSide); Assert.Equal(4, raider.SetPieces);
        }

        // 每个席位各自的肉鸽起始等级：同一局里两个人可以不一样；之后换装备不掉回去；整局的那个数照旧管所有人；出界的报错
        [Fact]
        public void EachSeatHasItsOwnStartingLevels()
        {
            var s = new Simulation(Rules(1));
            int d = s.JoinPlayer(Def, Rifle), a = s.JoinPlayer(Att, Rifle);
            var rng = new Rng(5);
            OpponentProfiles.Dress(s, d, OpponentProfiles.Find("novice"), Rifle, rng);
            OpponentProfiles.Dress(s, a, OpponentProfiles.Find("maxed"), Rifle, rng);
            for (int k = 0; k < Rog.Dims; k++) { Assert.Equal(6, s.MainLevel(a, k)); Assert.True(s.MainLevel(d, k) <= 1); }
            Assert.Equal(5, (int)s.RogSec[s.SlotOf[a]][0]); Assert.Equal(0, (int)s.RogSec[s.SlotOf[d]][0]);
            // 换一身（换成剑、别的套装）：席位的等级还在
            s.Wear(a, Loadout.Parse(s.Rules.Equip.BotOutfit(MatchRuleSet.UnitSword, (int)SecondaryKind.Mine, 0, 0, 0).ToString()));
            for (int k = 0; k < Rog.Dims; k++) Assert.Equal(6, s.MainLevel(a, k));
            Assert.Throws<ArgumentException>(() => s.SetSeatLevels(a, new[] { 7, 0, 0 }, 0));
            Assert.Throws<ArgumentException>(() => s.SetSeatLevels(a, new[] { 0, 0 }, 0));
            Assert.Throws<ArgumentException>(() => s.SetSeatLevels(a, new[] { 0, 0, 0 }, 6));
            // 整局的起始等级（原有的 Growth.StartMainLevel）照旧：没单独定过的席位也有
            var t = new Simulation(Rules(1, "Growth.StartMainLevel=3"));
            int p = t.JoinPlayer(Def, Rifle), o = t.JoinPlayer(Att, Rifle);
            t.SetSeatLevels(o, new[] { 5, 1, 0 }, 2);
            Assert.Equal(3, t.MainLevel(p, Rog.Range)); Assert.Equal(5, t.MainLevel(o, Rog.Range)); Assert.Equal(3, t.MainLevel(o, Rog.Speed)); Assert.Equal(3, t.MainLevel(o, Rog.Track));
        }

        // 打法：档案只改代打设置里的那几项，别的照原样
        [Fact]
        public void AProfilesStyleChangesOnlyReactionAimDodgeAndObjective()
        {
            var from = Base(); from.RoamSpread = 33f;
            var novice = OpponentProfiles.Find("novice").Style(from); var veteran = OpponentProfiles.Find("veteran").Style(from); var raider = OpponentProfiles.Find("raider").Style(from);
            Assert.True(novice.ReactionSec > from.ReactionSec); Assert.True(novice.AimErrorRad > from.AimErrorRad); Assert.Equal(0f, novice.DodgeBelowShield);   // 反应慢、瞄不准、不闪避
            Assert.True(veteran.ReactionSec < from.ReactionSec); Assert.True(veteran.AimErrorRad < from.AimErrorRad); Assert.True(veteran.DodgeBelowShield > from.DodgeBelowShield);
            Assert.True(raider.ZoneObjectiveOnly); Assert.False(novice.ZoneObjectiveOnly);
            Assert.Equal(33f, novice.RoamSpread); Assert.True(novice.Pathfind); Assert.True(novice.UseGrowth);
            Assert.Equal(0.2f, from.ReactionSec);   // 原来那一份没被改
        }

        // 分工（看代打“没有目标时去哪”）：进攻方每两名里一名守船、不追远；只有一个人时不守船；别的去拆最近的一段外墙（设施不是目标）。
        // 守方：外墙挨了打，往打过来的地方去；有一阵没挨打，每两名里一名出去打船，别的守在堡垒里
        [Fact]
        public void AttackersSplitIntoSiegeAndShipGuardAndDefendersHoldTheWallOrRaidTheShip()
        {
            var s = new Simulation(Rules(2));
            int d0 = s.JoinPlayer(Def, Rifle), d1 = s.JoinPlayer(Def, Rifle), a0 = s.JoinPlayer(Att, Rifle), a1 = s.JoinPlayer(Att, Rifle);
            s.Step();
            var t = s.Terrain; var diff = Base();
            var att = new WorldView(s, Att); var def = new WorldView(s, Def);
            Assert.False(att.GuardsShip(a0, diff)); Assert.True(att.GuardsShip(a1, diff));
            Assert.False(def.GuardsShip(d0, diff)); Assert.False(def.GuardsShip(d1, diff));
            Assert.Equal(t.ShipLanding.X, att.RoamFor(a1, diff).X); Assert.Equal(diff.ZoneGuardLeash, att.LeashFor(a1, diff)); Assert.Equal(diff.LeashRange, att.LeashFor(a0, diff));
            // 拆墙的目标：最近的一段还立着的外墙；打掉它换下一段；守方没有这种目标
            bool entrance; Vec2 stand; int wall;
            Assert.True(att.NativeObjective(s.E[a0].M.Pos, out entrance, out stand, out wall));
            Assert.False(entrance); Assert.True(t.FortBuildingIsWall(wall));
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b) && b != wall) Assert.True(Vec2.DistSq(s.E[a0].M.Pos, t.Fort.Units[b].Centre) >= Vec2.DistSq(s.E[a0].M.Pos, t.Fort.Units[wall].Centre));
            Assert.False(def.NativeObjective(s.E[d0].M.Pos, out entrance, out stand, out int none));
            // 守方：刚开局外墙没挨过打——第二名出去打船，第一名守在堡垒
            Assert.Equal(t.ShipLanding.X, def.RoamFor(d1, diff).X); Assert.Equal(t.ShipLanding.Z, def.RoamFor(d1, diff).Z);
            Assert.Equal(t.FortCentre.X, def.RoamFor(d0, diff).X);
            // 外墙挨了进攻方一下：两名都往打过来的地方去（出去打船的那名也回防）
            Put(s, a0, t.FortCentre.X + t.FortHalf + 12f, t.FortCentre.Z);
            s.Damage(a0, Att, 0, s.FortBuildingEntity(wall), s.Rules.Weapons[s.Rules.Units[Rifle].Weapon], 50f, 0, 0, -1);
            Assert.Equal(s.E[a0].M.Pos.X, def.RoamFor(d0, diff).X); Assert.Equal(s.E[a0].M.Pos.X, def.RoamFor(d1, diff).X);
            // 过了一阵没再挨打：照旧
            for (int k = 0; k < (int)((diff.ZoneRaidQuietSec + 1f) * s.Rules.TickHz); k++) s.Step();
            Assert.Equal(t.ShipLanding.X, def.RoamFor(d1, diff).X); Assert.Equal(t.FortCentre.X, def.RoamFor(d0, diff).X);
            // 进攻方只有一个人：不守船
            var one = new Simulation(Rules(1));
            one.JoinPlayer(Def, Rifle); int solo = one.JoinPlayer(Att, Rifle); one.Step();
            Assert.False(new WorldView(one, Att).GuardsShip(solo, diff));
        }

        static List<IController> Bots(Simulation s, int faction, BotDifficulty diff, List<WorldView> views, params int[] entities)
        {
            var brains = new List<IController>();
            foreach (int e in entities) { brains.Add(new BotIndividual(e, diff, 7919 * (e + 1))); views.Add(new WorldView(s, faction)); }
            return brains;
        }
        static void Play(Simulation s, List<IController> brains, List<WorldView> views, double sec, Func<bool> until = null)
        {
            int ticks = (int)(sec * s.Rules.TickHz);
            for (int k = 0; k < ticks && !s.Ended && (until == null || !until()); k++) { for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s); s.Step(); }
        }

        // 攻城：两名进攻方代打对着没人还手的堡垒——一名走过去把外墙拆光（赢），一名一直守在船附近
        [Fact]
        public void AttackingBotsTearDownTheWallsWhileOneGuardsTheShip()
        {
            var s = new Simulation(Rules(2, "Pve.FortHealth=4000"));   // 墙薄：几分钟里拆得完
            int d0 = s.JoinPlayer(Def, Rifle), d1 = s.JoinPlayer(Def, Rifle), a0 = s.JoinPlayer(Att, Rifle), a1 = s.JoinPlayer(Att, Rifle);
            Assert.True(s.Sheltered(d0) && s.Sheltered(d1));   // 守方两个真人位留在指挥室里不动（打不着）
            var views = new List<WorldView>(); var brains = Bots(s, Att, Base(), views, a0, a1);
            float guardFar = 0f; Vec2 ship = s.Terrain.ShipLanding;
            Play(s, brains, views, 600, () => { guardFar = Math.Max(guardFar, (s.E[a1].M.Pos - ship).Len); return false; });
            Assert.True(s.Ended, "the attacking bots did not finish the match in ten minutes; outer walls standing: " + s.OuterWallsStanding);
            Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(Att, s.Winner);
            Assert.True(guardFar <= Base().ZoneGuardLeash + 15f, "the ship guard wandered " + guardFar + " m from the ship");
        }

        // 守城：进攻方不动（没人打外墙）——守方第二名代打出去把船打掉（赢），第一名留在堡垒附近
        [Fact]
        public void ADefendingBotGoesOutToKillTheShipWhenTheWallsAreQuiet()
        {
            var s = new Simulation(Rules(2));
            int d0 = s.JoinPlayer(Def, Rifle), d1 = s.JoinPlayer(Def, Rifle), a0 = s.JoinPlayer(Att, Rifle), a1 = s.JoinPlayer(Att, Rifle);
            s.Step();
            s.E[s.PveShipEntity].Shield = 600f;   // 船薄：几分钟里打得掉
            var views = new List<WorldView>(); var brains = Bots(s, Def, Base(), views, d0, d1);
            float homeFar = 0f; Vec2 fort = s.Terrain.FortCentre; float half = s.Terrain.FortHalf;
            Play(s, brains, views, 600, () => { if (s.MatchTick > 20 * s.Rules.TickHz) homeFar = Math.Max(homeFar, (s.E[d0].M.Pos - fort).Len); return false; });
            Assert.True(s.Ended, "the defending bots did not kill the ship in ten minutes; it has " + s.E[s.PveShipEntity].Shield + " left");
            Assert.Equal(PvePhase.Won, s.Phase); Assert.Equal(Def, s.Winner);
            Assert.True(homeFar <= half + 60f, "the bot that stays home went " + homeFar + " m from the fortress");
        }

        // 专打目标（偷家）：旁边 20 米站着一个对方的人，照样只打外墙、不理他；普通的打法会去打他
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void AnObjectiveOnlyBotIgnoresPlayersWhoAreNotCloseAndKeepsHittingTheWall(bool objectiveOnly)
        {
            var s = new Simulation(Rules(1));
            int d = s.JoinPlayer(Def, Rifle), a = s.JoinPlayer(Att, Rifle); s.Step();
            var t = s.Terrain; var view = new WorldView(s, Att);
            bool entrance; Vec2 stand; int wall;
            Put(s, a, t.FortCentre.X + t.FortHalf + 14f, t.FortCentre.Z);
            Assert.True(view.NativeObjective(s.E[a].M.Pos, out entrance, out stand, out wall));
            Put(s, d, s.E[a].M.Pos.X + 6f, s.E[a].M.Pos.Z + 19f); s.E[d].M.SafeLeft = 0; s.E[a].M.SafeLeft = 0;
            float wallBefore = 0f; for (int b = 0; b < t.FortBuildings; b++) wallBefore += s.E[s.FortBuildingEntity(b)].Shield;
            float manBefore = s.E[d].Shield;
            var diff = Base(); diff.ZoneObjectiveOnly = objectiveOnly;
            var views = new List<WorldView>(); var brains = Bots(s, Att, diff, views, a);
            Play(s, brains, views, 6);
            float wallAfter = 0f; for (int b = 0; b < t.FortBuildings; b++) wallAfter += s.E[s.FortBuildingEntity(b)].Shield;
            if (objectiveOnly) { Assert.Equal(manBefore, s.E[d].Shield); Assert.True(wallAfter < wallBefore, "the objective-only bot did not hit the wall"); }
            else Assert.True(s.E[d].Shield < manBefore, "an ordinary bot did not shoot the player beside it");
        }
    }
}
