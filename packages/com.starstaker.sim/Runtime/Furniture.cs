// 设施屋里的家具（ARC-R445、R446，用户 2026-12-14 23:35：“港口和七种娱乐设施的屋里先空着，具体放什么东西可以在蓝图编辑时让玩家自己设计……
// 蓝图编辑里准备一些占位家具，就是这些设施里常见的就好”）。
//
// 做法：家具不是零件，是挂在一座设施上的摆设——蓝图里一行 furn <设施是第几块零件> <家具的词> <x> <z> <转了几个 90 度>，
//   x、z 是那间屋自己的坐标（中心是 0，x 朝大门，米），与种类表里固定摆设（FacilityProp）用的是同一套坐标和同一种画法。
//   和固定摆设一样：挡人（STN-R129，FacilityRoom.Blocks），不能用、不要素材（ARC-R382 只摆样子）。一座设施摆了家具，屋里画的就是这些；没摆的画种类表里那几件（港口和娱乐设施没有，空着）。
//   指挥室里的东西是能用的（复活点、储物箱、传送门），不让往里摆。
// 名字、大小、颜色都是占位，美术以后定。
// 家具在蓝图里是一件完整的零件：不拆、不组装，别的零件不粘在它上面（STN-R128）。玩家可以给一件家具绑一个自己的“AI 识别的物体”（FurnitureLook，行尾多写一个编号）：
//   只换样子——占的地方还是原来那件家具的，模型按比例缩到放得下；拿不到那个物体就画占位的样子。上传、识别还没做，接口用测试数据跑通。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    /// <summary>一种占位家具。半边长是“屋里的人”眼里的尺寸（画的时候乘 CommandRoomRules.Scale，与 FacilityProp 同）。</summary>
    public sealed class FurnitureInfo
    {
        public string Word, Name, NameZh;
        public float HalfX, HalfY, HalfZ, R, G, B;
    }

    /// <summary>摆在一座设施屋里的一件家具（蓝图里的一行）。</summary>
    public struct Furnishing
    {
        public int Part;        // 摆在哪座设施里：蓝图里的第几块零件
        public int Kind;        // Furnishings.All 的下标
        public float X, Z;      // 那间屋自己的坐标（中心 0，x 朝大门），米
        public int Turns;       // 转了几个 90 度（0 到 3）
        public string Look;     // 绑的 AI 识别的物体的编号（FurnitureLook.Id）；null：没绑，画占位的样子
    }

    /// <summary>一个“AI 识别的物体”（STN-R128；TPL-R146 的“玩家自己上传的 AI 识别模型外观”）：编号、名字、它自己的半边长（米；只用它的比例）。模型文件以后加在这里。</summary>
    public sealed class FurnitureLook
    {
        public string Id, Name; public float HalfX, HalfY, HalfZ;

        /// <summary>编号的写法：16 位小写十六进制（和关卡、蓝图的编号一样）。</summary>
        public static bool IdOk(string id)
        {
            if (id == null || id.Length != 16) return false;
            foreach (char c in id) if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            return true;
        }
    }

    /// <summary>手上那件家具此刻放不放得下，放不下是为什么（VehicleEditor.HeldFurniture）。</summary>
    public enum FurnitureFit { Ok, NoRoom, Full, Overlaps, Doorway }

    public static class Furnishings
    {
        static FurnitureInfo F(string word, string name, string zh, float hx, float hy, float hz, float r, float g, float b)
        { return new FurnitureInfo { Word = word, Name = name, NameZh = zh, HalfX = hx, HalfY = hy, HalfZ = hz, R = r, G = g, B = b }; }

        /// <summary>占位家具的目录：港口、酒吧、赌场、健身房、影院、庭院、神龛、黑市里常见的。下标写不进存档（存的是词），可以调顺序、往里加。</summary>
        public static readonly FurnitureInfo[] All =
        {
            F("table", "table", "桌子", 1.2f, 0.75f, 0.8f, 0.55f, 0.42f, 0.30f),
            F("chair", "chair", "椅子", 0.45f, 0.9f, 0.45f, 0.50f, 0.38f, 0.28f),
            F("stool", "bar stool", "吧凳", 0.35f, 0.8f, 0.35f, 0.30f, 0.30f, 0.34f),
            F("bench", "bench", "长凳", 1.5f, 0.5f, 0.45f, 0.48f, 0.40f, 0.32f),
            F("counter", "counter", "柜台", 2.2f, 1.1f, 0.6f, 0.40f, 0.28f, 0.22f),
            F("shelf", "shelf", "架子", 1.6f, 2.0f, 0.4f, 0.45f, 0.36f, 0.28f),
            F("crate", "crate", "箱子", 0.8f, 0.8f, 0.8f, 0.55f, 0.50f, 0.42f),
            F("container", "container", "集装箱", 2.4f, 1.3f, 1.2f, 0.25f, 0.45f, 0.60f),
            F("crane", "crane", "吊机", 0.6f, 2.6f, 0.6f, 0.80f, 0.65f, 0.20f),
            F("card-table", "card table", "牌桌", 1.4f, 0.8f, 1.0f, 0.15f, 0.45f, 0.25f),
            F("slot-machine", "slot machine", "老虎机", 0.5f, 1.6f, 0.5f, 0.75f, 0.25f, 0.55f),
            F("weight-rack", "weight rack", "杠铃架", 1.4f, 1.2f, 0.6f, 0.30f, 0.30f, 0.32f),
            F("treadmill", "treadmill", "跑步机", 0.6f, 1.1f, 1.3f, 0.22f, 0.24f, 0.28f),
            F("mat", "mat", "垫子", 1.6f, 0.08f, 1.0f, 0.30f, 0.55f, 0.75f),
            F("screen", "screen", "银幕", 0.15f, 2.2f, 2.6f, 0.92f, 0.92f, 0.95f),
            F("seat-row", "row of seats", "一排座位", 0.5f, 0.9f, 2.0f, 0.55f, 0.15f, 0.18f),
            F("planter", "planter", "花坛", 0.9f, 1.6f, 0.9f, 0.30f, 0.60f, 0.30f),
            F("fountain", "fountain", "喷泉", 1.2f, 0.9f, 1.2f, 0.45f, 0.70f, 0.85f),
            F("altar", "altar", "供桌", 1.2f, 1.0f, 0.6f, 0.70f, 0.20f, 0.18f),
            F("lantern", "lantern", "灯笼", 0.3f, 1.8f, 0.3f, 0.95f, 0.75f, 0.30f),
            F("stall", "stall", "摊位", 1.5f, 1.4f, 0.8f, 0.35f, 0.25f, 0.40f),
        };

        public static int IndexOfWord(string word) { for (int k = 0; k < All.Length; k++) if (All[k].Word == word) return k; return -1; }

        /// <summary>一座设施里最多摆这么多件（占位）。</summary>
        public const int MaxPerFacility = 24;
        /// <summary>家具的位置吸到这么大的格子上（米）。</summary>
        public const float Snap = 0.25f;

        /// <summary>这件家具在屋里占的半边长（米，已经按屋里的比例缩过、按它转的方向换过）。</summary>
        public static void Extent(Furnishing f, float scale, out float hx, out float hz)
        {
            var k = All[f.Kind]; bool side = (f.Turns & 1) != 0;
            hx = (side ? k.HalfZ : k.HalfX) * scale; hz = (side ? k.HalfX : k.HalfZ) * scale;
        }

        /// <summary>画它用的那一件（与种类表里的固定摆设同一种东西）。绑了物体的带着编号；画的人拿到那个物体再用 Dressed 换样子。</summary>
        public static FacilityProp Prop(Furnishing f)
        {
            var k = All[f.Kind]; bool side = (f.Turns & 1) != 0;
            return new FacilityProp(f.X, f.Z, side ? k.HalfZ : k.HalfX, k.HalfY, side ? k.HalfX : k.HalfZ, k.R, k.G, k.B) { Look = f.Look, Side = side };
        }

        /// <summary>换成绑着的物体的样子：长宽高的比例是物体的，整个缩放到正好放进原来那件家具占的地方（STN-R128：只换外观，不多占地方）。look 为 null 不变。</summary>
        public static FacilityProp Dressed(FacilityProp p, FurnitureLook look)
        {
            if (look == null) return p;
            float x = p.Side ? look.HalfZ : look.HalfX, z = p.Side ? look.HalfX : look.HalfZ;
            float k = Math.Min(Math.Min(p.HalfX / x, p.HalfZ / z), p.HalfY / look.HalfY);
            p.HalfX = x * k; p.HalfY = look.HalfY * k; p.HalfZ = z * k;
            p.R = 0.78f; p.G = 0.70f; p.B = 0.86f;   // 模型还没有：先用一种认得出的颜色（占位）
            return p;
        }

        /// <summary>
        /// 一件家具立在一间屋的地板上是哪一块（room 是那座设施的方块，返回正中在哪，half 是半边长；转角和设施一样）：挡人的方块和编辑器、拼装台上画的是同一段。
        /// floor：地板画了多厚（画的时候立在薄板上面；挡人的贴着屋底，是 0）。
        /// </summary>
        public static Vec3 Stand(Solid room, FacilityProp q, float scale, float floor, out Vec3 half)
        {
            half = new Vec3(q.HalfX * scale, q.HalfY * scale, q.HalfZ * scale);
            return room.Centre + room.AxisX * q.X + room.AxisZ * q.Z + room.AxisY * (half.Y - room.Half.Y + floor);
        }

        /// <summary>贴地的垫子：别的家具可以压在它上面，它也可以垫在别的底下。</summary>
        public static bool Flat(int kind) { return All[kind].HalfY <= 0.1f; }

        /// <summary>半高不到这么多的摆设迈得过去，不挡人（屋里人眼里的尺寸，占位）。</summary>
        public const float StepOver = 0.2f;

        /// <summary>中心在 (x, z)、占 hx、hz 的一件（屋里的坐标，已经按比例缩过）压没压着大门里侧要空着的那一块（STN-R129）。inX 是屋里净空的半长。</summary>
        public static bool InDoorway(float x, float z, float hx, float hz, float inX, CommandRoomRules c)
        {
            return x + hx > inX - c.DoorClear + 1e-3f && Math.Abs(z) - hz < c.DoorHalfWidth - 1e-3f;
        }

        /// <summary>第 f 件（摆在设施 p 里）堵没堵着大门里侧：垫子不算。</summary>
        public static bool BlocksDoorway(Furnishing f, BlueprintPart p, CommandRoomRules c)
        {
            if (Flat(f.Kind)) return false;
            float hx, hz; Extent(f, c.Scale, out hx, out hz);
            return InDoorway(f.X, f.Z, hx, hz, p.Half.X - c.WallThick, c);
        }

        /// <summary>把堵着门口的家具移除（STN-R131“把挡门的家具移除”）：别的一件不动。返回移除了几件。服务器收蓝图、落到产区、启动时扫旧蓝图都用它。</summary>
        public static int ClearDoorways(Blueprint bp, CommandRoomRules c)
        {
            var keep = new List<Furnishing>();
            foreach (var f in bp.Furniture) if ((uint)f.Part >= (uint)bp.Parts.Length || !BlocksDoorway(f, bp.Parts[f.Part], c)) keep.Add(f);
            int n = bp.Furniture.Length - keep.Count;
            if (n > 0) bp.Furniture = keep.ToArray();
            return n;
        }

        /// <summary>不是 mine 的物体都取下来，换回占位的样子（STN-R128：只能绑自己的物体；拿别人分享的蓝图来用也一样）。返回取下了几件。</summary>
        public static int KeepLooks(Furnishing[] list, Predicate<string> mine)
        {
            int n = 0;
            for (int k = 0; k < list.Length; k++) if (list[k].Look != null && !mine(list[k].Look)) { list[k].Look = null; n++; }
            return n;
        }

        // ---- 存取：一行一件 ----
        public static void Write(StringBuilder sb, Furnishing[] list)
        {
            foreach (var f in list)
                sb.Append("furn ").Append(f.Part.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(All[f.Kind].Word).Append(' ')
                  .Append(FloatText.Of(f.X)).Append(' ').Append(FloatText.Of(f.Z)).Append(' ').Append(f.Turns.ToString(CultureInfo.InvariantCulture)).Append(f.Look == null ? "" : " " + f.Look).Append('\n');
        }

        public static Furnishing ParseLine(string[] w, int line, string raw)
        {
            if (w.Length != 6 && w.Length != 7) throw new FormatException("line " + line + ": expected 'furn <part> <piece> <x> <z> <quarter turns> [look]', got '" + raw + "'");
            if (w.Length == 7 && !FurnitureLook.IdOk(w[6])) throw new FormatException("line " + line + ": '" + w[6] + "' is not the id of a recognised object");
            int kind = IndexOfWord(w[2]);
            if (kind < 0) throw new FormatException("line " + line + ": '" + w[2] + "' is not a piece of furniture");
            int turns = int.Parse(w[5], CultureInfo.InvariantCulture);
            if (turns < 0 || turns > 3) throw new FormatException("line " + line + ": furniture is turned 0 to 3 quarter turns, got " + turns);
            return new Furnishing { Part = int.Parse(w[1], CultureInfo.InvariantCulture), Kind = kind, X = FloatText.Parse(w[3], "furniture"), Z = FloatText.Parse(w[4], "furniture"), Turns = turns, Look = w.Length == 7 ? w[6] : null };
        }

        /// <summary>
        /// 查一份蓝图里的家具摆得对不对：摆在一座设施里（不是指挥室）、整件在屋里的净空以内、一座设施不超过 MaxPerFacility 件。问题写进 problems。
        /// inX、inZ 是屋里净空的半长、半宽（墙里面）；scale 是屋里的比例。
        /// </summary>
        public static void Check(Blueprint bp, float wallThick, float scale, List<string> problems)
        {
            var count = new Dictionary<int, int>();
            for (int k = 0; k < bp.Furniture.Length; k++)
            {
                var f = bp.Furniture[k];
                if ((uint)f.Part >= (uint)bp.Parts.Length || bp.Parts[f.Part].Class != PartClass.Facility) { problems.Add("furniture " + k + " is not inside a facility (part " + f.Part + ")"); return; }
                var p = bp.Parts[f.Part];
                if (p.Kind == FacilityKind.Command) { problems.Add("furniture " + k + " is in the command room; its inside is fixed (respawn point, storage box, portals)"); return; }
                float hx, hz; Extent(f, scale, out hx, out hz);
                float inX = p.Half.X - wallThick, inZ = p.Half.Z - wallThick;
                if (Math.Abs(f.X) + hx > inX + 1e-3f || Math.Abs(f.Z) + hz > inZ + 1e-3f) { problems.Add("furniture " + k + " (" + All[f.Kind].Name + ") sticks out of the room of part " + f.Part); return; }
                int n; count.TryGetValue(f.Part, out n); count[f.Part] = n + 1;
                if (n + 1 > MaxPerFacility) { problems.Add("part " + f.Part + " holds more than " + MaxPerFacility + " pieces of furniture"); return; }
            }
        }
    }
}
