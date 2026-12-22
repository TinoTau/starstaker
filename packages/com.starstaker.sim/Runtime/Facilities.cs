// 功能设施的种类表（ARC-R382 至 R387，用户 2026-12-14 19:16–19:22）：一种设施的存档词、名字、占位颜色、断电排在哪一级、室内摆的样子都写在这一处；
// 存档、编辑器目录、供电、画面、界面都按种类查这张表，不各写一串判断。
//
//   ARC-R383：设施暂定为指挥设施、能源设施、机器人车间、载具车间、港口、各种娱乐设施。ARC-R384：指挥设施就是指挥室。
//   ARC-R385：载具车间与机器人车间彻底分开——载具只在载具车间造，机器人车间只出机器人；没有载具车间就不能造车。
//   ARC-R386：港口先只有零件和屋子。ARC-R387：娱乐设施七种都加（NPC-16、NPC-61：酒吧、赌场、健身房、影院、庭院、神龛、黑市），屋里先空着。
//   ARC-R382：能源设施、机器人车间、没有功能的设施的室内“先只摆样子”——Props 只是画面，不挡人、不能用（ARC-R361 每种设施一间固定布局）。
// 名字、颜色、摆设都是占位，美术以后定。
using System;

namespace StarStaker.Sim
{
    /// <summary>功能设施是哪一种（None 是没有功能的设施）。数值写进存档，只能往后加。</summary>
    public enum FacilityKind { None = 0, Energy = 1, Workshop = 2, Command = 3, VehicleWorkshop = 4, Port = 5, Bar = 6, Casino = 7, Gym = 8, Cinema = 9, Courtyard = 10, Shrine = 11, BlackMarket = 12 }

    /// <summary>
    /// 室内摆的一件东西（ARC-R382 只摆样子）：X、Z 是这间屋自己的坐标（中心是 0，x 朝大门），单位米；
    /// 半边长是“屋里的人”眼里的尺寸，画的时候乘 CommandRoomRules.Scale（与指挥室的储物箱同样的画法）。
    /// </summary>
    public struct FacilityProp
    {
        public float X, Z, HalfX, HalfY, HalfZ, R, G, B;
        public string Look; public bool Side;   // 玩家摆的家具：绑着的 AI 识别的物体（没绑是 null）、是不是转了 90 度（Furnishings.Dressed）
        public FacilityProp(float x, float z, float hx, float hy, float hz, float r, float g, float b) { X = x; Z = z; HalfX = hx; HalfY = hy; HalfZ = hz; R = r; G = g; B = b; Look = null; Side = false; }
    }

    /// <summary>一种功能设施。</summary>
    public sealed class FacilityInfo
    {
        public FacilityKind Kind;
        public string Word;            // 存档里写的词
        public string Name, NameZh;    // 编辑器目录、界面上的名字
        public string Short, ShortZh;  // 对局里耐久条下面那一小格里写的短名字（没有功能的设施不写）
        public float R, G, B;          // 外壳的占位颜色
        public PowerClass Power = PowerClass.Other;   // 断电排在哪一级（ARC-R54）
        public bool Entertainment;     // 娱乐设施（NPC-09 耗电较高：FortRules.EntertainmentPower）
        public FacilityProp[] Props = new FacilityProp[0];
    }

    public static class Facilities
    {
        static FacilityProp P(float x, float z, float hx, float hy, float hz, float r, float g, float b) { return new FacilityProp(x, z, hx, hy, hz, r, g, b); }

