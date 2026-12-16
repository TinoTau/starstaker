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
    public partial class PveMatchTests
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

        /// <summary>这一局的首领一出场就是巨大化以后的那一只（方块体、有部位，ARC-R461、R464）：测部位与招式的测试用它。</summary>
        static MatchRuleSet Giant(MatchRuleSet r) { r.Pve.NativeBoss = r.Pve.NativeBossGiant; return r; }
        /// <summary>同上，写成调参（真实的宿主要求规则集与名字、MatchParams 完全一致）。</summary>
        const string GiantTuning = "Pve.NativeBoss=18";
        static MatchRuleSet PveGiant(Landform lf, int civ)
        {
            return MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = lf, TerrainSeed = 1, CivLevel = civ, Party = civ > 0 ? 1 : 0, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { GiantTuning } });
        }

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
            foreach (int u in playerUnits) Assert.True(Outdoors.Out(s, s.JoinPlayer(0, u)) >= 0);
            return s;
        }

        static void Put(Simulation s, int e, float x, float z, float liftY = 0f)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Room = (byte)Terrain.MainRoom;   // 摆在外面（刚入场、刚复活的守方玩家在指挥室的室内，ARC-R350）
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
            Assert.Equal(50, r.Pods.TotalUnits); /* TPL-R33：PvE 玩家方机器人上限 50（原来 PVE-76 的 20） */ Assert.Equal(8f, r.Pods.ProduceEverySec); /* PVE-76 */ Assert.Equal(10, r.Pods.PodSize); Assert.Equal(3f, r.Pods.DropDelaySec);
            Assert.Equal(4, r.Factions[0].Players); Assert.Equal(768f, r.ArenaSize);
            // 象限耐久：20 只小怪（每秒 5）围攻 20 秒打掉一个（PVE-08）
            var claw = r.Weapons[r.Units[r.Pve.NativeGrunt].Weapon];
            // PVE-08、PVE-70 定的是“20 只小怪 20 秒拆掉一个象限”（8000）。总耐久保持八个象限之和（ARC-R46），平均到四栋外墙（ARC-R44）：每栋 16000，20 只小怪 40 秒
            Assert.Equal(8 * 20 * 20f * claw.Damage / claw.CooldownSec, r.Pve.FortHealth);
            // 用户 2026-12-12 06:57：现有 PvE 堡垒里放一座能源设施、一座机器人车间，所以是六栋建筑，每栋是总耐久的六分之一（ARC-R44）；ARC-R352（2026-12-14）堡垒必须有指挥室，内置的加了一座，七栋、每栋七分之一
            Assert.Equal("pve-fort", r.Pve.Fort.Layout);
            // ARC-R385（2026-12-14）载具只在载具车间造，内置的加了一座载具车间：八栋、每栋八分之一
            Assert.Equal(r.Units[MatchRuleSet.UnitFortBuilding].MaxShield, r.Pve.FortHealth / 8f);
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
            var boss = r.Units[r.Pve.NativeBossGiant];   // 部位在巨大化以后的首领身上（ARC-R464）
            Assert.Empty(r.Units[r.Pve.NativeBoss].Parts); Assert.Null(r.Units[r.Pve.NativeBoss].Body);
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
            Assert.Throws<ArgumentException>(() => MatchRuleSet.Create("station", new MatchParams { CivLevel = 1 }));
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
            r.Pve.Boss.GrowAt = 0f;   // 这一条测的是“首领都倒下才算赢”：不让它们变身（巨大化另有测试，ARC-R475）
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
            r.Pve.Boss.GrowAt = 0f;   // 这一条测的是打死首领的结算：不让它变身（巨大化另有测试，ARC-R475）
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
            // 首领倒下掉一堆钱（ARC-R345）；对局同时结束，没人来得及捡：按地上没捡的算，守方胜、产区有主人就送给地主
            if (s.GrowthOn) { Assert.True(r.Growth.BossCoins > 0); Assert.Equal(r.Growth.BossCoins, s.LandlordCoins); }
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
            // 八栋：四栋外墙，然后是里面的能源设施、机器人车间、指挥室与载具车间（ARC-R43：外墙拆完才打设施；ARC-R46：全部建筑被毁才输；ARC-R352 指挥室；ARC-R385 载具车间）
            Assert.Equal(8, s.FortBuildingsLost); Assert.True(s.Terrain.FortBuildingMask.IsEmpty); Assert.Equal(0f, FortTotal(s));
            var down = log.Of(MatchEventType.FortBuildingDestroyed);
            Assert.Equal(8, down.Count);
            var which = new HashSet<int>(); foreach (var e in down) which.Add(e.B);
            Assert.Equal(8, which.Count);
            for (int k = 0; k < 4; k++) Assert.True(s.Terrain.FortBuildingIsWall(down[k].B));   // 先倒的四栋都是外墙
            for (int k = 4; k < 8; k++) Assert.False(s.Terrain.FortBuildingIsWall(down[k].B));
            var end = log.Of(MatchEventType.MatchEnd);
            Assert.Single(end); Assert.Equal(r.WildFaction, end[0].A); Assert.Equal((int)PvePhase.Lost, end[0].B);
        }

        // ------------------------------------------------------------------ 堡垒与八个象限（PVE-07、08）

        // ------------------------------------------------------------------ 机器人与运兵舱（GDD-06-R001.2、R036、R037、R053 至 R055）

    }
}
