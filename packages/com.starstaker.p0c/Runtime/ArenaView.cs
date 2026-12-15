// 八角笼的画面。全部用程序生成的几何体占位（方块、圆柱、圆片），不依赖任何美术资源；
// 画风确定之前，这里只负责把战斗状态清楚地画出来。
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        Mesh box, cyl, disc;
        Mesh walls, rim, floor;
        Material lit, unlit, fx, occluded, ghost;
        /// <summary>接下来画的东西有多不透明（1 是照常）。小于 1 时用半透明的材质（人在建筑的内部世界里时留在外面的身体，ARC-R214）。画完要设回 1。</summary>
        public float Alpha = 1f;
        /// <summary>这个画面看的是哪个房间（自己所在的房间；P0cApp 每帧写）。镜头、瞄准按这个房间换算。</summary>
        public int Room;
        /// <summary>
        /// 下面 Draw 按哪个房间把“地面坐标 + 高度”换到画面里：画单位、子弹、地上的东西之前由 P0cApp 写成它们的房间（DrawIn）；每帧开头（DrawWorld）回到 Room。
        /// 关卡里写的东西（方块体、机关、起终点）不走这里：关卡坐标就是画面坐标（DrawLevel）。
        /// </summary>
        int drawRoom;
        public void DrawIn(int room) { drawRoom = room; }
        StarStaker.Sim.Terrain terrain; // BuildTerrain 时记下：房间的形状、在画面里的位置从它取（Terrain.Rooms），这里不另存一份
        /// <summary>
        /// 正在看的那个房间的形状。画东西时传进来的坐标一律是“地面坐标 + 高度”（x 沿地面，y 高度，z 沿地面），这里换算到真实空间；平面场地两者相同。
        /// 地形还没到的时候是平的（与原来一样）。
        /// </summary>
        public ArenaShape Shape { get { return ShapeOf(Room); } }
        ArenaShape ShapeOf(int room) { return terrain != null ? terrain.ShapeOf(room) : ArenaShape.Flat; }

        /// <summary>所有房间画在同一个空间里（RoomTable.World）：平的房间就是关卡坐标，球面房间的球心在关卡里它的房间中心。</summary>
        public Vector3 ToWorld(Vector3 chart) { return ToWorld(Room, chart); }
        public Vector3 ToWorld(int room, Vector3 chart)
        {
            if (terrain == null) return chart;
            return U3(terrain.Rooms.World(room, new Vec2(chart.x, chart.z), chart.y));
        }

        static Vector3 U3(V3 v) { return new Vector3(v.X, v.Y, v.Z); }
        static Vector3 V3v(Vec3 v) { return new Vector3(v.X, v.Y, v.Z); }

        /// <summary>某处的朝向：本地 X、Z 在地面内，本地 Y 是“上”（壳体里朝向中心）。chart 是“地面坐标 + 高度”。</summary>
        public Quaternion FrameRot(Vector3 chart) { return FrameRot(Room, chart); }
        public Quaternion FrameRot(int room, Vector3 chart)
        {
            var shape = ShapeOf(room);
            if (!shape.Shell) return Quaternion.identity;
            V3 eu, up, ev;
            shape.Frame(new Vec2(chart.x, chart.z), out eu, out up, out ev);
            return Quaternion.LookRotation(U3(ev), U3(up));
        }

        public Vector3 ToChart(Vector3 world)
        {
            if (terrain == null) return world;
            Vec2 p; float y;
            terrain.Rooms.ToChart(Room, new V3(world.x, world.y, world.z), out p, out y);
            return new Vector3(p.X, y, p.Z);
        }
        MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly List<ZoneVolume> zones = new List<ZoneVolume>();
        float arenaSize = 48f;

        public static readonly Color Red = new Color(0.90f, 0.25f, 0.22f), Blue = new Color(0.22f, 0.50f, 0.95f);
        // 四支队伍（ARN-37、ARN-38）：红、蓝、黄、绿。黄和绿的明暗与红蓝不同，色弱也能分开
        public static readonly Color Yellow = new Color(0.98f, 0.80f, 0.20f), Green = new Color(0.20f, 0.70f, 0.45f);
        /// <summary>空间站里 0 号阵营是访客（中性色），红蓝是 1、2 号：颜色往后错一位（P0cApp.Station.cs 每帧设）。别的玩法是 0。</summary>
        public static int FactionShift;
        static readonly Color Neutral = new Color(0.80f, 0.82f, 0.86f);
        public static Color FactionColor(int f) { f -= FactionShift; return f < 0 ? Neutral : f == 0 ? Red : f == 1 ? Blue : f == 2 ? Yellow : Green; }
        static readonly Color Gold = new Color(1f, 0.82f, 0.15f), WallCol = new Color(0.55f, 0.58f, 0.62f), RimCol = new Color(0.16f, 0.17f, 0.20f), FloorCol = new Color(0.30f, 0.33f, 0.36f);

        public bool Ready { get { return lit != null; } }

        public string Init()
        {
            lit = LoadMat("Lit", new[] { "Universal Render Pipeline/Lit", "Standard" });
            unlit = LoadMat("Unlit", new[] { "Universal Render Pipeline/Unlit", "Unlit/Color" });
            fx = LoadMat("Fx", new[] { "Universal Render Pipeline/Unlit", "Sprites/Default" });
            // 被遮挡时的提示（ARN-31）：只在被别的东西挡住的地方画出来
            var osh = Shader.Find("Hidden/Internal-Colored");
            if (osh != null)
            {
                occluded = new Material(osh);
                occluded.SetInt("_ZTest", (int)CompareFunction.Greater);
                occluded.SetInt("_ZWrite", 0);
                occluded.SetInt("_Cull", (int)CullMode.Back);
                occluded.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                occluded.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                ghost = new Material(osh);
                ghost.SetInt("_ZTest", (int)CompareFunction.LessEqual);
                ghost.SetInt("_ZWrite", 0);
                ghost.SetInt("_Cull", (int)CullMode.Back);
                ghost.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                ghost.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            }
            mpb = new MaterialPropertyBlock();
            box = MakeBox(); cyl = MakeCylinder(14); disc = MakeDisc(24);
            if (lit == null) return "materials missing: run menu StarStaker > P0c > 1 Setup";
            return null;
        }

        static Material LoadMat(string name, string[] fallback)
        {
            var m = Resources.Load<Material>("P0c/" + name);
            if (m != null) return m;
            foreach (var s in fallback)
            {
                var sh = Shader.Find(s);
                if (sh != null) return new Material(sh) { enableInstancing = true };
            }
            return null;
        }

    }
}
