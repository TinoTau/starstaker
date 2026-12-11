// 记什么（TEL-08）：所有记录的种类与字段集中定义在这一个文件里。要加、要删字段或种类，只改这里。
// 存储是“公共字段 + 一段 JSON”，所以增删字段不需要改库结构；旧数据按它自己的 Schema 版本解读。
using System;
using System.Collections.Generic;

namespace StarStaker.Telemetry
{
    /// <summary>一条记录：种类 + 字段。字段的值只能是数字、文本、true/false。</summary>
    public sealed class Record
    {
        public string Kind;
        public long Account;                 // 账号编号；0：没有（机器人玩家、对局本身的汇总）
        public readonly Dictionary<string, object> Fields = new Dictionary<string, object>();
        public Record(string kind) { Kind = kind; }
        public Record Set(string field, object value) { Fields[field] = value; return this; }
    }

    /// <summary>每条记录都带的上下文（TEL-02）：当时跑的是哪一局、哪份参数。</summary>
    public sealed class RecordContext
    {
        public string GameVersion = "";
        public int Protocol;
        public string RuleSet = "";
        public string TuningId = "";         // 参数版本：规则集名字与数值覆盖表的指纹
        public string Tuning = "";           // 数值覆盖表原文（分号分隔）
        public string Group = "default";     // 分组对比（TEL-09）：这一局属于哪一组
        public string MatchId = "";          // 一局一个；对局之外的活动为空
    }

    public static class Schema
    {
        /// <summary>记录格式的版本。改了某个字段的含义（不是单纯增删）时加一。</summary>
        public const int Version = 1;

        public enum Source { Server, Client }

        public sealed class KindDef { public Source From; public string[] Fields; }

        static KindDef Server(params string[] fields) { return new KindDef { From = Source.Server, Fields = fields }; }
        static KindDef Client(params string[] fields) { return new KindDef { From = Source.Client, Fields = fields }; }

