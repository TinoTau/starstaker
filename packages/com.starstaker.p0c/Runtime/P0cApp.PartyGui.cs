// 队伍画在屏幕上的（STN-R159、R160，归档 V0.27.5 r645）：屏幕左边的队伍框（一人一格）、点一格或点别人头顶的名字出的小菜单、屏幕中间的邀请弹窗。
//   对局里、宇宙里、休闲街里都画（同一套）。
//   队伍框一直画着，画在别的界面底下（STN-R162：面板都是弹窗，挡住一部分就挡住一部分），点击也在别的界面之后接（NameClick）；头顶名字一样，打着的时候也能点。
//   菜单和邀请弹窗画在最上面，所以点击要先于别的界面接：每次画（Repaint）时把按钮的框记进 partyHits，
//   鼠标按下时 OnGUI 一开头先问它（PartyClick，和 ScreenKeyClick 同一个道理），触屏的那一下在 ReadTouch 里用 OnPartyUi 认出来，不当作摇杆。
//   数据和发给服务器的在 P0cApp.Party.cs；召集的弹窗、护盾条的数在 P0cApp.Summon.cs。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        struct PartyHit { public Rect At; public Action Do; }   // Do 是 null：面板空着的地方，点了没事，也不漏给底下
        struct NameHit { public Rect At; public string Nickname; }
        readonly List<PartyHit> partyHits = new List<PartyHit>();
        readonly List<PartyHit> frameHits = new List<PartyHit>();   // 队伍框的每一格
        readonly List<NameHit> nameHits = new List<NameHit>();   // 这一帧画出来的、能点的头顶名字（P0cApp.Names.cs 记）
        string partyMenu; Vector2 partyMenuAt; TwoTap partyArmed; bool menuShut;   // menuShut：这一下按下刚把菜单关掉。 partyMenu：菜单开着的是谁；null 没开
        const float PartyX = 12f, PartyW = 190f, PartyMenuW = 170f;
        static readonly Color NameOfTeammate = new Color(0.45f, 0.75f, 1f), PartyTint = new Color(0.86f, 0.93f, 1f);

        /// <summary>画不画队伍的东西（弹窗）：登录了，而且在宇宙里、休闲街里，或者对局的界面画着（不在过场、镜头里）。</summary>
        bool PartyUiShown
        {
            get
            {
                if (me == null || accountScreen) return false;
                if (InSpace || InLeisure) return true;
                return phase == Phase.Playing && core.Rules != null && !Travelling && cine == null && transit == null && enteringBuilding < 0;
            }
        }
        /// <summary>开着弹出的面板：队伍框、名字可能正被它盖着，点在面板空白处不能漏到底下的那一格上，所以这时只看得见、不接点击。</summary>
        bool PopupOver { get { return !InSpace && !InLeisure && (AnyPanelOpen || friendBuildOpen || core.TradeState == Proto.TradeOpen); } }

        // ---- 点击 ----

        /// <summary>鼠标按下：先于别的界面（OnGUI 一开头，还没设 GUI.matrix）。点在队伍的按钮上就做，点在别处就关掉菜单。</summary>
        void PartyClick(Event e)
        {
            if (e.type != EventType.MouseDown || e.button != 0) return;
            Vector2 p = e.mousePosition / GuiScale;
            menuShut = false;
            if (TakeHit(partyHits, p, e)) return;
            menuShut = partyMenu != null; partyMenu = null;
            if (InSpace || InLeisure) TakeHit(frameHits, p, e);   // 那里没有弹出的面板，队伍框也在最上面
        }
        bool TakeHit(List<PartyHit> hits, Vector2 p, Event e)
        {
            int k = PartyHitAt(hits, p);
            if (k < 0) return false;
            var act = hits[k].Do; e.Use();
            if (act != null) act();
            return true;
        }
        static int PartyHitAt(List<PartyHit> hits, Vector2 p) { for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].At.Contains(p)) return i; return -1; }   // 后画的在上面
        int NameHitAt(Vector2 p) { for (int i = nameHits.Count - 1; i >= 0; i--) if (nameHits[i].At.Contains(p)) return i; return -1; }

        /// <summary>界面都画完以后，没被别的按钮接走的按下：点在队伍框的一格、别人头顶的名字上就开他的菜单。打着的时候也一样（STN-R162），那一下不出手。
        /// 按住右键转视角时指针藏着（锁在正中），那时的左键是出手，不算点名字；拼装台自己的界面空着的地方（asmTapOnUi）也不算。</summary>
        void NameClick(Event e)
        {
            NameHitClick(e);
            if (menuShut && e.type == EventType.MouseDown && e.button == 0) e.Use();   // 点空地只是关菜单：不出手（Unity 第四十四次查看）；点在别的按钮上照样算
            menuShut = false;
        }
        void NameHitClick(Event e)
        {
            if (e.type != EventType.MouseDown || e.button != 0 || InSpace || InLeisure || !PartyUiShown || PopupOver || asmTapOnUi || Cursor.lockState == CursorLockMode.Locked) return;
            if (TakeHit(frameHits, e.mousePosition, e)) return;   // 这时已经按 GuiScale 缩放过
            int k = NameHitAt(e.mousePosition);
            if (k < 0) return;
            OpenPartyMenu(nameHits[k].Nickname, e.mousePosition + new Vector2(8f, 8f)); e.Use();
        }

        /// <summary>屏幕上这一点（像素，原点左下）是不是队伍的按钮：触屏、宇宙场景问它，这一下不当作摇杆、不锁鼠标。头顶的名字不算：触屏按在名字上，摇杆照样能用。</summary>
        bool OnPartyUi(Vector2 screen)
        {
            var p = new Vector2(screen.x, Screen.height - screen.y) / GuiScale;
            return OnChat(screen) || PartyHitAt(partyHits, p) >= 0 || (!PopupOver && PartyHitAt(frameHits, p) >= 0);
        }

        void OpenPartyMenu(string nickname, Vector2 at) { partyMenu = nickname; partyMenuAt = at; partyArmed.Reset(); }

        // ---- 画 ----

        /// <summary>只在 Repaint 里调，别的界面都画完以后。</summary>
        void DrawParty()
        {
            partyHits.Clear();
            if (!PartyUiShown) { partyMenu = null; return; }
            ClayStyles();
            float s = GuiScale; GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));
            float w = Screen.width / s, h = Screen.height / s;
            if (InSpace || InLeisure) PartyFrame(h);   // 对局里的在 Hud 里先画，面板压在它上面
            if (PopupOver) partyMenu = null;
            if (partyMenu != null) PartyMenu(w, h);
            if (HasInvite) InvitePopup(w, h);
            if (Summoning) SummonPopup(w, h);
        }

        void PartyArea(Rect r, Color tint) { Panel(r, tint); partyHits.Add(new PartyHit { At = r }); }
        void PartyButton(Rect r, string label, Color tint, Action act) { HitButton(partyHits, r, label, tint, act); }
        void HitButton(List<PartyHit> hits, Rect r, string label, Color tint, Action act) { Panel(r, tint); FitLabel(r, label, inkCentre); hits.Add(new PartyHit { At = r, Do = act }); }

        /// <summary>写一行字，上下居中，比框宽就写小一点（最小 9 号）：昵称最长 24 个字。</summary>
        static void FitLabel(Rect r, string text, GUIStyle style)
        {
            int keep = style.fontSize; bool wrap = style.wordWrap; var align = style.alignment; style.wordWrap = false;
            if (align == TextAnchor.UpperLeft) style.alignment = TextAnchor.MiddleLeft;
            float wide = style.CalcSize(new GUIContent(text)).x;
            if (wide > r.width - 6f) style.fontSize = Mathf.Max(9, Mathf.FloorToInt(keep * (r.width - 6f) / wide));
            GUI.Label(r, text, style);
            style.fontSize = keep; style.wordWrap = wrap; style.alignment = align;
        }

        /// <summary>队伍框从哪里往下排：让开左上角的面板、消息栏（非 PvE 的写在左上）、小队花元素的按钮、宇宙和休闲街的说明框。</summary>
        float PartyTop { get { return InSpace ? 172f : InLeisure ? 138f : SquadMatch ? 256f : core.Pve.Seen ? 144f : InnerAlarmOn ? 208f : 170f; } }

        void PartyFrame(float h)
        {
            ClayStyles();
            float y = PartyTop, bottom = InSpace ? h - 200f : InLeisure ? h - 426f : h - 318f;   // 下面是聊天框、交易、帮好友建造的按钮、PvE 的消息栏
            int n = partyNow.members.Length;
            float step = n > 0 ? Mathf.Clamp((bottom - y) / n, 26f, 52f) : 0f; bool two = step >= 48f;   // 窗口矮：一格只写一行
            foreach (var m in partyNow.members)
            {
                var r = new Rect(PartyX, y, PartyW, step - 4f); y += step;
                bool self = IsMe(m.nickname);
                string where = self ? T("you", "你") : WhereText(m.online, m.where), name = m.nickname;
                HitButton(frameHits, r, "", !m.online ? ClayOff : partyMenu != null && PartyRules.Same(partyMenu, name) ? ClayAmber : PartyTint, () => OpenPartyMenu(name, new Vector2(r.xMax + 6f, r.y)));
                var old = GUI.color; if (!m.online) GUI.color = new Color(1f, 1f, 1f, 0.5f);   // 掉线的变灰，留在队里
                float tag = m.leader ? 44f : 0f, shield = m.online ? TeammateShield(name) : -1f;
                FitLabel(new Rect(r.x + 8f, r.y + (two ? 3f : shield >= 0f ? -2f : 0f), r.width - 16f - tag, 20f), two || shield >= 0f ? name : name + " · " + where, inkBold);
                if (m.leader) GUI.Label(new Rect(r.xMax - 50f, r.y + (two ? 3f : 0f), 44f, 20f), T("LEAD", "队长"), inkCentre);
                if (shield >= 0f)   // 在同一局里：不写在哪儿，画护盾条
                {
                    var bar = two ? new Rect(r.x + 8f, r.yMax - 19f, r.width - 16f, 10f) : new Rect(r.x + 8f, r.yMax - 5f, r.width - 16f, 3f);
                    Fill(bar, ClayGrey); Fill(new Rect(bar.x, bar.y, bar.width * shield, bar.height), ClayBlue);
                }
                else if (two) FitLabel(new Rect(r.x + 8f, r.y + r.height - 25f, r.width - 16f, 20f), where, ink);
                GUI.color = old;
            }
            if (partyNow.outgoing.Length > 0)
            {
                var r = new Rect(PartyX, y, PartyW, 24f); y += 28f;
                Panel(r, ClayOff); FitLabel(new Rect(r.x + 8f, r.y + 2f, r.width - 16f, 20f), T("invited: ", "等答复：") + string.Join(T(", ", "、"), partyNow.outgoing), ink);
            }
            if ((InSpace || InLeisure) && Time.unscaledTime < awaySaidUntil)
            {
                var r = new Rect(PartyX, y, 360f, 26f);
                Panel(r); FitLabel(new Rect(r.x + 8f, r.y + 3f, r.width - 16f, 20f), awaySaid, ink);
            }
        }

        void PartyMenu(float w, float h)
        {
            string who = partyMenu;
            var acts = PartyRules.ActsOn(me.nickname, who, partyNow.leader, partyNames, partyNow.outgoing, friendNames.Contains(who));
            if (acts.Count == 0) { partyMenu = null; return; }   // 开着自己的菜单时队伍没了（被请出、解散）：跟着关
            float tall = 34f + (acts.Count + 1) * 34f;
            var box = new Rect(Mathf.Clamp(partyMenuAt.x, 4f, w - PartyMenuW - 4f), Mathf.Clamp(partyMenuAt.y, 4f, Mathf.Max(4f, h - tall - 4f)), PartyMenuW, tall);
            PartyArea(box, Color.white);
            FitLabel(new Rect(box.x + 6f, box.y + 6f, box.width - 12f, 22f), who, inkCentre);
            float y = box.y + 32f;
            foreach (var a in acts)
            {
                var act = a; bool armed = partyArmed.Armed(act.ToString());
                PartyButton(new Rect(box.x + 8f, y, box.width - 16f, 30f), armed ? T("again to confirm", "再点一次确认") : ActText(act), armed ? ClayWarn : Color.white, () =>
                {
                    if (PartyRules.NeedsTwoTaps(act) && !partyArmed.Tap(act.ToString())) return;
                    partyMenu = null; PartyDo(act, who);
                });
                y += 34f;
            }
            PartyButton(new Rect(box.x + 8f, y, box.width - 16f, 30f), T("close", "关上"), ClayOff, () => partyMenu = null);
        }

        string ActText(PartyAct a)
        {
            switch (a)
            {
                case PartyAct.Invite: return T("invite to party", "邀请组队");
                case PartyAct.Promote: return T("make leader", "移交队长");
                case PartyAct.Kick: return T("remove from party", "请出队伍");
                case PartyAct.Leave: return T("leave party", "退队");
                case PartyAct.AddFriend: return T("add friend", "加好友");
                default: return T("block", "屏蔽");
            }
        }

        void PartyDo(PartyAct a, string who)
        {
            switch (a)
            {
                case PartyAct.Invite: InviteToParty(who); break;
                case PartyAct.Promote: PartyPost("promote", who); break;
                case PartyAct.Kick: PartyPost("kick", who); break;
                case PartyAct.Leave: PartyPost("leave", null, T("you left the party", "你退出了队伍")); break;
                case PartyAct.AddFriend: FriendPost("request", who, "", Tell, T("friend request sent to ", "发出了好友请求：") + who); break;
                case PartyAct.Block: FriendPost("block", who, "", Tell, T("blocked: ", "屏蔽了：") + who); break;
            }
        }

        const float PopupRow = 24f;
        /// <summary>
        /// 邀请、召集的弹窗，屏幕中间偏上（不盖住自己的人）。lines 一行一句，头一行是标题；下面依次是还剩几秒（到 until）、留给 rows 行的地方（从 at 画起，一行 PopupRow 高）、点了没成的原因（inviteMsg）、两个键（left、right）。
        /// </summary>
        void Popup(float w, float h, float until, int rows, out Rect at, out Rect left, out Rect right, params string[] lines)
        {
            bool said = inviteMsg.Length > 0;
            float tall = 90f + lines.Length * 22f + rows * PopupRow + (said ? 22f : 0f);
            var box = new Rect(w * 0.5f - 190f, Mathf.Max(60f, h * 0.5f - 50f - tall), 380f, tall);
            PartyArea(box, Color.white);
            var line = new Rect(box.x + 10f, box.y + 10f, box.width - 20f, 22f);
            foreach (string text in lines) { FitLabel(line, text, inkCentre); line.y += 22f; }
            GUI.Label(line, T("", "还剩 ") + Mathf.Max(0, Mathf.CeilToInt(until - Time.unscaledTime)) + T(" s left", " 秒"), inkCentre); line.y += 22f;
            at = new Rect(line.x, line.y + 4f, line.width, 22f); line.y += rows * PopupRow;
            if (said) { FitLabel(line, inviteMsg, inkCentre); line.y += 22f; }
            left = new Rect(box.x + 16f, line.y + 8f, 168f, 40f); right = new Rect(box.xMax - 184f, left.y, 168f, 40f);
        }
        /// <summary>弹窗上的一个键：发一个队伍的操作；上一下还没回来时是灰的。</summary>
        void PostButton(Rect r, string label, Color tint, string action) { PartyButton(r, label, partyBusy ? ClayOff : tint, () => PartyPost(action, null)); }

        void InvitePopup(float w, float h)
        {
            Rect at, left, right;
            Popup(w, h, inviteUntil, 0, out at, out left, out right, partyNow.inviteFrom + T(" invites you to a party", " 邀请你加入队伍"));
            PostButton(left, T("ACCEPT", "接受"), ClayGo, "accept"); PostButton(right, T("DECLINE", "拒绝"), ClayWarn, "decline");
        }
    }
}
