// 对局模版的表（TPL-R01；设计文档 V0.27.6 第二、三节）：每个规则集的名字是一张填好的模版。加一种对局是在这里加一张表，不再另写一个函数。
// 规则集的名字、带前缀的名字（星球上的产区、玩家关卡、试开载具）都在这里认。
using System;

namespace StarStaker.Sim
{
    public sealed partial class MatchRuleSet
    {
        static TemplateSide Team(int seats, float x, float z, bool pods = false, bool ship = false) { return new TemplateSide { Who = SideWho.Players, Role = SideRole.Symmetric, Seats = seats, Pods = pods, Ship = ship, Spawn = new Vec2(x, z) }; }

        /// <summary>产区上的一局的底子：768 米的地貌产区，随时进出，一方 4 个席位。</summary>
        static MatchTemplate OnZone(string name, ContestKind contest, SideWho who, SideRole role)
        {
            return new MatchTemplate
            {
                Name = name, Ground = GroundKind.Zone, Size = 768f, Contest = contest, OpenJoin = true, Zone = ZoneSource.BuiltIn,
                Sides = new[] { new TemplateSide { Who = who, Role = role, Seats = 4, OwnsFort = role == SideRole.Defend } },
            };
        }
        /// <summary>主动 PvE：玩家守堡垒，土著来攻（土著那一方不占阵营表，是野怪）。</summary>
        static MatchTemplate PveOnZone(string name) { var t = OnZone(name, ContestKind.Pve, SideWho.Players, SideRole.Defend); t.Growth = GrowthKind.On; return t; }
        /// <summary>
        /// 产区 PvP（TPL-R10 至 R12、R78；第九十一节）：地主一方守、拥有堡垒（读地主存的那一座和损伤，和守自己的产区一样走调参）；别的玩家一方乘运输船落在进攻方落点（WLD-52、57）。
        /// 没有土著；仓库、当场建造、渗透都关（TPL-R34、R12）；20 分钟进决战（TPL-R11）；双方各 100 台机器人、10 个运兵舱（第九十六节）。
        /// </summary>
        /// <summary>产区 PvP 的机器人（临时的、造出来的、强化的同一个身板）血量是基础数值的几倍（占位；TPL-R106“血量应该都增加，让机器人死的慢一点”，原来是 0.5）。</summary>
        public const float PvpRobotShield = 1.5f;
        static MatchTemplate PvpOnZone(string name)
        {
            var t = OnZone(name, ContestKind.Pvp, SideWho.Players, SideRole.Defend);
            t.Sides[0].Pods = true;   // 双方都带临时机器人和运兵舱（GDD-06-R001.3：每方 100 台）
            t.Sides = new[] { t.Sides[0], new TemplateSide { Who = SideWho.Players, Role = SideRole.Attack, Seats = 4, Ship = true, Pods = true } };
            t.Growth = GrowthKind.On; t.ArriveByShip = true;
            t.Detail = r =>
            {
                var p = r.Pve;
                p.MatchSec = 1200f; p.Timed = false;   // 20 分钟进决战（TPL-R11）；之后不限时，打到分出胜负
                r.SafeInvulnSec = 30f;                 // 入场、复活后 30 秒无敌，和八角笼安全区一套逻辑（TPL-R80）
                p.RematchAfterSec = 0f;                // 打完不自动再开（WLD-105：要不要继续由地主选，入口那一步做）
                p.MaxMonsters = 0; p.Animals.MaxAlive = 0;   // 没有土著、没有能源动物：不留它们的位置
                // 机器人（GDD-06-R001.3、R024、R027、R028；和 PvE 的机器人是两类，TPL-R34）：每方 100 台、10 个运兵舱分批投，直接投放、没有车间持续生产；
                // 开局 2 次、每 60 秒充 1 次、最多攒 5 次（规则库的默认数）。投在哪见 Pve.Pvp.cs 的 PvpPodRefuse
                var pods = new PodRules(); pods.PodUnitDefs = r.Pods.PodUnitDefs; r.Pods = pods;
                // 运兵舱里投下来的是临时机器人：没有强化，所以也没有随机 3 级的肉鸽维度（TPL-R89、R93；只有带强化的机器人有，Simulation.EnhanceRobot）
                // 临时机器人不必威胁单个玩家（TPL-R89）：按“精英怪物标准”定的血和伤害在这里打折（占位，第一百零五节；以后回来调平衡）。
                // 强化机器人做出来以后在这个底子上靠 15 点词条和 3 级肉鸽变强。这一局没有土著，爪和弹只有机器人在用
                foreach (int robot in new[] { UnitRobotMelee, UnitRobotRanged }) r.Units[robot].MaxShield *= PvpRobotShield;   // 机器人都拿玩家的主武器（TPL-R105），伤害跟着武器；血量加厚，死得慢一点（TPL-R106）
                RobotForge.AddWeaponUnits(r);          // 强化机器人拿玩家的主武器（TPL-R101）：每种主武器一个单位，身板是上面打过折的那个底子；临时的、造出来的、强化的都拿主武器（TPL-R105），上面爪和弹的折扣在这一局里没人用了
                r.Units[UnitShip].MaxShield = 8000f;   // 船的血量：先用双船的数（占位，第四步按自动对局的数据调）
            };
            return t;
        }
        /// <summary>游历：没有对抗，都是访客，坐运输船来，建筑的入口是安保测试。</summary>
        static MatchTemplate VisitOnZone(string name) { var t = OnZone(name, ContestKind.None, SideWho.Visitors, SideRole.Visit); t.Infiltration = InfiltrationMode.SecurityTest; t.ArriveByShip = true; t.ShowsZoneKeeps = true; return t; }
        /// <summary>八角笼那一套回合的弯曲场地（壳中斗、迷你星球、圆筒）。</summary>
        static MatchTemplate Curved(string name, GroundKind ground, float size, float safeRadius) { return new MatchTemplate { Name = name, Ground = ground, Size = size, SafeRadius = safeRadius, Contest = ContestKind.Pvp, Win = WinKind.CageRounds, OpenJoin = true }; }
        /// <summary>内部世界的一张关卡：一队 4 人，没有输赢。</summary>
        static MatchTemplate OnLevel(string name, string level)
        {
            return new MatchTemplate
            {
                Name = name, Ground = GroundKind.Level, Level = level, Contest = ContestKind.None, Win = WinKind.None, OpenJoin = true, Growth = GrowthKind.NoDrops,
                Sides = new[] { Team(4, 6, 32) },
                Detail = r =>
                {
                    r.Equip.StandardValues = true;
                    r.Growth.Station.RespawnPoint = true;
                },
            };
        }
        static MatchTemplate OnVehicleYard(string name, string extra) { return new MatchTemplate { Name = name, Ground = GroundKind.Yard, Size = 96f, Vehicles = true, Vehicle = extra, OpenJoin = true, Sides = new[] { new TemplateSide { Who = SideWho.Players, Role = SideRole.Symmetric, Seats = 4 } } }; }
        /// <summary>性能测试场景：200 米的墙段平地上两队各带运兵舱（不是产区，没有堡垒）。</summary>
        static MatchTemplate ZoneSkirmish(string name) { return new MatchTemplate { Name = name, Ground = GroundKind.Walls, Size = 200f, Contest = ContestKind.Pvp, Sides = new[] { Team(4, 30, 100, true), Team(4, 170, 100, true) } }; }
        static void ZoneSkirmishDetail(MatchRuleSet r) { r.Monsters = 30; r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged }; }
        static void WorstCaseDetail(MatchRuleSet r)
        {
            ZoneSkirmishDetail(r);
            r.Pods.StartCharges = 10;
            r.Pods.MaxCharges = 10;
            r.Pods.DropDelaySec = 0.5f;
            r.PlayersRespawn = true;
            r.StressReviveSec = 3f;
        }

