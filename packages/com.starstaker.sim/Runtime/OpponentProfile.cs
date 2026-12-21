// 对手档案（TPL-R77“增加模拟玩家的对手工具，分别具有不同的肉鸽等级和装备，用来平衡和测试”；设计文档 V0.27.6 第九十节、第九十五节）：
// 一张表，每一行是一个假想的玩家——主武器、肉鸽等级、一身装备、打法。自动对局工具、Unity 里的对手、以后的陪练用的是这同一张表（TDD-05 A6、A7：AI 是虚拟玩家，配装是数据）。
// 表里的内容都是占位（TPL-R79 确认），跑出数据以后再调。
// 用法：OpponentProfiles.Find(名字) → Dress（给这个席位穿上、定下他的肉鸽起始等级）→ Style（代打的打法）。
using System;

namespace StarStaker.Sim
{
    public sealed class OpponentProfile
    {
        public string Name, NameZh;
        /// <summary>主武器三项（范围、速度、追踪）各几级；副武器三项都是几级。</summary>
        public int[] Main = { 0, 0, 0 }; public int Sec;
        /// <summary>固定用哪种主武器（玩家的单位编号）；-1 是由对局给（五种都可以配）。</summary>
        public int Weapon = -1;
        /// <summary>带哪种副武器（SecondaryKind 的数值）；-1 不带；AnySecondary 是按随机数挑一种。</summary>
        public int Secondary = -1;
        public const int AnySecondary = -2;
        /// <summary>那种副武器的套装穿几件（0、2、4）、A 套还是 B 套（0、1；AnySide 是随机）、戴不戴与主武器相符的特性项链。</summary>
        public int SetPieces; public int SetSide = AnySide; public bool Necklace;
        public const int AnySide = -1;
        // ---- 打法（代打的设置里和默认值不一样的那几项）----
        public float ReactionSec = 0.2f, AimErrorRad = 0.05f, DodgeBelowShield = 0.4f;
        /// <summary>专打目标（船、外墙），对方的人离得很近才还手（DSH-08 里“偷家”的打法）。</summary>
        public bool ObjectiveOnly;
        /// <summary>带几台强化机器人、每台带几个修理包（老手、满配带，量“强化机器人是不是大威胁”用；别的不带）。</summary>
        public int EnhancedRobots, RobotKits;

        /// <summary>这一档的打法：在 from 这份代打设置上改掉反应、瞄准、闪避、专打目标这几项（别的照 from）。</summary>
        public BotDifficulty Style(BotDifficulty from)
        {
            var d = (BotDifficulty)from.Clone();
            d.ReactionSec = ReactionSec; d.AimErrorRad = AimErrorRad; d.DodgeBelowShield = DodgeBelowShield; d.ZoneObjectiveOnly = ObjectiveOnly;
            return d;
        }
    }

    public static class OpponentProfiles
    {
        const int Smoke = (int)SecondaryKind.Smoke;
        /// <summary>占位的六档（第九十节的表）。</summary>
        public static readonly OpponentProfile[] All =
        {
            // 新手：只带武器自带的那 1 级，没有副武器和防具；反应慢、瞄不准、不闪避
            new OpponentProfile { Name = "novice", NameZh = "新手", ReactionSec = 0.6f, AimErrorRad = 0.2f, DodgeBelowShield = 0f },
            new OpponentProfile { Name = "beginner", NameZh = "入门", Main = new[] { 2, 2, 2 }, Sec = 1, Secondary = OpponentProfile.AnySecondary },
            new OpponentProfile { Name = "skilled", NameZh = "熟练", Main = new[] { 4, 4, 4 }, Sec = 3, Secondary = OpponentProfile.AnySecondary, SetPieces = 2 },
            // 老手、满配：反应快、会闪避
            new OpponentProfile { Name = "veteran", NameZh = "老手", EnhancedRobots = 10, RobotKits = 1, Main = new[] { 4, 4, 4 }, Sec = 5, Secondary = OpponentProfile.AnySecondary, SetPieces = 4, Necklace = true, ReactionSec = 0.1f, AimErrorRad = 0.02f, DodgeBelowShield = 0.6f },
            new OpponentProfile { Name = "maxed", NameZh = "满配", EnhancedRobots = 20, RobotKits = 1, Main = new[] { 6, 6, 6 }, Sec = 5, Secondary = OpponentProfile.AnySecondary, SetPieces = 4, Necklace = true, ReactionSec = 0.1f, AimErrorRad = 0.02f, DodgeBelowShield = 0.6f },
            // 偷家（DSH-08：“烟雾弹套装B四件套+攻速6榴弹炮”）：专打船或外墙
            new OpponentProfile { Name = "raider", NameZh = "偷家", Main = new[] { 0, 6, 0 }, Sec = 5, Weapon = MatchRuleSet.UnitGrenade, Secondary = Smoke, SetPieces = 4, SetSide = 1, ObjectiveOnly = true },
        };

