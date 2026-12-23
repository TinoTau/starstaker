// 蓝图试验场的拼装台（STN-R61“蓝图试验场接入蓝图编辑器……建造方式照《王国之泪》：举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西”、
// R84.3、R85“先载具”“旁观的人没有好友在拼时随机看一个正在拼的人，没人拼就空着”、R86 三条照做：只拼在大厅中央、草稿每种一份存服务器、拼和保存不收素材）。
// 这里是数据和规矩：一个人正在拼的那一份草稿（零件列表、手上拿着的那一件），能收哪些零件；拼装台在哪、谁算在蓝图试验场里。
// 对局宿主把每一步（加一件、拆一件、手上那件转了）收进来、存到服务器、发给旁观的人（Net/ArenaHost.Assembly.cs）；粘在哪个面、怎么转照旧是 VehicleEditor（不另写一套）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>拼的是哪一种蓝图（STN-R85.1：先载具，之后建筑，最后横版关卡；STN-R142：箱庭关卡单独一种、单独一份草稿）。</summary>
    public enum AssemblyKind : byte { Vehicle = 0, Fort = 1, Level = 2, BoxLevel = 3 }

    /// <summary>一个人正在拼的那一份（草稿）：零件按拼上去的先后；手上拿着的那一件（旁观的人也看得到它转成什么样）。</summary>
    public sealed partial class AssemblyDraft
    {
        public const int Kinds = 4;            // AssemblyKind 有几种
        public const int MaxParts = 200;       // 一份载具草稿最多几件（占位）；建筑是 FortSpec.MaxParts（STN-R126.1）
        public const float MaxReach = 10f;     // 载具的零件离台面正中最远多少米（占位：载具没有这么大）；建筑是 FortSpec.MaxHalf
        public const int MaxTextChars = 48 * 1024; // 一份蓝图的文本最长多少：草稿、服务器收上传是同一个数（占位：600 件零件；整份发给客户端时一条消息装得下）
        public const string DraftName = "draft";

        public readonly AssemblyKind Kind;
        /// <summary>零件、挂的内部关卡、屋里的家具都在这一份编辑器里：拆一件时跟着改编号是它做的（VehicleEditor.Remove），不另写。</summary>
        readonly VehicleEditor ed;
        public List<BlueprintPart> Parts { get { return ed.Parts; } }
        /// <summary>建筑：哪几栋挂了内部关卡（ARC-R203、R211）、设施屋里摆的家具（ARC-R445、R446）。载具两样都是空的。</summary>
        public List<BuildingLevel> Inner { get { return ed.Inner; } }
        public List<Furnishing> Furniture { get { return ed.Furniture; } }
        /// <summary>这一种最多几件、零件离台面正中最远多少米。</summary>
        public int Limit { get { return LimitOf(Kind); } }
        public static int LimitOf(AssemblyKind kind) { return kind == AssemblyKind.Fort ? FortSpec.MaxParts : MaxParts; }
        float Reach { get { return Kind == AssemblyKind.Fort ? FortSpec.MaxHalf : MaxReach; } }
        /// <summary>手上拿着一件（Held）时它此刻的样子：粘得上的话是会粘成的样子，粘不上是悬在手上的样子。不存服务器。</summary>
        public bool Held; public BlueprintPart HeldPart;

        public AssemblyDraft(AssemblyKind kind) { Kind = kind; ed = new VehicleEditor(kind == AssemblyKind.Fort) { Name = DraftName }; if (IsLevel(kind)) ClearLevel(); }

        /// <summary>这一件能不能进这份草稿：数都是正常的数、离台面正中不太远、是零件目录里的一种（尺寸对、机构的行程在范围里，ARC-R248）。能返回 null。</summary>
        public string PartProblem(BlueprintPart p)
        {
            if (IsLevel(Kind)) return "a level is changed as a whole";
            foreach (float v in new[] { p.Pos.X, p.Pos.Y, p.Pos.Z, p.Half.X, p.Half.Y, p.Half.Z, p.Yaw, p.Pitch, p.Roll, p.Travel })
                if (float.IsNaN(v) || float.IsInfinity(v)) return "a part with a broken number";
            if (Math.Abs(p.Pos.X) > Reach || Math.Abs(p.Pos.Z) > Reach || p.Pos.Y < -1f || p.Pos.Y > 2f * Reach) return "too far from the middle of the assembly pad";
            var bad = VehicleEditor.CatalogueProblems(new Blueprint { Name = DraftName, Parts = new[] { p } }, Kind == AssemblyKind.Fort);
            return bad.Count > 0 ? "not a piece from the parts library" : null;
        }

        /// <summary>拼上一件，排在第 index 件（撤销拆掉的那一件时放回原来的位置；平时是最后）。不收返回原因，什么都不变。</summary>
        public string Add(int index, BlueprintPart p)
        {
            if (Parts.Count >= Limit) return "a draft holds at most " + Limit + " parts";
            if (index < 0 || index > Parts.Count) return "no such place in the draft";
            string why = PartProblem(p);
            if (why != null) return why;
            p.Group = -1; ed.Insert(index, p);
            if (ToText().Length > MaxTextChars) { ed.Remove(index); return TooLarge; }   // 存不下、发不下的不收
            return null;
        }

        /// <summary>拆掉第 index 件（拿下来重举、撤销拼上的那一件）。</summary>
        public string Remove(int index)
        {
            if (index < 0 || index >= Parts.Count) return "no such part in the draft";
            ed.Remove(index);   // 挂在它身上的关卡改指同一栋的别的零件，屋里的家具跟着没了
            return null;
        }

        public void Clear() { Parts.Clear(); Inner.Clear(); Furniture.Clear(); if (IsLevel(Kind)) ClearLevel(); }

        const string TooLarge = "the draft is too large";

        /// <summary>
        /// 建筑挂的关卡和屋里的家具整个换成 text 里的（蓝图文本，只有 inner、furn 行，没有零件）：在客户端改好了整份发来，撤销也是它。不收返回原因，什么都不变。
        /// 只查指的零件对不对；关卡在不在、家具出没出屋，存蓝图时照老规矩查（FortSpec）。
        /// </summary>
        public string SetExtras(string text)
        {
            if (Kind != AssemblyKind.Fort) return "only buildings have inner levels and furniture";
            Blueprint bp; string why = Read(text, out bp);
            if (why != null) return why;
            if (bp.Parts.Length > 0) return "the levels and furniture come without parts";
            why = ExtrasProblem(bp, Parts.Count, i => Parts[i]);
            if (why != null) return why;
            if (new Blueprint { Name = DraftName, Parts = Parts.ToArray(), Inner = bp.Inner, Furniture = bp.Furniture }.ToText().Length > MaxTextChars) return TooLarge;
            Inner.Clear(); Inner.AddRange(bp.Inner); Furniture.Clear(); Furniture.AddRange(bp.Furniture);
            return null;
        }

        /// <summary>关卡和家具那一半的文本（SetExtras 读的就是它）。</summary>
        public string ExtrasText() { return ExtrasText(ed); }
        public static string ExtrasText(VehicleEditor e) { return new Blueprint { Name = DraftName, Inner = e.Inner.ToArray(), Furniture = e.Furniture.ToArray() }.ToText(); }

        static string ExtrasProblem(Blueprint bp, int parts, Func<int, BlueprintPart> part)
        {
            foreach (var b in bp.Inner) if (b.Part < 0 || b.Part >= parts || part(b.Part).Class == PartClass.Vehicle) return "an inner level hangs on part " + b.Part + ", which is not a wall or a facility";
            foreach (var f in bp.Furniture) if (f.Part < 0 || f.Part >= parts || part(f.Part).Class != PartClass.Facility) return "furniture stands in part " + f.Part + ", which is not a facility";
            return null;
        }

        static string Read(string text, out Blueprint bp)
        {
            bp = null;
            if (text == null || text.Length > MaxTextChars) return TooLarge;
            try { bp = Blueprint.Parse(text); return null; }
            catch (FormatException e) { return "not a blueprint: " + e.Message; }
            catch (ArgumentException e) { return "not a blueprint: " + e.Message; }
        }

        /// <summary>换成一整份（读服务器存着的草稿、打开存过的蓝图接着拼、清空）：文本是蓝图文本；有一件不收就整份不收，什么都不变。</summary>
        public string Set(string text)
        {
            if (IsLevel(Kind)) return SetLevel(text);
            Blueprint bp; string why = Read(text, out bp);
            if (why != null) return why;
            if (bp.Parts.Length > Limit) return "a draft holds at most " + Limit + " parts";
            foreach (var p in bp.Parts) { why = PartProblem(p); if (why != null) return why; }
            if (Kind != AssemblyKind.Fort && bp.Inner.Length + bp.Furniture.Length > 0) return "only buildings have inner levels and furniture";
            why = ExtrasProblem(bp, bp.Parts.Length, i => bp.Parts[i]);
            if (why != null) return why;
            Clear();
            foreach (var p in bp.Parts) { var q = p; q.Group = -1; Parts.Add(q); }
            Inner.AddRange(bp.Inner); Furniture.AddRange(bp.Furniture);
            return null;
        }

        /// <summary>存服务器用的文本（蓝图文本，名字是 draft）。</summary>
        public string ToText() { return IsLevel(Kind) ? Level.ToText() : ToText(ed); }
        /// <summary>一份编辑器里的写成草稿的文本（零件的位置原样，不挪到正中）：客户端改了好几件零件（浮空高度）整份发回来用。</summary>
        public static string ToText(VehicleEditor e) { return new Blueprint { Name = DraftName, Parts = e.Parts.ToArray(), Inner = e.Inner.ToArray(), Furniture = e.Furniture.ToArray() }.ToText(); }

        /// <summary>建筑：原点挪到正中（吸到 grid 米的格子上，零件自己不动）；返回原点挪了多少（抬起整体用，LooseFort.Lift）。</summary>
        public Vec2 Recentre(float grid) { return ed.Recentre(grid); }
        /// <summary>整个绕原点转 deg 度（抬着的放下时用）。</summary>
        public void Turn(float deg) { for (int i = 0; i < Parts.Count; i++) Parts[i] = ZoneFort.Turned(Parts[i], deg); }

        /// <summary>按这份草稿开一个编辑器（算粘在哪、验证、存成蓝图都用它）。关卡没有零件：给一个空的（它用 LevelEditor.FromBlueprint(Level)）。</summary>
        public VehicleEditor Editor(string name)
        {
            var e = new VehicleEditor(Kind == AssemblyKind.Fort) { Name = name ?? DraftName };
            e.Parts.AddRange(Parts); e.Inner.AddRange(Inner); e.Furniture.AddRange(Furniture);
            return e;
        }
    }

    /// <summary>
    /// 一处拼装台：台面正中（地面坐标）、台面多高、半边长；是不是空间站里固定的台子（蓝图试验场、安保测试房间；否则是游历里随地拼的那一块）。
    /// 拼的东西的原点就在台面正中；人离台边多近算站在跟前、谁看得到台上的东西，都由它说。
    /// </summary>
    public struct AssemblySpot
    {
        public Vec2 Centre; public float Top, Half; public bool Lab;

        /// <summary>p 离台边 reach 米以内。</summary>
        public bool Near(Vec2 p, float reach)
        {
            float dx = Math.Max(0f, Math.Abs(p.X - Centre.X) - Half), dz = Math.Max(0f, Math.Abs(p.Z - Centre.Z) - Half);
            return dx * dx + dz * dz <= reach * reach;
        }

        /// <summary>站在 p 的人看不看得到台上的东西：空间站里的台子是它那一整间房（STN-R61“别的玩家走近能看到”）；游历里是 FieldWatch 米以内。</summary>
        public bool Watches(Vec2 p) { return Lab ? StationLayout.SameRoom(p, Centre) : Vec2.DistSq(p, Centre) <= AssemblyPad.FieldWatch * AssemblyPad.FieldWatch; }

        /// <summary>
        /// 台上的东西画成多大、哪一点摆在台面正中（STN-R126.1“在用户搭建超过台子边界时把已经搭建的内容进行缩放”）：拼得超出台子，就整个缩小到正好占满、摆在正中。
        /// 建筑从一半大小（FortScale）起，堆高了也算超出（一段墙就有 6 米高，按原大会挡住整个画面：Unity 第二十八次查看）。
        /// 只看零件，拼的人和旁观的人算出来一样，不用另发。游历里按真的大小。
        /// </summary>
        public AssemblyFit Fit(AssemblyKind kind, List<BlueprintPart> parts)
        {
            var f = new AssemblyFit { Spot = this, Scale = 1f };
            if (!Lab) return f;
            bool fort = kind == AssemblyKind.Fort;
            if (fort) f.Scale = FortScale;
            if (parts.Count == 0 || (!fort && ZoneFort.Reach(parts) <= Half)) return f;
            Vec3 lo, hi; VehicleEditor.Bounds(parts, out lo, out hi);
            f.Mid = new Vec2((lo.X + hi.X) * 0.5f, (lo.Z + hi.Z) * 0.5f);
            float reach = Math.Max(hi.X - lo.X, hi.Z - lo.Z) * 0.5f;
            if (fort) reach = Math.Max(reach, hi.Y);
            f.Scale = Math.Min(f.Scale, Half / reach);
            return f;
        }
        public const float FortScale = 0.5f;
    }

    /// <summary>
    /// 台上的东西怎么摆（AssemblySpot.Fit）：画成 Scale 倍，拼的东西自己的坐标里 Mid 那一点在台面正中。拼的东西的坐标和地面坐标之间都由它换。
    /// 手：站在 person 的人朝台子正中的方向往左偏 swing 弧度，伸出去 reach 米（世界里的米），离台面 up 米（拼的东西自己的米）；不跟人的朝向
    /// （Unity 查看 r567：俯视时朝向跟着鼠标，鼠标一挪到按钮上手就跑了）——绕着台子走到哪一边，手就在哪一边。
    /// </summary>
    public struct AssemblyFit
    {
        public AssemblySpot Spot; public float Scale; public Vec2 Mid;

        public Vec3 Hand(Vec2 person, float swing, float reach, float up)
        {
            float a = Toward(person) + swing;
            return new Vec3((person.X + (float)Math.Cos(a) * reach - Spot.Centre.X) / Scale + Mid.X, up, (person.Z + (float)Math.Sin(a) * reach - Spot.Centre.Z) / Scale + Mid.Z);
        }

        /// <summary>Hand 反过来：手要在 at（拼的东西自己的坐标），该偏多少、伸多远。点台面手就过去、拼的东西缩小以后手留在原处都用它。</summary>
        public void Aim(Vec2 person, Vec3 at, out float swing, out float reach)
        {
            float dx = Spot.Centre.X + (at.X - Mid.X) * Scale - person.X, dz = Spot.Centre.Z + (at.Z - Mid.Z) * Scale - person.Z;
            reach = (float)Math.Sqrt(dx * dx + dz * dz);
            swing = reach < 1e-4f ? 0f : (float)Math.Atan2(dz, dx) - Toward(person);
        }

        float Toward(Vec2 person) { return (float)Math.Atan2(Spot.Centre.Z - person.Z, Spot.Centre.X - person.X); }
    }

    /// <summary>
    /// 拼装台在哪（空间站里两处：蓝图试验场正中拼载具、建筑，STN-R86.1；内部世界安保测试房间正中拼横版、箱庭关卡，STN-R145；STN-R93：游历里随时随地拼——按“拼装”键时人脚前的那一块空地，拼到不拼为止都在那里）。
    /// 对局宿主定下每个人的那一处（Here），发给他自己和看着他的人。
    /// </summary>
    public static class AssemblyPad
    {
        public const string Name = "assembly pad";
        public const float Height = 0.3f;     // 蓝图试验场那块台子多高：拼的东西的底面在台面上
        public const float KeepReach = 6f;    // 拼着的人离台边多远就算走开了（不拼了）：比走到跟前（StationProps.Reach）宽一些，绕着台子走不会断
        public const float FieldHalf = 2.5f;  // 游历里随地拼的那一块半边长（占位：一辆普通的车放得下）
        public const float FieldWatch = 20f;  // 游历里多近的人看得到别人在拼的东西（占位）

        /// <summary>空间站 room 这种房间里的那块台子在摆设表里的那一项。</summary>
        static StationProp PropIn(StationRoomKind room)
        {
            int k = Array.FindIndex(StationProps.All, x => x.Use == StationUse.Assembly && StationLayout.KindOf(x.Ring, x.Room) == room);
            if (k < 0) throw new InvalidOperationException("the " + room + " room has no assembly pad");
            return StationProps.All[k];
        }
        static AssemblySpot SpotIn(StationRoomKind room) { var t = PropIn(room); return new AssemblySpot { Centre = t.Centre, Top = Height, Half = t.HalfAlong, Lab = true }; }

        /// <summary>蓝图试验场那块台子在空间站摆设表里的那一项。</summary>
        public static StationProp Prop { get { return PropIn(StationRoomKind.Blueprint); } }
        /// <summary>蓝图试验场的那一处：拼载具、建筑。</summary>
        public static readonly AssemblySpot Lab = SpotIn(StationRoomKind.Blueprint);
        /// <summary>内部世界安保测试房间的那一处：拼横版、箱庭关卡（STN-R145）。</summary>
        public static readonly AssemblySpot Levels = SpotIn(StationRoomKind.Security);

        /// <summary>空间站里 kind 这一种在哪一处拼。</summary>
        public static AssemblySpot For(AssemblyKind kind) { return AssemblyDraft.IsLevel(kind) ? Levels : Lab; }
        /// <summary>站在 p 的人在不在拼关卡的那间房里。</summary>
        public static bool InLevelRoom(Vec2 p) { return StationLayout.SameRoom(p, Levels.Centre); }

        /// <summary>这一局能拼：空间站（蓝图试验场那一处），或者产区的游历（STN-R93.1：自己的、别人的产区都行；对局里、占领时不行）。</summary>
        public static bool Possible(MatchRuleSet rules) { return rules.Name == StationLayout.Name || Field(rules); }
        /// <summary>这一局是产区的游历（随地拼的那一种）。</summary>
        public static bool Field(MatchRuleSet r) { return r.ArriveByShip && !r.Pve.Active && !r.Pve.Ship && !r.Pve.Pvp; }

        /// <summary>
        /// 游历里人站在 pos、朝着 facing（弧度）按“拼装”键：脚前那一块（中心在人前面 FieldHalf + 1.5 米，高度是那里的地面）。
        /// 脚前被墙、建筑挡着：从前面往两边一格一格（45 度）转着找，身边哪一边空着就在哪一边拼（Unity 查看 r574：用鼠标点“拼装”键时人朝着按钮，
        /// 脚前总是屏幕右上方，转不了身）。八个方向都挡着才返回原因；行返回 null。
        /// </summary>
        public static string Here(Terrain t, Vec2 pos, float facing, out AssemblySpot spot)
        {
            float d = FieldHalf + 1.5f;
            for (int k = 0; k < 8; k++)
            {
                float a = facing + (float)Math.PI / 4f * ((k + 1) / 2) * (k % 2 == 0 ? 1f : -1f);   // 0、-45、+45、-90、+90、-135、+135、180 度
                var c = new Vec2(pos.X + (float)Math.Cos(a) * d, pos.Z + (float)Math.Sin(a) * d);
                spot = new AssemblySpot { Centre = c, Top = t.FieldHeight(c.X, c.Z), Half = FieldHalf, Lab = false };
                if (!t.CircleBlocked(Terrain.MainRoom, c.X, c.Z, FieldHalf)) return null;
            }
            spot = default(AssemblySpot);
            return "there is no open ground around you: walk to an open spot";
        }
    }
}
