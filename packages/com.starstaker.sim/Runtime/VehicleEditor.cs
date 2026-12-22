// 载具编辑器的模型（V1c；ARC-R226 同一个编辑器、R228 同一套块按造物区分：载具三轴可转、贴着表面粘；R248 零件固定尺寸；R249 存在蓝图里、保存就上传）。
// 与关卡编辑器（LevelEditor）一样：这里只有数据与规矩，不碰画面；界面只把鼠标、键盘翻译成这里的几个操作，所以都能在测试里跑。
// 编辑器里的东西只有一种存法：蓝图（Blueprint）。打开 = FromBlueprint，编辑完 = ToBlueprint；没有另一种草稿格式。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>
    /// 目录里的一种零件（ARC-R248“零件使用固定尺寸”）：名字、种类、半边长。尺寸是 Claude 先定的占位（BLD-21 的零件目录还没审定）。
    /// Class、Facility：堡垒模式（ARC-R299、R301）的外墙段、功能设施用；载具零件是 Vehicle 类，种类看 Kind。
    /// </summary>
    public sealed class VehiclePiece { public string Name; public VehicleKind Kind; public Vec3 Half; public float Travel; public PartClass Class = PartClass.Vehicle; public FacilityKind Facility; }

    public sealed partial class VehicleEditor
    {
        public const float RotateStep = 45f, FineStep = 5f;   // 转一下 45 度；细调一下 5 度（ARC-R228 的“三轴可转”、ARC-R412“45 度一档用于快速改变角度，再按 5 度逐步微调”）
        const float NarrowFace = 1.01f;   // 半宽不到这么多的面算窄的（墙头）：接上去对齐中线
        public const float Snap = 0.25f;                       // 贴到表面上时，沿着表面的位置吸到这么大的格子上（占位）

        public static readonly VehiclePiece[] Catalogue =
        {
            new VehiclePiece { Name = "body block 1x1x1", Kind = VehicleKind.Body, Half = new Vec3(0.5f, 0.5f, 0.5f) },
            new VehiclePiece { Name = "body plate 2x0.5x2", Kind = VehicleKind.Body, Half = new Vec3(1f, 0.25f, 1f) },
            new VehiclePiece { Name = "body beam 3x0.5x1", Kind = VehicleKind.Body, Half = new Vec3(1.5f, 0.25f, 0.5f) },
            new VehiclePiece { Name = "driver seat", Kind = VehicleKind.Seat, Half = new Vec3(0.4f, 0.4f, 0.4f) },
            // 机器人核心（STN-R99.3、R111）：装了它的车没人开时听 RTS 指令；只装它、不装驾驶座的是没人能开的无人车
            new VehiclePiece { Name = "robot core", Kind = VehicleKind.Core, Half = new Vec3(0.3f, 0.3f, 0.3f) },
            new VehiclePiece { Name = "wheel", Kind = VehicleKind.Wheel, Half = new Vec3(0.4f, 0.4f, 0.2f) },
            new VehiclePiece { Name = "leg", Kind = VehicleKind.Leg, Half = new Vec3(0.2f, 0.7f, 0.2f) },
            new VehiclePiece { Name = "track", Kind = VehicleKind.Track, Half = new Vec3(1.5f, 0.4f, 0.3f) },
            new VehiclePiece { Name = "hover pad", Kind = VehicleKind.Hover, Half = new Vec3(0.5f, 0.25f, 0.6f) },
            // 运动机构（ARC-R260、R270）：粘在两件中间，离驾驶座远的那一边跟着它动。转动关节绕它自己的 z 轴转（用 R、T、F 转它就是转轴的方向），伸缩沿它自己的 y 轴伸
            new VehiclePiece { Name = "hinge (turns 90)", Kind = VehicleKind.Hinge, Half = new Vec3(0.15f, 0.15f, 0.15f), Travel = 90f },
            new VehiclePiece { Name = "slider (moves 1 m)", Kind = VehicleKind.Slider, Half = new Vec3(0.15f, 0.15f, 0.15f), Travel = 1f },
            // 来回摆的机构（ARC-R260“纵向和横向摆动”）：开着车一直绕它自己的 z 轴来回摆，不参与变形。转它就是改摆的方向（竖着摆、横着摆）
            new VehiclePiece { Name = "swing (sways 45)", Kind = VehicleKind.Swing, Half = new Vec3(0.15f, 0.15f, 0.15f), Travel = 45f },
            // 攻击组件（ARC-R264、R268、R269）：按住攻击键时火炮、激光炮、铁笼各自瞄准、轮流开火；锯齿碰到就伤害，装在机构上就跟着摆
            new VehiclePiece { Name = "cannon", Kind = VehicleKind.Cannon, Half = new Vec3(0.5f, 0.25f, 0.2f) },
            new VehiclePiece { Name = "laser cannon", Kind = VehicleKind.Laser, Half = new Vec3(0.3f, 0.2f, 0.2f) },
            new VehiclePiece { Name = "saw blade", Kind = VehicleKind.Saw, Half = new Vec3(0.5f, 0.5f, 0.06f) },
            new VehiclePiece { Name = "cage", Kind = VehicleKind.Cage, Half = new Vec3(0.35f, 0.35f, 0.35f) },
            // 火箭（ARC-R266、R281 至 R283）：能转向，装在哪、朝哪都一样；没变形时跳、变形后冲刺，支数越多越猛（三支到顶）。风扇（ARC-R267）：朝它自己的 +x 吹，开着车一直吹，用 R、T、F 转它就是改方向
            new VehiclePiece { Name = "rocket (jump / dash)", Kind = VehicleKind.Rocket, Half = new Vec3(0.4f, 0.15f, 0.15f) },
            new VehiclePiece { Name = "fan (blows)", Kind = VehicleKind.Fan, Half = new Vec3(0.1f, 0.3f, 0.3f) },
        };
        public const float HingeStep = 15f, SliderStep = 0.25f;   // 面板上改机构行程一下改多少（占位）

        /// <summary>
        /// 堡垒模式的零件目录（ARC-R301：外墙段、功能设施、攻击组件、门和机关）。外墙高 6 米、厚 2 米与内置堡垒一样；设施 6 米见方、4 米高与内置的一样；
        /// 攻击组件、机构与载具上的同一个尺寸。长度是 Claude 先定的占位。铁笼不放（堡垒上不动作）。
        /// 功能设施按 Facilities.All 的次序一种一件（ARC-R383 至 R387；没有功能的那种不放），名字取表里的。
        /// </summary>
        public static readonly VehiclePiece[] FortCatalogue = BuildFortCatalogue();

        static VehiclePiece[] BuildFortCatalogue()
        {
            var list = new System.Collections.Generic.List<VehiclePiece>
            {
            new VehiclePiece { Name = "wall 8 m", Class = PartClass.Wall, Half = new Vec3(4f, 3f, 1f) },
            new VehiclePiece { Name = "wall 4 m", Class = PartClass.Wall, Half = new Vec3(2f, 3f, 1f) },
            new VehiclePiece { Name = "wall post 2 m", Class = PartClass.Wall, Half = new Vec3(1f, 3f, 1f) },
            // 多几种长方体（ARC-R407“多给几种长方体尺寸，让玩家自己创造”；尺寸 ARC-R410 认可）：平放是地板、平台，转起来拼球壳
            new VehiclePiece { Name = "slab 8 x 8 m", Class = PartClass.Wall, Half = new Vec3(4f, 0.5f, 4f) },
            new VehiclePiece { Name = "slab 4 x 4 m", Class = PartClass.Wall, Half = new Vec3(2f, 0.5f, 2f) },
            new VehiclePiece { Name = "beam 2 x 8 m", Class = PartClass.Wall, Half = new Vec3(4f, 0.5f, 1f) },
            };
            for (int k = 1; k < Facilities.All.Length; k++)   // 都是 6 米见方、4 米高（占位）
                list.Add(new VehiclePiece { Name = Facilities.All[k].Name, Class = PartClass.Facility, Facility = Facilities.All[k].Kind,
                    Half = Facilities.All[k].Kind == FacilityKind.Port ? ZoneFort.PortHalf : new Vec3(3f, 2f, 3f) });   // 港口是一座带斜坡的高台，要停得下运输船（STN-R40）
            list.AddRange(new[]
            {
            // 门（ARC-R307 另做一种门零件）：宽 4 米、与外墙一样高 6 米、厚 1 米（占位）。粘在墙的一头，填在两段墙中间留的口子里；总是立在地面上
            new VehiclePiece { Name = "door 4 m", Class = PartClass.Door, Half = new Vec3(2f, 3f, 0.5f) },
            VehiclePieceOf(VehicleKind.Cannon), VehiclePieceOf(VehicleKind.Laser), VehiclePieceOf(VehicleKind.Saw),   // 攻击组件和载具上的同一件
            // 浮空组件（ARC-R405、R409）：载具的浮空器这一种零件，堡垒用大一号的；只能粘在外墙上，和它粘成一串的都浮在空中
            new VehiclePiece { Name = "float component (lifts what it is glued to)", Kind = VehicleKind.Hover, Half = new Vec3(1f, 0.5f, 1f) },
            VehiclePieceOf(VehicleKind.Hinge, "hinge (door, turns 90)"), VehiclePieceOf(VehicleKind.Slider), VehiclePieceOf(VehicleKind.Swing),   // 机构也是载具上的同一件（转动关节在堡垒上多半是门轴）
            });
            return list.ToArray();
        }

        /// <summary>载具目录里那一种的一件（堡垒目录借用攻击组件和机构：尺寸、行程只写一处）；name 不是 null 就换个名字。</summary>
        static VehiclePiece VehiclePieceOf(VehicleKind kind, string name = null)
        {
            foreach (var p in Catalogue)
                if (p.Kind == kind && p.Class == PartClass.Vehicle) return new VehiclePiece { Name = name ?? p.Name, Kind = p.Kind, Half = p.Half, Travel = p.Travel, Class = p.Class, Facility = p.Facility };
            throw new System.InvalidOperationException("the vehicle catalogue has no " + kind);
        }

        /// <summary>搭的是堡垒（ARC-R299 编辑器堡垒模式）；否则是载具。同一个编辑器、同一套粘法，只换零件目录、原点和验证。</summary>
        public readonly bool Fortress;
        public VehicleEditor() : this(false) { }
        public VehicleEditor(bool fortress) { Fortress = fortress; Name = fortress ? "my-fortress" : "my-vehicle"; }

        /// <summary>这个模式的零件目录。</summary>
        public VehiclePiece[] Pieces { get { return Fortress ? FortCatalogue : Catalogue; } }

        /// <summary>这一件能不能直接放在地上：载具只有第一件放在地上（之后都粘上去）；堡垒的外墙段、功能设施每一件都可以放在地上，攻击组件、门和机关要粘在建筑上。</summary>
        public bool GroundPiece(int piece) { return Fortress ? Pieces[piece].Class == PartClass.Wall || Pieces[piece].Class == PartClass.Facility : Parts.Count == 0; }

        public string Name;
        /// <summary>摆好的零件（位置是编辑器里的位置；ToBlueprint 时整体挪到车底中心在原点）。</summary>
        public readonly List<BlueprintPart> Parts = new List<BlueprintPart>();

        /// <summary>
        /// 堡垒模式：哪几栋建筑挂了内部关卡（ARC-R203、R211：建造者给每栋选关卡和闯入方式）。用这一栋里的一块零件指它（与蓝图里的 inner 行同一种写法）；
        /// 删零件时跟着改编号。一栋只能挂一张：两栋各挂了一张、后来粘成一栋的，验证会报出来。
        /// </summary>
        public readonly List<BuildingLevel> Inner = new List<BuildingLevel>();
        /// <summary>堡垒模式：设施屋里摆的家具（ARC-R445、R446；增删改在 VehicleEditor.Furniture.cs）。</summary>
        public readonly List<Furnishing> Furniture = new List<Furnishing>();

        /// <summary>第 part 块零件所在的那一栋挂的关卡在 Inner 里的位置；没挂返回 -1。零件不在任何一栋里（定型不了）时按零件本身找。</summary>
        public int InnerOf(int part) { return InnerOf(part, UnitsOfParts()); }

        /// <summary>同上，调用方已经有每块零件属于哪一栋（定型一次的结果）时用这个，不再定型一遍。</summary>
        public int InnerOf(int part, int[] unitOf)
        {
            for (int k = 0; k < Inner.Count; k++)
            {
                int p = Inner[k].Part;
                if (p == part || (unitOf != null && p < unitOf.Length && unitOf[p] == unitOf[part])) return k;
            }
            return -1;
        }

        /// <summary>给第 part 块零件所在的那一栋挂关卡（level 为 null：取下）。只能是外墙段或功能设施所在的那一栋（攻击组件、机构挂在它粘着的那一栋上，选它们也指那一栋）。</summary>
        public void SetInner(int part, InnerEntry entry, string level)
        {
            if (!Fortress) throw new InvalidOperationException("only fortress buildings have inner levels");
            if (entry == InnerEntry.Teleporter) throw new ArgumentException("a building cannot be entered by a teleporter (ARC-R202)");
            if (level != null && (level.Length == 0 || level.IndexOfAny(new[] { ' ', '\t', '\n', '\r' }) >= 0)) throw new ArgumentException("a level name has no spaces");
            int k = InnerOf(part);
            if (k >= 0) Inner.RemoveAt(k);
            if (level != null) Inner.Add(new BuildingLevel { Part = part, Entry = entry, Level = level });
        }

        /// <summary>每块零件属于第几栋（按现在的零件定型一次）；定型不了（比如有悬空的攻击组件）时返回 null。</summary>
        int[] UnitsOfParts()
        {
            if (Parts.Count == 0) return null;
            try { return Bake.Run(new Blueprint { Name = "x", Parts = Parts.ToArray() }, new Vec3(0f, 0f, 0f)).UnitOfSolid; }
            catch (ArgumentException) { return null; }
        }

        BlueprintPart Make(int piece, Vec3 pos, float yaw, float pitch, float roll)
        {
            var c = Pieces[piece];
            return new BlueprintPart { Class = c.Class, Kind = c.Facility, Vehicle = c.Kind, Group = -1, Pos = pos, Half = c.Half, Yaw = yaw, Pitch = pitch, Roll = roll, Travel = c.Travel };
        }

        /// <summary>放在地面上（第一件，或者先摆着、再粘上去的）：底面贴着 y = 0，位置吸到格子上。返回它的编号。</summary>
        public int PlaceOnGround(int piece, float x, float z, float yaw, float pitch, float roll) { Parts.Add(OnGround(piece, x, z, yaw, pitch, roll)); return Parts.Count - 1; }

        /// <summary>
        /// 粘在第 target 件朝 normal 的那个面上（ARC-R228“粘表面”）：新零件沿着法线贴上去、正好挨着；沿着表面的位置是鼠标点的那一点（吸到格子上）。
        /// normal 是那个面朝外的方向（目标零件自己的一根轴，或者它的反方向）。返回新零件的编号。
        /// </summary>
        public int Attach(int piece, int target, Vec3 normal, Vec3 hit, float yaw, float pitch, float roll) { Parts.Add(Attached(piece, target, normal, hit, yaw, pitch, roll)); return Parts.Count - 1; }

        /// <summary>PlaceOnGround 会放成什么样（不放）：界面拿它画“拿在手上的那一件会落在哪”。</summary>
        public BlueprintPart OnGround(int piece, float x, float z, float yaw, float pitch, float roll)
        {
            var p = Make(piece, new Vec3(Round(x), 0f, Round(z)), yaw, pitch, roll);
            p.Pos = new Vec3(p.Pos.X, Extent(p, new Vec3(0f, 1f, 0f)), p.Pos.Z);
            return p;
        }

        /// <summary>Attach 会放成什么样（不放）。</summary>
        public BlueprintPart Attached(int piece, int target, Vec3 normal, Vec3 hit, float yaw, float pitch, float roll)
        {
            var t = Parts[target];
            var p = Make(piece, new Vec3(0f, 0f, 0f), yaw, pitch, roll);
            // 点的那一点在面上的位置：相对目标中心，去掉法线方向，剩下的两个方向吸到格子上，再放回面上
            Vec3 rel = hit - t.Pos;
            Vec3 lateral = rel - normal * Dot(rel, normal);
            lateral = new Vec3(Round(lateral.X), Round(lateral.Y), Round(lateral.Z));
            lateral = lateral - normal * Dot(lateral, normal);
            // 堡垒：墙接在墙头上（那个面不到 2 米宽）对齐中线，一排墙才是直的（Unity 第二十八次查看：手动挪过去的一段段前后错开）
            if (Fortress && !(p.Class == PartClass.Vehicle) && Math.Abs(normal.Y) < 0.5f)
            {
                var s = Solid.Of(t);
                if (t.Half.X <= NarrowFace) lateral = lateral - s.AxisX * Dot(lateral, s.AxisX);
                if (t.Half.Z <= NarrowFace) lateral = lateral - s.AxisZ * Dot(lateral, s.AxisZ);
            }
            Vec3 face = t.Pos + normal * Extent(t, normal) + lateral;
            p.Pos = face + normal * Extent(p, normal);
            // 移动组件粘在侧面上：底面对齐到整辆车最低的那一点（Claude 先定）——四个轮子各点各的高度，吸格子之后会高低不齐，
            // 而只有最低的那些才算贴地、才托重（ARC-R232、R236、R237）。对齐之后还得挨着它粘的那一件，挨不着就不对齐
            // 门（ARC-R307）总是立在地面上：点在墙的哪个高度都一样
            if (p.Class == PartClass.Door) { p.Pos = new Vec3(p.Pos.X, Extent(p, new Vec3(0f, 1f, 0f)), p.Pos.Z); return p; }
            // 堡垒的墙段、设施粘在别的零件侧面上：底面对齐它粘的那一件的底面（点在侧面的哪个高度都一样；Unity 里试出来的：按点的高度会沉到地下）。粘在顶面上照旧是摞上去
            if (Fortress && (p.Class == PartClass.Wall || p.Class == PartClass.Facility) && Math.Abs(normal.Y) < 0.5f)
            {
                var up = new Vec3(0f, 1f, 0f);
                p.Pos = new Vec3(p.Pos.X, t.Pos.Y - Extent(t, up) + Extent(p, up), p.Pos.Z);
                return p;
            }
            bool mover = p.Class == PartClass.Vehicle && VehicleSpec.IsMover(p.Vehicle);
            if (mover && Math.Abs(normal.Y) < 0.5f)
            {
                var up = new Vec3(0f, 1f, 0f);
                float lowest = float.MaxValue;
                foreach (var q in Parts) lowest = Math.Min(lowest, q.Pos.Y - Extent(q, up));
                float y = lowest + Extent(p, up), ty = Extent(t, up), py = Extent(p, up);
                if (y - py < t.Pos.Y + ty && y + py > t.Pos.Y - ty) p.Pos = new Vec3(p.Pos.X, y, p.Pos.Z);
            }
            return p;
        }

        /// <summary>零件沿着方向 n 伸出去多远（中心到它在 n 方向上最远的那一点）：按它转过之后的三根轴算。</summary>
        public static float Extent(BlueprintPart p, Vec3 n)
        {
            var s = Solid.Of(p);
            return Math.Abs(Dot(n, s.AxisX)) * p.Half.X + Math.Abs(Dot(n, s.AxisY)) * p.Half.Y + Math.Abs(Dot(n, s.AxisZ)) * p.Half.Z;
        }

        /// <summary>这些零件的外包范围（按转过之后的）。</summary>
        public static void Bounds(IEnumerable<BlueprintPart> parts, out Vec3 lo, out Vec3 hi)
        {
            lo = new Vec3(float.MaxValue, float.MaxValue, float.MaxValue); hi = new Vec3(float.MinValue, float.MinValue, float.MinValue);
            foreach (var p in parts)
            {
                float ex = Extent(p, new Vec3(1f, 0f, 0f)), ey = Extent(p, new Vec3(0f, 1f, 0f)), ez = Extent(p, new Vec3(0f, 0f, 1f));
                lo = new Vec3(Math.Min(lo.X, p.Pos.X - ex), Math.Min(lo.Y, p.Pos.Y - ey), Math.Min(lo.Z, p.Pos.Z - ez));
                hi = new Vec3(Math.Max(hi.X, p.Pos.X + ex), Math.Max(hi.Y, p.Pos.Y + ey), Math.Max(hi.Z, p.Pos.Z + ez));
            }
        }

        /// <summary>堡垒整个平移到外包范围的正中在原点（吸到格子上，高度不动）：拼装台上往一边一直拼，中心就偏了；存成蓝图以前调一次，摆进产区、进对局时中心才在建筑正中。grid：吸到多大的格子上。返回原点往哪边挪了多少。</summary>
        public Vec2 Recentre(float grid = Snap)
        {
            if (!Fortress || Parts.Count == 0) return new Vec2(0f, 0f);
            Vec3 lo, hi; Bounds(Parts, out lo, out hi);
            var shift = new Vec3(Round((lo.X + hi.X) * 0.5f, grid), 0f, Round((lo.Z + hi.Z) * 0.5f, grid));
            for (int i = 0; i < Parts.Count; i++) { var p = Parts[i]; p.Pos = p.Pos - shift; Parts[i] = p; }
            return new Vec2(shift.X, shift.Z);
        }

        /// <summary>转一下：axis 0 偏航（绕竖直轴）、1 俯仰、2 滚转；fine 时转 FineStep，否则 RotateStep；back 时反着转。</summary>
        public void Rotate(int i, int axis, bool fine, bool back)
        {
            var p = Parts[i];
            Turn(ref p.Yaw, ref p.Pitch, ref p.Roll, axis, fine, back);
            Parts[i] = p;
        }

        /// <summary>把一件放在第 i 件的位置（撤销拿下来的那一件）：后面的零件编号往后挪一位，关卡、家具跟着改。</summary>
        public void Insert(int i, BlueprintPart p)
        {
            Parts.Insert(i, p);
            Renumber(i, 1);
        }

        /// <summary>第 from 件和它后面的零件编号都挪了 by 位：挂的关卡、屋里的家具指的编号跟着挪。</summary>
        void Renumber(int from, int by)
        {
            for (int k = 0; k < Furniture.Count; k++) { var f = Furniture[k]; if (f.Part >= from) { f.Part += by; Furniture[k] = f; } }
            for (int k = 0; k < Inner.Count; k++) { var b = Inner[k]; if (b.Part >= from) { b.Part += by; Inner[k] = b; } }
        }

        public void Remove(int i)
        {
            // 挂关卡用的那块零件要被删：同一栋里还有别的建筑零件（外墙段、设施）就改指它，关卡还挂在这一栋上；没有了就取下
            int[] unitOf = Inner.Count > 0 ? UnitsOfParts() : null;
            for (int k = Inner.Count - 1; k >= 0; k--)
            {
                if (Inner[k].Part != i) continue;
                int other = -1;
                if (unitOf != null)
                    for (int j = 0; j < Parts.Count && other < 0; j++)
                        if (j != i && unitOf[j] == unitOf[i] && !Bake.IsAttachment(Parts[j])) other = j;   // 关卡挂在外墙、设施上，不挂在攻击组件、门、机关上
                if (other < 0) { Inner.RemoveAt(k); continue; }
                var b = Inner[k]; b.Part = other; Inner[k] = b;
            }
            Furniture.RemoveAll(f => f.Part == i);   // 这座设施没了，屋里的家具跟着没了
            Parts.RemoveAt(i);
            Renumber(i + 1, -1);   // 后面的零件编号往前挪一位
        }

        /// <summary>改一个机构开着时转多少、伸多少（转动关节一下 HingeStep 度，伸缩一下 SliderStep 米；dir 是 +1 或 -1）。不是机构的不改。</summary>
        public void ChangeTravel(int i, int dir)
        {
            var p = Parts[i];
            float lo, hi;
            if (!TravelRange(p.Vehicle, out lo, out hi)) return;
            p.Travel = Math.Max(lo, Math.Min(hi, p.Travel + dir * (p.Vehicle == VehicleKind.Slider ? SliderStep : HingeStep)));
            Parts[i] = p;
        }

        /// <summary>机构的行程能调到多少（转动关节、来回摆的是度，伸缩是米；占位）。不是机构返回 false。</summary>
        public static bool TravelRange(VehicleKind k, out float lo, out float hi)
        {
            lo = hi = 0f;
            if (k == VehicleKind.Hinge) { lo = -180f; hi = 180f; }
            else if (k == VehicleKind.Swing) { hi = 90f; }
            else if (k == VehicleKind.Slider) { lo = -4f; hi = 4f; }
            else return false;
            return true;
        }

        /// <summary>
        /// 玩家传上来的蓝图能不能收（服务器存之前查；代码审查 2026-12-14 A5）：每块零件都得是零件目录里的一种、尺寸与目录一致（ARC-R248“零件使用固定尺寸”），
        /// 机构的行程在能调的范围里；再按载具或堡垒的规矩查（VehicleSpec、FortSpec）。返回问题清单，空的是能收。
        /// 内置的蓝图（Vehicles.Buggy、内置堡垒）不是用目录搭的，不走这里。
        /// </summary>
        public static List<string> UploadProblems(Blueprint bp, bool fortress, MatchRuleSet rules, Func<string, LevelBlueprint> findLevel = null)
        {
            var problems = CatalogueProblems(bp, fortress);
            if (problems.Count > 0) return problems;
            if (fortress) problems.AddRange(Sim.FortSpec.Of(bp, rules, findLevel).Problems);
            else problems.AddRange(VehicleSpec.Of(bp, rules.Vehicles).Problems);
            return problems;
        }

        /// <summary>
        /// 零件都是目录里的、尺寸对、机构走的距离在范围里（ARC-R248）：不合这几条的蓝图存不了（不是编辑器搭出来的）。
        /// 合了这几条、但不合堡垒或载具的规矩（UploadProblems 剩下的那些）的照样存得了，只是不能分享（TPL-R53）。
        /// </summary>
        public static List<string> CatalogueProblems(Blueprint bp, bool fortress)
        {
            var problems = new List<string>();
            var pieces = fortress ? FortCatalogue : Catalogue;
            for (int i = 0; i < bp.Parts.Length && problems.Count == 0; i++)
            {
                var p = bp.Parts[i];
                bool known = PieceIndex(pieces, p) >= 0;
                float lo, hi;
                if (!known) problems.Add("part " + i + " is not a piece from the catalogue (pieces have fixed sizes)");
                else if (p.Class == PartClass.Vehicle && TravelRange(p.Vehicle, out lo, out hi) && (p.Travel < lo || p.Travel > hi)) problems.Add("part " + i + " moves further than a " + p.Vehicle.ToString().ToLowerInvariant() + " can (" + lo.ToString("0") + " to " + hi.ToString("0") + ")");
            }
            return problems;
        }

        /// <summary>这块零件是目录里的第几件（种类、尺寸都对上）；没有返回 -1。</summary>
        public static int PieceIndex(VehiclePiece[] pieces, BlueprintPart p) { return Array.FindIndex(pieces, c => c.Class == p.Class && c.Facility == p.Kind && c.Kind == p.Vehicle && SameSize(c.Half, p.Half)); }

        static bool SameSize(Vec3 a, Vec3 b) { return Math.Abs(a.X - b.X) < 1e-3f && Math.Abs(a.Y - b.Y) < 1e-3f && Math.Abs(a.Z - b.Z) < 1e-3f; }

        /// <summary>编辑器里的“开关”（ARC-R270：搭建时运动机构可以通过开关控制）：全车的机构走到 f（0 全关、1 全开）时零件在哪（编辑器里的位置，不挪原点）。</summary>
        public Blueprint Preview(float f) { return Preview(f, 0f); }

        /// <summary>同上，再加上来回摆的机构摆到 swing（-1 到 1）。堡垒模式按堡垒的规矩定哪一边不动（VehicleRig 的 fortress）。</summary>
        public Blueprint Preview(float f, float swing)
        {
            var bp = new Blueprint { Name = SafeName(Name), Version = 1, Parts = Parts.ToArray() };
            var rig = new VehicleRig(bp, Fortress);
            if (!rig.HasJoints || (f == 0f && swing == 0f)) return bp;
            // 载具：Pose 把最低点挪到 y = 0；编辑器里本来最低点就在地面上，所以只差这一截（全关时为 0）。堡垒不挪
            return rig.Pose(f, swing);
        }

        /// <summary>
        /// 堡垒模式：浮空组升到各自高度的 k 成（0 在地面、1 升到头）时零件在哪——对局里开局就浮在这个高度（ARC-R436）。
        /// liftGroup 是每件属于第几个浮空组、height 是每组浮多高（FortSpec.LiftGroup、LiftHeight）；与对局里抬起来是同一个意思（Bake.Lift：整组只改高度）。只给编辑器看样子。
        /// </summary>
        public List<BlueprintPart> Lifted(int[] liftGroup, float[] height, float k)
        {
            var parts = new List<BlueprintPart>(Parts);
            for (int i = 0; i < parts.Count && liftGroup != null && i < liftGroup.Length; i++)
            {
                if (liftGroup[i] < 0) continue;
                var p = parts[i]; p.Pos = new Vec3(p.Pos.X, p.Pos.Y + height[liftGroup[i]] * k, p.Pos.Z); parts[i] = p;
            }
            return parts;
        }

        /// <summary>
        /// 给第 part 件所在的浮空组定浮空高度（ARC-R436、R437：粘上了浮空组件的外墙可以被纵向拖动）：这一组里每件浮空组件都记成这个高度，
        /// 吸到 FloatHeightStep 的档上、夹在 FloatHeightMin 到 FloatHeight 之间。返回定成了多少；这一件不在浮空组里返回 0、什么都不改。
        /// </summary>
        public float SetFloatHeight(int[] liftGroup, int part, float height, FortRules f)
        {
            if (liftGroup == null || (uint)part >= (uint)liftGroup.Length || liftGroup[part] < 0) return 0f;
            float h = Math.Max(f.FloatHeightMin, Math.Min(f.FloatHeight, (float)Math.Round(height / f.FloatHeightStep) * f.FloatHeightStep));
            for (int i = 0; i < Parts.Count && i < liftGroup.Length; i++)
            {
                if (liftGroup[i] != liftGroup[part] || !Bake.IsFloat(Parts[i])) continue;
                var p = Parts[i]; p.Travel = h; Parts[i] = p;
            }
            return h;
        }

        /// <summary>
        /// 一条射线最先碰到哪一件、碰到的那个面朝哪（零件自己的轴或其反方向）、碰到的那一点。没碰到返回 -1。
        /// 界面用它选零件、找要粘的面。
        /// </summary>
        public int Ray(Vec3 origin, Vec3 dir, out Vec3 hit, out Vec3 normal)
        {
            hit = new Vec3(0f, 0f, 0f); normal = new Vec3(0f, 1f, 0f);
            int best = -1; float bestT = float.MaxValue;
            for (int i = 0; i < Parts.Count; i++)
            {
                float t; Vec3 n;
                if (!RayBox(origin, dir, Parts[i], out t, out n) || t >= bestT) continue;
                bestT = t; best = i; normal = n; hit = origin + dir * t;
            }
            return best;
        }

        /// <summary>一条射线从外面碰到这一件：走多远（t 倍 dir）、碰到的面朝哪。零件和家具（FurnitureRay）都用它。</summary>
        static bool RayBox(Vec3 origin, Vec3 dir, BlueprintPart p, out float t, out Vec3 normal)
        {
            var s = Solid.Of(p);
            Vec3[] axes = { s.AxisX, s.AxisY, s.AxisZ }; float[] half = { p.Half.X, p.Half.Y, p.Half.Z };
            Vec3 o = origin - p.Pos;
            float t1 = float.MaxValue; int enterAxis = -1; float enterSign = 0f;
            t = float.MinValue; normal = new Vec3(0f, 1f, 0f);
            for (int a = 0; a < 3; a++)
            {
                float od = Dot(o, axes[a]), dd = Dot(dir, axes[a]);
                if (Math.Abs(dd) < 1e-6f) { if (Math.Abs(od) > half[a]) return false; continue; }
                float ta = (-half[a] - od) / dd, tb = (half[a] - od) / dd;
                float sign = -1f;
                if (ta > tb) { float x = ta; ta = tb; tb = x; sign = 1f; }
                if (ta > t) { t = ta; enterAxis = a; enterSign = sign; }
                if (tb < t1) t1 = tb;
                if (t > t1) return false;
            }
            if (t1 < 0f || enterAxis < 0 || t < 0f) return false;
            normal = axes[enterAxis] * enterSign;
            return true;
        }

        /// <summary>
        /// 变成蓝图：整体挪到车底在 y = 0、前后左右居中（零件间的相对位置不变）。VehicleSpec 把原点当作车底中心的地面。
        /// 空的时候是一份没有零件的蓝图（验证会说“需要零件”）。
        /// </summary>
        public Blueprint ToBlueprint()
        {
            var parts = Parts.ToArray();
            // 堡垒不挪：编辑器的原点就是堡垒的中心、地面（与内置蓝图一样），摆在哪个方位对局里就在哪个方位
            if (parts.Length > 0 && !Fortress)
            {
                Vec3 lo, hi; Bounds(parts, out lo, out hi);
                Vec3 shift = new Vec3(Round((lo.X + hi.X) * 0.5f), lo.Y, Round((lo.Z + hi.Z) * 0.5f));
                for (int i = 0; i < parts.Length; i++) parts[i].Pos = parts[i].Pos - shift;
            }
            return new Blueprint { Name = SafeName(Name), Version = 1, Parts = parts, Inner = Fortress ? Inner.ToArray() : new BuildingLevel[0], Furniture = Fortress ? Furniture.ToArray() : new Furnishing[0] };
        }

        public static VehicleEditor FromBlueprint(Blueprint bp)
        {
            bool fort = false;
            foreach (var p in bp.Parts) if (p.Class != PartClass.Vehicle) fort = true;   // 有外墙或功能设施的是堡垒
            var e = new VehicleEditor(fort) { Name = bp.Name };
            foreach (var p in bp.Parts) e.Parts.Add(p);
            if (fort) foreach (var b in bp.Inner) e.Inner.Add(b);
            if (fort) e.Furniture.AddRange(bp.Furniture);
            return e;
        }

        /// <summary>此刻这一份的验证与性能（P6、ARC-R231 至 R237）：编辑器边搭边显示。</summary>
        public VehicleSpec Spec(VehicleRules r) { return VehicleSpec.Of(ToBlueprint(), r); }

        /// <summary>堡垒模式的验证（ARC-R302）：编辑器边搭边显示，存的时候服务器再查一次。</summary>
        public FortSpec FortSpec(MatchRuleSet rules, Func<string, LevelBlueprint> findLevel = null) { return Sim.FortSpec.Of(ToBlueprint(), rules, findLevel); }

        /// <summary>蓝图的名字只用字母、数字、- 和 _（文本里名字后面跟着空格分隔的版本号）。空的叫 vehicle。</summary>
        public static string SafeName(string name)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in name ?? "") sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Length == 0 ? "vehicle" : sb.ToString();   // 堡垒也走这里（编辑器给堡垒的默认名字是 my-fortress，不会是空的）
        }

        static float Round(float v, float grid = Snap) { return (float)Math.Round(v / grid) * grid; }
        static float Dot(Vec3 a, Vec3 b) { return a.X * b.X + a.Y * b.Y + a.Z * b.Z; }
    }
}
