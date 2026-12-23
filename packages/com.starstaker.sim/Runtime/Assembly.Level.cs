// 拼装台上的横版关卡（STN-R85.1 第三种，STN-R135）和箱庭关卡（STN-R142）：草稿里装的是一份关卡蓝图，不是零件。
// 摆、转、连线全在客户端的 LevelEditor 里做，做完一步把整份文本发来（AsmSet）：一份最多几万字符，一条消息装得下，不另做“加一件、拆一件”。
// 缺起点、缺终点的半成品照收（ARC-R187“应该允许用户建造内部世界以后不提交，暂存草稿”）。横版的位置不收箱庭、箱庭的不收横版；箱庭里的房间可以是星球、壳（STN-R151）。
// 手上举着的那一件（LevelHold）单独发，旁观的人看得到；不存。
using System;

namespace StarStaker.Sim
{
    /// <summary>
    /// 拼关卡时手上举着的那一件：目录里第几种、在侧视平面里的哪里、转了多少度、半宽半高（房间能改大小）；有两头的（平台、滑轨……）另一头在哪，没有的和 At 一样。
    /// Picked：空着手，这是关卡里选中的那一件（旁观的人也看得到白边和它的线，STN-R135）。
    /// Depth、EndDepth、HalfDepth、Yaw：箱庭里的前后位置（自己这一头、另一头）、前后的半宽、水平朝向（度）；横版里不看它们（都在一个平面上）。Roll 在箱庭里就是歪了多少度。
    /// </summary>
    public struct LevelHold
    {
        public int Piece; public bool Picked; public Vec2 At, End, Half; public float Roll, Depth, EndDepth, HalfDepth, Yaw;   // Vec2 的 Z 是高度
        /// <summary>数都正常、是目录里的一种；不是的旁观的人看不到（不算错）。</summary>
        public bool Ok
        {
            get
            {
                float sum = At.X + At.Z + End.X + End.Z + Half.X + Half.Z + Roll + Depth + EndDepth + HalfDepth + Yaw;
                return Piece >= 0 && Piece < LevelEditor.Catalogue.Length && !float.IsNaN(sum) && !float.IsInfinity(sum) && Fits(Half.X) && Fits(Half.Z) && Fits(HalfDepth);
            }
        }
        static bool Fits(float half) { return half >= 0f && half <= LevelBlueprint.MaxSize; }
        public bool Same(LevelHold o) { return Piece == o.Piece && Picked == o.Picked && At.X == o.At.X && At.Z == o.At.Z && End.X == o.End.X && End.Z == o.End.Z && Half.X == o.Half.X && Half.Z == o.Half.Z && Roll == o.Roll
            && Depth == o.Depth && EndDepth == o.EndDepth && HalfDepth == o.HalfDepth && Yaw == o.Yaw; }
    }

    /// <summary>
    /// 关卡在台子上怎么摆（STN-R135“模型按已摆的范围缩放”，STN-R142.7 箱庭也是）：缩成 Scale 倍，关卡里左右 MidX、前后 MidZ 那一点在台子正中，高 BaseY 那一点贴着台面。
    /// 横版是一块竖着的板，前后就是它的那个平面；箱庭是一块沙盘，前后也算进去。只看摆了什么，拼的人和旁观的人算出来一样，不用另发。
    /// </summary>
    public struct LevelFit
    {
        public const float LeastWide = 24f, Margin = 2f, MostTall = 4f;   // 刚开始拼时当作有多宽（箱庭前后也是；米；第一块不会顶天立地）、四边多留多少、立起来最多多高（世界里的米）；占位
        public float Scale, MidX, BaseY, MidZ, Wide, Tall, Deep;   // Wide、Tall、Deep：左右、上下、前后有多大（关卡里的米；横版的 Deep 是 0）

        public static LevelFit Of(LevelEditor ed, float half)
        {
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            var table = ed.CurvedTable();
            foreach (var it in ed.Items)
                for (int end = 0; end < (LevelEditor.TwoEnded(it.Kind) ? 2 : 1); end++)
                {
                    var b = ed.Body(it, table, 1e-3f, end == 1);   // 斜着的也装得下；另一头也算
                    x0 = Math.Min(x0, b.Min.X); x1 = Math.Max(x1, b.Max.X); y0 = Math.Min(y0, b.Min.Y); y1 = Math.Max(y1, b.Max.Y); z0 = Math.Min(z0, b.Min.Z); z1 = Math.Max(z1, b.Max.Z);
                }
            if (ed.Items.Count == 0) { x0 = z0 = 0f; x1 = z1 = LeastWide - 2f * Margin; y0 = Margin; y1 = Margin + 6f; }
            var f = new LevelFit { MidX = (x0 + x1) * 0.5f, BaseY = y0 - Margin, MidZ = ed.PlaneZ, Wide = Math.Max(LeastWide, x1 - x0 + 2f * Margin), Tall = y1 - y0 + 2f * Margin };
            if (!ed.Side) { f.MidZ = (z0 + z1) * 0.5f; f.Deep = Math.Max(LeastWide, z1 - z0 + 2f * Margin); }
            f.Scale = Math.Min(2f * half / Math.Max(f.Wide, f.Deep), MostTall / f.Tall);
            return f;
        }

