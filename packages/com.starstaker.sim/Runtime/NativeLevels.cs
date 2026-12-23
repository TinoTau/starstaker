// 土著堡垒的每一栋挂哪一关（STN-R149）。正式的关卡由用户自己搭（ARC-R197），在拼装台搭好、通关、上传以后标成“给土著堡垒用”就进池子（服务器 LevelStore）；
// 池子不够时用内置的测试关补（TPL-R55“先用内置测试关占位”）。外墙挂横版、设施挂箱庭（ARC-R14），指挥室不挂（ARC-R354）。
// 产区里立着的那一座（ColonyWorld.Fort）两边都照内置的挂，是占位；真进去的时候由服务器照池子换（它才知道池子里有什么），关卡的内容随握手发给客户端（Proto.SLevel）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public static class NativeLevels
    {
        static readonly string[] sides = SolidLevels.Hangable(true, null).ToArray(), boxes = SolidLevels.Hangable(false, null).ToArray();
        /// <summary>内置的占位关：横版的、箱庭的。</summary>
        public static string[] BuiltIn(bool side) { return side ? sides : boxes; }

        /// <summary>
        /// 这一号产区里，同一类建筑（外墙，或者设施）的第 nth 栋挂哪一关。同一号每次一样；先用池子里正式的，不够再用内置的，都用过一遍才重复。
        /// formal：池子里这一类的正式关卡（先后不影响挑中哪个）。
        /// </summary>
        public static string Pick(ZoneId zone, bool side, int nth, IEnumerable<string> formal)
        {
            var order = new List<string>(formal ?? new string[0]); order.Sort(string.CompareOrdinal);
            Shuffle(order, 0, zone, side);
            int own = order.Count; order.AddRange(BuiltIn(side)); Shuffle(order, own, zone, side);
            return order[nth % order.Count];
        }

        static void Shuffle(List<string> list, int from, ZoneId zone, bool side)
        {
            var rng = new Rng(zone.Planet * 7919 + zone.Number * 2 + (side ? 1 : 0) + 1);
            for (int k = list.Count - 1; k > from; k--) { int j = rng.Range(from, k + 1); string t = list[k]; list[k] = list[j]; list[j] = t; }
        }

        /// <summary>一座堡垒的每一栋挂哪一关（按栋的编号）；不挂的是 null：指挥室，和 natives 块零件以后的（玩家当场建的接在后面）。</summary>
        public static string[] For(ZoneId zone, Baked fort, int nativeParts, IEnumerable<string> formalSides, IEnumerable<string> formalBoxes)
        {
            var levels = new string[fort.Units.Length]; int walls = 0, facilities = 0;
            for (int b = 0; b < levels.Length; b++)
            {
                var u = fort.Units[b];
                if (u.IsCommand || u.Solids[0] >= nativeParts) continue;
                bool side = u.Class == PartClass.Wall;
                levels[b] = Pick(zone, side, side ? walls++ : facilities++, side ? formalSides : formalBoxes);
            }
            return levels;
        }

        /// <summary>把 levels（按栋的编号）换到蓝图上：原来挂着关卡的那几栋，换成这一局里真的那一关（占下来以后“保留原有样貌”，TPL-R04）。没有的那几栋不动。</summary>
        public static Blueprint Rehung(Blueprint bp, string[] levels)
        {
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f)); var inner = (BuildingLevel[])bp.Inner.Clone();
            for (int k = 0; k < inner.Length; k++) { int b = baked.UnitOfSolid[inner[k].Part]; if ((uint)b < (uint)levels.Length && levels[b] != null) inner[k].Level = levels[b]; }
            return new Blueprint { Name = bp.Name, Version = bp.Version, Parts = bp.Parts, Inner = inner, Furniture = bp.Furniture };
        }

        /// <summary>这一关能不能给土著堡垒用：守卫都是土著（ARC-R108）。能用返回 null，不能用是原因。</summary>
        public static string Problem(LevelBlueprint level)
        {
            foreach (var g in level.Guards) if (g.Kind == GuardKind.Melee || g.Kind == GuardKind.Ranged) return "the guards of a native fortress are natives, but this level has a robot guard (" + GuardKinds.Names[(int)g.Kind] + ")";
            return null;
        }
    }
}
