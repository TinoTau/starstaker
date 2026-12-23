using System;
using System.Linq;
using System.IO;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using StarStaker.Telemetry;
using Xunit;

namespace StarStaker.Telemetry.Tests
{
    public partial class TelemetryTests
    {
        sealed class Sink : IOutbox { public void Send(byte[] data, int len) { } }
        static string TempFile(string name) { string dir = Path.Combine(Path.GetTempPath(), "starstaker-tel-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir); return Path.Combine(dir, name); }
        static long Count(SqliteRecordStore s, string where) { return (long)s.Scalar("SELECT COUNT(*) FROM records WHERE " + where); }

        [Fact]
        public void RecordsThatDoNotMatchTheSchemaAreRefusedWithAReason()
        {
            Assert.Null(Schema.Check(new Record("activity.zone").Set("landform", "Canyon").Set("seconds", 120.5).Set("falls", 2), Schema.Source.Client));
            Assert.Contains("unknown record kind", Schema.Check(new Record("no.such.kind"), Schema.Source.Client));
            Assert.Contains("no field 'gold'", Schema.Check(new Record("activity.zone").Set("gold", 5), Schema.Source.Client));
            Assert.Contains("written by the server", Schema.Check(new Record("pve.match").Set("civ", 1), Schema.Source.Client)); // 客户端不能冒充服务器的记录
            Assert.Contains("neither a number", Schema.Check(new Record("scene").Set("scene", new object()), Schema.Source.Client));
            Assert.Contains("finite", Schema.Check(new Record("scene").Set("seconds", double.NaN), Schema.Source.Client));
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                Assert.Throws<ArgumentException>(() => rec.Add(new RecordContext(), new Record("no.such.kind"), Schema.Source.Server));
                rec.Enabled = false;                                 // “同意后才收集”的开关关着：什么都不记
                rec.Add(new RecordContext(), new Record("scene").Set("scene", "bar").Set("seconds", 3), Schema.Source.Client);
                rec.Flush();
                Assert.Equal(0L, Count(store, "1=1"));
            }
        }

        [Fact]
        public void APveMatchLeavesASummaryThatCarriesTheParametersItRanWith()
        {
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 2; p.Party = 1; p.Seed = 7;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.BossLastSec=30", "Pve.HeavyEntryDist=70", "Pve.Animals.FirstSec=2" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 1);                  // 小队 1 人：真人入场即开战，随后补进一个机器人队友
                var mr = new MatchRecorder(host, rec, "test-build", "group-a", entity => 1000 + entity) { BossSampleSec = 5f };
                host.Tap = mr;
                double now = 0;
                var buf = new byte[64];
                int id = host.Connect(new Sink());
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
                host.Receive(id, buf, new ClientCore().WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
                Assert.True(host.GetSession(id).Entity >= 0);
                for (int k = 0; k < 45 * rules.TickHz && !host.Sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                Assert.Equal(1L, Count(store, "kind='pve.match'"));
                // 公共字段：参数版本、覆盖表原文、分组、协议、同一局的编号
                string tid = MatchRecorder.TuningId(rules);
                Assert.Equal(1L, Count(store, "kind='pve.match' AND tuning_id='" + tid + "' AND tuning LIKE '%Pve.MatchSec=40%' AND grp='group-a' AND game_version='test-build' AND protocol=" + Proto.Version + " AND rule_set='pve-zone' AND schema=" + Schema.Version));
                Assert.Equal(1L, (long)store.Scalar("SELECT COUNT(DISTINCT match_id) FROM records"));
                Assert.NotEqual(tid, MatchRecorder.TuningId(MatchRuleSet.Create("pve-zone")));   // 参数不同，版本不同
                // 汇总的内容与模拟一致
                Assert.Equal(host.Sim.Phase.ToString(), (string)store.Scalar("SELECT json_extract(data,'$.outcome') FROM records WHERE kind='pve.match'"));
                Assert.Equal((long)host.Sim.NativeKills, (long)store.Scalar("SELECT json_extract(data,'$.monsters_killed') FROM records WHERE kind='pve.match'"));
                Assert.Equal(2L, (long)store.Scalar("SELECT json_extract(data,'$.civ') FROM records WHERE kind='pve.match'"));
                Assert.InRange((double)store.Scalar("SELECT json_extract(data,'$.boss_spawn_s') FROM records WHERE kind='pve.match'"), 9.5, 10.5);
                // 每名玩家一条，带账号；首领的血量曲线有若干个点
                Assert.Equal(2L, Count(store, "kind='match.player' AND json_extract(data,'$.mode')='pve' AND account >= 1000"));
                Assert.True(Count(store, "kind='pve.boss_health'") >= 2);
                Assert.True(Count(store, "kind='animal'") + (long)store.Scalar("SELECT COALESCE(json_extract(data,'$.animals_appeared'),0) FROM records WHERE kind='pve.match'") >= 1);
                // 清理：只删早于界限的
                Assert.Equal(0, store.Purge(DateTime.UtcNow.AddDays(-1)));
                Assert.True(store.Purge(DateTime.UtcNow.AddDays(1)) > 0);
                Assert.Equal(0L, Count(store, "1=1"));
            }
        }

        [Fact]
        public void AMatchRecordsWhatEachPlayerWoreAndWhatTheirSetEffectsDid()
        {
            // EQP-26：词条与套装效果的表现进数据收集。一名玩家穿一身三角雷 4+2，开局就扔一颗分裂雷
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.BossLastSec=10", "Pve.Animals.FirstSec=1000" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            const string worn = "helmet:A:speed2+shield3:mine-A;necklace:set:mine-B;armor:A:shield4+regen1:mine-A;gloves:B:regen4:mine-A;legs:B:chargecount4:mine-A;shoes:C:speed3:mine-B;weapon:rifle:1-1-0;sec:mine";
            using (var store = new SqliteRecordStore(TempFile("t.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 1);
                var mr = new MatchRecorder(host, rec, "test-build", "group-a", entity => 1000 + entity);
                host.Tap = mr;
                double now = 0;
                var buf = new byte[64];
                var client = new ClientCore();
                int id = host.Connect(new Sink());
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
                host.Receive(id, buf, client.WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
                int me = host.GetSession(id).Entity;
                // 入场在指挥室里（ARC-R350，屋里不能用副武器）：放到外面堡垒的出生点，再扔雷
                { var sim = host.Sim; Vec2 at = sim.Rules.Factions[0].Spawn; sim.E[me].M.Pos = at; sim.E[me].M.Y = sim.Terrain.FieldHeight(at.X, at.Z); sim.E[me].M.PeakY = sim.E[me].M.Y; Assert.False(sim.Sheltered(me)); }
                host.Sim.Wear(me, Loadout.Parse(worn));
                host.Sim.SubmitInput(me, InputCmd.From(new Vec2(0, 0), 0f, InputCmd.Secondary), 1, 0, -1f);
                for (int k = 0; k < 45 * rules.TickHz && !host.Sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(host.Sim.Ended);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                string mine = "kind='match.loadout' AND account=" + (1000 + me);
                Assert.Equal(1L, Count(store, mine));
                Assert.Equal(worn, (string)store.Scalar("SELECT json_extract(data,'$.loadout') FROM records WHERE " + mine));
                Assert.Equal(1L, Count(store, mine + " AND json_extract(data,'$.secondary')='mine' AND json_extract(data,'$.set_a')=4 AND json_extract(data,'$.set_b')=2"
                    + " AND json_extract(data,'$.attr_speed')=5 AND json_extract(data,'$.attr_shield')=7 AND json_extract(data,'$.attr_regen')=5 AND json_extract(data,'$.attr_charge_count')=4 AND json_extract(data,'$.attr_flight')=0"
                    + " AND json_extract(data,'$.rog_range')>=1 AND json_extract(data,'$.secondary_uses')>=1 AND json_extract(data,'$.mode')='pve'"));
                // 身上生效的三个效果各一条；分裂的 special 是子雷数，并写明它数的是什么
                Assert.Equal(3L, Count(store, "kind='match.set_effect' AND account=" + (1000 + me)));
                Assert.Equal(1L, Count(store, "kind='match.set_effect' AND json_extract(data,'$.effect')='mine-A4' AND json_extract(data,'$.uses')>=1 AND json_extract(data,'$.special')>=6 AND json_extract(data,'$.measure')='child mines spawned'"));
                Assert.Equal(1L, Count(store, "kind='match.set_effect' AND json_extract(data,'$.effect')='mine-A2'")); Assert.Equal(1L, Count(store, "kind='match.set_effect' AND json_extract(data,'$.effect')='mine-B2'"));
                // 补进来的代打队友也有一条：身上是它那种副武器的一套 4 件（EQP-67）
                Assert.True(Count(store, "kind='match.loadout' AND account<>" + (1000 + me) + " AND json_extract(data,'$.loadout')<>'' AND json_extract(data,'$.set_a')+json_extract(data,'$.set_b')=4") >= 1);
            }
        }

        [Fact]
        public void DropsPickupsWhatEachPlayerHoldsAndTheSettlementOfWhatWasLeftAreRecorded()
        {
            // 掉落与拾取进数据收集（EQP-66）：玩家扔一件装备、捡一堆素材；地上还留着一堆没人捡的，守到时间到（守方胜）送进地主的仓库（EQP-65）
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.BossLastSec=10", "Pve.Animals.FirstSec=1000", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=1000", "Pve.HurricaneEverySec=1000" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            using (var store = new SqliteRecordStore(TempFile("loot.db")))
            using (var rec = new Recorder(store))
            {
                var host = new ArenaHost(rules, 0);
                var mr = new MatchRecorder(host, rec, "test-build", "group-a", entity => 1000 + entity);
                host.Tap = mr;
                double now = 0;
                var buf = new byte[64];
                var client = new ClientCore();
                int id = host.Connect(new Sink());
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
                host.Receive(id, buf, client.WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
                int me = host.GetSession(id).Entity;
                var sim = host.Sim;
                for (int k = 0; k < 5; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                sim.E[me].M.Pos = sim.Terrain.CommandBox(0);   // 站到储物箱跟前：仓库里的装备在这里才拿得进背包（TPL-R150、R151）
                Vec2 at = sim.E[me].M.Pos; byte here = sim.E[me].M.Room;   // 他刚入场，在指挥室的室内（ARC-R350）：脚边的东西摆在他所在的房间里
                sim.Pickups[sim.PickupCount++] = new Pickup { Room = here, Pos = at, Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatHide), Count = 3, DieTick = int.MaxValue };
                sim.Pickups[sim.PickupCount++] = new Pickup { Pos = new Vec2(at.X + 25f, at.Z), Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 5, DieTick = int.MaxValue };
                sim.Pickups[sim.PickupCount++] = new Pickup { Room = here, Pos = at, Dim = Pickup.Coins, Item = 20, Count = 1, DieTick = int.MaxValue };   // 一堆钱（ARC-R345）：捡的时候也要记得下来
                sim.SubmitMoveGear(me, 2, true);   // 仓库里的不在身边（TPL-R150、R151）：在储物箱跟前拿进背包，再扔
                sim.SubmitDropGear(me, 2);
                for (int k = 0; k < 45 * rules.TickHz && !sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); mr.AfterTick(); }
                Assert.True(sim.Ended); Assert.Equal(PvePhase.TimeUp, sim.Phase);
                rec.Flush();
                Assert.Equal(0, rec.Failed);
                string mine = " AND account=" + (1000 + me);
                string gear = rules.Equip.Catalogue[2];
                Assert.Equal(1L, Count(store, "kind='loot.drop'" + mine + " AND json_extract(data,'$.kind')='gear' AND json_extract(data,'$.source')='player' AND json_extract(data,'$.count')=1 AND json_extract(data,'$.rarity')=" + rules.Equip.GearRarity(2)));
                Assert.Equal(gear, (string)store.Scalar("SELECT json_extract(data,'$.item') FROM records WHERE kind='loot.drop'" + mine));
                Assert.Equal(1L, Count(store, "kind='loot.pickup'" + mine + " AND json_extract(data,'$.kind')='material' AND json_extract(data,'$.item')='" + rules.Materials[MatchRuleSet.MatHide] + "' AND json_extract(data,'$.count')=3 AND json_extract(data,'$.rarity')=0"));
                Assert.Equal(1L, Count(store, "kind='loot.pickup'" + mine + " AND json_extract(data,'$.kind')='coins' AND json_extract(data,'$.count')=20"));
                Assert.Equal(1L, Count(store, "kind='loot.held'" + mine + " AND json_extract(data,'$.kind')='material' AND json_extract(data,'$.count')=3 AND json_extract(data,'$.mode')='pve'"));
                // 扔下的那一件（他站着没动，不会又捡回去）和远处那堆没人捡的：守方胜，送进地主的仓库
                Assert.Equal(1L, Count(store, "kind='loot.settled' AND json_extract(data,'$.result')='landlord' AND json_extract(data,'$.gear')=1 AND json_extract(data,'$.materials')=5 AND json_extract(data,'$.materials_lost')=0"));
                Assert.Equal(1, sim.LandlordGear[2]); Assert.Equal(5, sim.LandlordMaterials[MatchRuleSet.MatCore]);
            }
        }

        [Fact]
        public void WhatAPlayerWearsIsStoredAndTheyEnterTheNextMatchWearingIt()
        {
            // EQP-69：“每次用户对局结束以后，包括PVE和PVP，都应该记录用户装备的信息，下次对局就直接使用，直到用户手动切换。用户第一次进游戏默认给实物单手剑作为占位武器”
            string file = TempFile("loadouts.db");
            const string who = "guest:0123456789abcdef";
            Assert.True(LoadoutStore.GuestKeyOk("0123456789abcdef")); Assert.False(LoadoutStore.GuestKeyOk("short")); Assert.False(LoadoutStore.GuestKeyOk("has space in it"));
            const string worn = "helmet:A:speed2+shield3:mine-A;weapon:laser:0-1-0;sec:mine";
            var pve = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var buf = new byte[1024];
            using (var store = new LoadoutStore(file))
            {
                Assert.Null(store.Load(who));                                         // 第一次来：没存过
                var host = new ArenaHost(pve, 0);
                host.LoadoutChanged = (session, text) => store.Save(who, text);
                var client = new ClientCore();
                int id = host.Connect(new Sink());
                host.Receive(id, buf, client.WriteHello(buf, pve.Pve.Defenders, Proto.TierNone, "p"), 0);
                int me = host.GetSession(id).Entity;
                Assert.Equal(MatchRuleSet.UnitSword, host.Sim.E[me].Unit);            // 一把实物单手剑
                Assert.Equal(pve.Equip.FirstLoadout + ";sec:none", host.Sim.Worn[host.Sim.SlotOf[me]].ToString());
                Assert.True(host.Sim.Owns(me, pve.Equip.FirstLoadout));
                host.Sim.E[me].M.Pos = host.Sim.Terrain.CommandBox(0);                    // 换装改到指挥室的储物箱旁（ARC-R375）：出生在指挥室里，走到储物箱
                host.Receive(id, buf, client.WriteWear(buf, worn), 0);                // 换成激光枪加一件头盔、带三角雷
                Assert.Equal(MatchRuleSet.UnitLaser, host.Sim.E[me].Unit);
                Assert.Equal(worn, store.Load(who));
            }
            // 服务器重启之后，下一局是 PvP（八角笼，没有成长线）：进场用的就是存着的那把激光枪
            using (var store = new LoadoutStore(file))
            {
                var arena = MatchRuleSet.Create("station", new MatchParams { Seed = 1, DynamicJoin = true, LagCompMaxMs = 350f });
                var host = new ArenaHost(arena, 0);
                int id = host.Connect(new Sink());
                host.SetSavedLoadout(id, store.Load(who));
                host.Receive(id, buf, new ClientCore().WriteHello(buf, Proto.SideAuto, Proto.TierNone, "p"), 0);
                Assert.Equal(MatchRuleSet.UnitLaser, host.Sim.E[host.GetSession(id).Entity].Unit);
                // 再下一局是 PvE：整身都在
                var host2 = new ArenaHost(pve, 0);
                int id2 = host2.Connect(new Sink());
                host2.SetSavedLoadout(id2, store.Load(who));
                host2.Receive(id2, buf, new ClientCore().WriteHello(buf, pve.Pve.Defenders, Proto.TierNone, "p"), 0);
                int me2 = host2.GetSession(id2).Entity;
                Assert.Equal(worn, host2.Sim.Worn[host2.Sim.SlotOf[me2]].ToString());
                Assert.Equal((int)SecondaryKind.Mine, host2.Sim.SecKind[host2.Sim.SlotOf[me2]]);
            }
        }

        [Fact]
        public void AtTheEndOfAPveMatchPacksGoToEachPlayersWarehouseAndTheGroundToTheLandlords()
        {
            // ARC-R314 地主仓库：对局结束，背包里的素材进自己的仓库；守方胜时地上没捡的进地主的仓库（EQP-65.6）
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.BossLastSec=10", "Pve.Animals.FirstSec=1000", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=1000", "Pve.HurricaneEverySec=1000" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            const string who = "guest:0123456789abcdef", landlord = "guest:landlord-0001";
            using (var zones = new EstateStore(TempFile("zones.db"), rules.Materials))
            {
                var host = new ArenaHost(rules, 0);
                // 服务器就是这么接的：结算整个交给仓库（没有产区的人第一次结算时开一个）
                host.PveSettled = settled => { Assert.Single(settled.Carried); Assert.Equal(who, settled.Carried[0].Player); zones.Settle(landlord, null, settled); };
                double now = 0; var buf = new byte[64];
                int id = host.Connect(new Sink());
                host.SetSessionKey(id, who);
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
                host.Receive(id, buf, new ClientCore().WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
                int me = host.GetSession(id).Entity; var sim = host.Sim;
                for (int k = 0; k < 5; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
                Vec2 at = sim.E[me].M.Pos; byte here = sim.E[me].M.Room;   // 他刚入场，在指挥室的室内（ARC-R350）：脚边的东西摆在他所在的房间里
                sim.Pickups[sim.PickupCount++] = new Pickup { Room = here, Pos = at, Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatHide), Count = 3, DieTick = int.MaxValue };
                sim.Pickups[sim.PickupCount++] = new Pickup { Pos = new Vec2(at.X + 25f, at.Z), Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 5, DieTick = int.MaxValue };
                for (int k = 0; k < 45 * rules.TickHz && !sim.Ended; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
                Assert.True(sim.Ended);
                Assert.Equal(3, zones.Get(who).Materials[MatchRuleSet.MatHide]); Assert.Equal(0, zones.Get(who).Materials[MatchRuleSet.MatCore]);
                Assert.Equal(5, zones.Get(landlord).Materials[MatchRuleSet.MatCore]); Assert.Equal(0, zones.Get(landlord).Materials[MatchRuleSet.MatHide]);
            }
        }

        [Fact]
        public void SettlingAMatchChargesRepairsByProportionStoresTheDamageAndAutoRepairs()
        {
            // 代码审查 2026-12-14 C5：结算这一段原来写在服务器的主程序里，没有测试
            var rules = MatchRuleSet.Create("pve-zone");
            var layout = Blueprints.Fort(rules.Pve.Fort);
            int buildings = Bake.Run(layout, new Vec3(0f, 0f, 0f)).Units.Length, mats = rules.Materials.Length;
            const string landlord = "guest:landlord-0002";
            using (var zones = new EstateStore(TempFile("zones3.db"), rules.Materials))
            {
                zones.Claim(ColonyWorld.Of("Ganymede", 2), landlord);   // 产区按星球 + 编号存（TPL-R37）：先有一个产区，才有地方立堡垒
                Assert.Empty(EstateStore.State(zones.Get(landlord)).Layout.Parts);   // 新产区：没有堡垒（ARC-R320）
                zones.Change(landlord, z => { z.Layout = layout.ToText(); for (int m = 0; m < mats; m++) z.Materials[m] = 10; return true; });
                var health = new float[buildings]; for (int b = 0; b < buildings; b++) health[b] = b == 0 ? 0.5f : 1f;
                var spent = new float[mats]; spent[0] = 0.4f;
                var settled = new PveSettlement { Landlord = new int[mats], BuildingHealth = health };
                settled.Carried.Add(new PveCarry { Player = landlord, Materials = new int[mats], Coins = 0, Repair = spent });   // 修堡垒花的记在修的那个人名下（TPL-R35；原来是整局一份、从地主仓库扣）
                // 局内修了 0.4 份：不满一份，仓库不少，零头记着（ARC-R333）；损伤写回零件（ARC-R324）
                zones.Settle(landlord, layout.ToText(), settled);
                var z1 = zones.Get(landlord);
                Assert.Equal(10, z1.Materials[0]); Assert.Equal(0.4f, z1.RepairOwed[0], 4);
                var st = EstateStore.State(z1);
                Assert.Equal(health, ZoneRepair.PerBuilding(st.Layout, st.Health));
                // 再修 0.7 份：攒满一份，仓库少一份
                spent[0] = 0.7f;
                zones.Settle(landlord, layout.ToText(), settled);
                Assert.Equal(9, zones.Get(landlord).Materials[0]); Assert.Equal(0.1f, zones.Get(landlord).RepairOwed[0], 4);
                // 这一局期间堡垒被换过（开局时的蓝图对不上）：损伤不存
                zones.Change(landlord, z => { z.Health = ""; return true; });
                zones.Settle(landlord, "some other layout", settled);
                Assert.Equal("", zones.Get(landlord).Health);
                // 开了自动维修：结算完立刻修好（ARC-R330）
                zones.Change(landlord, z => { z.AutoRepair = true; return true; });
                spent[0] = 0f;
                zones.Settle(landlord, layout.ToText(), settled);
                Assert.Equal("", zones.Get(landlord).Health);
                // 不是谁的产区：只有背包入库
                var visitorBag = new int[mats]; visitorBag[0] = 3;
                settled.Carried.Add(new PveCarry { Player = "guest:visitor-0001", Materials = visitorBag });
                zones.Settle(null, null, settled);
                Assert.Equal(3, zones.Get("guest:visitor-0001").Materials[0]);   // 审查第四节：原来是 NotNull，Get 总是返回一份，测不到东西
                visitorBag[0] = 0;
                // 捡到的钱进各自的钱包；地上没捡、按规矩送给地主的进地主的钱包（ARC-R345）
                settled.Carried[1].Coins = 30; settled.LandlordCoins = 200;   // [0] 是上面加的地主那一条（修堡垒的账），[1] 是访客
                zones.Settle(landlord, layout.ToText(), settled);
                Assert.Equal(30, zones.Coins("guest:visitor-0001")); Assert.Equal(200, zones.Coins(landlord)); Assert.Equal(200, zones.Get(landlord).Coins);
            }
        }

        [Fact]
        public void TheExchangeSellsFromTheWarehouseBuysCheapestFirstAndTaxesTheSeller()
        {
            // ARC-R339、R340：挂单卖（素材从仓库进挂单）、从最低价的开始买、卖家所得扣税 15%、撤单退回
            using (var zones = new EstateStore(TempFile("zones-exchange.db"), new[] { "m0", "m1", "m2" }))
            {
                const string seller = "guest:seller-00001", cheap = "guest:seller-00002", buyer = "guest:buyer-000001";
                foreach (string who in new[] { seller, cheap, buyer }) zones.AddMaterials(who, new[] { 10, 0, 0 });   // 仓库跟人走：没有产区的人也有（TPL-R37）
                long dear = zones.Sell(seller, 0, 6, 20);
                zones.Sell(cheap, 0, 4, 10);
                Assert.Equal(4, zones.Get(seller).Materials[0]); Assert.Equal(2, zones.Book().Count);
                Assert.Throws<InvalidOperationException>(() => zones.Sell(seller, 0, 5, 20));   // 仓库里只剩 4 份
                Assert.Equal(2, zones.Book().Count);                                            // 没挂上
                Assert.Throws<ArgumentException>(() => zones.Sell(seller, 0, 1, 0));
                // 没钱：一份也买不到
                long cost; Assert.Equal(0, zones.Buy(buyer, 0, 5, out cost)); Assert.Equal(0, cost);
                zones.AddCoins(buyer, 70);
                // 70 块：先买完 10 块的 4 份，剩 30 只够 1 份 20 的
                Assert.Equal(5, zones.Buy(buyer, 0, 8, out cost)); Assert.Equal(60, cost);
                Assert.Equal(15, zones.Get(buyer).Materials[0]); Assert.Equal(10, zones.Coins(buyer));
                Assert.Equal(34, zones.Coins(cheap));    // 40 扣 15%
                Assert.Equal(17, zones.Coins(seller));   // 20 扣 15%
                var book = zones.Book(); Assert.Single(book); Assert.Equal(5, book[0].Count); Assert.Equal(dear, book[0].Id);
                // 撤单：剩下的回仓库；别人的单撤不了
                Assert.Throws<InvalidOperationException>(() => zones.Cancel(buyer, dear));
                zones.Cancel(seller, dear);
                Assert.Equal(9, zones.Get(seller).Materials[0]); Assert.Empty(zones.Book());
            }
        }

        [Fact]
        public void RepairingBuysWhatTheWarehouseLacksFromTheExchange()
        {
            // ARC-R339：素材不够修，就用玩家的货币去交易所买回来接着修；钱不够买齐，修到哪算哪（ARC-R335）
            var rules = MatchRuleSet.Create("pve-zone");
            var layout = Blueprints.Fort(rules.Pve.Fort);
            int mats = rules.Materials.Length;
            const string landlord = "guest:landlord-0003", market = "test:market";
            using (var zones = new EstateStore(TempFile("zones-buy-repair.db"), rules.Materials))
            {
                zones.Claim(ColonyWorld.Of("Ganymede", 3), landlord);
                var health = new float[layout.Parts.Length]; for (int i = 0; i < health.Length; i++) health[i] = 0.5f;
                zones.Change(landlord, z => { z.Layout = layout.ToText(); z.Health = EstateStore.HealthText(health); return true; });
                var need = ZoneRepair.Need(layout, health, rules);
                int total = 0; for (int m = 0; m < mats; m++) { int n = (int)Math.Ceiling(need[m] - 1e-4f); if (n > 0) { zones.SeedOrder(market, m, n, 10); total += n; } }
                Assert.True(total > 1);
                // 只看不押（STN-R135）：给的是一份抄件，改它不动仓库；对局押着的时候照样看得到
                zones.AddMaterials(landlord, new int[mats].Select((_, m) => m == 0 ? 3 : 0).ToArray());
                var seen = zones.Stock(landlord); Assert.Equal(3, seen[0]); Assert.Equal(mats, seen.Length); seen[0] = 99;
                var match = new object(); Assert.NotNull(zones.HoldWarehouse(landlord, match)); Assert.Equal(3, zones.Stock(landlord)[0]); WarehouseLocks.Release(landlord, match);
                zones.Change(landlord, z => { z.Materials[0] = 0; return true; });
                // 仓库是空的、也没钱：修不动
                zones.Change(landlord, z => zones.Repair(z));
                Assert.NotEqual("", zones.Get(landlord).Health);
                // 钱只够买一份：买回一份、修一部分
                zones.AddCoins(landlord, 10);
                zones.Change(landlord, z => zones.Repair(z));
                var part = zones.Get(landlord);
                Assert.Equal(0, part.Coins); Assert.NotEqual("", part.Health); Assert.Equal(8, zones.Coins(market));
                // 钱够了：缺的全买回来，修好；仓库里不多留
                zones.AddCoins(landlord, 10 * total);
                zones.Change(landlord, z => zones.Repair(z));
                var done = zones.Get(landlord);
                Assert.Equal("", done.Health); Assert.Empty(zones.Book());
                Assert.Equal(10, done.Coins);   // 一共买了 total 份，每份 10
                foreach (int have in done.Materials) Assert.InRange(have, 0, 1);
            }
        }

        [Fact]
        public void SavingABlueprintUnderTheSameNameReplacesTheOldOneAndOwnersCanDelete()
        {
            // ARC-R337
            using (var store = new BlueprintStore(TempFile("forts.db"), "fortress"))
            {
                bool added;
                Assert.Null(store.Add("00000000000000a1", "my-fortress", "guest:a", "one", DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Null(store.Add("00000000000000a2", "my-fortress", "guest:a", "two", DateTime.UtcNow, out added)); Assert.True(added);
                Assert.Single(store.ListOf("guest:a")); Assert.Null(store.Blueprint("00000000000000a1")); Assert.Equal("two", store.Blueprint("00000000000000a2"));
                Assert.Null(store.Add("00000000000000b1", "my-fortress", "guest:b", "theirs", DateTime.UtcNow, out added));   // 别人的同名不受影响
                Assert.NotNull(store.Delete("00000000000000a2", "guest:b"));   // 不是你的：删不了
                store.SetDraft("guest:a", "on the pad", DateTime.UtcNow);
                Assert.Null(store.Delete("00000000000000a2", "guest:a"));
                Assert.Equal("on the pad", store.Draft("guest:a"));   // 删的只是存着的那一份：拼装台上正拼着的还在（r615）
                Assert.NotNull(store.Delete("00000000000000a2", "guest:a"));   // 已经没有了：说一声，不算删成
                Assert.Empty(store.ListOf("guest:a")); Assert.Single(store.ListOf("guest:b"));
            }
        }

        [Fact]
        public void AnUnfinishedPveMatchThatEveryoneLeftSettlesNothing()
        {
            // ARC-R332：玩家主动开启的对局没打完、所有玩家都退出，产区回到开打之前（不结算：捡的、修的、打坏的都不算）
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.Animals.FirstSec=1000", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=1000", "Pve.HurricaneEverySec=1000" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            var host = new ArenaHost(rules, 0);
            int settled = 0; host.PveSettled = s => settled++;
            var left = new System.Collections.Generic.List<PveCarry>(); host.PveLeft = left.Add;
            double now = 0; var buf = new byte[64];
            int id = host.Connect(new Sink());
            host.SetSessionKey(id, "guest:0123456789abcdef");
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, new ClientCore().WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
            for (int k = 0; k < 5 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            // ARC-R364（用户 2026-12-14）：“没打完也能带走背包里的，包括钱。回滚建筑和花掉的素材”——退出的那一下把背包交出来，产区的结算仍然没有
            int q = host.Sim.SlotOf[host.GetSession(id).Entity];
            host.Sim.MaterialsOf[q][2] = 3; host.Sim.CoinsOf[q] = 20;
            host.Disconnect(id);
            Assert.Single(left); Assert.Equal("guest:0123456789abcdef", left[0].Player); Assert.Equal(3, left[0].Materials[2]); Assert.Equal(20, left[0].Coins);
            for (int k = 0; k < 50 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            Assert.Equal(0, settled); Assert.Single(left);
        }

        [Fact]
        public void APlayerWhoLeavesAfterThePveMatchEndedIsNotPaidTwice()
        {
            // 打完时在场的人在结算里拿过一次（ARC-R319）；之后才走，不再按“没打完就退出”给一次（ARC-R364）
            var p = MatchRuleSet.Create("pve-zone").Params;
            p.Landform = Landform.Plain; p.CivLevel = 1; p.Party = 1; p.Seed = 3;
            p.Tuning = new[] { "Pve.MatchSec=40", "Pve.Animals.FirstSec=1000", "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=1000", "Pve.HurricaneEverySec=1000", "Pve.RematchAfterSec=0" };
            var rules = MatchRuleSet.Create("pve-zone", p);
            var host = new ArenaHost(rules, 0);
            var settled = new System.Collections.Generic.List<PveSettlement>(); host.PveSettled = settled.Add;
            var left = new System.Collections.Generic.List<PveCarry>(); host.PveLeft = left.Add;
            double now = 0; var buf = new byte[64];
            int id = host.Connect(new Sink());
            host.SetSessionKey(id, "guest:0123456789abcdef");
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(MatchRuleSet.UnitRifle));
            host.Receive(id, buf, new ClientCore().WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
            for (int k = 0; k < 5 * rules.TickHz; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            int q = host.Sim.SlotOf[host.GetSession(id).Entity];
            host.Sim.CoinsOf[q] = 20;
            for (int k = 0; k < 50 * rules.TickHz && settled.Count == 0; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); }
            Assert.Single(settled); Assert.Single(settled[0].Carried); Assert.Equal(20, settled[0].Carried[0].Coins);
            host.Disconnect(id);
            Assert.Empty(left);
        }

        [Fact]
        public void PlacingInTheZoneTakesOnlyWhatTheWarehouseHasAndRefundsNegativePrices()
        {
            // ARC-R317 多退少补：不够扣就什么都不变，回每种差多少；负的价钱退回仓库
            using (var zones = new EstateStore(TempFile("zones2.db"), new[] { "m0", "m1", "m2" }))
            {
                const string who = "guest:0123456789abcdef";
                Assert.False(zones.Get(who).Slot.Valid);   // 还没有产区（TPL-R37）：只有一个空的仓库
                Assert.Throws<InvalidOperationException>(() => zones.Spend(who, new[] { 0, 0, 0 }, "", "fort-a"));   // 没有产区：没有地方落
                var slot = ColonyWorld.Of("Ganymede", 4);
                zones.Claim(slot, who, "fort-a");
                var z = zones.Get(who);
                Assert.Equal(slot, z.Slot); Assert.Equal(new[] { 0, 0, 0 }, z.Materials);
                Assert.Throws<InvalidOperationException>(() => zones.Claim(slot, who, "other")); Assert.Equal("fort-a", zones.Get(who).Layout);   // 已经有主人了：不覆盖
                zones.AddMaterials(who, new[] { 5, 1, 0 });
                Assert.Equal(new[] { 0, 2, 0 }, zones.Spend(who, new[] { 4, 3, 0 }, "fort-a", "fort-b"));
                Assert.Equal("fort-a", zones.Get(who).Layout); Assert.Equal(new[] { 5, 1, 0 }, zones.Get(who).Materials);
                Assert.Null(zones.Spend(who, new[] { 4, -2, 0 }, "fort-a", "fort-b"));
                Assert.Equal("fort-b", zones.Get(who).Layout); Assert.Equal(new[] { 1, 3, 0 }, zones.Get(who).Materials);
                Assert.Throws<InvalidOperationException>(() => zones.Spend(who, new[] { 0, 0, 0 }, "fort-a", "fort-c"));   // 价钱按的是换掉之前那一座
                // 局内维修不满一份的零头记着（ARC-R333），存得住、读得回
                Assert.Equal(new[] { 0f, 0f, 0f }, zones.Get(who).RepairOwed);
                zones.Change(who, z => { z.RepairOwed[1] = 0.375f; return true; });
                Assert.Equal(new[] { 0f, 0.375f, 0f }, zones.Get(who).RepairOwed);
            }
        }

    }
}
