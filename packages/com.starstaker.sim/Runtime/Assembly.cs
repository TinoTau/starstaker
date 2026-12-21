// 蓝图试验场的拼装台（STN-R61“蓝图试验场接入蓝图编辑器……建造方式照《王国之泪》：举起、旋转、拼上……拼装位置在大厅中央，别的玩家走近能看到他在拼的东西”、
// R84.3、R85“先载具”“旁观的人没有好友在拼时随机看一个正在拼的人，没人拼就空着”、R86 三条照做：只拼在大厅中央、草稿每种一份存服务器、拼和保存不收素材）。
// 这里是数据和规矩：一个人正在拼的那一份草稿（零件列表、手上拿着的那一件），能收哪些零件；拼装台在哪、谁算在蓝图试验场里。
// 对局宿主把每一步（加一件、拆一件、手上那件转了）收进来、存到服务器、发给旁观的人（Net/ArenaHost.Assembly.cs）；粘在哪个面、怎么转照旧是 VehicleEditor（不另写一套）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>拼的是哪一种蓝图（STN-R85.1：先载具，之后建筑，最后横版关卡）。</summary>
    public enum AssemblyKind : byte { Vehicle = 0 }

    /// <summary>一个人正在拼的那一份（草稿）：零件按拼上去的先后；手上拿着的那一件（旁观的人也看得到它转成什么样）。</summary>
    public sealed class AssemblyDraft
    {
        public const int MaxParts = 200;       // 一份草稿最多几件（占位）
        public const float MaxReach = 10f;     // 零件离台面正中最远多少米（占位：载具没有这么大）
        public const int MaxTextChars = 40000; // 草稿的文本最长多少（存服务器、整份换的时候查）
        public const string DraftName = "draft";

        public readonly AssemblyKind Kind;
        public readonly List<BlueprintPart> Parts = new List<BlueprintPart>();
        /// <summary>手上拿着一件（Held）时它此刻的样子：粘得上的话是会粘成的样子，粘不上是悬在手上的样子。不存服务器。</summary>
        public bool Held; public BlueprintPart HeldPart;

        public AssemblyDraft(AssemblyKind kind) { Kind = kind; }

        /// <summary>这一件能不能进这份草稿：数都是正常的数、离台面正中不太远、是零件目录里的一种（尺寸对、机构的行程在范围里，ARC-R248）。能返回 null。</summary>
        public string PartProblem(BlueprintPart p)
        {
            foreach (float v in new[] { p.Pos.X, p.Pos.Y, p.Pos.Z, p.Half.X, p.Half.Y, p.Half.Z, p.Yaw, p.Pitch, p.Roll, p.Travel })
                if (float.IsNaN(v) || float.IsInfinity(v)) return "a part with a broken number";
            if (Math.Abs(p.Pos.X) > MaxReach || Math.Abs(p.Pos.Z) > MaxReach || p.Pos.Y < -1f || p.Pos.Y > 2f * MaxReach) return "too far from the middle of the assembly pad";
            var bad = VehicleEditor.CatalogueProblems(new Blueprint { Name = DraftName, Parts = new[] { p } }, Kind != AssemblyKind.Vehicle);
            return bad.Count > 0 ? "not a piece from the parts library" : null;
        }

        /// <summary>拼上一件，排在第 index 件（撤销拆掉的那一件时放回原来的位置；平时是最后）。不收返回原因，什么都不变。</summary>
        public string Add(int index, BlueprintPart p)
        {
            if (Parts.Count >= MaxParts) return "a draft holds at most " + MaxParts + " parts";
            if (index < 0 || index > Parts.Count) return "no such place in the draft";
            string why = PartProblem(p);
            if (why != null) return why;
            p.Group = -1; Parts.Insert(index, p);
            return null;
        }

        /// <summary>拆掉第 index 件（拿下来重举、撤销拼上的那一件）。</summary>
        public string Remove(int index)
        {
            if (index < 0 || index >= Parts.Count) return "no such part in the draft";
            Parts.RemoveAt(index);
            return null;
        }

        /// <summary>换成一整份（读服务器存着的草稿、打开存过的蓝图接着拼、清空）：文本是蓝图文本；有一件不收就整份不收，什么都不变。</summary>
        public string Set(string text)
        {
            if (text == null || text.Length > MaxTextChars) return "the draft is too large";
            Blueprint bp;
            try { bp = Blueprint.Parse(text); }
            catch (FormatException e) { return "not a blueprint: " + e.Message; }
            catch (ArgumentException e) { return "not a blueprint: " + e.Message; }
            if (bp.Parts.Length > MaxParts) return "a draft holds at most " + MaxParts + " parts";
            foreach (var p in bp.Parts) { string why = PartProblem(p); if (why != null) return why; }
            Parts.Clear();
            foreach (var p in bp.Parts) { var q = p; q.Group = -1; Parts.Add(q); }
            return null;
        }

        /// <summary>存服务器用的文本（蓝图文本，名字是 draft）。</summary>
        public string ToText() { return new Blueprint { Name = DraftName, Parts = Parts.ToArray() }.ToText(); }

        /// <summary>按这份草稿开一个载具编辑器（算粘在哪、验证、存成蓝图都用它）。</summary>
        public VehicleEditor Editor(string name)
        {
            var e = new VehicleEditor(Kind != AssemblyKind.Vehicle) { Name = name ?? DraftName };
            e.Parts.AddRange(Parts);
            return e;
        }
    }

    /// <summary>
    /// 一处拼装台：台面正中（地面坐标）、台面多高、半边长；是不是蓝图试验场的那一处（否则是游历里随地拼的那一块）。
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

        /// <summary>站在 p 的人看不看得到台上的东西：蓝图试验场是整间房（STN-R61“别的玩家走近能看到”）；游历里是 FieldWatch 米以内。</summary>
        public bool Watches(Vec2 p) { return Lab ? AssemblyPad.InLab(p) : Vec2.DistSq(p, Centre) <= AssemblyPad.FieldWatch * AssemblyPad.FieldWatch; }

        /// <summary>地面坐标（x, z）加高度 y：换到拼的东西自己的坐标（原点在台面正中）。</summary>
        public Vec3 ToDraft(Vec2 p, float y) { return new Vec3(p.X - Centre.X, y - Top, p.Z - Centre.Z); }
    }

    /// <summary>
    /// 拼装台在哪（STN-R86.1：蓝图试验场只有大厅中央一处；STN-R93：游历里随时随地拼——按“拼装”键时人脚前的那一块空地，拼到不拼为止都在那里）。
    /// 对局宿主定下每个人的那一处（Here），发给他自己和看着他的人。
    /// </summary>
    public static class AssemblyPad
    {
        public const string Name = "assembly pad";
        public const float Height = 0.3f;     // 蓝图试验场那块台子多高：拼的东西的底面在台面上
        public const float KeepReach = 6f;    // 拼着的人离台边多远就算走开了（不拼了）：比走到跟前（StationProps.Reach）宽一些，绕着台子走不会断
        public const float FieldHalf = 2.5f;  // 游历里随地拼的那一块半边长（占位：一辆普通的车放得下）
        public const float FieldWatch = 20f;  // 游历里多近的人看得到别人在拼的东西（占位）
        static int prop = -1;

        /// <summary>蓝图试验场那块台子在空间站摆设表里的哪一项。</summary>
        public static StationProp Prop
        {
            get
            {
                if (prop < 0) prop = Array.FindIndex(StationProps.All, x => x.Use == StationUse.Assembly);
                if (prop < 0) throw new InvalidOperationException("the station has no assembly pad");
                return StationProps.All[prop];
            }
        }

        /// <summary>蓝图试验场的那一处。</summary>
        public static AssemblySpot Lab { get { var t = Prop; return new AssemblySpot { Centre = t.Centre, Top = Height, Half = t.HalfAlong, Lab = true }; } }

        /// <summary>p 在不在蓝图试验场这间房里。</summary>
        public static bool InLab(Vec2 p)
        {
            int ring, k;
            return StationLayout.RoomAt(p, out ring, out k) && StationLayout.KindOf(ring, k) == StationRoomKind.Blueprint;
        }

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
