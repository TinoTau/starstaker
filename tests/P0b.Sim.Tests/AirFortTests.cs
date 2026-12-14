// 空中堡垒第一步（ARC-R398、R399、R405、R407、R409，用户 2026-12-14 20:05–20:34）：浮空组件是粘在外墙上的组件；
// 和它粘成一串的都浮在固定的高度，没粘着的留在地上。坠落与升回是下一步。
using System;
using Xunit;
using StarStaker.Sim.Net;

namespace StarStaker.Sim.Tests
{
    public class AirFortTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }
        const string Float = "float component (lifts what it is glued to)";

        /// <summary>
        /// 地面上一座能源设施；另外一块 8×8 的板，板上立着指挥室，板的侧面粘一件浮空组件（withFloat）。返回各件的序号。
        /// </summary>
        static VehicleEditor Fort(bool withFloat, out int energy, out int slab, out int command, out int lifter)
        {
            var e = new VehicleEditor(true) { Name = withFloat ? "air fort" : "ground fort" };
            energy = e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 6f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));          // 从上往下点在板的顶面
            command = e.Attach(Piece("command room"), slab, n, hit, 0f, 0f, 0f);
            lifter = -1;
            if (withFloat)
            {
                Assert.Equal(slab, e.Ray(V(6f, 0.5f, 20f), V(0f, 0f, -1f), out hit, out n));    // 板朝 +z 的侧面
                lifter = e.Attach(Piece(Float), slab, n, hit, 0f, 0f, 0f);
            }
            return e;
        }

        // ARC-R398：只托粘在它上面的——和浮空组件粘成一串的是一个浮空组（不管分属几栋），没粘着的留在地上；ARC-R405：浮空组件只能粘在外墙上
        [Fact]
        public void WhatIsGluedToTheFloatComponentIsOneFloatingGroupAndTheRestStaysOnTheGround()
        {
            int energy, slab, command, lifter;
            var e = Fort(true, out energy, out slab, out command, out lifter);
            var spec = e.FortSpec(R);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.Equal(1, spec.Floats); Assert.Equal(1, spec.FloatGroups); Assert.Equal(3, spec.FloatingParts);   // 板、指挥室、浮空组件
            var baked = Bake.Run(e.ToBlueprint(), V(0f, 0f, 0f));
            Assert.Equal(1, baked.LiftGroups);
            Assert.Equal(-1, baked.LiftGroup[energy]);
            Assert.Equal(0, baked.LiftGroup[slab]); Assert.Equal(0, baked.LiftGroup[command]); Assert.Equal(0, baked.LiftGroup[lifter]);
            // 浮空组件不自己算一栋：它是它粘着的那栋外墙的（ARC-R409 不是功能设施）
            Assert.Equal(3, baked.Units.Length); Assert.Equal(baked.UnitOfSolid[slab], baked.UnitOfSolid[lifter]);
            // 定型出来的都在地面上；抬起来以后只有那一组变高，别的一丝不动；放下来回到原样
            float slabY = baked.Solids.Items[slab].Centre.Y, energyY = baked.Solids.Items[energy].Centre.Y, top = baked.Units[baked.UnitOfSolid[command]].Max.Y;
            Bake.Lift(baked, new[] { 12f });
            Assert.Equal(slabY + 12f, baked.Solids.Items[slab].Centre.Y, 4); Assert.Equal(energyY, baked.Solids.Items[energy].Centre.Y);
            Assert.Equal(top + 12f, baked.Units[baked.UnitOfSolid[command]].Max.Y, 4);
            Bake.Lift(baked, new[] { 0f });
            Assert.Equal(slabY, baked.Solids.Items[slab].Centre.Y); Assert.Equal(top, baked.Units[baked.UnitOfSolid[command]].Max.Y);
            // 没有浮空组件：没有浮空组
            int a, b, c, d;
            Assert.Equal(0, Bake.Run(Fort(false, out a, out b, out c, out d).ToBlueprint(), V(0f, 0f, 0f)).LiftGroups);
            Assert.Equal(0, Bake.Run(Blueprints.Fort(R.Pve.Fort), V(0f, 0f, 0f)).LiftGroups);
            // 浮空组件粘在功能设施上不行，要粘在外墙上
            var bad = new VehicleEditor(true);
            int fac = bad.PlaceOnGround(Piece("energy facility"), 0f, 0f, 0f, 0f, 0f);
            bad.PlaceOnGround(Piece("command room"), 12f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(fac, bad.Ray(V(0f, 2f, 20f), V(0f, 0f, -1f), out hit, out n));
            bad.Attach(Piece(Float), fac, n, hit, 0f, 0f, 0f);
            var why = bad.FortSpec(R);
            Assert.False(why.Valid); Assert.Contains(why.Problems, x => x.Contains("float component") && x.Contains("wall"));
        }

        static Simulation Match(VehicleEditor e, out int me)
        {
            string name = Forts.Register(e.ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            Assert.True(me >= 0);
            return s;
        }

        // ARC-R399：开局就浮在固定的高度；挡人的方块体、屋子（连地板）都在高处；底下的地面空着
        [Fact]
        public void InAMatchTheFloatingGroupHangsAtTheFixedHeightAndTheGroundUnderItIsFree()
        {
            int energy, slab, command, lifter, me;
            var e = Fort(true, out energy, out slab, out command, out lifter);
            var s = Match(e, out me);
            var t = s.Terrain; float h = s.Rules.Pve.Fort.FloatHeight;
            Assert.Equal(12f, h);
            Assert.Single(t.FortLift); Assert.Equal(h, t.FortLift[0]);
            var slabNow = t.Fort.Solids.Items[slab]; var slabRest = t.Fort.Rest[slab];
            Assert.Equal(slabRest.Centre.Y + h, slabNow.Centre.Y, 4);
            Assert.Equal(t.Fort.Rest[energy].Centre.Y, t.Fort.Solids.Items[energy].Centre.Y);   // 没粘着的留在地上
            Assert.True(t.FortTop >= slabNow.Max.Y);
            // 守方在指挥室里出生：在高处、站在屋子的地板上，躲在屋里
            float floor = slabNow.Max.Y;
            Assert.True(s.Sheltered(me));
            Assert.Equal(floor, s.E[me].M.Y, 2);
            for (int k = 0; k < 40; k++) s.Step();
            Assert.Equal(floor, s.E[me].M.Y, 2);                                               // 站得住，没有掉下去
            // 板底下的地面空着：放一个人在板的正下方，不被挡、站在地面上
            Vec2 under = new Vec2(slabNow.Centre.X, slabNow.Centre.Z);
            float ground = t.FieldHeight(under.X, under.Z);
            Assert.True(slabNow.Min.Y - ground > 8f);
            Assert.False(t.CircleBlocked(Terrain.MainRoom, under.X, under.Z, 0.45f, ground));
            Assert.Equal(ground, t.FloorBelow(Terrain.MainRoom, under.X, under.Z, ground + 0.5f), 3);
            Assert.Equal(floor, t.FloorBelow(Terrain.MainRoom, under.X + 3f, under.Z - 3f, floor + 1f), 3);   // 站在板上是板的顶面
            // 同一座堡垒不带浮空组件：都在地面上
            int a, b, c, d, me2;
            var g = Match(Fort(false, out a, out b, out c, out d), out me2);
            Assert.Empty(g.Terrain.FortLift);
            Assert.Equal(g.Terrain.Fort.Rest[b].Centre.Y, g.Terrain.Fort.Solids.Items[b].Centre.Y);
        }

        // ARC-R405、R54：浮空组件耗电，排在“悬浮”那一级，与载具的浮空器同一张表；电不够时它粘着的那一栋断电
        [Fact]
        public void TheFloatComponentDrawsHoverPowerAheadOfTheOtherBuildings()
        {
            int energy, slab, command, lifter, me;
            var e = Fort(true, out energy, out slab, out command, out lifter);
            float want = R.Vehicles.Power[(int)VehicleKind.Hover];
            Assert.True(want > 0f);
            Assert.Equal(want, e.FortSpec(R).Demand);
            var s = Match(e, out me);
            s.Step();
            int wall = s.Terrain.Fort.UnitOfSolid[slab];
            Assert.Equal(want, s.PowerDemand); Assert.True(s.FortBuildingWorking(wall));
            Assert.Equal(want, Simulation.FloatPower(s.Terrain.Fort, wall, s.Rules));
            PowerClass cls; Assert.Equal(0f, Simulation.BuildingPower(s.Terrain.Fort, wall, s.Rules, out cls));   // 浮空组件的电不算在“外墙武器”那一级里
            // 能源设施被毁：没电，粘着浮空组件的那栋断电（坠落是下一步）
            s.Damage(-1, -1, 0, s.FortBuildingEntity(s.Terrain.Fort.UnitOfSolid[energy]), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1);
            s.Step();
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(BuildingDown.Unpowered, s.FortDown[wall]);
        }

        // ARC-R407：多给几种长方体；平放是地板，三个轴都能转
        [Fact]
        public void TheCatalogueHasSlabsAndABeamAndTheFloatComponent()
        {
            foreach (string name in new[] { "slab 8 x 8 m", "slab 4 x 4 m", "beam 2 x 8 m" }) Assert.Equal(PartClass.Wall, VehicleEditor.FortCatalogue[Piece(name)].Class);
            var f = VehicleEditor.FortCatalogue[Piece(Float)];
            Assert.Equal(PartClass.Vehicle, f.Class); Assert.Equal(VehicleKind.Hover, f.Kind);
            var e = new VehicleEditor(true);
            Assert.True(e.GroundPiece(Piece("slab 4 x 4 m"))); Assert.False(e.GroundPiece(Piece(Float)));   // 浮空组件要粘在墙上，不能直接放地上
        }

        // ---------------------------------------------------------------- 第二步：坠落与升回、浮空组件自己的耐久

        static void Run(Simulation s, double sec) { for (int k = 0; k < (int)Math.Round(sec * s.Rules.TickHz); k++) s.Step(); }
        /// <summary>把一个还没上场的土著名额换成 unit，放到地面上的 (x,z)。</summary>
        static int Native(Simulation s, int unit, float x, float z)
        {
            for (int i = 0; i < s.BossEntity; i++)
            {
                if (s.E[i].Kind != EntityKind.Monster || s.E[i].Faction != s.Rules.WildFaction || s.E[i].Alive) continue;
                s.E[i].Unit = (short)unit; s.E[i].Shield = s.Rules.Units[unit].MaxShield; s.E[i].Target = -1; s.E[i].SiegeBuilding = -1;
                s.E[i].Deployed = true; s.E[i].Alive = true; s.E[i].M.Room = (byte)Terrain.MainRoom;
                s.E[i].M.Pos = new Vec2(x, z); s.E[i].M.Vel = new Vec2(0, 0);
                s.E[i].M.Y = s.Terrain.FieldHeight(x, z); s.E[i].M.PeakY = s.E[i].M.Y; s.E[i].M.VelY = 0f;
                return i;
            }
            throw new InvalidOperationException("no free native slot");
        }
        static void Kill(Simulation s, int building) { s.Damage(-1, -1, 0, s.FortBuildingEntity(building), s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e9f, 0, 0, -1); }

        // ARC-R403：断电就坠落，来电以后升回去；ARC-R402：落地以后照常工作、耐久不变；ARC-R410：站在上面的跟着升降、不受伤
        [Fact]
        public void WithoutPowerTheGroupFallsToTheGroundAndRisesAgainWhenPowerReturns()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            var t = s.Terrain; float h = s.Rules.Pve.Fort.FloatHeight;
            Run(s, 0.2);
            Assert.Equal(h, t.FortLift[0]);
            int wall = t.Fort.UnitOfSolid[slab], room = t.Fort.UnitOfSolid[command], power = t.Fort.UnitOfSolid[energy];
            float wallFull = s.E[s.FortBuildingEntity(wall)].Shield, roomFull = s.E[s.FortBuildingEntity(room)].Shield, meFull = s.E[me].Shield;
            int version = t.Version;
            s.InfiltrateFortBuilding(power);                        // 能源设施被渗透：完全不发电（ARC-R56）
            Run(s, 0.1);
            Assert.True(t.FortLift[0] < h && t.FortLift[0] > 0f);     // 正在往下掉
            Run(s, 2);
            Assert.Equal(0f, t.FortLift[0]);                          // 落到地面，停住
            Assert.Equal(t.Fort.Rest[slab].Centre.Y, t.Fort.Solids.Items[slab].Centre.Y);
            Assert.True(t.Version > version);                         // 寻路知道它落下来了
            // 落地以后耐久不变、建筑都在；指挥室还在、还能用（ARC-R402）
            Assert.Equal(wallFull, s.E[s.FortBuildingEntity(wall)].Shield); Assert.Equal(roomFull, s.E[s.FortBuildingEntity(room)].Shield);
            Assert.True(t.CommandRoomOpen);
            // 屋里的人跟着下来：还在屋里，站在落地以后的屋子地板上，没有受伤
            Assert.True(s.Sheltered(me)); Assert.True(s.E[me].Alive); Assert.Equal(meFull, s.E[me].Shield);
            var box = t.FortRooms[t.CommandRoom].Box;
            Assert.Equal(box.Centre.Y - box.Half.Y, s.E[me].M.Y, 1);
            // 断电落下的，来电以后升回去——这里没有办法让被渗透的能源设施恢复（ARC-R12），换一局用“电不够”来验
            int e2, s2, c2, l2, me2;
            var ed = Fort(true, out e2, out s2, out c2, out l2);
            var m = Match(ed, out me2);
            var t2 = m.Terrain;
            m.Rules.Pve.Fort.EnergyOutput = 1f;                     // 发的电不够浮空组件用：断电
            Run(m, 2.5);
            Assert.Equal(0f, t2.FortLift[0]);
            m.Rules.Pve.Fort.EnergyOutput = 200f;                   // 来电
            Run(m, 1);
            Assert.InRange(t2.FortLift[0], 1.5f, 2.5f);               // 每秒升 2 米
            Run(m, 6);
            Assert.Equal(h, t2.FortLift[0]);
            Assert.True(m.Sheltered(me2));
            var box2 = t2.FortRooms[t2.CommandRoom].Box;
            Assert.Equal(box2.Centre.Y - box2.Half.Y, m.E[me2].M.Y, 1);   // 屋里的人跟着升回去
        }

        // ARC-R405、R406、R409：打掉浮空组件、或者打掉它粘着的那栋外墙，整组就掉；打掉的浮空组件修不回来，不再升
        [Fact]
        public void KillingTheFloatComponentOrItsWallBringsTheGroupDownForGood()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            var t = s.Terrain; float h = s.Rules.Pve.Fort.FloatHeight;
            Run(s, 0.2);
            Assert.Single(s.FloatHealth);
            Assert.Equal(s.Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield * 0.25f, s.FloatHealth[0]);   // 一栋建筑的四分之一（ARC-R410）
            int wall = t.Fort.UnitOfSolid[slab]; float wallFull = s.E[s.FortBuildingEntity(wall)].Shield;
            // 己方的攻击不算；敌方打掉一半还浮着
            s.DamageFloat(0, s.Rules.Pve.Defenders, 1e9f);
            Assert.Equal(s.FloatHealthFull, s.FloatHealth[0]);
            s.DamageFloat(0, s.Rules.WildFaction, s.FloatHealthFull * 0.5f);
            Run(s, 0.5);
            Assert.Equal(h, t.FortLift[0]); Assert.True(s.FloatWorking(0));
            // 打光：它没了（不挡、不耗电），整组落地；外墙的耐久没有动
            s.DamageFloat(0, s.Rules.WildFaction, s.FloatHealthFull);
            Assert.Equal(1, t.FortFloatsGone); Assert.True(t.FortFloatGone(lifter)); Assert.False(s.FloatWorking(0));
            Run(s, 2.5);
            Assert.Equal(0f, t.FortLift[0]); Assert.Equal(0f, s.PowerDemand);
            Assert.Equal(wallFull, s.E[s.FortBuildingEntity(wall)].Shield);
            Run(s, 5);
            Assert.Equal(0f, t.FortLift[0]);                          // 不再升回去

            // 另一局：直接打掉粘着浮空组件的那栋外墙（ARC-R406 整座就掉）——它上面的指挥室落到地上，照常在
            int e2, s2, c2, l2, me2;
            var m = Match(Fort(true, out e2, out s2, out c2, out l2), out me2);
            var t2 = m.Terrain;
            Run(m, 0.2);
            Kill(m, t2.Fort.UnitOfSolid[s2]);
            Run(m, 2.5);
            Assert.Equal(0f, t2.FortLift[0]);
            Assert.True(t2.CommandRoomOpen);
            Assert.Equal(t2.Fort.RestMin[t2.Fort.UnitOfSolid[c2]].Y, t2.Fort.Units[t2.Fort.UnitOfSolid[c2]].Min.Y);

            // 再一局：那栋外墙被渗透，墙上的组件停摆（ARC-R08、R410），也掉
            int e3, s3, c3, l3, me3;
            var q = Match(Fort(true, out e3, out s3, out c3, out l3), out me3);
            Run(q, 0.2);
            q.InfiltrateFortBuilding(q.Terrain.Fort.UnitOfSolid[s3]);
            Run(q, 2.5);
            Assert.Equal(0f, q.Terrain.FortLift[0]);
        }

        // ARC-R405：子弹打中浮空组件扣的是它自己的耐久；爆炸按位置也伤到它（ARC-R410）
        [Fact]
        public void ShotsAndBlastsThatReachTheFloatComponentHurtItNotTheWall()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            var t = s.Terrain;
            Run(s, 0.2);
            var f = t.Fort.Solids.Items[lifter];
            // 一小段弹道从浮空组件外侧（+z）穿进去：最先撞上的是它
            Assert.Equal(lifter, t.FortSolidHit(new Vec2(f.Centre.X, f.Max.Z + 2f), f.Centre.Y, new Vec2(f.Centre.X, f.Centre.Z), f.Centre.Y));
            Assert.Equal(1, t.FortFloatsInBlast(new Vec2(f.Centre.X, f.Max.Z + 1f), f.Centre.Y, 2f));
            Assert.Equal(0, t.FortFloatsInBlast(new Vec2(f.Centre.X, f.Max.Z + 30f), f.Centre.Y, 2f));
            // 打掉以后弹道穿过它原来的位置，撞到的是后面的板
            s.DamageFloat(0, s.Rules.WildFaction, 1e9f);
            Assert.Equal(slab, t.FortSolidHit(new Vec2(f.Centre.X, f.Max.Z + 2f), f.Centre.Y, new Vec2(f.Centre.X, f.Centre.Z - 1.5f), f.Centre.Y));
            Assert.Equal(0, t.FortFloatsInBlast(new Vec2(f.Centre.X, f.Max.Z + 1f), f.Centre.Y, 2f));
        }

        // ARC-R414：土著的规矩不改——照样走到底下；近战够得着建筑的底才打得到（体型大的、攻击范围大的），够不着就打不到
        [Fact]
        public void AGroundNativeUnderAFloatingWallHitsItOnlyIfItsReachCoversTheGap()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            var t = s.Terrain; var r = s.Rules;
            Run(s, 0.2);
            // 把地面上的能源设施先算作不在（只剩空中的外墙可打）会改变供电，这里不动它：只看站在板底下的小怪打不打得到板
            int wall = t.Fort.UnitOfSolid[slab]; float full = s.E[s.FortBuildingEntity(wall)].Shield;
            var b = t.Fort.Solids.Items[slab];
            int grunt = Native(s, r.Pve.NativeGrunt, b.Centre.X + 1f, b.Centre.Z + 1f);
            var def = r.Units[r.Pve.NativeGrunt]; var claw = r.Weapons[def.Weapon];
            float gap = t.Fort.Units[wall].Min.Y - (s.E[grunt].M.Y + r.HeightOf(def));
            Assert.True(gap > claw.Range + r.Pve.SiegeReach, "the placeholder grunt already reaches " + gap + " m up");
            Run(s, 6);
            Assert.Equal(full, s.E[s.FortBuildingEntity(wall)].Shield);          // 够不着：没打到
            // 同一只小怪，攻击范围大到够得着底（范围成长）：打得到
            claw.Range = gap + 1f;
            Run(s, 6);
            Assert.True(s.E[s.FortBuildingEntity(wall)].Shield < full);
        }

        // ARC-R416：浮空组件的耐久看得到——随快照头下发每件剩几成，连同每组的高度、被打掉的那几件；客户端照着设到自己的地形上
        [Fact]
        public void TheSnapshotCarriesTheLiftTheLostFloatComponentsAndTheirHealth()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            Run(s, 0.2);
            s.DamageFloat(0, s.Rules.WildFaction, s.FloatHealthFull * 0.5f);
            Func<SnapshotHeader> header = () =>
            {
                var w = new W(new byte[Proto.MaxMessage]);
                Proto.WriteSnapshot(ref w, s, me, s.E[me].Faction, null);
                var rd = new R(w.B, 0, w.N); rd.U8();
                return Proto.ReadSnapshotHeader(ref rd, false, false, true);
            };
            var h = header();
            Assert.Single(h.FortLift); Assert.Equal(12f, h.FortLift[0]); Assert.Equal(0, h.FortFloatsGone);
            Assert.Single(h.FortFloat01); Assert.InRange(h.FortFloat01[0], 0.49f, 0.51f);
            // 另一份地形（客户端那一份）照快照设：方块体到了同样的高度
            var client = new Simulation(s.Rules).Terrain;
            s.DamageFloat(0, s.Rules.WildFaction, s.FloatHealthFull);
            Run(s, 0.3);
            h = header();
            Assert.Equal(1, h.FortFloatsGone); Assert.Equal(0f, h.FortFloat01[0]);
            Assert.True(h.FortLift[0] < 12f && h.FortLift[0] > 0f);
            client.SetFortFloat(h.FortLift, h.FortFloatsGone);
            Assert.Equal(s.Terrain.Fort.Solids.Items[slab].Centre.Y, client.Fort.Solids.Items[slab].Centre.Y, 2);   // 高度按厘米下发
            Assert.True(client.FortFloatGone(lifter));
            // 没有浮空组件的堡垒：这几项是空的
            var plain = new Simulation(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true }));
            Assert.True(plain.Rules.HasFortress);
            int p2 = plain.JoinPlayer(0, MatchRuleSet.UnitRifle);
            var w2 = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w2, plain, p2, 0, null);
            var r2 = new R(w2.B, 0, w2.N); r2.U8();
            var h2 = Proto.ReadSnapshotHeader(ref r2, false, false, true);
            Assert.Empty(h2.FortLift); Assert.Empty(h2.FortFloat01); Assert.Equal(0, h2.FortFloatsGone);
        }

        // ---------------------------------------------------------------- 第三步：升降光柱、光柱处的渗透

        static void StandAt(Simulation s, int e, Vec2 at, float y)
        {
            s.E[e].M.Room = (byte)Terrain.MainRoom; s.E[e].M.Pos = at; s.E[e].M.Vel = new Vec2(0f, 0f);
            s.E[e].M.Y = y; s.E[e].M.PeakY = y; s.E[e].M.VelY = 0f;
        }

        // ARC-R400、R410、R420：每件浮空组件正下方的地面上一处光柱；守方玩家站进去，站满 12 米 ÷ 每秒 6 米 = 2 秒就到上面离它最近、站得下人的墙板上（ARC-R419 进堡垒内部）；从上面那一头同样下来
        [Fact]
        public void ADefenderStandingInTheLightColumnIsTakenUpAndDownAgain()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            var t = s.Terrain; var f = s.Rules.Pve.Fort;
            Run(s, 0.2);
            Assert.Equal(1, t.FortColumns); Assert.True(t.FortColumnOn(0));
            Vec2 down = t.FortColumnBase(0); float ground = t.FieldHeight(down.X, down.Z);
            var slabNow = t.Fort.Solids.Items[slab]; var floatNow = t.Fort.Solids.Items[lifter];
            Assert.Equal(floatNow.Centre.X, down.X, 3); Assert.Equal(floatNow.Centre.Z, down.Z, 3);   // 在这件浮空组件的正下方（ARC-R420）
            Vec2 up; float upY;
            Assert.True(t.FortColumnTop(0, out up, out upY));
            Assert.Equal(slabNow.Max.Y, upY, 3);                                           // 站在板的顶面上
            Assert.True(t.FortRoomAt(Terrain.MainRoom, up, upY) < 0);                          // 不在指挥室里
            Assert.False(t.CircleBlocked(Terrain.MainRoom, up.X, up.Z, 0.45f, upY + 0.05f));
            Assert.True((up - down).Len < 2f);                                              // 就在浮空组件旁边的板边上
            // 站在浮着的指挥室正下方的地面上：不算在屋里（屋子按高度分里外）
            Vec2 under = new Vec2(slabNow.Centre.X, slabNow.Centre.Z);
            StandAt(s, me, under, t.FieldHeight(under.X, under.Z)); Run(s, 0.1);
            Assert.False(s.Sheltered(me)); Assert.False(s.E[me].M.CommandSmall);
            // 站在地面那一头：不到 2 秒还在地面，满 2 秒到了上面
            StandAt(s, me, down, ground);
            int warps = s.E[me].M.Warps;
            Run(s, 1.5);
            Assert.Equal(ground, s.E[me].M.Y, 1); Assert.InRange(s.ColumnProgress01(s.SlotOf[me]), 0.6f, 0.9f);
            Assert.Equal(0, s.ColumnOf(s.SlotOf[me])); Assert.False(s.ColumnFromTop(s.SlotOf[me]));   // 画面按这几样把人画在半路上（ARC-R417）
            Run(s, 0.7);
            Assert.Equal(upY, s.E[me].M.Y, 1); Assert.Equal(0f, (s.E[me].M.Pos - up).Len, 2);
            Assert.NotEqual(warps, (int)s.E[me].M.Warps);                                  // 服务器送过去的
            // 到了以后站着不动不会又被送回去；走出圈再走回来，2 秒以后下到地面
            Run(s, 3);
            Assert.Equal(upY, s.E[me].M.Y, 1);
            StandAt(s, me, new Vec2(slabNow.Centre.X + 3.4f, slabNow.Centre.Z - 3.4f), upY); Run(s, 0.1);
            StandAt(s, me, up, upY); Run(s, 2.2);
            Assert.Equal(ground, s.E[me].M.Y, 1); Assert.Equal(0f, (s.E[me].M.Pos - down).Len, 2);
            // 土著站在圈里不会被送上去
            int grunt = Native(s, s.Rules.Pve.NativeGrunt, down.X, down.Z);
            s.E[grunt].M.StaggerLeft = 1000000;
            Run(s, 3);
            Assert.True(s.E[grunt].M.Y < ground + 1f);
            // 浮空组落地以后光柱没了
            s.DamageFloat(0, s.Rules.WildFaction, 1e9f);
            Run(s, 2.5);
            Assert.False(t.FortColumnOn(0));
            StandAt(s, me, down + new Vec2(20f, 0f), t.FieldHeight(down.X + 20f, down.Z)); Run(s, 3);
            Assert.True(s.E[me].M.Y < t.FieldHeight(down.X + 20f, down.Z) + 1f);
        }

        // ARC-R419、R421：敌方的堡垒（渗透的规则集）——光柱不送人；在光柱处渗透，进的是粘着浮空组件的外墙，渗透成功就解除浮空；浮着的其余建筑要等落地才能进
        [Fact]
        public void InfiltratingAtTheLightColumnEntersTheFloatingWallAndBringsItDown()
        {
            int energy, slab, command, lifter;
            var e = Fort(true, out energy, out slab, out command, out lifter);
            var bp = e.ToBlueprint();
            bp.Inner = new[] { new BuildingLevel { Part = slab, Entry = InnerEntry.WallPanel, Level = "side-test" }, new BuildingLevel { Part = energy, Entry = InnerEntry.HiddenDoor, Level = "box-test" } };
            string name = Forts.Register(bp, R);
            var r = MatchRuleSet.Create("pve-infiltration-test", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            int me = s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle);
            var t = s.Terrain;
            Run(s, 0.2);
            int wall = t.Fort.UnitOfSolid[slab], power = t.Fort.UnitOfSolid[energy], room = t.Fort.UnitOfSolid[command];
            Vec2 down = t.FortColumnBase(0);
            Assert.True(t.FortBuildingCarriesFloat(wall)); Assert.False(t.FortBuildingCarriesFloat(power));
            Assert.Equal(0f, (s.FortEntrance[wall] - down).Len, 3);                         // 浮空的外墙：入口在光柱地面那一头
            Assert.True((s.FortEntrance[power] - down).Len > 5f);                           // 地面上的能源设施：入口还在它自己旁边
            Assert.True(s.EntranceOpen(wall)); Assert.True(s.EntranceOpen(power));
            Assert.False(t.FortEntranceReachable(room)); Assert.False(s.EntranceOpen(room));   // 浮着的其余建筑（这里是指挥室）：从地面够不着，要等落地（ARC-R419）
            StandAt(s, me, down, t.FieldHeight(down.X, down.Z));
            int warps = s.E[me].M.Warps;
            Run(s, r.Infiltration.EnterSec + 0.2);
            Assert.Equal(warps, (int)s.E[me].M.Warps);                                      // 敌方的堡垒：光柱不送人（ARC-R421）
            Assert.True(s.IsAway(me)); Assert.Equal(wall, s.InnerAway[s.SlotOf[me]]);       // 进的是浮空的外墙
            // 通关回来：这栋外墙被渗透，墙上的浮空组件停摆，整组落地（ARC-R415 解除浮空效果）
            s.ReturnFromInner(me, true);
            Assert.Equal(BuildingDown.Infiltrated, s.FortDown[wall] & BuildingDown.Infiltrated);
            Run(s, 2.5);
            Assert.Equal(0f, t.FortLift[0]);
            // 落地以后入口回到这栋外墙自己旁边；别的建筑也够得着了
            Run(s, 0.1);
            Assert.True((s.FortEntrance[wall] - down).Len > 1f);
            Assert.True(t.FortEntranceReachable(room));
        }

        // ARC-R420：一座浮空堡垒有几件浮空组件就有几处光柱；打掉一件，它那一处就没了，另一处还在
        [Fact]
        public void EveryFloatComponentHasItsOwnLightColumn()
        {
            int energy, slab, command, lifter, me;
            var e = Fort(true, out energy, out slab, out command, out lifter);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 0.5f, -20f), V(0f, 0f, 1f), out hit, out n));    // 板朝 -z 的侧面再粘一件
            int second = e.Attach(Piece(Float), slab, n, hit, 0f, 0f, 0f);
            var s = Match(e, out me);
            var t = s.Terrain;
            Run(s, 0.2);
            Assert.Equal(2, t.FortColumns); Assert.True(t.FortColumnOn(0)); Assert.True(t.FortColumnOn(1));
            Assert.True((t.FortColumnBase(0) - t.FortColumnBase(1)).Len > 6f);
            Vec2 up0, up1; float y0, y1;
            Assert.True(t.FortColumnTop(0, out up0, out y0)); Assert.True(t.FortColumnTop(1, out up1, out y1));
            Assert.True((up0 - up1).Len > 4f);                                              // 各自升到离自己最近的板边
            s.DamageFloat(0, s.Rules.WildFaction, 1e9f);
            Run(s, 0.5);
            Assert.False(t.FortColumnOn(0)); Assert.True(t.FortColumnOn(1));                // 还有一件在托着：没掉，另一处光柱还在
            Assert.Equal(s.Rules.Pve.Fort.FloatHeight, t.FortLift[0]);
            // 站在第二处，照样上得去
            Vec2 down = t.FortColumnBase(1);
            StandAt(s, me, down, t.FieldHeight(down.X, down.Z)); Run(s, 2.3);
            Assert.True(t.FortColumnTop(1, out up1, out y1));
            Assert.Equal(y1, s.E[me].M.Y, 1);
        }

        // ARC-R422：守方不会从空中堡垒走下来，在地板边缘停住；真的因为其他原因摔落，也不摔伤
        [Fact]
        public void DefendersStopAtTheEdgeOfTheFloatingFloorAndTakeNoFallDamageIfTheyDoFall()
        {
            int energy, slab, command, lifter, me;
            var s = Match(Fort(true, out energy, out slab, out command, out lifter), out me);
            var t = s.Terrain;
            Run(s, 0.2);
            var slabNow = t.Fort.Solids.Items[slab]; float top = slabNow.Max.Y;
            // 站在板的 -x 边上（指挥室外面），一直往 -x 走 3 秒：停在边上，没掉下去
            StandAt(s, me, new Vec2(slabNow.Min.X + 0.5f, slabNow.Centre.Z + 3.5f), top);
            uint seq = 1000;
            for (int k = 0; k < 3 * s.Rules.TickHz; k++) { s.SubmitInput(me, new InputCmd { MoveX = -127 }, seq++, 0, 0f); s.Step(); }
            Assert.Equal(top, s.E[me].M.Y, 2);
            Assert.InRange(s.E[me].M.Pos.X, slabNow.Min.X + 0.3f, slabNow.Min.X + 0.6f);     // 身体整个还在板上，贴着边
            // 贴着边可以横着走
            float z0 = s.E[me].M.Pos.Z;
            for (int k = 0; k < s.Rules.TickHz / 2; k++) { s.SubmitInput(me, new InputCmd { MoveX = -127, MoveZ = -127 }, seq++, 0, 0f); s.Step(); }
            Assert.True(s.E[me].M.Pos.Z < z0 - 0.5f); Assert.Equal(top, s.E[me].M.Y, 2);
            // 被推出去了（别的原因）：掉到地面，不摔伤
            float full = s.E[me].Shield;
            Assert.True(s.E[me].M.FromFort);
            s.E[me].M.Pos = new Vec2(slabNow.Min.X - 2f, s.E[me].M.Pos.Z);
            for (int k = 0; k < 3 * s.Rules.TickHz; k++) { s.SubmitInput(me, new InputCmd(), seq++, 0, 0f); s.Step(); }
            Assert.Equal(t.FieldHeight(s.E[me].M.Pos.X, s.E[me].M.Pos.Z), s.E[me].M.Y, 2);
            Assert.Equal(full, s.E[me].Shield); Assert.False(s.E[me].M.FromFort);
            // 对照：不是从堡垒上掉下来的，同样的高度照常摔伤
            StandAt(s, me, new Vec2(slabNow.Min.X - 12f, slabNow.Centre.Z), top);
            for (int k = 0; k < 3 * s.Rules.TickHz; k++) { s.SubmitInput(me, new InputCmd(), seq++, 0, 0f); s.Step(); }
            Assert.True(s.E[me].Shield < full);
        }
    }
}
