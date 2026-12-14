// 设施屋里的家具（ARC-R445、R446，用户 2026-12-14 23:35：“港口和七种娱乐设施的屋里先空着，具体放什么东西可以在蓝图编辑时让玩家自己设计……
// 蓝图编辑里准备一些占位家具，就是这些设施里常见的就好”）。
//
// 做法：家具不是零件，是挂在一座设施上的摆设——蓝图里一行 furn <设施是第几块零件> <家具的词> <x> <z> <转了几个 90 度>，
//   x、z 是那间屋自己的坐标（中心是 0，x 朝大门，米），与种类表里固定摆设（FacilityProp）用的是同一套坐标和同一种画法。
//   和固定摆设一样只是画面：不挡人、不能用、不要素材（ARC-R382 只摆样子）。一座设施摆了家具，屋里画的就是这些；没摆的画种类表里那几件（港口和娱乐设施没有，空着）。
//   指挥室里的东西是能用的（复活点、储物箱、传送门），不让往里摆。
// 名字、大小、颜色都是占位，美术以后定。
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
    }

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

        /// <summary>画它用的那一件（与种类表里的固定摆设同一种东西）。</summary>
        public static FacilityProp Prop(Furnishing f)
        {
            var k = All[f.Kind]; bool side = (f.Turns & 1) != 0;
            return new FacilityProp(f.X, f.Z, side ? k.HalfZ : k.HalfX, k.HalfY, side ? k.HalfX : k.HalfZ, k.R, k.G, k.B);
        }

        // ---- 存取：一行一件 ----
        public static void Write(StringBuilder sb, Furnishing[] list)
        {
            foreach (var f in list)
                sb.Append("furn ").Append(f.Part.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(All[f.Kind].Word).Append(' ')
                  .Append(FloatText.Of(f.X)).Append(' ').Append(FloatText.Of(f.Z)).Append(' ').Append(f.Turns.ToString(CultureInfo.InvariantCulture)).Append('\n');
        }

        public static Furnishing ParseLine(string[] w, int line, string raw)
        {
            if (w.Length != 6) throw new FormatException("line " + line + ": expected 'furn <part> <piece> <x> <z> <quarter turns>', got '" + raw + "'");
            int kind = IndexOfWord(w[2]);
            if (kind < 0) throw new FormatException("line " + line + ": '" + w[2] + "' is not a piece of furniture");
            int turns = int.Parse(w[5], CultureInfo.InvariantCulture);
            if (turns < 0 || turns > 3) throw new FormatException("line " + line + ": furniture is turned 0 to 3 quarter turns, got " + turns);
            return new Furnishing { Part = int.Parse(w[1], CultureInfo.InvariantCulture), Kind = kind, X = FloatText.Parse(w[3], "furniture"), Z = FloatText.Parse(w[4], "furniture"), Turns = turns };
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