        public const float CameraClear = 0.2f, MostTilt = 60f;   // 拼的时候镜头至少比台面高多少（世界里的米）、最多往下俯多少度；占位
        /// <summary>拼的时候镜头要往下俯多少度：看的点比台面高 up 米、镜头离它 dist 米。平时是 0（正侧面）；手放低了、拉远了，镜头会低过台面、被台子挡住（Unity 第三十一次查看），就俯下来一点，刚好高出 CameraClear。</summary>
        public static float Tilt(float up, float dist)
        {
            if (up >= CameraClear) return 0f;
            float need = (CameraClear - up) / Math.Max(dist, 1e-3f);
            return need >= (float)Math.Sin(MostTilt * Math.PI / 180) ? MostTilt : (float)(Math.Asin(need) * 180 / Math.PI);
        }

        /// <summary>关卡里的一点在台子上哪里（台面正中是原点，X 沿板的左右，Y 朝上，Z 是纵深）。</summary>
        public Vec3 OnPad(Vec3 p) { return new Vec3((p.X - MidX) * Scale, (p.Y - BaseY) * Scale, (p.Z - MidZ) * Scale); }
    }

    public sealed partial class AssemblyDraft
    {
        /// <summary>这一种拼的是关卡（横版或者箱庭）：整份换、不收零件，两种走同一段。</summary>
        public static bool IsLevel(AssemblyKind kind) { return kind == AssemblyKind.Level || kind == AssemblyKind.BoxLevel; }

        /// <summary>自己存着的这一种在服务器上的哪个接口（按 AssemblyKind 排；服务器、客户端都看这一张）。</summary>
        public static readonly string[] Paths = { "/vehicles", "/forts", "/side-levels", "/box-levels" };

        /// <summary>关卡的那一份；载具、建筑是 null。</summary>
        public LevelBlueprint Level;
        /// <summary>关卡：Held 是真时手上举着的那一件。</summary>
        public LevelHold HeldLevel;
        public const string NotSide = "that level is not a side-scroller", NotBox = "that level is a side-scroller, not a box level";

        void ClearLevel() { Level = new LevelEditor { Name = DraftName, Side = Kind == AssemblyKind.Level }.ToBlueprint(); }

        /// <summary>换成 text 这一份关卡：读得懂、是这一种的、不超过数量上限、关卡编辑器打得开才收。不收返回原因，什么都不变。</summary>
        string SetLevel(string text)
        {
            LevelBlueprint bp;
            string why = ReadLevel(text, Kind, out bp);
            if (why == null) Level = bp;
            return why;
        }

        /// <summary>读一份 kind 这一种的关卡（草稿、存自己的那一份都走它）。不行返回原因。</summary>
        public static string ReadLevel(string text, AssemblyKind kind, out LevelBlueprint level)
        {
            level = null;
            if (text == null || text.Length > MaxTextChars) return TooLarge;
            LevelBlueprint bp;
            try { bp = LevelBlueprint.Parse(text.Replace("\r", "")); }
            catch (FormatException e) { return "not a level: " + e.Message; }
            catch (OverflowException e) { return "not a level: " + e.Message; }
            bool side = kind == AssemblyKind.Level;
            if (bp.Side != side) return side ? NotSide : NotBox;
            if (!LevelBlueprint.NameOk(bp.Name)) return LevelBlueprint.NeedsName;
            if (bp.Solids.Length > LevelBlueprint.MaxSolids || bp.Mech.Length > LevelBlueprint.MaxMech || bp.Checkpoints.Length > LevelBlueprint.MaxCheckpoints || bp.Guards.Length > LevelBlueprint.MaxGuards || bp.Rooms.Length > LevelBlueprint.MaxRooms)
                return "a level holds at most " + LevelBlueprint.MaxSolids + " blocks, " + LevelBlueprint.MaxMech + " mechanisms, " + LevelBlueprint.MaxCheckpoints + " checkpoints, " + LevelBlueprint.MaxGuards + " guards and " + LevelBlueprint.MaxRooms + " rooms";
            // 机关指着不存在的方块这一类：编辑器打不开的不收，不然看着的人一收到就出错
            try { LevelEditor.FromBlueprint(bp); }
            catch (Exception e) when (e is ArgumentException || e is IndexOutOfRangeException || e is InvalidOperationException || e is NullReferenceException) { return "not a level: its pieces do not fit together"; }
            level = bp;
            return null;
        }
    }
}
