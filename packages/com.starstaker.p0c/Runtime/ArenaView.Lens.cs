// 画面：设施大门上的两面“透镜”（指挥室 ARC-R377、R378；别的功能设施一样，ARC-R358）。
// 1 从屋里往外看是凹透镜：屋外的东西以自己这间屋的大门为中心缩小来画；这间屋自己和屋里的东西照原样画。
// 2 从屋外往里看是放大镜：只有透过每间屋的门洞看到的那一块，是那间屋里以它的大门为中心放大以后的画面；屋子的外形不变。
//   做法：圈出门洞（模板）→ 把门洞里的深度清掉 → 只在门洞里画放大的屋内 → 把门洞的深度补回去。四步用同一个着色器（Resources/P0cLens/CommandLens），每间屋一组材质、依次画。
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
        int lensRoom = -1;                  // 往外看：自己在哪一间屋里
        Matrix4x4 lens = Matrix4x4.identity;                 // 往外看：屋外的缩小
        Matrix4x4[] lensInto = new Matrix4x4[0];             // 往里看：每间屋的放大（那间屋被毁了、没有门洞可看时不用）
        bool[] lensOpen = new bool[0];                       // 往里看：这间屋这一帧有放大镜
        bool lensKeep;                      // 正在画屋子的壳本身（屋外看到的那一份）：不过透镜
        sealed class LensMats { public Material Mark, Clear, Inside, Seal; }
        LensMats[] lensMats = new LensMats[0];
        MaterialPropertyBlock lensMpb;
        /// <summary>
        /// 接下来画的东西算屋里的还是屋外的。LensByPlace：按它摆的位置（设施、标记）；LensOutside：整个算屋外的；LensInside：整个算 LensRoom 那间屋里的。
        /// 画人的时候按人本身在哪边设，不然站在门口的人伸进门里的手和武器会被单独放大（2026-12-14 用户截图）。画完设回 LensByPlace。
        /// </summary>
        public int LensSide, LensRoom = -1;
        public const int LensByPlace = 0, LensOutside = 1, LensInside = 2;

        /// <summary>
        /// 每帧开头、画任何东西之前调。scale 小于 1：自己在 viewerRoom 那间屋里往外看，屋外缩到 scale 倍；大于 1：自己在屋外，每间屋门洞里的屋内放大到 scale 倍；1：关。
        /// 中心是那间屋大门外沿正中的地面。
        /// </summary>
        public void SetLens(float scale, int viewerRoom, CommandRoomRules c)
        {
            lensMode = LensOff; lensRoom = -1;
            if (scale == 1f || c == null || terrain == null || terrain.FortRooms.Length == 0) return;
            var rooms = terrain.FortRooms;
            if (scale < 1f)
            {
                if ((uint)viewerRoom >= (uint)rooms.Length) return;
                Vector3 face, n; float height;
                DoorFace(rooms[viewerRoom], c, out face, out n, out height);
                lens = Matrix4x4.Translate(face) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-face);
                lensMode = LensOut; lensRoom = viewerRoom;
                return;
            }
            if (!LensMaterials(rooms.Length)) return;   // 着色器没找到：不放大（屋外看屋里照原样）
            if (lensInto.Length != rooms.Length) { lensInto = new Matrix4x4[rooms.Length]; lensOpen = new bool[rooms.Length]; }
            lensMode = LensIn;
            lensMpb.SetColor(ColorId, landCol[0]);
            for (int k = 0; k < rooms.Length; k++)
            {
                lensOpen[k] = terrain.FortBuildingAlive(rooms[k].Building);
                if (!lensOpen[k]) continue;
                Vector3 face, n; float height;
                DoorFace(rooms[k], c, out face, out n, out height);
                lensInto[k] = Matrix4x4.Translate(face) * Matrix4x4.Scale(Vector3.one * scale) * Matrix4x4.Translate(-face);
                // 门洞：贴在大门外沿的一片薄板，依次圈出来、清深度并涂上地面的颜色、（中间画放大的屋内）、补回深度
                var door = Matrix4x4.TRS(face + Vector3.up * height * 0.5f, Quaternion.LookRotation(n), new Vector3(rooms[k].DoorHalf * 2f, height, 0.02f));
                Graphics.DrawMesh(box, door, lensMats[k].Mark, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
                Graphics.DrawMesh(box, door, lensMats[k].Clear, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
                Graphics.DrawMesh(box, door, lensMats[k].Seal, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
            }
        }

        /// <summary>一间屋大门外沿正中的地面、大门朝外的方向、门洞的高（地面到屋顶下沿）。</summary>
        static void DoorFace(FacilityRoom room, CommandRoomRules c, out Vector3 face, out Vector3 n, out float height)
        {
            n = new Vector3(room.DoorOut.X - room.Door.X, 0f, room.DoorOut.Z - room.Door.Z).normalized;   // 大门正中、门外一步远：连起来就是大门朝外的方向
            var wall = room.Shell[0]; var roof = room.Shell[room.Shell.Length - 1];
            float floorY = wall.Centre.Y - wall.Half.Y;
            height = roof.Centre.Y - roof.Half.Y - floorY;
            face = new Vector3(room.Door.X, floorY, room.Door.Z) + n * (c.WallThick * 0.5f);
        }

        bool LensMaterials(int rooms)
        {
            if (lensMats.Length >= rooms) return true;
            var sh = Resources.Load<Shader>("P0cLens/CommandLens");
            if (sh == null) return false;
            const float always = (float)CompareFunction.Always, equal = (float)CompareFunction.Equal, lequal = (float)CompareFunction.LessEqual;
            var mats = new LensMats[rooms];
            for (int k = 0; k < rooms; k++)
            {
                if (k < lensMats.Length) { mats[k] = lensMats[k]; continue; }
                int q = 2010 + k * 40;   // 一间屋四步挨着画完，再画下一间（共用同一位模板）
                mats[k] = new LensMats
                {
                    Mark = LensMaterial(sh, q, always, (float)StencilOp.Replace, lequal, 0f, 0f, 0f),
                    Clear = LensMaterial(sh, q + 10, equal, (float)StencilOp.Keep, always, 1f, 15f, 1f),
                    Inside = LensMaterial(sh, q + 20, equal, (float)StencilOp.Keep, lequal, 1f, 15f, 0f),
                    Seal = LensMaterial(sh, q + 30, equal, (float)StencilOp.Zero, always, 1f, 0f, 0f),
                };
                mats[k].Clear.SetFloat("_Flat", 1f);
            }
            lensMats = mats;
            if (lensMpb == null) lensMpb = new MaterialPropertyBlock();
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
        /// 往外看：自己这间屋里的（它的壳、屋里的人和设施）不动，其余的缩小；整张的网（地面、水面，摆放是单位矩阵）也缩。
        /// 往里看：哪一间屋里的（屋里的人；摆在净空里、屋顶以下的设施）只画那间屋放大的一份；别的不动。
        /// </summary>
        bool Lensed(Mesh m, ref Matrix4x4 trs, Color c)
        {
            if (lensMode == LensOff || lensKeep) return false;
            Vector4 p = trs.GetColumn(3);
            bool whole = trs == Matrix4x4.identity;
            var at = new Vec2(p.x, p.z);
            if (lensMode == LensOut)
            {
                bool indoors = LensSide == LensInside ? LensRoom == lensRoom : LensSide == LensByPlace && !whole && terrain.FortRooms[lensRoom].Touches(at, 0f);
                if (!indoors) trs = lens * trs;
                return false;
            }
            int r = LensSide == LensInside ? LensRoom : LensSide == LensByPlace && !whole ? terrain.FortRoomAt(StarStaker.Sim.Terrain.MainRoom, at, p.y) : -1;
            if ((uint)r >= (uint)lensOpen.Length || !lensOpen[r]) return false;
            if (LensSide == LensByPlace) { var roof = terrain.FortRooms[r].Shell[terrain.FortRooms[r].Shell.Length - 1]; if (p.y >= roof.Centre.Y - roof.Half.Y) return false; }   // 屋顶上面的标记不算屋里的
            DrawMagnified(r, m, trs, c);
            return true;
        }

        void DrawMagnified(int r, Mesh m, Matrix4x4 trs, Color c)
        {
            lensMpb.SetColor(ColorId, c);
            Graphics.DrawMesh(m, lensInto[r] * trs, lensMats[r].Inside, 0, null, 0, lensMpb, ShadowCastingMode.Off, false);
        }

        /// <summary>第 r 间屋的壳的一块：屋外看到的照原样画；从屋外往里看时，它的放大镜里再画一份放大的（屋里看到的墙和屋顶）。</summary>
        void DrawRoomShell(int r, Matrix4x4 trs, Color c)
        {
            lensKeep = true; Draw(box, lit, trs, c); lensKeep = false;
            if (lensMode == LensIn && lensOpen[r]) DrawMagnified(r, box, trs, c);
        }
    }
}
