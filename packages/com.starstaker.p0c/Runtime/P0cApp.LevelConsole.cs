// 安保测试房间的操作台（STN-R145、R147“试玩不试玩是玩家自己选择或者搜索出来进行挑战的，不是打开什么玩什么”）：
//   玩自己的：台子上正在拼的、存过的都列出来，自己挑一关，再挑从哪开始（LevelTryBody，P0cApp.LevelPlay.cs）。
//   挑战别人的：玩家传上来的关卡，搜名字、排序，自己挑一关（LevelList，P0cApp.Lobby.cs）。
// 打开时什么都不替玩家挑。搜索的规矩在模拟里（LevelSearch，有测试）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        sealed class OwnLevel { public AssemblyKind Kind; public string Id, Name; public LevelBlueprint Level; }   // Id 为 null：台子上正在拼的；Level：取回来了的

        bool consoleOwn = true, conOwnShown = true;   // 翻在哪一页；画的是哪一页（只在 Layout 的那一下换，不然同一帧里控件数对不上）
        string conSearch = "", conFilter = "";        // 搜索框里的字；列表照着筛的（同上）
        readonly List<OwnLevel> conOwn = new List<OwnLevel>(); OwnLevel conPick; string conMsg = ""; int conWaits;

        string LevelKindName(bool side) { return side ? T("side", "横版") : T("box", "箱庭"); }

        /// <summary>操作台刚打开：两张列表都重新取，哪一关都不先选上。</summary>
        void ChallengeOpened() { conSearch = conFilter = ""; levelPick = null; consoleScroll = Vector2.zero; levelMsg = ""; ConsoleLoadOwn(); StartCoroutine(LoadLevelList()); }
        void ChallengeClosed() { GUIUtility.keyboardControl = 0; conPick = null; }

        void ConsoleLoadOwn()
        {
            conOwn.Clear(); conPick = null; conMsg = T("loading...", "正在取……"); conWaits = 2;
            foreach (var kind in new[] { AssemblyKind.Level, AssemblyKind.BoxLevel })
                if (LevelOf(asmMine[(int)kind]).Items.Count > 0) conOwn.Add(new OwnLevel { Kind = kind, Name = asmNames[(int)kind], Level = asmMine[(int)kind].Level.Named(asmNames[(int)kind]) });
            foreach (var each in new[] { AssemblyKind.Level, AssemblyKind.BoxLevel })
            {
                var kind = each;
                StartCoroutine(Http("GET", AsmPathOf(kind) + "?", text =>
                {
                    foreach (var row in Rows(text, 2)) conOwn.Add(new OwnLevel { Kind = kind, Id = row[0], Name = row[1] });
                    if (--conWaits == 0) conMsg = "";
                }, why => { conWaits--; conMsg = T("list failed: ", "没取到：") + why; }));
            }
        }

        void ConsolePick(OwnLevel it)
        {
            conPick = it; consoleScroll = Vector2.zero; conMsg = ""; if (it.Level != null) return;
            conMsg = T("fetching the level...", "正在取这一关……");
            StartCoroutine(Http("GET", AsmPathOf(it.Kind) + "/" + it.Id + "?", text =>
            {
                try { it.Level = LevelBlueprint.Parse(text); if (conPick == it) conMsg = ""; }
                catch (Exception e) { if (conPick == it) conMsg = T("the level could not be read: ", "这一关读不出来：") + e.Message; }
            }, why => { if (conPick == it) conMsg = T("could not get the level: ", "没取到这一关：") + why; }));
        }

        void ChallengePanel(float w, float h)
        {
            if (Event.current.type == EventType.Layout) { conFilter = conSearch; conOwnShown = consoleOwn; }
            ConsolePanel(w, h, () =>
            {
                GUILayout.Label(T("LEVEL CONSOLE", "操作台"), big);
                consoleOwn = Choice(new[] { T("play my own levels", "玩自己的"), T("challenge others' levels", "挑战别人的") }, new[] { 1, 0 }, consoleOwn ? 1 : 0) == 1;
                GUILayout.BeginHorizontal();
                GUILayout.Label(T("search by name:", "搜名字："), GUILayout.Width(110f));
                conSearch = GUILayout.TextField(conSearch, LevelSearch.MaxChars, GUILayout.Height(30));
                var field = GUILayoutUtility.GetLastRect();
                if (GUILayout.Button(T("clear", "清掉"), GUILayout.Width(70f), GUILayout.Height(30))) { conSearch = ""; GUIUtility.keyboardControl = 0; }
                GUILayout.EndHorizontal();
                if (Event.current.type == EventType.MouseDown && !field.Contains(Event.current.mousePosition)) GUIUtility.keyboardControl = 0;   // 点别处：搜索框不再收键盘
                if (conOwnShown) { ConsoleOwnBody(); return; }
                if (levelPick != null && GUILayout.Button(T("CHALLENGE THE PICKED LEVEL", "挑战选中的这一关"), GUILayout.Height(40)))
                {
                    string pick = levelPick;
                    panelDo = () => { CloseStationPanel(); LeaveStationQuietly(); stationRoom = StationRoomKind.Security.ToString(); joinMsg = ""; innerEntry = InnerEntry.HiddenDoor; StartCoroutine(JoinLevel(pick)); };
                }
                if (levelPick == null) GUILayout.Label(T("pick a level below", "在下面挑一关"), small);
                LevelList();
            }, () => panelDo = CloseStationPanel);
            PanelDone();
        }

        /// <summary>“玩自己的”：没挑时是列表，挑中了是这一关从哪开始。</summary>
        void ConsoleOwnBody()
        {
            if (conMsg.Length > 0) GUILayout.Label(conMsg, small);
            if (conPick != null)
            {
                if (GUILayout.Button(T("< pick another one", "< 换一关"), GUILayout.Height(30))) panelDo = () => { conPick = null; conMsg = ""; };
                GUILayout.Label(conPick.Name + T("  (", "（") + LevelKindName(conPick.Kind == AssemblyKind.Level) + T(")", "）"), big);
                if (conPick.Level != null) LevelTryBody(conPick.Level, conPick.Id == null);
                return;
            }
            if (conOwn.Count == 0 && conWaits <= 0) GUILayout.Label(T("you have no levels yet: build one at the pad in the middle of the room", "还没有自己的关卡：到房间正中的拼装台拼一关"), small);
            int shown = 0;
            foreach (var it in conOwn)
            {
                if (!LevelSearch.Found(conFilter, it.Name)) continue;
                shown++; var pick = it;
                string note = it.Id == null ? T(", on the pad now", "，台子上正在拼的") : "";   // 还差什么，挑中了再写
                if (GUILayout.Button(it.Name + T("  (", "（") + LevelKindName(it.Kind == AssemblyKind.Level) + note + T(")", "）"), GUILayout.Height(34))) panelDo = () => ConsolePick(pick);
            }
            if (shown == 0 && conOwn.Count > 0) GUILayout.Label(T("nothing matches", "没有搜到"), small);
        }
    }
}
