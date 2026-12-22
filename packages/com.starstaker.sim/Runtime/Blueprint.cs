// 蓝图与定型（统一架构 A2 的第一步，ARC-01、ARC-03）：堡垒、载具、内部关卡共用的数据与“搭建时自由、运行时定型”的那一步（BLD-08）。
// 这里只有数据、存取、定型出方块体与建筑单位；功能设施、机关图是后面的事（A3、A4）。现有的 PvE 堡垒还没有换过来（A2 的下一步）。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    /// <summary>零件属于哪一类建筑（ARC-R14、R15）：外墙类的内部世界是横版，功能设施类的是箱庭；两类粘在一起也分属不同的建筑单位。</summary>
    public enum PartClass { Wall = 0, Facility = 1, Vehicle = 2, Door = 3 }   // Door：堡垒的门（ARC-R307 另做一种门零件），粘在建筑上、算那一栋的

    /// <summary>
    /// 载具的零件是哪一种（ARC-R227 载具搭建；BLD-01 四种移动组件；P6 必须有驾驶座）。零件目录还没有审定（BLD-21）：这里只有第一段要用的，目录定了再加。
    /// Body：结构块（车身）；Seat：驾驶座；Wheel、Leg、Track、Hover：轮子、步足、履带、浮空器。
    /// </summary>
    public enum VehicleKind { Body = 0, Seat = 1, Wheel = 2, Leg = 3, Track = 4, Hover = 5, Hinge = 6, Slider = 7, Cannon = 8, Laser = 9, Saw = 10, Cage = 11, Rocket = 12, Fan = 13, Swing = 14, Core = 15 }   // Hinge、Slider：运动机构（ARC-R260、R270：转动关节、伸缩），Travel 是开着时转多少度、伸多长；Cannon 至 Cage：攻击组件（ARC-R264、R268、R269）；Rocket：冲刺（ARC-R266）；Fan：吹开小怪与弹丸（ARC-R267）；Swing：来回摆的机构（ARC-R260“纵向和横向摆动”）

    /// <summary>
    /// 功能设施是哪一种（统一架构 A3）。None：没有功能（外墙都是 None；功能设施类里的 None 只是一栋占地方的建筑，测试用）。
    /// 零件目录还没有审定（BLD-21）：这里只有已经有玩法的两种，目录定了再加。
    /// </summary>
    // Command：指挥室（ARC-R350、R352、R355：每座堡垒必须有，复活点、储物箱、传送门在它的室内）
    // FacilityKind 与每种设施的存档词、名字、颜色在 Facilities.cs（ARC-R383 至 R387）

    /// <summary>
    /// 闯进内部世界的方式（ARC-R196 的三种镜头）。挂在建筑上的关卡用哪一种由建造者给每栋选（ARC-R211）；外墙上的入口长什么样跟着它（ARC-R210：
    /// 暗门 = HiddenDoor，炸弹按钮 = Blast，裂缝 = WallPanel——裂缝对拆卸墙板是 Claude 的读法，待确认）。
    /// Teleporter：出现点在星球、壳的房间里时，人从一个传送装置里出现（ARC-R202）；不是建筑可选的方式。
    /// </summary>
    public enum InnerEntry { HiddenDoor = 0, WallPanel = 1, Blast = 2, Teleporter = 3 }

    /// <summary>
    /// 蓝图里“一栋建筑挂一张内部关卡”的一条（ARC-07、R14、R203、R211）。Part：这栋建筑里的任意一个零件的下标（建筑由定型分出来，没有自己的编号，
    /// 用它的一个零件指它）；Entry：闯入的方式；Level：关卡的名字（内置的如 side-test，或玩家上传的关卡编号），不能有空白。
    /// </summary>
    public struct BuildingLevel { public int Part; public InnerEntry Entry; public string Level; }

    /// <summary>
    /// 蓝图里的一个零件：一个长方体的位置（相对蓝图的原点）、半边长、三个转角（度；含义同 Solid.Turned）。
    /// 零件目录还没有审定（BLD-21），所以尺寸直接写在零件上，没有“种类编号”；目录定了之后这里换成种类加配置。
    /// Group：不小于 0 时，同一个编号的零件直接算一栋建筑（内置蓝图用）；-1 时按“连成一体”来分（玩家搭的，BLD-18）。
    /// </summary>
    public struct BlueprintPart
    {
        public Vec3 Pos, Half; public float Yaw, Pitch, Roll; public PartClass Class; public int Group;
        public FacilityKind Kind;   // 只对功能设施类有意义
        public VehicleKind Vehicle; // 只对载具类有意义
        public float Travel;        // 运动机构（Hinge：度，绕它自己的 z 轴，正的是逆时针；Slider：米，沿它自己的 y 轴）：开着的时候转到、伸到多少；关着是 0。Swing：来回各摆多少度（绕它自己的 z 轴）。别的零件是 0
    }

    public sealed class Blueprint
    {
        public string Name = ""; public int Version = 1;
        public BlueprintPart[] Parts = new BlueprintPart[0];
        /// <summary>哪几栋建筑挂了内部关卡（ARC-R203）。一栋最多一张。</summary>
        public BuildingLevel[] Inner = new BuildingLevel[0];
        /// <summary>设施屋里摆的家具（ARC-R445、R446：玩家在蓝图编辑时自己设计；只是画面，Furniture.cs）。</summary>
        public Furnishing[] Furniture = new Furnishing[0];

        /// <summary>
        /// 这份蓝图的编号：由它的文本算出来（16 位十六进制小写）。同一份内容同一个编号；服务器存的、房间里用的都是它
        /// （载具 ARC-R249；堡垒 ARC-R303 同一个算法——原来叫 Vehicles.ContentId，堡垒也要用，挪到蓝图上）。
        /// </summary>
        public string ContentId()
        {
            string text = ToText();
            ulong h = 1469598103934665603UL;
            foreach (char c in text) { h ^= c; h *= 1099511628211UL; }
            return h.ToString("x16");
        }

        // ---- 存取（BLD-07：蓝图保存形状布局与配置）。一行一个零件，数字用不带地区格式的写法；同一份蓝图在任何机器上存出来逐字相同 ----
        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("blueprint ").Append(Name).Append(' ').Append(Version.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var p in Parts)
            {
                sb.Append("part ").Append(KindWord(p)).Append(' ').Append(p.Group.ToString(CultureInfo.InvariantCulture));
                foreach (float v in new[] { p.Pos.X, p.Pos.Y, p.Pos.Z, p.Half.X, p.Half.Y, p.Half.Z, p.Yaw, p.Pitch, p.Roll }) sb.Append(' ').Append(FloatText.Of(v));
                if (IsMechanism(p) || (p.Class == PartClass.Vehicle && p.Vehicle == VehicleKind.Hover && p.Travel != 0f)) sb.Append(' ').Append(FloatText.Of(p.Travel));   // 运动机构、定了高度的浮空组件多一个数：开着时转、伸多少，浮空的高度（ARC-R436；别的零件的写法不变）
                sb.Append('\n');
            }
            foreach (var b in Inner)
                sb.Append("inner ").Append(b.Part.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(EntryWord(b.Entry)).Append(' ').Append(b.Level).Append('\n');
            Furnishings.Write(sb, Furniture);
            return sb.ToString();
        }

        // 闯入方式写成一个词：door（暗门）、panel（拆墙板 / 裂缝）、blast（炸穿 / 炸弹按钮）。传送装置不是建筑能选的
        static readonly string[] entryWords = { "door", "panel", "blast" };
        static string EntryWord(InnerEntry e)
        {
            if ((int)e < 0 || (int)e >= entryWords.Length) throw new InvalidOperationException("a building's inner level cannot be entered by " + e);
            return entryWords[(int)e];
        }

        // 存档里零件的种类写成一个词：wall（外墙）、door（门）；功能设施的词按种类写在 Facilities.All（facility 是没有功能的设施）
        // 载具的零件写成：body（车身）、seat（驾驶座）、wheel、leg、track、hover
        static readonly string[] vehicleWords = { "body", "seat", "wheel", "leg", "track", "hover", "hinge", "slider", "cannon", "laser", "saw", "cage", "rocket", "fan", "swing", "core" };
        static bool IsMechanism(BlueprintPart p) { return p.Class == PartClass.Vehicle && IsMechanismKind(p.Vehicle); }
        /// <summary>活动机关：转动关节、伸缩、摆锤。</summary>
        public static bool IsMechanismKind(VehicleKind k) { return k == VehicleKind.Hinge || k == VehicleKind.Slider || k == VehicleKind.Swing; }
        static string KindWord(BlueprintPart p)
        {
            if (p.Class == PartClass.Vehicle)
            {
                if (p.Kind != FacilityKind.None) throw new InvalidOperationException("a vehicle part cannot be a " + p.Kind + " facility");
                return vehicleWords[(int)p.Vehicle];
            }
            if (p.Class == PartClass.Wall || p.Class == PartClass.Door)
            {
                if (p.Kind != FacilityKind.None) throw new InvalidOperationException("a " + (p.Class == PartClass.Door ? "door" : "wall") + " part cannot be a " + p.Kind + " facility");
                return p.Class == PartClass.Door ? "door" : "wall";
            }
            return Facilities.Of(p.Kind).Word;
        }

        public static Blueprint Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var bp = new Blueprint(); var parts = new List<BlueprintPart>(); var inner = new List<BuildingLevel>(); var furn = new List<Furnishing>(); bool head = false; int line = 0;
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
                    int kind = Facilities.IndexOfWord(w[1]), veh = Array.IndexOf(vehicleWords, w[1]);
                    if (w[1] != "wall" && w[1] != "door" && kind < 0 && veh < 0) throw new FormatException("line " + line + ": part class '" + w[1] + "' is not wall, door, " + Facilities.Words() + ", " + string.Join(", ", vehicleWords));
                    bool mech = veh == (int)VehicleKind.Hinge || veh == (int)VehicleKind.Slider || veh == (int)VehicleKind.Swing;
                    bool lifted = veh == (int)VehicleKind.Hover && w.Length == 13;   // 浮空组件：多出来的那个数是它浮多高（米，ARC-R436）；没有就是默认的高度
                    if (w.Length != (mech || lifted ? 13 : 12)) throw new FormatException("line " + line + ": a " + w[1] + " part needs class, group and " + (mech ? "10 numbers (the last is its travel)" : "9 numbers") + ", got " + (w.Length - 1) + " fields");
                    var f = new float[9];
                    for (int k = 0; k < 9; k++) f[k] = FloatText.Parse(w[3 + k], "blueprint part");
                    parts.Add(new BlueprintPart { Class = veh >= 0 ? PartClass.Vehicle : w[1] == "wall" ? PartClass.Wall : w[1] == "door" ? PartClass.Door : PartClass.Facility, Kind = kind > 0 ? (FacilityKind)kind : FacilityKind.None, Vehicle = veh >= 0 ? (VehicleKind)veh : VehicleKind.Body, Group = int.Parse(w[2], CultureInfo.InvariantCulture),
                        Pos = new Vec3(f[0], f[1], f[2]), Half = new Vec3(f[3], f[4], f[5]), Yaw = f[6], Pitch = f[7], Roll = f[8], Travel = mech || lifted ? FloatText.Parse(w[12], "blueprint part") : 0f });
                }
                else if (w[0] == "inner")
                {
                    if (!head) throw new FormatException("line " + line + ": an inner level before the 'blueprint' line");
                    if (w.Length != 4) throw new FormatException("line " + line + ": expected 'inner <part> <door|panel|blast> <level>', got '" + s + "'");
                    int e = Array.IndexOf(entryWords, w[2]);
                    if (e < 0) throw new FormatException("line " + line + ": entry '" + w[2] + "' is not door, panel or blast");
                    inner.Add(new BuildingLevel { Part = int.Parse(w[1], CultureInfo.InvariantCulture), Entry = (InnerEntry)e, Level = w[3] });
                }
                else if (w[0] == "furn") furn.Add(Furnishings.ParseLine(w, line, s));
                else throw new FormatException("line " + line + ": unknown entry '" + w[0] + "'");
            }
            if (!head) throw new FormatException("the text has no 'blueprint' line");
            // 旧蓝图里的港口（6 米见方的屋子）直接更新成现在的高台（STN-R41）：底还在原来的高度，位置、朝向不动
            for (int k = 0; k < parts.Count; k++)
            {
                var p = parts[k];
                if (p.Class != PartClass.Facility || p.Kind != FacilityKind.Port || (p.Half.X == ZoneFort.PortHalf.X && p.Half.Y == ZoneFort.PortHalf.Y && p.Half.Z == ZoneFort.PortHalf.Z)) continue;
                p.Pos = new Vec3(p.Pos.X, p.Pos.Y - p.Half.Y + ZoneFort.PortHalf.Y, p.Pos.Z); p.Half = ZoneFort.PortHalf; parts[k] = p;
            }
            bp.Parts = parts.ToArray(); bp.Inner = inner.ToArray(); bp.Furniture = furn.ToArray();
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
        /// <summary>挂的内部关卡的名字（ARC-R203）；没挂是 null。外墙挂的是横版、功能设施挂的是箱庭（ARC-R14，`Bake.CheckInnerLevels` 查）。</summary>
        public string InnerLevel;
        /// <summary>闯入的方式（ARC-R211）；没挂关卡时无意义。</summary>
        public InnerEntry InnerEntry;
        /// <summary>是指挥室（只能打毁、不能渗透、不挂内部关卡，ARC-R354）。</summary>
        public bool IsCommand { get { return Class == PartClass.Facility && Kind == FacilityKind.Command; } }
        /// <summary>外包范围在水平面上的中心。</summary>
        public Vec2 Centre { get { return new Vec2((Min.X + Max.X) * 0.5f, (Min.Z + Max.Z) * 0.5f); } }
    }

    /// <summary>一份蓝图定型的结果：全部方块体（外部是任意朝向的，ARC-R01）、分成的建筑单位、每块方块体属于哪一栋。</summary>
    public sealed class Baked
    {
        public SolidSet Solids; public BuildingUnit[] Units; public int[] UnitOfSolid;
        /// <summary>蓝图的零件（与 Solids 一一对应，位置相对蓝图原点）和放在哪（原点）：堡垒上的攻击组件按它找自己是哪一种、在哪（ARC-R298）。</summary>
        public BlueprintPart[] Parts; public Vec3 Origin;
        /// <summary>蓝图里摆的家具（原样带过来；Part 是零件的序号，与 Solids 一一对应）。</summary>
        public Furnishing[] Furniture = new Furnishing[0];
        /// <summary>
        /// 空中堡垒（ARC-R398、R405）：LiftGroup[i] 是第 i 块属于第几个浮空组（和粘着浮空组件的外墙粘成一串的全部零件），不浮空是 -1；LiftGroups 是组数。
        /// Rest、RestMin、RestMax 是落在地面上时的方块体与每栋的外包范围；Solids、Units 的 Min/Max 是此刻的（Bake.Lift 按每组抬多高算出来）。没有浮空组件的蓝图 LiftGroups 为 0，两份相同。
        /// </summary>
        public int[] LiftGroup; public int LiftGroups; public Solid[] Rest; public Vec3[] RestMin, RestMax;
        /// <summary>每个浮空组的玩家定的浮空高度（米，ARC-R436）：组里各件浮空组件定的高度里最高的那一个；都没定是 0（用规则集里默认的高度）。</summary>
        public float[] LiftHeight = new float[0];
    }

    public static class Bake
    {
        /// <summary>两块零件离得不超过这么远就算粘在一起（米）。几何上的容差：粘合时两个面贴着，数值上会差一点。</summary>
        public const float GlueTolerance = 0.02f;

        /// <summary>堡垒蓝图里的攻击组件（火炮、激光炮、锯齿、铁笼这几种载具零件，ARC-R298）：粘在建筑上，算那一栋的。</summary>
        public static bool IsAttachment(BlueprintPart p) { return p.Class == PartClass.Door || p.Class == PartClass.Vehicle && (VehicleSpec.IsArm(p.Vehicle) || VehicleRig.IsJoint(p.Vehicle) || p.Vehicle == VehicleKind.Hover); }
        /// <summary>堡垒的浮空组件（ARC-R405、R409）：载具的浮空器这一种零件粘在堡垒外墙上（堡垒和载具同一套零件）。</summary>
        public static bool IsFloat(BlueprintPart p) { return p.Class == PartClass.Vehicle && p.Vehicle == VehicleKind.Hover; }   // 攻击组件（ARC-R298）与门和机关（运动机构，ARC-R301）：在堡垒上都挂在它粘着的那一栋上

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
            // 堡垒上的攻击组件（ARC-R298：载具的火炮、激光炮、锯齿也是堡垒零件，取代占位的炮台）：粘在哪栋建筑（外墙或功能设施）上就是那一栋的，不自己算一栋
            // 并查集：同一类的两块，指定了同一个 Group，或者都没有指定、是外墙、而且贴在一起，就是同一栋。
            // 功能设施不按“贴在一起”合并：每个设施自己一栋、各有各的内部空间（ARC-R39）；一座设施由几块零件拼成时用 Group 把它们写成一组
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            bool buildings = false;   // 堡垒一类的蓝图（有外墙或功能设施）；载具的蓝图全是载具零件，攻击组件照载具的粘法
            foreach (var p in bp.Parts) if (p.Class != PartClass.Vehicle) buildings = true;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                {
                    var a = bp.Parts[i]; var b = bp.Parts[j];
                    if (buildings && (IsAttachment(a) || IsAttachment(b))) continue;   // 攻击组件在下面单独挂
                    if (a.Class != b.Class) continue;
                    if (a.Group >= 0 && a.Group == b.Group && a.Kind != b.Kind) throw new ArgumentException("blueprint '" + bp.Name + "': parts " + i + " and " + j + " are one building (group " + a.Group + ") but of different kinds (" + a.Kind + ", " + b.Kind + ")");
                    // 外墙、载具：贴在一起就是同一栋（一辆）；功能设施每个自己一栋
                    bool same = a.Group >= 0 || b.Group >= 0 ? a.Group == b.Group : (a.Class == PartClass.Wall || a.Class == PartClass.Vehicle) && solids[i].Touches(solids[j], GlueTolerance);
                    if (same) parent[Find(parent, i)] = Find(parent, j);
                }
            // 每件攻击组件挂到它粘着的第一栋（零件次序最靠前的那块外墙或功能设施）；一件同时碰着两栋也只算一栋的，不会把两栋连成一栋
            if (buildings)
                for (int i = 0; i < n; i++)
                {
                    if (!IsAttachment(bp.Parts[i])) continue;
                    int on = -1; bool floats = IsFloat(bp.Parts[i]);   // 浮空组件只能粘在外墙上（ARC-R405“粘附在堡垒外墙上”）
                    for (int j = 0; j < n && on < 0; j++) if ((bp.Parts[j].Class == PartClass.Wall || bp.Parts[j].Class == PartClass.Facility && !floats) && solids[i].Touches(solids[j], GlueTolerance)) on = j;
                    if (on < 0 && floats) throw new ArgumentException("blueprint '" + bp.Name + "': part " + i + " (float component) is not attached to a wall");
                    if (on < 0) throw new ArgumentException("blueprint '" + bp.Name + "': part " + i + " (" + (bp.Parts[i].Class == PartClass.Door ? "door" : bp.Parts[i].Vehicle.ToString().ToLowerInvariant()) + ") is not attached to a wall or a facility");
                    parent[Find(parent, i)] = Find(parent, on);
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
                int head = m[0];   // 这一栋是哪一类、哪一种：按它里面第一块不是攻击组件的零件
                foreach (int i in m) if (!IsAttachment(bp.Parts[i])) { head = i; break; }
                Vec3 lo = solids[m[0]].Min, hi = solids[m[0]].Max;
                foreach (int i in m)
                {
                    lo = new Vec3(Math.Min(lo.X, solids[i].Min.X), Math.Min(lo.Y, solids[i].Min.Y), Math.Min(lo.Z, solids[i].Min.Z));
                    hi = new Vec3(Math.Max(hi.X, solids[i].Max.X), Math.Max(hi.Y, solids[i].Max.Y), Math.Max(hi.Z, solids[i].Max.Z));
                }
                units[u] = new BuildingUnit { Class = bp.Parts[head].Class, Kind = bp.Parts[head].Kind, Solids = m.ToArray(), Min = lo, Max = hi };
            }
            // 挂的内部关卡（ARC-R203）：每条指到它那个零件所在的那一栋；一栋最多一张
            for (int k = 0; k < bp.Inner.Length; k++)
            {
                var b = bp.Inner[k];
                if (b.Part < 0 || b.Part >= n) throw new ArgumentException("blueprint '" + bp.Name + "': inner level " + k + " points at part " + b.Part + ", but there are " + n + " parts");
                if (string.IsNullOrEmpty(b.Level) || b.Level.IndexOfAny(new[] { ' ', '\t', '\n', '\r' }) >= 0) throw new ArgumentException("blueprint '" + bp.Name + "': inner level " + k + " needs a level name without spaces, got '" + b.Level + "'");
                if (b.Entry != InnerEntry.HiddenDoor && b.Entry != InnerEntry.WallPanel && b.Entry != InnerEntry.Blast) throw new ArgumentException("blueprint '" + bp.Name + "': a building is entered by a hidden door, a wall panel or a blast, not " + b.Entry);
                var u = units[unitOf[b.Part]];
                if (u.InnerLevel != null) throw new ArgumentException("blueprint '" + bp.Name + "': building " + unitOf[b.Part] + " already has inner level '" + u.InnerLevel + "' (one building, one level)");
                u.InnerLevel = b.Level; u.InnerEntry = b.Entry;
            }
            var baked = new Baked { Solids = new SolidSet(solids), Units = units, UnitOfSolid = unitOf, Parts = bp.Parts, Origin = origin };
            FindLiftGroups(baked, buildings);
            baked.Furniture = bp.Furniture;
            return baked;
        }

        /// <summary>
        /// 浮空组（ARC-R398“只托粘在它上面的”）：凡是粘在一起的零件连成一串（不管分属几栋建筑），里面有浮空组件的那几串各是一个浮空组，按它里面最靠前的零件排号。
        /// 这里只分组、记下落在地面时的样子；抬多高由 Lift 定（定型出来的都在地面上）。
        /// </summary>
        static void FindLiftGroups(Baked baked, bool buildings)
        {
            var solids = baked.Solids.Items; int n = solids.Length;
            baked.Rest = (Solid[])solids.Clone(); baked.LiftGroup = new int[n];
            baked.RestMin = new Vec3[baked.Units.Length]; baked.RestMax = new Vec3[baked.Units.Length];
            for (int u = 0; u < baked.Units.Length; u++) { baked.RestMin[u] = baked.Units[u].Min; baked.RestMax[u] = baked.Units[u].Max; }
            for (int i = 0; i < n; i++) baked.LiftGroup[i] = -1;
            bool any = false;
            for (int i = 0; i < n && buildings; i++) if (IsFloat(baked.Parts[i])) any = true;
            if (!any) return;
            var parent = new int[n];
            for (int i = 0; i < n; i++) parent[i] = i;
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (solids[i].Touches(solids[j], GlueTolerance)) parent[Find(parent, i)] = Find(parent, j);
            var groupOfRoot = new Dictionary<int, int>();
            for (int i = 0; i < n; i++) if (IsFloat(baked.Parts[i])) groupOfRoot[Find(parent, i)] = -1;
            for (int i = 0; i < n; i++)
            {
                int root = Find(parent, i), g;
                if (!groupOfRoot.TryGetValue(root, out g)) continue;
                if (g < 0) { g = baked.LiftGroups++; groupOfRoot[root] = g; }
                baked.LiftGroup[i] = g;
            }
            baked.LiftHeight = new float[baked.LiftGroups];
            for (int i = 0; i < n; i++) if (IsFloat(baked.Parts[i])) baked.LiftHeight[baked.LiftGroup[i]] = Math.Max(baked.LiftHeight[baked.LiftGroup[i]], baked.Parts[i].Travel);
        }

        /// <summary>
        /// 每个浮空组抬高 height[g] 米（0 是落在地面上）：重算此刻的方块体和每栋的外包范围。服务器与客户端同一段。
        /// 一栋建筑的零件都在同一串里（同一栋的零件本来就粘在一起），所以整栋一起抬。
        /// </summary>
        public static void Lift(Baked baked, float[] height)
        {
            if (height.Length != baked.LiftGroups) throw new ArgumentException("the fortress has " + baked.LiftGroups + " floating groups, got " + height.Length + " heights");
            var now = new Solid[baked.Rest.Length];
            for (int i = 0; i < now.Length; i++)
            {
                int g = baked.LiftGroup[i]; var p = baked.Parts[i]; var r = baked.Rest[i];
                now[i] = g < 0 || height[g] == 0f ? r : Solid.Turned(new Vec3(r.Centre.X, r.Centre.Y + height[g], r.Centre.Z), p.Half, p.Yaw, p.Pitch, p.Roll);
            }
            baked.Solids = new SolidSet(now);
            for (int u = 0; u < baked.Units.Length; u++)
            {
                int g = baked.LiftGroup[baked.Units[u].Solids[0]]; float h = g < 0 ? 0f : height[g];
                baked.Units[u].Min = new Vec3(baked.RestMin[u].X, baked.RestMin[u].Y + h, baked.RestMin[u].Z);
                baked.Units[u].Max = new Vec3(baked.RestMax[u].X, baked.RestMax[u].Y + h, baked.RestMax[u].Z);
            }
        }

        /// <summary>
        /// 查挂的关卡对不对得上建筑的类别（ARC-R14）：外墙挂横版，功能设施挂箱庭。find 按名字取出关卡（内置的或登记过的）；取不到、对不上都报错，
        /// 不悄悄放过。定型本身不查这一条，因为玩家上传的关卡只有服务器认得：开内部房间的地方（以后）与测试调它。
        /// </summary>
        public static void CheckInnerLevels(Baked baked, Func<string, LevelBlueprint> find)
        {
            for (int u = 0; u < baked.Units.Length; u++)
            {
                var unit = baked.Units[u];
                if (unit.InnerLevel == null) continue;
                var level = find(unit.InnerLevel);
                if (level == null) throw new ArgumentException("building " + u + " has inner level '" + unit.InnerLevel + "', which is not known");
                bool wantSide = unit.Class == PartClass.Wall;
                if (level.Side != wantSide) throw new ArgumentException("building " + u + " is a " + (wantSide ? "wall, whose inner world is a side-scroller" : "facility, whose inner world is a box level") + ", but '" + unit.InnerLevel + "' is a " + (level.Side ? "side-scroller" : "box level") + " (ARC-R14)");
            }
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
        /// <summary>规则集选的那座堡垒（FortRules.Layout）。服务器、客户端、数建筑数的地方都只走这一个入口。</summary>
        public static Blueprint Fort(FortRules f)
        {
            if (f.Layout.StartsWith(Forts.RegisteredPrefix, StringComparison.Ordinal) || Forts.IsZone(f.Layout)) return Forts.Blueprint(f.Layout);   // 玩家搭的、登记过的（ARC-R303）
            switch (f.Layout)
            {
                case "pve-fort": return PveFortWithEnergyAndWorkshop(f);
                case "walls": return PveFort(f);
                case "walls-with-test-facilities": return PveFortWithTestFacilities(f);
                case AirFortScene.Layout: return AirFortScene.Fort();
                default: throw new ArgumentException("fortress layout '" + f.Layout + "' is not a built-in blueprint (pve-fort, walls, walls-with-test-facilities, air-fort-test) nor a registered one (" + Forts.RegisteredPrefix + "...)");
            }
        }

        /// <summary>
        /// 现有 PvE 玩法的堡垒（用户 2026-12-12 06:57）：那圈方墙，里面一座能源设施、一座机器人车间；后来加了指挥室（ARC-R352）、载具车间（ARC-R385）。
        /// 位置与尺寸是占位：都是 6 米见方、4 米高，各占一个角（西南能源设施，东北机器人车间，西北指挥室，东南载具车间），不挡四个门到正中的直路。
        /// </summary>
        public static Blueprint PveFortWithEnergyAndWorkshop(FortRules f)
        {
            var bp = PveFort(f);
            var parts = new List<BlueprintPart>(bp.Parts);
            var half = new Vec3(f.FacilityHalf, f.FacilityHeight * 0.5f, f.FacilityHalf);
            parts.Add(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.Energy, Group = -1, Pos = new Vec3(-f.FacilityOffset, half.Y, -f.FacilityOffset), Half = half });
            parts.Add(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.Workshop, Group = -1, Pos = new Vec3(f.FacilityOffset, half.Y, f.FacilityOffset), Half = half });
            int energyPart = parts.Count - 2, workshopPart = parts.Count - 1;
            // 指挥室（ARC-R352 堡垒必须有、R355 只要一座）：西北角，与另两座一样大（占位）。不挂内部关卡：它不是内部世界，敌人进不去也渗透不了（ARC-R354）
            parts.Add(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.Command, Group = -1, Pos = new Vec3(-f.FacilityOffset, half.Y, f.FacilityOffset), Half = half });
            // 载具车间（ARC-R385：载具只在载具车间造）：东南角，与另几座一样大（占位）。放在最后，前面零件与建筑的序号不变
            parts.Add(new BlueprintPart { Class = PartClass.Facility, Kind = FacilityKind.VehicleWorkshop, Group = -1, Pos = new Vec3(f.FacilityOffset, half.Y, -f.FacilityOffset), Half = half });
            int vehicleWorkshopPart = parts.Count - 1;
            // 挂的内部关卡（ARC-R203）：占位，都是内置的测试关；土著堡垒的正式关卡由用户以后自己搭（ARC-R197）。
            // 闯入方式（ARC-R211 由建造者选）这里是 Claude 替建造者选的占位：四栋外墙依次用裂缝、暗门、炸弹按钮、裂缝，能源设施暗门，车间炸弹按钮
            var inner = new List<BuildingLevel>();
            var wallEntries = new[] { InnerEntry.WallPanel, InnerEntry.HiddenDoor, InnerEntry.Blast, InnerEntry.WallPanel };
            for (int w = 0; w < 4; w++) inner.Add(new BuildingLevel { Part = 2 * w, Entry = wallEntries[w], Level = "side-test" });   // PveFort 每栋外墙是相邻的两块零件
            inner.Add(new BuildingLevel { Part = energyPart, Entry = InnerEntry.HiddenDoor, Level = "box-test" });
            inner.Add(new BuildingLevel { Part = workshopPart, Entry = InnerEntry.Blast, Level = "box-test" });
            inner.Add(new BuildingLevel { Part = vehicleWorkshopPart, Entry = InnerEntry.HiddenDoor, Level = "box-test" });   // 载具车间：暗门（占位，同上）
            return new Blueprint { Name = "pve-fort", Version = 4, Parts = parts.ToArray(), Inner = inner.ToArray() };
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

        /// <summary>
        /// 现有 PvE 堡垒的那圈方墙（PVE-07、08）写成蓝图：四面墙，每面正中留一个门，所以是八段；原点在围墙的中心、墙脚的高度。
        /// 不指定分组，按“连在一起就算一栋”来分（ARC-R39）：四个门把围墙断成四个拐角，所以定型出来是四栋外墙，各有各的耐久与内部空间。
        /// 尺寸取自 FortRules，与 Terrain.PlaceFortress 写进格子的墙占的是同一片地方（测试逐点比过）。
        /// </summary>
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
            // 每栋外墙的墙角顶上一排攻击组件（ARC-R298：取代占位的炮台）：一门火炮、三门激光炮，从墙角往门那边排。
            // 合起来耗电 3 + 3 × 4 = 15，正好是原来一座炮台的耗电，所以供电的先后、各种发电量下谁断电都和原来一样（占位）
            var row = new[] { VehicleKind.Cannon, VehicleKind.Laser, VehicleKind.Laser, VehicleKind.Laser };
            foreach (float sz in new[] { -1f, 1f })
                foreach (float sx in new[] { -1f, 1f })
                    for (int k = 0; k < row.Length; k++)
                    {
                        var arm = row[k] == VehicleKind.Cannon ? new Vec3(0.5f, 0.25f, 0.2f) : new Vec3(0.3f, 0.2f, 0.2f);
                        parts.Add(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = row[k], Group = -1, Pos = new Vec3(sx * (half - thick * 0.5f - k * 1.3f), f.WallHeight + arm.Y, sz * (half - thick * 0.5f)), Half = arm });
                    }
            return new Blueprint { Name = "pve-walls", Version = 2, Parts = parts.ToArray() };
        }
    }
}
