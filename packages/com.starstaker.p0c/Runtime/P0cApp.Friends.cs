// 好友（STN-R62、R63，归档 V0.27.5 STN-R63；服务器那一半在 server/StarStaker.Server/FriendsApi.cs）：
//   屏幕右侧常驻一个“好友”键（在背包键下面），打开好友面板：按昵称加好友、收到的请求（同意、拒绝、屏蔽）、发出去的请求（撤回）、
//   好友（在线的排前面；在不在线、在哪儿、备注；去他的最佳产区、写备注、删除、屏蔽）、屏蔽的人（取消屏蔽）。全是按钮（TPL-R170）。
//   自己标一个最佳产区（STN-R64）：好友看得到，点“去他的最佳产区”就从机库起飞、亚光速飞过去降落（不直接传送、没有读条）。
//   服务器推来的提示（上线、下线、收到请求、成为好友）进消息栏；好友头顶的昵称用金色（P0cApp.Names.cs）。
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        [Serializable] sealed class FriendRow { public string nickname = "", note = "", where = "", zone = ""; public bool online; }
        [Serializable] sealed class FriendsReply { public FriendRow[] friends = new FriendRow[0]; public string[] incoming = new string[0], outgoing = new string[0], blocked = new string[0], mine = new string[0]; public string best = ""; }

        FriendsReply friendsNow = new FriendsReply();
        /// <summary>好友的昵称（头顶金色用；名单取回来时更新）。</summary>
        readonly HashSet<string> friendNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool friendsPanel, friendsLoading;
        string frNick = "", frMsg = "", frNoteFor = "", frNote = ""; TwoTap frArmed;   // frArmed：再点一次才删、才屏蔽的那一个（"remove:昵称"）
        Vector2 frScroll;
        string arriveNote = "";   // 飞去好友的最佳产区：落地以后写的那一句（SpaceToFriend 设）
        float frRefreshAt;
        const float FriendsRefreshSec = 30f;   // 面板开着时多久重取一次名单（“在哪儿”会变）：Claude 先定

        bool FriendsKeyShown { get { return AccountKeyShown; } }
        /// <summary>好友键：背包键下面（原点在左下：往下是减）。原来在账号键上面，压住了产区里右上角的“造载具”按钮（Unity 查看 r545）；再往下是闪避等战斗键，隔得开。</summary>
        Rect FriendsRect { get { Rect bag = GearRect; return new Rect(bag.x, bag.y - bag.height * 1.25f, bag.width, bag.height); } }

        /// <summary>取一次好友名单（进游戏、打开面板、收到提示时）。</summary>
        void LoadFriends()
        {
            if (me == null || friendsLoading) return;
            friendsLoading = true;
            StartCoroutine(Http("GET", "/friends", text =>
            {
                friendsLoading = false;
                friendsNow = JsonUtility.FromJson<FriendsReply>(text) ?? new FriendsReply();
                friendNames.Clear();
                foreach (var f in friendsNow.friends) friendNames.Add(f.nickname);
            }, why => { friendsLoading = false; frMsg = Reason(why); }));
        }

        /// <summary>said 不是 null：面板没开着的地方发的（头顶名字的菜单），结果告诉它；done 是成了说的话。</summary>
        void FriendPost(string action, string nickname, string extra = "", Action<string> said = null, string done = "")
        {
            frMsg = T("...", "……"); frArmed.Reset();
            StartCoroutine(Http("POST", "/friends/" + action, text => { frMsg = ""; if (action == "block") chatLog.Drop(nickname); LoadFriends(); if (said != null) said(done); }, why => { frMsg = Reason(why); if (said != null) said(frMsg); }, "{\"nickname\":" + J(nickname) + extra + "}"));
        }

        /// <summary>服务器推来的提示：进消息栏（ServerNotice，P0cApp.Party.cs）；好友的重取一次名单，队伍的重取一次队伍。每帧在 Input 里取。</summary>
        void FriendNotices()
        {
            if (arriveNote.Length > 0 && phase == Phase.Playing && core.Entity >= 0) { Notice(arriveNote, 8f); arriveNote = ""; }   // 飞到好友的最佳产区、自己的产区：落地后正中写一句到了哪（Unity 查看 r545）；消息栏不再写同一句（STN-R123.2：两条重复）
            if (core.Notices.Count == 0) return;
            bool reload = false, party = false;
            bool levelClosed = false;
            foreach (var n in core.Notices)
            {
                if (n.Key == Proto.NoticeLevelClosed) { levelClosed = true; continue; }   // 所在的内部关卡结束了（建筑被地主换了，STN-R73）：下面离开
                if (ServerNotice(n.Key, n.Value)) party = true; else reload = true;
            }
            core.Notices.Clear();
            if (reload) LoadFriends();
            if (party) LoadParty();
            if (levelClosed && outerQuery != null)
            {
                Notice(T("the building changed: the level is over, back outside", "这栋建筑变了：关卡结束，回到外面"), 6f);
                LeaveMatch();   // 和自己走出来是同一条路：连回外面那一局
            }
        }

        /// <summary>好友名单、队伍框上的“在哪儿”：空间站写到哪一间，游历写到哪个产区，对局里只写“在对局中”；没连着对局的写在宇宙里、休闲街、玩关卡（服务器的 Presence.AwayPlaces）。</summary>
        string WhereText(bool online, string w)
        {
            if (!online) return T("offline", "不在线");
            switch (w)
            {
                case "space": return T("in space", "在宇宙里");
                case "leisure": return T("on the leisure street", "在休闲街");
                case "level": return T("playing a level", "在玩关卡");
                case "away": case "": case null: return T("online", "在线");   // 刚换房间，或者说不清在哪
            }
            if (w.StartsWith("station:", StringComparison.Ordinal))
            {
                StationRoomKind k;
                if (Enum.TryParse(w.Substring(8), out k)) return T("station: ", "空间站·") + StationLayout.NameOf(k, true);
            }
            if (w.StartsWith("station", StringComparison.Ordinal)) return T("in the station", "在空间站");
            if (w.StartsWith("zone:", StringComparison.Ordinal)) { string z = ZoneText(w.Substring(5)); if (z != null) return T("visiting ", "在游历：") + z; }
            if (w.StartsWith("zone", StringComparison.Ordinal)) return T("visiting a zone", "在游历");
            return T("in a match", "在对局中");
        }
        string ZoneText(string slot)
        {
            try { return SlotZh(ColonyWorld.Parse(slot)); }   // 标准名字，和别处同一个写法（STN-R70）
            catch (ArgumentException) { return null; }
        }

        /// <summary>好友面板。</summary>
        void FriendsPanel(float w, float h)
        {
            if (me == null) { friendsPanel = false; return; }
            if (Time.unscaledTime >= frRefreshAt) { frRefreshAt = Time.unscaledTime + FriendsRefreshSec; LoadFriends(); }
            ClayStyles();
            var area = new Rect(20f, 60f, Mathf.Min(520f, w - 40f), h - 120f);
            SolidBack(area);
            GUILayout.BeginArea(area, boxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("FRIENDS", "好友") + "  " + friendsNow.friends.Length + "/100", big);
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(80f), GUILayout.Height(32))) friendsPanel = false;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            frNick = GUILayout.TextField(frNick, 24, GUILayout.Height(32));
            if (GUILayout.Button(T("ADD FRIEND", "加好友"), GUILayout.Width(110f), GUILayout.Height(32)) && frNick.Trim().Length > 0) { FriendPost("request", frNick.Trim()); frNick = ""; }
            if (GUILayout.Button(T("INVITE", "邀请组队"), GUILayout.Width(110f), GUILayout.Height(32)) && frNick.Trim().Length > 0) { InviteToParty(frNick.Trim()); frNick = ""; }   // 不限好友（STN-R160.2）
            GUILayout.EndHorizontal();
            if (frMsg.Length > 0) GUILayout.Label(frMsg);
            frScroll = GUILayout.BeginScrollView(frScroll);
            BestZoneGui();
            if (friendsNow.incoming.Length > 0)
            {
                GUILayout.Label(T("requests to you", "收到的请求"), PanelHeading);
                foreach (string n in friendsNow.incoming)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(n);
                    if (GUILayout.Button(T("accept", "同意"), GUILayout.Width(70f), GUILayout.Height(30))) FriendPost("accept", n);
                    if (GUILayout.Button(T("decline", "拒绝"), GUILayout.Width(70f), GUILayout.Height(30))) FriendPost("decline", n);
                    ArmedButton("block", n, T("block", "屏蔽"));
                    GUILayout.EndHorizontal();
                }
            }
            if (friendsNow.outgoing.Length > 0)
            {
                GUILayout.Label(T("waiting for an answer", "发出去的请求（等对方同意，7 天没回作废）"), PanelHeading);
                foreach (string n in friendsNow.outgoing)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(n);
                    if (GUILayout.Button(T("withdraw", "撤回"), GUILayout.Width(70f), GUILayout.Height(30))) FriendPost("cancel", n);
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.Label(T("friends", "好友"), PanelHeading);
            if (friendsNow.friends.Length == 0) GUILayout.Label(T("none yet: add one by nickname above", "还没有：在上面按昵称加"));
            var rows = new List<FriendRow>(friendsNow.friends);
            rows.Sort((a, b) => a.online != b.online ? (a.online ? -1 : 1) : string.Compare(a.nickname, b.nickname, StringComparison.OrdinalIgnoreCase));   // 在线的排前面
            foreach (var f in rows) FriendRowGui(f);
            if (friendsNow.blocked.Length > 0)
            {
                GUILayout.Label(T("blocked", "屏蔽的人（发不了好友请求）"), PanelHeading);
                foreach (string n in friendsNow.blocked)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(n);
                    if (GUILayout.Button(T("unblock", "取消屏蔽"), GUILayout.Width(90f), GUILayout.Height(30))) FriendPost("unblock", n);
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        void FriendRowGui(FriendRow f)
        {
            GUILayout.BeginHorizontal();
            var old = GUI.color; if (!f.online) GUI.color = new Color(1f, 1f, 1f, 0.55f);
            string best = f.zone.Length > 0 ? ZoneText(f.zone) : null;
            GUILayout.Label(f.nickname + (f.note.Length > 0 ? "（" + f.note + "）" : "") + "  ·  " + WhereText(f.online, f.where));
            if (best != null) { GUILayout.Label(StarIcon, GUILayout.Width(18f), GUILayout.Height(18f)); GUILayout.Label(best); }   // 他的最佳产区：前面一颗五角星
            GUI.color = old;
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (f.zone.Length > 0 && InStation && phase == Phase.Playing && GUILayout.Button(new GUIContent(StarIcon, T("fly to their best zone", "飞去他的最佳产区")), GUILayout.Width(44f), GUILayout.Height(30)))   // 只有五角星（STN-R65：既是首都，也是收藏）
            {
                try { var slot = ColonyWorld.Parse(f.zone); friendsPanel = false; StartCoroutine(SpaceToFriend(slot, f.nickname)); }
                catch (ArgumentException) { frMsg = T("that zone cannot be read", "这个产区读不出来"); }
            }
            if (f.online && CanInvite(f.nickname) && GUILayout.Button(T("invite", "邀请"), GUILayout.Width(70f), GUILayout.Height(30))) InviteToParty(f.nickname);
            if (GUILayout.Button(T("note", "备注"), GUILayout.Height(30))) { frNoteFor = frNoteFor == f.nickname ? "" : f.nickname; frNote = f.note; }
            ArmedButton("remove", f.nickname, T("remove", "删除"));
            ArmedButton("block", f.nickname, T("block", "屏蔽"));
            GUILayout.EndHorizontal();
            if (frNoteFor == f.nickname)
            {
                GUILayout.BeginHorizontal();
                frNote = GUILayout.TextField(frNote, 40, GUILayout.Height(30));
                if (GUILayout.Button(T("save", "保存"), GUILayout.Width(70f), GUILayout.Height(30))) { FriendPost("note", f.nickname, ",\"note\":" + J(frNote)); frNoteFor = ""; }
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>自己的最佳产区（STN-R64）：好友在名单上看得到，能直接飞过来。在自己的产区里挑一个，或者不标。</summary>
        void BestZoneGui()
        {
            string now = friendsNow.best.Length > 0 ? ZoneText(friendsNow.best) ?? friendsNow.best : T("not marked", "没标");
            GUILayout.BeginHorizontal();
            GUILayout.Label(StarIcon, GUILayout.Width(20f), GUILayout.Height(20f));
            GUILayout.Label(T("my best zone (friends see it and can fly there): ", "我的最佳产区（好友看得到、能飞过来）：") + now, PanelHeading);
            GUILayout.EndHorizontal();
            if (friendsNow.mine.Length == 0) { GUILayout.Label(T("you have no zone yet", "你还没有产区")); return; }
            GUILayout.BeginHorizontal();
            foreach (string z in friendsNow.mine)
                if (z != friendsNow.best && GUILayout.Button(ZoneText(z) ?? z, GUILayout.Height(30))) BestZonePost(z);
            if (friendsNow.best.Length > 0 && GUILayout.Button(T("unmark", "不标了"), GUILayout.Height(30))) BestZonePost("");
            GUILayout.EndHorizontal();
        }
        void BestZonePost(string zone)
        {
            frMsg = T("...", "……");
            StartCoroutine(Http("POST", "/friends/best-zone", text => { frMsg = ""; LoadFriends(); }, why => frMsg = Reason(why), "{\"zone\":" + J(zone) + "}"));
        }

        /// <summary>
        /// 面板底下垫一块不透明的深色（Unity 查看 r545：半透明的框透出后面的场景，灰字看不清）。小标题用浅色粗体（PanelHeading）。
        /// 账号面板也用。
        /// </summary>
        void SolidBack(Rect r)
        {
            var old = GUI.color; GUI.color = new Color(0.10f, 0.11f, 0.14f, 0.94f);
            GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = old;
        }
        GUIStyle panelHeading;
        static Texture2D starIcon;
        /// <summary>
        /// 五角星图标（STN-R65：既代表首都，也代表收藏）：最佳产区就用它。代码里画一张金色的（不用字体里的 ★，有的字体没有这个字会显示成方块）。占位，美术以后换。
        /// </summary>
        static Texture2D StarIcon
        {
            get
            {
                if (starIcon != null) return starIcon;
                const int n = 64; starIcon = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var pts = new Vector2[10];
                for (int i = 0; i < 10; i++) { float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f, r = (i % 2 == 0 ? 0.48f : 0.2f) * n; pts[i] = new Vector2(n * 0.5f + Mathf.Cos(a) * r, n * 0.52f + Mathf.Sin(a) * r); }
                var gold = new Color(1f, 0.82f, 0.2f, 1f);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        int hits = 0;   // 四个子采样点：边上柔一点
                        for (int s = 0; s < 4; s++) if (Inside(pts, new Vector2(x + 0.25f + (s & 1) * 0.5f, y + 0.25f + (s >> 1) * 0.5f))) hits++;
                        starIcon.SetPixel(x, y, new Color(gold.r, gold.g, gold.b, hits / 4f));
                    }
                starIcon.Apply();
                return starIcon;
            }
        }
        static bool Inside(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) c = !c;
            return c;
        }
        GUIStyle PanelHeading { get { if (panelHeading == null) { panelHeading = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold }; panelHeading.normal.textColor = new Color(1f, 0.85f, 0.45f); if (cjkFont != null) panelHeading.font = cjkFont; } return panelHeading; } }

        /// <summary>删除、屏蔽要点两下：第一下变成“再点一次确认”。</summary>
        void ArmedButton(string action, string nickname, string label)
        {
            string key = action + ":" + nickname;
            bool armed = frArmed.Armed(key);
            if (!GUILayout.Button(armed ? T("again to confirm", "再点一次确认") : label, GUILayout.Width(armed ? 120f : 70f), GUILayout.Height(30))) return;
            if (frArmed.Tap(key)) FriendPost(action, nickname);
        }
    }
}
