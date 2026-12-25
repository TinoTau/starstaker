// 战术小队迁移第二步（设计文档 V0.27.6 第一百五十五节）：入口和协议。服务器房间的 mode=squad 指到新的那张表 pvp-squad；
// 和双船是同一套入口——真人坐 0 方、两边按对手档案补齐；小队没有运兵舱，谁也不出机器人。占旗的累计秒数和此刻谁在占随复活点那一段发给客户端（协议 v129）。
using System;
using System.Linq;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class PvpSquadEntryTests
    {
        static MatchRuleSet Rules(int perSide, params string[] more)
        {
            return MatchRuleSet.Create("pvp-squad", new MatchParams { Seed = 5, Party = perSide, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" }.Concat(more).ToArray() });
        }
        static int[] Seated(Simulation s, int f) { return s.SlotEntity.Where(e => s.E[e].Deployed && s.E[e].Faction == f).ToArray(); }
        static int Robots(Simulation s) { int n = 0; for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Robot) n++; return n; }

        // 入口这张表：squad 指的是新的那一张，和 pvp、dualship 一样是“坐船来打的 PvP”
        [Fact]
        public void TheRoomWordSquadOpensTheNewTable()
        {
            var e = MatchEntries.Find("squad");
            Assert.NotNull(e); Assert.True(e.Room);
            Assert.Equal("pvp-squad", e.RuleSetFor(null, null, ZoneId.None));
            Assert.True(e.ShipPvp); Assert.False(e.ZoneSwappable); Assert.False(e.ZonePve);
            Assert.Equal(166, Proto.Version);   // v166 交易的出价总是列全部素材（r657）；v165 聊天里的物品（STN-R171）；v164 聊天 SChat（STN-R170）；v163 组队的召集：mode=summoned、SNotice 15 到 21（STN-R160）；v162 蓝图台拿走了（STN-R156）；v161 球面上的机关有自己的水平朝向（STN-R153）；v160 拼装台收星球、壳房间，球面上方块的水平转（STN-R151）；v159 SLevel，土著堡垒各栋的占位关不再一样（STN-R149）；v158 安保测试房间的操作台挪到试验台的位置（STN-R146）；v157 关卡在安保测试房间拼（STN-R145）；v156 拼装台箱庭关卡（STN-R142）；v155 横版关卡：选中的那一件也发给旁观的人（STN-R135）； v154 拼装台横版关卡（STN-R135）；v153 产区里现场拼建筑 SLoose（STN-R126.2）； v152 屋里的家具挡人（STN-R129）； v151 蓝图文本的 furn 行多一个外观编号（STN-R128）； v150 拼装台拼建筑（STN-R126）； v149 对局里电力系统重启的事件 PowerRestart（STN-R118.2）； v148 停车场“出击”（STN-R99.4）； v147 四种阵型（STN-R97.2）； v146 机器人核心零件（STN-R97.1、R99.3）； v145 车翻了以后：爬起来的按键、快照里的倒向（STN-R96.3、R102.3）； v144 车会翻：运动状态多了倒向、翻倒计时（STN-R96）； v143 车头会转：运动状态多了车速（STN-R96.1）； v142 游历里随时随地拼载具（STN-R93）； v141 蓝图试验场的拼装台 CAssembly、SAssembly（STN-R61、R86）； v140 产区的供电计划带进对局（STN-R67 第 3 步）； v139 几间指挥室、选复活在哪一间（STN-R80）； v138 面对面交易 CTrade、STrade（STN-R72.4）； v137 在建的进度 SBuildPace（STN-R72.2）； v136 游历里也会收到 SFortLayout（STN-R71）；v135 好友的提示（SNotice）；v134 在场玩家的昵称（SNames）；v133：对局状态段多了怎么分出胜负、决战还剩几个 tick（审查 2026-12-20）
        }

        // 真人坐 0 方，两边各补到 2 人；谁也不出机器人（没有运兵舱，放信标也投不下来）；进场每人 15 个升级道具，客户端看得到、花得掉；
        // 客户端看得到旗：旗在客户端自己造的地形上和服务器同一个位置；站进旗的范围——客户端看到“0 方在占”和累计的秒数；对面一秒没占；占满就赢，服务器结一次
        [Fact]
        public void TheHumanSitsOnSideZeroNobodyFieldsRobotsAndTheClientSeesTheFlagBeingHeld()
        {
            var r = Rules(2, "Squad.FlagHoldSec=6"); var host = new ArenaHost(r, 0);
            host.PvpHumanSide = r.Pve.Defenders; host.PvpFoe = OpponentProfiles.Find("maxed"); host.PvpAlly = OpponentProfiles.Find("novice");
            int settled = 0; bool defendersWon = false; host.PveSettled = x => { settled++; defendersWon = x.DefendersWon; };
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * r.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 1, Proto.TierNone, "p"), now);
            run(0.5);
            var s = host.Sim; int me = pipe.Core.Entity;
            Assert.Equal("pvp-squad", pipe.Core.Rules.Name); Assert.True(pipe.Core.Rules.Pve.PvpFlag);
            Assert.Equal(0, pipe.Core.Faction); Assert.False(s.E[me].Bot);
            Assert.Equal(2, Seated(s, 0).Length); Assert.Equal(2, Seated(s, 1).Length);
            Assert.NotEqual(PvePhase.None, s.Phase);
            // 升级道具：进场 15 个；花一个升主武器的范围
            var g = pipe.Core.Growth;
            Assert.Equal(15, g.UpgradeItems); int before = s.MainLevel(me, 0);   // 带进来的武器自己可能已有几级（Loadout.cs）
            host.Receive(id, buf, pipe.Core.WriteUseElement(buf, 0, false), now);
            run(0.5);
            Assert.Equal(14, pipe.Core.Growth.UpgradeItems); Assert.Equal(before + 1, s.MainLevel(me, 0));
            // 旗：位置一样；还没人占
            Assert.True((pipe.Core.Terrain.FlagSpot - s.FlagPos).Len < 0.01f);
            Assert.Equal(2, pipe.Core.Growth.FlagHeldSec.Length); Assert.Equal(-1, pipe.Core.Growth.FlagHolder);
            Assert.Equal(0, pipe.Core.Growth.FlagHeldSec[0]); Assert.Equal(0, pipe.Core.Growth.FlagHeldSec[1]);
            // 放信标也投不下来机器人
            host.Receive(id, buf, pipe.Core.WriteBeacon(buf, s.E[me].M.Pos), now);
            // 把对面的人钉在自己的出生点上，自己站到旗上 3 秒
            Action<double> hold = sec =>
            {
                for (int k = 0; k < (int)Math.Round(sec * r.TickHz) && !s.Ended; k++)
                {
                    foreach (int e in s.SlotEntity) if (s.E[e].Deployed) { s.E[e].Shield = s.MaxShieldOf(e); s.E[e].M.Pos = e == me ? s.FlagPos : s.SquadSpawns[s.E[e].Faction][0]; }
                    run(1.0 / r.TickHz);
                }
            };
            hold(3.5);
            Assert.Equal(0, Robots(s));
            Assert.False(s.Ended);
            Assert.Equal(0, pipe.Core.Growth.FlagHolder);
            Assert.InRange(pipe.Core.Growth.FlagHeldSec[0], 3, 4); Assert.Equal(0, pipe.Core.Growth.FlagHeldSec[1]);
            // 占满 6 秒：0 方赢，原因是占旗；客户端看到结束，服务器结一次
            hold(4.0);
            run(0.5);
            Assert.True(s.Ended); Assert.Equal(0, s.Winner); Assert.Equal(WinReason.FlagHeld, s.WonBy);
            Assert.Equal(PvePhase.Won, pipe.Core.Pve.Phase);
            Assert.True(pipe.Core.Growth.FlagHeldSec[0] >= 6);
            Assert.Equal(1, settled); Assert.True(defendersWon);
        }

        // 代打的分工和老的小队是同一套（WorldView.RoamFor）：每 3 名里一名去打对方的船，别的去中场占旗；对方的人到了自己船边就回防；
        // 没有“守船的”那种（那是带机器人的两张表的分工）；决战里先去中场
        [Fact]
        public void BotsSplitBetweenTheFlagAndTheEnemyShipAndComeBackToDefend()
        {
            var r = Rules(4); var s = new Simulation(r); var d = new BotDifficulty();
            var mine = new int[4]; var foes = new int[4];
            for (int k = 0; k < 4; k++) { mine[k] = s.JoinPlayer(0, MatchRuleSet.PlayerUnits[0]); foes[k] = s.JoinPlayer(1, MatchRuleSet.PlayerUnits[0]); }
            for (int k = 0; k < 20; k++) s.Step();
            var v = new WorldView(s, 0);
            Vec2 flag = s.FlagPos, theirShip = s.E[s.PveShipOf(1)].M.Pos, ourShip = s.E[s.PveShipOf(0)].M.Pos;
            Assert.True((flag - theirShip).Len > 10f);
            for (int k = 0; k < 4; k++)
            {
                Assert.False(v.GuardsShip(mine[k], d));
                Assert.True((v.RoamFor(mine[k], d) - (k == 2 ? theirShip : flag)).Len < 0.01f, "seat " + k);
            }
            s.E[foes[0]].M.Pos = ourShip + new Vec2(d.SquadDefendRadius - 2f, 0f);   // 对方一个人到了我们船边
            Assert.True((v.RoamFor(mine[0], d) - ourShip).Len < 0.01f);
            Assert.True((v.RoamFor(mine[2], d) - theirShip).Len < 0.01f);            // 去打船的那一名不回来
        }

        // 没有旗的对局（双船、产区 PvP）这一段写的是“0 方”，客户端读出来没有旗、谁也没占，后面的内容不串位
        [Theory]
        [InlineData("pvp-dualship")]
        [InlineData("pvp-zone")]
        public void MatchesWithoutAFlagSendNoFlagAndTheRestStillReads(string name)
        {
            var r = MatchRuleSet.Create(name, new MatchParams { Seed = 5, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Squad.Landforms=flat" } });
            var host = new ArenaHost(r, 0); host.PvpHumanSide = 0; host.PvpFoe = OpponentProfiles.Find("novice");
            var buf = new byte[Proto.MaxMessage]; double now = 0;
            var pipe = new InnerTests.NetPipe { Now = now };
            int id = host.Connect(pipe); host.SetSessionKey(id, "guest:aaaaaaaa");
            host.Receive(id, buf, pipe.Core.WriteHello(buf, Proto.SideAuto, Proto.TierNone, "p"), now);
            for (int k = 0; k < r.TickHz; k++) { now += 1000.0 / r.TickHz; host.Tick(now); }
            Assert.False(pipe.Core.Rules.Pve.PvpFlag);
            Assert.Equal(-1, pipe.Core.Growth.FlagHolder);
            Assert.True(pipe.Core.Growth.SpawnPoints.Length > 0);
            Assert.True(pipe.Core.Entity >= 0);
            RemoteEntity me; Assert.True(pipe.Core.GetRemote(pipe.Core.Entity, now, out me));
        }
    }
}
