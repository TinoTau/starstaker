// 对局的入口（对局模版第四步，TPL-R01、R12）：玩家从哪个入口进（服务器房间的 mode=、启动参数 --arena 的词），就是选了哪一张模版。
// 入口 → 规则集的名字 → 模版（MatchTemplates.cs）→ 搭战场（Battlefield.cs）。服务器开房间只查这张表，不再自己写一长串“哪个 mode 对应哪个名字”。
// 一个入口能不能换产区数据（自己的产区、自己存的一座堡垒）、要不要调参文件，都从它的模版看，不另外记。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>入口的名字怎么来。</summary>
    public enum EntryName
    {
        /// <summary>固定的一个规则集。</summary>
        Fixed,
        /// <summary>玩家传上来的关卡：前缀加登记的名字。</summary>
        Level,
        /// <summary>载具试验场：可以多停一辆登记过的载具（前缀加登记的名字）。</summary>
        VehicleYard,
        /// <summary>星球上的某个产区的游历（星球 + 编号，TPL-R06）。</summary>
        PlanetVisit,
        /// <summary>占领星球上某个无主产区的那一局。</summary>
        PlanetClaim,
        /// <summary>建筑的内部房间：跟着外面那一局开，不是一张单独的模版。</summary>
        FortInner,
    }

    public sealed class MatchEntry
    {
        public string Key; public EntryName Name; public string RuleSet;
        /// <summary>能不能当服务器房间的 mode=（cylinder 只是启动参数的词）。</summary>
        public bool Room = true;

        /// <summary>这个入口的规则集的名字。level：登记过的关卡的名字；vehicle：登记过的载具的名字（没有是 null）；zone：星球上的产区。</summary>
        public string RuleSetFor(string level, string vehicle, ZoneId zone)
        {
            switch (Name)
            {
                case EntryName.Fixed: return RuleSet;
                case EntryName.Level: if (level == null) throw new ArgumentException("entry '" + Key + "' needs a level"); return MatchRuleSet.InnerLevelPrefix + level;
                case EntryName.VehicleYard: return vehicle == null ? RuleSet : MatchRuleSet.VehicleYardPrefix + vehicle;
                case EntryName.PlanetVisit: return ColonyWorld.RuleName(zone);
                case EntryName.PlanetClaim: return ColonyWorld.ClaimName(zone);
            }
            throw new ArgumentException("entry '" + Key + "' is opened from inside another match, not by name");
        }

        /// <summary>这个入口的模版（名字固定的入口才有；别的看 RuleSetFor 给出的名字）。</summary>
        public MatchTemplate Template { get { return Name == EntryName.Fixed || Name == EntryName.VehicleYard ? MatchRuleSet.TemplateOf(RuleSet) : null; } }
        /// <summary>产区数据能不能换（模版的产区数据是“内置的那一座”）：换成自己的产区（zone=mine）、自己存的一座堡垒（fort=）。</summary>
        public bool ZoneSwappable { get { var t = Template; return t != null && t.Ground == GroundKind.Zone && t.Zone == ZoneSource.BuiltIn; } }
        /// <summary>坐船来打的 PvP（产区 PvP、双船）：房间按对手档案补代打（foe=、ally=、party=、humans=），可以带自己造的机器人（robots=、kits=）。</summary>
        public bool ShipPvp { get { var t = Template; return t != null && MatchRuleSet.ShipPvp(t); } }
        /// <summary>是不是可以换产区数据的主动 PvE（调参文件对它生效；不是谁的产区时没有地主）。</summary>
        public bool ZonePve { get { return ZoneSwappable && Template.Contest == ContestKind.Pve; } }
    }

    public static class MatchEntries
    {
        static MatchEntry Fixed(string key, string ruleSet, bool room = true) { return new MatchEntry { Key = key, Name = EntryName.Fixed, RuleSet = ruleSet, Room = room }; }
        public static readonly MatchEntry[] All =
        {
            Fixed("station", StationLayout.Name),                 // 空间站（进游戏就在这）；八角笼在它的公共大厅里
            Fixed("shell", "shell-arena"),                        // 壳中斗
            Fixed("planet", "mini-planet"),                       // 迷你星球
            Fixed("cylinder", "cylinder-arena", false),           // 圆筒（只有启动参数能开，保留作对照）
            Fixed("pve", "pve-zone"),                             // 主动 PvE
            Fixed("pvp", "pvp-zone"),                             // 产区 PvP（测试期：对面是代打，side= 选攻守、foe= 选对手档案；第九十九节）
            Fixed("infiltration", "pve-infiltration-test"),       // 渗透测试
            Fixed("visit", "zone-visit"),                         // 游历（自己的产区、内置的那一座）
            Fixed("airfort", AirFortScene.RuleSet),               // 空中堡垒的演示场景（ARC-R434）
            Fixed("landruin", LandingScene.RuinRules),            // 运输船落点的两个测试场景（STN-R44）
            Fixed("landfull", LandingScene.FullRules),
            Fixed("squad", "pvp-squad"),                          // 战术小队：产区 PvP 那一套上的第三张表（第一百五十四、一百五十五节）
            Fixed("dualship", "pvp-dualship"),                    // 双船：产区 PvP 那一套上的第二张表（第一百四十七、一百四十八节）
            Fixed("solidyard", "solid-yard"),
            new MatchEntry { Key = "vehicleyard", Name = EntryName.VehicleYard, RuleSet = "vehicle-yard" },   // 载具试验场；vehicle= 多停一辆
            Fixed("innerside", "inner-side-test"), Fixed("innerpuzzle", "inner-puzzle-test"), Fixed("innerbox", "inner-box-test"),
            new MatchEntry { Key = "level", Name = EntryName.Level },            // 玩家传上来的关卡（ARC-R186）
            new MatchEntry { Key = "colony", Name = EntryName.PlanetVisit },     // 星球上某个产区的游历（STN-R45）
            new MatchEntry { Key = "claim", Name = EntryName.PlanetClaim },      // 占领无主产区的那一局（STN-R51）
            new MatchEntry { Key = "fortinner", Name = EntryName.FortInner },    // 建筑的内部房间
        };

        /// <summary>按词找入口；没有返回 null。</summary>
        public static MatchEntry Find(string key) { foreach (var e in All) if (e.Key == key) return e; return null; }
        /// <summary>服务器房间认的 mode= 的词，用逗号连起来（报错时列给人看）。</summary>
        public static string RoomKeys { get { var keys = new List<string>(); foreach (var e in All) if (e.Room) keys.Add(e.Key); return string.Join(", ", keys); } }
    }
}
