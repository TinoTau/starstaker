using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>
    /// 局内成长（V0.27.1，PVE-73 起）：肉鸽元素与三个维度的等级（GDD-04）、五种副武器（GDD-03）、素材清单（PVE-75）、线上格式。
    /// 用的是真实的规则集 pve-zone；玩家与土著都摆在堡垒里整平的那块地上，免得地形起伏挡住视线。
    /// </summary>
    public partial class GrowthTests
    {
        const int Rifle = MatchRuleSet.UnitRifle, Sword = MatchRuleSet.UnitSword;
        const int Grunt = MatchRuleSet.UnitNativeGrunt, Elite = MatchRuleSet.UnitNativeElite, Shooter = MatchRuleSet.UnitNativeShooter;

        sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public int Count(MatchEventType t) { int n = 0; foreach (var e in All) if (e.Type == t) n++; return n; }
        }

        /// <summary>安静的 PvE 对局：不刷怪、不出动物、不造机器人、外墙武器不开火、不随机掉落；只留测试自己摆的东西。</summary>
        static MatchRuleSet Rules(int secondary = -1, int mainLevel = 0, int secLevel = 0)
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Growth.DefaultSecondary=" + secondary, "Growth.StartMainLevel=" + mainLevel, "Growth.StartSecLevel=" + secLevel } });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f; r.Pve.HurricaneEverySec = 1e6f;
            r.Weapons[MatchRuleSet.WeaponFortTurret].Damage = 0f;
            r.Growth.ElementDropChance = 0f; r.Growth.CommonDropChance = 0f; r.Growth.RareDropChance = 0f;
            return r;
        }

        static Simulation Start(MatchRuleSet r, out Log log, out int player, int unit = Rifle)
        {
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            player = s.JoinPlayer(0, unit);
            Assert.True(player >= 0);
            s.Step();
            var c = s.Terrain.FortCentre;
            Put(s, player, c.X - 10f, c.Z);
            s.E[player].M.SafeLeft = 0;
            return s;
        }

        static void Put(Simulation s, int e, float x, float z)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }

        /// <summary>在玩家前方（+X）dx 米、侧面 dz 米处摆一只土著。hold：站着不动、不出手。</summary>
        static int Native(Simulation s, int player, int unit, float dx, float dz = 0f, bool hold = true)
        {
            for (int i = 0; i < s.BossEntity; i++)
            {
                if (s.E[i].Kind != EntityKind.Monster || s.E[i].Faction != s.Rules.WildFaction || s.E[i].Alive) continue;
                s.E[i].Unit = (short)unit; s.E[i].Shield = s.Rules.Units[unit].MaxShield; s.E[i].Target = -1; s.E[i].SiegeOctant = -1;
                Put(s, i, s.E[player].M.Pos.X + dx, s.E[player].M.Pos.Z + dz);
                if (hold) s.E[i].M.StaggerLeft = 1000000;
                return i;
            }
            throw new InvalidOperationException("no free native slot");
        }

        uint seq = 1;
        void Press(Simulation s, int e, byte buttons, int ticks = 1, float aim = 0f)
        {
            for (int k = 0; k < ticks; k++) { s.SubmitInput(e, InputCmd.From(new Vec2(0, 0), aim, buttons), seq++, 0, -1f); s.Step(); }
        }

        void Wait(Simulation s, int e, double seconds) { Press(s, e, 0, (int)Math.Round(seconds * s.Rules.TickHz)); }

        static void Kill(Simulation s, int by, int target)
        {
            s.Damage(by, s.E[by].Faction, 0, target, s.Rules.Weapons[MatchRuleSet.WeaponEnvironment], 1e7f, 0, 0, -1);
            Assert.False(s.E[target].Alive);
        }

        [Fact]
        public void OnlyThePveZoneHasGrowthAndTheOctagonKeepsItsFeel()
        {
            foreach (string name in MatchRuleSet.Names)
                Assert.Equal(name == "pve-zone", MatchRuleSet.Create(name).Growth.Enabled);
            var oct = new Simulation(MatchRuleSet.PublicArena());
            Assert.False(oct.GrowthOn); Assert.Null(oct.Objects); Assert.Null(oct.MaterialTally);
            Assert.Equal(0, oct.MainLevel(0, Rog.Speed));
            // 0 级的换算原样返回：没有成长的规则集里出手间隔、射程逐位不变
            var g = new GrowthRules();
            Assert.Equal(0.45f, g.Cooldown(0.45f, 0)); Assert.Equal(1f, g.RangeMul(0));
            Assert.Equal(6, g.MainMax); Assert.Equal(5, g.SecMax); // GDD-04-R001.2
        }

        [Fact]
        public void AnEliteDropsAnElementWhichIsPickedUpCarriedOnePerKindAndSpentForALevel()
        {
            Log log; int p;
            var s = Start(Rules(), out log, out p);
            int q = s.SlotOf[p];
            int elite = Native(s, p, Elite, 1f);
            Kill(s, p, elite);
            Assert.Equal(1, s.PickupCount); Assert.Equal(1, log.Count(MatchEventType.ElementDropped));
            int dim = s.Pickups[0].Dim;
            Assert.Equal(1, s.MaterialTally[MatchRuleSet.MatCore]);          // 精英必掉一份稀有素材
            Wait(s, p, 0.1);                                                  // 就在脚边：捡起来
            Assert.Equal(0, s.PickupCount); Assert.True(s.Carry[q][dim]); Assert.Equal(1, log.Count(MatchEventType.ElementTaken));
            // 同一种已经带着一个：第二个留在地上（GDD-04-R010.1）
            s.Pickups[s.PickupCount++] = new Pickup { Pos = s.E[p].M.Pos, Dim = (byte)dim, DieTick = s.Tick + 300 };
            Wait(s, p, 0.2);
            Assert.Equal(1, s.PickupCount);
            // 用掉：主武器那个维度升一级；这下可以捡第二个了
            s.SubmitUseElement(p, dim, false); Wait(s, p, 0.1);
            Assert.Equal(1, s.RogMain[q][dim]); Assert.Equal(0, s.RogSec[q][dim]); Assert.Equal(1, log.Count(MatchEventType.RogueLevel));
            Assert.Equal(0, s.PickupCount); Assert.True(s.Carry[q][dim]);
            s.SubmitUseElement(p, dim, true); Wait(s, p, 0.1);
            Assert.Equal(1, s.RogSec[q][dim]); Assert.False(s.Carry[q][dim]);
            // 没带着的时候再用：什么也不发生
            s.SubmitUseElement(p, dim, false); Wait(s, p, 0.1);
            Assert.Equal(1, s.RogMain[q][dim]);
            // 没人捡的过期消失
            s.Pickups[s.PickupCount++] = new Pickup { Pos = new Vec2(s.E[p].M.Pos.X + 8f, s.E[p].M.Pos.Z), Dim = 0, DieTick = s.Tick + 10 };
            Wait(s, p, 0.5);
            Assert.Equal(0, s.PickupCount);
        }

        [Fact]
        public void AMatchDropsAtMostFifteenElementsSoloAndHalfAgainMorePerExtraPlayer()
        {
            var g = new GrowthRules();
            Assert.Equal(15, g.MaxElements(1)); Assert.Equal(23, g.MaxElements(2)); Assert.Equal(30, g.MaxElements(3)); Assert.Equal(38, g.MaxElements(4)); // PVE-83
            Log log; int p;
            var r = Rules();
            r.Growth.ElementDropChance = 1f; r.Growth.PaceElements = false; r.Growth.ElementLifeSec = 0.1f;
            var s = Start(r, out log, out p);
            for (int k = 0; k < 40; k++) { Kill(s, p, Native(s, p, k % 3 == 0 ? Elite : Grunt, 30f)); Wait(s, p, 0.2); }
            Assert.Equal(15, s.ElementsDropped); Assert.Equal(15, log.Count(MatchEventType.ElementDropped)); // 到了上限，精英也不再掉
            // 按进度放出：小怪掉的在对局前段只放出一部分，精英掉的不受节奏限制
            r = Rules(); r.Growth.ElementDropChance = 1f; r.Pve.MatchSec = 1000f; r.Pve.BossLastSec = 100f;
            s = Start(r, out log, out p);
            for (int k = 0; k < 10; k++) Kill(s, p, Native(s, p, Grunt, 30f));
            Assert.Equal(1, s.ElementsDropped);                                       // 开局：15 个里只放出第 1 个
            Kill(s, p, Native(s, p, Elite, 30f));
            Assert.Equal(2, s.ElementsDropped);
        }

        [Fact]
        public void ACarriedElementCanBeDroppedForATeammateAndItsOwnerDoesNotGrabItStraightBack()
        {
            // PVE-88（GDD-04-R010.3）
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 2, DynamicJoin = true, LagCompMaxMs = 350f });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r);
            var log = new Log(); s.Events = log;
            int a = s.JoinPlayer(0, Rifle), b = s.JoinPlayer(0, Rifle);
            s.Step();
            var c = s.Terrain.FortCentre;
            Put(s, a, c.X - 10f, c.Z); Put(s, b, c.X + 10f, c.Z);
            int qa = s.SlotOf[a], qb = s.SlotOf[b];
            s.Carry[qa][Rog.Speed] = true;
            s.SubmitDropElement(a, Rog.Speed);
            for (int k = 0; k < 30; k++) s.Step();
            Assert.False(s.Carry[qa][Rog.Speed]); Assert.Equal(1, s.PickupCount);  // 扔下了，自己站在上面也不会又捡回去
            Assert.Equal(0, s.ElementsDropped);                                     // 不算进这一局的掉落上限
            Put(s, b, c.X - 10f, c.Z);                                              // 队友走过来：捡走
            s.Step();
            Assert.True(s.Carry[qb][Rog.Speed]); Assert.Equal(0, s.PickupCount);
            // 没带着的时候扔：什么也不发生
            s.SubmitDropElement(a, Rog.Speed); s.Step();
            Assert.Equal(0, s.PickupCount);
        }

        [Fact]
        public void LevelsStopAtSixForTheMainWeaponAndFiveForTheSecondary()
        {
            Log log; int p;
            var s = Start(Rules(-1, 6, 5), out log, out p);
            int q = s.SlotOf[p];
            s.Carry[q][Rog.Range] = true;
            s.SubmitUseElement(p, Rog.Range, false); Wait(s, p, 0.1);
            Assert.Equal(6, s.RogMain[q][Rog.Range]); Assert.True(s.Carry[q][Rog.Range]); // 满级：元素留着
            s.SubmitUseElement(p, Rog.Range, true); Wait(s, p, 0.1);
            Assert.Equal(5, s.RogSec[q][Rog.Range]); Assert.True(s.Carry[q][Rog.Range]);
            Assert.Equal(0, log.Count(MatchEventType.RogueLevel));
        }

        [Fact]
        public void TheSpeedLevelShortensTheAttackIntervalInTheSharedMotor()
        {
            Func<int, int> cooldownAt = level =>
            {
                Log log; int p;
                var r = Rules(-1, level); r.WithoutWindup();
                var s = Start(r, out log, out p, Sword);
                Press(s, p, InputCmd.Light);
                Assert.Equal(level, s.E[p].M.RogSpeed);
                return s.E[p].M.AttackCd;
            };
            var rules = Rules();
            float cd = rules.Weapons[MatchRuleSet.WeaponSword].CooldownSec;
            Assert.Equal(PlayerMotor.Ticks(cd, 30), cooldownAt(0));
            Assert.Equal(PlayerMotor.Ticks(cd / (1f + rules.Growth.SpeedPerLevel * 5), 30), cooldownAt(5));
            Assert.True(cooldownAt(5) < cooldownAt(0));
        }

        [Fact]
        public void TheRangeLevelLengthensTheSwordAndTheTrackLevelFeedsItsDamageBackAsShield()
        {
            Func<int, float[]> strike = level =>
            {
                Log log; int p;
                var r = Rules(-1, level); r.WithoutWindup();
                var s = Start(r, out log, out p, Sword);
                float reach = r.Weapons[MatchRuleSet.WeaponSword].Range;
                int far = Native(s, p, Elite, reach * 1.25f + r.Units[Elite].Radius); // 比 0 级的剑远四分之一
                Wait(s, p, 0.1);
                s.E[p].Shield = 100f;
                float before = s.E[far].Shield, mine = s.E[p].Shield;
                Press(s, p, InputCmd.Light, 1);                                       // 不带突进的一剑
                return new[] { before - s.E[far].Shield, s.E[p].Shield - mine };
            };
            float[] plain = strike(0), levelled = strike(6);
            Assert.Equal(0f, plain[0]);                                               // 0 级够不着
            Assert.True(levelled[0] > 0f, "a range-6 sword did not reach");
            var g = new GrowthRules();
            // 吸能：造成伤害的（每级比例 × 6 级），加上这一 tick 的自然恢复
            float regen = MatchRuleSet.DefaultUnits()[Sword].MaxShield * new EquipRules().RegenBaseFraction / 30f;
            Assert.InRange(levelled[1], levelled[0] * g.LifestealPerLevel * 6 - 0.01f, levelled[0] * g.LifestealPerLevel * 6 + regen + 0.01f);
        }

        [Fact]
        public void TheMineLandsAheadWaitsItsFuseAndBlastsEveryNativeInRangeThenRecharges()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Mine);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Assert.Equal(1, s.SecCharges[q]);
            float d = r.Growth.Mine.ThrowDist, blast = r.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius;
            int a = Native(s, p, Elite, d), b = Native(s, p, Grunt, d + blast - 1.5f), c = Native(s, p, Grunt, d + blast + 3f);
            Wait(s, p, 0.1);
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(1, s.ObjectCount); Assert.Equal(SecondaryKind.Mine, s.Objects[0].Kind); Assert.Equal(0, s.SecCharges[q]);
            Assert.InRange(s.Objects[0].Pos.X - s.E[p].M.Pos.X, d - 0.6f, d + 0.01f);
            Assert.True(s.E[a].Alive);                                                // 引信还没走完
            Press(s, p, InputCmd.Secondary, 5);                                       // 没有次数了：按着也不会再扔
            Assert.Equal(1, s.ObjectCount);
            Wait(s, p, r.Growth.Mine.FlightSec + r.Growth.Mine.FuseSec + 0.1);
            Assert.Equal(0, s.ObjectCount); Assert.Equal(1, log.Count(MatchEventType.Explode));
            // 固定造成目标最大护盾的 33%（GDD-01-R009.3）；对精英、首领是 10%（EQP-07）；范围外的没事
            Assert.Equal(r.Units[Elite].MaxShield * 0.90f, s.E[a].Shield, 1); Assert.Equal(r.Units[Grunt].MaxShield * 0.67f, s.E[b].Shield, 1);
            Assert.True(r.Units[Elite].Heavy && r.Units[MatchRuleSet.UnitNativeBoss].Heavy && !r.Units[Grunt].Heavy);
            Assert.Equal(r.Units[Grunt].MaxShield, s.E[c].Shield);
            Assert.Equal(0.33f, r.Weapons[MatchRuleSet.WeaponTriMine].MaxShieldFraction); Assert.Equal(0f, r.Weapons[MatchRuleSet.WeaponTriMine].StaggerSec);
            // 充能 30 秒（GDD-03-R001）：释放即开始恢复
            Wait(s, p, r.Growth.Mine.ChargeSec - r.Growth.Mine.FlightSec - r.Growth.Mine.FuseSec - 1.0);
            Assert.Equal(0, s.SecCharges[q]);
            Wait(s, p, 1.5);
            Assert.Equal(1, s.SecCharges[q]); Assert.Equal(0, s.SecReadyTick[q]);
        }

        [Fact]
        public void SmokeHidesThePlayerFromNativesEvenUpCloseUntilItClears()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Smoke);
            var s = Start(r, out log, out p);
            int n = Native(s, p, Grunt, 14f, 0f, false);
            s.E[n].M.StaggerLeft = 0;
            Wait(s, p, 0.3);
            Assert.Equal(p, s.E[n].Target);                                           // 没有烟：盯上玩家
            s.E[n].M.StaggerLeft = 1000000;                                           // 让它站住，只看索敌
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(SecondaryKind.Smoke, s.Objects[0].Kind);
            Assert.True(s.SmokeRadius(in s.Objects[0]) < s.Objects[0].Radius);        // 正在散开
            Wait(s, p, r.Growth.Smoke.SpreadSec + 0.1);
            Assert.Equal(s.Objects[0].Radius, s.SmokeRadius(in s.Objects[0]));
            s.E[n].M.StaggerLeft = 0; s.E[n].Target = -1;
            Wait(s, p, 0.3);
            Assert.NotEqual(p, s.E[n].Target);                                        // 隔着烟：看不见
            // 贴到跟前也一样看不见：规则只有“遮挡普通视野”（GDD-03-R009.1）
            Vec2 home = s.E[p].M.Pos;
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z);                        // 玩家站进烟里
            Put(s, n, s.Objects[0].Pos.X + 1.5f, s.Objects[0].Pos.Z);
            s.E[n].M.StaggerLeft = 1000000; s.E[n].Target = -1;
            Assert.NotEqual(p, s.NearestHostile(s.E[n].M.Pos, 20f, s.Rules.WildFaction, -1));
            Put(s, p, home.X, home.Z);
            // 烟散了：又看得见
            Put(s, n, s.E[p].M.Pos.X + 14f, s.E[p].M.Pos.Z);
            Wait(s, p, r.Growth.Smoke.LifeSec);
            Assert.Equal(0, s.ObjectCount);
            Assert.Equal(p, s.NearestHostile(s.E[n].M.Pos, 20f, s.Rules.WildFaction, -1));
        }

        [Fact]
        public void TheEyeGivesSightSeesThroughSmokeAndOnlyTwoStayDeployed()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Eye, 0, 1);                              // 追踪 1 级：离开范围后标记 10 秒
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Assert.Equal(2, s.SecCharges[q]);                                         // 真眼两次（GDD-03-R001）
            Press(s, p, InputCmd.Secondary);
            Vec2 eye = s.Objects[0].Pos;
            // 一只远在玩家视野（40 米）之外、但在真眼范围里……做不到（真眼就在玩家面前）：改为把玩家挪远，看真眼那里的土著仍然看得见
            int n = Native(s, p, Grunt, r.Growth.Eye.ThrowDist + 5f);
            Put(s, p, eye.X - 200f, eye.Z);
            Wait(s, p, 0.2);
            Assert.True(s.Vis[0][n], "a native next to the true eye is not seen");
            // 离开真眼的范围：标记还在，10 秒后才看不见
            Put(s, n, eye.X + s.Objects[0].Radius + 30f, eye.Z);
            Wait(s, p, 1);
            Assert.True(s.Vis[0][n]);
            Wait(s, p, r.Growth.Eye.MarkMinSec);
            Assert.False(s.Vis[0][n]);
            // 第二只、第三只：最早的那只消失（GDD-03-R015）
            Wait(s, p, 1); Press(s, p, InputCmd.Secondary);
            Assert.Equal(2, s.ObjectCount);
            s.SecCharges[q] = 1; Wait(s, p, 1); Press(s, p, InputCmd.Secondary);
            Assert.Equal(2, s.ObjectCount);
            Assert.NotEqual(eye.X, s.Objects[0].Pos.X);
        }

        [Fact]
        public void TheBarrierTakesHostileMeleeAndShotsOnItsShieldAndLetsFriendlyOnesThrough()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Barrier);
            var s = Start(r, out log, out p, Sword);
            float full = r.Units[Sword].MaxShield * r.Growth.Barrier.ShieldFraction;
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(SecondaryKind.Barrier, s.Objects[0].Kind); Assert.Equal(full, s.Objects[0].Hp);
            Assert.Equal(1200f, full);                                                // 主人护盾的 400%（GDD-03-R016.1）
            // 屏障在玩家面前 2 米。屏障那一边的土著近战打过来：屏障吃掉
            int n = Native(s, p, Grunt, r.Growth.Barrier.Ahead + 1f);
            var claw = r.Weapons[MatchRuleSet.WeaponNativeClaw];
            float shield = s.E[p].Shield;
            s.Damage(n, s.E[n].Faction, 0, p, claw, claw.Damage, 0, 0, -1);
            Assert.Equal(shield, s.E[p].Shield); Assert.Equal(full - claw.Damage, s.Objects[0].Hp);
            // 玩家隔着屏障打它：照常命中（友方的攻击可以通过）
            float before = s.E[n].Shield;
            s.Damage(p, 0, 0, n, r.Weapons[MatchRuleSet.WeaponSword], 20f, 0, 0, -1);
            Assert.Equal(before - 20f, s.E[n].Shield);
            // 绕到屏障这一边的土著：屏障不挡
            int near = Native(s, p, Grunt, 0f, 1.2f);
            s.Damage(near, s.E[near].Faction, 0, p, claw, claw.Damage, 0, 0, -1);
            Assert.Equal(shield - claw.Damage, s.E[p].Shield);
            // 投射的土著隔着屏障射击：弹道停在屏障上
            s.E[n].Alive = false; s.E[near].Alive = false;
            int shooter = Native(s, p, Shooter, 9f, 0f, false);
            s.E[shooter].M.StaggerLeft = 0;
            float hp = s.Objects[0].Hp; shield = s.E[p].Shield;
            Wait(s, p, 3);
            Assert.True(s.Objects[0].Hp < hp, "the barrier took no shot");
            Assert.True(s.E[p].Shield >= shield);
            // 到时间消失（没有追踪等级：8 秒，占位）
            Wait(s, p, r.Growth.Barrier.LifeSec);
            Assert.Equal(0, s.ObjectCount);
        }

        [Fact]
        public void TheBarrierCurvesWithTheSpeedLevelUntilItSurroundsAndLastsLongerWithTheTrackLevel()
        {
            var b = new BarrierRules();
            Assert.Equal(1, BarrierShape.Segments(0f, b)); Assert.Equal(b.Segments, BarrierShape.Segments(1f, b));
            var centre = new Vec2(100f, 100f);
            // 平直：正面过来的被挡，侧面绕过去的不挡
            Assert.True(BarrierShape.Crossed(centre, 0f, 6f, 0f, b, new Vec2(105f, 100f), new Vec2(95f, 100f)));
            Assert.False(BarrierShape.Crossed(centre, 0f, 6f, 0f, b, new Vec2(105f, 104f), new Vec2(95f, 104f)));
            // 一整圈：从任何方向打向圈里的人都被挡
            float rb = BarrierShape.Radius(6f, 6.2831853f, b);
            Assert.Equal(b.SurroundMinRadius, rb);
            var inside = new Vec2(centre.X - rb, centre.Z);
            for (int k = 0; k < 8; k++)
            {
                float a = k * 0.7853982f;
                Assert.True(BarrierShape.Crossed(centre, 0f, 6f, 6.2831853f, b, new Vec2(inside.X + (float)Math.Cos(a) * 9f, inside.Z + (float)Math.Sin(a) * 9f), inside), "open at " + k);
            }
            // 追踪 1 级 10 秒、满级 30 秒（GDD-03-R016.4）；0 级是占位的 8 秒
            Assert.Equal(8f, GrowthRules.Stepped(0, 5, b.LifeSec, b.LifeMinSec, b.LifeMaxSec));
            Assert.Equal(10f, GrowthRules.Stepped(1, 5, b.LifeSec, b.LifeMinSec, b.LifeMaxSec));
            Assert.Equal(30f, GrowthRules.Stepped(5, 5, b.LifeSec, b.LifeMinSec, b.LifeMaxSec));
            // 放出来的屏障带着放出时的等级
            Log log; int p;
            var r = Rules((int)SecondaryKind.Barrier, 0, 5);
            var s = Start(r, out log, out p);
            Press(s, p, InputCmd.Secondary);
            Assert.InRange(s.Objects[0].Arc, 6.28f, 6.29f);
            Assert.Equal(s.Tick + 30 * 30, s.Objects[0].DieTick);
        }

        [Fact]
        public void TheStationGivesEveryLevelPlusOneOncePerPlayerUntilTheyDie()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Station, 2);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Press(s, p, InputCmd.Secondary);
            Assert.Equal(SecondaryKind.Station, s.Objects[0].Kind); Assert.Equal(6, s.Objects[0].Uses);
            // 站立在面前 2 米，触碰范围 1.6 米：走过去才领得到
            Assert.Equal(2, s.MainLevel(p, Rog.Speed));
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(1, log.Count(MatchEventType.StationBuff)); Assert.Equal(5, s.Objects[0].Uses);
            for (int d = 0; d < Rog.Dims; d++) { Assert.Equal(3, s.MainLevel(p, d)); Assert.Equal(1, s.SecLevel(p, d)); Assert.Equal(2, s.RogMain[q][d]); }
            Assert.Equal(3, s.E[p].M.RogSpeed);                                       // 出手间隔按增益后的等级
            Wait(s, p, 2);
            Assert.Equal(1, log.Count(MatchEventType.StationBuff));                   // 同一座站每人一次
            // 死亡后重置资格（GDD-03-R019.3）
            s.Objects[0].DieTick = s.Tick + 100000;
            Kill(s, Native(s, p, Grunt, 30f), p);
            Wait(s, p, r.RespawnSec + 0.5);
            Assert.True(s.E[p].Alive);
            Put(s, p, s.Objects[0].Pos.X, s.Objects[0].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(2, log.Count(MatchEventType.StationBuff)); Assert.Equal(4, s.Objects[0].Uses);
            // 增益到时间结束（两次叠加的是时长：15 + 15 秒）
            Wait(s, p, r.Growth.Station.BuffMinSec * 2 + 1);
            Assert.Equal(2, s.MainLevel(p, Rog.Speed));
        }

        [Fact]
        public void NativesAttackTheStationAndTheBarrierUntilTheirShieldIsGone()
        {
            foreach (var kind in new[] { SecondaryKind.Station, SecondaryKind.Barrier })
            {
                Log log; int p;
                var r = Rules((int)kind);
                var s = Start(r, out log, out p);
                Press(s, p, InputCmd.Secondary);
                float full = s.Objects[0].Hp;
                Vec2 at = s.Objects[0].Pos;
                Put(s, p, at.X - 300f, at.Z);                                         // 玩家走远：附近只剩这个实体
                s.Objects[0].DieTick = int.MaxValue;
                int n = Native(s, p, Grunt, 0f, 0f, false);
                Put(s, n, at.X + 6f, at.Z); s.E[n].M.StaggerLeft = 0;
                Wait(s, p, 4);
                Assert.True(s.ObjectCount == 1 && s.Objects[0].Hp < full, kind + " was not attacked");
                Assert.True(Vec2.DistSq(s.E[n].M.Pos, at) < 3.5f * 3.5f, "the native did not walk up to the " + kind);
                s.Objects[0].Hp = 1f;
                Wait(s, p, 2);
                Assert.Equal(0, s.ObjectCount);                                       // 打空了：消失
            }
        }

        static MatchRuleSet Equipped(string set, int secondary = -1)
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = (set.Length > 0 ? set + " " : "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries) });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f;
            r.Growth.DefaultSecondary = secondary;
            return r;
        }

        [Fact]
        public void EquipmentAttributesFollowTheRuleBookFivePercentSpeedTenPercentShieldOnePercentRegenPerLevel()
        {
            // GDD-05-R006。没有属性时：恢复是每秒 1% 最大护盾
            Log log; int p;
            var s = Start(Equipped(""), out log, out p);
            Assert.Equal(300f, s.MaxShieldOf(p));
            s.E[p].Shield = 100f; Wait(s, p, 10);
            Assert.Equal(130f, s.E[p].Shield, 1);
            // 护盾上限 10 级 = 200%，恢复 10 级 = 每秒 11%；单次伤害上限也按放大后的护盾算
            s = Start(Equipped("Equip.StartShield=10 Equip.StartRegen=10 Equip.StartSpeed=10"), out log, out p);
            Assert.Equal(600f, s.MaxShieldOf(p)); Assert.Equal(600f, s.E[p].Shield);
            s.E[p].Shield = 100f; Wait(s, p, 2);
            Assert.Equal(100f + 2f * 66f, s.E[p].Shield, 1);
            int n = Native(s, p, Grunt, 3f);
            s.E[p].Shield = 600f;
            s.Damage(n, s.E[n].Faction, 0, p, s.Rules.Weapons[MatchRuleSet.WeaponBossFist], 5000f, 0, 0, -1);
            Assert.Equal(600f - 600f * s.Rules.MeleeCapFraction, s.E[p].Shield, 1);
            // 移动速度 10 级 = 150%
            Func<int, float> walked = level =>
            {
                Log l2; int q;
                var sim = Start(Equipped("Equip.StartSpeed=" + level), out l2, out q);
                float x0 = sim.E[q].M.Pos.X;
                for (int k = 0; k < 30; k++) { sim.SubmitInput(q, InputCmd.From(new Vec2(1, 0), 0f, 0), seq++, 0, -1f); sim.Step(); }
                return sim.E[q].M.Pos.X - x0;
            };
            float plain = walked(0), fast = walked(10);
            Assert.Equal(6f, plain, 1); Assert.Equal(9f, fast, 1);
        }

        [Fact]
        public void ChargeCountAndChargeSpeedFollowTheFormulaOfTheRuleBook()
        {
            var e = new EquipRules();
            // 容量 floor(C0 × (1 + 0.1 × 次数等级))：三角雷 1 次，10 级 2 次；真眼 2 次，5 级 3 次、10 级 4 次
            Assert.Equal(1, e.Capacity(1, 0)); Assert.Equal(1, e.Capacity(1, 9)); Assert.Equal(2, e.Capacity(1, 10));
            Assert.Equal(3, e.Capacity(2, 5)); Assert.Equal(4, e.Capacity(2, 10));
            // 冷却 T0 ÷ (1 + 0.05 × 速度等级 + 0.25 × 容量的小数部分)
            Assert.Equal(30f, e.ChargeSec(30f, 1, 0, 0));
            Assert.Equal(30f / 1.5f, e.ChargeSec(30f, 1, 10, 0), 3);
            Assert.Equal(30f / (1f + 0.25f * 0.5f), e.ChargeSec(30f, 1, 0, 5), 3);
            Log log; int p;
            var s = Start(Equipped("Equip.StartChargeCount=10 Equip.StartChargeSpeed=10", (int)SecondaryKind.Mine), out log, out p);
            int q = s.SlotOf[p];
            Assert.Equal(2, s.SecCharges[q]); Assert.Equal(2, s.SecCapacity(q)); Assert.Equal(20f, s.SecChargeSec(q), 3);
        }

        [Fact]
        public void MaterialsAreTalliedForTheMatchAndOnlyKillsByTheDefendersDrop()
        {
            Log log; int p;
            var r = Rules();
            r.Growth.CommonDropChance = 1f; r.Growth.ElementDropChance = 1f;
            var s = Start(r, out log, out p);
            Kill(s, p, Native(s, p, Grunt, 12f));
            Assert.Equal(1, s.MaterialTally[MatchRuleSet.MatHide]); Assert.Equal(1, s.PickupCount);
            // 环境打死的（沙虫）不掉
            int n = Native(s, p, Grunt, 15f);
            s.Damage(-1, -1, 0, n, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e7f, 0, 0, -1);
            Assert.False(s.E[n].Alive);
            Assert.Equal(1, s.MaterialTally[MatchRuleSet.MatHide]); Assert.Equal(1, s.PickupCount);
            Assert.Equal(1, log.Count(MatchEventType.MaterialDrop));
            Assert.Equal(8, r.Materials.Length);
        }

        [Fact]
        public void TheGrowthStateTravelsInTheSnapshotAndTheClientReadsBackWhatTheServerHas()
        {
            Log log; int p;
            var r = Rules((int)SecondaryKind.Barrier, 3, 2);
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Press(s, p, InputCmd.Secondary);
            s.Carry[q][Rog.Track] = true;
            s.Pickups[s.PickupCount++] = new Pickup { Pos = new Vec2(s.E[p].M.Pos.X + 20f, s.E[p].M.Pos.Z), Dim = 1, DieTick = s.Tick + 3000 };
            s.MaterialTally[MatchRuleSet.MatCore] = 7;
            while (s.Tick % r.Pve.StateEverySnapshots != 0) Press(s, p, 0);
            foreach (int viewer in new[] { p, -1 })
            {
                var buf = new byte[Proto.MaxMessage];
                var w = new W(buf);
                Proto.WriteSnapshot(ref w, s, viewer, viewer >= 0 ? 0 : -1, null);
                var rd = new R(buf, 0, w.N);
                Assert.Equal(Proto.SSnapshot, rd.U8());
                var h = Proto.ReadSnapshotHeader(ref rd);
                if (viewer >= 0) Assert.Equal(3, h.Motor.RogSpeed);
                for (int kind = 0; kind < Proto.KindCount; kind++) { int n = rd.U16(); for (int k = 0; k < n; k++) { int id; Proto.ReadEntity(ref rd, r.ArenaSize, (EntityKind)kind, out id); } }
                int pn = rd.U16(); for (int k = 0; k < pn; k++) Proto.ReadProjectile(ref rd, r.ArenaSize);
                Assert.Equal(0, rd.U16());
                var pve = new PveView(); var g = new GrowthView();
                Assert.True(Proto.ReadPve(ref rd, r.ArenaSize, ref pve));
                Proto.ReadGrowth(ref rd, r.ArenaSize, ref g);
                rd.Done();
                Assert.Equal(viewer >= 0, g.Own);
                if (viewer >= 0)
                {
                    Assert.Equal((int)SecondaryKind.Barrier, g.SecKind); Assert.Equal(0, g.Charges);
                    Assert.InRange(g.ReadyTicks, 1, 60 * 30);
                    for (int d = 0; d < Rog.Dims; d++) { Assert.Equal(3, g.Main[d]); Assert.Equal(2, g.Sec[d]); Assert.Equal(d == Rog.Track, g.Carry[d]); }
                }
                Assert.Equal(1, g.Pickups); Assert.Equal(1, g.PickupDim[0]);
                Assert.InRange(g.PickupPos[0].X, s.Pickups[0].Pos.X - 0.02f, s.Pickups[0].Pos.X + 0.02f);
                Assert.Equal(1, g.Objects);
                var o = g.Obj[0];
                Assert.Equal(SecondaryKind.Barrier, o.Kind); Assert.Equal(0, o.Faction); Assert.Equal(1f, o.Hp01);
                Assert.InRange(o.Width, s.Objects[0].Width - 0.01f, s.Objects[0].Width + 0.01f);
                Assert.InRange(o.Arc, s.Objects[0].Arc - 0.02f, s.Objects[0].Arc + 0.02f);
                Assert.InRange(o.TicksLeft, 1, 30 * 30);
                Assert.Equal(7, g.Materials[MatchRuleSet.MatCore]);
            }
        }

        [Fact]
        public void TwoRunsOfTheSameMatchWithGrowthAreIdentical()
        {
            Func<ulong> run = () =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 2, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.DefaultSecondary=0", "Growth.ElementDropChance=0.5" } });
                var s = new Simulation(r);
                int p = s.JoinPlayer(0, Rifle);
                uint q = 1;
                for (int k = 0; k < 60 * 30; k++)
                {
                    s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), k * 0.01f, (byte)(InputCmd.Light | (k % 200 == 0 ? InputCmd.Secondary : 0))), q++, 0, -1f);
                    if (k % 90 == 0) s.SubmitUseElement(p, k / 90 % Rog.Dims, false);
                    s.Step();
                }
                ulong h = s.StateHash();
                for (int d = 0; d < Rog.Dims; d++) h = h * 31 + s.RogMain[0][d];
                return h * 31 + (ulong)s.PickupCount * 7 + (ulong)s.ObjectCount;
            };
            Assert.Equal(run(), run());
        }
    }
}
