// 各种玩法的规则集的入口和它们的来历（每个名字现在是一张模版，经 Battlefield.cs 的流程造出来，TPL-R01；这里留着按名字取的函数和原来的说明）。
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
        public static MatchRuleSet ZoneVisit() { return Create("zone-visit"); }

        /// <summary>运输船落点的测试场景（STN-R44；堡垒见 LandingScene）：游历换上一座固定的产区堡垒，固定平原和种子。</summary>
        public static MatchRuleSet LandingPortRuin() { return Create(LandingScene.RuinRules); }
        public static MatchRuleSet LandingZoneFull() { return Create(LandingScene.FullRules); }

        // <summary>某一号产区的游历（STN-R45、TPL-R05；见 ColonyWorld）：地貌、种子由号数定；占位堡垒的那几号立着占位堡垒，有土著堡垒的那几号立着土著堡垒，别的号是空地。</summary>
        // （ColonyZone：这一段的规矩现在在 Battlefield.cs 的流程和 MatchTemplates.cs 的表里）

        // <summary>
        // 占领某个无主产区的那一局 PvE（STN-R51、R52）：这个产区的地貌和种子，没有堡垒——时间到算失败，打死首领算赢（ARC-R322），赢了这个产区归登记的人（服务器记）。
        // 文明等级是星球定的（ColonyWorld.CivLevelOf），由开房间的一方给。地上没捡的不归谁（还没有主人，ARC-R319）；打完不自动再开一局。
        // </summary>
        // （ColonyClaim：这一段的规矩现在在 Battlefield.cs 的流程和 MatchTemplates.cs 的表里）

        /// <summary>
        /// 载具试验场（V1b；ARC-R229，用户 2026-12-13：“搭好能在试验场里开”；ARC-R230“联网的试验场”）：96 米见方的平地，
        /// 一片池塘（浅的一边、深的一边，WLD-59 地面载具不能过水）、四条不同坡度的坡道、四级不同高度的台阶（方块体，SolidLevels 的 vehicle-yard），
        /// 四辆内置的载具停在出生点旁边，跳到车上坐进去开（ARC-R95 的做法），按住下加跳下车。没有敌人、没有成长、没有输赢。
        /// 玩家在编辑器里搭的载具以后也停进来（V1c）。尺寸、位置都是为了试验，不是规则。
        /// </summary>
        public static MatchRuleSet VehicleYard() { return Create("vehicle-yard"); }

        /// <summary>“vehicle-yard:” 后面跟着一辆登记过的载具（Vehicles.Register 给的名字）：试验场里在四辆内置的旁边多停这一辆。</summary>
        public const string VehicleYardPrefix = "vehicle-yard:";

        // <summary>extra 不为 null 时多停一辆登记过的载具（玩家搭的，V1c）。没登记过会报错。</summary>
        // （VehicleYard：这一段的规矩现在在 Battlefield.cs 的流程和 MatchTemplates.cs 的表里）

        /// <summary>
        /// 测试用，不是玩法（ARC-R203 第 2 步）：主动 PvE 的那一局，加上“从外面闯进建筑的内部世界”（站在入口 5 秒、通关就渗透那一栋）。
        /// 用来走通进去、出来、停摆这一条路。第 3 步换成正式的渗透测试场（堡垒归土著、放土著守军，ARC-R213）。
        /// </summary>
        public static MatchRuleSet PveInfiltrationTest() { return Create("pve-infiltration-test"); }

        /// <summary>
        /// 空中堡垒的演示场景，不是玩法（ARC-R434；堡垒见 AirFortScene）：主动 PvE 的那一局换上那座空中堡垒；土著只有远程的，在堡垒周围登场，
        /// 不出飞行的、精英、首领、能源生物、飓风；刷怪不随时间变多；没有局内成长。
        /// </summary>
        public static MatchRuleSet AirFortTest() { return Create(AirFortScene.RuleSet); }

        /// <summary>
        /// 压测场景，不是玩法：产区里玩家一方带 400 台机器人，开场即可全部投放。用来量 768 米地图上几百个地面单位寻路、移动的开销与带宽。
        /// </summary>
        public static MatchRuleSet PveZoneStress() { return Create("pve-zone-400robots"); }

        /// <summary>产区 PvP：4v4，每方 100 台机器人，按 GDD-06-R027/R028 的正常节奏投放。</summary>
        public static MatchRuleSet ZonePvp(int monsters = 30) { var r = Create("zone-4v4"); r.Monsters = monsters; return r; }

        /// <summary>P0-PLAN 的 P0b 目标场景：4v4＋200 机器人＋怪物。开场即可全部投放，用来测最坏情况。</summary>
        public static MatchRuleSet ZonePvpWorstCase(int monsters = 30) { var r = Create("zone-4v4-200robots"); r.Monsters = monsters; return r; }

        /// <summary>
        /// 战术小队 PvP（SQD-01 至 SQD-07）：没有机器人；开局每人 15 个肉鸽升级道具；胜利方式是摧毁对方运输船、中场占旗累计 10 分钟、20 分钟后决战全灭对方。
        /// 占位：4 对 4（归档与用户都还没说人数）、80 米的空场地、复活时间 10 秒。
        /// 按“最大护盾比例”算的伤害（三角雷）对运输船只有 3%（SQD-08，WeaponDef.StructureShieldFraction）：原来的 33% 三颗就炸掉一艘船，船有多少耐久都一样（自动对局实测）。
        /// </summary>
        public static MatchRuleSet Squad4v4() { return Create("squad-4v4"); }

        /// <summary>
        /// 双船 PvP（DSH-01 至 DSH-06，用户 2026-12-11 17:07）：在小队的框架上加机器人和运兵舱。每方 100 台机器人（GDD-06-R001.3），双方都用轨道信标召唤运兵舱（R042），
        /// 只有临时机器人；胜负只有摧毁对方运输船和 20 分钟决战全灭，没有占旗；开局没有升级道具，击杀对方的机器人获得。
        /// 占位：4 对 4、200 米见方的对称随机墙场地（与原来的产区测试场同样大小）、没有野怪、击杀一台机器人得 1 个道具、复活 10 秒。
        /// </summary>
        public static MatchRuleSet DualShip4v4() { return Create("dualship-4v4"); }

        /// <summary>P0b 用的八角笼开销场景：8 名玩家常驻，随机墙段，不分回合。</summary>
        public static MatchRuleSet Arena() { return Create("arena-4v4"); }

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
        public static MatchRuleSet InnerSideTest() { return Create("inner-side-test"); }

        /// <summary>一份内部关卡的规则集：规则都一样，只是用哪一份关卡蓝图不同。</summary>
        public const string InnerLevelPrefix = "inner-level:";


        public static MatchRuleSet SolidYard() { return Create("solid-yard"); }

        // <summary>
        // 八角笼的规则数值（V0.25.4 至 V0.25.6：红蓝各 4 席、10 秒复活、安全区 30 秒无敌、180 秒回合、每 10 回合换地形、连续金边移出；出生点、安全区、掩体模板）。
        // 不是一种能进的玩法（独立的八角笼已删，STN-R28）：空间站公共大厅里的那只笼子、壳中斗、迷你星球、圆筒场地都从这一份数值改出来，数只写在这里。
        // </summary>
        // （OctagonCore：这一段的规矩现在在 Battlefield.cs 的流程和 MatchTemplates.cs 的表里）

        /// <summary>
        /// 壳中斗（ARN-01 至 ARN-12、ARN-32）：球形壳体的内壁，面积不少于 8 个八角笼。
        /// 八角笼宽 48 米，面积约 1909 平方米；8 个约 15270 平方米，对应球的半径约 34.9 米，这里取 35 米。正对面相距 70 米。
        /// 胜负与进出规则沿用八角笼；两个安全区在球面上正相对的两处；内壁上有带顶棚的掩体（ARN-30）。
        /// </summary>
        public static MatchRuleSet SphereArena() { return Create("shell-arena"); }

        // <summary>四支队伍同时进入（ARN-37、ARN-38）：四个安全区放在球面上彼此距离相等的四处（正四面体的四个顶点）。</summary>
        // （FourTeams：这一段的规矩现在在 Battlefield.cs 的流程和 MatchTemplates.cs 的表里）

        /// <summary>
        /// 迷你星球（ARN-01、ARN-38）：站在一颗小星球的表面上，重力指向球心；远处的人会被地平线挡住。
        /// 给四支队伍用，所以不能太小：占位半径 30 米，表面积约 11300 平方米（约 6 个八角笼）。掩体同样带顶棚。
        /// 飞行高度上限占位 15 米（星球没有“对面”可去，不设上限会飞走）。
        /// </summary>
        public static MatchRuleSet PlanetArena() { return Create("mini-planet"); }

        /// <summary>
        /// 圆筒版的壳体（最初的原型，保留作对照）：圆筒内壁，全员站在内壁上，头顶对面是另一侧。胜负与进出规则沿用八角笼（用户裁定：按建议）。
        /// 占位尺寸：一圈 60 米（半径约 9.5 米，对面约 19 米远，超出步枪与激光的射程）、宽 20 米；内壁上有掩体。
        /// </summary>
        public static MatchRuleSet ShellArena() { return Create("cylinder-arena"); }

        /// <summary>
        /// 星系空间站（V0.27.5，STN-R01 起）：两个并排的圆环，人站在内壁上、重力朝外（圆筒壳体那一套）；布局见 StationLayout。
        /// 全站是安全区（STN-R16）：所有人一个阵营，谁也伤不到谁；没有机器人、怪物。八角笼、银行、拍卖行等到后面几步接。
        /// </summary>
        public static MatchRuleSet Station() { return Create(StationLayout.Name); }
        /// <summary>占位：一个空间站实例里最多同时多少人。</summary>
        public const int StationSeats = 32;

        /// <summary>游轮决赛（CRU-03）：4v4v4v4，用来验证多阵营。</summary>
        public static MatchRuleSet ArenaFourWay() { return Create("arena-4v4v4v4"); }

        /// <summary>团队副本（EXP-30）：三队玩家同阵营，对一队 AI。</summary>
        public static MatchRuleSet Raid() { return Create("raid-12v4"); }

        /// <summary>超出目标的加压场景：把机器人数量翻倍，看余量。</summary>
        public static MatchRuleSet ZoneDouble() { return Create("zone-4v4-400robots"); }
    }
}
