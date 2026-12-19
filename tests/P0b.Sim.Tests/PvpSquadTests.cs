// 战术小队迁到产区 PvP 那一套上（TPL-R131；设计文档 V0.27.6 第一百五十四节）：第三张模版表 pvp-squad。
// 80 米对称地貌，两边各一艘船，没有机器人、没有堡垒，中场一面旗。
//   赢：打掉对方的船；累计占旗满 10 分钟；20 分钟进决战（不能复活、安全区失效）先被全灭的输，5 分钟到时、同一步双方全灭都是平局。
//   出生、复活：自己船边的复活点（照双船）。肉鸽：进场每人 15 个升级道具自己选。套装效果：跟着穿的那一身走。
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class PvpSquadTests
    {
        const string Name = "pvp-squad";
        const int Rifle = MatchRuleSet.UnitRifle;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public List<MatchEvent> Of(MatchEventType t) { return All.Where(e => e.Type == t).ToList(); }
        }

        static MatchRuleSet Rules(int perSide, params string[] more)
        {
            return MatchRuleSet.Create(Name, new MatchParams { Seed = 5, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" }.Concat(more).ToArray() });
        }
        static Simulation Match(out int[] p, out Log log, params string[] more)
        {
            var s = new Simulation(Rules(1, more)); log = new Log(); s.Events = log;
            p = new[] { s.JoinPlayer(0, Rifle), s.JoinPlayer(1, Rifle) };
            Assert.True(p[0] >= 0 && p[1] >= 0);
            s.Step();
            Assert.True(s.MatchRunning);
            return s;
        }
        static void Run(Simulation s, float sec) { for (int k = 0; k < (int)(sec * s.Rules.TickHz); k++) s.Step(); }
        static void Kill(Simulation s, int e) { s.E[e].M.SafeLeft = 0; s.Damage(-1, -1, 0, e, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }
        static void Put(Simulation s, int e, Vec2 at) { s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0, 0); s.E[e].M.Y = s.Terrain.FieldHeight(at.X, at.Z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f; }
        /// <summary>把人钉在 at 上站 sec 秒（每一步放回去、护盾补满：只看占旗，不看别的）。</summary>
        static void Hold(Simulation s, float sec, params (int e, Vec2 at)[] who)
        {
            for (int k = 0; k < (int)(sec * s.Rules.TickHz) && !s.Ended; k++) { foreach (var w in who) { Put(s, w.e, w.at); s.E[w.e].Shield = s.MaxShieldOf(w.e); } s.Step(); }
        }

        // 模版：产区 PvP 那一套（不是老的小队那一套）；两边对等、各有船、没有运兵舱和机器人；没有堡垒；有旗；进场 15 个升级道具；决战分不出先后算平局；五种地貌（没有群岛）
        [Fact]
        public void TwoEqualSidesEachWithAShipNoRobotsAFlagAndFifteenUpgradeItems()
        {
            var r = Rules(1);
            Assert.Contains(Name, MatchRuleSet.Names);
            Assert.True(r.Pve.Enabled && r.Pve.Pvp && r.Pve.Active);
            Assert.True(r.MirroredGround); Assert.Equal(80f, r.ArenaSize);
            Assert.True(r.Pve.Ship && r.Pve.ShipEachSide); Assert.True(Forts.IsNone(r.Pve.Fort.Layout));
            for (int f = 0; f < 2; f++) { Assert.Equal(4, r.Factions[f].Players); Assert.False(r.Factions[f].HasPods); Assert.Equal(SidePlace.OwnShip, r.Factions[f].Place); }
            Assert.True(r.Pve.PvpFlag); Assert.Equal(15, r.Pve.PvpUpgradeItems); Assert.Equal(600f, r.Squad.FlagHoldSec); Assert.Equal(6f, r.Squad.FlagRadius);
            Assert.Equal(1200f, r.Pve.MatchSec); Assert.Equal(300f, r.Pve.PvpShowdownSec); Assert.True(r.Pve.PvpTimeoutDraw); Assert.Equal(30f, r.SafeInvulnSec);
            Assert.True(r.Growth.Enabled);
            Assert.Equal(30000f, r.Units[MatchRuleSet.UnitShip].MaxShield);   // 小队的船（比双船的 8000 结实，SQD-03、DSH-08）
            Assert.DoesNotContain("archipelago", r.Squad.Landforms);
            Assert.All(r.Pve.Lands, land => Assert.Equal(ZoneEvent.None, land.Event));
            // 双船没有旗、不发道具；产区 PvP 也是
            foreach (string other in new[] { "pvp-dualship", "pvp-zone" }) { var o = MatchRuleSet.Create(other); Assert.False(o.Pve.PvpFlag); Assert.Equal(0, o.Pve.PvpUpgradeItems); }
            var s = new Simulation(r);
            for (int e = 0; e < s.Count; e++) Assert.NotEqual(EntityKind.Robot, s.E[e].Kind);   // 一台机器人都没有
            Assert.False(s.Terrain.HasFort);
            for (int f = 0; f < 2; f++) { Assert.True(s.E[s.PveShipOf(f)].Alive); Assert.Equal(f, s.E[s.PveShipOf(f)].Faction); Assert.Equal(3, s.SquadSpawns[f].Length); }
            Assert.Equal(40f, s.FlagPos.X, 3);   // 旗在中线上
        }

        // 五种地貌都摆得下
        [Theory]
        [InlineData("flat")]
        [InlineData("plain")]
        [InlineData("desert")]
        [InlineData("canyon")]
        [InlineData("ruins")]
        public void EveryLandformHoldsTheShipsTheSpawnPointsAndTheFlag(string landform)
        {
            var r = MatchRuleSet.Create(Name, new MatchParams { Seed = 5, Party = 1, DynamicJoin = true, Tuning = new[] { "Squad.Landforms=" + landform } });
            var s = new Simulation(r);
            Assert.Equal(landform, r.Landform.ToString().ToLowerInvariant());
            s.JoinPlayer(0, Rifle); s.JoinPlayer(1, Rifle); s.Step();
            Assert.True(s.MatchRunning);
            Run(s, 3f);
            Assert.False(s.Ended);
        }

        // 出生、复活在自己船边；没有运兵舱（投舱的指令什么都不做）
        [Fact]
        public void BothSidesSpawnBesideTheirOwnShipAndNobodyHasPods()
        {
            var s = Match(out int[] p, out Log log);
            for (int f = 0; f < 2; f++)
            {
                Assert.InRange(s.SquadSpawns[f].Min(q => (q - s.E[p[f]].M.Pos).Len), 0f, 2f);
                Assert.True(s.E[p[f]].M.SafeLeft > 0);
                s.SubmitDeployPod(f, s.E[p[f]].M.Pos, s.E[p[f]].M.Pos);
            }
            Run(s, 6f);
            Assert.Empty(log.Of(MatchEventType.PodCalled)); Assert.Empty(log.Of(MatchEventType.PodLanded));
            Kill(s, p[1]); s.Step();
            Run(s, s.Rules.RespawnSec + 1f);
            Assert.True(s.E[p[1]].Alive);
            Assert.InRange(s.SquadSpawns[1].Min(q => (q - s.E[p[1]].M.Pos).Len), 0f, 2f);
        }

        // 肉鸽（SQD-02、TPL-R78、R131）：进场每人 15 个升级道具，不分种类，升哪一项自己选；满级的那一项不再吃道具；用完为止
        [Fact]
        public void EveryoneStartsWithFifteenUpgradeItemsToSpendOnAnyDimension()
        {
            var s = Match(out int[] p, out Log log);
            int a = p[0], q = s.SlotOf[a];
            Assert.Equal(15, s.UpgradeItems[q]); Assert.Equal(15, s.UpgradeItems[s.SlotOf[p[1]]]);
            for (int k = 0; k < 8; k++) { s.SubmitUseElement(a, Rog.Speed, false); s.Step(); }
            Assert.Equal(6, s.RogMain[q][Rog.Speed]); Assert.Equal(9, s.UpgradeItems[q]);
            for (int k = 0; k < 4; k++) { s.SubmitUseElement(a, Rog.Track, true); s.Step(); }
            Assert.Equal(4, s.RogSec[q][Rog.Track]); Assert.Equal(5, s.UpgradeItems[q]);
            for (int k = 0; k < 9; k++) { s.SubmitUseElement(a, Rog.Range, false); s.Step(); }
            Assert.Equal(5, s.RogMain[q][Rog.Range]); Assert.Equal(0, s.UpgradeItems[q]);
            Assert.Equal(15, s.UpgradeItems[s.SlotOf[p[1]]]);
        }

        // 套装效果（TPL-R131“需要把肉鸽和套装效果都加上”）：穿上一身就有——副武器、属性、四件套加两件套的效果
        [Fact]
        public void SetEffectsWorkFromTheGearAPlayerWears()
        {
            var s = Match(out int[] p, out Log log);
            int q = s.SlotOf[p[0]];
            var outfit = s.Rules.Equip.BotOutfit(Rifle, (int)SecondaryKind.Mine, 0, 0, 0);
            s.Wear(p[0], Loadout.Parse(outfit.ToString()));
            Assert.Equal((int)SecondaryKind.Mine, s.SecKind[q]);
            Assert.NotEqual(Trait.None, s.SecTraits[q]);
            Assert.Equal(Trait.None, s.SecTraits[s.SlotOf[p[1]]]);   // 没穿的人没有
        }

        // 旗（SQD-04）：圈里只有一方的活人才算在占；两边都在圈里不算；累计（走开再回来接着算）；先占满的一方直接赢
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void TheSideThatHoldsTheFlagLongEnoughInTotalWins(int holder)
        {
            var s = Match(out int[] p, out Log log, "Squad.FlagHoldSec=6");
            int hz = s.Rules.TickHz; Vec2 flag = s.FlagPos, away = s.SquadSpawns[holder][0];
            foreach (int e in p) s.E[e].M.SafeLeft = 0;
            Hold(s, 2f, (p[holder], flag));
            Assert.Equal(holder, s.FlagHolder); Assert.InRange(s.FlagHeldTicks[holder], 2 * hz - 2, 2 * hz); Assert.Equal(0, s.FlagHeldTicks[1 - holder]);
            // 对方也站进圈里：谁都不算在占，不累计
            int had = s.FlagHeldTicks[holder];
            Hold(s, 2f, (p[holder], flag), (p[1 - holder], flag + new Vec2(1f, 0f)));
            Assert.Equal(-1, s.FlagHolder); Assert.Equal(had, s.FlagHeldTicks[holder]);
            // 走开：不累计，已经占的不清掉
            Hold(s, 1f, (p[holder], away), (p[1 - holder], s.SquadSpawns[1 - holder][0]));
            Assert.Equal(-1, s.FlagHolder); Assert.Equal(had, s.FlagHeldTicks[holder]); Assert.False(s.Ended);
            // 回来接着占满
            Hold(s, 5f, (p[holder], flag), (p[1 - holder], s.SquadSpawns[1 - holder][0]));
            Assert.True(s.Ended); Assert.Equal(holder, s.Winner); Assert.Equal(WinReason.FlagHeld, s.WonBy);
            Assert.InRange(s.FlagHeldTicks[holder], 6 * hz, 6 * hz + 1);
        }

        // 任一方的船被打掉，对方赢
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        public void WhenEitherShipIsDestroyedTheOtherSideWins(int loser)
        {
            var s = Match(out int[] p, out Log log);
            Run(s, 1f);
            Kill(s, s.PveShipOf(loser)); s.Step();
            Assert.True(s.Ended); Assert.True(s.MatchOver); Assert.Equal(1 - loser, s.Winner); Assert.Equal(WinReason.ShipDestroyed, s.WonBy);
        }

        // 决战（照双船）：20 分钟开始，安全区失效、不能复活；先被全灭的输；同一步双方全灭、5 分钟到时都是平局
        [Fact]
        public void TheShowdownFollowsTheDualShipRules()
        {
            var s = Match(out int[] p, out Log log, "Pve.MatchSec=4", "Pve.PvpShowdownSec=60");
            Assert.NotEmpty(s.Terrain.SafeRings);
            Run(s, 5f);
            Assert.True(s.Showdown); Assert.Empty(s.Terrain.SafeRings); Assert.False(s.Ended);
            Kill(s, p[1]); s.Step();
            Assert.True(s.Ended); Assert.Equal(0, s.Winner); Assert.Equal(WinReason.LastStanding, s.WonBy);
            Run(s, s.Rules.RespawnSec + 1f); Assert.False(s.E[p[1]].Alive);

            var both = Match(out p, out log, "Pve.MatchSec=3", "Pve.PvpShowdownSec=60");
            Run(both, 4f);
            Kill(both, p[0]); Kill(both, p[1]); both.Step();
            Assert.True(both.Ended); Assert.Equal(PvePhase.Draw, both.Phase); Assert.Equal(-1, both.Winner);

            var late = Match(out p, out log, "Pve.MatchSec=3", "Pve.PvpShowdownSec=5");
            Run(late, 7f); Assert.False(late.Ended);
            Run(late, 2f);
            Assert.True(late.Ended); Assert.Equal(PvePhase.Draw, late.Phase); Assert.Equal(-1, late.Winner);
        }

        // 代打在这张表上跑得起来（打法第四小步再看）：2 对 2 打 3 分钟不出错，两边都有人倒下或者有人在占旗
        [Fact]
        public void BotsPlayTheNewTable()
        {
            var r = MatchRuleSet.Create(Name, new MatchParams { Seed = 9, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" } });
            var s = new Simulation(r); var log = new Log(); s.Events = log;
            var profile = OpponentProfiles.Find("skilled"); var from = new BotDifficulty { UseGrowth = true, Pathfind = true };
            var brains = new List<IController>(); var views = new List<WorldView>(); var pick = new Rng(9 * 31 + 5);
            for (int k = 0; k < 2; k++)
                for (int f = 0; f < 2; f++)
                {
                    int unit = MatchRuleSet.PlayerUnits[k % MatchRuleSet.PlayerUnits.Length], e = s.JoinPlayer(f, unit);
                    OpponentProfiles.Dress(s, e, profile, unit, pick);
                    brains.Add(new BotIndividual(e, profile.Style(from), 7919 * (e + 1) + 9)); views.Add(new WorldView(s, f));
                }
            for (int t = 0; t < 180 * r.TickHz && !s.Ended; t++) { for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s); s.Step(); }
            int downs = log.Of(MatchEventType.Kill).Count(e => s.E[e.B].Kind == EntityKind.Player);
            Assert.True(downs > 0 || s.FlagHeldTicks[0] + s.FlagHeldTicks[1] > 0, "three minutes of 2v2 and nobody fell and nobody stood at the flag");
        }
    }
}
