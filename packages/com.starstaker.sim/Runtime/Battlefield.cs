// 搭战场（TPL-R01：“将所有对局和玩法放在一个流程里，搭建战场，先判断地形，是平地还是迷你星球还是壳中斗还是八角笼，再判断是PvP 还是pve，再判断双方各是谁，
// 再判断是哪个产区的数据，然后就把对应的玩家或者土著放在对应的进攻或者防御位置上”）。
// 每个规则集都由一张模版（MatchTemplate，见 MatchTemplates.cs 的表）经这一个流程造出来：一 地形 → 二 对抗 → 三 双方 → 四 产区数据 → 附加项与这一局自己的细项。
// 第二步（r378）只把原来一个名字一个函数的写法收到这里，造出来的规则集和原来逐项相同；“放到进攻或防守位置”收成一处是第三步。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed partial class MatchRuleSet
    {
        /// <summary>按一张模版搭出规则集。按名字取规则集（Create(name)）走的就是这里。</summary>
        public static MatchRuleSet Create(MatchTemplate t)
        {
            if (t == null) throw new ArgumentNullException("t");
            CheckZoneSides(t);
            var r = GroundStep(t);     // 一 地形
            ContestStep(r, t);         // 二 对抗
            SidesStep(r, t);           // 三 双方
            if (t.Ground == GroundKind.Zone) { r.ApplyLandform(); r.ApplyFortHealth(); }   // 产区：出生点、每栋的耐久按默认的地貌和内置那一座先算一遍
            ExtrasStep(r, t);          // 附加项
            ZoneStep(r, t);            // 四 产区数据
            if (t.Detail != null) t.Detail(r);   // 这一局自己的细项
            // 跟着地貌走的量（出生点、天花板）在最后算：地貌、种子是场景或产区自己定的（按名字和参数再造一遍时算出来的是同一份）
            if (t.Ground == GroundKind.Mirrored || (t.Ground == GroundKind.Yard && t.Vehicles) || t.Zone == ZoneSource.LandingScene || t.Zone == ZoneSource.Planet) r.ApplyLandform();
            PlaceStep(r, t);           // 五 摆位
            return r;
        }

        // ---------------- 五 摆位：每一方的玩家放在哪（照着放的那段代码在 Placement.cs） ----------------
        static void PlaceStep(MatchRuleSet r, MatchTemplate t)
        {
            for (int f = 0; f < r.Factions.Length; f++) r.Factions[f].Place = PlaceOf(r, t, f);
        }
        static SidePlace PlaceOf(MatchRuleSet r, MatchTemplate t, int f)
        {
            if (t.Ground == GroundKind.Level) return SidePlace.LevelMark;      // 关卡：起点、检查点、能量站
            var side = f < t.Sides.Length ? t.Sides[f] : null;
            if (side != null && (side.Role == SideRole.Visit || side.Ship)) return SidePlace.OwnShip;   // 访客、带着运输船来的（到产区上的、双船的两边）：船旁边。老的小队那一套自己选出生点，在下面
            if (side != null && side.Role == SideRole.Defend) return SidePlace.CommandRoom; // 守方：指挥室（没有就是堡垒中心、产区的出生点）
            for (int z = 0; z < r.Zones.Count; z++) if ((r.Zones[z].Flags & ZoneFlags.SafeZone) != 0 && r.Zones[z].Owner == f) return SidePlace.SafeZone;   // 有己方安全区的：安全区（笼子的红门蓝门）
            return SidePlace.Spawn;                                            // 对等的各方、访客到站：出生点
        }

        /// <summary>
        /// 产区上的规矩（TPL-R10：“PVP不存在一个产区里两个或者四个堡垒对抗，在玩家争夺产区的PVP对局中，产区地主是防守方，拥有堡垒，进攻方式其他玩家，从运输飞船登陆”；
        /// 归档 DSH-07、WLD-52、WLD-57、GDD-06-R030）：一个产区只有一座堡垒、一个主人；产区上的 PvP 只能是“地主守、别人乘运输船登陆进攻”，不能是对等的几方。
        /// </summary>
        static void CheckZoneSides(MatchTemplate t)
        {
            if (t.Ground != GroundKind.Zone) return;
            int owners = 0, defenders = 0, attackers = 0;
            foreach (var side in t.Sides)
            {
                if (side.OwnsFort) owners++;
                if (side.Role == SideRole.Defend) defenders++;
                if (side.Role == SideRole.Attack) attackers++;
                if (side.OwnsFort && side.Role != SideRole.Defend) throw new ArgumentException("template '" + t.Name + "': the side that owns the fortress of a zone is its defender");
                if (side.Role == SideRole.Attack && side.Who == SideWho.Players && !side.Ship) throw new ArgumentException("template '" + t.Name + "': players attacking a zone land from their transport ship (WLD-57)");
                if (t.Contest == ContestKind.Pvp && side.Role == SideRole.Symmetric) throw new ArgumentException("template '" + t.Name + "': PvP on a zone is the landlord defending the fortress against players landing from transport ships; there are no equal sides on a zone");
            }
            if (owners > 1) throw new ArgumentException("template '" + t.Name + "': a zone holds one fortress with one owner, not " + owners);
            if (t.Contest == ContestKind.Pvp && (defenders != 1 || attackers != 1)) throw new ArgumentException("template '" + t.Name + "': PvP on a zone needs the landlord as the one defender and one attacking side");
        }

        // ---------------- 一 地形 ----------------
        static MatchRuleSet GroundStep(MatchTemplate t)
        {
            MatchRuleSet r;
            switch (t.Ground)
            {
                case GroundKind.Zone:
                    // 产区：平地上的地貌，768 米（PVE-01 起）；地上的车间、投放的数值是产区的
                    r = Base(t.Name, t.Size);
                    r.LandformTerrain = true;
                    r.Landform = Landform.Plain; r.TerrainSeed = 1;
                    r.WallDensity = 0f;
                    r.Monsters = 0;
                    r.NavCellSize = 2f;
                    r.EdgeBuffer = 6f;                  // 占位（PVE-53）
                    var isles = r.Pve.Lands[(int)Landform.Archipelago];   // 群岛只在退潮连通的那一段出地面怪物（WLD-96）：时间窗取自潮汐的数值
                    isles.GroundFromSec = r.Land.TideLowSec; isles.GroundUntilSec = r.Land.TideLowSec + r.Land.TideHoldSec;
                    r.Pods.TotalUnits = 50;             // TPL-R33“pve对局里的玩家方机器人数量上限是50”（和规则库 GDD-06-R001.2 的 50 台一致）；原来是 PVE-76（用户 2026-12-09 试玩后转正）：20 台。规则库 GDD-06-R001.2 写的是最多 50 台，本来就待产区尺寸测试后复核（CF-09）；这里是占位，规则库未改
                    r.Pods.ProduceEverySec = 8f;        // PVE-76：每 8 秒生产一台（原型 P1k 是 2 秒）
                    r.Pods.StartCharges = 0; r.Pods.MaxCharges = 0; // PvE 没有“次数”：生产满一舱就发
                    r.Pods.PodUnitDefs = new[] { UnitRobotMelee, UnitRobotRanged };
                    break;
                case GroundKind.Mirrored:
                    // 平地上的地貌，生成半张、另一半对称（SQD-09、SQD-13）：旗、船、出生点都由场地定（Terrain.LoadZone）
                    r = Base(t.Name, t.Size);
                    r.LandformTerrain = true; r.MirroredGround = true;
                    break;
                case GroundKind.Walls:
                    // 平地，随机墙段
                    r = Base(t.Name, t.Size);
                    if (t.WallDensity >= 0f) r.WallDensity = t.WallDensity;
                    break;
                case GroundKind.Level:
                    // 关卡蓝图搭的房间（内部世界）
                    r = Base(t.Name, SolidLevels.Blueprint(t.Level).Size);
                    r.RobotLeashDist = r.Inner.GuardLeash;
                    r.Inner.Guards = SolidLevels.Blueprint(t.Level).Guards.Length; r.Inner.Cars = SolidLevels.Blueprint(t.Level).Cars.Length; r.Monsters = r.Inner.Guards + r.Inner.Cars;
                    r.Ceiling = r.ArenaSize;   // 关卡有多大就能上多高：八角笼的天花板（5.61 米）不适用（2026-12-12 做弹跳垫时发现人弹不过 5.61 米）
                    r.WallDensity = 0f;
                    r.SolidLevel = t.Level;
                    r.Inner.Enabled = true;
                    break;
                case GroundKind.Yard:
                    if (!t.Vehicles)
                    {
                        // 方块体试验场
                        r = Base(t.Name, t.Size);
                        r.WallDensity = 0f;
                        r.SolidLevel = SolidLevels.YardName;
                        break;
                    }
                    // 载具试验场：池塘、坡道、台阶，停着内置的载具，可以多停一辆登记过的（t.Vehicle）
                    r = Base(t.Name, t.Size);
                    r.LandformTerrain = true;
                    r.Landform = Landform.Yard; r.TerrainSeed = 1;
                    r.SolidLevel = SolidLevels.VehicleYardName;
                    r.WallDensity = 0f;
                    string[] builtIn = { "buggy", "crawler", "walker", "skimmer", "strider", "warbuggy" };
                    var names = new List<string>(builtIn); if (t.Vehicle != null) names.Add(t.Vehicle);
                    r.Yard.Enabled = true;
                    r.Yard.Units = new short[names.Count]; r.Yard.Parks = new Vec2[names.Count];
                    for (int k = 0; k < names.Count; k++)
                    {
                    r.Yard.Units[k] = (short)r.AddVehicleUnit(Sim.Vehicles.Blueprint(names[k]));   // 有机构的加两个单位（两种形态）
                    r.Yard.Parks[k] = k < builtIn.Length ? new Vec2(22f, 36f + 8f * k) : new Vec2(12f, 24f);   // 玩家搭的那辆停在出生点西南边的空地上（最长 16 米也放得下）
                    }
                    r.Monsters = r.Yard.Parks.Length;   // 停着的载具占敌人的位置（与内部世界的车同一种做法）
                    break;
                case GroundKind.Cage:
                    if (!t.InStation)
                    {
                        // 单独的一只八角笼（TPL-R03：要放到游轮比赛和团队副本；现在还没有哪个名字用它）
                        r = Base(t.Name, t.Size);
                        r.Octagon = true;
                        r.WallDensity = 0f;
                        r.TerrainTemplates = (string[])CageTemplates.Clone();
                        break;
                    }
                    // 空间站公共大厅里的那只八角笼：场地是整座空间站（圆筒），笼子在大厅中央
                    r = Base(t.Name, StationLayout.Circ);
                    r.Octagon = false; r.WallDensity = 0f;
                    r.ShellCirc = StationLayout.Circ; r.ShellWidth = StationLayout.Width;
                    r.Ceiling = StationLayout.Ceiling;
                    r.TerrainTemplates = new string[CageTemplates.Length];
                    for (int i = 0; i < CageTemplates.Length; i++) r.TerrainTemplates[i] = StationLayout.TemplateOf(CageTemplates[i]);
                    r.Materials = new string[0];   // 站里没有怪、不掉素材：素材表空着，每个快照里就不用带两排全是 0 的素材数（仓库里的素材以后在银行看，不走对局的快照）
                    r.StationCage = true; r.Trade = true;   // 空间站里能面对面交易（STN-R72.4；笼子里的人不行）
                    break;
                case GroundKind.ShellInside:
                    // 壳中斗：球的内壁
                    r = Base(t.Name, t.Size);
                    r.WallDensity = 0f;
                    r.ArenaSize = 128f;   // 球面摊开后的正方形边长（只是坐标范围，不是米）
                    r.SphereRadius = 35f;
                    r.Ceiling = 1000f;                         // 没有天花板：升过中心就到了对面
                    r.TerrainTemplates = new[] { "sphere" };
                    break;
                case GroundKind.MiniPlanet:
                    // 迷你星球：球的外面
                    r = Base(t.Name, t.Size);
                    r.WallDensity = 0f;
                    r.ArenaSize = 128f;
                    r.SphereRadius = 30f; r.SphereOuter = true;
                    r.Ceiling = 15f;
                    r.TerrainTemplates = new[] { "sphere" };
                    break;
                case GroundKind.Cylinder:
                    // 圆筒内壁
                    r = Base(t.Name, t.Size);
                    r.WallDensity = 0f;
                    r.ArenaSize = 60f;
                    r.ShellCirc = 60f; r.ShellWidth = 20f;
                    r.Ceiling = 1000f; // 没有天花板：升过轴心就到了对面
                    r.TerrainTemplates = new[] { "shell" };
                    break;
                default: throw new ArgumentException("template '" + t.Name + "': unknown ground " + t.Ground);
            }
            return r;
        }
        /// <summary>八角笼轮换的掩体模板（MAP-04）。</summary>
        static readonly string[] CageTemplates = { "staggered", "pillars", "ring" };

        // ---------------- 二 对抗 ----------------
        static void ContestStep(MatchRuleSet r, MatchTemplate t)
        {
            if (t.OpenJoin) r.DynamicJoin = true;   // 联网的玩法：座位开局是空的，玩家握手后入场
            // 产区对局这一套：主动 PvE（PVE-01 起，文明等级 MatchParams.CivLevel 大于 0 时开），和坐船来打的 PvP——
            // 产区 PvP（地主守、别的玩家乘船攻；第九十一节）、双船（对称地貌上两边都乘船、都没有堡垒；TPL-R124，第一百四十四、一百四十七节）
            bool shipPvp = ShipPvp(t), even = shipPvp && t.Ground != GroundKind.Zone;
            if (even)
            {
                if (t.Sides.Length != 2 || !t.Sides[0].Ship || !t.Sides[1].Ship) throw new ArgumentException("template '" + t.Name + "': PvP by ship away from a zone is two equal sides, each with its own transport ship");
                r.Pve.Enabled = true; r.Pve.Ship = true; r.Pve.ShipEachSide = true;
                r.Pve.Defenders = 0; r.Pve.Attackers = 1;                        // 没有攻守：只是 0 方、1 方在这一套里的叫法
                r.Pve.Fort.Layout = Forts.None; r.Pve.HasLandlord = false;       // 没有堡垒、不是谁的产区（打完没有产权变化，TPL-R125）
            }
            else if (t.Contest == ContestKind.Pve || shipPvp)
            {
                r.Pve.Enabled = true;
                for (int f = 0; f < t.Sides.Length; f++)
                {
                    var side = t.Sides[f];
                    if (side.Ship && side.Role == (shipPvp ? SideRole.Attack : SideRole.Defend)) { r.Pve.Ship = true; r.Pve.ShipFaction = f; }   // 船归带它来的那一方
                    if (shipPvp && side.Role == SideRole.Defend) r.Pve.Defenders = f;
                    if (shipPvp && side.Role == SideRole.Attack) r.Pve.Attackers = f;
                }
            }
            switch (t.Win)
            {
                case WinKind.Default: break;
                case WinKind.CageRounds:
                    // 八角笼那一套：分回合
                    r.RespawnSec = 10f;          // ARE-04
                    r.SafeInvulnSec = 30f;       // ARE-18
                    r.RoundSec = 180f;           // ARE-06
                    r.RoundsPerTerrain = 10;     // MAP-04
                    r.RemoveOnConsecutiveGolden = true; // ARE-21
                    break;
                case WinKind.None:
                    r.WinEvaluator = "none";   // 到终点不结束对局：后面的人还能接着到（ARC-R188）；离开靠玩家自己点按钮
                    r.PlayersRespawn = true; r.RespawnSec = r.Inner.RetrySec;
                    break;
            }
        }

        /// <summary>坐船来打的 PvP（接在产区对局那一套上）：有一方带着运输船、胜负不是八角笼回合也不是老的小队那一套。产区上是“地主守、别人乘船攻”，别处是双船。</summary>
        public static bool ShipPvp(MatchTemplate t)
        {
            if (t.Contest != ContestKind.Pvp || t.Win != WinKind.Default) return false;
            foreach (var side in t.Sides) if (side.Ship) return true;
            return false;
        }

        // ---------------- 三 双方 ----------------
        static void SidesStep(MatchRuleSet r, MatchTemplate t)
        {
            switch (t.Ground)
            {
                case GroundKind.ShellInside: case GroundKind.MiniPlanet:
                    FourTeams(r, t.SafeRadius);
                    return;
                case GroundKind.Cylinder:
                    r.Factions = new[]
                    {
                    new FactionSetup { Players = 4, Spawn = new Vec2(4f, 10f) },   // 红方：内壁上相对的两处
                    new FactionSetup { Players = 4, Spawn = new Vec2(34f, 10f) },  // 蓝方
                    };
                    r.Zones.Add(new ZoneVolume { Min = new Vec2(1f, 6f), Max = new Vec2(7f, 14f), Flags = ZoneFlags.SafeZone, Owner = 0 });
                    r.Zones.Add(new ZoneVolume { Min = new Vec2(31f, 6f), Max = new Vec2(37f, 14f), Flags = ZoneFlags.SafeZone, Owner = 1 });
                    return;
                case GroundKind.Cage:
                    if (!t.InStation)
                    {
                        r.Factions = new[] { new FactionSetup { Players = 4, Spawn = CageRed }, new FactionSetup { Players = 4, Spawn = CageBlue } };
                        foreach (var zv in CageSafeZones()) r.Zones.Add(zv);
                        return;
                    }
                    // 站里的人是访客；进笼子才分红蓝（笼子的两个入口、两片安全区搬到大厅里笼子的位置）
                    var at = StationLayout.CageMin;
                    r.Factions = new[]
                    {
                        new FactionSetup { Players = StationSeats, Spawn = StationLayout.Arrival },
                        new FactionSetup { Players = 0, Spawn = CageRed + at },
                        new FactionSetup { Players = 0, Spawn = CageBlue + at },
                    };
                    r.Hostile = new bool[r.FactionCount, r.FactionCount];
                    foreach (int f in new[] { StationLayout.Red, StationLayout.Blue })
                    {
                    r.Hostile[f, StationLayout.Red + StationLayout.Blue - f] = true;
                    r.Hostile[f, r.WildFaction] = r.Hostile[r.WildFaction, f] = true;
                    }
                    // 装备制造中心的试验区（TPL-R148、R150）：访客和里面的 3 台机器人、3 只首领互相打得到（只在试验区里算数，Simulation.StationTrial.cs）；访客之间仍然谁也伤不到谁
                    r.Hostile[StationLayout.Visitors, r.WildFaction] = r.Hostile[r.WildFaction, StationLayout.Visitors] = true;
                    PvpRobotUnits(r);
                    foreach (var z0 in CageSafeZones())
                    {
                        var zv = z0; zv.Min = zv.Min + at; zv.Max = zv.Max + at; zv.Owner = zv.Owner == 0 ? StationLayout.Red : StationLayout.Blue;
                        r.Zones.Add(zv);
                    }
                    return;
            }
            r.Factions = new FactionSetup[t.Sides.Length];
            for (int f = 0; f < t.Sides.Length; f++) r.Factions[f] = new FactionSetup { Players = t.Sides[f].Seats, HasPods = t.Sides[f].Pods, Spawn = t.Sides[f].Spawn };
        }
        /// <summary>八角笼的红方入口、蓝方入口，和两片安全区（笼子自己的坐标）。</summary>
        static readonly Vec2 CageRed = new Vec2(5f, 24f), CageBlue = new Vec2(43f, 24f);
        static ZoneVolume[] CageSafeZones()
        {
            return new[]
            {
                new ZoneVolume { Min = new Vec2(0f, 19f), Max = new Vec2(8f, 29f), Flags = ZoneFlags.SafeZone, Owner = 0 },
                new ZoneVolume { Min = new Vec2(40f, 19f), Max = new Vec2(48f, 29f), Flags = ZoneFlags.SafeZone, Owner = 1 },
            };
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

        // ---------------- 附加项 ----------------
        static void ExtrasStep(MatchRuleSet r, MatchTemplate t)
        {
            switch (t.Growth)
            {
                case GrowthKind.Off: r.Growth.Enabled = false; break;
                case GrowthKind.On: r.Growth.Enabled = true; break;   // 局内成长：肉鸽、副武器、素材（PVE-73 起）
                case GrowthKind.NoDrops:
                    // 有成长，但不掉元素、不带血瓶（内部关卡 ARC-R104；空间站的笼子里满级肉鸽）
                    r.Growth.Enabled = true; r.Growth.ElementDropChance = 0f; r.Growth.EliteElements = 0;
                    r.Growth.Flask.Charges = 0; r.Growth.Flask.DropChance = 0f; r.Growth.Flask.EliteDrops = 0;   // 血瓶不带进来：ARC-R104 只说了副武器和套装效果，血瓶没有规定，保持原样（没有）
                    break;
            }
            if (t.Infiltration.HasValue) r.Infiltration.Mode = t.Infiltration.Value;
            if (t.ShowsZoneKeeps) { r.Trade = true; r.ShowsZoneKeeps = true; }   // 游历里能面对面交易（STN-R72.4）   // 游历看得到停车场里的车、展示位上的模特（TPL-R43、R44、R50）
            if (t.ArriveByShip) r.ArriveByShip = true;   // 游历是坐运输船来的：落在港口、堡垒外面的空地或产区边上那片沼泽森林里，走回船边或港口才能走（STN-R33、R35）
            if (t.Ground == GroundKind.Zone && t.Contest == ContestKind.None) r.Pve.Enabled = false;   // 没有对局（给了文明等级就报错）；堡垒照样按 Pve.Fort 的尺寸放
        }

        // ---------------- 四 产区数据 ----------------
        static void ZoneStep(MatchRuleSet r, MatchTemplate t)
        {
            switch (t.Zone)
            {
                case ZoneSource.None: case ZoneSource.BuiltIn: return;
                case ZoneSource.LandingScene:
                    // 测试场景自带的地貌、种子、堡垒（STN-R44）
                    r.Landform = LandingScene.Ground; r.TerrainSeed = LandingScene.Seed;
                    r.Pve.Fort.Layout = Forts.RegisterZone(LandingScene.Fort(t.SceneFull), ZoneState.Rules(LandingScene.Ground, LandingScene.Seed));
                    if (!t.SceneFull) r.Pve.Fort.StartHealth = LandingScene.RuinHealth();
                    return;
                case ZoneSource.AirFortScene:
                    r.Pve.Fort.Layout = AirFortScene.Layout;
                    return;
                case ZoneSource.Planet:
                    // 星球上的某个产区（TPL-R06：星球 + 编号）：地貌、种子由它定
                    r.Landform = ColonyWorld.LandformOf(t.ZoneId); r.TerrainSeed = ColonyWorld.SeedOf(t.ZoneId);
                    if (t.Contest == ContestKind.Pve)
                    {
                        // 占领无主产区的那一局（STN-R51、R52）：没有地主，打完不自动再开。空地上没有堡垒；
                        // 立着土著堡垒的（TPL-R03、R55）：土著堡垒开局就在，它的零件排在布局最前面、归土著，玩家当场建的接在后面
                        r.Pve.HasLandlord = false; r.Pve.RematchAfterSec = 0f;
                        var native = ColonyWorld.IsNative(t.ZoneId) ? ColonyWorld.Fort(t.ZoneId) : null;
                        r.Pve.Fort.Layout = native == null ? Forts.None : Forts.RegisterZone(native, ZoneState.Rules(r.Landform, r.TerrainSeed));
                        r.Pve.Fort.NativeParts = native == null ? 0 : native.Parts.Length;
                        r.Pve.Timed = native == null;   // 有土著堡垒的：不限时，赢看土著堡垒拿没拿下、输看船（TPL-R55）
                        if (native == null) return;
                        r.Infiltration.Mode = InfiltrationMode.Infiltrate;   // 土著的建筑可以渗透（TPL-R04、R55）；关卡第四步才挂，现在只有测试开关“直接渗透成功”进得去
                        return;
                    }
                    // 游历：占位堡垒、土著堡垒的那几个立着堡垒，别的是空地
                    var fort = ColonyWorld.Fort(t.ZoneId);
                    r.Pve.Fort.Layout = fort == null ? Forts.None : Forts.RegisterZone(fort, ZoneState.Rules(r.Landform, r.TerrainSeed));
                    if (fort == null) r.Infiltration.Mode = InfiltrationMode.None;   // 空地：没有建筑，也就没有入口可进
                    return;
            }
        }
    }
}
