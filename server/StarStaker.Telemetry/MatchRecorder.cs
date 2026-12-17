// 对局内的数据（TEL-10）：服务器旁听对局的事件流，一局（PvE）或一个回合（PvP）结束时写出汇总。
// 只读模拟的状态，不改它；记什么字段见 Schema.cs。
using System;
using System.Security.Cryptography;
using System.Text;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.Telemetry
{
    public sealed class MatchRecorder : IEventSink
    {
        readonly ArenaHost host;
        readonly Recorder rec;
        readonly Func<int, long> accountOf;   // 实体编号 → 账号编号；机器人玩家、怪物返回 0
        readonly string gameVersion, group;
        /// <summary>首领血量曲线每隔多少秒记一个点。</summary>
        public float BossSampleSec = 30f;
        /// <summary>战术小队里运输船的耐久曲线每隔多少秒记一个点。</summary>
        public float ShipSampleSec = 30f;
        int nextShipSample; int[] factionKills = new int[0], robotsLostBy = new int[0], robotsKilledByPlayers = new int[0];

        RecordContext ctx;
        readonly float[] dealt, taken; readonly int[] hits, kills, deaths, staggers, appearTick, grade;
        int startTick, nextBossSample;
        // 词条与套装效果的表现是模拟里一直累加的量：一局（一个回合）开始时记下当时的数，结束时写差值
        EffectTally[][] effectBase; float[] regenBase, flaskHealBase; int[] usesBase, flaskUseBase;
        float bossSpawn, bossFirstHit, bossDead;
        int elitesKilled, robotsLost, pods, beacons, animalsAppeared, animalsCaptured, displacedPlayers, displacedOthers, playerDeaths, roundKills;
        bool running;

        public MatchRecorder(ArenaHost host, Recorder rec, string gameVersion, string group, Func<int, long> accountOf)
        {
            this.host = host; this.rec = rec; this.gameVersion = gameVersion; this.group = group; this.accountOf = accountOf;
            int n = host.Sim.E.Length;
            dealt = new float[n]; taken = new float[n]; hits = new int[n]; kills = new int[n]; deaths = new int[n]; staggers = new int[n]; appearTick = new int[n]; grade = new int[n];
            Begin(host.Sim.Tick);
            running = !host.Rules.Pve.Active; // PvP：回合一直在跑；PvE：等开战
        }

        /// <summary>参数版本（TEL-02）：规则集名字加数值覆盖表的指纹。同样的参数得到同样的编号。</summary>
        public static string TuningId(MatchRuleSet rules)
        {
            using (var sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(rules.Name + "\n" + string.Join(";", rules.Tuning)));
                var sb = new StringBuilder();
                for (int k = 0; k < 6; k++) sb.Append(h[k].ToString("x2"));
                return sb.ToString();
            }
        }

        void Begin(int tick)
        {
            var r = host.Rules;
            ctx = new RecordContext { GameVersion = gameVersion, Protocol = Proto.Version, RuleSet = r.Name, TuningId = TuningId(r), Tuning = string.Join(";", r.Tuning), Group = group, MatchId = Guid.NewGuid().ToString("N") };
            Array.Clear(dealt, 0, dealt.Length); Array.Clear(taken, 0, taken.Length); Array.Clear(hits, 0, hits.Length); Array.Clear(kills, 0, kills.Length);
            Array.Clear(deaths, 0, deaths.Length); Array.Clear(staggers, 0, staggers.Length);
            for (int i = 0; i < appearTick.Length; i++) appearTick[i] = -1;
            startTick = tick; nextBossSample = 0;
            nextShipSample = 0; factionKills = new int[r.Factions.Length]; robotsLostBy = new int[r.Factions.Length]; robotsKilledByPlayers = new int[r.Factions.Length];
            SnapshotPerf();
            bossSpawn = bossFirstHit = bossDead = -1f;
            elitesKilled = robotsLost = pods = beacons = animalsAppeared = animalsCaptured = displacedPlayers = displacedOthers = playerDeaths = roundKills = 0;
        }

        void SnapshotPerf()
        {
            var sim = host.Sim;
            if (!sim.GrowthOn) return;
            int slots = sim.Effects.Length;
            if (effectBase == null) { effectBase = new EffectTally[slots][]; for (int q = 0; q < slots; q++) { effectBase[q] = new EffectTally[32]; for (int b = 0; b < 32; b++) effectBase[q][b] = new EffectTally(); } regenBase = new float[slots]; usesBase = new int[slots]; flaskHealBase = new float[slots]; flaskUseBase = new int[slots]; }
            for (int q = 0; q < slots; q++)
            {
                for (int b = 0; b < 32; b++) { var from = sim.Effects[q][b]; var to = effectBase[q][b]; to.Uses = from.Uses; to.Dealt = from.Dealt; to.Blocked = from.Blocked; to.Special = from.Special; }
                regenBase[q] = sim.Regenerated[q]; usesBase[q] = sim.SecondaryUses[q]; flaskHealBase[q] = sim.FlaskHealed[q]; flaskUseBase[q] = sim.FlaskUses[q];
            }
        }

        static readonly string[] SecondaryNames = { "mine", "smoke", "eye", "barrier", "station" };

        /// <summary>一名玩家的装备与套装效果在这一局（这一回合）里的表现（EQP-26）。</summary>
        void Loadouts(int i, string mode, int tick, bool won)
        {
            var sim = host.Sim; var rules = host.Rules;
            int q = sim.SlotOf[i];
            if (!sim.GrowthOn || q < 0) return;
            string unit = rules.Units[sim.E[i].Unit].Name, secondary = sim.SecKind[q] < 0 ? "none" : SecondaryNames[sim.SecKind[q]];
            int setA = 0, setB = 0;
            foreach (var row in rules.Growth.Sets)
                if ((int)row.Kind == sim.SecKind[q] && (sim.SecTraits[q] & row.Trait) != 0) { if (row.Set == 0) setA = Math.Max(setA, row.Pieces); else setB = Math.Max(setB, row.Pieces); }
            var r = new Record("match.loadout") { Account = accountOf(i) };
            r.Set("mode", mode).Set("unit", unit).Set("secondary", secondary).Set("set_a", setA).Set("set_b", setB).Set("loadout", sim.Worn[q] != null ? sim.Worn[q].ToString() : "")
             .Set("attr_speed", (int)sim.Attrs[q][Attr.Speed]).Set("attr_shield", (int)sim.Attrs[q][Attr.Shield]).Set("attr_regen", (int)sim.Attrs[q][Attr.Regen])
             .Set("attr_charge_speed", (int)sim.Attrs[q][Attr.ChargeSpeed]).Set("attr_charge_count", (int)sim.Attrs[q][Attr.ChargeCount]).Set("attr_flight", (int)sim.E[i].M.Flight)
             .Set("rog_range", (int)sim.RogMain[q][Rog.Range]).Set("rog_speed", (int)sim.RogMain[q][Rog.Speed]).Set("rog_track", (int)sim.RogMain[q][Rog.Track])
             .Set("seconds", Sec(tick)).Set("kills", kills[i]).Set("deaths", deaths[i]).Set("damage_dealt", dealt[i]).Set("damage_taken", taken[i])
             .Set("regenerated", sim.Regenerated[q] - regenBase[q]).Set("secondary_uses", sim.SecondaryUses[q] - usesBase[q])
             .Set("cross_trait", sim.CrossDonor[q] == MainWeapon.None ? -1 : sim.CrossTrait[q]).Set("cross_uses", sim.CrossUses[q]).Set("cross_dealt", sim.CrossDealt[q])
             .Set("six_shrink", sim.SixUses[q][0]).Set("six_images", sim.SixUses[q][1]).Set("six_duel", sim.SixUses[q][2]).Set("six_mark", sim.SixUses[q][3]).Set("headshots", sim.E[i].Headshots)
             .Set("flask_uses", sim.FlaskUses[q] - flaskUseBase[q]).Set("flask_healed", sim.FlaskHealed[q] - flaskHealBase[q]).Set("flask_left", (int)sim.E[i].M.FlaskCharges).Set("won", won);
            Write(r);
            foreach (var row in rules.Growth.Sets)
            {
                if ((int)row.Kind != sim.SecKind[q] || (sim.SecTraits[q] & row.Trait) == 0) continue;
                int bit = 0; for (uint v = (uint)row.Trait; v > 1; v >>= 1) bit++;
                EffectTally now = sim.Effects[q][bit], was = effectBase[q][bit];
                var e = new Record("match.set_effect") { Account = accountOf(i) };
                e.Set("mode", mode).Set("unit", unit).Set("secondary", secondary).Set("set_a", setA).Set("set_b", setB).Set("effect", row.Name)
                 .Set("uses", now.Uses - was.Uses).Set("damage_dealt", now.Dealt - was.Dealt).Set("damage_blocked", now.Blocked - was.Blocked).Set("special", now.Special - was.Special).Set("measure", row.Measure);
                Write(e);
            }
        }

        float Sec(int tick) { return (tick - startTick) / (float)host.Rules.TickHz; }
        bool Valid(int e) { return e >= 0 && e < dealt.Length; }
        void Write(Record r) { rec.Add(ctx, r, Schema.Source.Server); }

        public void OnEvent(in MatchEvent e)
        {
            var sim = host.Sim; var rules = host.Rules;
            bool pve = rules.Pve.Active;
            switch (e.Type)
            {
                case MatchEventType.PvePhase:
                    if (e.A == (int)PvePhase.Swarm && !running) { Begin(e.Tick); running = true; }
                    if (e.A == (int)PvePhase.Boss && bossSpawn < 0f) bossSpawn = Sec(e.Tick);
                    break;
                case MatchEventType.RoundStart:
                    if (!pve) { EndRound(e.Tick, e.A - 1); Begin(e.Tick); }
                    break;
                case MatchEventType.Left:
                    // PvP 里中途离开的人（自己退出，或回合结束时连续金边被请出场）：当场写下他的记录。
                    // 不写的话，回合结束时他已经不在场，这一回合的数据就丢了——丢的恰好是连续两回合第一名的人
                    if (!pve && running && Valid(e.A) && e.Tick > startTick)
                    {
                        Player(e.A, e.Tick, !rules.Squad.Active ? "pvp" : rules.Squad.HasFlag ? "squad" : "dualship", -1, true);
                        kills[e.A] = deaths[e.A] = hits[e.A] = staggers[e.A] = 0; dealt[e.A] = taken[e.A] = 0f; // 这个座位接下来可能换人
                    }
                    break;
                case MatchEventType.Hit:
                    if (!running || e.V <= 0f) break;
                    if (Valid(e.A)) { dealt[e.A] += e.V; hits[e.A]++; }
                    if (Valid(e.B)) taken[e.B] += e.V;
                    if (pve && sim.IsBoss(e.B) && bossFirstHit < 0f) bossFirstHit = Sec(e.Tick);
                    break;
                case MatchEventType.Stagger:
                    if (running && e.V > 0f && Valid(e.B)) staggers[e.B]++;
                    break;
                case MatchEventType.Kill:
                    if (!running || !Valid(e.B)) break;
                    if (Valid(e.A)) kills[e.A]++;
                    deaths[e.B]++; roundKills++;
                    if (rules.Squad.Active && sim.E[e.B].Kind == EntityKind.Player && Valid(e.A) && (uint)sim.E[e.A].Faction < (uint)factionKills.Length) factionKills[sim.E[e.A].Faction]++;
                    if (rules.Squad.Active && sim.E[e.B].Kind == EntityKind.Robot && (uint)sim.E[e.B].Faction < (uint)robotsLostBy.Length)
                    {
                        // 双船：每方损失的机器人；其中被对方玩家亲手击杀的（每台给击杀者 ItemsPerRobotKill 个升级道具，DSH-05）
                        robotsLostBy[sim.E[e.B].Faction]++;
                        if (Valid(e.A) && sim.E[e.A].Kind == EntityKind.Player && sim.E[e.A].Faction != sim.E[e.B].Faction) robotsKilledByPlayers[sim.E[e.A].Faction]++;
                    }
                    if (sim.E[e.B].Kind == EntityKind.Player) playerDeaths++;
                    if (sim.E[e.B].Kind == EntityKind.Robot) robotsLost++;
                    if (pve && sim.E[e.B].Unit == rules.Pve.NativeElite) elitesKilled++;
                    if (pve && sim.IsBoss(e.B) && sim.BossesAlive == 0) bossDead = Sec(e.Tick); // 首领小队：最后一只倒下才算
                    break;
                case MatchEventType.FortBuildingDestroyed:
                    Write(new Record("pve.octant").Set("octant", e.B).Set("second", Sec(e.Tick)));
                    break;
                case MatchEventType.PartBroken:
                case MatchEventType.PartSevered:
                {
                    var unit = rules.Units[sim.E[e.B].Unit];
                    var r = new Record("pve.part") { Account = Valid(e.A) ? accountOf(e.A) : 0 };
                    r.Set("unit", unit.Name).Set("part", unit.Parts[e.C].Name).Set("stage", e.Type == MatchEventType.PartSevered ? "severed" : "broken").Set("second", Sec(e.Tick))
                     .Set("weapon", Valid(e.A) ? rules.Weapons[rules.Units[sim.E[e.A].Unit].Weapon].Name : "");
                    Write(r);
                    break;
                }
                case MatchEventType.ZoneEvent:
                    if (running) Write(new Record("pve.zone_event").Set("event", ((ZoneEvent)e.A).ToString()).Set("stage", ((ZoneStage)e.B).ToString()).Set("second", Sec(e.Tick)));
                    break;
                case MatchEventType.Displaced:
                    if (Valid(e.A) && sim.E[e.A].Kind == EntityKind.Player) displacedPlayers++; else displacedOthers++;
                    break;
                case MatchEventType.AnimalAppeared:
                    if (Valid(e.A)) { appearTick[e.A] = e.Tick; grade[e.A] = e.B; animalsAppeared++; }
                    break;
                case MatchEventType.AnimalCaptured:
                    animalsCaptured++;
                    if (Valid(e.B) && appearTick[e.B] >= 0)
                    {
                        Write(new Record("animal") { Account = Valid(e.A) ? accountOf(e.A) : 0 }.Set("grade", e.C).Set("result", "captured").Set("seconds", (e.Tick - appearTick[e.B]) / (float)rules.TickHz));
                        appearTick[e.B] = -1;
                    }
                    break;
                case MatchEventType.AnimalLeft:
                    if (Valid(e.A) && appearTick[e.A] >= 0)
                    {
                        Write(new Record("animal").Set("grade", grade[e.A]).Set("result", "left").Set("seconds", (e.Tick - appearTick[e.A]) / (float)rules.TickHz));
                        appearTick[e.A] = -1;
                    }
                    break;
                case MatchEventType.MaterialDrop:
                    // 怪物或首领的部位掉了一份素材（D：255 是打死怪物掉的，否则是部位的序号）
                    Write(new Record("loot.drop").Set("kind", "material").Set("item", rules.Materials[(int)e.C]).Set("rarity", (int)rules.MaterialRarity[(int)e.C]).Set("count", 1)
                        .Set("source", e.D == 255 ? "monster" : "part").Set("second", Sec(e.Tick)));
                    break;
                case MatchEventType.LootDropped:
                    if (e.B == Pickup.Coins) // 一堆钱（ARC-R345）：精英、首领倒下时掉的，没有另外的事件，就记在这里
                        Write(Loot(new Record("loot.drop"), e.B, 0).Set("count", (int)e.C).Set("source", "monster").Set("second", Sec(e.Tick)));
                    else if (Valid(e.A)) // 玩家扔的；怪物掉的素材在 MaterialDrop 里已经记了
                    {
                        var r = new Record("loot.drop") { Account = accountOf(e.A) };
                        Loot(r, e.B, (int)e.C).Set("source", "player").Set("second", Sec(e.Tick));
                        if (e.B == Pickup.Gear) r.Set("count", 1);
                        Write(r);
                    }
                    break;
                case MatchEventType.LootTaken:
                {
                    var r = new Record("loot.pickup") { Account = Valid(e.A) ? accountOf(e.A) : 0 };
                    // 素材：C 是份数，哪一种在 B 里；装备：C 是清单里的序号；一堆钱：C 是数额（ARC-R345）
                    Loot(r, e.B, e.B == Pickup.Gear ? (int)e.C : e.B - Pickup.MaterialBase).Set("count", e.B == Pickup.Gear ? 1 : (int)e.C).Set("second", Sec(e.Tick));
                    Write(r);
                    break;
                }
                case MatchEventType.LootRefused:
                    Write(new Record("loot.refused") { Account = Valid(e.A) ? accountOf(e.A) : 0 }.Set("kind", e.B == Pickup.Gear ? "gear" : "material").Set("reason", ((LootRefusal)e.C).ToString()).Set("second", Sec(e.Tick)));
                    break;
                case MatchEventType.LootSettled:
                    Write(new Record("loot.settled").Set("result", e.A != 0 ? "landlord" : "vanished").Set("gear", (int)e.B).Set("materials", (int)e.C).Set("materials_lost", sim.MaterialsLost).Set("second", Sec(e.Tick)));
                    break;
                case MatchEventType.PodLanded: pods++; break;
                case MatchEventType.BeaconPlaced: beacons++; break;
                case MatchEventType.MatchEnd:
                    if (pve && running) { EndPve(e.Tick, (PvePhase)e.B); running = false; }
                    else if (rules.Squad.Active && running) { EndSquad(e.Tick, e.A, (WinReason)e.B); running = false; }
                    break;
                case MatchEventType.Showdown:
                    if (running) Write(new Record("squad.showdown").Set("second", Sec(e.Tick)));
                    break;
            }
        }

        /// <summary>每个服务器 tick 调一次（在宿主的 Tick 之后）：按间隔记首领的血量。</summary>
        public void AfterTick()
        {
            var sim = host.Sim;
            if (host.Rules.Squad.Active) { SquadTick(); return; }
            if (!running || !host.Rules.Pve.Active || sim.BossEntity < 0 || sim.BossesAlive == 0) return;
            if (sim.Tick < nextBossSample) return;
            nextBossSample = sim.Tick + (int)(BossSampleSec * host.Rules.TickHz);
            Write(new Record("pve.boss_health").Set("second", Sec(sim.Tick)).Set("left_01", sim.BossLeft01));
        }

        void Players(int tick, string mode, int winner)
        {
            var sim = host.Sim;
            for (int i = 0; i < sim.E.Length; i++)
                if (sim.E[i].Kind == EntityKind.Player && sim.E[i].Deployed) Player(i, tick, mode, winner, false);
        }

        /// <summary>一名玩家这一局（PvP 是这一回合）的记录。left：他是中途离开的（自己退出，或连续金边被请出场），记录写在离开的那一刻。</summary>
        void Player(int i, int tick, string mode, int winner, bool left)
        {
            var sim = host.Sim;
            var r = new Record("match.player") { Account = accountOf(i) };
            r.Set("mode", mode).Set("unit", host.Rules.Units[sim.E[i].Unit].Name).Set("seconds", Sec(tick)).Set("kills", kills[i]).Set("deaths", deaths[i])
             .Set("damage_dealt", dealt[i]).Set("damage_taken", taken[i]).Set("hits", hits[i]).Set("staggers_taken", staggers[i]).Set("won", winner >= 0 && sim.E[i].Faction == winner).Set("left", left);
            Write(r);
            Loadouts(i, mode, tick, winner >= 0 && sim.E[i].Faction == winner);
            Held(i, mode);
        }

        /// <summary>把“这是哪一样东西”写进一条掉落记录：dim 是 Pickup.Dim，index 是素材序号或装备清单里的序号。</summary>
        Record Loot(Record r, int dim, int index)
        {
            var rules = host.Rules;
            if (dim == Pickup.Coins) return r.Set("kind", "coins");   // 钱没有“哪一样”：数额在 count 里
            if (!Pickup.IsMaterialDim(dim) && dim != Pickup.Gear) throw new ArgumentException("loot of kind " + dim + " is neither gear, a material nor coins");
            if (dim == Pickup.Gear) return r.Set("kind", "gear").Set("item", rules.Equip.Catalogue[index]).Set("rarity", (int)rules.Equip.GearRarity(index));
            return r.Set("kind", "material").Set("item", rules.Materials[index]).Set("rarity", (int)rules.MaterialRarity[index]);
        }

        /// <summary>这名玩家此刻背包里的每一样（素材，和这一局捡到的装备）各一条。</summary>
        void Held(int i, string mode)
        {
            var sim = host.Sim;
            int q = sim.SlotOf[i];
            if (!sim.GrowthOn || q < 0) return;
            for (int m = 0; m < sim.MaterialsOf[q].Length; m++)
                if (sim.MaterialsOf[q][m] > 0) Write(Loot(new Record("loot.held") { Account = accountOf(i) }.Set("mode", mode), Pickup.MaterialBase, m).Set("count", (int)sim.MaterialsOf[q][m]));
            for (int k = 0; k < sim.Pack[q].Length; k++)
                if (sim.Pack[q][k] > 0) Write(Loot(new Record("loot.held") { Account = accountOf(i) }.Set("mode", mode), Pickup.Gear, k).Set("count", sim.Pack[q][k]));
        }

        void EndPve(int tick, PvePhase outcome)
        {
            var sim = host.Sim; var rules = host.Rules;
            float fort = 0f, full = 0f;   // 守方的堡垒还剩几成：只算守方玩家的建筑（土著的另算，TPL-R58）
            for (int k = 0; k < sim.Terrain.FortBuildings; k++) { if (sim.Terrain.FortBuildingIsNative(k)) continue; full += sim.FortBuildingFull(k); var o = sim.E[sim.FortBuildingEntity(k)]; if (o.Alive) fort += o.Shield; }
            var r = new Record("pve.match");
            r.Set("landform", rules.Landform.ToString()).Set("civ", rules.Pve.CivLevel).Set("party", rules.Pve.Party).Set("outcome", outcome.ToString()).Set("seconds", Sec(tick))
             .Set("octants_lost", sim.FortBuildingsLost).Set("fort_left_01", full > 0f ? fort / full : 0f /* 没有堡垒的对局（占领无主产区）：0 除以 0 不是数，记录时报错把房间关了（r391 在 Unity 里船被打掉时看到） */).Set("monsters_killed", sim.NativeKills).Set("elites_spawned", sim.ElitesSpawned).Set("elites_killed", elitesKilled)
             .Set("boss_spawn_s", bossSpawn).Set("boss_first_hit_s", bossFirstHit).Set("boss_dead_s", bossDead)
             .Set("boss_left_01", bossSpawn < 0f ? 1f : bossDead >= 0f ? 0f : sim.BossLeft01).Set("bosses", sim.BossCount)
             .Set("parts_broken", sim.PartsBroken).Set("parts_severed", sim.PartsSevered).Set("pods_landed", pods).Set("robots_lost", robotsLost).Set("beacons", beacons)
             .Set("animals_appeared", animalsAppeared).Set("animals_captured", animalsCaptured).Set("displaced_players", displacedPlayers).Set("displaced_others", displacedOthers).Set("player_deaths", playerDeaths);
            Write(r);
            Players(tick, "pve", sim.Winner);
        }

        /// <summary>战术小队每个 tick：再来一局之后重新开始记；按间隔记双方运输船的耐久。</summary>
        void SquadTick()
        {
            var sim = host.Sim;
            if (!running)
            {
                if (sim.Ended) return;
                Begin(sim.Tick); running = true; // 上一局结束、服务器换了新的一局
            }
            if (sim.SquadTick == 0 || sim.Tick < nextShipSample) return; // 钟还没开始走（没有人上场）
            nextShipSample = sim.Tick + (int)(ShipSampleSec * host.Rules.TickHz);
            for (int f = 0; f < sim.ShipEntity.Length; f++)
                if (sim.ShipEntity[f] >= 0) Write(new Record("squad.ship_health").Set("side", f).Set("second", sim.SquadTick / (float)host.Rules.TickHz).Set("left_01", ShipLeft(f)));
        }

        float ShipLeft(int f) { var sim = host.Sim; int e = sim.ShipEntity[f]; return e >= 0 && sim.E[e].Alive ? sim.E[e].Shield / sim.MaxShieldOf(e) : 0f; }

        /// <summary>一局战术小队结束：胜方、胜利方式、时长、双方的船与占旗、双方的击杀；再写每名玩家的记录。只支持两方。</summary>
        void EndSquad(int tick, int winner, WinReason why)
        {
            var sim = host.Sim; int hz = host.Rules.TickHz;
            if (sim.ShipEntity.Length != 2) throw new InvalidOperationException("squad.match records two sides; this match has " + sim.ShipEntity.Length);
            Write(new Record("squad.match").Set("winner", winner).Set("reason", why.ToString()).Set("seconds", sim.SquadTick / (float)hz).Set("showdown", sim.Showdown)
                .Set("ship_left_01_0", ShipLeft(0)).Set("ship_left_01_1", ShipLeft(1)).Set("flag_s_0", sim.FlagHeldTicks[0] / hz).Set("flag_s_1", sim.FlagHeldTicks[1] / hz)
                .Set("kills_0", factionKills[0]).Set("kills_1", factionKills[1])
                .Set("robots_lost_0", robotsLostBy[0]).Set("robots_lost_1", robotsLostBy[1])
                .Set("items_earned_0", robotsKilledByPlayers[0] * host.Rules.Squad.ItemsPerRobotKill).Set("items_earned_1", robotsKilledByPlayers[1] * host.Rules.Squad.ItemsPerRobotKill));
            Players(tick, host.Rules.Squad.HasFlag ? "squad" : "dualship", winner);
        }

        void EndRound(int tick, int round)
        {
            if (round < 1 || tick <= startTick) return;
            var sim = host.Sim;
            int players = 0;
            for (int i = 0; i < sim.E.Length; i++) if (sim.E[i].Kind == EntityKind.Player && sim.E[i].Deployed) players++;
            if (players == 0) return;
            Write(new Record("pvp.round").Set("round", round).Set("seconds", Sec(tick)).Set("players", players).Set("kills", roundKills));
            Players(tick, "pvp", -1);
        }
    }
}