        /// <summary>这一档的代打带进产区 PvP 的机器人名单：EnhancedRobots 台强化机器人，强化、肉鸽维度、主武器（身板跟着武器）照 RobotForge 随机（同一个种子同一份）。</summary>
        public static ForgedRobot[] Roster(OpponentProfile p, int seed)
        {
            var rng = new Rng(seed ^ 0x52535452); var list = new ForgedRobot[p.EnhancedRobots];
            for (int k = 0; k < list.Length; k++) { list[k] = new ForgedRobot { Id = -1 - k, Kits = p.RobotKits }; RobotForge.RollEnhance(list[k], rng); }
            return list;
        }

        /// <summary>按名字找一档；没有这个名字报错（列出有哪些）。</summary>
        public static OpponentProfile Find(string name)
        {
            foreach (var p in All) if (p.Name == name) return p;
            var names = new string[All.Length]; for (int k = 0; k < names.Length; k++) names[k] = All[k].Name;
            throw new ArgumentException("opponent profile '" + name + "' is not one of " + string.Join(", ", names));
        }

        /// <summary>这一档拿 unit 这种主武器时的一身（档案自己定了主武器的用它定的）。pick：要随机的地方（哪种副武器、A 套 B 套、套装从哪一件起、哪条项链）从它取。</summary>
        public static Loadout Outfit(OpponentProfile p, MatchRuleSet rules, int unit, Rng pick)
        {
            if (p.Weapon >= 0) unit = p.Weapon;
            int kinds = (int)SecondaryKind.Station + 1;
            int secondary = p.Secondary == OpponentProfile.AnySecondary ? pick.Range(0, kinds) : p.Secondary;
            int side = p.SetSide == OpponentProfile.AnySide ? pick.Range(0, 2) : p.SetSide;
            return rules.Equip.BotOutfit(unit, secondary, side, pick.Range(0, 5), pick.Range(0, 20), p.SetPieces, p.Necklace);
        }

        /// <summary>
        /// 让场上的玩家 entity 成为这一档：穿上这一身（Simulation.Wear，主武器跟着换），定下他这个席位的肉鸽起始等级（Simulation.SetSeatLevels）。
        /// 返回他穿的那一身。入场以后、开打以前调。
        /// </summary>
        public static Loadout Dress(Simulation sim, int entity, OpponentProfile p, int unit, Rng pick)
        {
            var outfit = Outfit(p, sim.Rules, unit, pick);
            sim.SetSeatLevels(entity, p.Main, p.Sec);
            sim.Wear(entity, Loadout.Parse(outfit.ToString()));
            return outfit;
        }
    }

    public sealed partial class Simulation
    {
        byte[][] seatMain; byte[] seatSec;   // 每个席位各自的肉鸽起始等级（没定过是 0）

        /// <summary>
        /// 定下这名玩家（这个席位）的肉鸽起始等级：主武器三项各几级、副武器三项都是几级（对手档案用；原来只有整局一个数 Growth.StartMainLevel、StartSecLevel）。
        /// 和整局的那个数、武器自带的等级取大的；已经升得比它高的不降。这个人走了席位上的就清掉（ForgetSeatLevels）。
        /// </summary>
        public void SetSeatLevels(int player, int[] main, int sec)
        {
            int q = (uint)player < (uint)SlotOf.Length ? SlotOf[player] : -1;
            if (RogMain == null || q < 0) throw new InvalidOperationException("SetSeatLevels needs a player in a match with the growth line on");
            var g = Rules.Growth;
            if (main == null || main.Length != Rog.Dims) throw new ArgumentException("a seat's main-weapon levels are " + Rog.Dims + " numbers (range, speed, track)");
            if (sec < 0 || sec > g.SecMax) throw new ArgumentException("a seat's secondary level " + sec + " is outside 0 to " + g.SecMax);
            if (seatMain == null) { seatMain = new byte[SlotEntity.Length][]; seatSec = new byte[SlotEntity.Length]; for (int k = 0; k < seatMain.Length; k++) seatMain[k] = new byte[Rog.Dims]; }
            for (int d = 0; d < Rog.Dims; d++)
            {
                if (main[d] < 0 || main[d] > g.MainMax) throw new ArgumentException("a seat's " + Rog.Names[d] + " level " + main[d] + " is outside 0 to " + g.MainMax);
                seatMain[q][d] = (byte)main[d]; seatSec[q] = (byte)sec;
                RogMain[q][d] = Math.Max(RogMain[q][d], (byte)main[d]); RogSec[q][d] = Math.Max(RogSec[q][d], (byte)sec);
            }
        }

        /// <summary>这个席位换人了：它的起始等级回到没定过（0）。</summary>
        void ForgetSeatLevels(int q) { if (seatMain == null) return; Array.Clear(seatMain[q], 0, Rog.Dims); seatSec[q] = 0; }

        /// <summary>这个席位主武器第 d 项的起始等级：整局的（Growth.Start…）和这个席位自己的，取大的。穿装备时（Wear）和武器自带的等级再取大的。</summary>
        int SeatStartMain(int q, int d)
        {
            var g = Rules.Growth;
            int one = d == Rog.Range ? g.StartRange : d == Rog.Speed ? g.StartSpeed : g.StartTrack;
            return Math.Max(Math.Max(g.StartMainLevel, one), seatMain != null ? seatMain[q][d] : 0);
        }
    }
}
