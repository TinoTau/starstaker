// 各种玩法的规则集（产区闲逛、战术小队、试验场、四方乱斗……）（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class MatchRuleSet
    {
        /// <summary>
        /// 在产区里闲逛（ARC-R216，用户 2026-12-13 17:29：“玩家在自己或者其他人的产区闲逛时可以通过建筑的入口处开启渗透测试，进入内部世界，进行内部世界的闯关。而不是需要打PVE对局”）：
        /// 产区的地形和那座堡垒，没有 PvE 对局（没有土著、没有对局时钟、没有输赢）；建筑的入口开着，进去是安保测试——通关只记数据和点赞，不停摆（ARC-R13）。
        /// 堡垒现在是内置的那一座（建筑编辑器、玩家自己的产区还没有）。
        /// </summary>
        public static MatchRuleSet ZoneVisit()
        {
            var r = PveZone();
            r.Name = "zone-visit";
            r.Pve.Enabled = false;   // 没有 PvE 对局（给了文明等级就报错）；堡垒照样按 Pve.Fort 的尺寸放
            r.Growth.Enabled = false;   // 闲逛没有局内成长（内部世界里带得进副武器、套装是内部关卡的规则集管，ARC-R104）
            r.Infiltration.Mode = InfiltrationMode.SecurityTest;
            return r;
        }

        /// <summary>
        /// 载具试验场（V1b；ARC-R229，用户 2026-12-13：“搭好能在试验场里开”；ARC-R230“联网的试验场”）：96 米见方的平地，
        /// 一片池塘（浅的一边、深的一边，WLD-59 地面载具不能过水）、四条不同坡度的坡道、四级不同高度的台阶（方块体，SolidLevels 的 vehicle-yard），
        /// 四辆内置的载具停在出生点旁边，跳到车上坐进去开（ARC-R95 的做法），按住下加跳下车。没有敌人、没有成长、没有输赢。
        /// 玩家在编辑器里搭的载具以后也停进来（V1c）。尺寸、位置都是为了试验，不是规则。
        /// </summary>
        public static MatchRuleSet VehicleYard() { return VehicleYard(null); }

        /// <summary>“vehicle-yard:” 后面跟着一辆登记过的载具（Vehicles.Register 给的名字）：试验场里在四辆内置的旁边多停这一辆。</summary>
        public const string VehicleYardPrefix = "vehicle-yard:";

        /// <summary>extra 不为 null 时多停一辆登记过的载具（玩家搭的，V1c）。没登记过会报错。</summary>
        static MatchRuleSet VehicleYard(string extra)
        {
            var r = Base(extra == null ? "vehicle-yard" : VehicleYardPrefix + extra, 96f);
            r.LandformTerrain = true;
            r.Landform = Landform.Yard; r.TerrainSeed = 1;
            r.SolidLevel = SolidLevels.VehicleYardName;
            r.WallDensity = 0f;
            r.DynamicJoin = true;
            r.Factions = new[] { new FactionSetup { Players = 4 } };
            string[] builtIn = { "buggy", "crawler", "walker", "skimmer", "strider", "warbuggy" };
            var names = new List<string>(builtIn); if (extra != null) names.Add(extra);
            r.Yard.Enabled = true;
            r.Yard.Units = new short[names.Count]; r.Yard.Parks = new Vec2[names.Count];
            for (int k = 0; k < names.Count; k++)
            {
                r.Yard.Units[k] = (short)r.AddVehicleUnit(Sim.Vehicles.Blueprint(names[k]));   // 有机构的加两个单位（两种形态）
                r.Yard.Parks[k] = k < builtIn.Length ? new Vec2(22f, 36f + 8f * k) : new Vec2(12f, 24f);   // 玩家搭的那辆停在出生点西南边的空地上（最长 16 米也放得下）
            }
            r.Monsters = r.Yard.Parks.Length;   // 停着的载具占敌人的位置（与内部世界的车同一种做法）
            r.ApplyLandform();
            return r;
        }

        /// <summary>
        /// 测试用，不是玩法（ARC-R203 第 2 步）：主动 PvE 的那一局，加上“从外面闯进建筑的内部世界”（站在入口 5 秒、通关就渗透那一栋）。
        /// 用来走通进去、出来、停摆这一条路。第 3 步换成正式的渗透测试场（堡垒归土著、放土著守军，ARC-R213）。
        /// </summary>
        public static MatchRuleSet PveInfiltrationTest()
        {
            var r = PveZone();
            r.Name = "pve-infiltration-test";
            r.Infiltration.Mode = InfiltrationMode.Infiltrate;
            return r;
        }

        /// <summary>
        /// 空中堡垒的演示场景，不是玩法（ARC-R434；堡垒见 AirFortScene）：主动 PvE 的那一局换上那座空中堡垒；土著只有远程的，在堡垒周围登场，
        /// 不出飞行的、精英、首领、能源生物、飓风；刷怪不随时间变多；没有局内成长。
        /// </summary>
        public static MatchRuleSet AirFortTest()
        {
            var r = PveZone();
            r.Name = AirFortScene.RuleSet;
            r.Growth.Enabled = false;
            var p = r.Pve;
            p.Fort.Layout = AirFortScene.Layout;
            p.NativeGrunt = p.NativeShooter;            // 地面小怪全是投射的那一种（够得着空中的底，ARC-R401、R414）
            foreach (var land in p.Lands) land.FlyerShare = 0f;
            p.SpawnBasePerSec = AirFortScene.SpawnPerSec; p.SpawnRampPerMin = 0f;
            p.SwarmEntryDist = AirFortScene.EntryDist;  // 在堡垒周围登场：十几秒就走到平台底下
            p.EliteEverySec = 1e6f; p.BossLastSec = 0f; p.Animals.FirstSec = 1e6f; p.HurricaneEverySec = 1e6f;
            p.HasLandlord = false;
            r.ApplyFortHealth();                        // 换了堡垒：每栋的耐久按这一座的建筑数重算（ARC-R44）
            return r;
        }

        /// <summary>
        /// 压测场景，不是玩法：产区里玩家一方带 400 台机器人，开场即可全部投放。用来量 768 米地图上几百个地面单位寻路、移动的开销与带宽。
        /// </summary>
        public static MatchRuleSet PveZoneStress()
        {
            var r = PveZone();
            r.Name = "pve-zone-400robots";
            r.Pve.Enabled = false; r.Growth.Enabled = false; r.Pods = new PodRules();
            r.Factions[0].HasPods = true;
            r.Pods.TotalUnits = 400;
            r.Pods.StartCharges = 40;
            r.Pods.MaxCharges = 40;
            r.Pods.DropDelaySec = 0.5f;
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            return r;
        }

        /// <summary>产区 PvP：4v4，每方 100 台机器人，按 GDD-06-R027/R028 的正常节奏投放。</summary>
        public static MatchRuleSet ZonePvp(int monsters = 30)
        {
            var r = Base("zone-4v4", 200f);
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(30, 100) },
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(170, 100) },
            };
            r.Monsters = monsters;
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            return r;
        }

        /// <summary>P0-PLAN 的 P0b 目标场景：4v4＋200 机器人＋怪物。开场即可全部投放，用来测最坏情况。</summary>
        public static MatchRuleSet ZonePvpWorstCase(int monsters = 30)
        {
            var r = ZonePvp(monsters);
            r.Name = "zone-4v4-200robots";
            r.Pods.StartCharges = 10;
            r.Pods.MaxCharges = 10;
            r.Pods.DropDelaySec = 0.5f;
            r.PlayersRespawn = true;
            r.StressReviveSec = 3f;
            return r;
        }

        /// <summary>
        /// 战术小队 PvP（SQD-01 至 SQD-07）：没有机器人；开局每人 15 个肉鸽升级道具；胜利方式是摧毁对方运输船、中场占旗累计 10 分钟、20 分钟后决战全灭对方。
        /// 占位：4 对 4（归档与用户都还没说人数）、80 米的空场地、复活时间 10 秒。
        /// 按“最大护盾比例”算的伤害（三角雷）对运输船只有 3%（SQD-08，WeaponDef.StructureShieldFraction）：原来的 33% 三颗就炸掉一艘船，船有多少耐久都一样（自动对局实测）。
        /// </summary>
        public static MatchRuleSet Squad4v4()
        {
            var r = Base("squad-4v4", 80f);
            // 场地（SQD-09、SQD-13，用户 2026-12-11：“小队专用地图待定……暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”）：
            // 每局按种子挑一种地貌（Squad.Landforms），生成半张、另一半对称；旗、船、出生点都由场地定（Terrain.LoadZone）
            r.LandformTerrain = true;
            r.Squad.Landforms = "flat,plain,desert,canyon,ruins";   // 群岛不进小队模式（SQD-14，用户 2026-12-11 21:46）；双船仍是六种
            r.DynamicJoin = true;   // 联网的玩法：座位开局是空的，玩家握手后入场（服务器按默认参数开房间，缺了这一条房间开不出来——12-11 在 Unity 里实测查出）
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(14, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(66, 40) },
            };
            r.Growth.Enabled = true;
            r.PlayersRespawn = true; r.RespawnSec = 10f;
            r.Squad.Active = true;
            r.WinEvaluator = "squad";
            r.ApplyLandform();
            return r;
        }

        /// <summary>
        /// 双船 PvP（DSH-01 至 DSH-06，用户 2026-12-11 17:07）：在小队的框架上加机器人和运兵舱。每方 100 台机器人（GDD-06-R001.3），双方都用轨道信标召唤运兵舱（R042），
        /// 只有临时机器人；胜负只有摧毁对方运输船和 20 分钟决战全灭，没有占旗；开局没有升级道具，击杀对方的机器人获得。
        /// 占位：4 对 4、200 米见方的对称随机墙场地（与原来的产区测试场同样大小）、没有野怪、击杀一台机器人得 1 个道具、复活 10 秒。
        /// </summary>
        public static MatchRuleSet DualShip4v4()
        {
            var r = Base("dualship-4v4", 200f);
            r.LandformTerrain = true;   // 与小队同一套场地（SQD-13）
            r.DynamicJoin = true;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(30, 100) },
                new FactionSetup { Players = 4, HasPods = true, Spawn = new Vec2(170, 100) },
            };
            r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
            r.Growth.Enabled = true;
            r.PlayersRespawn = true; r.RespawnSec = 10f;
            r.Squad.Active = true;
            r.Squad.WinConditions = "ship,showdown";
            r.Squad.UpgradeItems = 0;
            r.Squad.ItemsPerRobotKill = 1;
            // 占位（DSH-08，用户 2026-12-11 17:56：“双船全都拖到决战是不合理的，碾压局是可以提前摧毁对方运输船的，但也应该允许用特殊战术偷家的方式来赢得比赛，
            // 比如烟雾弹套装B四件套+攻速6榴弹炮”）：船的耐久比小队低。8000：烟雾 B 四件套加 6 级攻速的榴弹炮一个人打 3 分钟；4 打 2 的碾压局九成在 7 分钟左右打掉船
            r.Units[UnitShip].MaxShield = 8000f;
            r.WinEvaluator = "squad";
            r.ApplyLandform();
            return r;
        }

        /// <summary>P0b 用的八角笼开销场景：8 名玩家常驻，随机墙段，不分回合。</summary>
        public static MatchRuleSet Arena()
        {
            var r = Base("arena-4v4", 60f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(12, 30) },
                new FactionSetup { Players = 4, Spawn = new Vec2(48, 30) },
            };
            return r;
        }

        /// <summary>
        /// 公共八角笼的完整规则集（V0.25.4–V0.25.6，PRO-01）：红蓝各 4 席、随时进出、10 秒复活、
        /// 安全区 30 秒无敌、180 秒回合、金边、每 10 回合轮换地形。场地尺寸为占位（TEST_PENDING）。
        /// </summary>
        /// <summary>
        /// 方块体的测试场（统一架构 A1）：48 米的平地加一组手写的方块体（SolidLevels.Yard），两方对打、随时进出。
        /// 只用来试任意朝向的墙、能站的顶面、滑落、坡道、头顶的板；不是一种正式玩法。
        /// </summary>
        /// <summary>
        /// 内部世界的横版测试关（统一架构 A4 第一步；IW-006、010 至 012、ARC-R14、R60 至 R63）。一个独立的房间、一份独立的规则集（IWA-01）：
        /// 成长线整个关着，所以没有装备词条、套装、肉鸽、装备给的滞空——角色用的就是单位表里的标准数值（IW-010、011、012）；
        /// 玩家带进来的只有“主武器是哪一种”（ARC-R62）。合作闯关：只有一方，最多 4 人（人数上限没有裁定，占位）。
        /// </summary>
        public static MatchRuleSet InnerSideTest() { return InnerLevel("inner-side-test", "side-test"); }

        /// <summary>一份内部关卡的规则集：规则都一样，只是用哪一份关卡蓝图不同。</summary>
        public const string InnerLevelPrefix = "inner-level:";

        static MatchRuleSet InnerLevel(string name, string level)
        {
            var r = Base(name, SolidLevels.Blueprint(level).Size);
            // 内部世界里带得进副武器与套装效果（ARC-R104，用户 2026-12-12 13:01：“我甚至觉得套装效果也应该能带进内部世界，使套装效果参与解谜”）：
            // 成长线打开——副武器、身上装备的套装效果、血瓶都按外面的同一套逻辑起作用；肉鸽元素不掉（IW-011 仍然有效：关卡里不靠打怪升级）
            r.Growth.Enabled = true; r.Growth.ElementDropChance = 0f; r.Growth.EliteElements = 0;
            r.Equip.StandardValues = true;
            r.RobotLeashDist = r.Inner.GuardLeash;
            r.Growth.Station.RespawnPoint = true;
            r.Growth.Flask.Charges = 0; r.Growth.Flask.DropChance = 0f; r.Growth.Flask.EliteDrops = 0;   // 血瓶不带进来：ARC-R104 只说了副武器和套装效果，血瓶没有规定，保持原样（没有）
            r.Inner.Guards = SolidLevels.Blueprint(level).Guards.Length; r.Inner.Cars = SolidLevels.Blueprint(level).Cars.Length; r.Monsters = r.Inner.Guards + r.Inner.Cars;
            r.Ceiling = r.ArenaSize;   // 关卡有多大就能上多高：八角笼的天花板（5.61 米）不适用（2026-12-12 做弹跳垫时发现人弹不过 5.61 米）
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.SolidLevel = level;
            r.Inner.Enabled = true;
            r.WinEvaluator = "none";   // 到终点不结束对局：后面的人还能接着到（ARC-R188）；离开靠玩家自己点按钮
            r.PlayersRespawn = true; r.RespawnSec = r.Inner.RetrySec;
            r.Factions = new[] { new FactionSetup { Players = 4, Spawn = new Vec2(6, 32) } };
            return r;
        }

        public static MatchRuleSet SolidYard()
        {
            var r = Base("solid-yard", 48f);
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.SolidLevel = SolidLevels.YardName;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(5, 24) },
                new FactionSetup { Players = 4, Spawn = new Vec2(43, 24) },
            };
            return r;
        }

        public static MatchRuleSet PublicArena()
        {
            var r = Base("public-arena", 48f);
            r.Octagon = true;
            r.DynamicJoin = true;
            r.WallDensity = 0f;
            r.RespawnSec = 10f;          // ARE-04
            r.SafeInvulnSec = 30f;       // ARE-18
            r.RoundSec = 180f;           // ARE-06
            r.RoundsPerTerrain = 10;     // MAP-04
            r.RemoveOnConsecutiveGolden = true; // ARE-21
            // 平面模拟只能表达不含高低差的模板；中央高台、沟壑、阶梯平台待有高度后补（MAP-02）
            r.TerrainTemplates = new[] { "staggered", "pillars", "ring" };
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(5f, 24f) },   // 红方入口
                new FactionSetup { Players = 4, Spawn = new Vec2(43f, 24f) },  // 蓝方入口
            };
            r.Zones.Add(new ZoneVolume { Min = new Vec2(0f, 19f), Max = new Vec2(8f, 29f), Flags = ZoneFlags.SafeZone, Owner = 0 });
            r.Zones.Add(new ZoneVolume { Min = new Vec2(40f, 19f), Max = new Vec2(48f, 29f), Flags = ZoneFlags.SafeZone, Owner = 1 });
            return r;
        }

        /// <summary>
        /// 壳中斗（ARN-01 至 ARN-12、ARN-32）：球形壳体的内壁，面积不少于 8 个八角笼。
        /// 八角笼宽 48 米，面积约 1909 平方米；8 个约 15270 平方米，对应球的半径约 34.9 米，这里取 35 米。正对面相距 70 米。
        /// 胜负与进出规则沿用八角笼；两个安全区在球面上正相对的两处；内壁上有带顶棚的掩体（ARN-30）。
        /// </summary>
        public static MatchRuleSet SphereArena()
        {
            var r = PublicArena();
            r.Name = "shell-arena";
            r.ArenaSize = 128f; r.Octagon = false;   // 球面摊开后的正方形边长（只是坐标范围，不是米）
            r.SphereRadius = 35f;
            r.Ceiling = 1000f;                         // 没有天花板：升过中心就到了对面
            r.TerrainTemplates = new[] { "sphere" };
            FourTeams(r, 7f);
            return r;
        }

        /// <summary>四支队伍同时进入（ARN-37、ARN-38）：四个安全区放在球面上彼此距离相等的四处（正四面体的四个顶点）。</summary>
        static void FourTeams(MatchRuleSet r, float zoneRadius)
        {
            var sh = r.MakeRooms().Shape(Terrain.MainRoom);
            float[,] d = { { 1, 1, 1 }, { 1, -1, -1 }, { -1, 1, -1 }, { -1, -1, 1 } };
            r.Factions = new FactionSetup[4];
            r.Zones.Clear();
            for (int f = 0; f < 4; f++)
            {
                Vec2 c = sh.ChartOf(d[f, 0], d[f, 1], d[f, 2]);
                r.Factions[f] = new FactionSetup { Players = 4, Spawn = c };
                r.Zones.Add(new ZoneVolume { Center = c, Radius = zoneRadius, Flags = ZoneFlags.SafeZone, Owner = f });
            }
        }

        /// <summary>
        /// 迷你星球（ARN-01、ARN-38）：站在一颗小星球的表面上，重力指向球心；远处的人会被地平线挡住。
        /// 给四支队伍用，所以不能太小：占位半径 30 米，表面积约 11300 平方米（约 6 个八角笼）。掩体同样带顶棚。
        /// 飞行高度上限占位 15 米（星球没有“对面”可去，不设上限会飞走）。
        /// </summary>
        public static MatchRuleSet PlanetArena()
        {
            var r = PublicArena();
            r.Name = "mini-planet";
            r.ArenaSize = 128f; r.Octagon = false;
            r.SphereRadius = 30f; r.SphereOuter = true;
            r.Ceiling = 15f;
            r.TerrainTemplates = new[] { "sphere" };
            FourTeams(r, 6f);
            return r;
        }

        /// <summary>
        /// 圆筒版的壳体（最初的原型，保留作对照）：圆筒内壁，全员站在内壁上，头顶对面是另一侧。胜负与进出规则沿用八角笼（用户裁定：按建议）。
        /// 占位尺寸：一圈 60 米（半径约 9.5 米，对面约 19 米远，超出步枪与激光的射程）、宽 20 米；内壁上有掩体。
        /// </summary>
        public static MatchRuleSet ShellArena()
        {
            var r = PublicArena();
            r.Name = "cylinder-arena";
            r.ArenaSize = 60f; r.Octagon = false;
            r.ShellCirc = 60f; r.ShellWidth = 20f;
            r.Ceiling = 1000f; // 没有天花板：升过轴心就到了对面
            r.TerrainTemplates = new[] { "shell" };
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(4f, 10f) },   // 红方：内壁上相对的两处
                new FactionSetup { Players = 4, Spawn = new Vec2(34f, 10f) },  // 蓝方
            };
            r.Zones.Clear();
            r.Zones.Add(new ZoneVolume { Min = new Vec2(1f, 6f), Max = new Vec2(7f, 14f), Flags = ZoneFlags.SafeZone, Owner = 0 });
            r.Zones.Add(new ZoneVolume { Min = new Vec2(31f, 6f), Max = new Vec2(37f, 14f), Flags = ZoneFlags.SafeZone, Owner = 1 });
            return r;
        }

        /// <summary>游轮决赛（CRU-03）：4v4v4v4，用来验证多阵营。</summary>
        public static MatchRuleSet ArenaFourWay()
        {
            var r = Base("arena-4v4v4v4", 80f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 4, Spawn = new Vec2(12, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(68, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(40, 12) },
                new FactionSetup { Players = 4, Spawn = new Vec2(40, 68) },
            };
            return r;
        }

        /// <summary>团队副本（EXP-30）：三队玩家同阵营，对一队 AI。</summary>
        public static MatchRuleSet Raid()
        {
            var r = Base("raid-12v4", 80f);
            r.WallDensity = 0.002f;
            r.Factions = new[]
            {
                new FactionSetup { Players = 12, Spawn = new Vec2(14, 40) },
                new FactionSetup { Players = 4, Spawn = new Vec2(66, 40) },
            };
            return r;
        }

        /// <summary>超出目标的加压场景：把机器人数量翻倍，看余量。</summary>
        public static MatchRuleSet ZoneDouble()
        {
            var r = ZonePvpWorstCase(60);
            r.Name = "zone-4v4-400robots";
            r.Pods.TotalUnits = 200;
            r.Pods.StartCharges = 20;
            r.Pods.MaxCharges = 20;
            return r;
        }
    }
}
