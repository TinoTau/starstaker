// 空间站装备制造中心的试验区（V0.27.6 第一百七十四节；TPL-R147 至 R150、R160、R161）：
// 靠窗一边三分之一的长条；一头 3 台 PvP 临时机器人（剑、步枪、激光枪），另一头 3 只首领（比机器人大）；踩进去送到正中；
// 对手不主动打人，被打到的那一个才追打；人离开就归位、回满；护盾归零归位，10 秒里打不动，然后满血再激活；同时进去的人互相伤不到；伤害只在试验区里算数。
using System;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class StationTrialTests
    {
        static WeaponDef Hit(float damage) { return new WeaponDef { Name = "t", Class = DamageClass.Fixed, Damage = damage, Range = 5, CooldownSec = 1 }; }

        static Simulation Open(int players, out int[] e)
        {
            var s = new Simulation(MatchRuleSet.Create(StationLayout.Name));
            e = new int[players];
            for (int k = 0; k < players; k++) e[k] = s.JoinPlayer(0, 0);
            s.Step(); s.Step();
            foreach (int p in e) s.E[p].M.SafeLeft = 0;   // 进站时的无敌先拿掉：这些测试要看谁伤得到谁
            return s;
        }

        static void Put(Simulation s, int e, Vec2 at) { s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0f, 0f); }
        static void Steps(Simulation s, int n) { for (int k = 0; k < n; k++) s.Step(); }
        static float Dist(Simulation s, int a, Vec2 p) { return (s.E[a].M.Pos - p).Len; }
        static void Strike(Simulation s, int from, int target, float damage) { s.Damage(from, s.E[from].Faction, target, Hit(damage)); }

        [Fact]
        public void TheTrialStripIsTheWindowSideThirdOfTheForgeWithThreeRobotsAndThreeBosses()
        {
            int[] e; var s = Open(0, out e);
            Vec2 a = StationLayout.TrialMin, b = StationLayout.TrialMax, c = StationLayout.TrialCentre;
            int ring, room;
            Assert.True(StationLayout.RoomAt(c, out ring, out room)); Assert.Equal(StationRoomKind.Forge, StationLayout.KindOf(ring, room));
            Assert.Equal(StationLayout.RingMin(1), a.Z);                                           // 贴着朝另一圈、有通道口的那一面
            Assert.InRange(b.Z - a.Z, StationLayout.RingWidth / 3f - 1f, StationLayout.RingWidth / 3f);   // 三分之一宽
            Assert.True(b.X - a.X > StationLayout.RoomLen - 4f);                                   // 沿圆环占满整间房
            Assert.True(StationLayout.InTrial(c)); Assert.False(StationLayout.InTrial(StationLayout.TrialExit));
            Assert.False(s.Terrain.CircleBlocked(Terrain.MainRoom, StationLayout.TrialExit.X, StationLayout.TrialExit.Z, 0.5f));
            foreach (var p in StationProps.All) if (p.Use != StationUse.None) Assert.False(StationLayout.InTrial(p.Centre), p.Name + " stands inside the trial strip");
            Assert.Equal(6, StationLayout.TrialDummies);
            string[] weapons = { "sword", "rifle", "laser" };
            float robotRadius = 0f;
            for (int k = 0; k < StationLayout.TrialDummies; k++)
            {
                int i = s.TrialFirst + k; var post = StationLayout.TrialPost(k); var def = s.Rules.Units[s.E[i].Unit];
                Assert.True(s.IsTrialDummy(i)); Assert.True(s.E[i].Alive && s.E[i].Deployed && s.E[i].Posted);
                Assert.True(StationLayout.InTrial(post)); Assert.True(Dist(s, i, post) < 0.01f);
                Assert.False(s.TrialProvoked(i)); Assert.False(s.TrialDormant(i));
                if (k < StationLayout.TrialRobots)
                {
                    Assert.Equal(EntityKind.Robot, s.E[i].Kind); Assert.Equal(RobotForge.UnitFor(weapons[k]), def.Name);   // 机器人拿的是玩家的主武器
                    Assert.True(post.X < c.X); robotRadius = Math.Max(robotRadius, def.Radius);
                }
                else
                {
                    Assert.Equal(EntityKind.Monster, s.E[i].Kind); Assert.Equal(MatchRuleSet.UnitNativeBoss, s.E[i].Unit);
                    Assert.True(post.X > c.X);                       // 在另一头
                    Assert.True(def.Radius > robotRadius * 1.5f);    // 比机器人大（TPL-R150）
                    Assert.Null(def.Body);                           // 没巨大化的那一种；站里不会变身（TPL-R149）
                }
            }
            Assert.False(s.IsTrialDummy(s.TrialFirst - 1)); Assert.False(s.IsTrialDummy(s.TrialFirst + 6));
            Assert.Equal(-1, new Simulation(MatchRuleSet.Create("pve-zone")).TrialFirst);   // 别的玩法里没有
        }

        [Fact]
        public void SteppingIntoTheStripSendsYouToItsMiddleAndTheOpponentsLeaveYouAlone()
        {
            int[] e; var s = Open(1, out e); int a = e[0];
            var c = StationLayout.TrialCentre;
            Put(s, a, new Vec2(StationLayout.TrialMin.X + 20f, StationLayout.TrialMax.Z - 1f));   // 从房间里踩进试验区的边上
            s.Step();
            Assert.True(Dist(s, a, c) <= 2f, "stepping in puts you at the middle of the strip");
            Assert.Equal(StationLayout.Visitors, s.E[a].Faction);
            // 走到机器人、首领跟前站着：它们不动、不出手（TPL-R160、R161）
            foreach (int k in new[] { 0, 1, 2, 3 })
            {
                int d = s.TrialFirst + k; var post = StationLayout.TrialPost(k);
                Put(s, a, post + new Vec2(k < 3 ? 2f : -3.5f, 0f));
                float shield = s.E[a].Shield;
                Steps(s, 180);
                Assert.Equal(shield, s.E[a].Shield); Assert.Equal(-1, s.E[d].Target); Assert.False(s.TrialProvoked(d));
                Assert.True(Dist(s, d, post) < 0.2f, "an opponent nobody hit stays where it stands");
            }
            // 出去再进来：又被送到正中
            Put(s, a, StationLayout.TrialExit); s.Step();
            Assert.True(Dist(s, a, StationLayout.TrialExit) < 0.5f);
            Put(s, a, new Vec2(StationLayout.TrialMax.X - 20f, StationLayout.TrialMin.Z + 2f)); s.Step();
            Assert.True(Dist(s, a, c) <= 2f);
        }

        [Fact]
        public void OnlyTheOpponentThatWasHitChasesAndItGoesHomeWhenThePlayerLeaves()
        {
            int[] e; var s = Open(2, out e); int a = e[0], b = e[1];
            int sword = s.TrialFirst, rifle = s.TrialFirst + 1, boss = s.TrialFirst + 3;
            Vec2 post = StationLayout.TrialPost(0), c = StationLayout.TrialCentre;
            Put(s, a, c); Put(s, b, c + new Vec2(3f, 0f)); s.Step();
            // 站在试验区外面打：不算数
            Put(s, b, StationLayout.TrialExit); s.Step();
            float full = s.E[sword].Shield;
            Strike(s, b, sword, 50f);
            Assert.Equal(full, s.E[sword].Shield); Assert.False(s.TrialProvoked(sword));
            // 同时在里面的两个人互相伤不到（友军）
            Put(s, b, c + new Vec2(3f, 0f)); s.Step(); Put(s, b, c + new Vec2(3f, 0f));
            float mine = s.E[a].Shield; Strike(s, b, a, 50f); Assert.Equal(mine, s.E[a].Shield);
            // b 打了剑机器人一下：只有它追打 b，别的不动；a 没事
            Strike(s, b, sword, 50f);
            Assert.Equal(full - 50f, s.E[sword].Shield, 3); Assert.True(s.TrialProvoked(sword)); Assert.False(s.TrialProvoked(rifle)); Assert.False(s.TrialProvoked(boss));
            float bShield = s.E[b].Shield;
            for (int k = 0; k < 600 && s.E[b].Shield >= bShield; k++) { Put(s, b, c + new Vec2(3f, 0f)); s.Step(); Assert.True(s.E[sword].Target == b || s.E[sword].Target == -1); }
            Assert.Equal(b, s.E[sword].Target);
            Assert.True(s.E[b].Shield < bShield, "the robot that was hit walks over and hits back");
            Assert.Equal(mine, s.E[a].Shield); Assert.Equal(-1, s.E[rifle].Target); Assert.True(Dist(s, rifle, StationLayout.TrialPost(1)) < 0.2f);
            // b 离开试验区：它换成追还在里面的 a（a 没打过它，但它已经被打过了）；a 也走了：归位、回满
            Put(s, b, StationLayout.TrialExit); Steps(s, 2);
            Assert.Equal(a, s.E[sword].Target);
            Put(s, a, StationLayout.TrialExit + new Vec2(4f, 0f)); Steps(s, 2);
            Assert.Equal(-1, s.E[sword].Target); Assert.False(s.TrialProvoked(sword)); Assert.Equal(full, s.E[sword].Shield);
            Steps(s, 600);
            Assert.True(Dist(s, sword, post) < 2f, "with nobody left in the strip the robot runs back to its spot");
            // 首领也一样：不打不动，打了才追
            Put(s, a, StationLayout.TrialPost(3) + new Vec2(-6f, 0f)); s.Step(); Put(s, a, StationLayout.TrialPost(3) + new Vec2(-6f, 0f));
            Strike(s, a, boss, 100f);
            Assert.True(s.TrialProvoked(boss)); Steps(s, 2); Assert.Equal(a, s.E[boss].Target); Assert.Equal(-1, s.E[s.TrialFirst + 4].Target);
        }

        [Fact]
        public void AnOpponentAtZeroGoesBackToItsSpotAndComesBackAtFullShieldTenSecondsLater()
        {
            int[] e; var s = Open(1, out e); int a = e[0];
            int rifle = s.TrialFirst + 1; var post = StationLayout.TrialPost(1); var near = post + new Vec2(8f, 0f);
            Put(s, a, StationLayout.TrialCentre); s.Step(); Put(s, a, near);
            float full = s.E[rifle].Shield; int deaths = s.E[rifle].Deaths, kills = s.E[a].Kills;
            Strike(s, a, rifle, 20f); Steps(s, 90); Put(s, a, near);
            Strike(s, a, rifle, 99999f);
            // 归位、不算被打掉、谁也不追
            Assert.True(s.E[rifle].Alive); Assert.True(s.TrialDormant(rifle)); Assert.False(s.TrialProvoked(rifle));
            Assert.Equal(deaths, s.E[rifle].Deaths); Assert.Equal(kills, s.E[a].Kills);
            Assert.True(Dist(s, rifle, post) < 0.01f);
            // 10 秒里打不动、不还手
            float shield = s.E[a].Shield; int hz = s.Rules.TickHz;
            for (int k = 0; k < 10 * hz - 2; k++) { Put(s, a, near); s.Step(); if (k % 30 == 0) Strike(s, a, rifle, 500f); }
            Assert.True(s.TrialDormant(rifle)); Assert.False(s.TrialProvoked(rifle)); Assert.True(s.E[rifle].Shield < full); Assert.True(s.E[a].Shield >= shield, "a dormant opponent does not hit back");
            Assert.True(Dist(s, rifle, post) < 0.2f);
            // 到时候：满血、又能打
            Steps(s, 3);
            Assert.False(s.TrialDormant(rifle)); Assert.Equal(full, s.E[rifle].Shield);
            Put(s, a, near); Strike(s, a, rifle, 20f);
            Assert.True(s.TrialProvoked(rifle)); Assert.Equal(full - 20f, s.E[rifle].Shield, 3);
        }

        // 站里别处是安全区、用不了副武器（STN-R16）；试验区里能用（TPL-R147：在里面试毕业装的战术）
        [Fact]
        public void TheSecondaryWeaponWorksInsideTheStripAndNowhereElseInTheStation()
        {
            int[] e; var s = Open(1, out e); int a = e[0]; uint seq = 1;
            s.Wear(a, Loadout.Parse("weapon:rifle:1-0-0;sec:mine"));
            Put(s, a, StationLayout.TrialExit); s.Step();
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), seq++, 0, -1f); s.Step();
            Assert.Equal(0, s.ObjectCount);
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, 0), seq++, 0, -1f); s.Step();
            Put(s, a, StationLayout.TrialCentre); s.Step();
            s.SubmitInput(a, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), seq++, 0, -1f); s.Step();
            Assert.Equal(1, s.ObjectCount);
        }

        [Fact]
        public void APlayerWhoGoesDownInTheStripGetsUpJustOutsideIt()
        {
            int[] e; var s = Open(1, out e); int a = e[0];
            Put(s, a, StationLayout.TrialCentre); s.Step();
            int boss = s.TrialFirst + 3;
            Strike(s, a, boss, 10f);
            s.Damage(boss, s.E[boss].Faction, a, Hit(99999f));
            Assert.False(s.E[a].Alive);
            Steps(s, (int)(s.Rules.RespawnSec * s.Rules.TickHz) + 5);
            Assert.True(s.E[a].Alive);
            Assert.False(StationLayout.InTrial(s.E[a].M.Pos)); Assert.True(Dist(s, a, StationLayout.TrialExit) < 4f);
            Steps(s, 2);
            Assert.False(s.TrialProvoked(boss));   // 打它的人不在里面了：归位
        }
    }
}
