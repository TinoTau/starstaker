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
            var r = Outfitted("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f },
                "Growth.StartMainLevel=" + mainLevel + " Growth.StartSecLevel=" + secLevel, secondary);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.Fort.WeaponsFire = false;   // 堡垒上的攻击组件不开火（原来是把占位炮台的伤害设成 0，ARC-R298 换掉了）
            r.Growth.ElementDropChance = 0f; r.Growth.CommonDropChance = 0f; r.Growth.RareDropChance = 0f;
            return r;
        }

        /// <summary>
        /// 测试的摆设：这份规则集里测试要玩家“开局就带着”的副武器、A 套 B 套件数、五种属性的等级。规则集里已经没有这样的数值覆盖（EQP-60：属性与套装只来自穿上的装备），
        /// 这里是测试在玩家进场后直接把状态摆好（副武器走 Simulation.Equip，也就是 Wear 用的那一步；属性直接写），为的是单独量一种效果：
        /// 合规的实物装备每件必带词条，没法只穿“纯套装”或“三项都 10 级”。整身实物装备的路径由 GrowthTests.Loadout.cs 验证。
        /// </summary>
        sealed class Outfit { public int Secondary = -1, A, B; public int[] Attrs = new int[Attr.Count]; }
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<MatchRuleSet, Outfit> outfits = new System.Runtime.CompilerServices.ConditionalWeakTable<MatchRuleSet, Outfit>();
        static readonly string[] AttrKeys = { "Speed", "Shield", "Regen", "ChargeSpeed", "ChargeCount" };

        /// <summary>建规则集并记下摆设。tuning 里写成 Attr.Shield=10 这样的是属性等级（摆设），其余照常是规则的数值覆盖。</summary>
        static MatchRuleSet Outfitted(string name, MatchParams mp, string tuning, int secondary = -1, int a = 0, int b = 0)
        {
            var o = new Outfit { Secondary = secondary, A = a, B = b };
            var rest = new List<string>();
            foreach (string t in tuning.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = t.IndexOf('=');
                int k = t.StartsWith("Attr.") && eq > 0 ? Array.IndexOf(AttrKeys, t.Substring(5, eq - 5)) : -1;
                if (t.StartsWith("Attr.") && k < 0) throw new ArgumentException("unknown attribute in test outfit: " + t);
                if (k >= 0) o.Attrs[k] = int.Parse(t.Substring(eq + 1)); else rest.Add(t);
            }
            mp.Tuning = rest.ToArray();
            var r = MatchRuleSet.Create(name, mp);
            outfits.Add(r, o);
            return r;
        }

        /// <summary>把这份规则集的摆设放到一名刚进场的玩家身上（没有摆设的规则集什么都不做）。</summary>
        static void Dress(Simulation s, int player)
        {
            Outfit o;
            if (!outfits.TryGetValue(s.Rules, out o)) return;
            int q = s.SlotOf[player];
            for (int k = 0; k < Attr.Count; k++) s.Attrs[q][k] = (byte)o.Attrs[k];
            s.Equip(player, o.Secondary, o.A, o.B);
            s.E[player].Shield = s.MaxShieldOf(player);
        }

        /// <summary>进场并带上摆设。</summary>
        static int Join(Simulation s, int faction, int unit) { int e = s.JoinPlayer(faction, unit); if (e >= 0) Dress(s, e); return e; }

        static Simulation Start(MatchRuleSet r, out Log log, out int player, int unit = Rifle)
        {
            var s = new Simulation(r);
            log = new Log(); s.Events = log;
            player = Join(s, 0, unit);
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
                s.E[i].Unit = (short)unit; s.E[i].Shield = s.Rules.Units[unit].MaxShield; s.E[i].Target = -1; s.E[i].SiegeBuilding = -1;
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
                Assert.Equal(name == "pve-zone" || name == "pve-infiltration-test" /* 渗透测试也是一局主动 PvE（ARC-R203） */ || name == "squad-4v4" || name == "dualship-4v4" || name.StartsWith("inner-"), MatchRuleSet.Create(name).Growth.Enabled); // 内部世界带得进副武器和套装效果（ARC-R104） // 战术小队（15 个升级道具，SQD-02）、双船（击杀机器人得道具，DSH-04）也有局内成长
            var oct = new Simulation(MatchRuleSet.PublicArena());
            Assert.False(oct.GrowthOn); Assert.Null(oct.Objects); Assert.Null(oct.MaterialsOf);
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
            // 地上两样：一个元素，一份稀有素材（精英必掉；素材也是掉在地上的实物，捡到才算，PVE-128）
            Assert.Equal(2, s.PickupCount); Assert.Equal(1, log.Count(MatchEventType.ElementDropped));
            int dim = -1, cores = 0;
            for (int k = 0; k < s.PickupCount; k++) { if (s.Pickups[k].IsMaterial) { Assert.Equal(MatchRuleSet.MatCore, s.Pickups[k].Material); cores += s.Pickups[k].Count; } else dim = s.Pickups[k].Dim; }
            Assert.Equal(1, cores); Assert.InRange(dim, 0, Rog.Dims - 1);
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatCore]);
            Wait(s, p, 0.1);                                                  // 就在脚边：捡起来，归捡的人（EQP-65）
            Assert.Equal(1, s.MaterialsOf[q][MatchRuleSet.MatCore]);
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
            Assert.NotEqual(p, s.NearestHostile(0, s.E[n].M.Pos, 20f, s.Rules.WildFaction, -1));
            Put(s, p, home.X, home.Z);
            // 烟散了：又看得见
            Put(s, n, s.E[p].M.Pos.X + 14f, s.E[p].M.Pos.Z);
            Wait(s, p, r.Growth.Smoke.LifeSec);
            Assert.Equal(0, s.ObjectCount);
            Assert.Equal(p, s.NearestHostile(0, s.E[n].M.Pos, 20f, s.Rules.WildFaction, -1));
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
            var r = Outfitted("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f }, set, secondary);
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pods.ProduceEverySec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f; r.Pve.BossLastSec = 10f;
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
            s = Start(Equipped("Attr.Shield=10 Attr.Regen=10 Attr.Speed=10"), out log, out p);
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
                var sim = Start(Equipped("Attr.Speed=" + level), out l2, out q);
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
            var s = Start(Equipped("Attr.ChargeCount=10 Attr.ChargeSpeed=10", (int)SecondaryKind.Mine), out log, out p);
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
            // 素材掉在地上（PVE-128）：一个元素、一堆皮；还没人捡，不算数
            Func<int> hides = () => { int n2 = 0; for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial && s.Pickups[k].Material == MatchRuleSet.MatHide) n2 += s.Pickups[k].Count; return n2; };
            Assert.Equal(0, s.MaterialsOf[s.SlotOf[p]][MatchRuleSet.MatHide]); Assert.Equal(2, s.PickupCount); Assert.Equal(1, hides());
            // 环境打死的（沙虫）不掉
            int n = Native(s, p, Grunt, 15f);
            s.Damage(-1, -1, 0, n, r.Weapons[MatchRuleSet.WeaponEnvironment], 1e7f, 0, 0, -1);
            Assert.False(s.E[n].Alive);
            Assert.Equal(2, s.PickupCount); Assert.Equal(1, hides());
            Assert.Equal(1, log.Count(MatchEventType.MaterialDrop));
            Assert.Equal(8, r.Materials.Length);
            // 同一种素材掉在近处叠成一堆，不另起一个
            Kill(s, p, Native(s, p, Grunt, 13f));
            int piles = 0;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial) piles++;
            Assert.Equal(1, piles); Assert.Equal(2, hides());
            // 走过去：整堆捡走，归捡的人；光柱按稀有程度分（皮 0、核心 1、首领的部位 2、斩下的尾巴 3）
            int pile = -1;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial) pile = k;
            Put(s, p, s.Pickups[pile].Pos.X, s.Pickups[pile].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(2, s.MaterialsOf[s.SlotOf[p]][MatchRuleSet.MatHide]); Assert.Equal(0, hides());
            Assert.Equal(0, s.MaterialsLost);
            Assert.Equal(0, r.MaterialRarity[MatchRuleSet.MatHide]); Assert.Equal(1, r.MaterialRarity[MatchRuleSet.MatCore]); Assert.Equal(r.Materials.Length, r.MaterialRarity.Length);
        }

        [Fact]
        public void GearCanBeThrownOnTheGroundAndPickedUpBySomeoneElse() // EQP-60：“道具和装备都允许直接扔在地上，和暗黑系列一样”
        {
            Log log; int p;
            var r = Rules();
            r.Pve.Party = 2;
            var s = Start(r, out log, out p);
            int other = s.JoinPlayer(r.Pve.Defenders, Rifle);
            s.Step();
            int q = s.SlotOf[p], q2 = s.SlotOf[other];
            string text = "helmet:A:shield4+speed1:-";
            int item = r.Equip.CatalogueIndex(text);
            Assert.True(item >= 0); Assert.Equal(-1, r.Equip.CatalogueIndex("weapon:sword:9-9-9"));
            Assert.Equal(1, s.Bag[q][item]); Assert.True(s.Owns(p, text));
            Put(s, other, s.E[p].M.Pos.X + 20f, s.E[p].M.Pos.Z);
            int serial = s.BagSerial[q];
            s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(0, s.Bag[q][item]); Assert.False(s.Owns(p, text)); Assert.True(s.BagSerial[q] > serial);
            int at = -1;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].Dim == Pickup.Gear) at = k;
            Assert.True(at >= 0); Assert.Equal(item, s.Pickups[at].Item);
            Assert.Equal(1, log.Count(MatchEventType.LootDropped));
            // 没有了：再扔一次什么也不发生
            s.SubmitDropGear(p, item); s.Step();
            Assert.Equal(1, log.Count(MatchEventType.LootDropped));
            // 扔的人站在原地不会又捡回去
            Wait(s, p, 0.5);
            Assert.Equal(0, s.Bag[q][item]);
            // 扔在地上的装备不会消失（EQP-65）
            Wait(s, p, 300);
            Assert.Equal(Pickup.Gear, s.Pickups[at].Dim);
            // 另一个人走过来捡走，进他的背包，占一格（他带进来的那一件不占格子）
            Assert.Equal(0, s.PackUsed(q2));
            Put(s, other, s.Pickups[at].Pos.X, s.Pickups[at].Pos.Z);
            Wait(s, p, 0.1);
            Assert.Equal(1, s.Bag[q2][item]); Assert.Equal(1, s.Pack[q2][item]); Assert.Equal(1, s.PackUsed(q2)); Assert.True(s.Owns(other, text));
            for (int k = 0; k < s.PickupCount; k++) Assert.NotEqual(Pickup.Gear, s.Pickups[k].Dim);
            Assert.Equal(1, log.Count(MatchEventType.LootTaken));
            // 正穿在身上的唯一一件不能扔
            s.Wear(other, Loadout.Parse(text));
            s.SubmitDropGear(other, item); s.Step();                 // 两件：扔得掉一件，先扔捡来的那一件（腾出背包的格子）
            Assert.Equal(1, s.Bag[q2][item]); Assert.Equal(0, s.Pack[q2][item]); Assert.Equal(0, s.PackUsed(q2));
            Put(s, other, s.E[other].M.Pos.X + 10f, s.E[other].M.Pos.Z);
            s.SubmitDropGear(other, item); s.Step();                 // 只剩身上这一件：不扔
            Assert.Equal(1, s.Bag[q2][item]);
            Assert.InRange(r.Equip.GearRarity(item), 0, 3);
        }

        [Fact]
        public void ThePackHasAFixedSizeAndAFullPackPicksNothingUp() // EQP-65：“每个人背包固定大小，拿不下了就捡不起来”
        {
            Log log; int p;
            var r = Rules();
            r.Equip.PackSlots = 2;
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Vec2 at = s.E[p].M.Pos;
            Func<int, int, Pickup> gear = (item, dx) => new Pickup { Pos = new Vec2(at.X + dx, at.Z), Dim = Pickup.Gear, Item = (ushort)item, Count = 1, DieTick = int.MaxValue };
            Func<int, int, int, Pickup> mat = (m, n, dx) => new Pickup { Pos = new Vec2(at.X + dx, at.Z), Dim = (byte)(Pickup.MaterialBase + m), Count = (byte)n, DieTick = int.MaxValue };
            // 一件装备一格，一种素材一格
            s.Pickups[s.PickupCount++] = gear(0, 0); s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 3, 0);
            Wait(s, p, 0.1);
            Assert.Equal(0, s.PickupCount); Assert.Equal(2, s.PackUsed(q)); Assert.Equal(1, s.Pack[q][0]); Assert.Equal(3, s.MaterialsOf[q][MatchRuleSet.MatHide]);
            // 满了：另一件装备、另一种素材都捡不起来，留在地上，并告诉他；已经有的那一种素材照样叠上去（不占新的格子）
            s.Pickups[s.PickupCount++] = gear(1, 0); s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatCore, 1, 0); s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 2, 0);
            Wait(s, p, 0.5);
            Assert.Equal(2, s.PickupCount); Assert.Equal(2, s.PackUsed(q)); Assert.Equal(0, s.Pack[q][1]); Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatCore]);
            Assert.Equal(5, s.MaterialsOf[q][MatchRuleSet.MatHide]);
            Assert.Equal(1, log.Count(MatchEventType.LootRefused));        // 每秒最多说一次
            MatchEvent refused = default(MatchEvent);
            foreach (var e in log.All) if (e.Type == MatchEventType.LootRefused) refused = e;
            Assert.Equal(p, refused.A); Assert.Equal((int)LootRefusal.PackFull, (int)refused.C);
            // 把那一种素材整堆扔掉：腾出一格，地上多一堆 5 份的；扔的人站着不动不会又捡回去，也不会把别的捡起来之前先被它占住
            s.SubmitDropMaterial(p, MatchRuleSet.MatHide); s.Step();
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatHide]);
            int pile = -1;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial && s.Pickups[k].Material == MatchRuleSet.MatHide) pile = k;
            Assert.True(pile >= 0); Assert.Equal(5, s.Pickups[pile].Count);
            Wait(s, p, 0.2);
            Assert.Equal(2, s.PackUsed(q));                                 // 空出来的那一格被脚下等着的另一样东西占了
            Assert.Equal(1, s.Pack[q][1] + s.MaterialsOf[q][MatchRuleSet.MatCore]);
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatHide]);
        }

        [Fact]
        public void AStackHoldsNinetyNineAndElementsAndPickedUpGearTakeSlotsToo() // EQP-67：“每种素材最大堆叠数量99，超过了就另占一格，肉鸽元素和放在包里的装备也占用格子”
        {
            Log log; int p;
            var r = Rules();
            r.Equip.PackSlots = 3;
            var s = Start(r, out log, out p);
            int q = s.SlotOf[p];
            Vec2 at = s.E[p].M.Pos;
            Func<int, int, Pickup> mat = (m, n) => new Pickup { Pos = at, Dim = (byte)(Pickup.MaterialBase + m), Count = (byte)n, DieTick = int.MaxValue };
            Assert.Equal(99, r.Equip.MaterialStack);
            // 90 份皮：一格。再来 20 份：叠满 99，剩下 11 份另占一格
            s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 90);
            Wait(s, p, 0.1);
            Assert.Equal(1, s.PackUsed(q)); Assert.Equal(9 + 2 * 99, s.MaterialRoom(q, MatchRuleSet.MatHide));
            s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 20);
            Wait(s, p, 0.1);
            Assert.Equal(110, s.MaterialsOf[q][MatchRuleSet.MatHide]); Assert.Equal(2, s.PackUsed(q));
            // 一个肉鸽元素：也占一格（第三格）
            s.Pickups[s.PickupCount++] = new Pickup { Pos = at, Dim = (byte)Rog.Speed, Count = 1, DieTick = int.MaxValue };
            Wait(s, p, 0.1);
            Assert.True(s.Carry[q][Rog.Speed]); Assert.Equal(3, s.PackUsed(q)); Assert.Equal(0, s.PickupCount);
            // 满了：别的元素、装备捡不起来；皮只放得下没叠满的那一格里剩的 88 份，多出来的留在地上
            s.Pickups[s.PickupCount++] = new Pickup { Pos = at, Dim = (byte)Rog.Range, Count = 1, DieTick = int.MaxValue };
            s.Pickups[s.PickupCount++] = new Pickup { Pos = at, Dim = Pickup.Gear, Item = 0, Count = 1, DieTick = int.MaxValue };
            s.Pickups[s.PickupCount++] = mat(MatchRuleSet.MatHide, 100);
            Wait(s, p, 0.1);
            Assert.False(s.Carry[q][Rog.Range]); Assert.Equal(0, s.Pack[q][0]);
            Assert.Equal(198, s.MaterialsOf[q][MatchRuleSet.MatHide]); Assert.Equal(3, s.PackUsed(q)); Assert.Equal(3, s.PickupCount);
            int left = 0;
            for (int k = 0; k < s.PickupCount; k++) if (s.Pickups[k].IsMaterial) left += s.Pickups[k].Count;
            Assert.Equal(12, left);
            Assert.True(log.Count(MatchEventType.LootRefused) >= 1);
            // 把元素用掉：空出一格，脚下等着的东西里有一样进来
            s.SubmitUseElement(p, Rog.Speed, false); s.Step();
            Wait(s, p, 0.1);
            Assert.Equal(3, s.PackUsed(q)); Assert.Equal(2, s.PickupCount);
        }

        [Fact]
        public void ABotTeammateWearsFourPiecesOfOneSetOfItsSecondaryAndATraitNecklaceForItsMainWeapon() // EQP-67、EQP-68：“与主武器相符是指特性项链，其他防具只有与副武器相符”
        {
            var r = Rules();
            foreach (int unit in MatchRuleSet.PlayerUnits)
                for (int sec = 0; sec <= (int)SecondaryKind.Station; sec++)
                    for (int side = 0; side < 2; side++)
                        for (int first = 0; first < 5; first++)
                        {
                            var lo = r.Equip.BotOutfit(unit, sec, side, first, first + sec);
                            Assert.Null(r.Equip.Check(lo, r.Growth));
                            int a, b; r.Equip.SetPieces(lo, sec, out a, out b);
                            Assert.Equal(side == 0 ? 4 : 0, a); Assert.Equal(side == 1 ? 4 : 0, b);
                            Assert.Equal(sec, lo.Secondary); Assert.Equal(unit, lo.Items[(int)Slot.Weapon].Unit); // 手上的主武器也是清单里的一件实物
                            var neck = lo.Items[(int)Slot.Necklace];
                            Assert.NotNull(neck); Assert.False(neck.SetNecklace);
                            MainWeapon host0, donor; CrossRules.Decode(neck.CrossTrait, out host0, out donor);
                            Assert.Equal(CrossRules.OfUnit(unit), host0);                      // 这条特性项链指定的正是他手上的主武器
                            foreach (string item in lo.ItemTexts()) Assert.True(r.Equip.CatalogueIndex(item) >= 0);
                        }
            // 服务器补进来的代打队友：带一种副武器，身上是它的 4 件套
            var rules = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var host = new StarStaker.Sim.Net.ArenaHost(rules, 2);
            var pipe = new GearPipe();
            int id = host.Connect(pipe);
            var buf = new byte[1024];
            host.SetSavedLoadout(id, host.Rules.Equip.WeaponItem(Rifle));
            host.Receive(id, buf, pipe.Core.WriteHello(buf, rules.Pve.Defenders, StarStaker.Sim.Net.Proto.TierNone, "p"), 0);
            for (int k = 1; k <= 30; k++) host.Tick(k * 1000.0 / rules.TickHz);
            int me = host.GetSession(id).Entity, bots = 0;
            for (int q = 0; q < host.Sim.SlotEntity.Length; q++)
            {
                int e = host.Sim.SlotEntity[q];
                if (e == me || !host.Sim.E[e].Deployed) continue;
                bots++;
                Assert.NotNull(host.Sim.Worn[q]); Assert.InRange(host.Sim.SecKind[q], 0, (int)SecondaryKind.Station);
                int a, b; rules.Equip.SetPieces(host.Sim.Worn[q], host.Sim.SecKind[q], out a, out b);
                Assert.Equal(4, a + b); Assert.True(a == 0 || b == 0);
                Assert.True(host.Sim.CrossTrait[q] >= 0, "the bot's trait necklace does not match its main weapon"); // 特性生效：项链与主武器相符
            }
            Assert.Equal(2, bots);
            Assert.Equal("weapon:rifle:1-0-0;sec:none", host.Sim.Worn[host.Sim.SlotOf[me]].ToString());   // 真人进场时穿的是服务器存着的那一身（这里只有一把步枪）
        }

        [Fact]
        public void WhatIsLeftOnTheGroundGoesToTheLandlordWhenTheDefendersWinAndVanishesWhenTheyLose() // EQP-65
        {
            foreach (bool win in new[] { true, false })
            {
                Log log; int p;
                var r = Rules();
                r.Pve.MatchSec = 30f;
                var s = Start(r, out log, out p);
                Vec2 far = new Vec2(s.E[p].M.Pos.X + 30f, s.E[p].M.Pos.Z);
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = Pickup.Gear, Item = 4, Count = 1, DieTick = int.MaxValue };
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = (byte)(Pickup.MaterialBase + MatchRuleSet.MatCore), Count = 6, DieTick = int.MaxValue };
                s.Pickups[s.PickupCount++] = new Pickup { Pos = far, Dim = (byte)Rog.Speed, Count = 1, DieTick = int.MaxValue }; // 元素不在此列
                if (!win)
                {
                    var env = r.Weapons[MatchRuleSet.WeaponEnvironment];
                    for (int k = 0; k < s.Terrain.FortBuildings; k++) s.Damage(-1, -1, 0, s.FortBuildingEntity(k), env, 1e9f, 0, 0, -1);
                }
                for (int t = 0; t < 60 * r.TickHz && !s.Ended; t++) { s.E[p].Shield = 300f; s.Step(); }
                Assert.True(s.Ended); Assert.Equal(win ? PvePhase.TimeUp : PvePhase.Lost, s.Phase); // 守到时间到也是守方胜（PVE-58）
                Assert.Equal(1, s.PickupCount); Assert.Equal((byte)Rog.Speed, s.Pickups[0].Dim);
                Assert.Equal(win ? 1 : 0, s.LandlordGear[4]); Assert.Equal(win ? 6 : 0, s.LandlordMaterials[MatchRuleSet.MatCore]);
                Assert.Equal(win ? 0 : 7, s.LootVanished);
                MatchEvent settled = default(MatchEvent);
                Assert.Equal(1, log.Count(MatchEventType.LootSettled));
                foreach (var e in log.All) if (e.Type == MatchEventType.LootSettled) settled = e;
                Assert.Equal(win ? 1 : 0, settled.A); Assert.Equal(1, settled.B); Assert.Equal(6, (int)settled.C);
            }
        }

        [Fact]
        public void RobotsRegenerateTwoPercentASecondAndAPodsEnhancementRaisesSpeedShieldAndRegen()
        {
            // GDD-06-R005.1：机器人基础护盾恢复每秒 2%，可以靠恢复属性强化。GDD-06-R003、R004：强化是六项属性合计最多 20 点、单项上限 10。
            // 运兵舱按投放次序循环取强化：三舱一轮，第一舱 移速 4、护盾上限 6、护盾恢复 10，后两舱没有强化（兵种是两舱一轮，这样两种配置里都有同一种机器人）
            Func<string, MatchRuleSet> rules = enhance =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pods.PodEnhance=" + enhance, "Pods.ProduceEverySec=0.05", "Pods.TotalUnits=30" } });
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f;
                return r;
            };
            var rs = rules("speed4+shield6+regen10;;");
            var s = new Simulation(rs);
            int p = s.JoinPlayer(0, Rifle);
            for (int k = 0; k < 20 * rs.TickHz; k++) { s.E[p].Shield = 300f; s.Step(); }
            var strong = new List<int>(); var plain = new List<int>();
            for (int i = 0; i < s.Count; i++)
                if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Deployed) (s.AttrOf(i, Attr.Regen) == 10 ? strong : plain).Add(i);
            Assert.True(strong.Count >= rs.Pods.PodSize, "the enhanced pod never landed"); Assert.True(plain.Count > rs.Pods.PodSize, "the third pod never landed: strong " + strong.Count + ", plain " + plain.Count + ", cap " + rs.Pods.TotalUnits);
            int a = strong[0], b = -1;
            foreach (int i in plain) if (s.E[i].Unit == s.E[a].Unit) b = i;
            Assert.True(b >= 0, "no plain robot of the same kind to compare with");
            Assert.Equal(4, s.AttrOf(a, Attr.Speed)); Assert.Equal(6, s.AttrOf(a, Attr.Shield)); Assert.Equal(0, s.AttrOf(b, Attr.Shield));
            // 护盾上限每级 +10%（与装备同一条换算）
            Assert.Equal(s.MaxShieldOf(b) * 1.6f, s.MaxShieldOf(a), 2);
            // 恢复：没强化的每秒 2% 最大护盾；恢复 10 级每秒 12%
            float maxA = s.MaxShieldOf(a), maxB = s.MaxShieldOf(b);
            s.E[a].Shield = maxA * 0.2f; s.E[b].Shield = maxB * 0.2f;
            for (int k = 0; k < rs.TickHz; k++) s.Step();
            Assert.Equal(maxB * 0.22f, s.E[b].Shield, 1);
            Assert.Equal(maxA * 0.32f, s.E[a].Shield, 1);
            // 移速每级 +5%：同样的移动指令，强化过的那台走得快两成（比的是走起来之后的速度；路上绕不绕别的机器人不算在内）
            Vec2 a0 = s.E[a].M.Pos, b0 = s.E[b].M.Pos;
            s.SubmitRobotOrder(0, a, RobotOrderKind.Move, new Vec2(a0.X, a0.Z - 60f), new Vec2(0, 0), -1);
            s.SubmitRobotOrder(0, b, RobotOrderKind.Move, new Vec2(b0.X, b0.Z - 60f), new Vec2(0, 0), -1);
            float va = 0f, vb = 0f;
            for (int k = 0; k < rs.TickHz; k++) { s.Step(); va = Math.Max(va, s.E[a].M.Vel.Len); vb = Math.Max(vb, s.E[b].M.Vel.Len); }
            Assert.Equal(rs.Units[s.E[b].Unit].Speed, vb, 2);
            Assert.Equal(rs.Units[s.E[a].Unit].Speed * 1.2f, va, 2);
            // 每台机器人随机一个肉鸽维度 3 级（GDD-06-R002.3；用户 2026-12-11：“是随机一个维度3级”）：三个维度都有机器人抽到
            var dims = new int[Rog.Dims];
            foreach (int i in strong) dims[s.RobotRogDim(i)]++;
            foreach (int i in plain) dims[s.RobotRogDim(i)]++;
            Assert.Equal(3, rs.RobotRogLevel);
            for (int d = 0; d < Rog.Dims; d++) Assert.True(dims[d] > 0, "no robot got level 3 in " + Rog.Names[d]);
            // 充能速度、充能次数是副武器的属性：可以写进强化，对机器人不起作用
            new Simulation(rules("chargespeed5+chargecount5+speed10"));
            // 不合规的强化：报错，不悄悄截断
            foreach (string bad in new[] { "speed10+shield10+regen1", "shield11", "speed2+speed3" })
                Assert.Throws<ArgumentException>(() => new Simulation(rules(bad)));
        }

        [Fact]
        public void ARobotWithTheFlightEnhancementJumpsAcrossWaterAndOneWithoutNeverJumps()
        {
            // PVE-132（用户 2026-12-11）：机器人的滞空强化“就是玩家的跳跃滞空，也就是失重效果，在群岛里可以利用失重跳到另一个岛，而不是必须飞行”
            Func<string, Simulation> world = enhance =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Archipelago, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pods.PodEnhance=" + enhance, "Pods.ProduceEverySec=0.05" } });
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f;
                var sim = new Simulation(r);
                int pl = sim.JoinPlayer(0, Rifle);
                for (int k = 0; k < 8 * r.TickHz; k++) { sim.E[pl].Shield = 300f; sim.Step(); }
                return sim;
            };
            var probe = world("flight8");
            var rules = probe.Rules;
            // 跳跃的物理和玩家同一套：0 级在空中 0.63 秒；6 级重力只剩四成，在空中 1.58 秒；8 级 3.16 秒
            Assert.Equal(0.632f, rules.JumpAirSec(0), 2); Assert.Equal(1.581f, rules.JumpAirSec(6), 2);
            float speed = rules.Units[MatchRuleSet.UnitRobotMelee].Speed;
            float reach6 = speed * rules.JumpAirSec(8), reach0 = speed * rules.JumpAirSec(0); // 8 级跳得到 15.8 米
            // 群岛开局涨潮，岛与岛隔着一两百米，谁也跳不过去；退潮途中（第 5 到第 10 分钟）水面变窄。
            // 找一个时刻和一处地方：沿 X 方向，一块陆地、接着一段水（中间有过不去的深水；整段比 0 级跳得过的宽、比 8 级跳得过的窄）、对岸又是陆地
            float ax = -1f, az = -1f, width = 0f; int atTick = -1;
            Func<Simulation, bool> find = sim =>
            {
                var t = sim.Terrain;
                Func<float, float, bool> land = (x, z) => t.WaterDepth(x, z) <= rules.ShallowWaterDepth && !t.Steep(x, z) && !t.CircleBlocked(0, x, z, 0.8f);
                for (float z = 10f; z < rules.ArenaSize - 10f; z += 1f)
                {
                    float shore = -1f; bool deep = false;
                    for (float x = 10f; x < rules.ArenaSize - 10f; x += 0.5f)
                    {
                        bool wet = t.WaterDepth(x, z) > rules.ShallowWaterDepth;
                        if (!wet)
                        {
                            float w = shore > 0f ? x - shore : 0f;
                            if (deep && w > reach0 + 1.5f && w < reach6 - 2.5f && land(shore - 0.5f, z) && land(shore - 2f, z) && land(x, z) && land(x + 2f, z)) { ax = shore - 0.5f; az = z; width = w + 0.5f; return true; }
                            shore = land(x, z) ? x + 0.5f : -1f; deep = false;
                        }
                        else if (t.WaterDepth(x, z) > rules.DeepWaterDepth) deep = true;
                    }
                }
                return false;
            };
            for (float minute = 5.5f; minute <= 9.5f && atTick < 0; minute += 0.5f)
            {
                probe.MatchTick = probe.Ticks(minute * 60f);
                probe.Step();
                if (find(probe)) atTick = probe.MatchTick;
            }
            Assert.True(atTick > 0, "no water gap of a suitable width at any point of the ebb tide");
            Func<string, Simulation> at = enhance => { var sim = world(enhance); sim.MatchTick = atTick - 1; sim.Step(); return sim; };
            var s = at("flight8");
            Func<Simulation, int> robotOf = sim => { for (int i = 0; i < sim.Count; i++) if (sim.E[i].Kind == EntityKind.Robot && sim.E[i].Alive && sim.E[i].Deployed && sim.E[i].Unit == MatchRuleSet.UnitRobotMelee) return i; return -1; };
            Func<Simulation, float> cross = sim =>
            {
                int rb = robotOf(sim);
                Assert.True(rb >= 0, "no robot on the field");
                sim.E[rb].M.Pos = new Vec2(ax - 1f, az); sim.E[rb].M.Y = sim.Terrain.FieldHeight(ax - 1f, az); sim.E[rb].M.Vel = new Vec2(0, 0);
                sim.SubmitRobotOrder(0, rb, RobotOrderKind.Move, new Vec2(ax + width + 2f, az), new Vec2(0, 0), -1);
                float top = 0f; var jl = new Log(); sim.Events = jl;
                for (int k = 0; k < 12 * sim.Rules.TickHz; k++) { sim.Step(); top = Math.Max(top, sim.E[rb].M.Y - sim.Terrain.WaterLevel); }
                lastJumps = jl.Count(MatchEventType.RobotJumped);
                Assert.True(sim.Terrain.WaterDepth(sim.E[rb].M.Pos.X, sim.E[rb].M.Pos.Z) <= sim.Rules.DeepWaterDepth, "the robot ended up in deep water at x " + sim.E[rb].M.Pos.X);
                lastTop = top;
                return sim.E[rb].M.Pos.X;
            };
            // 8 级滞空：跳过去了，落在对岸的陆地上；途中离开过水面
            float x6 = cross(s);
            Assert.True(x6 > ax + width, "the robot with flight 8 did not cross a " + width + " m gap (reach " + reach6 + "): x " + x6 + ", far shore at " + (ax + width));
            Assert.True(lastTop > 0.5f, "the robot never left the ground: highest " + lastTop + " m above the water; jumps " + lastJumps + "; gap " + width + " at x " + ax + " z " + az + "; ended x " + x6);
            Assert.Equal(1, lastJumps);
            // 没有滞空强化：不会跳（这处水湾绕陆路也走得到对岸，所以不比位置，只看它一直在地面上）
            cross(at("speed1"));
            Assert.Equal(0, lastJumps); Assert.True(lastTop < 1f, "a robot without the flight enhancement left the ground: " + lastTop);
            // 滞空 1 级：这段水比它跳得到的宽，不跳，不会跳进水里（cross 里已经检查它没有落在深水里）
            float reach1 = speed * rules.JumpAirSec(1);
            Assert.True(width > reach1 + 1f);
            cross(at("flight1"));
            Assert.Equal(0, lastJumps);
        }
        static float lastTop; static int lastJumps;

        // EQP-70（用户 2026-12-11 15:31）：“榴弹炮爆炸也应该能炸敌方的墙，按固定伤害来算”；SQD-08：三角雷按比例的伤害对建筑是 3%
        [Fact]
        public void AnExplosionDamagesHostileFortressWallsByItsFixedDamageAndATriMineByThreePercent()
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.EliteEverySec = 5e4f;
            var s = new Simulation(r);
            s.JoinPlayer(0, Rifle);
            for (int k = 0; k < 5; k++) s.Step();
            var t = s.Terrain;
            Assert.True(t.HasFort);
            int near = s.Terrain.FortBuildingAt(false, false), far = s.Terrain.FortBuildingAt(true, true);   // 西南角下层；东北角下层
            int ne = s.FortBuildingEntity(near), fe = s.FortBuildingEntity(far);
            float full = s.MaxShieldOf(ne);
            for (int k = 0; k < s.Terrain.FortBuildings; k++) s.E[s.FortBuildingEntity(k)].Shield = s.MaxShieldOf(s.FortBuildingEntity(k));
            Vec2 at = t.FortBuildingCorner(near, 0.5f); float y = t.FortBase + 0.5f;
            var grenade = r.Weapons[MatchRuleSet.WeaponGrenade]; var mine = r.Weapons[MatchRuleSet.WeaponTriMine];
            int enemy = r.WildFaction, own = r.Pve.Defenders;
            // 自己人的爆炸：墙没事
            s.BlastAt(0, -1, own, 0, grenade, grenade.Damage, 3f, 0, 0, at, y);
            Assert.Equal(full, s.E[ne].Shield);
            // 敌方的榴弹：炸到的那一角吃固定伤害，一次；对角的墙没事
            s.BlastAt(0, -1, enemy, 0, grenade, grenade.Damage, 3f, 0, 0, at, y);
            Assert.Equal(full - grenade.Damage, s.E[ne].Shield, 1);
            Assert.Equal(s.MaxShieldOf(fe), s.E[fe].Shield);
            // 炸在墙够不着的地方：没事
            s.BlastAt(0, -1, enemy, 0, grenade, grenade.Damage, 3f, 0, 0, t.FortBuildingCorner(near, 6f), y);
            Assert.Equal(full - grenade.Damage, s.E[ne].Shield, 1);
            // 敌方的三角雷：按比例的伤害对建筑是 3%
            s.E[ne].Shield = full;
            s.BlastAt(0, -1, enemy, 0, mine, 0f, mine.BlastRadius, 0, 0, at, y);
            Assert.Equal(full * 0.97f, s.E[ne].Shield, 1);
        }


        // PVE-137（用户 2026-12-11）：“机器人涨潮不过海，如果玩家指挥机器人去跳海，就应该让机器人原地起跳落下，提醒用户这个距离跳不过去”；
        // 15:29 改：“机器人跳不过去不需要提醒，原地降落本身就很滑稽，提醒反而破坏了这种感觉”
        [Fact]
        public void ARobotOrderedByAPlayerAcrossASeaItCannotJumpHopsOnTheSpotOnce()
        {
            Func<string, Simulation> world = enhance =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Archipelago, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                    Tuning = new[] { "Pods.PodEnhance=" + enhance, "Pods.ProduceEverySec=0.05" } });
                r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f; r.Pve.MatchSec = 1e5f; r.Pve.EliteEverySec = 5e4f;
                var sim = new Simulation(r);
                int pl = sim.JoinPlayer(0, Rifle);
                for (int k = 0; k < 8 * r.TickHz; k++) { sim.E[pl].Shield = 300f; sim.Step(); }
                return sim;
            };
            var s = world("flight9");
            var t = s.Terrain; var rules = s.Rules;
            int rb = -1;
            for (int i = 0; i < s.Count; i++) if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Deployed && s.E[i].Unit == MatchRuleSet.UnitRobotMelee) { rb = i; break; }
            Assert.True(rb >= 0, "no robot on the field");
            float speed = rules.Units[MatchRuleSet.UnitRobotMelee].Speed, reach = speed * rules.JumpAirSec(9);
            // 涨潮：从机器人所在的岛往四个方向找岸，要岸外是比一跳宽得多的海（一路没有落脚的地方）
            Vec2 home = s.E[rb].M.Pos, shoreAt = home, far = home; bool found = false;
            foreach (var dir in new[] { new Vec2(1, 0), new Vec2(-1, 0), new Vec2(0, 1), new Vec2(0, -1) })
            {
                for (float d = 0f; d < 200f && !found; d += 0.5f)
                {
                    Vec2 q = home + dir * d;
                    if (t.WaterDepth(q.X, q.Z) <= 0f) continue;
                    bool open = true;
                    for (float w = 3f; w <= reach + 15f && open; w += 0.5f)
                    {
                        Vec2 o = q + dir * w;
                        if (o.X < 5f || o.Z < 5f || o.X > rules.ArenaSize - 5f || o.Z > rules.ArenaSize - 5f || t.WaterDepth(o.X, o.Z) <= rules.ShallowWaterDepth) open = false;
                    }
                    if (!open) break;
                    found = true; shoreAt = home + dir * (d - 1f); far = q + dir * (reach + 12f);
                }
                if (found) break;
            }
            Assert.True(found, "no shore facing open sea around the robot at " + home.X + ", " + home.Z);
            s.E[rb].M.Pos = shoreAt; s.E[rb].M.Y = t.FieldHeight(shoreAt.X, shoreAt.Z); s.E[rb].M.Vel = new Vec2(0, 0);
            var log = new Log(); s.Events = log;
            s.SubmitPlayerRobotOrder(0, rb, RobotOrderKind.Move, far, -1);
            float top = 0f, startY = 0f; Vec2 hopAt = new Vec2(0, 0); bool hopped = false;
            for (int k = 0; k < 40 * rules.TickHz; k++)
            {
                s.Step();
                if (!hopped && log.Count(MatchEventType.RobotJumpTooFar) > 0) { hopped = true; hopAt = s.E[rb].M.Pos; startY = s.E[rb].M.Y; }
                if (hopped) top = Math.Max(top, s.E[rb].M.Y - startY);
            }
            // 原地跳了一下：只一次，离了地，落回原处（没有跳进海里），没有真的起跳过海
            Assert.Equal(1, log.Count(MatchEventType.RobotJumpTooFar));
            Assert.Equal(0, log.Count(MatchEventType.RobotJumped));
            Assert.True(top > 0.5f, "the robot never left the ground: " + top);
            Assert.True((s.E[rb].M.Pos - hopAt).Len < 1.5f, "the robot did not come down where it took off: " + (s.E[rb].M.Pos - hopAt).Len + " m away");
            Assert.True(t.WaterDepth(s.E[rb].M.Pos.X, s.E[rb].M.Pos.Z) <= rules.DeepWaterDepth);
            MatchEvent ev = default(MatchEvent); foreach (var x in log.All) if (x.Type == MatchEventType.RobotJumpTooFar) { ev = x; break; }
            Assert.Equal(rb, ev.A); Assert.Equal(9, ev.B);
            // 再下一次指令，再跳一次
            s.SubmitPlayerRobotOrder(0, rb, RobotOrderKind.Move, far, -1);
            for (int k = 0; k < 20 * rules.TickHz; k++) s.Step();
            Assert.Equal(2, log.Count(MatchEventType.RobotJumpTooFar));
            // 指挥 AI 下的同一条指令：不跳（留在岸边）
            var ai = world("flight9");
            ai.E[rb].M.Pos = shoreAt; ai.E[rb].M.Y = ai.Terrain.FieldHeight(shoreAt.X, shoreAt.Z);
            var aiLog = new Log(); ai.Events = aiLog;
            ai.SubmitRobotOrder(0, rb, RobotOrderKind.Move, far, far, -1);
            for (int k = 0; k < 40 * rules.TickHz; k++) ai.Step();
            Assert.Equal(0, aiLog.Count(MatchEventType.RobotJumpTooFar));
        }


        [Fact]
        public void NobodyStartsWithEquipmentAttributesOrASecondaryUntilTheyWearSomething() // EQP-60
        {
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f });
            var s = new Simulation(r);
            int p = s.JoinPlayer(0, Rifle); int q = s.SlotOf[p];
            Assert.Equal(-1, s.SecKind[q]); Assert.Null(s.Worn[q]);
            for (int a = 0; a < Attr.Count; a++) Assert.Equal(0, s.Attrs[q][a]);
            // 规则集里已经没有“开局属性、副武器、套装件数”的数值覆盖：写了就报错，不会悄悄不起作用
            foreach (string gone in new[] { "Equip.StartShield=3", "Growth.DefaultSecondary=1", "Growth.SetA=2" })
                Assert.ThrowsAny<Exception>(() => MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 1, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, Tuning = new[] { gone } }));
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
            s.MaterialsOf[q][MatchRuleSet.MatCore] = 7;
            while (s.Tick % r.Pve.StateEverySnapshots != 0) Press(s, p, 0);
            foreach (int viewer in new[] { p, -1 })
            {
                var buf = new byte[Proto.MaxMessage];
                var w = new W(buf);
                Proto.WriteSnapshot(ref w, s, viewer, viewer >= 0 ? 0 : -1, null);
                var rd = new R(buf, 0, w.N);
                Assert.Equal(Proto.SSnapshot, rd.U8());
                var h = Proto.ReadSnapshotHeader(ref rd, false, false, r.HasFortress);   // v83：有堡垒的局快照头里多了门的位掩码（ARC-R305）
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
                Assert.Equal(viewer >= 0 ? 7 : 0, g.Materials[MatchRuleSet.MatCore]); // 自己背包里的；观战的没有背包（协议 40，EQP-65）
            }
        }

        [Fact]
        public void TwoRunsOfTheSameMatchWithGrowthAreIdentical()
        {
            Func<ulong> run = () =>
            {
                var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 2, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f, Tuning = new[] { "Growth.ElementDropChance=0.5" } });
                var s = new Simulation(r);
                int p = s.JoinPlayer(0, Rifle);
                s.Equip(p, (int)SecondaryKind.Mine, 0, 0);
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
