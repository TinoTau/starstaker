// 空中堡垒第五步：落到产区的空中堡垒；代打的队友从空中堡垒下来。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class AirFortZoneTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");   // 平原，种子 1：有山丘
        static readonly Terrain Ground = ZoneFort.Ground(R);
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }
        static void Run(Simulation s, double sec) { for (int k = 0; k < (int)Math.Round(sec * s.Rules.TickHz); k++) s.Step(); }

        static VehicleEditor Fort(out int energy, out int slab, out int command, out int lifter)
        {
            var e = new VehicleEditor(true) { Name = "air fort zone" };
            energy = e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 6f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));
            command = e.Attach(Piece("command room"), slab, n, hit, 0f, 0f, 0f);
            Assert.Equal(slab, e.Ray(V(6f, 0.5f, 20f), V(0f, 0f, -1f), out hit, out n));
            lifter = e.Attach(Piece("float component (lifts what it is glued to)"), slab, n, hit, 0f, 0f, 0f);
            return e;
        }

        /// <summary>产区里一处高低不平的地方（板的四个角底下的地面相差至少半米），离出生点 dx、dz 附近找。</summary>
        static Vec2 UnevenSite()
        {
            var s0 = R.Factions[0].Spawn;
            for (float dx = 30f; dx < 140f; dx += 4f)
                for (float dz = -60f; dz <= 60f; dz += 4f)
                {
                    float x = s0.X + dx, z = s0.Z + dz, lo = float.MaxValue, hi = float.MinValue;
                    for (float ax = -4f; ax <= 4f; ax += 1f) for (float az = -4f; az <= 4f; az += 1f) { float h = Ground.FieldHeight(x + 6f + ax, z + az); lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
                    if (hi - lo < 0.5f) continue;
                    var p = ZoneFort.Place(null, Fort(out _, out _, out _, out _).ToBlueprint(), x, z, 0, true, R, Ground);
                    if (p.Valid) return new Vec2(x, z);
                }
            throw new InvalidOperationException("no uneven site found");
        }

        // 落到产区（ARC-R316 每栋按脚下的地面放）：浮空组整组按同一个高度放——摞在板上的指挥室还挨着板、还是同一个浮空组；
        // 对局里它浮在落地位置以上 12 米，光柱地面那一头在那里的地面上，守方站进去照样上得去；浮空组件被打掉以后落回落地时的位置
        [Fact]
        public void AnAirFortressPlacedInAZoneFloatsAsOneGroupAboveWhereItWasPut()
        {
            int energy, slab, command, lifter;
            var at = UnevenSite();
            var placed = ZoneFort.Place(null, Fort(out energy, out slab, out command, out lifter).ToBlueprint(), at.X, at.Z, 0, true, R, Ground);
            Assert.True(placed.Valid, string.Join("; ", placed.Problems.ToArray()));
            var bp = placed.Result;
            Assert.Equal(bp.Parts[slab].Pos.Y + bp.Parts[slab].Half.Y, bp.Parts[command].Pos.Y - bp.Parts[command].Half.Y, 3);   // 指挥室的底还贴着板的顶
            var baked = Bake.Run(bp, V(0f, 0f, 0f));
            Assert.Equal(1, baked.LiftGroups);
            Assert.Equal(0, baked.LiftGroup[slab]); Assert.Equal(0, baked.LiftGroup[command]); Assert.Equal(0, baked.LiftGroup[lifter]); Assert.Equal(-1, baked.LiftGroup[energy]);
            string name = Forts.RegisterZone(bp, R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            var t = s.Terrain; float h = r.Pve.Fort.FloatHeight;
            Run(s, 0.2);
            float restY = bp.Parts[slab].Pos.Y;
            Assert.Equal(restY + h, t.Fort.Solids.Items[slab].Centre.Y, 3);                  // 浮在落地位置以上 12 米
            Assert.Equal(bp.Parts[energy].Pos.Y, t.Fort.Solids.Items[energy].Centre.Y, 3);   // 地面上的能源设施没动
            Assert.True(s.Sheltered(me));                                                    // 出生在浮着的指挥室里
            Assert.True(t.FortColumnOn(0));
            Vec2 down = t.FortColumnBase(0); float baseY = t.FortColumnBaseY(0);
            Assert.Equal(t.FieldHeight(down.X, down.Z), baseY, 2);                           // 光柱地面那一头在那里的地面上（产区的地面不是 0）
            Assert.True(Math.Abs(baseY) > 0.01f || Math.Abs(restY - 0.5f) > 0.01f);
            // 站进去 2 秒到上面
            s.E[me].M.Pos = down; s.E[me].M.Y = baseY; s.E[me].M.PeakY = baseY; s.E[me].M.Vel = new Vec2(0f, 0f); s.E[me].M.VelY = 0f;
            Run(s, 2.2);
            Assert.Equal(t.Fort.Solids.Items[slab].Max.Y, s.E[me].M.Y, 1);
            // 浮空组件被打掉：整组落回落地时的位置，人跟着下来
            s.DamageFloat(0, r.WildFaction, 1e9f);
            Run(s, 3);
            Assert.Equal(0f, t.FortLift[0]);
            Assert.Equal(restY, t.Fort.Solids.Items[slab].Centre.Y, 3);
            Assert.Equal(t.Fort.Solids.Items[slab].Max.Y, s.E[me].M.Y, 1);
        }

        // 代打的队友出生在浮着的指挥室里：自己走出大门、走到光柱上面那一头、下到地面（走到边上会被拦住，ARC-R422）
        [Fact]
        public void ABotPlayerComesDownFromTheAirFortressByTheLightColumn()
        {
            int energy, slab, command, lifter;
            string name = Forts.Register(Fort(out energy, out slab, out command, out lifter).ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            int bot = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            var brain = new BotIndividual(bot, new BotDifficulty(), 7); var view = new WorldView(s, r.Pve.Defenders);
            var t = s.Terrain;
            Run(s, 0.1);
            Assert.True(s.Sheltered(bot));
            float top = t.Fort.Solids.Items[slab].Max.Y; bool wasOnSlab = false; int cameDown = -1;
            for (int k = 0; k < 40 * r.TickHz && cameDown < 0; k++)
            {
                brain.Think(view, s); s.Step();
                if (Math.Abs(s.E[bot].M.Y - top) < 0.05f && !s.Sheltered(bot)) wasOnSlab = true;
                if (wasOnSlab && s.E[bot].M.Y < t.FieldHeight(s.E[bot].M.Pos.X, s.E[bot].M.Pos.Z) + 0.5f) cameDown = k;
            }
            Assert.True(wasOnSlab);
            Assert.True(cameDown >= 0, "the bot is still at y " + s.E[bot].M.Y + " pos " + s.E[bot].M.Pos.X + "," + s.E[bot].M.Pos.Z);
            Assert.True(s.E[bot].Alive); Assert.Equal(s.Rules.Units[s.E[bot].Unit].MaxShield, s.E[bot].Shield);   // 是光柱送下来的，不是摔下来的
            Assert.True((s.E[bot].M.Pos - t.FortColumnBase(0)).Len < 3f);
            // 被送上来的（站在上面那一头的圈里没动）：自己先走出圈再回来，还是下得去
            Vec2 up; float upY; Assert.True(t.FortColumnTop(0, out up, out upY));
            s.E[bot].M.Pos = t.FortColumnBase(0) + new Vec2(-8f, 0f); s.Step(); s.Step();
            s.E[bot].M.Pos = t.FortColumnBase(0); s.E[bot].M.Vel = new Vec2(0f, 0f);
            for (int k = 0; k < (int)(2.2 * r.TickHz); k++) s.Step();                         // 没有人替它想：站着被送上去
            Assert.Equal(upY, s.E[bot].M.Y, 1);
            cameDown = -1;
            for (int k = 0; k < 30 * r.TickHz && cameDown < 0; k++) { brain.Think(view, s); s.Step(); if (s.E[bot].M.Y < t.FieldHeight(s.E[bot].M.Pos.X, s.E[bot].M.Pos.Z) + 0.5f) cameDown = k; }
            Assert.True(cameDown >= 0);
        }
    }

    public class AirFortHeightTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }

        // ARC-R436、R438：浮空高度由玩家在蓝图里定——给一组定了高度，这一组的浮空组件都记着它，蓝图文本带着这个数、读回来一样；
        // 对局里就浮在这个高度，光柱站的时间按这个高度算；没定的还是默认的 12 米；只能定 3 到 12 米、每档 1 米
        [Fact]
        public void ThePlayerSetsHowHighAFloatingGroupHangsInTheBlueprint()
        {
            var e = new VehicleEditor(true) { Name = "air fort height" };
            int energy = e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            int slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 6f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("command room"), slab, n, hit, 0f, 0f, 0f);
            Assert.Equal(slab, e.Ray(V(6f, 0.5f, 20f), V(0f, 0f, -1f), out hit, out n));
            int a = e.Attach(Piece("float component (lifts what it is glued to)"), slab, n, hit, 0f, 0f, 0f);
            Assert.Equal(slab, e.Ray(V(6f, 0.5f, -20f), V(0f, 0f, 1f), out hit, out n));
            int b = e.Attach(Piece("float component (lifts what it is glued to)"), slab, n, hit, 0f, 0f, 0f);
            var f = R.Pve.Fort;
            var spec = e.FortSpec(R);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.Equal(f.FloatHeight, spec.LiftHeight[0]);                                // 没定：默认的 12 米
            // 拖着外墙（板）定高度：这一组的两件浮空组件都记成 5 米；吸到 1 米一档、夹在 3 到 12 米之间
            Assert.Equal(5f, e.SetFloatHeight(spec.LiftGroup, slab, 5.3f, f));
            Assert.Equal(5f, e.Parts[a].Travel); Assert.Equal(5f, e.Parts[b].Travel);
            Assert.Equal(0f, e.SetFloatHeight(spec.LiftGroup, energy, 5f, f));              // 不在浮空组里的：不改
            Assert.Equal(f.FloatHeightMin, e.SetFloatHeight(spec.LiftGroup, a, 0.4f, f));
            Assert.Equal(f.FloatHeight, e.SetFloatHeight(spec.LiftGroup, a, 40f, f));
            Assert.Equal(5f, e.SetFloatHeight(spec.LiftGroup, slab, 5f, f));
            spec = e.FortSpec(R);
            Assert.True(spec.Valid); Assert.Equal(5f, spec.LiftHeight[0]);
            Assert.Equal(e.Parts[slab].Pos.Y + 5f, e.Lifted(spec.LiftGroup, spec.LiftHeight, 1f)[slab].Pos.Y, 4);
            // 蓝图文本：定了高度的浮空组件多一个数；读回来一样
            var bp = e.ToBlueprint(); string text = bp.ToText();
            Assert.Contains("part hover -1 6 0.5 5 1 0.5 1 0 0 0 5", text);
            var back = Blueprint.Parse(text);
            Assert.Equal(5f, back.Parts[a].Travel); Assert.Equal(text, back.ToText());
            // 对局里浮在 5 米；光柱站 5 ÷ 6 秒就到上面
            string name = Forts.Register(bp, R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r); int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); var t = s.Terrain;
            for (int k = 0; k < 6; k++) s.Step();
            Assert.Equal(5f, t.FortLift[0]); Assert.Equal(5f, t.FortFloatHeight[0]); Assert.Equal(5f, t.FortColumnHeight(0));
            Assert.Equal(e.Parts[slab].Pos.Y + 5f, t.Fort.Solids.Items[slab].Centre.Y, 3);
            Assert.True(t.FortColumnOn(0));
            Vec2 down = t.FortColumnBase(0); float y = t.FortColumnBaseY(0);
            s.E[me].M.Pos = down; s.E[me].M.Y = y; s.E[me].M.PeakY = y; s.E[me].M.Vel = new Vec2(0f, 0f); s.E[me].M.VelY = 0f;
            for (int k = 0; k < (int)(0.6f * r.TickHz); k++) s.Step();
            Assert.Equal(y, s.E[me].M.Y, 1);                                                // 还没到 5 ÷ 6 秒
            for (int k = 0; k < (int)(0.5f * r.TickHz); k++) s.Step();
            Assert.Equal(t.Fort.Solids.Items[slab].Max.Y, s.E[me].M.Y, 1);                  // 到了上面
            // 定在范围外、不在档上的蓝图不合规
            foreach (float bad in new[] { 2f, 13f, 4.5f })
            {
                var p = e.Parts[a]; p.Travel = bad; e.Parts[a] = p;
                Assert.False(e.FortSpec(R).Valid);
            }
        }

        // r322（Unity 里看到的）：8 米的板上放了 6 米的指挥室，剩下 1 米宽的边。从指挥室的门出来，沿着板边绕过屋角走到光柱在上面的那一头——
        // 原来停在离板边还差小半步的地方，卡在屋角过不去；现在走得到正好贴着边，过得去，站进圈里被送到地面
        [Fact]
        public void ADefenderWalksAlongTheOneMetreRimPastTheRoomCornerToTheLightColumn()
        {
            var e = new VehicleEditor(true) { Name = "rim" };
            e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            int slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 2f, 12f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(2f, 20f, 12f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("command room"), slab, n, hit, 0f, 0f, 0f);
            Assert.Equal(slab, e.Ray(V(2f, 0.5f, -20f), V(0f, 0f, 1f), out hit, out n));
            e.Attach(Piece("float component (lifts what it is glued to)"), slab, n, hit, 0f, 0f, 0f);   // 浮空组件粘在板的 -z 侧面
            Assert.True(e.FortSpec(R).Valid, string.Join("; ", e.FortSpec(R).Problems.ToArray()));
            string name = Forts.Register(e.ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r); int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); var t = s.Terrain;
            uint seq = 1; int hz = r.TickHz;
            Action<int, int, double> go = (mx, mz, sec) => { for (int k = 0; k < (int)(sec * hz); k++) { s.SubmitInput(me, new InputCmd { MoveX = (sbyte)mx, MoveZ = (sbyte)mz }, seq++, 0, 0f); s.Step(); } };
            go(0, 0, 0.3);
            Assert.True(s.Sheltered(me));                                                   // 出生在指挥室里
            var slabNow = t.Fort.Solids.Items[slab]; float top = slabNow.Max.Y;
            Vec2 up; float upY; Assert.True(t.FortColumnTop(0, out up, out upY));
            go(127, 0, 1.5);                                                                // 从 +x 的门出去，走到板边停住
            Assert.False(s.Sheltered(me)); Assert.Equal(top, s.E[me].M.Y, 2);
            Assert.InRange(s.E[me].M.Pos.X, slabNow.Max.X - 0.6f, slabNow.Max.X - 0.3f);
            go(0, -127, 1.0);                                                               // 沿着 +x 的边走到 -z 的板边：正好贴着边
            Assert.Equal(top, s.E[me].M.Y, 2);
            float body = r.Units[MatchRuleSet.UnitRifle].Radius;
            Assert.InRange(s.E[me].M.Pos.Z, slabNow.Min.Z + body - 0.001f, slabNow.Min.Z + body + 0.02f);
            go(-127, 0, 0.7);                                                               // 沿着 -z 的边往 -x：过了屋角，走进圈里
            Assert.True((s.E[me].M.Pos - up).Len <= r.Pve.Fort.ColumnRadius || s.E[me].M.Y < top - 1f);
            go(0, 0, 1.5);                                                                  // 站满 5 ÷ 6……12 ÷ 6 秒以内：到了地面那一头
            go(0, 0, 1.0);
            Vec2 down = t.FortColumnBase(0);
            Assert.Equal(t.FortColumnBaseY(0), s.E[me].M.Y, 1); Assert.Equal(0f, (s.E[me].M.Pos - down).Len, 2);
        }
    }
}