        /// <summary>名字 → 模版。不认识的名字直接报错。</summary>
        public static MatchTemplate TemplateOf(string name)
        {
            MatchTemplate t;
            switch (name)
            {
                // ---- 八角笼那一套回合：空间站里的笼子（基线）、壳中斗、迷你星球、圆筒
                case StationLayout.Name: return new MatchTemplate { Name = name, Ground = GroundKind.Cage, InStation = true, Contest = ContestKind.Pvp, Win = WinKind.CageRounds, OpenJoin = true, Growth = GrowthKind.NoDrops };
                case "shell-arena": return Curved(name, GroundKind.ShellInside, 128f, 7f);   // 球面摊开后的正方形边长（只是坐标范围，不是米）
                case "mini-planet": return Curved(name, GroundKind.MiniPlanet, 128f, 6f);
                case "cylinder-arena": return Curved(name, GroundKind.Cylinder, 60f, 0f);
                // ---- 对称地貌上的 PvP：战术小队、双船
                case "squad-4v4":
                    t = new MatchTemplate { Name = name, Ground = GroundKind.Mirrored, Size = 80f, Contest = ContestKind.Pvp, Win = WinKind.Squad, OpenJoin = true, Growth = GrowthKind.On, Sides = new[] { Team(4, 14, 40), Team(4, 66, 40) } };
                    t.Detail = r =>
                    {
                        // 场地（SQD-09、SQD-13，用户 2026-12-11：“小队专用地图待定……暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”）：
                        // 每局按种子挑一种地貌（Squad.Landforms），生成半张、另一半对称；旗、船、出生点都由场地定（Terrain.LoadZone）
                        r.Squad.Landforms = "flat,plain,desert,canyon,ruins";   // 群岛不进小队模式（SQD-14，用户 2026-12-11 21:46）；双船仍是六种
                    };
                    return t;
                case "dualship-4v4":
                    t = new MatchTemplate { Name = name, Ground = GroundKind.Mirrored, Size = 200f, Contest = ContestKind.Pvp, Win = WinKind.Squad, WinConditions = "ship,showdown", OpenJoin = true, Growth = GrowthKind.On, Sides = new[] { Team(4, 30, 100, true, true), Team(4, 170, 100, true, true) } };
                    t.Detail = r =>
                    {
                        r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
                        r.Squad.UpgradeItems = 0;
                        r.Squad.ItemsPerRobotKill = 1;
                        // 占位（DSH-08，用户 2026-12-11 17:56：“双船全都拖到决战是不合理的，碾压局是可以提前摧毁对方运输船的，但也应该允许用特殊战术偷家的方式来赢得比赛，
                        // 比如烟雾弹套装B四件套+攻速6榴弹炮”）：船的耐久比小队低。8000：烟雾 B 四件套加 6 级攻速的榴弹炮一个人打 3 分钟；4 打 2 的碾压局九成在 7 分钟左右打掉船
                        r.Units[UnitShip].MaxShield = 8000f;
                    };
                    return t;
                // ---- 产区上的：主动 PvE、渗透测试、空中堡垒演示、游历、降落测试场景
                case "pve-zone": return PveOnZone(name);
                case "pvp-zone": return PvpOnZone(name);
                case "pve-infiltration-test": t = PveOnZone(name); t.Infiltration = InfiltrationMode.Infiltrate; return t;
                case AirFortScene.RuleSet:
                    t = PveOnZone(name); t.Growth = GrowthKind.Off; t.Zone = ZoneSource.AirFortScene;
                    t.Detail = r =>
                    {
                        var p = r.Pve;
                        p.NativeGrunt = p.NativeShooter;            // 地面小怪全是投射的那一种（够得着空中的底，ARC-R401、R414）
                        foreach (var land in p.Lands) land.FlyerShare = 0f;
                        p.SpawnBasePerSec = AirFortScene.SpawnPerSec; p.SpawnRampPerMin = 0f;
                        p.SwarmEntryDist = AirFortScene.EntryDist;  // 在堡垒周围登场：十几秒就走到平台底下
                        p.EliteEverySec = 1e6f; p.BossLastSec = 0f; p.Animals.FirstSec = 1e6f; p.HurricaneEverySec = 1e6f;
                        p.HasLandlord = false;
                        r.ApplyFortHealth();                        // 换了堡垒：每栋的耐久按这一座的建筑数重算（ARC-R44）
                    };
                    return t;
                case "zone-visit": return VisitOnZone(name);
                case LandingScene.RuinRules: t = VisitOnZone(name); t.Zone = ZoneSource.LandingScene; return t;
                case LandingScene.FullRules: t = VisitOnZone(name); t.Zone = ZoneSource.LandingScene; t.SceneFull = true; return t;
                // ---- 内部世界的关卡、试验场
                case "inner-side-test": return OnLevel(name, "side-test");
                case "inner-box-test": return OnLevel(name, "box-test");   // 箱庭的第一张测试关（IW-007）
                case "inner-puzzle-test": return OnLevel(name, "puzzle-test");   // 箱子与能源光束的测试关（ARC-R73、R74）
                case "solid-yard": return new MatchTemplate { Name = name, Ground = GroundKind.Yard, Size = 48f, OpenJoin = true, Sides = new[] { Team(4, 5, 24), Team(4, 43, 24) } };
                case "vehicle-yard": return OnVehicleYard(name, null);
                // ---- 性能与网络测试用的场景（没有玩法入口、没有堡垒、没有输赢）。名字里的 zone 是历史叫法：它们不是产区的 PvP——
                //      产区的 PvP 只有“地主守堡垒、别人乘运输船登陆进攻”一种（TPL-R10、DSH-07）：上面的 pvp-zone
                case "arena-4v4": return new MatchTemplate { Name = name, Ground = GroundKind.Walls, Size = 60f, WallDensity = 0.002f, Contest = ContestKind.Pvp, Sides = new[] { Team(4, 12, 30), Team(4, 48, 30) } };
                case "arena-4v4v4v4": return new MatchTemplate { Name = name, Ground = GroundKind.Walls, Size = 80f, WallDensity = 0.002f, Contest = ContestKind.Pvp, Sides = new[] { Team(4, 12, 40), Team(4, 68, 40), Team(4, 40, 12), Team(4, 40, 68) } };
                case "raid-12v4": return new MatchTemplate { Name = name, Ground = GroundKind.Walls, Size = 80f, WallDensity = 0.002f, Contest = ContestKind.Pvp, Sides = new[] { Team(12, 14, 40), Team(4, 66, 40) } };
                case "zone-4v4": t = ZoneSkirmish(name); t.Detail = ZoneSkirmishDetail; return t;
                case "zone-4v4-200robots": t = ZoneSkirmish(name); t.Detail = WorstCaseDetail; return t;
                case "zone-4v4-400robots":
                    t = ZoneSkirmish(name);
                    t.Detail = r =>
                    {
                        WorstCaseDetail(r); r.Monsters = 60;
                        r.Pods.TotalUnits = 200;
                        r.Pods.StartCharges = 20;
                        r.Pods.MaxCharges = 20;
                    };
                    return t;
                case "pve-zone-400robots":
                    t = OnZone(name, ContestKind.None, SideWho.Players, SideRole.Defend);   // 没有对抗，但人是堡垒的主人：在指挥室里出生
                    t.Detail = r =>
                    {
                        r.Pods = new PodRules();
                        r.Factions[0].HasPods = true;
                        r.Pods.TotalUnits = 400;
                        r.Pods.StartCharges = 40;
                        r.Pods.MaxCharges = 40;
                        r.Pods.DropDelaySec = 0.5f;
                        r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
                    };
                    return t;
            }
            // 某颗星球上的某个产区（名字里是“星球名:编号”，TPL-R06）：游历（STN-R45）、占领无主产区的那一局 PvE（STN-R51）
            bool visit = name.StartsWith(ColonyWorld.RulePrefix, StringComparison.Ordinal), claim = name.StartsWith(ColonyWorld.ClaimPrefix, StringComparison.Ordinal);
            if (visit || claim)
            {
                var zone = ColonyWorld.Parse(name.Substring((visit ? ColonyWorld.RulePrefix : ColonyWorld.ClaimPrefix).Length));
                t = visit ? VisitOnZone(ColonyWorld.RuleName(zone)) : PveOnZone(ColonyWorld.ClaimName(zone));
                t.Zone = ZoneSource.Planet; t.ZoneId = zone;
                if (claim)
                {
                    // 占领无主产区（STN-R56、TPL-R16）：一队带一艘运输船落在产区里，人在船边出生；船有血量、被打掉算失败
                    t.Sides[0].Ship = true; t.ArriveByShip = true;
                    t.Detail = r =>
                    {
                        r.Units[UnitShip].MaxShield = 8000f;   // 船的血量：先用双船的数（占位，靠测试调，TPL-R17 第 3 条）
                        r.SafeInvulnSec = 30f; r.Pve.Build.Enabled = true;                 // 在船边入场、复活后 30 秒无敌，和安全区的逻辑一样（TPL-R23）
                    };
                }
                return t;
            }
            // 一份登记过的关卡蓝图的规则集（玩家搭的、试玩的）：名字里带着蓝图的名字，所以两端按名字造出来的是同一份。蓝图没登记过会报错
            if (name.StartsWith(InnerLevelPrefix, StringComparison.Ordinal)) return OnLevel(name, name.Substring(InnerLevelPrefix.Length));
            // 试开玩家搭的载具（V1c，ARC-R229、R249）：试验场里多停一辆登记过的载具；名字里带着登记的名字（由内容算出来），两端造出来的是同一份
            if (name.StartsWith(VehicleYardPrefix, StringComparison.Ordinal)) return OnVehicleYard(name, name.Substring(VehicleYardPrefix.Length));
            throw new ArgumentException("unknown rule set '" + name + "'. Known rule sets: " + string.Join(", ", Names));
        }
    }
}
