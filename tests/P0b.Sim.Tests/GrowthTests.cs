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
        static int Join(Simulation s, int faction, int unit) { int e = Outdoors.Out(s, s.JoinPlayer(faction, unit)); if (e >= 0) Dress(s, e); return e; }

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
            s.E[e].M.Room = (byte)Terrain.MainRoom;   // 摆在外面（刚入场、刚复活的守方玩家在指挥室的室内，ARC-R350）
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
                Assert.Equal(name == "pve-zone" || name == "pvp-zone" /* 产区 PvP：肉鸽是机器人掉的（TPL-R78，后面一步做） */ || name == "pvp-dualship" /* 双船的新写法：照产区 PvP（TPL-R124） */ || name == "pvp-squad" /* 小队的新写法（TPL-R131） */ || name == "pve-infiltration-test" /* 渗透测试也是一局主动 PvE（ARC-R203） */ || name.StartsWith("inner-") || name == "station" /* 空间站：八角笼里用个人装备（ARE-03、STN-R25） */ || name == "zone-visit" || name == LandingScene.RuinRules || name == LandingScene.FullRules /* 游历产区（含两个落点测试场景）：有背包和装备界面、不掉素材（TPL-R171 背包键常驻；r548） */, MatchRuleSet.Create(name).Growth.Enabled); // 内部世界带得进副武器和套装效果（ARC-R104） // 战术小队（15 个升级道具，SQD-02）、双船（击杀机器人得道具，DSH-04）也有局内成长
            var oct = new Simulation(MatchRuleSet.SphereArena());   // 没有成长线的玩法（壳中斗）：这些都不存在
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
            // 地上三样：一个元素，一份稀有素材（精英必掉；素材也是掉在地上的实物，捡到才算，PVE-128），一堆钱（ARC-R345）
            Assert.Equal(3, s.PickupCount); Assert.Equal(1, log.Count(MatchEventType.ElementDropped));
            int dim = -1, cores = 0, coins = 0;
            for (int k = 0; k < s.PickupCount; k++)
            {
                if (s.Pickups[k].IsMaterial) { Assert.Equal(MatchRuleSet.MatCore, s.Pickups[k].Material); cores += s.Pickups[k].Count; }
                else if (s.Pickups[k].Dim == Pickup.Coins) coins += s.Pickups[k].Item;
                else dim = s.Pickups[k].Dim;
            }
            Assert.Equal(1, cores); Assert.InRange(dim, 0, Rog.Dims - 1); Assert.Equal(s.Rules.Growth.EliteCoins, coins); Assert.True(coins > 0);
            Assert.Equal(0, s.MaterialsOf[q][MatchRuleSet.MatCore]); Assert.Equal(0, s.CoinsOf[q]);
            int packBefore = s.PackUsed(q);
            Wait(s, p, 0.1);                                                  // 就在脚边：捡起来，归捡的人（EQP-65）
            Assert.Equal(1, s.MaterialsOf[q][MatchRuleSet.MatCore]);
            Assert.Equal(coins, s.CoinsOf[q]); Assert.Equal(packBefore + 2, s.PackUsed(q));   // 钱经过就捡，不占背包：多占的两格是元素和素材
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
            int a = Outdoors.Out(s, s.JoinPlayer(0, Rifle)), b = Outdoors.Out(s, s.JoinPlayer(0, Rifle));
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

    }
}
