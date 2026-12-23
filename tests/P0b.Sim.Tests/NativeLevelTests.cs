// 土著堡垒挂哪一关（STN-R149；NativeLevels）；建筑上挂着玩家搭的关卡时，内容随握手发给客户端（Proto.SLevel）；从进攻到拿下产区连起来走一遍。
using System;
using System.Collections.Generic;
using System.Linq;
using P0b.Sim.Tests;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class NativeLevelTests
    {
        static readonly string[] None = new string[0];
        static string[] Row(ZoneId z, bool side, int n, params string[] formal) { return Enumerable.Range(0, n).Select(k => NativeLevels.Pick(z, side, k, formal)).ToArray(); }

        [Fact]
        public void FormalLevelsComeFirstThenThePlaceholdersAndNothingRepeatsBeforeAllAreUsed()
        {
            Assert.Equal(new[] { "lift-test", "puzzle-test", "showcase", "side-test" }, NativeLevels.BuiltIn(true).OrderBy(x => x)); Assert.Equal(new[] { "box-test", "rooms-test" }, NativeLevels.BuiltIn(false).OrderBy(x => x));
            var orders = new HashSet<string>(); var firsts = new HashSet<string>();
            foreach (var z in ColonyWorld.NativeZones())
            {
                Assert.Equal(4, Row(z, true, 4).Distinct().Count()); Assert.Equal(Row(z, true, 4)[1], NativeLevels.Pick(z, true, 5, null));   // 都用过一遍才重复
                var mixed = Row(z, true, 7, "f1", "f2", "f3"); Assert.Equal(new[] { "f1", "f2", "f3" }, mixed.Take(3).OrderBy(x => x)); Assert.Equal(NativeLevels.BuiltIn(true).OrderBy(x => x), mixed.Skip(3).OrderBy(x => x));
                Assert.Equal(mixed, Row(z, true, 7, "f3", "f1", "f2"));   // 列出来的先后不影响；同一号每次一样
                orders.Add(string.Join(" ", Row(z, true, 4))); firsts.Add(mixed[0]);
            }
            Assert.True(orders.Count > 3); Assert.True(firsts.Count > 1);   // 不同的产区不一样
        }

        [Fact]
        public void EveryNativeFortressHangsDifferentLevelsOfTheRightKind()
        {
            foreach (var z in ColonyWorld.NativeZones())
            {
                var bp = ColonyWorld.Fort(z); var fort = Bake.Run(bp, new Vec3(0f, 0f, 0f)); Bake.CheckInnerLevels(fort, SolidLevels.Blueprint);
                var walls = fort.Units.Where(u => u.Class == PartClass.Wall).Select(u => u.InnerLevel).ToArray(); var rooms = fort.Units.Where(u => u.Class != PartClass.Wall && !u.IsCommand).Select(u => u.InnerLevel).ToArray();
                Assert.Equal(Math.Min(4, walls.Length), walls.Distinct().Count()); Assert.Equal(Math.Min(2, rooms.Length), rooms.Distinct().Count()); Assert.All(fort.Units.Where(u => u.IsCommand), u => Assert.Null(u.InnerLevel));
                // 服务器照池子挑：每一栋有正式的就是正式的；玩家接在后面建的不挂
                var picked = NativeLevels.For(z, fort, bp.Parts.Length, new[] { "s" }, new[] { "b" });
                for (int b = 0; b < picked.Length; b++) Assert.Equal(fort.Units[b].InnerLevel == null, picked[b] == null);
                Assert.Single(picked, "s"); Assert.Single(picked, "b"); Assert.All(NativeLevels.For(z, fort, 0, None, None), Assert.Null);
            }
        }

        [Fact]
        public void OnlyLevelsWhoseGuardsAreNativesMayBeUsed()
        {
            var bp = Levels.SideTest(); Assert.Null(NativeLevels.Problem(bp));
            for (int k = 0; k < GuardKinds.Names.Length; k++)
            {
                bp.Guards = new[] { new LevelGuard { Kind = GuardKind.Native }, new LevelGuard { Kind = (GuardKind)k } };
                Assert.Equal(k == (int)GuardKind.Melee || k == (int)GuardKind.Ranged, NativeLevels.Problem(bp) != null);
            }
        }

        /// <summary>记下服务器发来的每条消息的第一个字节，再交给客户端。</summary>
        sealed class Tap : IOutbox { public readonly ClientCore Core = new ClientCore(); public readonly List<byte> Kinds = new List<byte>(); public double Now; public void Send(byte[] data, int len) { Kinds.Add(data[0]); Core.OnMessage(data, len, Now); } }

        /// <summary>一条 16 米的平路，从左走到右就通关。</summary>
        static LevelBlueprint Path(string name)
        {
            var ed = new LevelEditor { Name = name }; Func<string, int> piece = n => Array.FindIndex(LevelEditor.Catalogue, c => c.Name == n);
            foreach (float x in new[] { 4f, 12f }) ed.Place(piece("floor 8x2"), x, 3f);
            ed.Place(piece("START"), 3f, 4.9f); ed.Place(piece("GOAL"), 13f, 4.9f); Assert.Empty(ed.Problems());
            return ed.ToBlueprint();
        }

        [Fact]
        public void TheLevelItselfTravelsAheadOfTheWelcomeSoAClientThatNeverSawItCanPlay()
        {
            Func<string, Tap> join = rules =>
            {
                var host = new ArenaHost(MatchRuleSet.Create(MatchRuleSet.InnerLevelPrefix + rules, new MatchParams { Seed = 1, DynamicJoin = true }), 0); var tap = new Tap(); var buf = new byte[4096];
                int id = host.Connect(tap); host.SetSessionKey(id, "guest:aaaaaaaa"); host.Receive(id, buf, tap.Core.WriteHello(buf, 0, Proto.TierNone, "p"), 0); Assert.True(tap.Core.Welcomed); return tap;
            };
            var sent = join(SolidLevels.Register(Path("travels"))); Assert.Equal(Proto.SLevel, sent.Kinds[0]); Assert.Equal(Proto.SWelcome, sent.Kinds[1]);
            Assert.DoesNotContain(Proto.SLevel, join("side-test").Kinds);   // 内置的两边都有，不发
            // 客户端收到没见过的：登记下来；分两片也拼得起来
            var fresh = Path("never seen " + Guid.NewGuid().ToString("N")); string name = "level:" + fresh.Hash().ToString("x16"); Assert.Null(SolidLevels.Registered(name));
            var bytes = System.Text.Encoding.UTF8.GetBytes(fresh.ToText()); int cut = bytes.Length / 2; var core = new ClientCore();
            Action<int, int, int> piece = (flags, from, n) => { var m = new byte[4 + n]; m[0] = Proto.SLevel; m[1] = (byte)flags; m[2] = (byte)n; m[3] = (byte)(n >> 8); Buffer.BlockCopy(bytes, from, m, 4, n); core.OnMessage(m, m.Length, 0); };
            Assert.Throws<ProtocolException>(() => piece(2, cut, bytes.Length - cut));   // 没有第一片
            piece(1, 0, cut); Assert.Null(SolidLevels.Registered(name)); piece(2, cut, bytes.Length - cut); Assert.Equal(fresh.ToText(), SolidLevels.Blueprint(name).ToText());
        }

        // 进攻有土著堡垒的无主产区：站到入口 → 进里面 → 真的走到终点 → 出来那一栋停摆 → 别的打毁 → 拿下；存下来的挂着真的那一关
        [Fact]
        public void FromTheEntranceThroughAClearedLevelToTheZoneBeingTaken()
        {
            const string me = FortBuildNetTests.Me; var slot = ColonyWorld.FirstNative(); var room = FortBuildNetTests.Open(400, 400, slot); PveSettlement settled = null; room.Host.PveSettled = x => settled = x;
            var a = room.Connect(me, out int ida); room.Connect(FortBuildNetTests.Other, out int _); room.Run(0.3);   // 两个人的局，人齐了才开打
            var sim = room.Host.Sim; int e = a.Core.Entity;
            var formal = Path("formal"); string id = formal.Hash().ToString("x16");
            var hung = NativeLevels.For(slot, sim.Terrain.Fort, sim.Rules.Pve.Fort.NativeParts, new[] { id }, None); int wall = Array.IndexOf(hung, id); Assert.True(wall >= 0); Assert.Equal(PartClass.Wall, sim.Terrain.Fort.Units[wall].Class);
            sim.E[e].M.Pos = sim.FortEntrance[wall]; for (int k = 0; k < 60 && !sim.IsAway(e); k++) { sim.E[e].M.Pos = sim.FortEntrance[wall]; sim.E[e].Shield = sim.Rules.Units[sim.E[e].Unit].MaxShield; room.Run(0.1); }
            Assert.True(sim.IsAway(e)); Assert.Equal(wall, room.Host.ParkedBuilding(me)); room.Host.InnerStarted(me); room.Host.Disconnect(ida);
            // 里面那一局
            var inner = new InnerTests.LocalPlayer(formal); for (int t = 0; t < 300 && inner.Sim.InnerClearedTick < 0; t++) inner.Run(1, 1f, 0); Assert.True(inner.Sim.InnerClearedTick >= 0);
            // 出来
            var back = room.Connect(me, out int _); room.Run(0.2); Assert.Equal(e, back.Core.Entity); room.Host.InnerDone(me, true, room.Now); Assert.False(sim.IsAway(e));
            Assert.NotEqual(BuildingDown.None, sim.FortDown[wall] & BuildingDown.Infiltrated); Assert.True(sim.NativeBuildingTaken(wall)); Assert.False(sim.FortBuildingWorking(wall)); Assert.False(sim.EntranceOpen(wall)); Assert.Null(settled);
            for (int b = 0; b < sim.Terrain.FortBuildings; b++) if (b != wall) sim.Damage(-1, -1, 0, sim.FortBuildingEntity(b), sim.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            room.Run(0.2); Assert.NotNull(settled); Assert.True(settled.DefendersWon);
            var kept = Blueprint.Parse(settled.BuiltLayout); var real = Bake.Run(NativeLevels.Rehung(kept, hung), new Vec3(0f, 0f, 0f));
            for (int b = 0; b < hung.Length; b++) Assert.Equal(hung[b], real.Units[b].InnerLevel);
            Assert.Equal(kept.Parts.Length, real.Parts.Length); Assert.DoesNotContain(kept.Inner, x => x.Level == id);   // 原来那份不动
        }
    }
}
