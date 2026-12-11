// 蓝图与定型（统一架构 A2 的第一步，ARC-01、ARC-03）：堡垒、载具、内部关卡共用的数据与“搭建时自由、运行时定型”的那一步（BLD-08）。
// 这里只有数据、存取、定型出方块体与建筑单位；功能设施、机关图是后面的事（A3、A4）。现有的 PvE 堡垒还没有换过来（A2 的下一步）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    /// <summary>零件属于哪一类建筑（ARC-R14、R15）：外墙类的内部世界是横版，功能设施类的是箱庭；两类粘在一起也分属不同的建筑单位。</summary>
    public enum PartClass { Wall = 0, Facility = 1 }

    /// <summary>
    /// 功能设施是哪一种（统一架构 A3）。None：没有功能（外墙都是 None；功能设施类里的 None 只是一栋占地方的建筑，测试用）。
    /// 零件目录还没有审定（BLD-21）：这里只有已经有玩法的两种，目录定了再加。
    /// </summary>
    public enum FacilityKind { None = 0, Energy = 1, Workshop = 2 }

    /// <summary>
    /// 蓝图里的一个零件：一个长方体的位置（相对蓝图的原点）、半边长、三个转角（度；含义同 Solid.Turned）。
    /// 零件目录还没有审定（BLD-21），所以尺寸直接写在零件上，没有“种类编号”；目录定了之后这里换成种类加配置。
    /// Group：不小于 0 时，同一个编号的零件直接算一栋建筑（内置蓝图用）；-1 时按“连成一体”来分（玩家搭的，BLD-18）。
    /// </summary>
    public struct BlueprintPart
    {
        public Vec3 Pos, Half; public float Yaw, Pitch, Roll; public PartClass Class; public int Group;
        public FacilityKind Kind;   // 只对功能设施类有意义
    }

    public sealed class Blueprint
    {
        public string Name = ""; public int Version = 1;
        public BlueprintPart[] Parts = new BlueprintPart[0];

        // ---- 存取（BLD-07：蓝图保存形状布局与配置）。一行一个零件，数字用不带地区格式的写法；同一份蓝图在任何机器上存出来逐字相同 ----
        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("blueprint ").Append(Name).Append(' ').Append(Version.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var p in Parts)
            {
                sb.Append("part ").Append(KindWord(p)).Append(' ').Append(p.Group.ToString(CultureInfo.InvariantCulture));
                foreach (float v in new[] { p.Pos.X, p.Pos.Y, p.Pos.Z, p.Half.X, p.Half.Y, p.Half.Z, p.Yaw, p.Pitch, p.Roll }) sb.Append(' ').Append(v.ToString("R", CultureInfo.InvariantCulture));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        // 存档里零件的种类写成一个词：wall（外墙）、facility（没有功能的设施）、energy（能源设施）、workshop（机器人车间）
        static readonly string[] kindWords = { "facility", "energy", "workshop" };
        static string KindWord(BlueprintPart p)
        {
            if (p.Class == PartClass.Wall)
            {
                if (p.Kind != FacilityKind.None) throw new InvalidOperationException("a wall part cannot be a " + p.Kind + " facility");
                return "wall";
            }
            return kindWords[(int)p.Kind];
        }

        public static Blueprint Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var bp = new Blueprint(); var parts = new List<BlueprintPart>(); bool head = false; int line = 0;
            foreach (string raw in text.Split('\n'))
            {
                line++;
                string s = raw.Trim();
                if (s.Length == 0) continue;
                string[] w = s.Split(' ');
                if (w[0] == "blueprint")
                {
                    if (head || w.Length != 3) throw new FormatException("line " + line + ": expected one 'blueprint <name> <version>' line, got '" + s + "'");
                    bp.Name = w[1]; bp.Version = int.Parse(w[2], CultureInfo.InvariantCulture); head = true;
                }
                else if (w[0] == "part")
                {
                    if (!head) throw new FormatException("line " + line + ": a part before the 'blueprint' line");
                    if (w.Length != 12) throw new FormatException("line " + line + ": a part needs class, group and 9 numbers, got " + (w.Length - 1) + " fields");
                    int kind = Array.IndexOf(kindWords, w[1]);
                    if (w[1] != "wall" && kind < 0) throw new FormatException("line " + line + ": part class '" + w[1] + "' is not wall, facility, energy or workshop");
                    var f = new float[9];
                    for (int k = 0; k < 9; k++) f[k] = float.Parse(w[3 + k], CultureInfo.InvariantCulture);
                    parts.Add(new BlueprintPart { Class = w[1] == "wall" ? PartClass.Wall : PartClass.Facility, Kind = kind > 0 ? (FacilityKind)kind : FacilityKind.None, Group = int.Parse(w[2], CultureInfo.InvariantCulture),
                        Pos = new Vec3(f[0], f[1], f[2]), Half = new Vec3(f[3], f[4], f[5]), Yaw = f[6], Pitch = f[7], Roll = f[8] });
                }
                else throw new FormatException("line " + line + ": unknown entry '" + w[0] + "'");
            }
            if (!head) throw new FormatException("the text has no 'blueprint' line");
            bp.Parts = parts.ToArray();
            return bp;
        }
    }

    /// <summary>
    /// 定型后的一栋建筑单位（ARC-R02、R06、R15）：一组方块体，一个伤害判定单位，可以绑定一份内部关卡（外墙类是横版、功能设施类是箱庭）。
    /// </summary>
    public sealed class BuildingUnit
    {
        public PartClass Class;
        public FacilityKind Kind;   // 功能设施是哪一种；外墙是 None
        public int[] Solids;        // 这栋建筑的方块体在 Baked.Solids 里的下标
        public Vec3 Min, Max;       // 外包范围
    }

    /// <summary>一份蓝图定型的结果：全部方块体（外部是任意朝向的，ARC-R01）、分成的建筑单位、每块方块体属于哪一栋。</summary>
    public sealed class Baked
    {
        public SolidSet Solids; public BuildingUnit[] Units; public int[] UnitOfSolid;
    }

    public static class Bake
    {
        /// <summary>两块零件离得不超过这么远就算粘在一起（米）。几何上的容差：粘合时两个面贴着，数值上会差一点。</summary>
        public const float GlueTolerance = 0.02f;

        /// <summary>
        /// 把蓝图摆到 origin 处定型：每个零件一块方块体；外墙按“连成一体”分成一栋一栋（BLD-18、ARC-R39），功能设施每个自己一栋，
        /// 外墙与设施粘在一起也分属不同的建筑（ARC-R15）；零件指定了 Group 的按 Group 分。服务器与客户端用同一段代码，结果逐位相同。蓝图不合规矩（没有零件、尺寸不是正数）直接报错。
        /// </summary>
        public static Baked Run(Blueprint bp, Vec3 origin)
        {
            if (bp == null) throw new ArgumentNullException("bp");
            int n = bp.Parts.Length;
            if (n == 0) throw new ArgumentException("blueprint '" + bp.Name + "' has no parts");
            var solids = new Solid[n];
            for (int i = 0; i < n; i++)
            {
                var p = bp.Parts[i];
                if (p.Group < -1) throw new ArgumentException("blueprint '" + bp.Name + "': part " + i + " has group " + p.Group + " (use -1 for 'whatever it is glued to')");
                solids[i] = Solid.Turned(origin + p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll);
            }
            // 并查集：同一类的两块，指定了同一个 Group，或者都没有指定、是外墙、而且贴在一起，就是同一栋。
            // 功能设施不按“贴在一起”合并：每个设施自己一栋、各有各的内部空间（ARC-R39）；一座设施由几块零件拼成时用 Group 把它们写成一组
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    var a = bp.Parts[i]; var b = bp.Parts[j];
                    if (a.Class != b.Class) continue;
                    if (a.Group >= 0 && a.Group == b.Group && a.Kind != b.Kind) throw new ArgumentException("blueprint '" + bp.Name + "': parts " + i + " and " + j + " are one building (group " + a.Group + ") but of different kinds (" + a.Kind + ", " + b.Kind + ")");
                    bool same = a.Group >= 0 || b.Group >= 0 ? a.Group == b.Group : a.Class == PartClass.Wall && solids[i].Touches(solids[j], GlueTolerance);
                    if (same) parent[Find(parent, i)] = Find(parent, j);
                }
            // 建筑单位的编号按它里面最靠前的零件排：与零件在蓝图里的次序一一对应，不依赖并查集内部的形状
            var unitOfRoot = new Dictionary<int, int>(); var members = new List<List<int>>(); var unitOf = new int[n];
            for (int i = 0; i < n; i++)
            {
                int root = Find(parent, i), u;
                if (!unitOfRoot.TryGetValue(root, out u)) { u = members.Count; unitOfRoot[root] = u; members.Add(new List<int>()); }
                members[u].Add(i); unitOf[i] = u;
            }
            var units = new BuildingUnit[members.Count];
            for (int u = 0; u < units.Length; u++)
            {
                var m = members[u];
                Vec3 lo = solids[m[0]].Min, hi = solids[m[0]].Max;
                foreach (int i in m)
                {
                    lo = new Vec3(Math.Min(lo.X, solids[i].Min.X), Math.Min(lo.Y, solids[i].Min.Y), Math.Min(lo.Z, solids[i].Min.Z));
                    hi = new Vec3(Math.Max(hi.X, solids[i].Max.X), Math.Max(hi.Y, solids[i].Max.Y), Math.Max(hi.Z, solids[i].Max.Z));
                }
                units[u] = new BuildingUnit { Class = bp.Parts[m[0]].Class, Kind = bp.Parts[m[0]].Kind, Solids = m.ToArray(), Min = lo, Max = hi };
            }
            return new Baked { Solids = new SolidSet(solids), Units = units, UnitOfSolid = unitOf };
        }

        static int Find(int[] parent, int i) { while (parent[i] != i) { parent[i] = parent[parent[i]]; i = parent[i]; } return i; }
    }

    /// <summary>建筑单位的耐久与破损（ARC-R40、R41、R44；用户 2026-12-12 00:22）。</summary>
    public static class BuildingHealth
    {
        /// <summary>
        /// 每栋建筑的耐久：堡垒的总耐久除以建筑的总数，平均分（“玩家在产区里的建筑越多，每个围墙的血量就越低”）。
        /// 总数是外墙与功能设施合在一起数的（Claude 的读法，待确认）。
        /// </summary>
        public static float PerBuilding(float fortTotal, int buildings)
        {
            if (buildings <= 0) throw new ArgumentException("a fortress needs at least one building to share its health, got " + buildings);
            if (fortTotal <= 0f) throw new ArgumentException("the fortress health must be positive, got " + fortTotal);
            return fortTotal / buildings;
        }

        /// <summary>破损的四个阶段各在剩余耐久的多少以下（“打到 75% 50% 25% 不同程度露出内部结构”）；0 是完全摧毁，变成地基废墟。</summary>
        public static readonly float[] RevealBelow = { 0.75f, 0.5f, 0.25f };

        /// <summary>
        /// 剩余耐久（0 到 1）对应的破损阶段：0 完好；1、2、3 依次露出更多内部（内部世界的贴图）；4 完全摧毁，只剩地基废墟——
        /// 这时它不再挡路、内部世界不能再进（ARC-R03）、里面的功能停摆（ARC-R09）。
        /// </summary>
        public static int Stage(float health01)
        {
            if (health01 <= 0f) return 4;
            int stage = 0;
            for (int k = 0; k < RevealBelow.Length; k++) if (health01 <= RevealBelow[k]) stage = k + 1;
            return stage;
        }
    }

    /// <summary>内置蓝图。</summary>
    public static class Blueprints
    {
        /// <summary>
        /// 现有 PvE 堡垒的那圈方墙（PVE-07、08）写成蓝图：四面墙，每面正中留一个门，所以是八段；原点在围墙的中心、墙脚的高度。
        /// 不指定分组，按“连在一起就算一栋”来分（ARC-R39）：四个门把围墙断成四个拐角，所以定型出来是四栋外墙，各有各的耐久与内部空间。
        /// 尺寸取自 FortRules，与 Terrain.PlaceFortress 写进格子的墙占的是同一片地方（测试逐点比过）。
        /// </summary>
        /// <summary>规则集选的那座堡垒（FortRules.Layout）。服务器、客户端、数建筑数的地方都只走这一个入口。</summary>
        public static Blueprint Fort(FortRules f)
        {
            switch (f.Layout)
            {
                case "pve-fort": return PveFortWithEnergyAndWorkshop(f);
                case "walls": return PveFort(f);
                case "walls-with-test-facilities": return PveFortWithTestFacilities(f);
                default: throw new ArgumentException("fortress layout '" + f.Layout + "' is not a built-in blueprint (pve-fort, walls, walls-with-test-facilities)");
            }
        }

        /// <summary>
        /// 现有 PvE 玩法的堡垒（用户 2026-12-12 06:57）：那圈方墙，里面一座能源设施、一座机器人车间。
        /// 位置与尺寸是占位：两座都是 6 米见方、4 米高，放在对角线上（西南是能源设施，东北是车间），不挡四个门到正中的直路。
        /// </summary>
        public static Blueprint PveFortWithEnergyAndWorkshop(FortRules f)
        {
            var bp = PveFort(f);
            var parts = new List<BlueprintPart>(bp.Parts);
            var half = new Vec3(f.FacilityHalf, f.FacilityHeight * 0.5f, f.FacilityHalf);
            parts.Add(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.Energy, Group = -1, Pos = new Vec3(-f.FacilityOffset, half.Y, -f.FacilityOffset), Half = half });
            parts.Add(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.Workshop, Group = -1, Pos = new Vec3(f.FacilityOffset, half.Y, f.FacilityOffset), Half = half });
            return new Blueprint { Name = "pve-fort", Version = 2, Parts = parts.ToArray() };
        }

        /// <summary>
        /// 只给测试与自动对局用的堡垒：那圈方墙里面加三座功能设施（没有任何功能，只是三栋建筑）。不是玩法内容，任何玩法都不默认用它。
        /// 三座都是 4 米见方、与围墙同高：一座在西南，两座在东北并且贴在一起——贴在一起也各算一栋（ARC-R39）。都不在堡垒正中（土著的进攻点）。
        /// </summary>
        public static Blueprint PveFortWithTestFacilities(FortRules f)
        {
            var bp = PveFort(f);
            float h = f.WallHeight * 0.5f;
            var parts = new List<BlueprintPart>(bp.Parts);
            foreach (var at in new[] { new Vec3(-10f, h, -10f), new Vec3(9f, h, 10f), new Vec3(13f, h, 10f) })
                parts.Add(new BlueprintPart { Class = PartClass.Facility, Group = -1, Pos = at, Half = new Vec3(2f, h, 2f) });
            return new Blueprint { Name = "pve-fort-test-facilities", Version = 1, Parts = parts.ToArray() };
        }

        public static Blueprint PveFort(FortRules f)
        {
            float half = (int)f.HalfSize, thick = (int)f.WallThickness, gate = (int)f.GateHalfWidth, h = f.WallHeight * 0.5f;
            if (gate + thick >= half) throw new ArgumentException("the fortress gate (" + gate + ") leaves no wall on a side of half-size " + half);
            var parts = new List<BlueprintPart>();
            float sideLen = (half - gate) * 0.5f, sideMid = gate + sideLen;                       // 南北两面：从门边到墙角（含墙角）
            float innerLen = (half - thick - gate) * 0.5f, innerMid = gate + innerLen;            // 东西两面：从门边到墙角里侧（墙角归南北两面）
            foreach (float sz in new[] { -1f, 1f })
                foreach (float sx in new[] { -1f, 1f })
                {
                    parts.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(sx * sideMid, h, sz * (half - thick * 0.5f)), Half = new Vec3(sideLen, h, thick * 0.5f) });
                    parts.Add(new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(sx * (half - thick * 0.5f), h, sz * innerMid), Half = new Vec3(thick * 0.5f, h, innerLen) });
                }
            return new Blueprint { Name = "pve-walls", Version = 1, Parts = parts.ToArray() };
        }
    }
}