        /// <summary>
        /// 全部记录种类。Server：服务器自己从对局里记，客户端无法伪造；Client：对局之外的活动，由客户端上报（只用于统计，不用于结算）。
        /// 时间一律是秒；“_s”结尾的是开局后第几秒，-1 表示没有发生。
        /// </summary>
        public static readonly Dictionary<string, KindDef> Kinds = new Dictionary<string, KindDef>
        {
            // ---- 主动 PvE（V0.26.9）----
            { "pve.match", Server("landform", "civ", "party", "outcome", "seconds", "octants_lost", "fort_left_01", "monsters_killed", "elites_spawned", "elites_killed",
                                  "boss_spawn_s", "boss_first_hit_s", "boss_dead_s", "boss_left_01", "bosses", "parts_broken", "parts_severed", "pods_landed", "robots_lost", "beacons",
                                  "animals_appeared", "animals_captured", "displaced_players", "displaced_others", "player_deaths") },
            { "pve.octant", Server("octant", "second") },
            { "pve.part", Server("unit", "part", "stage", "second", "weapon") },          // 首领的部位被破坏、被斩断：哪个部位、第几秒、谁的什么武器（账号在公共字段里）
            { "pve.zone_event", Server("event", "stage", "second") },
            { "pve.boss_health", Server("second", "left_01") },                           // 首领血量曲线：每 BossSampleSec 一个点
            // ---- 捕获能源动物 ----
            { "animal", Server("grade", "result", "seconds") },                           // result：captured、left；seconds：从出现到有结果
            // ---- 每名玩家在一局（PvE）或一个回合（PvP）里的表现 ----
            { "match.player", Server("mode", "unit", "seconds", "kills", "deaths", "damage_dealt", "damage_taken", "hits", "staggers_taken", "won", "left") }, // left：中途离开（自己退出，或连续金边被请出场），记录写在离开的那一刻
            // ---- 装备词条与套装效果的表现（EQP-26；只在开了成长线的对局里有）----
            // 每名玩家一条：穿了什么（六种属性各几级、副武器、A 套 B 套各几件、整身装备的文本写法）与这一局的战果。按属性等级、按套装件数分组比较战果用它。
            // loadout 为空表示什么都没穿。regenerated：自动恢复的护盾总量；secondary_uses：副武器用了几次。
            // six_shrink、six_images、six_duel、six_mark：肉鸽 6 级的四个效果各触发了几次（缩小、残影、死斗、标靶的派生弹道）；headshots：爆头次数。
            // cross_trait：特性项链上的交叉特性编号（规则库编号减 9；-1 没有或没生效）；cross_uses：触发了几次；cross_dealt：因它多造成的伤害。
            // flask_uses、flask_healed、flask_left：血瓶喝了几口、一共回了多少护盾、结束时还剩几次（EQP-33）。
            { "match.loadout", Server("mode", "unit", "secondary", "set_a", "set_b", "loadout", "attr_speed", "attr_shield", "attr_regen", "attr_charge_speed", "attr_charge_count", "attr_flight",
                                      "rog_range", "rog_speed", "rog_track", "seconds", "kills", "deaths", "damage_dealt", "damage_taken", "regenerated", "secondary_uses", "cross_trait", "cross_uses", "cross_dealt", "six_shrink", "six_images", "six_duel", "six_mark", "headshots", "flask_uses", "flask_healed", "flask_left", "won") },
            // 每名玩家身上生效的每个套装效果一条：effect 是套装表里的名字（如 mine-A4）。uses：带着它的实体放出了几个；damage_dealt、damage_blocked：这些实体造成、挡下的伤害；
            // special 每个效果含义不同，measure 写明它数的是什么（空：这个效果没有专门的量）。
            { "match.set_effect", Server("mode", "unit", "secondary", "set_a", "set_b", "effect", "uses", "damage_dealt", "damage_blocked", "special", "measure") },
            // ---- 掉落与拾取（PVE-128、EQP-60、EQP-65；只在开了成长线的对局里有）----
            // kind：material、gear；item：素材的名字，或装备的文本写法；rarity：稀有程度 0 到 3（光柱按它分）。
            // loot.drop：地上多了一份。source：monster（打死怪物掉的）、part（首领的部位掉的）、player（玩家扔的，账号在公共字段里；count 素材整堆扔时不记）。
            // loot.pickup：被谁捡走（账号在公共字段里），count 是这一堆的份数。loot.refused：捡不起来或扔不下去，reason：PackFull（背包满了）、GroundFull（地上放满了）。
            // loot.held：对局结束（或中途离开）时这名玩家背包里的每一样各多少：素材，和这一局捡到的装备。
            // loot.settled：对局结束时地上没捡的去了哪里。result：landlord（守方胜，送进地主的仓库）、vanished（守方没赢，消失）。
            { "loot.drop", Server("kind", "item", "rarity", "count", "source", "second") },
            { "loot.pickup", Server("kind", "item", "rarity", "count", "second") },
            { "loot.refused", Server("kind", "reason", "second") },
            { "loot.held", Server("mode", "kind", "item", "rarity", "count") },
            { "loot.settled", Server("result", "gear", "materials", "materials_lost", "second") },
            // ---- PvP ----
            { "pvp.round", Server("round", "seconds", "players", "kills") },
            // 战术小队（SQD）：一局一条；运输船的耐久曲线每 ShipSampleSec 每方一个点；进入决战的时刻
            { "squad.match", Server("winner", "reason", "seconds", "showdown", "ship_left_01_0", "ship_left_01_1", "flag_s_0", "flag_s_1", "kills_0", "kills_1", "robots_lost_0", "robots_lost_1", "items_earned_0", "items_earned_1") },
            { "squad.ship_health", Server("side", "second", "left_01") },
            { "squad.showdown", Server("second") },
            // ---- 对局之外（客户端上报，TEL-10）----
            { "activity.zone", Client("landform", "seconds", "cells_visited", "blocked", "fell_in_water", "falls") },      // 游历产区；cells_visited：32×32 格里到过的格子，文本
            { "activity.flight", Client("from", "to", "distance", "seconds", "fast_travel", "interrupted", "map_opens") }, // 飞船的一段航程
            { "activity.minigame", Client("venue", "seconds", "won", "streak") },                                         // 居民区的小游戏
            { "scene", Client("scene", "seconds") },                                                                      // 在某个场景里待了多久
            { "client.perf", Client("platform", "fps_p50", "fps_p05", "disconnects", "crashes") },
        };

        /// <summary>检查一条记录：种类是否存在、来源是否相符、字段是否都在定义里、值的类型是否允许。有问题返回原因，没有返回 null。</summary>
        public static string Check(Record r, Source from)
        {
            KindDef def;
            if (r.Kind == null || !Kinds.TryGetValue(r.Kind, out def)) return "unknown record kind '" + r.Kind + "'";
            if (def.From != from) return "record kind '" + r.Kind + "' is written by the " + def.From.ToString().ToLowerInvariant() + ", not the " + from.ToString().ToLowerInvariant();
            foreach (var kv in r.Fields)
            {
                if (Array.IndexOf(def.Fields, kv.Key) < 0) return "record kind '" + r.Kind + "' has no field '" + kv.Key + "'";
                object v = kv.Value;
                if (!(v is string || v is bool || v is int || v is long || v is float || v is double)) return "field '" + kv.Key + "' of '" + r.Kind + "' is neither a number, a text nor true/false";
                if (v is string && ((string)v).Length > 4096) return "field '" + kv.Key + "' of '" + r.Kind + "' is longer than 4096 characters";
                if ((v is float && (float.IsNaN((float)v) || float.IsInfinity((float)v))) || (v is double && (double.IsNaN((double)v) || double.IsInfinity((double)v)))) return "field '" + kv.Key + "' of '" + r.Kind + "' is not a finite number";
            }
            return null;
        }
    }
}