        // 下标就是 FacilityKind。室内净空是 ±2.5 米（6 米见方、墙厚 0.5）；大门在 +x，摆设都靠里、靠两侧，门口到屋子正中那一条空着
        public static readonly FacilityInfo[] All =
        {
            new FacilityInfo { Kind = FacilityKind.None, Word = "facility", Name = "facility", NameZh = "设施", Short = "", ShortZh = "", R = 0.60f, G = 0.60f, B = 0.60f,
                Props = new[] { P(-1.6f, 1.5f, 1.5f, 1.2f, 1.5f, 0.55f, 0.50f, 0.42f), P(-1.6f, -1.5f, 1.5f, 1.2f, 1.5f, 0.55f, 0.50f, 0.42f) } },   // 两只箱子
            new FacilityInfo { Kind = FacilityKind.Energy, Word = "energy", Name = "energy facility", NameZh = "能源设施", Short = "energy", ShortZh = "能源", R = 0.85f, G = 0.75f, B = 0.30f,
                Props = new[] { P(-1.4f, 0f, 1.2f, 2.4f, 1.2f, 0.95f, 0.85f, 0.35f), P(-1.4f, 1.7f, 0.5f, 0.6f, 1.4f, 0.35f, 0.35f, 0.38f), P(-1.4f, -1.7f, 0.5f, 0.6f, 1.4f, 0.35f, 0.35f, 0.38f) } },   // 发电的芯、两侧的线槽
            new FacilityInfo { Kind = FacilityKind.Workshop, Word = "workshop", Name = "robot workshop", NameZh = "机器人车间", Short = "robots", ShortZh = "机器人", R = 0.80f, G = 0.52f, B = 0.28f, Power = PowerClass.Workshop,
                Props = new[] { P(-1.2f, 1.5f, 2.2f, 0.5f, 1.0f, 0.55f, 0.45f, 0.35f), P(-1.6f, -1.4f, 0.6f, 1.2f, 0.6f, 0.62f, 0.64f, 0.70f) } },   // 装配台、立着的机器人架子
            new FacilityInfo { Kind = FacilityKind.Command, Word = "command", Name = "command room", NameZh = "指挥室", Short = "command", ShortZh = "指挥", R = 0.35f, G = 0.62f, B = 0.85f },   // 指挥室里的东西是能用的（复活点、储物箱、传送门，CommandRoom.cs），不在这里
            new FacilityInfo { Kind = FacilityKind.VehicleWorkshop, Word = "vehicle-workshop", Name = "vehicle workshop", NameZh = "载具车间", Short = "vehicles", ShortZh = "载具", R = 0.70f, G = 0.40f, B = 0.20f,
                Props = new[] { P(-1.2f, 0f, 2.4f, 0.15f, 2.0f, 0.30f, 0.30f, 0.32f), P(-2.1f, 1.8f, 0.4f, 1.4f, 1.2f, 0.50f, 0.40f, 0.30f) } },   // 升降台、工具架
            new FacilityInfo { Kind = FacilityKind.Port, Word = "port", Name = "port", NameZh = "港口", Short = "port", ShortZh = "港口", R = 0.30f, G = 0.55f, B = 0.60f },
            new FacilityInfo { Kind = FacilityKind.Bar, Word = "bar", Name = "bar", NameZh = "酒吧", Short = "bar", ShortZh = "酒吧", R = 0.62f, G = 0.30f, B = 0.30f, Entertainment = true },
            new FacilityInfo { Kind = FacilityKind.Casino, Word = "casino", Name = "casino", NameZh = "赌场", Short = "casino", ShortZh = "赌场", R = 0.70f, G = 0.20f, B = 0.45f, Entertainment = true },
            new FacilityInfo { Kind = FacilityKind.Gym, Word = "gym", Name = "gym", NameZh = "健身房", Short = "gym", ShortZh = "健身", R = 0.45f, G = 0.70f, B = 0.35f, Entertainment = true },
            new FacilityInfo { Kind = FacilityKind.Cinema, Word = "cinema", Name = "cinema", NameZh = "影院", Short = "cinema", ShortZh = "影院", R = 0.25f, G = 0.25f, B = 0.40f, Entertainment = true },
            new FacilityInfo { Kind = FacilityKind.Courtyard, Word = "courtyard", Name = "courtyard", NameZh = "庭院", Short = "yard", ShortZh = "庭院", R = 0.55f, G = 0.68f, B = 0.45f, Entertainment = true },
            new FacilityInfo { Kind = FacilityKind.Shrine, Word = "shrine", Name = "shrine", NameZh = "神龛", Short = "shrine", ShortZh = "神龛", R = 0.80f, G = 0.30f, B = 0.20f, Entertainment = true },
            new FacilityInfo { Kind = FacilityKind.BlackMarket, Word = "black-market", Name = "black market", NameZh = "黑市", Short = "market", ShortZh = "黑市", R = 0.30f, G = 0.28f, B = 0.30f, Entertainment = true },
        };

        public static FacilityInfo Of(FacilityKind kind)
        {
            int k = (int)kind;
            if (k < 0 || k >= All.Length) throw new ArgumentOutOfRangeException("kind", "facility kind " + k + " is not in the table (0.." + (All.Length - 1) + ")");
            return All[k];
        }

        /// <summary>存档里的词是第几种；不是设施的词返回 -1。</summary>
        public static int IndexOfWord(string word)
        {
            for (int k = 0; k < All.Length; k++) if (All[k].Word == word) return k;
            return -1;
        }

        /// <summary>全部的存档词，逗号隔开（报错时列出来）。</summary>
        public static string Words()
        {
            var w = new string[All.Length];
            for (int k = 0; k < All.Length; k++) w[k] = All[k].Word;
            return string.Join(", ", w);
        }
    }
}
