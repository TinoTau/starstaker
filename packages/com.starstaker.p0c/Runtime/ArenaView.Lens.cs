// 画面：指挥室大门上的两面“透镜”。
// 1 从屋里往外看是凹透镜（ARC-R377）：屋外的东西以大门为中心缩小来画；指挥室自己和屋里的东西照原样画。
// 2 从屋外往里看是放大镜（ARC-R378）：只有透过门洞看到的那一块，是屋里以大门为中心放大以后的画面；屋子的外形不变。
//   做法：圈出门洞（模板）→ 把门洞里的深度清掉 → 只在门洞里画放大的屋内 → 把门洞的深度补回去。四步用同一个着色器（Resources/P0cLens/CommandLens）。
// 所有的绘制最后都走 DrawRaw、DrawMany 两处，透镜就加在这两处，不用每种东西各改一遍。只改画面，不改模拟。
using UnityEngine;
using UnityEngine.Rendering;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        const int LensOff = 0, LensOut = 1, LensIn = 2;
        int lensMode;
        Matrix4x4 lens = Matrix4x4.identity;
        bool lensKeep;                      // 正在画指挥室的壳本身（屋外看到的那一份）：不进放大镜
        /// <summary>
        /// 接下来画的东西算屋里的还是屋外的。LensByPlace：按它摆的位置（设施、标记）；LensOutside、LensInside：整个算屋外、屋里的。
        /// 画人的时候按人本身在哪边设（躲在屋里的是屋里的，其余是屋外的），不然站在门口的人伸进门里的手和武器会被单独放大（2026-12-14 用户截图）。画完设回 LensByPlace。
        /// </summary>
        public int LensSide;
        public const int LensByPlace = 0, LensOutside = 1, LensInside = 2;
        Material lensMark, lensClear, lensInside, lensSeal;
        MaterialPropertyBlock lensMpb;

        /// <summary>
        /// 每帧开头、画任何东西之前调。scale 小于 1：从屋里往外看，屋外缩到 scale 倍；大于 1：从屋外往里看，门洞里的屋内放大到 scale 倍；1：关。
        /// 中心是大门外沿正中的地面。
        /// </summary>
        public void SetLens(float scale, CommandRoomRules c)
        {
            lensMode = LensOff;
            if (scale == 1f || c == null || terrain == null || terrain.CommandPart < 0 || terrain.CommandShell.Length == 0) return;
            if (scale > 1f && !LensMaterials()) return;   // 着色器没找到：不放大（屋外看屋里照原样）
            Vec2 inner = terrain.CommandDoor, outer = terrain.CommandDoorOut;   // 大门正中、门外一步远：连起来就是大门朝外的方向
            Vector3 n = new Vector3(outer.X - inner.X, 0f, outer.Z - inner.Z).normalized;
            var wall = terrain.CommandShell[0]; var roof = terrain.CommandShell[terrain.CommandShell.Length - 1];
            float floorY = wall.Centre.Y - wall.Half.Y, top = roof.Centre.Y - roof.Half.Y;
            Vector3 face = new Vector3(inner.X, floorY, inner.Z) + n * (c.WallThick * 0.5f);   // 大门外沿正中的地面
            lens = Matrix4x4.Translate(face) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-face);
            lensMode = scale < 1f ? LensOut : LensIn;
            if (lensMode != LensIn) return;
            // 门洞：贴在大门外沿的一片薄板，依次圈出来、清深度并涂上地面的颜色、（中间画放大的屋内）、补回深度
            var door = Matrix4x4.TRS(face + Vector3.up * (top - floorY) * 0.5f, Quaternion.LookRotation(n), new Vector3(c.DoorHalfWidth * 2f, top - floorY, 0.02f));
            lensMpb.SetColor(ColorId, landCol[0]);
            Graphics.DrawMesh(box, door, lensMark, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
            Graphics.DrawMesh(box, door, lensClear, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
            Graphics.DrawMesh(box, door, lensSeal, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
        }

        bool LensMaterials()
        {
            if (lensInside != null) return true;
            var sh = Resources.Load<Shader>("P0cLens/CommandLens");
            if (sh == null) return false;
            const float always = (float)CompareFunction.Always, equal = (float)CompareFunction.Equal, lequal = (float)CompareFunction.LessEqual;
            lensMark = LensMaterial(sh, 2010, always, (float)StencilOp.Replace, lequal, 0f, 0f, 0f);
            lensClear = LensMaterial(sh, 2020, equal, (float)StencilOp.Keep, always, 1f, 15f, 1f);
            lensInside = LensMaterial(sh, 2030, equal, (float)StencilOp.Keep, lequal, 1f, 15f, 0f);
            lensSeal = LensMaterial(sh, 2040, equal, (float)StencilOp.Zero, always, 1f, 0f, 0f);
            lensClear.SetFloat("_Flat", 1f);
            lensMpb = new MaterialPropertyBlock();
            return true;
        }

        static Material LensMaterial(Shader sh, int queue, float comp, float pass, float ztest, float zwrite, float colorMask, float far)
        {
            var m = new Material(sh) { renderQueue = queue };
            m.SetFloat("_StencilComp", comp); m.SetFloat("_StencilPass", pass); m.SetFloat("_ZTest", ztest); m.SetFloat("_ZWrite", zwrite);
            m.SetFloat("_ColorMask", colorMask); m.SetFloat("_Far", far);
            return m;
        }

        /// <summary>
        /// 这件东西怎么过透镜。返回 true：已经在放大镜里画完了，照常的那一份不用画。
        /// 往外看：摆在指挥室占的那块地里的（它的壳、屋里的人和设施）不动，其余的缩小；整张的网（地面、水面，摆放是单位矩阵）也缩。
        /// 往里看：摆在屋里净空里、屋顶以下的（屋里的人和设施）只画放大的那一份；别的不动。
        /// </summary>
        bool Lensed(Mesh m, ref Matrix4x4 trs, Color c)
        {
            if (lensMode == LensOff || lensKeep) return false;
            Vector4 p = trs.GetColumn(3);
            bool whole = trs == Matrix4x4.identity;
            var at = new Vec2(p.x, p.z);
            if (lensMode == LensOut)
            {
                bool indoors = LensSide == LensInside || (LensSide == LensByPlace && !whole && terrain.CommandKeepsOut(StarStaker.Sim.Terrain.MainRoom, at, 0f));
                if (!indoors) trs = lens * trs;
                return false;
            }
            var roof = terrain.CommandShell[terrain.CommandShell.Length - 1];
            bool inside = LensSide == LensInside || (LensSide == LensByPlace && !whole && p.y < roof.Centre.Y - roof.Half.Y && terrain.InCommandRoom(StarStaker.Sim.Terrain.MainRoom, at));
            if (!inside) return false;
            DrawMagnified(m, trs, c);
            return true;
        }

        void DrawMagnified(Mesh m, Matrix4x4 trs, Color c)
        {
            lensMpb.SetColor(ColorId, c);
            Graphics.DrawMesh(m, lens * trs, lensInside, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
        }

        /// <summary>指挥室的壳的一块：屋外看到的照原样画；从屋外往里看时，放大镜里再画一份放大的（屋里看到的墙和屋顶）。</summary>
        void DrawCommandShell(Matrix4x4 trs, Color c)
        {
            lensKeep = true; Draw(box, lit, trs, c); lensKeep = false;
            if (lensMode == LensIn) DrawMagnified(box, trs, c);
        }
    }
}
