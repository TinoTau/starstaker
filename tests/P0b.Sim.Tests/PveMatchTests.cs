using System;
using System.Collections.Generic;
using StarStaker.NetBench;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 主动 PvE 对局（V0.26.9，核心重构第 5 步）：对局的节奏与三种结局、堡垒的八个象限、文明等级的行为、机器人的生产与运兵舱、
    /// 能源动物、地貌的招牌事件、首领的可破坏部位、联网与确定性。
    /// 用的都是真实的规则集 pve-zone（768 米、生成出来的地图）；为了让测试短，个别测试在开局前把时间类的数值调小，数值本身的默认值另有断言。
    /// </summary>
    public class PveMatchTests
    {
        const int Rifle = MatchRuleSet.UnitRifle, Sword = MatchRuleSet.UnitSword, Hammer = MatchRuleSet.UnitHammer;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public int Count(MatchEventType t) { int n = 0; foreach (var e in All) if (e.Type == t) n++; return n; }
            public List<MatchEvent> Of(MatchEventType t) { var l = new List<MatchEvent>(); foreach (var e in All) if (e.Type == t) l.Add(e); return l; }
        }

        static MatchRuleSet Pve(Landform lf, int civ, int seed = 1, int party = 1)
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = seed, Landform = lf, TerrainSeed = 1, CivLevel = civ, Party = civ > 0 ? party : 0, DynamicJoin = true, LagCompMaxMs = 350f });
        }

        /// <summary>不刷小怪、不出能源动物、不生产机器人、精英与首领远在测试时长之外：只留测试自己摆上去的单位。</summary>
        /// <summary>一个象限的满耐久（规则集里的默认值）。测试里凡是说到象限耐久都用它，调数值时不必改测试。</summary>
        static readonly float WallFull = MatchRuleSet.Create("pve-zone").Units[MatchRuleSet.UnitFortBuilding].MaxShield;
        /// <summary>精英的满血量（规则集里的默认值，PVE-90 改过一次）：同样不在测试里写死。</summary>
        static readonly float EliteFull = MatchRuleSet.Create("pve-zone").Units[MatchRuleSet.UnitNativeElite].MaxShield;

        static MatchRuleSet Quiet(MatchRuleSet r)
        {
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f;
            r.Pve.Animals.FirstSec = 1e6f;
            r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f;
            r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.Fort.WeaponsFire = false; // 堡垒上的攻击组件不开火：这些测试各看一件事，由 FortWeapons… 那一条专门测它（原来是把占位炮台的伤害设成 0，ARC-R298）
            return r;
        }

        [Theory]
        [InlineData(3, false)]
        [InlineData(4, true)]
        public void ElitesAndTheChiefCarrySecondariesFromCivilisationFourAndGruntsNever(int civ, bool carries)
        {
            // PVE-107：“土著小怪不带副武器，精英怪和boss在4级文明以后开始带副武器”；套装随机并搭配这种副武器（EQP-09）
            var r = Pve(Landform.Plain, civ);
            r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.EliteEverySec = 5f; r.Pve.MatchSec = 200f; r.Pve.BossLastSec = 150f;
            r.Pve.Fort.WeaponsFire = false;
            Log log; var s = Start(r, out log);
            s.Step();
            // 玩家站到堡垒外面的空地上（在墙里面精英看不见他，只会去拆墙），并且打不死
            var fc = s.Terrain.FortCentre; Put(s, 0, fc.X + s.Terrain.FortHalf + 12f, fc.Z);
            int elites = 0, armed = 0, kinds = 0;
            for (int k = 0; k < 30 * 120; k++)
            {
                s.E[0].Shield = s.MaxShieldOf(0);
                // 每秒站到一只精英跟前（它们多半在堡垒另一侧拆墙，看不见人就不会用副武器）
                if (k % 30 == 0) for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Monster && s.E[i].Unit == r.Pve.NativeElite) { Put(s, 0, s.E[i].M.Pos.X + 6f, s.E[i].M.Pos.Z); break; }
                s.Step();
                for (int i = 0; i < s.Count; i++)
                {
                    if (!s.E[i].Alive || s.E[i].Kind != EntityKind.Monster) continue;
                    bool big = s.E[i].Unit == r.Pve.NativeElite || s.E[i].Unit == r.Pve.NativeBoss;
                    if (!big) { Assert.True(s.NpcSecKind[i] < 0, "a grunt carries a secondary"); continue; }
                    elites++;
                    if (s.NpcSecKind[i] >= 0) { armed++; kinds |= 1 << s.NpcSecKind[i]; }
                }
            }
            Assert.True(elites > 0);
            int used = 0;
            foreach (var e in log.Of(MatchEventType.SecondaryUsed)) if (s.E[e.A].Kind == EntityKind.Monster) used++;
            if (!carries) { Assert.Equal(0, armed); Assert.Equal(0, used); return; }
            Assert.Equal(elites, armed);
            Assert.True((kinds & (kinds - 1)) != 0, "every elite drew the same secondary");
            Assert.True((kinds & (1 << (int)SecondaryKind.Eye)) != 0, "no elite ever drew the true eye");   // 用户 2026-12-11：“精英真眼加回去”
            Assert.Equal(0, kinds & (1 << (int)SecondaryKind.Station));                                      // 能量站土著还用不了
            Assert.True(used > 0, "no elite or chief ever used its secondary");
        }

        static Simulation Start(MatchRuleSet r, out Log log, params int[] playerUnits)
        {
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            if (playerUnits.Length == 0) playerUnits = new[] { Rifle };
            foreach (int u in playerUnits) Assert.True(s.JoinPlayer(0, u) >= 0);
            return s;
        }

        static void Put(Simulation s, int e, float x, float z, float liftY = 0f)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z) + liftY; s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }

        /// <summary>把一个还没上场的土著名额换成 unit，放到 (x,z)。hold：让它一直硬直着不动（只当靶子）。</summary>
        static int Native(Simulation s, int unit, float x, float z, bool hold = false)
        {
            for (int i = 0; i < s.BossEntity; i++)
            {
                if (s.E[i].Kind != EntityKind.Monster || s.E[i].Faction != s.Rules.WildFaction || s.E[i].Alive) continue;
                s.E[i].Unit = (short)unit; s.E[i].Shield = s.Rules.Units[unit].MaxShield; s.E[i].Target = -1; s.E[i].SiegeBuilding = -1;
                Put(s, i, x, z);
                if (hold) s.E[i].M.StaggerLeft = 1000000;
                return i;
            }
            throw new InvalidOperationException("no free native slot");
        }

        static int Boss(Simulation s, float x, float z, bool hold)
        {
            int b = s.BossEntity;
            Put(s, b, x, z);
            s.E[b].M.Facing = 0f;
            if (hold) s.E[b].M.StaggerLeft = 1000000;
            return b;
        }

        /// <summary>一台机器人放到 (x,z)，维修指令：不索敌、不走动。</summary>
        static int Robot(Simulation s, int k, float x, float z)
        {
            int i = s.Pods[0].First + k;
            Put(s, i, x, z);
            s.E[i].Order = RobotOrderKind.Repair; s.E[i].OrderPos = new Vec2(x, z);
            return i;
        }

        static void Run(Simulation s, double seconds, Action each = null)
        {
            int n = (int)Math.Round(seconds * s.Rules.TickHz);
            for (int k = 0; k < n; k++) { s.Step(); if (each != null) each(); }
        }

        static uint seq = 1;
        static void Press(Simulation s, int e, float aim, byte buttons, int ticks, float pitch = float.NaN)
        {
            for (int k = 0; k < ticks; k++)
            {
                var c = InputCmd.From(new Vec2(0, 0), aim, buttons);
                if (!float.IsNaN(pitch)) c = c.WithVertical(0f, pitch, false);
                s.SubmitInput(e, c, seq++, 0, -1f);
                s.Step();
            }
        }

        /// <summary>全部建筑满耐久时的合计：与 FortTotal 用同一种加法（一栋一栋加），这样除不尽的每栋耐久（总耐久 ÷ 6）加起来也逐位相同。</summary>
        static float FortFull(Simulation s)
        {
            float sum = 0f;
            for (int k = 0; k < s.Terrain.FortBuildings; k++) sum += WallFull;
            return sum;
        }

        static float FortTotal(Simulation s)
        {
            float sum = 0f;
            for (int k = 0; k < s.Terrain.FortBuildings; k++) sum += s.E[s.FortBuildingEntity(k)].Shield;
            return sum;
        }

        static WeaponDef W(Simulation s, int weapon) { return s.Rules.Weapons[weapon]; }

        // ------------------------------------------------------------------ 规则集

        [Fact]
        public void PlaceholderNumbersAreTheOnesTheOwnerHasSeenAndAllLiveInTheRuleSet()
        {
            var r = Pve(Landform.Plain, 1);
            Assert.Equal(900f, r.Pve.MatchSec); Assert.Equal(180f, r.Pve.EliteEverySec); Assert.Equal(180f, r.Pve.BossLastSec);
            Assert.Equal(1.5f, r.Pve.SpawnBasePerSec); Assert.Equal(1.2f, r.Pve.SpawnRampPerMin); Assert.Equal(320, r.Pve.MaxMonsters);
            Assert.Equal(20, r.Pods.TotalUnits); Assert.Equal(8f, r.Pods.ProduceEverySec); /* PVE-76 */ Assert.Equal(10, r.Pods.PodSize); Assert.Equal(3f, r.Pods.DropDelaySec);
            Assert.Equal(4, r.Factions[0].Players); Assert.Equal(768f, r.ArenaSize);
            // 象限耐久：20 只小怪（每秒 5）围攻 20 秒打掉一个（PVE-08）
            var claw = r.Weapons[r.Units[r.Pve.NativeGrunt].Weapon];
            // PVE-08、PVE-70 定的是“20 只小怪 20 秒拆掉一个象限”（8000）。总耐久保持八个象限之和（ARC-R46），平均到四栋外墙（ARC-R44）：每栋 16000，20 只小怪 40 秒
            Assert.Equal(8 * 20 * 20f * claw.Damage / claw.CooldownSec, r.Pve.FortHealth);
            // 用户 2026-12-12 06:57：现有 PvE 堡垒里放一座能源设施、一座机器人车间，所以是六栋建筑，每栋是总耐久的六分之一（ARC-R44）
            Assert.Equal("pve-fort", r.Pve.Fort.Layout);
            Assert.Equal(r.Units[MatchRuleSet.UnitFortBuilding].MaxShield, r.Pve.FortHealth / 6f);
            // 供电的占位数值（统一架构 A3）：四栋外墙的炮台各 15、车间 40，合计 100；一座能源设施原来 100，ARC-R279 改成 200（留 100 给开着的载具，ARC-R274）
            Assert.Equal(200f, r.Pve.Fort.EnergyOutput); Assert.Equal(40f, r.Pve.Fort.WorkshopPower);
            // 每栋外墙上的攻击组件合起来耗电 15（ARC-R298 取代占位炮台时取的：和原来一座炮台的耗电一样）
            var baked = Bake.Run(Blueprints.Fort(r.Pve.Fort), new Vec3(0f, 0f, 0f));
            for (int b = 0; b < 4; b++) { float pw = 0f; foreach (int k in baked.Units[b].Solids) if (Bake.IsAttachment(baked.Parts[k])) pw += r.Vehicles.Power[(int)baked.Parts[k].Vehicle]; Assert.Equal(15f, pw); }
            Assert.Equal(11f, r.Pve.Fort.FacilityOffset); Assert.Equal(3f, r.Pve.Fort.FacilityHalf); Assert.Equal(4f, r.Pve.Fort.FacilityHeight);
            // 部位：破坏 6%，断裂再 9%（PVE-20）；单手剑、步枪、激光能断裂，锤子、榴弹不能（PVE-18、19）
            Assert.Equal(0.06f, MatchRuleSet.PartBreakFraction); Assert.Equal(0.09f, MatchRuleSet.PartSeverFraction);
            Assert.True(r.Weapons[MatchRuleSet.WeaponSword].Severs && r.Weapons[MatchRuleSet.WeaponRifle].Severs && r.Weapons[MatchRuleSet.WeaponLaser].Severs);
            Assert.False(r.Weapons[MatchRuleSet.WeaponHammer].Severs || r.Weapons[MatchRuleSet.WeaponGrenade].Severs);
            // 首领：头、胸壳、双手、双脚、尾巴；手脚永远不会断裂（PVE-21、26）；肉鸽技能与副武器是有名字的空位（PVE-15）
            var boss = r.Units[r.Pve.NativeBoss];
            Assert.Equal(7, boss.Parts.Length);
            foreach (int k in new[] { MatchRuleSet.PartHandL, MatchRuleSet.PartHandR, MatchRuleSet.PartFootL, MatchRuleSet.PartFootR, MatchRuleSet.PartHead, MatchRuleSet.PartChest })
                Assert.Equal(0f, boss.Parts[k].SeverFraction);
            Assert.True(boss.Parts[MatchRuleSet.PartTail].SeverFraction > 0f);
            Assert.Equal("", boss.RoguelikeSkill); Assert.Equal(-1, boss.SecondaryWeapon);
            // 能源动物要紧跟 10 到 20 秒（PVE-12）
            Assert.Equal(10f, r.Pve.Animals.LowNeedMinSec); Assert.Equal(20f, r.Pve.Animals.HighNeedMaxSec);
            Assert.True(r.Pve.Animals.LowNeedMaxSec <= r.Pve.Animals.HighNeedMinSec);
            Assert.Equal(6f, r.Pve.ShelterDist); // PVE-09
        }

        [Fact]
        public void CivilisationLevelChangesBehaviourButNoNumber()
        {
            // PVE-10：五个等级的规则集，除了“等级”这一个量，逐字段相同——单位表、武器表、节奏都一样
            var one = Pve(Landform.Plain, 1);
            for (int civ = 2; civ <= 5; civ++)
            {
                var r = Pve(Landform.Plain, civ);
                Assert.Equal("rules.Pve.CivLevel: 1 vs " + civ, MatchRuleSet.FirstDifference(one, r));
                r.Pve.CivLevel = 1;
                Assert.Null(MatchRuleSet.FirstDifference(one, r));
            }
            // 行为各不相同
            Assert.False(one.Pve.Civ[1].Shooters); Assert.True(one.Pve.Civ[2].Shooters);
            Assert.False(one.Pve.Civ[2].Squads); Assert.True(one.Pve.Civ[3].Squads);
            Assert.False(one.Pve.Civ[3].TargetWeakest); Assert.True(one.Pve.Civ[4].TargetWeakest);
            Assert.Equal(2, one.Pve.Civ[1].EliteGroup); Assert.Equal(2, one.Pve.Civ[3].EliteGroup); /* PVE-102 */ Assert.Equal(3, one.Pve.Civ[4].EliteGroup); Assert.Equal(1, one.Pve.Civ[4].EliteSquads); Assert.Equal(3, one.Pve.Civ[5].EliteGroup); Assert.Equal(2, one.Pve.Civ[5].EliteSquads); // PVE-79
            Assert.False(one.Pve.Civ[4].AirGroundCoordinated); Assert.True(one.Pve.Civ[5].AirGroundCoordinated);
            // 等级 0：没有土著，不开对局；pve-zone 之外的规则集不接受等级
            var none = Pve(Landform.Plain, 0);
            Assert.False(none.Pve.Active); Assert.False(new Simulation(none).Terrain.HasFort);
            Assert.Throws<ArgumentException>(() => Pve(Landform.Plain, 6));
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("public-arena", new MatchParams { CivLevel = 1 }));
        }

        // ------------------------------------------------------------------ 节奏与结局（PVE-01）

        [Fact]
        public void TheSwarmOnTheFieldIsCappedInProportionToThePartySize()
        {
            // PVE-126：同时在场的小怪上限随小队人数变，比例与刷新量相同（单人 40%）。没人打怪、堡垒打不穿：在场数顶到上限为止
            foreach (float mul in new[] { 0.4f, 1f })
            {
                var r = Pve(Landform.Plain, 1);
                r.Pve.SpawnMul1 = mul;
                r.Pve.SpawnBasePerSec = 20f;                                                 // 刷得快：两分钟内一定顶到上限
                r.Pve.EliteEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
                r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f;
                int cap = (int)Math.Round(r.Pve.MaxMonsters * mul);
                Assert.Equal(cap, r.Pve.MonsterCap);
                Log log;
                var s = Start(r, out log);
                int peak = 0;
                for (int t = 0; t < r.TickHz * 120; t++) { s.Step(); peak = Math.Max(peak, s.MonstersAlive); }
                Assert.Equal(cap, peak);
            }
        }

        [Fact]
        public void SpawningRampsUpElitesComeOnTheClockAndTheBossComesForTheLastStretch()
        {
            var r = Pve(Landform.Plain, 1);
            r.Pve.MatchSec = 300f; r.Pve.EliteEverySec = 60f; r.Pve.BossLastSec = 60f;   // 同样的结构，压到 5 分钟
            r.Pve.SpawnMul1 = 1f;                                                         // 这条量的是刷怪节奏本身（4 人份的数）；单人按比例减少是 PVE-84，另有断言
            r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f;                            // 堡垒打不穿：只看节奏
            Log log;
            var s = Start(r, out log);
            Assert.Equal(PvePhase.None, new Simulation(Pve(Landform.Plain, 1)).Phase);   // 没有玩家入场，时钟不走
            int hz = r.TickHz;
            int at30 = 0, at60 = 0;
            Run(s, 30); at30 = s.MonstersAlive;
            Run(s, 30); at60 = s.MonstersAlive;
            // 期望值按同一条公式逐 tick 累加：每秒 1.5 只起，每分钟每秒多 1.2 只
            float acc = 0f; int want30 = 0, want60 = 0;
            for (int t = 1; t <= 60 * hz; t++)
            {
                acc += (r.Pve.SpawnBasePerSec + r.Pve.SpawnRampPerMin * (t / (float)hz) / 60f) / hz;
                while (acc >= 1f) { acc -= 1f; want60++; if (t <= 30 * hz) want30++; }
            }
            Assert.InRange(want30, 50, 60); Assert.InRange(want60, 120, 130);
            Assert.InRange(at30, want30 - 6, want30);              // 个别出生点走不到堡垒，那一只不刷
            Assert.InRange(at60, want60 - 12, want60);
            Assert.True(at60 - at30 > at30 + 10, "the second half-minute spawned " + (at60 - at30) + ", the first " + at30);
            Assert.Equal(PvePhase.Swarm, s.Phase);
            int squad = r.Pve.Behaviour.EliteGroup;                // 每队几只读规则集（1 至 3 级两只一队，PVE-102）
            Assert.Equal(squad, s.ElitesSpawned);                  // 第 60 秒：第一队精英
            Run(s, 180.5 - 60);
            Assert.Equal(3 * squad, s.ElitesSpawned);
            Assert.False(s.E[s.BossEntity].Alive);
            Run(s, 60);                                            // 第 240 秒：最后 60 秒，首领登场，不再来精英
            Assert.Equal(PvePhase.Boss, s.Phase);
            Assert.True(s.E[s.BossEntity].Alive);
            Assert.Equal(3 * squad, s.ElitesSpawned);
            Assert.True(s.MonstersAlive <= r.Pve.MaxMonsters);
            var phases = log.Of(MatchEventType.PvePhase);
            Assert.Equal(5, phases.Count);                         // 开局、三次精英、首领
            for (int k = 1; k <= 3; k++) { Assert.Equal(k * 60 * hz, phases[k].Tick); Assert.Equal((int)PvePhase.Swarm, phases[k].A); Assert.Equal(squad, phases[k].B); }
            Assert.Equal(240 * hz, phases[4].Tick); Assert.Equal((int)PvePhase.Boss, phases[4].A); Assert.Equal(s.BossEntity, phases[4].C);
            Assert.False(s.Ended);
        }

        [Theory]
        [InlineData(4, 1)]   // 文明 4 级：仍是一只首领
        [InlineData(5, 2)]   // 文明 5 级：首领小队，现在定的是 2 只（PveRules.BossSquad，2 到 4 之间按测试结果定）
        [InlineData(5, 4)]
        public void AtCivilisationFiveTheChiefComesAsASquadAndAllOfThemMustFall(int civ, int squad) // PVE-105
        {
            var r = Quiet(Pve(Landform.Plain, civ));
            r.Pve.MatchSec = 60f; r.Pve.BossLastSec = 30f; r.Pve.BossEntryDist = 0f;
            if (civ >= r.Pve.BossSquadFromCiv) r.Pve.BossSquad = squad;
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            Run(s, 31);
            Assert.Equal(PvePhase.Boss, s.Phase);
            Assert.Equal(squad, s.BossCount); Assert.Equal(squad, s.BossesAlive);
            int bosses = 0;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Alive && s.E[i].Kind == EntityKind.Monster && s.E[i].Unit == r.Pve.NativeBoss) { bosses++; Assert.True(s.IsBoss(i)); }
            Assert.Equal(squad, bosses);
            Assert.Equal(1f, s.BossLeft01, 3);
            // 一只一只打：最后一只倒下才算赢
            for (int k = 0; k < squad; k++)
            {
                Assert.False(s.Ended);
                int b = s.BossEntity;
                Assert.True(s.E[b].Alive);
                s.Damage(p, 0, 0, b, W(s, MatchRuleSet.WeaponEnvironment), 200000f, 0, 0, -1);
                Assert.False(s.E[b].Alive);
                Assert.Equal(squad - k - 1, s.BossesAlive);
                Assert.Equal((squad - k - 1) / (float)squad, s.BossLeft01, 3);
            }
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase);
        }

        [Fact]
        public void KillingTheBossEndsTheMatchAtOnceAsAWin()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.MatchSec = 60f; r.Pve.BossLastSec = 30f;
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            r.Pve.BossEntryDist = 0f;                              // 这条测的是结束的时刻：让首领从边界来，免得它先碰到堡垒
            Run(s, 31);
            Assert.Equal(PvePhase.Boss, s.Phase); Assert.True(s.E[s.BossEntity].Alive);
            int grunt = Native(s, r.Pve.NativeGrunt, 100f, 100f, true);
            s.Damage(p, 0, 0, s.BossEntity, W(s, MatchRuleSet.WeaponEnvironment), 20000f, 0, 0, -1); // 不受单次伤害上限限制的一击
            Assert.True(s.Ended); Assert.Equal(PvePhase.Won, s.Phase); Assert.Equal(0, s.Winner);
            Assert.False(s.E[grunt].Alive);                        // 土著退场
            var end = log.Of(MatchEventType.MatchEnd);
            Assert.Single(end); Assert.Equal(0, end[0].A); Assert.Equal((int)PvePhase.Won, end[0].B);
            int tick = s.MatchTick;
            Run(s, 40);
            Assert.Equal(tick, s.MatchTick);                       // 时钟停了；到了原定的结束时刻也不会再变成“时间到”
            Assert.Equal(PvePhase.Won, s.Phase); Assert.Single(log.Of(MatchEventType.MatchEnd));
            Assert.Equal(FortFull(s), FortTotal(s));
        }

        [Fact]
        public void AtTimeUpTheBossRetreatsAndTheOuterWallsTakeRandomDamage()
        {
            var lost = new List<float>();
            for (int seed = 1; seed <= 2; seed++)
            {
                var r = Quiet(Pve(Landform.Plain, 1, seed));
                r.Pve.MatchSec = 20f; r.Pve.BossLastSec = 5f;
                Log log;
                var s = Start(r, out log);
                Run(s, 16);
                Assert.True(s.E[s.BossEntity].Alive);
                s.E[s.BossEntity].M.StaggerLeft = 1000000;         // 首领站着不动：堡垒的损伤只来自撤退
                Run(s, 5);
                Assert.True(s.Ended); Assert.Equal(PvePhase.TimeUp, s.Phase); Assert.Equal(r.Pve.Defenders, s.Winner); // 守到时间到算守方胜（PVE-58）
                Assert.False(s.E[s.BossEntity].Alive);             // 首领撤退
                var end = log.Of(MatchEventType.MatchEnd);
                Assert.Single(end); Assert.Equal(r.Pve.Defenders, end[0].A); Assert.Equal((int)PvePhase.TimeUp, end[0].B);
                float full = r.Units[MatchRuleSet.UnitFortBuilding].MaxShield;
                var seen = new HashSet<float>();
                for (int k = 0; k < s.Terrain.FortBuildings; k++)
                {
                    float gone = full - s.E[s.FortBuildingEntity(k)].Shield;
                    Assert.InRange(gone, full * r.Pve.RetreatDamageMinFrac, full * r.Pve.RetreatDamageMaxFrac);
                    seen.Add(gone); lost.Add(gone);
                }
                Assert.True(seen.Count >= 3, "the four walls lost only " + seen.Count + " different amounts");
            }
            bool differs = false;
            for (int k = 0; k < lost.Count / 2; k++) if (lost[k] != lost[lost.Count / 2 + k]) differs = true;
            Assert.True(differs);                                  // 换一个对局种子，损伤不同
        }

        [Fact]
        public void TheMatchIsLostWhenTheNativesDestroyEveryWallBuilding()
        {
            var r = Pve(Landform.Plain, 1);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 40f;      // 让测试短
            Log log;
            var s = Start(r, out log);
            var c = s.Terrain.FortCentre; float d = s.Terrain.FortHalf + 3f;
            // 四个角各两只小怪、两只飞行怪物：四栋外墙都被拆成废墟，对局失败（ARC-R46：全部建筑被摧毁）
            for (int q = 0; q < 4; q++)
            {
                float x = c.X + ((q & 1) != 0 ? d : -d), z = c.Z + ((q & 2) != 0 ? d : -d);
                Native(s, r.Pve.NativeGrunt, x, z); Native(s, r.Pve.NativeGrunt, x + 1.5f, z);
                Native(s, r.Pve.NativeFlyer, x, z + 2f); Native(s, r.Pve.NativeFlyer, x - 2f, z);
            }
            int p = s.SlotEntity[0];
            for (int t = 0; t < 120 * r.TickHz && !s.Ended; t++) { s.E[p].Shield = 300f; s.Step(); }
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(r.WildFaction, s.Winner);
            // 六栋：四栋外墙，然后是里面的能源设施与车间（ARC-R43：外墙拆完才打设施；ARC-R46：全部建筑被毁才输）
            Assert.Equal(6, s.FortBuildingsLost); Assert.Equal(0, s.Terrain.FortBuildingMask); Assert.Equal(0f, FortTotal(s));
            var down = log.Of(MatchEventType.FortBuildingDestroyed);
            Assert.Equal(6, down.Count);
            var which = new HashSet<int>(); foreach (var e in down) which.Add(e.B);
            Assert.Equal(6, which.Count);
            for (int k = 0; k < 4; k++) Assert.True(s.Terrain.FortBuildingIsWall(down[k].B));   // 先倒的四栋都是外墙
            for (int k = 4; k < 6; k++) Assert.False(s.Terrain.FortBuildingIsWall(down[k].B));
            var end = log.Of(MatchEventType.MatchEnd);
            Assert.Single(end); Assert.Equal(r.WildFaction, end[0].A); Assert.Equal((int)PvePhase.Lost, end[0].B);
        }

        // ------------------------------------------------------------------ 堡垒与八个象限（PVE-07、08）

        [Fact]
        public void FortressDurabilityIsSharedEvenlyAmongItsWallBuildings()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            // ARC-R39、R44：围墙被四个门断成四个拐角，是四栋外墙；总耐久平均分
            Assert.True(t.HasFort); Assert.Equal(6, t.FortBuildings); Assert.Equal(63, t.FortBuildingMask);   // 四栋外墙 + 能源设施 + 车间
            Assert.Equal(r.Pve.FortHealth / 6f, WallFull);
            Assert.Equal(FortFull(s), FortTotal(s));
            // 四个拐角各一栋
            var corners = new HashSet<int>();
            foreach (bool east in new[] { false, true })
                foreach (bool north in new[] { false, true })
                {
                    int k = t.FortBuildingAt(east, north); Assert.True(k >= 0); corners.Add(k);
                    int e = s.FortBuildingEntity(k);
                    Assert.Equal(EntityKind.Structure, s.E[e].Kind); Assert.Equal(0, s.E[e].Faction);
                    Assert.Equal(east, s.E[e].M.Pos.X > t.FortCentre.X); Assert.Equal(north, s.E[e].M.Pos.Z > t.FortCentre.Z);
                    Assert.Equal(t.FortBase, s.E[e].M.Y);
                }
            Assert.Equal(4, corners.Count);
            // 小怪拆西南角：只有那一栋掉耐久，掉的正好是小怪的出手伤害；总耐久等于四栋之和
            float d = t.FortHalf + 1.5f;
            int g = Native(s, r.Pve.NativeGrunt, t.FortCentre.X - d, t.FortCentre.Z - 10f);
            Run(s, 5);
            int sw = s.Terrain.FortBuildingAt(false, false);
            float hits = WallFull - s.E[s.FortBuildingEntity(sw)].Shield;
            float claw = r.Weapons[r.Units[r.Pve.NativeGrunt].Weapon].Damage;
            Assert.InRange(hits, 4f * claw, 6f * claw);            // 每秒一爪，5 秒
            Assert.Equal(0f, hits % claw);
            for (int k = 0; k < s.Terrain.FortBuildings; k++) if (k != sw) Assert.Equal(WallFull, s.E[s.FortBuildingEntity(k)].Shield);
            Assert.Equal(FortFull(s) - hits, FortTotal(s));
            Assert.Equal(sw, s.E[g].SiegeBuilding);
            // 自己人的子弹打在墙上不掉耐久（同一条伤害管线的阵营那一关）
            int p = s.SlotEntity[0];
            s.Damage(p, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponRifle), 500f, 0, 0);
            Assert.Equal(FortFull(s) - hits, FortTotal(s));
            // 堡垒不自己恢复
            s.E[g].Alive = false;
            Run(s, 5);
            Assert.Equal(FortFull(s) - hits, FortTotal(s));
        }

        [Fact]
        public void TwentyGruntsBreakOneWallBuildingInAboutFortySeconds()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            // 20 只小怪贴着西墙的南半段站成两排
            for (int k = 0; k < 20; k++) Native(s, r.Pve.NativeGrunt, t.FortCentre.X - t.FortHalf - 1.2f - (k % 2) * 1.3f, t.FortCentre.Z - 4f - (k / 2) * 1.5f);
            int p = s.SlotEntity[0];
            double took = -1;
            for (int tick = 1; tick <= 80 * r.TickHz && took < 0; tick++) { s.E[p].Shield = 300f; s.Step(); if (s.FortBuildingsLost > 0) took = tick / (double)r.TickHz; }
            // 原来的目标是 20 秒左右拆掉一个象限（PVE-08，8000）。总耐久不变、平均到六栋之后（ARC-R44、R46；四栋外墙 + 能源设施 + 车间），
            // 一栋是 10667，是原来一个象限的 4/3，所以是 27 秒左右；
            // 挤在后排的有几只够不着，所以略多
            Assert.InRange(took, 25.0, 35.0);
            Assert.Equal(s.Terrain.FortBuildingAt(false, false), log.Of(MatchEventType.FortBuildingDestroyed)[0].B);
        }

        // ARC-R41（用户 2026-12-12 00:22）：“围墙生命值归零以后变成废墟，所有单位就可以通过了，当然围墙是按栋被破坏的”；
        // ARC-R46：0% 之前完整地挡路。原来这里查的是“下层被毁、上层还悬着”（PVE-57），外墙不再分上下层，那一段没有了
        [Fact]
        public void ADestroyedWallBuildingNoLongerBlocksShotsOrMovementOrAbsorbsDamage()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log, Rifle);
            var t = s.Terrain;
            float cx = t.FortCentre.X, cz = t.FortCentre.Z, half = t.FortHalf;
            int p = s.SlotEntity[0];
            Put(s, p, cx - half + 5f, cz - 10f);                   // 墙里
            int m = Native(s, r.Pve.NativeElite, cx - half - 6f, cz - 10f, true); // 墙外，正西
            float eye = t.FortBase + r.SightHeight, high = t.FortTop - 0.5f;
            int sw = t.FortBuildingAt(false, false);
            var inside = new Vec2(cx - half + 5f, cz - 10f); var outside = new Vec2(cx - half - 6f, cz - 10f);

            Assert.False(t.Los(0, inside, eye, outside, eye)); Assert.False(t.Los(0, inside, high, outside, high));
            Assert.True(t.MoveBlocked(0, cx - half + 2.6f, cz - 10f, cx - half + 2.3f, cz - 10f, 0.45f, t.FortBase));
            Assert.False(t.WalkClear(0, inside, outside));
            Press(s, p, 3.14159265f, InputCmd.Light, 45);          // 朝西连发
            Assert.Equal(EliteFull, s.E[m].Shield);                    // 全打在墙上
            Assert.Equal(FortFull(s), FortTotal(s));                    // 自己的墙不掉耐久

            // 打到只剩一点：仍然完整地挡路、挡视线
            s.Damage(-1, -1, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 0.9f, 0, 0, -1);
            Assert.True(t.FortBuildingAlive(sw));
            Assert.False(t.Los(0, inside, eye, outside, eye)); Assert.False(t.WalkClear(0, inside, outside));
            // 打到 0：整栋变成废墟，走得过去、打得过去，从多高看都不挡
            s.Damage(-1, -1, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponEnvironment), WallFull, 0, 0, -1);
            Assert.False(s.E[s.FortBuildingEntity(sw)].Alive); Assert.False(t.FortBuildingAlive(sw));
            Assert.True(t.Los(0, inside, eye, outside, eye)); Assert.True(t.Los(0, inside, high, outside, high));
            Assert.False(t.MoveBlocked(0, cx - half + 2.6f, cz - 10f, cx - half + 2.3f, cz - 10f, 0.45f, t.FortBase));
            Assert.True(t.WalkClear(0, inside, outside));
            // 整个拐角都没了：同一栋的南墙西半段也不挡了
            Assert.True(t.Los(0, new Vec2(cx - 10f, cz - half + 5f), eye, new Vec2(cx - 10f, cz - half - 6f), eye));
            // 别的拐角不受影响
            Assert.False(t.Los(0, new Vec2(cx + half - 5f, cz - 10f), eye, new Vec2(cx + half + 6f, cz - 10f), eye));
            float before = s.E[m].Shield;
            Press(s, p, 3.14159265f, InputCmd.Light, 45);
            Assert.True(s.E[m].Shield < before, "shots through the ruined wall did not reach the monster");
            // 已经是废墟的外墙不再吸收伤害（PVE-07）；拆墙的转去拆别的还在的外墙
            float total = FortTotal(s);
            s.Damage(-1, -1, 0, s.FortBuildingEntity(sw), W(s, MatchRuleSet.WeaponEnvironment), 500f, 0, 0, -1);
            Assert.Equal(total, FortTotal(s));
            Vec2 at;
            int next = t.NearestSiegeBuilding(outside, 60f, -1, out at);
            Assert.True(next >= 0 && next != sw, "the nearest standing wall from the ruined corner is " + next);
            Assert.True(t.FortBuildingIsWall(next));                                  // 还有外墙：下一个要拆的仍然是外墙，不是里面的设施（ARC-R43）
            Assert.Equal(1, s.FortBuildingsLost); Assert.Equal(FortFull(s) - WallFull, FortTotal(s)); // 六栋少了一栋
        }

        [Fact]
        public void NativeShotsThatHitTheWallDamageTheWallBuildingTheyHit()
        {
            var r = Quiet(Pve(Landform.Desert, 2));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            // 投射角色在墙外十几米处停下来打（2 级文明的行为），不贴上来
            int sh = Native(s, r.Pve.NativeShooter, t.FortCentre.X + t.FortHalf + 25f, t.FortCentre.Z + 10f);
            int gr = Native(s, r.Pve.NativeGrunt, t.FortCentre.X + t.FortHalf + 25f, t.FortCentre.Z + 14f);
            int p = s.SlotEntity[0];
            float shooterAt = -1f, gruntAt = -1f;
            int ne = s.Terrain.FortBuildingAt(true, true);   // 外墙不再分上下层：投射的与近战的打的是同一栋
            for (int k = 0; k < 20 * r.TickHz; k++)
            {
                s.E[p].Shield = 300f;
                s.Step();
                if (shooterAt < 0f && s.E[s.FortBuildingEntity(ne)].Shield < WallFull) shooterAt = s.E[sh].M.Pos.X - (t.FortCentre.X + t.FortHalf);
                if (gruntAt < 0f && s.E[gr].SiegeBuilding == ne && s.E[gr].NextAttackTick > s.Tick) gruntAt = s.E[gr].M.Pos.X - (t.FortCentre.X + t.FortHalf);   // 近战的第一次出手
            }
            Assert.InRange(shooterAt, 9f, 14.5f);                  // 投射：隔着十几米就打到了墙
            Assert.InRange(gruntAt, 0f, 3.5f);                     // 近战：贴着墙才出手
            Assert.Equal(0f, s.E[sh].M.Vel.Len);                   // 停着打，不再往前
            Assert.True(s.E[sh].M.Pos.X - (t.FortCentre.X + t.FortHalf) > 9f);
        }

        // ------------------------------------------------------------------ 文明等级的行为（PVE-10）

        static HashSet<int> UnitsSeen(int civ, Landform lf, double seconds)
        {
            var r = Pve(lf, civ);
            r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f; r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f;
            Log log;
            var s = Start(r, out log);
            var seen = new HashSet<int>();
            Run(s, seconds, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Faction == r.WildFaction) seen.Add(s.E[i].Unit); });
            return seen;
        }

        [Fact]
        public void LevelOneHasOnlyMeleeAndFlyersLevelTwoAddsShooters()
        {
            var one = UnitsSeen(1, Landform.Plain, 60);
            Assert.Contains(MatchRuleSet.UnitNativeGrunt, one); Assert.Contains(MatchRuleSet.UnitNativeFlyer, one);
            Assert.DoesNotContain(MatchRuleSet.UnitNativeShooter, one);
            var two = UnitsSeen(2, Landform.Plain, 60);
            Assert.Contains(MatchRuleSet.UnitNativeShooter, two); Assert.Contains(MatchRuleSet.UnitNativeGrunt, two);
        }

        /// <summary>开局 20 秒里刷出来的怪物各自出现在哪里、哪一个 tick 出现（每只记它第一次在场时）。</summary>
        static List<KeyValuePair<int, Vec2>> EntryPoints(int civ, out MatchRuleSet r)
        {
            r = Pve(Landform.Desert, civ);
            r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.SpawnMul1 = 1f; // 按 4 人份的刷怪量取样（PVE-84）
            Log log; var rr = r;
            var s = Start(r, out log);
            var at = new List<KeyValuePair<int, Vec2>>(); var known = new HashSet<int>();
            Run(s, 20, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Faction == rr.WildFaction && known.Add(i)) at.Add(new KeyValuePair<int, Vec2>(s.Tick, s.E[i].M.Pos)); });
            return at;
        }

        static int Side(Vec2 p, float size) { float c = size * 0.5f, dx = p.X - c, dz = p.Z - c; return Math.Abs(dx) > Math.Abs(dz) ? (dx > 0 ? 3 : 2) : (dz > 0 ? 1 : 0); }

        [Fact]
        public void FromLevelThreeGruntsArriveOneSquadAtATimeEachAtADifferentStretchOfTheBorder()
        {
            // PVE-111：“最多让小怪按小队聚集，而不是大部队一起行动，让玩家有分头击破的机会”；1、2 级一只一只来，四面都有
            MatchRuleSet r2, r3;
            var loose = EntryPoints(2, out r2); var squad = EntryPoints(3, out r3);
            Assert.True(loose.Count > 25 && squad.Count > 25);
            var sides = new HashSet<int>(); foreach (var p in loose) sides.Add(Side(p.Value, 768f));
            Assert.True(sides.Count >= 3, "level 2 came from only " + sides.Count + " sides");
            var byTick = new SortedDictionary<int, List<Vec2>>();
            foreach (var p in squad) { if (!byTick.ContainsKey(p.Key)) byTick[p.Key] = new List<Vec2>(); byTick[p.Key].Add(p.Value); }
            Assert.True(byTick.Count >= 4, "only " + byTick.Count + " squads in 20 s");
            int last = -1; var seen = new HashSet<int>();
            foreach (var kv in byTick)
            {
                Assert.InRange(kv.Value.Count, 1, r3.Pve.SquadSize);                       // 一次进场不超过一队（个别出生点走不到堡垒的会少）
                int side = Side(kv.Value[0], 768f);
                foreach (var p in kv.Value)
                {
                    Assert.Equal(side, Side(p, 768f));
                    Assert.True((p - kv.Value[0]).Len <= 2f * r3.Pve.SquadSpreadM + 2f, "a squad was spread over " + (p - kv.Value[0]).Len + " m");
                }
                Assert.NotEqual(last, side);                                               // 下一队换一条边
                last = side; seen.Add(side);
            }
            Assert.True(seen.Count >= 3);
        }

        [Fact]
        public void SquadsNoticeAPlayerOnlyUpCloseAndGiveUpChasingAfterAShortDistance()
        {
            // PVE-114：“小队的追击范围不需要太大”——成队的小怪从盯上玩家的地方追出 SquadChaseDist 就放弃，一段时间内不再理他；
            // 同一名玩家能被几个小队盯上没有限制（“小队名额”已删除）
            var r = Quiet(Pve(Landform.Desert, 3));
            Log log; var s = Start(r, out log);
            s.Step();
            var t = s.Terrain;
            int p = s.SlotEntity[0];
            Put(s, p, t.FortCentre.X + t.FortHalf + 60f, t.FortCentre.Z);
            var squads = new List<int>();
            for (int squad = 1; squad <= 5; squad++)
                for (int k = 0; k < 3; k++)
                {
                    int i = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X - 7f - k, s.E[p].M.Pos.Z + squad * 1.5f - 4f);
                    s.E[i].Squad = squad; squads.Add(i);
                }
            // 不成队的小怪按它自己的 AggroRange 盯人，不受这两个范围限制
            int looseOne = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X, s.E[p].M.Pos.Z + r.Pve.SquadNoticeDist + 3f);
            // 成队的要玩家近到 SquadNoticeDist 才盯上他：远一点的那只（仍在它自己的 AggroRange 内）不理他，照旧去拆堡垒
            int distant = Native(s, r.Pve.NativeGrunt, s.E[p].M.Pos.X, s.E[p].M.Pos.Z - r.Pve.SquadNoticeDist - 3f); s.E[distant].Squad = 9;
            for (int k = 0; k < r.TickHz; k++) { s.E[p].Shield = s.MaxShieldOf(p); s.Step(); }
            foreach (int i in squads) Assert.Equal(p, s.E[i].Target);                       // 五个小队都盯上了他
            Assert.Equal(-1, s.E[distant].Target); Assert.Equal(p, s.E[looseOne].Target);
            // 玩家一直往外跑（比小怪快）：小队追出一段就放弃，不成队的继续追
            var start = new Dictionary<int, Vec2>(); foreach (int i in squads) start[i] = s.E[i].M.Pos;
            float far = 0f, chased = 0f;
            for (int k = 0; k < 12 * r.TickHz; k++)
            {
                s.E[p].Shield = s.MaxShieldOf(p);
                Put(s, p, s.E[p].M.Pos.X + 4.4f / r.TickHz, s.E[p].M.Pos.Z);            // 略慢于小怪：不设范围的话它们会一直追到
                s.Step();
                foreach (int i in squads)
                {
                    far = Math.Max(far, (s.E[i].M.Pos - start[i]).Len);
                    // 规则本身（PVE-114）：追的时候，离开始追的地方不超过 SquadChaseDist（最多多走出一个 tick 的路）
                    if (s.E[i].Chasing) chased = Math.Max(chased, (s.E[i].M.Pos - s.E[i].ChaseFrom).Len);
                }
            }
            foreach (int i in squads) Assert.NotEqual(p, s.E[i].Target);
            // 原来的上限是“离一秒之后的位置不超过 SquadChaseDist + 6”：那个量把放弃之后回去拆堡垒走的路也算进去了，6 米是估的
            // （2026-12-11 直线行走的检查修正之后回去的路线变了，量到 24.04）。现在直接查规则：追击中离起追点的距离，上限是 SquadChaseDist 加一个找目标间隔的路程（18.9 米，原来是 24）
            Assert.True(far >= r.Pve.SquadChaseDist * 0.8f, "the squads hardly chased: " + far);
            // 追出范围是在“每次重新找目标之后”查的（每 UnitRetargetSec 一次），所以最多多走出一个找目标的间隔加一个 tick 的路
            float over = r.Units[r.Pve.NativeGrunt].Speed * (r.UnitRetargetSec + 1f / r.TickHz);
            Assert.True(chased <= r.Pve.SquadChaseDist + over, "a squad member chased " + chased + " m from where it started chasing; the limit is " + r.Pve.SquadChaseDist + " plus " + over);
            Assert.True(chased >= r.Pve.SquadChaseDist * 0.9f, "nobody chased close to the limit: " + chased);
        }

        /// <summary>八只同种怪物围着堡垒摆一圈，东北角的下层象限预先打掉一半；跑 25 秒后各自在拆哪一角（位 0 东、位 1 北）。</summary>
        const int NorthEast = 100;   // CornersAttacked 里代表“东北角那一栋外墙”的记号（别的外墙用它们自己的编号）
        static List<int> CornersAttacked(int civ, bool flyers)
        {
            var r = Quiet(Pve(Landform.Desert, civ));
            r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            s.E[s.FortBuildingEntity(s.Terrain.FortBuildingAt(true, true))].Shield *= 0.5f;
            var who = new List<int>();
            for (int k = 0; k < 8; k++)
            {
                float a = k * 0.785398f + 0.3f, d = t.FortHalf + 22f;
                who.Add(Native(s, flyers ? r.Pve.NativeFlyer : r.Pve.NativeGrunt, t.FortCentre.X + (float)Math.Cos(a) * d, t.FortCentre.Z + (float)Math.Sin(a) * d));
            }
            int p = s.SlotEntity[0];
            Put(s, p, t.FortCentre.X, t.FortCentre.Z + 250f);      // 玩家远在一边：怪物没有可打的单位，只管拆堡垒
            for (int k = 0; k < 25 * r.TickHz; k++) s.Step();
            var corners = new List<int>();
            foreach (int i in who) if (s.E[i].SiegeBuilding >= 0) corners.Add(s.E[i].SiegeBuilding == t.FortBuildingAt(true, true) ? NorthEast : s.E[i].SiegeBuilding);
            return corners;
        }

        [Fact]
        public void LevelFourGoesForTheWeakestFortBuildingAndLevelFiveBringsTheFlyersAlong()
        {
            // 3 级：各拆各自最近的墙，四个角都有人
            var three = CornersAttacked(3, false);
            Assert.Equal(8, three.Count); Assert.Equal(4, new HashSet<int>(three).Count);
            // 4 级：地面怪物全去最薄弱的那一角；飞行怪物还是各打各的
            var four = CornersAttacked(4, false);
            Assert.Equal(8, four.Count); Assert.All(four, c => Assert.Equal(NorthEast, c));
            var fourAir = CornersAttacked(4, true);
            Assert.Equal(8, fourAir.Count); Assert.True(new HashSet<int>(fourAir).Count >= 3);
            // 5 级：飞行的与地面的打同一个目标（SPC-10）
            var fiveAir = CornersAttacked(5, true);
            Assert.Equal(8, fiveAir.Count); Assert.All(fiveAir, c => Assert.Equal(NorthEast, c));
            Assert.All(CornersAttacked(5, false), c => Assert.Equal(NorthEast, c));
        }

        [Fact]
        public void ElitesComeAsOneSquadOfThreeAtLevelFourAndTwoSquadsFromDifferentSidesAtLevelFive()
        {
            foreach (int civ in new[] { 3, 4, 5 })
            {
                var r = Quiet(Pve(Landform.Desert, civ));
                r.Pve.MatchSec = 100f; r.Pve.EliteEverySec = 5f; r.Pve.BossLastSec = 80f;
                Log log;
                var s = Start(r, out log);
                Run(s, 6);
                int want = civ == 5 ? 6 : civ == 4 ? 3 : 2, alive = 0;   // PVE-79：4 级起三只一队，5 级两队；PVE-102：1 至 3 级两只一队
                var where = new List<Vec2>();
                for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeElite) { alive++; where.Add(s.E[i].M.Pos); }
                if (civ == 5) Assert.True(Vec2.DistSq(where[0], where[3]) > 100f * 100f, "the two squads entered at the same place");
                if (civ >= 4) Assert.True(Vec2.DistSq(where[0], where[2]) < 30f * 30f, "one squad is scattered");
                Assert.Equal(want, alive); Assert.Equal(want, s.ElitesSpawned);
                Assert.Equal(want, log.Of(MatchEventType.PvePhase)[1].B);
            }
        }

        [Fact]
        public void ElitesGoForPlayersFirstThenTheWallsAndForRobotsOnlyWhenNoWallIsLeft()
        {
            // PVE-91
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            var c = s.Terrain.FortCentre;
            float out_ = s.Terrain.FortHalf + 25f;
            Put(s, p, c.X + out_ + 22f, c.Z); s.E[p].M.SafeLeft = 0;
            int robot = Robot(s, 0, c.X + out_ + 3f, c.Z);
            int elite = Native(s, MatchRuleSet.UnitNativeElite, c.X + out_, c.Z);
            Run(s, 0.5);
            Assert.Equal(p, s.E[elite].Target);                    // 机器人就在身边，玩家在 22 米外的视野里：打玩家
            // 玩家不在视野里：不理会身边的机器人，朝堡垒去拆墙
            Put(s, p, c.X, c.Z + 300f);
            float before = Vec2.DistSq(s.E[elite].M.Pos, c);
            Run(s, 3);
            Assert.NotEqual(robot, s.E[elite].Target); Assert.NotEqual(p, s.E[elite].Target);
            Assert.True(Vec2.DistSq(s.E[elite].M.Pos, c) < before, "the elite did not head for the fortress");
            // 墙都没了：才打机器人
            s.Terrain.SetFortBuildings(0);
            Put(s, robot, s.E[elite].M.Pos.X + 3f, s.E[elite].M.Pos.Z);
            Run(s, 0.5);
            Assert.Equal(robot, s.E[elite].Target);
        }

        [Fact]
        public void TheSwarmIsSmallerForSmallerParties()
        {
            // PVE-84（占位）：单人 40%、2 人 60%、3 人 80%、4 人 100%
            var counts = new int[5];
            for (int party = 1; party <= 4; party++)
            {
                var r = Pve(Landform.Desert, 1, 1, party);
                r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.WormCycleSec = 1e6f;
                r.Units[MatchRuleSet.UnitNativeGrunt].MaxShield = 1e9f; r.Units[MatchRuleSet.UnitNativeFlyer].MaxShield = 1e9f;
                Log log;
                var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Rifle));
                Run(s, 40);
                counts[party] = s.MonstersAlive;
            }
            Assert.InRange(counts[1], (int)(counts[4] * 0.4f) - 3, (int)(counts[4] * 0.4f) + 3);
            Assert.True(counts[1] < counts[2] && counts[2] < counts[3] && counts[3] < counts[4]);
        }

        [Fact]
        public void TheChiefsShieldScalesWithThePartyAndElitesKeepTheirs()
        {
            // PVE-97：单位表里是四人的血量，人少则削弱。默认倍率都是 1（不变）；这里用数值覆盖给出倍率。精英血量不随人数变（PVE-100）
            float chief = MatchRuleSet.Create("pve-zone").Units[MatchRuleSet.UnitNativeBoss].MaxShield;
            for (int party = 1; party <= 4; party++)
            {
                var r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Desert, TerrainSeed = 1, CivLevel = 2, Party = party, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pve.BossShieldMul1=0.4", "Pve.BossShieldMul2=0.6", "Pve.BossShieldMul3=0.8", "Pve.BossEntryDist=60" } }));
                r.Pve.MatchSec = 100f; r.Pve.EliteEverySec = 5f; r.Pve.BossLastSec = 80f;
                Log log;
                var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Rifle));
                Run(s, 6);
                int elite = -1;
                for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeElite) elite = i;
                Assert.Equal(EliteFull, s.MaxShieldOf(elite));
                Assert.True(Vec2.DistSq(s.E[elite].M.Pos, s.Terrain.FortCentre) > 150f * 150f, "elites still come from the edge");
                Run(s, 16);
                Assert.Equal(PvePhase.Boss, s.Phase);
                int boss = s.BossEntity, p = s.SlotEntity[0];
                float bossMul = new[] { 0f, 0.4f, 0.6f, 0.8f, 1f }[party];
                Assert.Equal(chief * bossMul, s.E[boss].Shield, 1);
                Assert.InRange(Math.Sqrt(Vec2.DistSq(s.E[boss].M.Pos, s.Terrain.FortCentre)), 20.0, 61.0);   // 首领在离堡垒 60 米处登场（PVE-101），之后朝堡垒走了一小段
                // 部位的破坏门槛跟着这一局的血量走：总血量的 6%
                float need = chief * bossMul * MatchRuleSet.PartBreakFraction;
                s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponRifle], need - 1f, 0, 0, MatchRuleSet.PartTail);
                Assert.Equal(PartState.Intact, s.Parts[boss][MatchRuleSet.PartTail].Stage);
                s.Damage(p, 0, 0, boss, r.Weapons[MatchRuleSet.WeaponRifle], 2f, 0, 0, MatchRuleSet.PartTail);
                Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            }
        }

        [Fact]
        public void ElitesScaleWithThePartySquadsDoubleAtThreeAndFourAndEachSquadGainsOneAtTwoAndFour()
        {
            // PVE-82。文明 1 级（单人：1 队 2 只，PVE-102）与 5 级（单人：2 队各 3 只）
            foreach (int civ in new[] { 1, 5 })
                for (int party = 1; party <= 4; party++)
                {
                    var r = Quiet(Pve(Landform.Desert, civ, 1, party));
                    r.Pve.MatchSec = 100f; r.Pve.EliteEverySec = 5f; r.Pve.BossLastSec = 80f;
                    Log log;
                    var s = Start(r, out log, Array.ConvertAll(new int[party], _ => Rifle));
                    Run(s, 6);
                    int squads = (civ == 5 ? 2 : 1) * (party >= 3 ? 2 : 1), per = (civ == 5 ? 3 : 2) + (party == 2 || party == 4 ? 1 : 0);
                    Assert.Equal(squads * per, s.ElitesSpawned);
                }
        }

        // ------------------------------------------------------------------ 机器人与运兵舱（GDD-06-R001.2、R036、R037、R053 至 R055）

        [Fact]
        public void TheWorkshopSendsPodsOfTenUpToFiftyRobotsAndRefillsLosses()
        {
            var r = Pve(Landform.Desert, 1);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f;
            r.Pods.TotalUnits = 50; r.Pods.ProduceEverySec = 2f;   // 这条测的是车间的机制（R036、R055），按规则库的 50 台、原型的每 2 秒一台来量；默认值在 PVE-76 改成了 20 台、8 秒
            Log log;
            var s = Start(r, out log);
            int first = s.Pods[0].First, max = 0;
            Func<int> alive = () => { int n = 0; for (int i = first; i < first + 50; i++) if (s.E[i].Alive) n++; return n; };
            Run(s, 19.9);
            Assert.Equal(0, alive()); Assert.Equal(9, s.Pods[0].Waiting); Assert.Empty(log.Of(MatchEventType.PodCalled)); // 不满 10 台不发
            Run(s, 0.2);
            Assert.Single(log.Of(MatchEventType.PodCalled)); Assert.Equal(0, alive());
            Run(s, 3);                                             // 3 秒后落地
            Assert.Equal(10, alive());
            Vec2 beacon = s.Beacon[0];
            Assert.True(Math.Abs(beacon.X - s.Terrain.FortCentre.X) < 0.01f && beacon.Z < s.Terrain.FortCentre.Z - s.Terrain.FortHalf); // 默认落点在堡垒旁
            for (int i = first; i < first + 50; i++)
                if (s.E[i].Alive) { Assert.True(Vec2.DistSq(s.E[i].M.Pos, beacon) < 6f * 6f); Assert.True(Vec2.DistSq(s.E[i].M.Pos, s.E[i].OrderPos) < 1.5f * 1.5f); } // 没下集合点：在落点待命（只是互相挤开了一点）
            Run(s, 120, () => max = Math.Max(max, alive()));
            Assert.Equal(50, alive()); Assert.Equal(50, max); Assert.Equal(0, s.Pods[0].Waiting);
            var called = log.Of(MatchEventType.PodCalled);
            Assert.Equal(5, called.Count); Assert.All(called, e => Assert.Equal(10, e.B));
            // 近战与远程两种轮换
            int melee = 0; for (int i = first; i < first + 50; i++) if (s.E[i].Unit == MatchRuleSet.UnitRobotMelee) melee++;
            Assert.Equal(30, melee);
            // 打掉 3 台：车间补上，到上限时不足一舱也发（R055）
            for (int k = 0; k < 3; k++) s.Damage(-1, -1, 0, first + k, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.Equal(47, alive());
            Run(s, 30, () => max = Math.Max(max, alive()));
            Assert.Equal(50, alive()); Assert.Equal(50, max);
            called = log.Of(MatchEventType.PodCalled);
            int refill = 0; for (int k = 5; k < called.Count; k++) { Assert.True(called[k].B < 10); refill += called[k].B; }
            Assert.Equal(3, refill);
        }

        [Fact]
        public void TheBeaconMustBeNextToTheFortressOrToOwnRobots()
        {
            var r = Pve(Landform.Desert, 1);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f;
            r.Pods.TotalUnits = 50; r.Pods.ProduceEverySec = 2f;   // 同上：按每 2 秒一台的节奏量信标（默认值在 PVE-76 改成了 8 秒）
            Log log;
            var s = Start(r, out log);
            var c = s.Terrain.FortCentre;
            Vec2 home = s.Beacon[0];
            var near = new Vec2(c.X + 40f, c.Z); var far = new Vec2(c.X + 150f, c.Z);
            s.SubmitDeployPod(0, far, far); s.Step();
            Assert.Equal(home.X, s.Beacon[0].X);                   // 离堡垒和机器人都远：拒绝
            var refused = log.Of(MatchEventType.PodRefused);
            Assert.Single(refused); Assert.Equal(Simulation.RefusedNoFriendly, refused[0].B);
            s.SubmitDeployPod(0, near, near); s.Step();
            Assert.Equal(near.X, s.Beacon[0].X); Assert.Single(log.Of(MatchEventType.BeaconPlaced));
            Run(s, 23);
            int first = s.Pods[0].First;
            Assert.True(s.E[first].Alive && Vec2.DistSq(s.E[first].M.Pos, near) < 6f * 6f); // 下一舱落在信标处
            // 机器人旁边也可以放：把一台机器人挪到远处，信标跟过去
            Put(s, first, far.X, far.Z); s.E[first].Order = RobotOrderKind.Repair; s.E[first].OrderPos = far;
            s.SubmitDeployPod(0, new Vec2(far.X + 5f, far.Z), new Vec2(far.X + 5f, far.Z)); s.Step();
            Assert.Equal(far.X + 5f, s.Beacon[0].X);
            // 那台机器人没了：信标不再合法，下一舱回到堡垒旁（R054）
            s.Damage(-1, -1, 0, first, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Run(s, 20);
            Assert.Equal(home.X, s.Beacon[0].X); Assert.Equal(home.Z, s.Beacon[0].Z);
        }

        // ------------------------------------------------------------------ 能源动物（PVE-12）

        [Fact]
        public void AnEnergyAnimalIsCapturedByStayingCloseForTenToTwentySeconds()
        {
            bool sawLow = false, sawHigh = false;
            for (int seed = 1; seed <= 8; seed++)
            {
                var r = Quiet(Pve(Landform.Desert, 1, seed));
                r.Pve.Animals.FirstSec = 1f;
                Log log;
                var s = Start(r, out log);
                int p = s.SlotEntity[0];
                Run(s, 1.1);
                var appeared = log.Of(MatchEventType.AnimalAppeared);
                Assert.Single(appeared);
                int a = appeared[0].A; bool high = appeared[0].B == 1;
                Assert.Equal(r.NeutralFaction, s.E[a].Faction);
                float d0 = (s.E[a].M.Pos - s.E[p].M.Pos).Len;
                Assert.InRange(d0, 30f, 90f);
                // 玩家每个 tick 都贴在它旁边 4 米处：进度一直涨
                double took = -1;
                for (int k = 1; k <= 25 * r.TickHz && took < 0; k++)
                {
                    Put(s, p, s.E[a].M.Pos.X + 4f, s.E[a].M.Pos.Z);
                    s.Step();
                    if (!s.E[a].Alive) took = k / (double)r.TickHz;
                }
                if (high) { Assert.InRange(took, 15.0, 20.05); sawHigh = true; } else { Assert.InRange(took, 10.0, 15.05); sawLow = true; }
                var cap = log.Of(MatchEventType.AnimalCaptured);
                Assert.Single(cap); Assert.Equal(p, cap[0].A); Assert.Equal(a, cap[0].B); Assert.Equal(high ? 1 : 0, cap[0].C);
                Assert.Equal(1, s.AnimalsCaptured);
            }
            Assert.True(sawLow && sawHigh);
        }

        [Fact]
        public void AnEnergyAnimalRunsAwayLosesProgressFastWhenNotFollowedAndIsNobodysTarget()
        {
            var r = Quiet(Pve(Landform.Desert, 1, 2));
            r.Pve.Animals.FirstSec = 1f; r.Pve.Animals.EveryMinSec = 1e6f; r.Pve.Animals.EveryMaxSec = 2e6f;
            Log log;
            var s = Start(r, out log);
            int p = s.SlotEntity[0];
            Run(s, 1.1);
            int a = log.Of(MatchEventType.AnimalAppeared)[0].A;
            Vec2 at = s.E[a].M.Pos;
            Run(s, 2);
            Assert.Equal(at.X, s.E[a].M.Pos.X);                    // 玩家离得远：它不动
            // 玩家走到 15 米处停住：它背着玩家跑开，直到 25 米以外
            Put(s, p, at.X - 15f, at.Z);
            Run(s, 5);
            float d = (s.E[a].M.Pos - s.E[p].M.Pos).Len;
            Assert.InRange(d, 24.5f, 27f);
            Assert.True(s.E[a].M.Pos.X > at.X + 5f);
            Assert.Equal(0f, s.AnimalProgress(a));
            // 紧跟 6 秒，再离开 3 秒：进度按两倍速度掉光（跟丢了掉得快）
            for (int k = 0; k < 6 * r.TickHz; k++) { Put(s, p, s.E[a].M.Pos.X + 4f, s.E[a].M.Pos.Z); s.Step(); }
            float held = s.AnimalProgress(a);
            Assert.InRange(held, 0.3f, 0.61f);
            Put(s, p, s.E[a].M.Pos.X + 200f, s.E[a].M.Pos.Z);
            Run(s, 1.5);
            Assert.InRange(s.AnimalProgress(a), held * 0.45f, held * 0.55f);
            Run(s, 1.6);
            Assert.Equal(0f, s.AnimalProgress(a));
            // 中立：机器人、怪物不打它，玩家的子弹也伤不到它
            int g = Native(s, r.Pve.NativeElite, s.E[a].M.Pos.X + 3f, s.E[a].M.Pos.Z + 60f);
            Put(s, g, s.E[a].M.Pos.X + 3f, s.E[a].M.Pos.Z);
            int rb = s.Pods[0].First; Put(s, rb, s.E[a].M.Pos.X - 3f, s.E[a].M.Pos.Z); s.E[rb].Order = RobotOrderKind.Move; s.E[rb].OrderPos = s.E[rb].M.Pos;
            s.E[g].M.StaggerLeft = 0;
            Run(s, 3);
            Assert.Equal(100f, s.E[a].Shield);
            Assert.True(s.E[rb].Target == g || !s.E[g].Alive || s.E[g].Shield < EliteFull); // 机器人打的是怪物
            s.Damage(p, 0, a, W(s, MatchRuleSet.WeaponRifle), 50f, 0, 0);
            Assert.Equal(100f, s.E[a].Shield);
            // 太久没人抓到就离开
            s.E[g].Alive = false;
            Run(s, r.Pve.Animals.LifeSec);
            Assert.False(s.E[a].Alive); Assert.Single(log.Of(MatchEventType.AnimalLeft)); Assert.Equal(0, s.AnimalsCaptured);
        }

        // ------------------------------------------------------------------ 地貌的招牌事件（PVE-13、PVE-09）：玩家、怪物、机器人一视同仁

        [Fact]
        public void HurricaneBlowsUnshelteredPlayersMonstersAndRobotsToTheEdge()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.HurricaneEverySec = 4f;
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var t = s.Terrain; var c = t.FortCentre;
            int p = s.SlotEntity[0], p2 = s.SlotEntity[1];
            Run(s, 4.1);
            Assert.True(s.HurricaneOn);                            // 按时来
            var ev = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(ev); Assert.Equal((int)ZoneEvent.Hurricane, ev[0].A); Assert.Equal((int)ZoneStage.Start, ev[0].B); Assert.Equal(r.Pve.HurricaneRadius, ev[0].V);
            float fromCentre = (s.HurricanePos - new Vec2(384f, 384f)).Len;
            Assert.InRange(fromCentre, 384f * 1.3f - 3f, 384f * 1.3f);  // 从产区外面进来
            // 把风眼挪到堡垒东边 60 米的空地上，三种单位摆在风里；另外三个躲在墙边 3 米处（PVE-09：离墙 6 米以内算躲好）；首领也在风里
            var open = new Vec2(c.X + t.FortHalf + 60f, c.Z);
            s.HurricanePos = new Vec2(c.X + t.FortHalf + 14f, c.Z);
            Put(s, p, s.HurricanePos.X + 10f, c.Z + 3f); s.E[p].Shield = 123f;
            int m = Native(s, r.Pve.NativeElite, s.HurricanePos.X + 10f, c.Z - 3f, true);
            int rb = Robot(s, 0, s.HurricanePos.X + 12f, c.Z);
            Put(s, p2, c.X + t.FortHalf + 3f, c.Z + 8f);
            int m2 = Native(s, r.Pve.NativeElite, c.X + t.FortHalf + 3f, c.Z - 8f, true);
            int rb2 = Robot(s, 1, c.X + t.FortHalf + 3f, c.Z + 12f);
            int boss = Boss(s, s.HurricanePos.X + 8f, c.Z + 8f, true);
            Assert.True(t.NearWall(s.E[p2].M.Pos, r.Pve.ShelterDist)); Assert.False(t.NearWall(s.E[p].M.Pos, r.Pve.ShelterDist));
            float fort = FortTotal(s);
            s.Step();
            float edge = 768f - r.Pve.HurricaneEdgeInset - r.Pve.HurricaneEdgeSpread - 0.1f;
            // 怪物、机器人：被卷向东边界，路上要“在风里转 2 秒 + 被抛出去 1 秒”（PVE-127；原先是 DisplaceSec，PVE-61），这一刻还在半路；没有伤害
            float carry = r.Pve.CarrySec(ZoneEvent.Hurricane);
            Assert.Equal(2f, r.Pve.HurricaneSpinSec); Assert.Equal(r.Pve.HurricaneSpinSec + r.Pve.HurricaneThrowSec, carry);
            Assert.True(s.E[m].CarryTo.X > edge && s.E[m].M.Pos.X < edge && s.E[m].Alive && s.E[m].Shield == EliteFull);
            Assert.True(s.E[rb].CarryTo.X > edge && s.E[rb].M.Pos.X < edge && s.E[rb].Alive);
            Assert.Equal(s.E[rb].CarryTo.X, s.E[rb].OrderPos.X);

            Assert.False(s.E[p].Alive);                                                       // 玩家：被卷走，过一会儿出现在边界
            Assert.True(s.E[p2].Alive && s.E[m2].M.Pos.X < c.X + 40f && s.E[rb2].M.Pos.X < c.X + 40f); // 躲好的三个都没动
            Assert.True(s.E[boss].M.Pos.X < c.X + 60f);                                       // 首领吹不动
            Assert.True(FortTotal(s) < fort);                                                 // 风罩住堡垒：拆墙
            var moved = log.Of(MatchEventType.Displaced);
            Assert.Equal(3, moved.Count);
            Assert.All(moved, e => Assert.Equal((int)ZoneEvent.Hurricane, e.B));
            s.HurricanePos = new Vec2(-500f, -500f);               // 风走远
            float mx0 = s.E[m].M.Pos.X;
            Run(s, carry * 0.5);
            Assert.InRange(s.E[m].M.Pos.X, mx0 + 1f, edge);        // 半路上：沿直线被带着走，不是瞬移
            Run(s, carry * 0.5 + 0.1);
            Assert.True(s.E[p].Alive && s.E[p].M.Pos.X > edge);
            Assert.True(s.E[m].M.Pos.X > edge && s.E[rb].M.Pos.X > edge && s.E[m].Shield == EliteFull); // 怪物、机器人也到了
            Assert.InRange(s.E[p].Shield, 123f, 126f);            // 护盾原样（只多了重新出现后几个 tick 的自然恢复）
            Assert.Equal(0, s.E[p].Deaths); Assert.Empty(log.Of(MatchEventType.Kill));
        }

        [Fact]
        public void SandwormEatsWhateverStandsOnTheQuicksandButNotWhatFliesAboveIt()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var t = s.Terrain;
            s.Step();
            // 预兆：这一轮沙虫要经过的那一段流沙带
            var warn = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(warn); Assert.Equal((int)ZoneEvent.Sandworm, warn[0].A); Assert.Equal((int)ZoneStage.Warning, warn[0].B);
            float x = s.WormCentreX, z = t.Curve(0, x);
            Assert.True(t.Quicksand(x, z));
            int p = s.SlotEntity[0], flyer = s.SlotEntity[1];
            Put(s, p, x, z);
            Put(s, flyer, x + 2f, z, 5f); s.E[flyer].M.Flight = MatchRuleSet.MaxFlight; s.E[flyer].M.Hover = true;  // 飞在流沙上空的玩家
            int m = Native(s, r.Pve.NativeElite, x - 2f, z, true);
            int air = Native(s, r.Pve.NativeFlyer, x + 4f, z, true);                                                // 飞行怪物
            int rb = Robot(s, 0, x - 4f, z);
            int dry = Native(s, r.Pve.NativeElite, x, z + r.Land.QuickHalfWidth + 20f, true);                        // 流沙带外面
            Assert.False(t.Quicksand(s.E[dry].M.Pos.X, s.E[dry].M.Pos.Z));
            Run(s, r.Pve.WormWarnSec - 0.5);
            Assert.True(s.E[p].Alive && s.E[m].Alive && s.E[rb].Alive);    // 10 秒预兆期间没事
            Assert.Empty(log.Of(MatchEventType.Kill));
            Run(s, r.Pve.WormPassSec + 1.0);
            Assert.False(s.E[p].Alive); Assert.False(s.E[m].Alive); Assert.False(s.E[rb].Alive);   // 玩家、怪物、机器人都被吃掉
            Assert.True(s.E[flyer].Alive && s.E[air].Alive && s.E[dry].Alive);
            var kills = log.Of(MatchEventType.Kill);
            Assert.Equal(3, kills.Count); Assert.All(kills, e => Assert.Equal(-1, e.A));
            var stages = log.Of(MatchEventType.ZoneEvent);
            Assert.Equal(3, stages.Count); Assert.Equal((int)ZoneStage.Start, stages[1].B); Assert.Equal((int)ZoneStage.End, stages[2].B);
            Assert.Equal(1, s.E[p].Deaths);
        }

        [Fact]
        public void SandwormEatsTheChiefToo()
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            r.Pve.MatchSec = 60f; r.Pve.BossLastSec = 59f;
            Log log;
            var s = Start(r, out log);
            Run(s, 1.1);
            Assert.Equal(PvePhase.Boss, s.Phase);
            float x = s.WormCentreX;
            Boss(s, x, s.Terrain.Curve(0, x), true);
            float full = r.Units[s.E[s.BossEntity].Unit].MaxShield;
            Run(s, r.Pve.WormWarnSec + r.Pve.WormPassSec);
            Assert.True(s.E[s.BossEntity].Alive);                  // 一轮只咬一口：扣总血量的四分之一（PVE-59）
            Assert.InRange(s.E[s.BossEntity].Shield, full * (1f - r.Pve.WormBossFraction) - 1f, full * (1f - r.Pve.WormBossFraction) + 1f);
            Assert.Equal(PvePhase.Boss, s.Phase);
            // 剩下的血不够一口：下一轮被咬死，对局立即结束
            s.E[s.BossEntity].Shield = full * r.Pve.WormBossFraction * 0.5f;
            for (int k = 0; k < 4 && s.E[s.BossEntity].Alive; k++)
            {
                Run(s, r.Pve.WormCycleSec - r.Pve.WormWarnSec - r.Pve.WormPassSec + 0.1);
                x = s.WormCentreX; Boss(s, x, s.Terrain.Curve(0, x), true);
                Run(s, r.Pve.WormWarnSec + r.Pve.WormPassSec);
            }
            Assert.False(s.E[s.BossEntity].Alive);
            Assert.Equal(PvePhase.Won, s.Phase);
        }

        [Fact]
        public void CanyonFloodWashesEveryoneToTheCanyonMouthAndTheWaterRisesInSteps()
        {
            var r = Quiet(Pve(Landform.Canyon, 1));
            r.Pve.FloodAtSec = 2f; r.Pve.FloodHoldUntilSec = 20f; r.Pve.FloodFallUntilSec = 30f;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain; var c = t.FortCentre;
            int p = s.SlotEntity[0];
            Put(s, p, c.X + 40f, c.Z); s.E[p].Shield = 200f;
            int m = Native(s, r.Pve.NativeElite, c.X + 44f, c.Z, true);
            int fl = Native(s, r.Pve.NativeFlyer, c.X + 48f, c.Z, true);
            int rb = Robot(s, 0, c.X + 52f, c.Z);
            float water0 = t.WaterLevel; int version0 = t.Version;
            var levels = new List<float>();
            Run(s, 2.1 + r.Pve.DisplaceSec, () => { if (levels.Count == 0 || levels[levels.Count - 1] != t.WaterLevel) levels.Add(t.WaterLevel); }); // 冲到出口要 DisplaceSec
            float mouth = 768f - r.Pve.FloodMouthInset - r.Pve.FloodMouthSpread - r.Pve.LandingSpread - 0.1f;
            foreach (int i in new[] { m, fl, rb })
            {
                Assert.True(s.E[i].M.Pos.X > mouth, "entity " + i + " is at x " + s.E[i].M.Pos.X);
                float off = Math.Abs(s.E[i].M.Pos.Z - t.Curve(t.NearestCurve(s.E[i].M.Pos.X, s.E[i].M.Pos.Z), s.E[i].M.Pos.X));
                Assert.True(off < r.Pve.FloodBankOffset + r.Pve.FloodBankSpread + r.Pve.LandingSpread + 1f);   // 在峡谷出口，中线旁边
                Assert.True(s.E[i].Alive);
            }
            Assert.Equal(4, log.Of(MatchEventType.Displaced).Count);
            Run(s, 0.2);
            Assert.True(s.E[p].Alive && s.E[p].M.Pos.X > mouth); Assert.Equal(0, s.E[p].Deaths);
            Assert.True(s.Flooded);
            // 水位：10 秒涨 1.2 米，每 0.25 米一级；停到第 20 秒，第 30 秒退回原样。水位变化的次数是有限的几次，不是每个 tick 一次
            Run(s, 10, () => { if (levels[levels.Count - 1] != t.WaterLevel) levels.Add(t.WaterLevel); });
            Assert.Equal(water0 + 1.25f, t.WaterLevel, 3);
            for (int k = 1; k < levels.Count; k++) Assert.Equal(r.Pve.WaterStep, levels[k] - levels[k - 1], 3);
            Assert.Equal(6, levels.Count);
            Run(s, 20);
            Assert.Equal(water0, t.WaterLevel);
            Assert.InRange(t.Version - version0, 10, 10);          // 5 级上去，5 级下来
        }

        [Fact]
        public void SparringBotsWaitForThePartyAndDoNotLockItOut()
        {
            // 服务器带 3 个陪练机器人、小队 1 人：机器人不抢先开战；真人进场后开战，机器人随后补进来
            var r = Pve(Landform.Plain, 1);
            var host = new ArenaHost(r, 3);
            double now = 0;
            Action<double> run = seconds => { for (int k = 0; k < (int)(seconds * r.TickHz); k++) { now += 1000.0 / r.TickHz; host.Tick(now); } };
            run(5);
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            int bots = 0; foreach (int e in host.Sim.SlotEntity) if (host.Sim.E[e].Deployed) bots++;
            Assert.Equal(0, bots);
            var pipe = new Pipe { Now = now }; var buf = new byte[64];
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), now);
            run(2);
            Assert.True(pipe.Core.Welcomed && pipe.Core.Entity >= 0 && pipe.Core.Rejected == 0);
            Assert.Equal(PvePhase.Swarm, host.Sim.Phase);
            int deployed = 0; foreach (int e in host.Sim.SlotEntity) if (host.Sim.E[e].Deployed) deployed++;
            Assert.Equal(4, deployed);                             // 真人 1 + 机器人 3
        }

        [Fact]
        public void AfterAMatchEndsTheServerStartsAnotherOneWithTheSamePlayers()
        {
            var p = Pve(Landform.Plain, 1).Params;
            p.Tuning = new[] { "Pve.MatchSec=6", "Pve.BossLastSec=3", "Pve.RematchAfterSec=2" };
            var r = MatchRuleSet.Create("pve-zone", p);
            var host = new ArenaHost(r, 0);
            var pipe = new Pipe(); var buf = new byte[64];
            double now = 0;
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), now);
            Action<double> run = seconds => { for (int k = 0; k < (int)(seconds * r.TickHz); k++) { now += 1000.0 / r.TickHz; pipe.Now = now; host.Tick(now); } };
            run(6.5);
            Assert.True(host.Sim.Ended); Assert.Equal(PvePhase.TimeUp, host.Sim.Phase); Assert.Equal(0, host.Rematches);
            var first = host.Sim;
            host.Sim.Damage(-1, -1, 0, host.Sim.FortBuildingEntity(0), r.Weapons[MatchRuleSet.WeaponEnvironment], WallFull * 2f, 0, 0, -1); // 上一局留下一个被毁的象限
            run(1.0);
            Assert.Same(first, host.Sim);                          // 还没到时间：不重开
            run(1.5);
            Assert.Equal(1, host.Rematches); Assert.NotSame(first, host.Sim);
            Assert.False(host.Sim.Ended); Assert.Equal(PvePhase.Swarm, host.Sim.Phase);   // 小队（1 人）已经在场：新的一局立刻开战
            Assert.Equal(r.Seed + 1, host.Rules.Seed);             // 换了随机种子，其余数值（连同覆盖）不变
            Assert.Equal(6f, host.Rules.Pve.MatchSec);
            Assert.Equal(0, host.Sim.FortBuildingsLost);                 // 堡垒完好如初
            var c = pipe.Core;
            Assert.True(c.Welcomed && c.Entity >= 0 && c.Rejected == 0);
            Assert.Null(MatchRuleSet.FirstDifference(host.Rules, c.Rules));
            Assert.True(c.Terrain.FortBuildingAlive(0));
            run(1.0);
            Assert.True(c.Alive); Assert.Equal(PvePhase.Swarm, c.Pve.Phase);
            Assert.InRange(host.Sim.MatchTick, 1, 3 * r.TickHz);
            run(8.0);                                              // 第二局也打完、又重开：可以一直打下去
            Assert.Equal(2, host.Rematches);
        }

        [Fact]
        public void TuningOverridesReachTheClientAndBadOnesAreRefusedWithAReason()
        {
            var p = Pve(Landform.Canyon, 2).Params;
            p.Tuning = new[] { "Pve.MatchSec=240", "Pve.HeavyEntryDist=70", "Units.native-chief.Speed=6", "Pve.Lands.Canyon.FlyerShare=0.5", "Pve.Civ.3.Squads=false", "MaxWalkSlope=1.2", "Weapons.rifle.Severs=false" };
            var r = MatchRuleSet.Create("pve-zone", p);
            Assert.Equal(240f, r.Pve.MatchSec); Assert.Equal(70f, r.Pve.HeavyEntryDist); Assert.Equal(6f, r.Units[r.Pve.NativeBoss].Speed);
            Assert.Equal(0.5f, r.Pve.Lands[(int)Landform.Canyon].FlyerShare); Assert.False(r.Pve.Civ[3].Squads); Assert.Equal(1.2f, r.MaxWalkSlope);
            Assert.False(r.Weapons[MatchRuleSet.WeaponRifle].Severs);
            // 握手：客户端按同样的名字、参数与覆盖造出完全相同的规则集；宿主接受这份规则集
            var host = new ArenaHost(r, 0);
            var pipe = new Pipe(); var buf = new byte[64];
            int id = host.Connect(pipe);
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "t"), 0);
            Assert.True(pipe.Core.Welcomed);
            Assert.Null(MatchRuleSet.FirstDifference(r, pipe.Core.Rules));
            Assert.Equal(240f, pipe.Core.Rules.Pve.MatchSec);
            // 写错的覆盖：报错并说出哪里不对，不悄悄忽略
            foreach (string bad in new[] { "Pve.NoSuchField=1", "Pve.MatchSec", "Pve.MatchSec=fast", "Units.no-such-unit.Speed=1", "Pve.Fort=3", "Units.native-chief=1" })
            {
                p.Tuning = new[] { bad };
                var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pve-zone", p));
                Assert.Contains(bad, ex.Message);
            }
            // 首领在指定的距离登场
            var q = Quiet(Pve(Landform.Plain, 1)); q.Pve.MatchSec = 20f; q.Pve.BossLastSec = 15f; q.Pve.HeavyEntryDist = 70f;
            Log log; var s = Start(q, out log);
            Run(s, 6);
            Assert.True(s.E[s.BossEntity].Alive);
            Assert.InRange((s.E[s.BossEntity].M.Pos - s.Terrain.FortCentre).Len, 60f, 80f);
        }

        [Fact]
        public void MonsterMeleeHasAWindupThatWalkingAwayDodgesAndAStaggerInterrupts()
        {
            // PVE-67：小怪的近战先举手（前摇），走完时目标还在够得着的范围里才打中
            var r = Quiet(Pve(Landform.Plain, 1));
            var claw = r.Weapons[r.Units[r.Pve.NativeGrunt].Weapon];
            Assert.True(claw.WindupSec > 0f);
            Log log;
            var s = Start(r, out log);
            var c = s.Terrain.FortCentre; float x = c.X + s.Terrain.FortHalf + 40f;
            int p = s.SlotEntity[0];
            int wind = (int)Math.Ceiling(claw.WindupSec * r.TickHz);
            Action<int> untilWinding = e => { for (int k = 0; k < 3 * r.TickHz && s.E[e].M.WindLeft == 0; k++) s.Step(); Assert.True(s.E[e].M.WindLeft > 0, "the monster never started its attack"); }; // 它要先发现目标
            // 1. 站着不动：举手期间不掉血、看得见前摇，走完挨打
            Put(s, p, x, c.Z); int m = Native(s, r.Pve.NativeGrunt, x + 1.5f, c.Z);
            untilWinding(m);
            Assert.Equal(p + 1, s.E[m].WindTargetPlus1);
            Assert.Equal(300f, s.E[p].Shield);
            for (int k = 0; k < wind + 1; k++) s.Step();
            Assert.InRange(s.E[p].Shield, 300f - claw.Damage, 300f - claw.Damage + 1f); // 挨了一下（之后护盾会慢慢回）
            // 2. 举手之后走开：落空
            s.E[m].Alive = false; Put(s, p, x, c.Z + 30f); s.E[p].Shield = 300f;
            int m2 = Native(s, r.Pve.NativeGrunt, x + 1.5f, c.Z + 30f);
            untilWinding(m2);
            Put(s, p, x - 4f, c.Z + 30f);
            for (int k = 0; k < wind + 1; k++) { Put(s, p, x - 4f, c.Z + 30f); s.Step(); }
            Assert.Equal(300f, s.E[p].Shield);
            // 3. 举手时被硬直：前摇取消，这一下不打出来
            s.E[m2].Alive = false; Put(s, p, x, c.Z + 60f);
            int m3 = Native(s, r.Pve.NativeGrunt, x + 1.5f, c.Z + 60f);
            untilWinding(m3);
            s.E[m3].M.StaggerLeft = wind + 3;
            for (int k = 0; k < wind + 2; k++) s.Step();
            Assert.Equal(300f, s.E[p].Shield); Assert.Equal(0, s.E[m3].WindTargetPlus1);
        }

        // ARC-R300（用户 2026-12-14：“要有收起和展开”）：攻击组件平时收着；射程里有敌人才展开，展开完了才出手；附近没敌人一段时间收回去；断电时停在原处
        [Fact]
        public void FortWeaponsStayRetractedUntilAnEnemyComesInRangeThenDeployFireAndRetractAgain()
        {
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.Fort.WeaponsFire = true;
            float range = r.Weapons[MatchRuleSet.WeaponVehicleLaser].Range;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            int b = t.FortBuildingAt(true, false);
            Run(s, 1);
            for (int k = 0; k < t.FortBuildings; k++) Assert.Equal(0f, s.FortArmDeploy01(k));   // 没有敌人：都收着
            Vec2 corner = t.FortBuildingCorner(b, 0f), dir = (corner - t.FortCentre).Normalized;
            int m = Native(s, r.Pve.NativeFlyer, corner.X + dir.X * (range - 5f), corner.Z + dir.Z * (range - 5f), true);
            float full = s.E[m].Shield;
            // 展开到一半：还不出手
            Run(s, r.Pve.Fort.ArmDeploySec * 0.5f);
            Assert.InRange(s.FortArmDeploy01(b), 0.3f, 0.7f);
            Assert.Equal(full, s.E[m].Shield);
            // 展开完了就打
            Run(s, r.Pve.Fort.ArmDeploySec * 0.5f + 0.6f);
            Assert.Equal(1f, s.FortArmDeploy01(b));
            Assert.True(s.E[m].Shield < full || !s.E[m].Alive, "deployed arms did not fire at a flyer in range");
            // 敌人没了：等 ArmRetractDelaySec 之前还展开着，之后收回去
            s.E[m].Alive = false;
            Run(s, r.Pve.Fort.ArmRetractDelaySec - 0.5f);
            Assert.Equal(1f, s.FortArmDeploy01(b));
            Run(s, 0.5f + r.Pve.Fort.ArmDeploySec + 0.2f);
            Assert.Equal(0f, s.FortArmDeploy01(b));
            // 断电（能源设施毁掉）：敌人来了也不展开
            for (int k = 0; k < t.FortBuildings; k++)
                if (t.Fort.Units[k].Kind == FacilityKind.Energy) s.Damage(-1, -1, 0, s.FortBuildingEntity(k), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 100f, 0, 0, -1);
            Run(s, 0.2);
            Assert.False(s.FortBuildingWorking(b));
            int m2 = Native(s, r.Pve.NativeFlyer, corner.X + dir.X * (range - 5f), corner.Z + dir.Z * (range - 5f), true);
            Run(s, r.Pve.Fort.ArmDeploySec + 0.5f);
            Assert.Equal(0f, s.FortArmDeploy01(b));
            Assert.True(s.E[m2].Alive);
        }

        [Fact]
        public void FortWeaponsShootTheNearestEnemyInRangeAndDieWithTheirWallBuilding()
        {
            // ARC-R298（取代 PVE-72 的占位炮台）：每栋外墙墙角上的火炮、激光炮打射程内最近的敌人，飞行的也打；那一栋被毁就不再开火
            var r = Quiet(Pve(Landform.Plain, 1));
            r.Pve.Fort.WeaponsFire = true;
            var tw = new WeaponDef { Range = Math.Max(r.Weapons[MatchRuleSet.WeaponVehicleCannon].Range, r.Weapons[MatchRuleSet.WeaponVehicleLaser].Range), CooldownSec = r.Weapons[MatchRuleSet.WeaponVehicleLaser].CooldownSec };   // 够得着的最远处、两下之间多久
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            int oct = s.Terrain.FortBuildingAt(true, false);
            Vec2 corner = t.FortBuildingCorner(oct, 0f);
            Vec2 opposite = t.FortBuildingCorner(s.Terrain.FortBuildingAt(false, true), 0f);
            float away = (opposite - corner).Len;
            Assert.True(away > tw.Range + 5f, "the fortress is too small for this test");
            // 放在这个角外面：只有这一角的两座（上下层）够得着
            Vec2 dir = (corner - t.FortCentre).Normalized;
            int m = Native(s, r.Pve.NativeFlyer, corner.X + dir.X * (tw.Range - 5f), corner.Z + dir.Z * (tw.Range - 5f), true);
            float full = s.E[m].Shield;
            Run(s, tw.CooldownSec * 2.5f);
            Assert.True(s.E[m].Shield < full || !s.E[m].Alive, "the turret did not fire at a flyer in range");
            // 射程之外：不打
            int far = Native(s, r.Pve.NativeGrunt, corner.X + dir.X * (tw.Range + 20f), corner.Z + dir.Z * (tw.Range + 20f), true);
            s.E[m].Alive = false;
            float farFull = s.E[far].Shield;
            Run(s, 2);
            Assert.Equal(farFull, s.E[far].Shield);
            // 这一角的上下两层都毁掉：进到射程里也没人打它
            s.Damage(-1, -1, 0, s.FortBuildingEntity(oct), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 2f, 0, 0, -1);
            s.Damage(-1, -1, 0, s.FortBuildingEntity(oct | 2), W(s, MatchRuleSet.WeaponEnvironment), WallFull * 2f, 0, 0, -1);
            Put(s, far, corner.X + dir.X * 3f, corner.Z + dir.Z * 3f);
            float d0 = float.MaxValue;
            for (int k = 0; k < s.Terrain.FortBuildings; k++) if (s.E[s.FortBuildingEntity(k)].Alive) d0 = Math.Min(d0, (t.FortBuildingCorner(k, 0f) - s.E[far].M.Pos).Len);
            Assert.True(d0 > tw.Range, "another corner is still in range: " + d0);
            Run(s, 2);
            Assert.Equal(farFull, s.E[far].Shield);
        }

        [Fact]
        public void WhoPushesWhomWhenBodiesOverlap()
        {
            // PVE-47、64：玩家挤开敌方怪物和能源动物，自己不动；穿过友军机器人；首领挤不动，谁碰到它谁被挡开（玩家也是）
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var c = s.Terrain.FortCentre; float x = c.X + s.Terrain.FortHalf + 40f;
            int p = s.SlotEntity[0], p2 = s.SlotEntity[1];
            Func<int, int, float> gap = (a, b2) => (s.E[a].M.Pos - s.E[b2].M.Pos).Len;
            // 敌方怪物
            Put(s, p, x, c.Z); int m = Native(s, r.Pve.NativeGrunt, x + 0.3f, c.Z, true);
            Vec2 at = s.E[p].M.Pos; s.Step();
            Assert.Equal(at.X, s.E[p].M.Pos.X); Assert.True(gap(p, m) >= r.Units[s.E[p].Unit].Radius + r.Units[r.Pve.NativeGrunt].Radius - 0.01f);
            s.E[m].Alive = false;
            // 能源动物（中立）：同样被挡开
            int an = s.AnimalFirst; Put(s, an, x + 0.3f, c.Z); s.E[an].M.StaggerLeft = 1000000;
            s.Step();
            Assert.Equal(at.X, s.E[p].M.Pos.X); Assert.True(gap(p, an) >= r.Units[s.E[p].Unit].Radius + r.Units[s.E[an].Unit].Radius - 0.01f);
            s.E[an].Alive = false;
            // 友军机器人、另一名玩家：互相穿过
            int rb = Robot(s, 0, x + 0.3f, c.Z); Put(s, p2, x - 0.3f, c.Z);
            Vec2 rAt = s.E[rb].M.Pos, p2At = s.E[p2].M.Pos; s.Step();
            Assert.Equal(at.X, s.E[p].M.Pos.X); Assert.Equal(rAt.X, s.E[rb].M.Pos.X); Assert.Equal(p2At.X, s.E[p2].M.Pos.X);
            s.E[rb].Alive = false; Put(s, p2, x, c.Z + 200f);
            // 首领：不让路；玩家、怪物碰到它都被挡到它的身体之外
            int boss = Boss(s, x + 2f, c.Z, true); Vec2 bAt = s.E[boss].M.Pos;
            int m2 = Native(s, r.Pve.NativeGrunt, x + 2f, c.Z + 2f, true);
            for (int k = 0; k < 5; k++) s.Step();
            float br = r.Units[s.E[boss].Unit].Radius;
            Assert.Equal(bAt.X, s.E[boss].M.Pos.X); Assert.Equal(bAt.Z, s.E[boss].M.Pos.Z);
            Assert.True(gap(p, boss) >= br + r.Units[s.E[p].Unit].Radius - 0.01f, "player is inside the chief: " + gap(p, boss));
            Assert.True(gap(m2, boss) >= br + r.Units[r.Pve.NativeGrunt].Radius - 0.01f, "monster is inside the chief: " + gap(m2, boss));
            // 悬停在首领头顶之上的玩家碰不到它
            Put(s, p, x + 2f, c.Z, r.Units[s.E[boss].Unit].Height + 1f); s.E[p].M.Hover = true; Vec2 above = s.E[p].M.Pos;
            s.Step();
            Assert.Equal(above.X, s.E[p].M.Pos.X);
        }

        [Fact]
        public void PlayersCannotWalkDeeperIntoTheEdgeBufferButCanWalkOutOfIt()
        {
            // PVE-53：场地边缘留一圈玩家不能主动到达的缓冲带；被卷进去的可以走出来
            var r = Quiet(Pve(Landform.Plain, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain; float b = r.EdgeBuffer, z = 384f, y = t.FieldHeight(b + 1f, z);
            Assert.True(b > 0f);
            var zones = new List<ZoneVolume>();
            Assert.False(PlayerMotor.Blocked(0, new Vec2(b + 2f, z), b + 1f, z, 0.45f, t, zones, 0, y));   // 缓冲带之外：照常走
            Assert.True(PlayerMotor.Blocked(0, new Vec2(b + 0.2f, z), b - 0.2f, z, 0.45f, t, zones, 0, y)); // 往缓冲带里走：挡住
            Assert.True(PlayerMotor.Blocked(0, new Vec2(b - 2f, z), b - 2.5f, z, 0.45f, t, zones, 0, y));   // 已经在里面：不能更深
            Assert.False(PlayerMotor.Blocked(0, new Vec2(b - 2f, z), b - 1.5f, z, 0.45f, t, zones, 0, y));  // 但可以往外走
            Assert.Equal(0f, MatchRuleSet.PublicArena().EdgeBuffer);                                      // 八角笼没有缓冲带
        }

        [Fact]
        public void RisingWaterCarriesWhoeverItCoversBackToTheShoreTheyLastStoodOn()
        {
            // PVE-55：水涨上来漫过站着的单位时，把他送回最近站过的干地；路上要 DisplaceSec，期间不能行动。飞着的不受影响
            var r = Quiet(Pve(Landform.Canyon, 1));
            r.Pve.FloodAtSec = 2f; r.Pve.FloodHoldUntilSec = 40f; r.Pve.FloodFallUntilSec = 50f;
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            Run(s, 2.1 + r.Pve.DisplaceSec + 0.2);                 // 暴雨开始，所有人先被冲到出口
            int washed = log.Of(MatchEventType.Displaced).Count;
            // 在谷底找一处现在还不深、涨到头会变深的地方；旁边的岸是干的
            float x = 300f, zc = t.Curve(0, x), peak = t.WaterLevel + r.Pve.FloodRise;
            float z = zc;
            for (float d = 0f; d < 60f; d += 0.5f) { z = zc + d; float g = t.FieldHeight(x, z); if (t.WaterLevel - g <= r.DeepWaterDepth - 0.3f && peak - g > r.DeepWaterDepth + 0.2f) break; }
            Assert.True(t.WaterDepth(x, z) <= r.DeepWaterDepth && peak - t.FieldHeight(x, z) > r.DeepWaterDepth, "no spot on the canyon floor that the flood will cover");
            int m = Native(s, r.Pve.NativeElite, x, z, true); s.E[m].M.StaggerLeft = 100000; // 站着不动
            int fl = Native(s, r.Pve.NativeFlyer, x, z + 1f, true); s.E[fl].M.StaggerLeft = 100000;
            int p = s.SlotEntity[0]; Put(s, p, x + 3f, z);
            Run(s, r.Pve.FloodRiseSec + r.Pve.DisplaceSec + 0.5);
            var moved = log.Of(MatchEventType.Displaced);
            int nm = 0, np = 0, nf = 0;
            for (int k = washed; k < moved.Count; k++) { if (moved[k].A == m) nm++; if (moved[k].A == p) np++; if (moved[k].A == fl) nf++; Assert.Equal((int)ZoneEvent.Flood, moved[k].B); }
            Assert.True(nm >= 1 && np >= 1, "monster moved " + nm + " times, player " + np); // 水一级一级涨，岸一步一步退：可能被送不止一次
            Assert.Equal(0, nf);                                   // 飞行怪物没有
            foreach (int i in new[] { m, p })
            {
                Assert.True(s.E[i].Alive);
                Assert.True(t.WaterDepth(s.E[i].M.Pos.X, s.E[i].M.Pos.Z) <= r.DeepWaterDepth, "entity " + i + " is still in deep water");
            }
            Assert.InRange(s.E[fl].M.Pos.X, x - 3f, x + 3f);       // 飞行怪物还在原处（只被旁边的单位挤开一点）
            Assert.Equal(0, s.E[p].Deaths);
        }

        [Fact]
        public void TideOpensLandBridgesForGroundUnitsAndClosesThemAgain()
        {
            var r = Quiet(Pve(Landform.Archipelago, 1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            Assert.True(t.Islands.Length > 1);
            var field = new DistanceField(t.NavN);
            Func<bool> linked = () =>
            {
                field.Build(t, (int)(t.FortCentre.X / t.NavCell), (int)(t.FortCentre.Z / t.NavCell));
                bool any = false;
                for (int k = 1; k < t.Islands.Length; k++) any |= field.Reached(t.Islands[k]);
                return any;
            };
            Assert.False(linked());                                // 开局：各岛被海隔开，地面单位过不来
            int versions0 = t.Version;
            Run(s, 300);
            Assert.Equal(2.5f, t.WaterLevel, 3); Assert.False(linked()); Assert.False(s.LandBridges);
            Run(s, 301);
            Assert.Equal(-3.25f, t.WaterLevel, 3);                 // 退潮（-3.2 取到 0.25 的台阶上）
            Assert.True(s.LandBridges); Assert.True(linked());     // 沙脊露出水面：走得过来
            // 沙脊上的一点：开局在深水里，现在玩家、怪物、机器人都走得上去（同一条通行规则）
            Vec2 ridge = new Vec2(0, 0); bool found = false;
            for (int k = 1; k < t.Islands.Length && !found; k++)
                for (float u = 0.05f; u < 0.95f && !found; u += 0.01f)
                {
                    var q = t.Islands[0] + (t.Islands[k] - t.Islands[0]) * u;
                    if (t.FieldHeight(q.X, q.Z) < -r.DeepWaterDepth - 0.3f && t.WaterDepth(q.X, q.Z) <= 0f && !t.Steep(q.X, q.Z)) { ridge = q; found = true; }
                }
            Assert.True(found);
            float ry = t.FieldHeight(ridge.X, ridge.Z);
            foreach (float radius in new[] { r.Units[Rifle].Radius, r.Units[r.Pve.NativeGrunt].Radius, r.Units[MatchRuleSet.UnitRobotMelee].Radius })
                Assert.False(t.MoveBlocked(0, ridge.X - 0.3f, ridge.Z, ridge.X, ridge.Z, radius, t.FieldHeight(ridge.X - 0.3f, ridge.Z)));
            var tide = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(tide); Assert.Equal((int)ZoneEvent.Tide, tide[0].A); Assert.Equal((int)ZoneStage.Start, tide[0].B);
            Run(s, 250);                                           // 第 851 秒：潮水回来了
            Assert.Equal(0f, t.WaterLevel); Assert.False(s.LandBridges); Assert.False(linked());
            Assert.True(t.WaterDepth(ridge.X, ridge.Z) > r.DeepWaterDepth);
            Assert.Equal(2, log.Of(MatchEventType.ZoneEvent).Count);
            // 851 秒里水位只变了几十次（每 0.25 米一级），不是两万五千次
            Assert.InRange(t.Version - versions0, 40, 60);
        }

        [Fact]
        public void ArchipelagoHasOnlyFlyersUntilTheLandBridgesAndRuinsOnlyGroundUnitsUntilTheRoofBreaks()
        {
            // 群岛平时只有飞行怪物（WLD-96）
            var isles = UnitsSeen(1, Landform.Archipelago, 40);
            Assert.Single(isles); Assert.Contains(MatchRuleSet.UnitNativeFlyer, isles);
            var rules = Pve(Landform.Archipelago, 1);
            Assert.Equal(rules.Land.TideLowSec, rules.Pve.Lands[(int)Landform.Archipelago].GroundFromSec);
            Assert.Equal(rules.Land.TideLowSec + rules.Land.TideHoldSec, rules.Pve.Lands[(int)Landform.Archipelago].GroundUntilSec);
            // 遗迹平时只有地面怪物（WLD-97）
            var ruins = UnitsSeen(1, Landform.Ruins, 40);
            Assert.Single(ruins); Assert.Contains(MatchRuleSet.UnitNativeGrunt, ruins);
        }

        [Fact]
        public void RoofBreakDropsDebrisOnEveryoneUnderItAndLetsTheFlyersIn()
        {
            var r = Pve(Landform.Ruins, 1);
            r.Pve.Lands[(int)Landform.Ruins].FlyersFromSec = 20f;
            r.Pods.ProduceEverySec = 1e6f; r.Pve.Animals.FirstSec = 1e6f; r.Units[MatchRuleSet.UnitFortBuilding].MaxShield = 1e9f;
            Log log;
            var s = Start(r, out log, Rifle, Sword);
            var t = s.Terrain; var hole = t.RoofHole;
            int p = s.SlotEntity[0], p2 = s.SlotEntity[1];
            bool flyerBefore = false;
            Run(s, 19.5, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeFlyer) flyerBefore = true; });
            Assert.False(flyerBefore); Assert.False(s.RoofBroken);
            for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Kind == EntityKind.Monster) s.E[i].Alive = false;   // 清场：只看落石
            Put(s, p, hole.X + 3f, hole.Z); s.E[p].Shield = 300f;
            int m = Native(s, r.Pve.NativeElite, hole.X - 3f, hole.Z, true);
            int rb = Robot(s, 0, hole.X, hole.Z + 3f);
            Put(s, p2, hole.X + r.Pve.RoofBreakRadius + 6f, hole.Z); s.E[p2].Shield = 300f;                      // 破口范围之外
            float robotFull = s.E[rb].Shield;
            Run(s, 0.6);
            Assert.True(s.RoofBroken);
            Assert.True(s.E[p].Shield >= 299f);                                                                    // 破顶不造成伤害（PVE-60）：玩家
            Assert.True(s.E[m].Shield >= EliteFull - 30f);                                                             // 怪物（刚涌进来的飞行怪物可能已经开火，所以留一点余量）
            Assert.True(s.E[rb].Shield >= robotFull - 30f);                                // 机器人
            Assert.True(s.E[p2].Shield >= 299f);
            var ev = log.Of(MatchEventType.ZoneEvent);
            Assert.Single(ev); Assert.Equal((int)ZoneEvent.RoofBreak, ev[0].A); Assert.Equal(hole.X, ev[0].X);
            // 破顶之后：飞行怪物从破口涌入
            var entered = new List<Vec2>(); var known = new HashSet<int>();
            Run(s, 15, () => { for (int i = 0; i < s.BossEntity; i++) if (s.E[i].Alive && s.E[i].Unit == r.Pve.NativeFlyer && known.Add(i)) entered.Add(s.E[i].M.Pos); });
            Assert.True(entered.Count >= 3);
            Assert.All(entered, q => Assert.True(Vec2.DistSq(q, hole) < 10f * 10f));
            Assert.Equal(MatchRuleSet.OctagonCeiling, r.Ceiling); // 限高不解除（WLD-121）
        }

        // ------------------------------------------------------------------ 首领的可破坏部位（PVE-17 至 26）

        static Simulation BossFight(out Log log, out int boss, params int[] units)
        {
            var r = Quiet(Pve(Landform.Desert, 1));
            var s = Start(r, out log, units);
            var c = s.Terrain.FortCentre;
            boss = Boss(s, c.X + 80f, c.Z, true);
            return s;
        }

        [Fact]
        public void PartDamageIsCountedApartFromBodyHealthAndBreaksAtSixPercent()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Hammer);
            int p = s.SlotEntity[0];
            var hammer = W(s, MatchRuleSet.WeaponHammer);
            float max = s.Rules.Units[s.E[boss].Unit].MaxShield;
            Assert.Equal(15000f, max);
            // 打在头上 899：总血量少 899，头没破；别的部位没有累计
            s.Damage(p, 0, 0, boss, hammer, 899f, 0, 0, MatchRuleSet.PartHead);
            Assert.Equal(max - 899f, s.E[boss].Shield);
            Assert.Equal(899f, s.Parts[boss][MatchRuleSet.PartHead].BreakDamage); Assert.Equal(PartState.Intact, s.Parts[boss][MatchRuleSet.PartHead].Stage);
            for (int k = 1; k < 7; k++) Assert.Equal(0f, s.Parts[boss][k].BreakDamage);
            // 没打在部位上的伤害只扣总血量
            s.Damage(p, 0, 0, boss, hammer, 3000f, 0, 0, -1);
            Assert.Equal(max - 3899f, s.E[boss].Shield); Assert.Equal(899f, s.Parts[boss][MatchRuleSet.PartHead].BreakDamage);
            Assert.Empty(log.Of(MatchEventType.PartBroken));
            // 再 1 点：累计到总血量的 6%（900），头被破坏。总血量还剩一大半
            s.Damage(p, 0, 0, boss, hammer, 1f, 0, 0, MatchRuleSet.PartHead);
            Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartHead].Stage);
            Assert.Equal(max - 3900f, s.E[boss].Shield);
            var broke = log.Of(MatchEventType.PartBroken);
            Assert.Single(broke); Assert.Equal(p, broke[0].A); Assert.Equal(boss, broke[0].B); Assert.Equal(MatchRuleSet.PartHead, broke[0].C); Assert.Equal(MatchRuleSet.MatCrest, broke[0].D);
            var drop = log.Of(MatchEventType.MaterialDrop);
            Assert.Single(drop); Assert.Equal(p, drop[0].A); Assert.Equal(MatchRuleSet.MatCrest, drop[0].C); Assert.Equal(MatchRuleSet.PartHead, drop[0].D);
            Assert.Equal(1, s.PartsBroken); Assert.Equal(0, s.PartsSevered);
            // 部位的事件位置就是那个部位（头在 8 米多高处，朝向前方半米）
            Assert.Equal(s.E[boss].M.Pos.X + 0.5f, broke[0].X, 2);
            // 首领的血量打空了，部位状态不影响死亡；部位不会因为总血量低而自己破
            Assert.Equal(PartState.Intact, s.Parts[boss][MatchRuleSet.PartChest].Stage);
        }

        [Fact]
        public void SwordRifleAndLaserSeverHammerAndGrenadeOnlyBreak()
        {
            foreach (int weapon in new[] { MatchRuleSet.WeaponHammer, MatchRuleSet.WeaponGrenade, MatchRuleSet.WeaponSword, MatchRuleSet.WeaponRifle, MatchRuleSet.WeaponLaser, MatchRuleSet.WeaponClaw })
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Rifle);
                int p = s.SlotEntity[0];
                var w = W(s, weapon);
                int tail = MatchRuleSet.PartTail;
                // 任何武器都能破坏
                s.Damage(p, 0, 0, boss, w, 900f, 0, 0, tail);
                Assert.Equal(PartState.Broken, s.Parts[boss][tail].Stage);
                Assert.Single(log.Of(MatchEventType.PartBroken));
                // 破坏那一下多出来的不带进断裂；之后再打总血量的 9%（1350）。打已破坏的部位有 1.5 倍加成（PVE-93），断裂按加成后的伤害累计：898 × 1.5 = 1347，再 2 × 1.5 = 3
                s.Rules.Pve.BrokenPartDamageMul = 1.5f;   // 这条测的是机制，倍率在这里写定（默认值是 1.3，PVE-96）
                s.Damage(p, 0, 0, boss, w, 898f, 0, 0, tail);
                Assert.Equal(PartState.Broken, s.Parts[boss][tail].Stage);
                s.Damage(p, 0, 0, boss, w, 2f, 0, 0, tail);
                bool severs = weapon == MatchRuleSet.WeaponSword || weapon == MatchRuleSet.WeaponRifle || weapon == MatchRuleSet.WeaponLaser;
                Assert.Equal(severs ? PartState.Severed : PartState.Broken, s.Parts[boss][tail].Stage);
                Assert.Equal(severs ? 1350f : 0f, s.Parts[boss][tail].SeverDamage);   // 不能断裂的武器，伤害根本不计入断裂
                Assert.Equal(severs ? 1 : 0, log.Of(MatchEventType.PartSevered).Count);
                Assert.Equal(severs ? 2 : 1, log.Of(MatchEventType.MaterialDrop).Count);
                if (severs)
                {
                    var e = log.Of(MatchEventType.PartSevered)[0];
                    Assert.Equal(tail, e.C); Assert.Equal(MatchRuleSet.MatTail, e.D); Assert.Equal(1, s.PartsSevered);
                }
                // 锤子打了再多也断不了；之后换剑，从 0 开始累计断裂
                s.Damage(p, 0, 0, boss, w, 3000f, 0, 0, tail);
                Assert.Equal(severs ? PartState.Severed : PartState.Broken, s.Parts[boss][tail].Stage);
                Assert.Equal(15000f - 900f - 1350f - 4500f, s.E[boss].Shield);   // 总血量：破坏之前照常扣，破坏之后打这个部位都是 1.5 倍（PVE-93）
            }
        }

        [Fact]
        public void HandsAndFeetAreArmourOnlyAndNeverSevered()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword);
            int p = s.SlotEntity[0];
            var sword = W(s, MatchRuleSet.WeaponSword);
            foreach (int part in new[] { MatchRuleSet.PartHandL, MatchRuleSet.PartHandR, MatchRuleSet.PartFootL, MatchRuleSet.PartFootR, MatchRuleSet.PartHead, MatchRuleSet.PartChest })
            {
                s.E[boss].Shield = 15000f;
                s.Damage(p, 0, 0, boss, sword, 900f, 0, 0, part);
                Assert.Equal(PartState.Broken, s.Parts[boss][part].Stage);
                s.Damage(p, 0, 0, boss, sword, 6000f, 0, 0, part);   // 能断裂的武器再打 40% 的血量
                Assert.Equal(PartState.Broken, s.Parts[boss][part].Stage);
                Assert.Equal(0f, s.Parts[boss][part].SeverDamage);
            }
            Assert.Equal(6, s.PartsBroken); Assert.Equal(0, s.PartsSevered); Assert.Empty(log.Of(MatchEventType.PartSevered));
        }

        [Fact]
        public void BrokenAndSeveredPartsChangeTheChief()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Rifle);
            int p = s.SlotEntity[0];
            var rifle = W(s, MatchRuleSet.WeaponRifle);
            var c = s.Terrain.FortCentre;
            s.E[boss].M.StaggerLeft = 0;
            Put(s, p, c.X + 80f + 3.5f, c.Z);                       // 玩家贴着首领站：首领出手打他
            // 完好时：一拳 60，走路每秒 3 米
            float before = 300f; s.E[p].Shield = before;
            double hitAt = -1;
            for (int k = 0; k < 90 && hitAt < 0; k++) { s.Step(); if (s.E[p].Shield < before - 30f) hitAt = before - s.E[p].Shield; }
            Assert.InRange(hitAt, 59.5, 60.5);
            // 两只手的护甲都破了：出手伤害 0.8 × 0.8
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartHandL);
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartHandR);
            s.E[p].Shield = 300f; hitAt = -1;
            for (int k = 0; k < 90 && hitAt < 0; k++) { float sh = s.E[p].Shield; s.Step(); if (s.E[p].Shield < sh - 20f) hitAt = sh - s.E[p].Shield; }
            Assert.InRange(hitAt, 60 * 0.64 - 0.5, 60 * 0.64 + 0.5);
            // 打已经破坏的部位有加成（PVE-93，任何部位都一样；倍率在这里写定为 1.5，默认值是 1.3）；打还完好的部位不变
            s.Rules.Pve.BrokenPartDamageMul = 1.5f;
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartChest);
            float hp = s.E[boss].Shield;
            s.Damage(p, 0, 0, boss, rifle, 100f, 0, 0, MatchRuleSet.PartChest);
            Assert.Equal(hp - 150f, s.E[boss].Shield);
            s.Damage(p, 0, 0, boss, rifle, 100f, 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(hp - 250f, s.E[boss].Shield);
            // 脚的护甲破一只：移速 0.8；玩家走远，首领追
            Put(s, p, c.X + 80f + 18f, c.Z);
            Run(s, 0.5);
            Assert.Equal(3f, s.E[boss].M.Vel.Len, 3);
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartFootL);
            Run(s, 0.1);
            Assert.Equal(3f * 0.8f, s.E[boss].M.Vel.Len, 3);
            // 头被破坏：当场硬直 3 秒（走统一的硬直函数：发硬直事件，期间不动）
            int staggers = log.Count(MatchEventType.Stagger);
            s.Damage(p, 0, 0, boss, rifle, 900f, 0, 0, MatchRuleSet.PartHead);
            var st = log.Of(MatchEventType.Stagger);
            Assert.Equal(staggers + 1, st.Count); Assert.Equal(boss, st[st.Count - 1].B); Assert.Equal(3f, st[st.Count - 1].V);
            Run(s, 1);
            Assert.True(s.E[boss].M.StaggerLeft > 0); Assert.Equal(0f, s.E[boss].M.Vel.Len);
            Run(s, 2.2);
            Assert.Equal(0, s.E[boss].M.StaggerLeft);
            // 断尾：够得着的距离乘 0.7。玩家站在 4 米处（首领的拳够 5 米）：断尾前挨打，断尾后（3.5 米）打不到，首领得再靠近
            s.Damage(p, 0, 0, boss, rifle, 900f - 100f, 0, 0, MatchRuleSet.PartTail);
            s.Damage(p, 0, 0, boss, rifle, 1350f, 0, 0, MatchRuleSet.PartTail);
            Assert.Equal(PartState.Severed, s.Parts[boss][MatchRuleSet.PartTail].Stage);
            Assert.Equal(6, s.PartsBroken); Assert.Equal(1, s.PartsSevered);
            Assert.Equal(7, log.Count(MatchEventType.MaterialDrop));
        }

        [Fact]
        public void HitGeometryDecidesWhichPartIsStruckThroughTheRealHitPath()
        {
            Log log; int boss;
            var s = BossFight(out log, out boss, Sword, Rifle, Rifle, Sword);
            var b = s.E[boss].M.Pos;                               // 首领朝东（朝向 0）：左手、左脚在北（+z），尾巴在西
            int front = s.SlotEntity[0], shooter = s.SlotEntity[1], auto = s.SlotEntity[2], behind = s.SlotEntity[3];
            var parts = s.Parts[boss];
            // 1. 单手剑，站在左前方的地面上朝左脚砍：累计在左脚上
            Put(s, front, b.X + 4.6f, b.Z + 1.5f);
            Press(s, front, 3.14159265f, InputCmd.Light, 40);
            Assert.True(parts[MatchRuleSet.PartFootL].BreakDamage >= 40f, "left foot took " + parts[MatchRuleSet.PartFootL].BreakDamage);
            for (int k = 0; k < 7; k++) if (k != MatchRuleSet.PartFootL) Assert.Equal(0f, parts[k].BreakDamage);
            float body = 15000f - s.E[boss].Shield;
            Assert.Equal(parts[MatchRuleSet.PartFootL].BreakDamage, body);          // 同一笔伤害：总血量与部位各记一次
            Put(s, front, b.X + 300f, b.Z);
            // 2. 单手剑从背后砍：尾巴
            Put(s, behind, b.X - 6f, b.Z);
            Press(s, behind, 0f, InputCmd.Light, 40);
            Assert.True(parts[MatchRuleSet.PartTail].BreakDamage >= 40f);
            Assert.Equal(0f, parts[MatchRuleSet.PartHead].BreakDamage); Assert.Equal(0f, parts[MatchRuleSet.PartChest].BreakDamage);
            Put(s, behind, b.X - 300f, b.Z);
            // 3. 步枪自己取俯仰，从正前方 14 米处瞄头（8.2 米高）：只有头在累计。站在地面的近战够不着头
            Put(s, shooter, b.X + 14f, b.Z);
            float pitch = (float)Math.Atan2(8.2f - s.Rules.SightHeight, 14f - 0.5f);
            Press(s, shooter, 3.14159265f, InputCmd.Light, 60, pitch);
            Assert.True(parts[MatchRuleSet.PartHead].BreakDamage >= 28f, "head took " + parts[MatchRuleSet.PartHead].BreakDamage);
            Assert.Equal(0f, parts[MatchRuleSet.PartChest].BreakDamage);
            // 压低枪口瞄胸（5 米高）：胸
            float chest = (float)Math.Atan2(5f - s.Rules.SightHeight, 14f);
            Press(s, shooter, 3.14159265f, 0, 20, chest);            // 松开一会儿：还在路上的那几发先落到头上
            float head0 = parts[MatchRuleSet.PartHead].BreakDamage;
            Press(s, shooter, 3.14159265f, InputCmd.Light, 60, chest);
            Assert.True(parts[MatchRuleSet.PartChest].BreakDamage >= 28f);
            Assert.Equal(head0, parts[MatchRuleSet.PartHead].BreakDamage);
            Put(s, shooter, b.X + 300f, b.Z + 50f);
            // 4. 俯仰交给服务器（俯视视角）：瞄准线上的几个部位里先打还有进度的——头破了之后自动轮到胸
            parts[MatchRuleSet.PartHead].Stage = PartState.Broken; parts[MatchRuleSet.PartChest].Stage = PartState.Broken;
            float tail0 = parts[MatchRuleSet.PartTail].BreakDamage;
            Put(s, auto, b.X + 11f, b.Z);                           // 近一些：尾巴在首领身后 3 米多，要在步枪的射程里
            Press(s, auto, 3.14159265f, InputCmd.Light, 60);
            Assert.True(parts[MatchRuleSet.PartTail].BreakDamage > tail0 + 20f);   // 头、胸都没有进度可打了：同一条线上剩下的是尾巴
            // 5. 机器人的攻击只扣首领的血，不计入任何部位（PVE-62）
            int rb = s.Pods[0].First; Put(s, rb, b.X + 4.2f, b.Z - 1.5f);
            s.E[rb].Unit = MatchRuleSet.UnitRobotMelee; s.E[rb].Order = RobotOrderKind.Move; s.E[rb].OrderPos = s.E[rb].M.Pos;
            Put(s, auto, b.X + 300f, b.Z - 50f);
            float footBefore = parts[MatchRuleSet.PartFootR].BreakDamage, bodyBefore = s.E[s.BossEntity].Shield;
            Run(s, 4);
            Assert.True(s.E[s.BossEntity].Shield <= bodyBefore - 25f, "the robot did not hurt the chief");
            Assert.Equal(footBefore, parts[MatchRuleSet.PartFootR].BreakDamage);
            Assert.Equal(0f, parts[MatchRuleSet.PartHandL].BreakDamage);
        }

        [Fact]
        public void TheChiefIsStaggeredAndLagCompensatedLikeAnyOtherUnit()
        {
            // 首领先在 A 处，然后一下子到了 12 米外的 B 处。玩家朝 A 开枪：
            // 带着“我的画面还停在它在 A 的那个 tick”时瞄中（延迟补偿对怪物同样生效，PVE-35），弹道锁定后追到 B 处命中；不带画面时间则按现在的位置判，打空
            foreach (bool compensated in new[] { true, false })
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Rifle);
                int p = s.SlotEntity[0];
                var a = s.E[boss].M.Pos;
                Put(s, p, a.X + 14f, a.Z);
                Run(s, 0.5);
                int sawAt = s.Tick;                                // 这个 tick 结束时首领还在 A
                Put(s, boss, a.X, a.Z + 12f);
                float pitch = (float)Math.Atan2(5f - s.Rules.SightHeight, 14f);
                for (int k = 0; k < 8; k++)
                {
                    s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, InputCmd.Light).WithVertical(0f, pitch, false), seq++, 0, compensated ? sawAt : -1f);
                    s.Step();
                }
                for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 3.14159265f, 0), seq++, 0, -1f); s.Step(); }
                if (compensated) Assert.True(s.E[boss].Shield < 15000f, "the shot aimed at where the chief was on the shooter's screen missed");
                else Assert.Equal(15000f, s.E[boss].Shield);
            }
            // 硬直：统一的硬直函数对首领生效（PVE-34）。双手锤的终结技打在首领身上：首领硬直
            {
                Log log; int boss;
                var s = BossFight(out log, out boss, Hammer);
                int p = s.SlotEntity[0];
                s.E[boss].M.StaggerLeft = 0; s.E[boss].Target = -1;
                var b = s.E[boss].M.Pos;
                Put(s, p, b.X + 4.6f, b.Z + 1.5f); s.E[p].Shield = 1e6f;
                s.E[p].M.Momentum = 2; s.E[p].M.LastAct = PlayerMotor.ActHeavy; s.E[p].M.ChainLeft = 200; // 攒着两层势能、上一个动作是重击：接轻击就是终结技
                Press(s, p, 3.14159265f, InputCmd.Light, 12);
                var st = log.Of(MatchEventType.Stagger);
                Assert.True(st.Count >= 1 && st[0].B == boss && st[0].V > 0f, "the hammer finisher did not stagger the chief");
                Run(s, 0.1);
                Assert.True(s.E[boss].M.StaggerLeft > 0);
                Assert.Equal(0f, s.E[boss].M.Vel.Len);
            }
        }

        // ------------------------------------------------------------------ 联网：四名玩家、中途加入、对局状态

        sealed class Pipe : IOutbox
        {
            public ClientCore Core = new ClientCore(); public double Now; public int Bytes;
            public void Send(byte[] data, int len) { Bytes += len; Core.OnMessage(data, len, Now); }
        }

        [Fact]
        public void TheMatchStartsWhenThePartyOfFourIsInAndNobodyJoinsAfterThat()
        {
            var r = Pve(Landform.Plain, 3, 1, 4);
            var host = new ArenaHost(r, 0);
            var pipes = new List<Pipe>(); var ids = new List<int>();
            var buf = new byte[64];
            double now = 0;
            Action<int> join = unit =>
            {
                var pipe = new Pipe { Now = now };
                int id = host.Connect(pipe);
                host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(unit));
                host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p" + pipes.Count), now);
                pipes.Add(pipe); ids.Add(id);
            };
            Action<double> run = seconds =>
            {
                for (int k = 0; k < (int)(seconds * r.TickHz); k++)
                {
                    now += 1000.0 / r.TickHz;
                    foreach (var p in pipes) p.Now = now;
                    host.Tick(now);
                }
            };
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            // 小队四人陆续到场：人没到齐不开战（PVE-63）
            join(Rifle); run(20);
            Assert.Equal(PvePhase.None, host.Sim.Phase);
            join(Sword); run(15);
            join(MatchRuleSet.UnitLaser); run(10);
            Assert.Equal(PvePhase.None, host.Sim.Phase); Assert.Equal(0, host.Sim.MatchTick);
            join(Hammer); run(5);
            Assert.Equal(PvePhase.Swarm, host.Sim.Phase);
            // 开战之后毁掉一个象限：在场的人看到的地形里，那一角的墙不在了
            int gone = host.Sim.Terrain.FortBuildingAt(true, false);
            host.Sim.Damage(-1, -1, 0, host.Sim.FortBuildingEntity(gone), r.Weapons[MatchRuleSet.WeaponEnvironment], WallFull * 2f, 0, 0, -1);
            run(5);
            Assert.Equal(4, host.SessionCount);
            int matchTick = host.Sim.MatchTick;
            Assert.InRange(matchTick, 10 * r.TickHz - 1, 10 * r.TickHz); // 时钟从第四个人入场算起
            // 开战后再来的人被拒绝，并被告知原因（PVE-51）
            var late = new Pipe { Now = now };
            int lateId = host.Connect(late);
            host.SetSavedLoadout(lateId, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(lateId, buf, late.Core.WriteHello(buf, 0, Proto.TierNone, "late"), now);
            run(0.5);
            Assert.Equal(Proto.RejectInProgress, late.Core.Rejected); Assert.False(late.Core.Welcomed);
            for (int k = 0; k < 4; k++)
            {
                var c = pipes[k].Core;
                Assert.True(c.Welcomed && c.Entity >= 0 && c.Faction == 0);
                Assert.Null(MatchRuleSet.FirstDifference(host.Rules, c.Rules));
                Assert.Equal(3, c.Rules.Pve.CivLevel);
                Assert.True(c.Terrain.HasFort);
                Assert.Equal(host.Sim.Terrain.FortBuildingMask, c.Terrain.FortBuildingMask);
                Assert.False(c.Terrain.FortBuildingAlive(gone));
                Vec2 wall = host.Sim.Terrain.FortBuildingCorner(gone, -1f);
                Assert.Equal(host.Sim.Terrain.Kind((int)wall.X, (int)wall.Z), c.Terrain.Kind((int)wall.X, (int)wall.Z));
                Assert.Equal(host.Sim.Terrain.FieldHeight(wall.X, wall.Z), c.Terrain.FieldHeight(wall.X, wall.Z));
                Assert.True(c.Pve.Seen);
                Assert.Equal(PvePhase.Swarm, c.Pve.Phase);
                Assert.InRange(c.Pve.TicksLeft, host.Sim.MatchTicksLeft, host.Sim.MatchTicksLeft + r.Pve.StateEverySnapshots);
                Assert.Equal(0f, c.Pve.FortBuilding01[gone]);
                Assert.Equal(host.Sim.Terrain.FortBuildings, c.Pve.FortBuilding01.Length);
                for (int o = 0; o < host.Sim.Terrain.FortBuildings; o++) Assert.Equal(host.Sim.FortDown[o], c.Pve.FortDown[o]);   // 每栋的状态（被毁、断电、被渗透）
                Assert.Equal(BuildingDown.Destroyed, c.Pve.FortDown[gone] & BuildingDown.Destroyed);
                Assert.Equal((int)host.Sim.PowerSupply, c.Pve.PowerSupply); Assert.Equal((int)host.Sim.PowerDemand, c.Pve.PowerDemand);
                for (int o = 0; o < host.Sim.Terrain.FortBuildings; o++) Assert.InRange(c.Pve.FortBuilding01[o], host.Sim.E[host.Sim.FortBuildingEntity(o)].Shield / WallFull - 0.03f, host.Sim.E[host.Sim.FortBuildingEntity(o)].Shield / WallFull + 0.005f);
                Assert.Equal(7, c.Pve.PartStage.Length); Assert.Equal(-1, c.Pve.Boss);
                Assert.InRange(c.Pve.Monsters, host.Sim.MonstersAlive - 8, host.Sim.MonstersAlive);
                Assert.Equal(host.Sim.Beacon[0].X, c.Pve.Beacon.X, 1);
            }
            // 信标指令经真实的消息到达模拟
            var core = pipes[0].Core;
            var at = new Vec2(host.Sim.Terrain.FortCentre.X + 35f, host.Sim.Terrain.FortCentre.Z);
            host.Receive(ids[0], buf, core.WriteBeacon(buf, at), now);
            run(0.5);
            Assert.Equal(at.X, host.Sim.Beacon[0].X);
            Assert.Equal(at.X, pipes[3].Core.Pve.Beacon.X, 1);
        }

        [Fact]
        public void ClientsSeeTheBossItsPartsAndTheResult()
        {
            // 真实的宿主与真实的客户端；规则集用默认数值（宿主要求它与名字、MatchParams 完全一致），靠直接改模拟的状态把对局推到首领战
            var r = Pve(Landform.Desert, 1);
            var host = new ArenaHost(r, 0);
            var pipe = new Pipe();
            int id = host.Connect(pipe);
            var buf = new byte[256];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, 0, Proto.TierNone, "p"), 0);
            var s = host.Sim; var c = pipe.Core;
            double now = 0;
            byte hold = 0;
            Action<int> run = ticks =>
            {
                for (int k = 0; k < ticks; k++)
                {
                    now += 1000.0 / r.TickHz; pipe.Now = now;
                    int n = c.Tick(now, new Vec2(0, 0), 0f, hold, buf); // 朝东；hold 是按着的键
                    if (n > 0) host.Receive(id, buf, n, now);
                    host.Tick(now);
                }
            };
            Func<MatchEventType, int> seen = type => { int n = 0; foreach (var e in c.Events) if (e.Type == type) n++; return n; };
            run(10);
            s.MatchTick = s.Ticks(r.Pve.MatchSec - r.Pve.BossLastSec) - 1; // 跳到首领登场之前
            run(12);
            Assert.Equal(PvePhase.Boss, c.Pve.Phase); Assert.Equal(s.BossEntity, c.Pve.Boss); Assert.Equal(1f, c.Pve.Boss01, 2);
            // 玩家与首领摆到堡垒外面的空地上，首领在玩家正东 11 米处，硬直着当靶子；小怪清掉
            int p = s.SlotEntity[0], boss = s.BossEntity;
            var fort = s.Terrain.FortCentre;
            Put(s, p, fort.X + 70f, fort.Z);
            Boss(s, fort.X + 81f, fort.Z, true); s.E[boss].M.Facing = 3.14159265f;   // 面朝玩家：头在靠玩家的一侧
            for (int i = 0; i < boss; i++) if (s.E[i].Kind == EntityKind.Monster) s.E[i].Alive = false;
            s.Parts[boss][MatchRuleSet.PartHead].BreakDamage = 899f;                 // 头差 1 点就破
            run(15);                                                                 // 客户端看到首领在新位置
            RemoteEntity be;
            Assert.True(c.GetRemote(boss, now, out be)); Assert.Equal(r.Pve.NativeBoss, be.Unit); Assert.Equal(EntityKind.Monster, be.Kind);
            Assert.InRange(c.Pve.Part01[MatchRuleSet.PartHead], 0.95f, 1f); Assert.Equal(PartState.Intact, c.Pve.PartStage[MatchRuleSet.PartHead]);
            // 真实的开枪（俯仰交给服务器：瞄准线上还有进度的部位里排第一的是头）：头被破坏，事件与材料掉落到了客户端
            c.Events.Clear();
            hold = InputCmd.Light; run(30); hold = 0; run(15);
            Assert.Equal(PartState.Broken, s.Parts[boss][MatchRuleSet.PartHead].Stage);
            Assert.Equal(1, seen(MatchEventType.PartBroken)); Assert.Equal(1, seen(MatchEventType.MaterialDrop)); Assert.Equal(0, seen(MatchEventType.PartSevered));
            Assert.Equal(PartState.Broken, c.Pve.PartStage[MatchRuleSet.PartHead]);
            Assert.True(seen(MatchEventType.Stagger) >= 1);                          // 头破了：首领硬直
            // 胸也破了之后，瞄准线上只剩尾巴还有进度；尾巴差 1 点断裂（步枪能断裂）
            s.Parts[boss][MatchRuleSet.PartChest].Stage = PartState.Broken;
            s.Parts[boss][MatchRuleSet.PartTail].Stage = PartState.Broken; s.Parts[boss][MatchRuleSet.PartTail].SeverDamage = 1349f;
            s.E[boss].M.StaggerLeft = 1000000;
            c.Events.Clear();
            hold = InputCmd.Light; run(30); hold = 0; run(15);
            Assert.Equal(1, seen(MatchEventType.PartSevered)); Assert.Equal(1, seen(MatchEventType.MaterialDrop));
            Assert.Equal(PartState.Severed, c.Pve.PartStage[MatchRuleSet.PartTail]);
            Assert.InRange(c.Pve.Boss01, 0.9f, 0.999f);
            // 首领的血量打到只剩一点，再开枪：击杀首领，客户端收到结局
            s.E[boss].Shield = 5f;
            c.Events.Clear();
            hold = InputCmd.Light; run(30); hold = 0; run(15);
            Assert.True(s.Ended);
            Assert.Equal(PvePhase.Won, c.Pve.Phase); Assert.Equal(-1, c.Pve.Boss);
            bool end = false;
            foreach (var e in c.Events) if (e.Type == MatchEventType.MatchEnd) { end = true; Assert.Equal(0, e.A); Assert.Equal((int)PvePhase.Won, e.B); }
            Assert.True(end);
            // 对局状态段的大小：观战者的一条快照（没有自己角色的状态、对局结束后没有单位）连对局状态段一共几十个字节
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s, -1, -1, null);
            Assert.InRange(w.N, 30, 140);
        }

        [Fact]
        public void ClientPredictionNeedsNoCorrectionInAPveMatch()
        {
            // 真实的客户端（预测、校正）在有堡垒、怪物、机器人的对局里走动、开火两分钟：T3（150 毫秒、1% 丢包）下校正 0 次
            // 4 人份的怪：两分钟里要打得到（PVE-84 之后单人的怪少了）。宿主要求规则集能按名字与参数原样造出来，所以走数值覆盖
            var busy = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 2, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Pve.SpawnMul1=1" } });
            var res = NetHarness.Run(busy, 2, 4, 120, 5, 66, false, true, 40f);
            Assert.Equal(0, res.CorrectionsPerMin);
            Assert.True(res.Kills > 0, "the simulated players killed nothing");
        }

        // ------------------------------------------------------------------ 确定性与整场对局

        sealed class Played { public PvePhase Outcome; public ulong Hash; public int Kills, Ticks, Lost, Broken; }

        static Played PlayWithBots(Landform lf, int civ, int seed, double seconds)
        {
            var r = Pve(lf, civ, seed);
            Log log;
            var s = new Simulation(r);
            log = new Log(); s.Events = null;
            var brains = new List<IController>(); var views = new List<WorldView>();
            var diff = new BotDifficulty { Pathfind = true, RoamSpread = r.Pve.Fort.HalfSize + 12f };
            for (int k = 0; k < 4; k++)
            {
                int e = s.JoinPlayer(0, MatchRuleSet.PlayerUnits[k % MatchRuleSet.PlayerUnits.Length]);
                brains.Add(new BotIndividual(e, diff, seed * 31 + e)); views.Add(new WorldView(s, 0));
            }
            brains.Add(new RobotCommander()); views.Add(new WorldView(s, 0));
            ulong h = 1469598103934665603UL;
            int limit = (int)(seconds * r.TickHz), t = 0;
            for (; t < limit && !s.Ended; t++)
            {
                for (int i = 0; i < brains.Count; i++) brains[i].Think(views[i], s);
                s.Step();
                h = (h ^ s.StateHash()) * 1099511628211UL;
            }
            return new Played { Outcome = s.Phase, Hash = h, Kills = s.NativeKills, Ticks = t, Lost = s.FortBuildingsLost, Broken = s.PartsBroken };
        }

        [Fact]
        public void AFullMatchWithBotPlayersIsDeterministicAndReachesAResult()
        {
            var a = PlayWithBots(Landform.Desert, 2, 7, 905);
            var b = PlayWithBots(Landform.Desert, 2, 7, 905);
            Assert.Equal(a.Hash, b.Hash); Assert.Equal(a.Outcome, b.Outcome); Assert.Equal(a.Kills, b.Kills); Assert.Equal(a.Ticks, b.Ticks);
            Assert.True(a.Outcome == PvePhase.Won || a.Outcome == PvePhase.TimeUp || a.Outcome == PvePhase.Lost, "the match never ended: " + a.Outcome);
            // 代打玩家与机器人确实在打：每分钟至少 20 个击杀（原来写的是“整局超过 300 个”，等于假定这一局撑满 15 分钟；
            // 机器人、怪物的远程会打偏之后（PVE-119）这个种子的一局 4 分半就丢了，所以改成按时间算，要求不变）
            Assert.True(a.Kills > 20.0 * a.Ticks / (60.0 * 30), "bot players and robots killed only " + a.Kills + " (" + a.Outcome + " after " + a.Ticks + " ticks)");
            // 换一个对局种子：另一场对局
            var c = PlayWithBots(Landform.Desert, 2, 8, 60);
            var d = PlayWithBots(Landform.Desert, 2, 7, 60);
            Assert.NotEqual(c.Hash, d.Hash);
        }

        [Fact]
        public void TheOctagonIsUntouchedByThePveMatch()
        {
            // 八角笼的规则集里没有 PvE 对局：没有堡垒、没有多出来的实体与阵营；快照里也没有对局状态段（WireTests 的读法读得完）
            var r = MatchRuleSet.PublicArena();
            Assert.False(r.Pve.Active); Assert.Equal(3, r.FactionCount);
            var s = new Simulation(r);
            Assert.Equal(8, s.Count); Assert.False(s.Terrain.HasFort); Assert.Equal(PvePhase.None, s.Phase); Assert.Equal(-1, s.BossEntity);
            for (int k = 0; k < 300; k++) s.Step();
            Assert.Equal(PvePhase.None, s.Phase); Assert.Equal(0, s.MatchTick);
            Assert.Equal(3, Proto.KindCount);
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s, -1, -1, null);
            var rd = new R(w.B, 0, w.N);
            rd.U8(); Proto.ReadSnapshotHeader(ref rd);
            for (int k = 0; k < 5; k++) Assert.Equal(0, rd.U16());   // 三个实体段、弹道段、事件段，之后什么都没有
            rd.Done();
        }

        // ------------------------------------------------------------------ 功能设施也是建筑单位（统一架构 A3 第一步，ARC-R39、R41、R43、R44、R46）
        // 用的是测试用的内置蓝图 walls-with-test-facilities：那圈方墙里面多三座没有功能的设施（西南一座，东北两座贴在一起）

        static MatchRuleSet PveWithFacilities(int civ)
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Desert, TerrainSeed = 1, CivLevel = civ, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=walls-with-test-facilities" } });
        }

        static List<int> Facilities(Terrain t)
        {
            var l = new List<int>();
            for (int b = 0; b < t.FortBuildings; b++) if (!t.FortBuildingIsWall(b)) l.Add(b);
            return l;
        }

        static void Raze(Simulation s, int building)
        {
            s.Damage(-1, -1, 0, s.FortBuildingEntity(building), W(s, MatchRuleSet.WeaponEnvironment), 1e9f, 0, 0, -1);
        }

        // ARC-R39（用户 2026-12-12 00:22）：“功能设施每个都是独立一栋”；ARC-R44：“围墙血量也是按堡垒用生命值除以总建筑数量来平均分配的，
        // 也就是说玩家在产区里的建筑越多，每个围墙的血量就越低”；ARC-R46：建筑总数把外墙与功能设施合在一起数
        [Fact]
        public void EveryFacilityIsABuildingOfItsOwnAndTheFortressHealthIsSharedAmongAllBuildings()
        {
            var r = Quiet(PveWithFacilities(1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            Assert.Equal(7, t.FortBuildings); Assert.Equal(127, t.FortBuildingMask);
            var fac = Facilities(t);
            Assert.Equal(3, fac.Count);                                   // 贴在一起的两座也各算一栋
            float each = r.Pve.FortHealth / 7f;
            Assert.Equal(each, r.Units[MatchRuleSet.UnitFortBuilding].MaxShield);
            Assert.True(each < WallFull);                                 // 建筑多了（七栋对六栋），每栋外墙的耐久就低了
            for (int b = 0; b < 7; b++) Assert.Equal(each, s.E[s.FortBuildingEntity(b)].Shield);
            // 现有玩法的堡垒是六栋（四栋外墙 + 能源设施 + 车间）
            Assert.Equal(6, new Simulation(Quiet(Pve(Landform.Desert, 1))).Terrain.FortBuildings);
            // 设施和外墙一样挡路；被打成废墟之后不挡（ARC-R41）
            var u = t.Fort.Units[fac[0]];
            float midZ = (u.Min.Z + u.Max.Z) * 0.5f;
            var west = new Vec2(u.Min.X - 2f, midZ); var east = new Vec2(u.Max.X + 2f, midZ);
            Assert.False(t.WalkClear(0, west, east));
            Raze(s, fac[0]);
            Assert.False(t.FortBuildingAlive(fac[0])); Assert.True(t.WalkClear(0, west, east));
            Assert.False(s.Ended);
        }

        // ARC-R43（用户 2026-12-12 00:22）：“机器人和土著单位还是优先攻击外墙的，直到拆完外墙才会开始攻击功能设施”；
        // ARC-R46：有门、有缺口也先把外墙全部拆完
        [Theory]
        [InlineData(1)]
        [InlineData(4)]   // 4 级文明起集中打“最薄弱的一栋”：最薄弱的也只在外墙里挑，直到外墙拆完
        public void NativesTearDownEveryWallBeforeTheyTouchAFacility(int civ)
        {
            var r = Quiet(PveWithFacilities(civ));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            var fac = Facilities(t);
            float each = r.Units[MatchRuleSet.UnitFortBuilding].MaxShield;
            int p = s.SlotEntity[0];
            Put(s, p, t.FortCentre.X + 15f, t.FortCentre.Z + t.FortHalf + 30f);   // 玩家站到北墙外面远处：土著看不见他，只会去拆堡垒
            // 六只小怪已经在堡垒里面，就站在西南那座设施旁边：离设施 2 米，离最近的外墙 10 米以上
            var u = t.Fort.Units[fac[0]];
            for (int k = 0; k < 6; k++) Native(s, r.Pve.NativeGrunt, u.Min.X + k * 0.8f, u.Max.Z + 2f + (k % 2) * 1.2f);
            // 让那座设施成为全堡垒耐久最少的一栋：集中打最薄弱一栋的文明也不该去打它
            s.Damage(-1, -1, 0, s.FortBuildingEntity(fac[0]), W(s, MatchRuleSet.WeaponEnvironment), each * 0.5f, 0, 0, -1);
            float wounded = s.E[s.FortBuildingEntity(fac[0])].Shield;
            for (int tick = 0; tick < 25 * r.TickHz; tick++) { s.E[p].Shield = 300f; s.Step(); }
            Assert.Equal(wounded, s.E[s.FortBuildingEntity(fac[0])].Shield);                       // 外墙还在：设施一下都没挨
            Assert.Equal(each, s.E[s.FortBuildingEntity(fac[1])].Shield); Assert.Equal(each, s.E[s.FortBuildingEntity(fac[2])].Shield);
            float walls = 0f;
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b)) walls += s.E[s.FortBuildingEntity(b)].Shield;
            Assert.True(walls < 4f * each, "the natives next to a facility went and attacked the walls instead");
            // 外墙全部拆完：这才开始打设施
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b)) Raze(s, b);
            Assert.False(s.Ended);                                                                // 还有设施：对局没有输（ARC-R46）
            for (int tick = 0; tick < 25 * r.TickHz; tick++) { s.E[p].Shield = 300f; s.Step(); }
            float left = 0f; foreach (int b in fac) left += s.E[s.FortBuildingEntity(b)].Shield;
            Assert.True(left < wounded + 2f * each, "with every wall gone the natives attack the facilities");
        }

        // ARC-R46：现有 PvE 的失败条件是堡垒的全部建筑被摧毁。外墙上的占位炮台跟着外墙没了；功能设施没有武器
        [Fact]
        public void TheMatchIsLostOnlyWhenEveryBuildingIncludingFacilitiesIsDestroyed()
        {
            var r = Quiet(PveWithFacilities(1));
            Log log;
            var s = Start(r, out log);
            var t = s.Terrain;
            var fac = Facilities(t);
            int p = s.SlotEntity[0];
            for (int tick = 0; tick < 5; tick++) s.Step();
            Assert.True(s.MatchRunning);
            for (int b = 0; b < t.FortBuildings; b++) if (t.FortBuildingIsWall(b)) Raze(s, b);
            Assert.True(s.MatchRunning); Assert.Equal(4, s.FortBuildingsLost);
            // 外墙没了之后，站在设施旁边的敌人不会挨炮台打
            Put(s, p, t.FortCentre.X + 15f, t.FortCentre.Z + t.FortHalf + 30f);
            var u = t.Fort.Units[fac[0]];
            int m = Native(s, r.Pve.NativeElite, u.Min.X - 2f, u.Min.Z - 2f, true);
            for (int tick = 0; tick < 5 * r.TickHz; tick++) { s.E[p].Shield = 300f; s.Step(); }
            Assert.Equal(EliteFull, s.E[m].Shield);
            Raze(s, fac[0]); Raze(s, fac[1]);
            Assert.True(s.MatchRunning);
            Raze(s, fac[2]);
            Assert.True(s.Ended); Assert.Equal(PvePhase.Lost, s.Phase); Assert.Equal(7, s.FortBuildingsLost); Assert.Equal(0, t.FortBuildingMask);
        }

        [Fact]
        public void AnUnknownFortressLayoutIsRejected()
        {
            var ex = Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Desert, TerrainSeed = 1, CivLevel = 1, Party = 1,
                Tuning = new[] { "Pve.Fort.Layout=castle" } }));
            Assert.Contains("castle", ex.Message);
        }

        // ------------------------------------------------------------------ 设施状态与供电（统一架构 A3 第二步）
        // ARC-06：每栋建筑只回答“现在工作吗”，不工作的原因是并列的标记（被毁、断电、被渗透）。
        // 用户 2026-12-12 06:57：堡垒里一座能源设施（固定发电量，占位）、一座机器人车间；断电先后 …> 外墙武器 > 机器人车间 > 其他；
        // 炮台保持占位，只是耗电、缺电就停。GDD-06-R015.4：车间能源不足时停止生产，恢复供能后继续。

        const int EnergyB = 4, WorkshopB = 5;   // 现有堡垒的蓝图里，四栋外墙之后是能源设施、车间

        static Simulation PowerSim(out MatchRuleSet r, params string[] tuning)
        {
            r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = tuning }));
            r.Pods.ProduceEverySec = 2f;        // Quiet 把车间关了；这里要看它开工、停工
            r.Pve.Fort.WeaponsFire = true;   // Quiet 把堡垒的攻击组件也关了；这里要看它开火、停火
            Log log;
            var s = Start(r, out log);
            Assert.Equal(FacilityKind.Energy, s.Terrain.Fort.Units[EnergyB].Kind); Assert.Equal(FacilityKind.Workshop, s.Terrain.Fort.Units[WorkshopB].Kind);
            Run(s, 0.2);
            return s;
        }

        /// <summary>车间这段时间里造了几台（待发的加上已经发出去的）。</summary>
        static int Built(Simulation s)
        {
            int n = s.Pods[0].Waiting;
            for (int i = s.Pods[0].First; i < s.Pods[0].First + s.Rules.Pods.TotalUnits; i++) if (s.E[i].Alive) n++;
            return n;
        }

        /// <summary>这栋外墙墙角上的攻击组件此刻会不会开火：在激光炮的射程里放一只不动的飞行怪物，看它掉不掉护盾。</summary>
        static bool TurretFires(Simulation s, int wall)
        {
            var tw = s.Rules.Weapons[MatchRuleSet.WeaponVehicleLaser];   // 墙角上的激光炮（ARC-R298）：在它的射程里放靶子
            Vec2 corner = s.Terrain.FortBuildingCorner(wall, 0f); Vec2 dir = (corner - s.Terrain.FortCentre).Normalized;
            int m = Native(s, s.Rules.Pve.NativeFlyer, corner.X + dir.X * (tw.Range - 5f), corner.Z + dir.Z * (tw.Range - 5f), true);
            float full = s.E[m].Shield;
            Run(s, 1.25);   // 原来占位炮台的 0.5 秒冷却 × 2.5：激光炮轮到就打，等这么久足够；时长不变，后面数车间造了几台的测试不受影响
            bool hit = s.E[m].Shield < full || !s.E[m].Alive;
            s.E[m].Alive = false; s.E[m].Deployed = false;
            return hit;
        }

        [Fact]
        public void WithItsEnergyFacilityRunningEveryWallWeaponAndTheWorkshopIsPowered()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            Assert.Equal(200f, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);   // 四栋外墙上的攻击组件各 15、车间 40；发电 200（ARC-R279、R298）
            for (int b = 0; b < 6; b++) Assert.True(s.FortBuildingWorking(b));
            Assert.True(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
            int before = Built(s);
            Run(s, 6.2);
            Assert.Equal(before + 3, Built(s));                                      // 每 2 秒一台
        }

        // ARC-R09（用户 2026-12-11 22:14）：“功能设施的外部被破坏以后里面的功能一起停摆”
        [Fact]
        public void DestroyingTheEnergyFacilityCutsPowerToTheWallWeaponsAndTheWorkshop()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            int built = Built(s);
            Raze(s, EnergyB);
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);
            Assert.Equal(BuildingDown.Destroyed, s.FortDown[EnergyB]);
            for (int b = 0; b < 4; b++) Assert.Equal(BuildingDown.Unpowered, s.FortDown[b]);
            Assert.Equal(BuildingDown.Unpowered, s.FortDown[WorkshopB]);
            Assert.False(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
            Run(s, 10);
            Assert.Equal(built, Built(s));                                           // 停产
            Assert.False(s.Ended);                                                   // 没了电不等于输
        }

        [Fact]
        public void DestroyingTheWorkshopStopsRobotProductionButNotTheWallWeapons()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            int built = Built(s);
            Raze(s, WorkshopB);
            Assert.Equal(200f, s.PowerSupply); Assert.Equal(60f, s.PowerDemand);     // 废墟不耗电；发电 200（ARC-R279）
            Run(s, 10);
            Assert.Equal(built, Built(s));
            Assert.True(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
        }

        // 用户 2026-12-12 06:57：断电先后 “…> 外墙武器 > 机器人车间 > 其他”。先后是严格的：给到第一栋不够的为止，排在后面的不会越过它拿到电
        [Theory]
        [InlineData(100f, 4, true)]
        [InlineData(99f, 4, false)]     // 差一点：先保四座炮台（60），车间（40）断开
        [InlineData(60f, 4, false)]
        [InlineData(59f, 3, false)]     // 炮台也不够了：按建筑编号保前三座
        [InlineData(55f, 3, false)]     // 剩下的 10 不够第四座炮台，也不会拿去给车间
        [InlineData(15f, 1, false)]
        [InlineData(0f, 0, false)]
        public void WhenPowerIsShortWallWeaponsAreKeptBeforeTheWorkshop(float output, int turretsOn, bool workshopOn)
        {
            MatchRuleSet r;
            var s = PowerSim(out r, "Pve.Fort.EnergyOutput=" + output.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(output, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);
            for (int b = 0; b < 4; b++) Assert.Equal(b < turretsOn, s.FortBuildingWorking(b));
            Assert.Equal(workshopOn, s.FortBuildingWorking(WorkshopB));
            Assert.True(s.FortBuildingWorking(EnergyB));
            // PowerClass 的次序就是裁定的次序（ARC-R38 加上 06:57 这一条）
            Assert.True(PowerClass.Portal < PowerClass.Hover && PowerClass.Hover < PowerClass.Move && PowerClass.Move < PowerClass.WallWeapon
                && PowerClass.WallWeapon < PowerClass.Workshop && PowerClass.Workshop < PowerClass.Other);
        }

        // GDD-06-R015.4：“车间能源不足时停止生产/补充PvE机器人，恢复供能后继续”
        [Fact]
        public void TheWorkshopPausesWithoutPowerAndCarriesOnFromWhereItStoppedWhenPowerReturns()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            Run(s, 1.0);                                   // 第一台造到一半多
            int built = Built(s);
            r.Pve.Fort.EnergyOutput = 60f;                 // 发电量掉到只够炮台（测试里直接改规则；玩法里是能源设施被渗透、以后是动物跑了）
            Run(s, 20);
            Assert.Equal(BuildingDown.Unpowered, s.FortDown[WorkshopB]);
            Assert.Equal(built, Built(s));
            r.Pve.Fort.EnergyOutput = 100f;
            Run(s, 1.1);                                   // 停电前已经造了约 1.2 秒，恢复后再有约 0.8 秒就出第一台
            Assert.Equal(built + 1, Built(s));
            Run(s, 2.0);
            Assert.Equal(built + 2, Built(s));
        }

        // ARC-R07（用户 2026-12-11 22:05）：“外墙武器全部停摆，这个停摆与能源分配无关，甚至仍然会消耗能源”；
        // ARC-R11（22:14）：“功能设施建筑被渗透以后确实应该停止机器人生产，停止设施功能，以及能源供应（能源设施）……可以被分别渗透，被分别停摆”；
        // ARC-R12：“停摆是无限持续的”。渗透的玩法在 A5，这里只查状态的后果
        [Fact]
        public void AnInfiltratedBuildingStopsWorkingForTheRestOfTheMatch()
        {
            MatchRuleSet r;
            var s = PowerSim(out r);
            int se = s.Terrain.FortBuildingAt(true, false), ne = s.Terrain.FortBuildingAt(true, true);
            // 一栋外墙被渗透：它的炮台停摆，电照样占着；别的外墙不受影响；外墙本身还立着、照样挡路
            s.InfiltrateFortBuilding(se);
            Assert.Equal(BuildingDown.Infiltrated, s.FortDown[se]);
            Assert.Equal(100f, s.PowerDemand);
            Assert.False(TurretFires(s, se)); Assert.True(TurretFires(s, ne));
            Assert.True(s.Terrain.FortBuildingAlive(se));
            Assert.Equal(WallFull, s.E[s.FortBuildingEntity(se)].Shield);            // 渗透不扣耐久（ARC-R08）
            // 车间被渗透：停产，电照样占着（ARC-R56，用户 2026-12-12 07:29：“被渗透的功能设施也占电，渗透的意思是仍在运行但是不会产出结果”）
            int built = Built(s);
            s.InfiltrateFortBuilding(WorkshopB);
            Assert.Equal(100f, s.PowerDemand);
            Run(s, 10);
            Assert.Equal(built, Built(s));
            // 能源设施被渗透：完全不发电（ARC-R56），剩下的炮台全部断电
            s.InfiltrateFortBuilding(EnergyB);
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(100f, s.PowerDemand);
            Assert.False(TurretFires(s, ne));
            Assert.Equal(BuildingDown.Infiltrated | BuildingDown.Unpowered, s.FortDown[se]);
            // 无限持续
            Run(s, 60);
            Assert.Equal(0f, s.PowerSupply); Assert.False(s.FortBuildingWorking(WorkshopB)); Assert.False(s.FortBuildingWorking(se));
            // 被毁的建筑不能再被渗透（ARC-R03）
            Raze(s, ne);
            Assert.Throws<InvalidOperationException>(() => s.InfiltrateFortBuilding(ne));
        }

        // 只有方墙的布局没有能源设施也没有车间：炮台不工作、不生产机器人（没有另一条“没有设施就照旧”的路）
        [Fact]
        public void AFortressWithoutAnEnergyFacilityOrAWorkshopHasNoTurretFireAndNoRobots()
        {
            MatchRuleSet r;
            r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.Fort.Layout=walls" } }));
            r.Pods.ProduceEverySec = 2f; r.Pve.Fort.WeaponsFire = true;
            Log log;
            var s = Start(r, out log);
            Run(s, 10);
            Assert.Equal(0f, s.PowerSupply); Assert.Equal(60f, s.PowerDemand);
            Assert.Equal(0, Built(s));
            Assert.False(TurretFires(s, s.Terrain.FortBuildingAt(true, false)));
        }

        // ------------------------------------------------------------------ 从外面闯进内部世界（ARC-R203 第 2 步的模拟那一半；ARC-R03、R12、R13、R210、R212、R214）

        static Simulation InfiltrationSim(InfiltrationMode mode, out Log log, out int me)
        {
            var r = Quiet(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f }));
            r.Infiltration.Mode = mode;
            var s = Start(r, out log);
            me = s.SlotEntity[0];
            Run(s, 0.2);
            return s;
        }

        static void StandAt(Simulation s, int e, Vec2 p) { Put(s, e, p.X, p.Z); }

        // ARC-R210（用户 2026-12-13 15:46）：“外墙上会给一个入口……玩家走到附近时头上会出现一个饼图进行倒计时，等待5秒以后进入内部世界”
        [Fact]
        public void StandingFiveSecondsAtAnEntranceTakesYouIntoThatBuildingsInnerWorld()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            int n = s.Terrain.FortBuildings;
            Assert.Equal(6, s.FortEntrance.Length);
            // 每栋都挂了关卡、都开着；外墙的入口在围墙外面，两座设施的入口在院子里、在设施外面
            for (int b = 0; b < n; b++)
            {
                Assert.True(s.EntranceOpen(b));
                var u = s.Terrain.Fort.Units[b]; var e = s.FortEntrance[b];
                Assert.False(e.X >= u.Min.X && e.X <= u.Max.X && e.Z >= u.Min.Z && e.Z <= u.Max.Z);
                float far = Math.Max(Math.Abs(e.X - s.Terrain.FortCentre.X), Math.Abs(e.Z - s.Terrain.FortCentre.Z));
                if (u.Class == PartClass.Wall) Assert.True(far > s.Rules.Pve.Fort.HalfSize); else Assert.True(far < s.Rules.Pve.Fort.HalfSize - s.Rules.Pve.Fort.WallThickness);
            }
            int b0 = 4;   // 能源设施
            StandAt(s, me, s.FortEntrance[b0]);
            Run(s, 2.5);
            Assert.False(s.IsAway(me));
            Assert.InRange(s.InfiltrateProgress01(0), 0.45f, 0.55f);   // 饼图走了一半
            // 走开：清零；回来重新数
            StandAt(s, me, s.FortEntrance[b0] + new Vec2(s.Rules.Infiltration.EntranceRadius + 1f, 0f));
            Run(s, 0.1);
            Assert.Equal(0f, s.InfiltrateProgress01(0));
            StandAt(s, me, s.FortEntrance[b0]);
            Run(s, 4.9);
            Assert.False(s.IsAway(me)); Assert.Equal(0, log.Count(MatchEventType.InnerEnter));
            Run(s, 0.2);
            Assert.True(s.IsAway(me)); Assert.Equal(b0, s.InnerAway[0]);
            var ev = log.Of(MatchEventType.InnerEnter);
            Assert.Single(ev); Assert.Equal(me, ev[0].A); Assert.Equal(b0, ev[0].B);
        }

        // ARC-R212：“玩家进入内部世界后身体留在原地，但不能攻击”；ARC-R214（15:58）：“玩家就在外部的身体变成半透明，无法被攻击”
        [Fact]
        public void TheBodyLeftOutsideStaysPutCannotAttackAndCannotBeHurtOrTargeted()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            StandAt(s, me, s.FortEntrance[0]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            var at = s.E[me].M.Pos; float shield = s.E[me].Shield;
            // 按着往前走、按着攻击：不动，也打不出去
            for (int k = 0; k < 30; k++) { s.SubmitInput(me, InputCmd.From(new Vec2(1f, 0f), 0f, 1), seq++, 0, -1f); s.Step(); }
            Assert.True(Vec2.DistSq(at, s.E[me].M.Pos) < 1e-4f);
            Assert.Equal(0, log.Count(MatchEventType.Hit));
            // 什么伤害都不算；土著那一方看不见他（不会把他当目标），自己一方看得见
            s.Damage(-1, s.Rules.WildFaction, 0, me, W(s, MatchRuleSet.WeaponEnvironment), 1e6f, 0, 0, -1);
            Assert.True(s.E[me].Alive); Assert.Equal(shield, s.E[me].Shield);
            Run(s, 0.2);
            Assert.False(s.Vis[s.Rules.WildFaction][me]);
            Assert.True(s.Vis[s.E[me].Faction][me]);
        }

        // ARC-R212：“出来时回到入口处”；ARC-R07、R12：PvE 剧情模式里通关就渗透那一栋，一次性，被渗透过的不能再进
        [Fact]
        public void ComingOutAfterTheStopButtonInfiltratesTheBuildingOnceAndClosesItsEntrance()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            int b = s.Terrain.FortBuildingAt(true, false);
            StandAt(s, me, s.FortEntrance[b]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            s.E[me].M.Pos = s.FortEntrance[b] + new Vec2(1f, 1f);   // 外面的身体就算被挪了一点，出来也回到入口
            s.ReturnFromInner(me, true);
            Assert.False(s.IsAway(me));
            Assert.True(Vec2.DistSq(s.FortEntrance[b], s.E[me].M.Pos) < 1e-6f);
            Assert.True((s.FortDown[b] & BuildingDown.Infiltrated) != 0);
            Assert.False(s.EntranceOpen(b));
            var ret = log.Of(MatchEventType.InnerReturn);
            Assert.Single(ret); Assert.Equal(b, ret[0].B); Assert.Equal(1, ret[0].C);
            // 站在已经被渗透的那栋入口旁边：不再倒计时
            Run(s, 6);
            Assert.False(s.IsAway(me)); Assert.Equal(1, log.Count(MatchEventType.InnerEnter));
            // 另一栋：进去了但没通关就出来（右上角离开），不渗透，入口还开着；不在里面的人调它是错
            int b2 = s.Terrain.FortBuildingAt(false, true);
            StandAt(s, me, s.FortEntrance[b2]);
            Run(s, 5.2);
            s.ReturnFromInner(me, false);
            Assert.Equal(BuildingDown.None, s.FortDown[b2] & BuildingDown.Infiltrated);
            Assert.True(s.EntranceOpen(b2));
            // 出来就站在入口上：不马上又被送回去（2026-12-13 Unity 里遇到），要先走出那一圈再回来才重新倒计时
            Run(s, 6);
            Assert.False(s.IsAway(me)); Assert.Equal(0f, s.InfiltrateProgress01(0));
            StandAt(s, me, s.FortEntrance[b2] + new Vec2(s.Rules.Infiltration.EntranceRadius + 1f, 0f));
            Run(s, 0.1);
            StandAt(s, me, s.FortEntrance[b2]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            s.ReturnFromInner(me, false);
            Assert.Throws<InvalidOperationException>(() => s.ReturnFromInner(me, true));
        }

        // ARC-R13：游历里的安保测试不造成停摆；ARC-R03：建筑被打成废墟以后内部世界不再允许进入
        [Fact]
        public void ASecurityTestNeverShutsABuildingDownAndARuinHasNoEntrance()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.SecurityTest, out log, out me);
            StandAt(s, me, s.FortEntrance[5]);
            Run(s, 5.2);
            s.ReturnFromInner(me, true);
            Assert.Equal(BuildingDown.None, s.FortDown[5] & BuildingDown.Infiltrated);
            Assert.True(s.EntranceOpen(5));
            Assert.Equal(0, log.Of(MatchEventType.InnerReturn)[0].C);
            int w = s.Terrain.FortBuildingAt(true, true);
            Raze(s, w);
            Assert.False(s.EntranceOpen(w));
            StandAt(s, me, s.FortEntrance[w]);
            Run(s, 6);
            Assert.False(s.IsAway(me));
        }

        // ARC-R212：现有的守堡垒 PvE（以及 PvP）不开放入口；规则集不开就没有入口、没有饼图，快照也不多写
        [Fact]
        public void WithoutInfiltrationThereAreNoEntrancesAndTheSnapshotCarriesNothingExtra()
        {
            Log log; int me;
            var s = InfiltrationSim(InfiltrationMode.None, out log, out me);
            Assert.Empty(s.FortEntrance); Assert.False(s.EntranceOpen(0)); Assert.False(s.IsAway(me));
            Assert.Equal(InfiltrationMode.None, MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, CivLevel = 1, Party = 1, DynamicJoin = true }).Infiltration.Mode);
            Assert.Equal(InfiltrationMode.None, MatchRuleSet.PublicArena().Infiltration.Mode);
            // 开着的时候：快照多一段，一人一行（饼图几成、在哪一栋里面），读回来对得上
            var s2 = InfiltrationSim(InfiltrationMode.Infiltrate, out log, out me);
            StandAt(s2, me, s2.FortEntrance[1]);
            Run(s2, 2.5);
            var w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s2, me, s2.E[me].Faction, null);
            var rd = new R(w.B, 0, w.N); rd.U8();
            var h = Proto.ReadSnapshotHeader(ref rd, false, true, true);   // v83：有堡垒的局快照头里多了门的位掩码（ARC-R305）
            Assert.Single(h.InfEntity); Assert.Equal(me, h.InfEntity[0]); Assert.Equal(-1, h.InfBuilding[0]); Assert.InRange(h.InfProgress[0], 0.45f, 0.55f);
            Run(s2, 2.7);
            w = new W(new byte[Proto.MaxMessage]);
            Proto.WriteSnapshot(ref w, s2, me, s2.E[me].Faction, null);
            rd = new R(w.B, 0, w.N); rd.U8();
            h = Proto.ReadSnapshotHeader(ref rd, false, true, true);
            Assert.Equal(1, h.InfBuilding[0]); Assert.Equal(0f, h.InfProgress[0]);
        }

        // ARC-R212：人进了建筑的内部世界，外面的身体留在原地；客户端断开外面这条连接去连里面的房间，出来以后连回外面、回到入口。
        // 两条连接的先后不一定：连回外面可能比“离开了里面的房间”先到，这时等那一条到了再算通没通关
        [Fact]
        public void TheOuterRoomKeepsTheBodyWhileThePlayerIsInsideAndPutsItBackAtTheEntrance()
        {
            var rules = MatchRuleSet.Create("pve-infiltration-test", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            Assert.Equal(InfiltrationMode.Infiltrate, rules.Infiltration.Mode);
            var host = new ArenaHost(rules, 0);
            var buf = new byte[4096]; double now = 0;
            Action<double> run = sec => { int n = (int)Math.Round(sec * rules.TickHz); for (int k = 0; k < n; k++) { now += 1000.0 / rules.TickHz; host.Tick(now); } };
            Func<string, InnerTests.NetPipe> connect = key =>
            {
                var pipe = new InnerTests.NetPipe { Now = now };
                int id = host.Connect(pipe); host.SetSessionKey(id, key);
                host.Receive(id, buf, pipe.Core.WriteHello(buf, rules.Pve.Defenders, Proto.TierNone, "p"), now);
                lastId = id;
                return pipe;
            };
            var a = connect("guest:aaaaaaaa"); int ida = lastId;
            var c = connect("guest:cccccccc"); int idc = lastId;   // 主动 PvE 开打以后不能再进：两个人一开始就进
            run(0.2);
            int e = a.Core.Entity; Assert.True(e >= 0);
            int b = host.Sim.Terrain.FortBuildingAt(true, false);
            Put(host.Sim, e, host.Sim.FortEntrance[b].X, host.Sim.FortEntrance[b].Z);
            run(5.2);
            Assert.True(host.Sim.IsAway(e));
            // 客户端连里面的房间可能比服务器处理完“断开外面”还早（2026-12-13 Unity 里遇到：里面的房间被拒绝）：这时也认得出他在第 b 栋里面
            Assert.Equal(b, host.ParkedBuilding("guest:aaaaaaaa"));
            host.InnerStarted("guest:aaaaaaaa");
            // 断开外面：身体停放着（还在场、还在里面），房间不能关
            host.Disconnect(ida);
            Assert.Equal(1, host.ParkedCount); Assert.Equal(b, host.ParkedBuilding("guest:aaaaaaaa"));
            Assert.True(host.Sim.E[e].Deployed); Assert.True(host.Sim.IsAway(e));
            // 已经连进了里面：在里面待多久都等
            run(40);
            Assert.Equal(1, host.ParkedCount); Assert.True(host.Sim.E[e].Deployed);
            // 先连回外面（接回同一个身体，不算新进场；开打以后新进场会被拒绝，接回不会），后到“离开了里面、按过停止按钮”：这时才回到入口、渗透那一栋
            var a2 = connect("guest:aaaaaaaa");
            run(0.2);
            Assert.Equal(e, a2.Core.Entity); Assert.Equal(0, host.ParkedCount);
            Assert.True(host.Sim.IsAway(e));
            host.InnerDone("guest:aaaaaaaa", true, now);
            Assert.False(host.Sim.IsAway(e));
            Assert.True((host.Sim.FortDown[b] & BuildingDown.Infiltrated) != 0);
            Assert.True(Vec2.DistSq(host.Sim.FortEntrance[b], host.Sim.E[e].M.Pos) < 1e-4f);
            // 另一个人：进去以后出来了（没通关）但一直没连回外面——过一阵就当他走了
            int ec = c.Core.Entity; Assert.True(ec >= 0); int b2 = host.Sim.Terrain.FortBuildingAt(false, true);
            Put(host.Sim, ec, host.Sim.FortEntrance[b2].X, host.Sim.FortEntrance[b2].Z);
            run(5.2);
            host.Disconnect(idc);
            host.InnerStarted("guest:cccccccc");
            host.InnerDone("guest:cccccccc", false, now);
            Assert.Equal(1, host.ParkedCount);
            run(ArenaHost.ParkWaitBackSec + 1);
            Assert.Equal(0, host.ParkedCount); Assert.False(host.Sim.E[ec].Deployed);
            Assert.Equal(BuildingDown.None, host.Sim.FortDown[b2] & BuildingDown.Infiltrated);
        }
        static int lastId;

        // ARC-R216（用户 2026-12-13 17:29）：“玩家在自己或者其他人的产区闲逛时可以通过建筑的入口处开启渗透测试，进入内部世界，进行内部世界的闯关。而不是需要打PVE对局”
        [Fact]
        public void WanderingTheZoneWithoutAPveMatchStillLetsYouIntoTheBuildingsAsASecurityTest()
        {
            var r = MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            Assert.False(r.Pve.Active); Assert.Equal(InfiltrationMode.SecurityTest, r.Infiltration.Mode);
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("zone-visit", new MatchParams { Seed = 1, CivLevel = 1, Party = 1, DynamicJoin = true }));   // 闲逛没有对局
            Log log;
            var s = Start(r, out log);
            int me = s.SlotEntity[0];
            // 没有对局：没有土著、没有对局时钟；堡垒照样在（同一座内置堡垒、六栋、都挂了关卡），入口都开着
            Assert.Equal(PvePhase.None, s.Phase);
            Assert.True(s.Terrain.HasFort); Assert.Equal(6, s.Terrain.FortBuildings);
            for (int b = 0; b < 6; b++) Assert.True(s.EntranceOpen(b));
            Run(s, 0.2);
            StandAt(s, me, s.FortEntrance[4]);
            Run(s, 5.2);
            Assert.True(s.IsAway(me));
            s.ReturnFromInner(me, true);
            // 安保测试：通关了也不停摆（ARC-R13）
            Assert.Equal(BuildingDown.None, s.FortDown[4]); Assert.True(s.EntranceOpen(4));
            Run(s, 60);
            Assert.False(s.Ended);
        }
    }
}
