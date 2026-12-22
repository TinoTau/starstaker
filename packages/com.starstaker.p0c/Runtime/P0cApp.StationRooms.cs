// 空间站里三间新房间的功能（V0.27.6 第一百六十二节；STN-R58，TPL-R140“新房间是蓝图编辑器，内部世界的快速挑战和休闲街小游戏的内容”，
// TPL-R141“把蓝图编辑器的编辑和测试放在房间两头就可以了”）。都是把现成的东西接到房间里的功能物件上，走到跟前用交互键：
//   蓝图试验场：一头的蓝图台——进蓝图编辑器；另一头的试验台——试玩编辑器里正开着的那一份（和编辑器里的 TEST PLAY 是同一条路）。
//   内部世界安保测试房间：挑战终端——弹出玩家关卡的列表（和去向面板里 level 那一种玩法是同一张表），挑一关进去。
//   休闲街：入口——进休闲街的小游戏（LeisureApp，由游戏挂起来）；出来回到空间站。
// 从这三样里出来再进空间站，出现在出去的那一间（stationRoom；服务器的 room=）。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>
        /// 测试用（只在 Unity 编辑器里）：工程目录下放一个 start-room.txt，里面写一间房的名字（StationRoomKind，如 Bank），进游戏第一次进站就出现在那一间——
        /// 远程看界面时不用从指挥室走过去。没有这个文件、文件是空的，就照常出现在指挥室。
        /// 第一次真进了站才算用过（Unity 第十九次查看：服务器没开、第一次没连上，再点进站就落在指挥室）。
        /// </summary>
        bool devRoomUsed;
        void ReadDevStartRoom()
        {
            if (devRoomUsed || !Application.isEditor || stationRoom.Length > 0) return;
            try { string p = System.IO.Path.Combine(Application.dataPath, "../start-room.txt"); if (System.IO.File.Exists(p)) stationRoom = System.IO.File.ReadAllText(p).Trim(); }
            catch (System.Exception) { }
        }

        /// <summary>
        /// 测试用（只在 Unity 编辑器里，STN-R79“加测试开关”）：工程目录下放一个 start-land.txt，里面写产区里的一个坐标“x,z”（调试文字里 pos 的那两个数）——
        /// 从空间站“飞过去”或从轨道降落到产区时，船就落在那一点旁边（和低空飞行自己挑落点是同一条路，STN-R50），人不用从港口走过去。
        /// 没有这个文件、空的、写得不对：照常自动找落点。
        /// </summary>
        Vector2 DevLandAt()
        {
            var none = new Vector2(-1f, -1f);
            if (!Application.isEditor) return none;
            try
            {
                string p = System.IO.Path.Combine(Application.dataPath, "../start-land.txt");
                if (!System.IO.File.Exists(p)) return none;
                string[] xz = System.IO.File.ReadAllText(p).Trim().Split(',');
                float x, z; var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (xz.Length == 2 && float.TryParse(xz[0].Trim(), System.Globalization.NumberStyles.Float, inv, out x) && float.TryParse(xz[1].Trim(), System.Globalization.NumberStyles.Float, inv, out z) && x >= 0f && z >= 0f) return new Vector2(x, z);
            }
            catch (System.Exception) { }
            return none;
        }

        string stationRoom = "";   // 下一次进空间站出现在哪一间（StationRoomKind 的名字）；空的是指挥室。进站的那一下用掉
        LeisureApp leisure;        // 不为 null：人在休闲街里，游戏自己的每帧和界面都让给它（和宇宙 InSpace 一样）
        bool InLeisure { get { return leisure != null; } }

        void BlueprintEdit() { lastBlueprintWasAssembly = false; LeaveStationQuietly(); stationRoom = StationRoomKind.Blueprint.ToString(); EditorOpen(); }

        void BlueprintTest()
        {
            if (lastBlueprintWasAssembly) { AssemblyTestDrive(); return; }   // 最后碰的是大厅中央的拼装台：试开拼好的车（P0cApp.Assembly.cs）
            if (ed == null) { Feed(T("no blueprint open yet: edit one at the desk at the other end first", "还没有打开过蓝图：先到房间另一头的蓝图台编辑")); return; }
            EditorChanged();
            if (edProblems.Count > 0) { Feed(T("this blueprint still has problems: fix them at the desk first", "这份蓝图还有问题：先到蓝图台改好")); return; }
            LeaveStationQuietly(); stationRoom = StationRoomKind.Blueprint.ToString();
            StartLocal(ed.ToBlueprint(), Phase.Menu);
        }

        void ChallengeOpened() { levelMsg = ""; StartCoroutine(LoadLevelList()); }   // 挑战终端的关卡列表刚打开

        /// <summary>挑战终端：玩家关卡的列表（LevelList，和去向面板里的是同一个），下面“进这一关”“关上”。</summary>
        void ChallengePanel(float w, float h)
        {
            var box = new Rect(w * 0.5f - 320f, 60f, 640f, Mathf.Min(h - 110f, 560f));
            var keep = GUI.color; GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.92f); GUI.DrawTexture(box, Texture2D.whiteTexture); GUI.color = keep;   // 不透明的深色底：原来透得见后面的终端（r509）
            GUILayout.BeginArea(box, GUI.skin.box);
            GUILayout.Label(T("INNER-WORLD CHALLENGE: pick a level", "内部世界快速挑战：挑一关"), big);
            LevelList();
            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(T("ENTER THIS LEVEL", "进这一关"), GUILayout.Height(40)))
            {
                if (levelPick == null) levelMsg = T("pick a level first", "先挑一关");
                else { string pick = levelPick; CloseStationPanel(); LeaveStationQuietly(); stationRoom = StationRoomKind.Security.ToString(); joinMsg = ""; StartCoroutine(JoinLevel(pick)); }
            }
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(120f), GUILayout.Height(40))) CloseStationPanel();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        void EnterLeisure()
        {
            LeaveStationQuietly(); stationRoom = StationRoomKind.Leisure.ToString();
            var go = new GameObject("LeisureStreet");
            leisure = go.AddComponent<LeisureApp>();
            leisure.Hosted = true; leisure.UseCamera = cam; leisure.OnLeave = LeaveLeisure;
        }

        void LeaveLeisure() { if (leisure != null) Destroy(leisure.gameObject); leisure = null; GoStation(); }
    }
}
