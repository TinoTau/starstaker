// 召集，客户端这一半（STN-R160，照魔兽世界的就位确认；归档 V0.27.5 r648。规矩在服务器的 Parties.Summons.cs，开房间在 Summoning.cs）：
//   有队友时开自己产区的 PvE、占领、产区 PvP、双船、战术小队，挑战别人的关卡，先不走：把要连的那一局的地址交给服务器（SummonFirst），队友答“去”“不去”。
//   出发了（GET /party 的 summon.departed），开局的人和答了“去”的人走同一段（SummonGo）：手上的事到此结束，连 mode=summoned——服务器认得请了谁，进的是同一局。
//   坐船来打的 PvP 只有队长能开（守自己产区的是地主），别的谁开都行（PartyRules.OnlyLeaderOpens）。挑战关卡没人一起去：在自己电脑上玩。
//   答了“去”的人在哪都收得到：对局里推提示，宇宙里、休闲街、本机玩关卡从隔几秒的 GET /party 里来。
//   屏幕中间的弹窗（SummonPopup）、对局里“等队友到齐”（SummonWaiting）、队伍框上的护盾条（TeammateShield）也在这里。
using System;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        [Serializable] sealed class SummonAnswerReply { public string nickname = ""; public int answer = 0; }   // answer：0 还没答 1 去 2 不去（服务器的 SummonAnswer）
        [Serializable] sealed class SummonReply { public int id = 0, civ = 0, size = 0; public string by = "", mode = "", zone = "", side = "", level = "", title = ""; public float left = 0f; public bool departed = false; public SummonAnswerReply[] answers = new SummonAnswerReply[0]; }

        const string SummonedQuery = "?mode=summoned";
        const float SummonEverySec = 1f;   // 召集着的时候多久问一次（倒数、谁答了、出发了没有）
        int summonSeen, summonDone;        // summonSeen：上一次取到的是哪一次召集；summonDone：已经照着出发过的那一次（没连上也不再试）
        float summonUntil;
        bool summonGoing;                  // 正在照召集连：Connect 用 SummonedQuery，别人的产区也取得

        string summonBy = ""; int summonSize;   // 照着出发的那一次：谁开的（自己开的是空的）、一共几个人。连着的是 SummonedQuery 才算数

        /// <summary>这一局是队友开的：他的昵称；自己开的、不是召集来的是空的。</summary>
        string OpenedBy { get { return lastQuery == SummonedQuery ? summonBy : ""; } }
        bool Summoning { get { return partyNow.summon.id > 0 && !partyNow.summon.departed && Time.unscaledTime < summonUntil + 3f; } }
        bool SummonIsMine { get { return me != null && PartyRules.Same(partyNow.summon.by, me.nickname); } }
        int MySummonAnswer { get { foreach (var a in partyNow.summon.answers) if (PartyRules.Same(a.nickname, me.nickname)) return a.answer; return 0; } }

        /// <summary>开一局之前问一次：有队友就先召集、返回 true（调用的人到此为止，还留在原地）；一个人返回 false，照常走。query 是要连的那一局；坐船来打的 PvP 带上 pvpMode（玩法的词）、side，不是队长的开不了，说原因。</summary>
        bool SummonFirst(string query, string pvpMode = null, string side = "")
        {
            if (partyNames.Count < 2) return false;
            if (pvpMode != null && !PartyRules.Same(partyNow.leader, me.nickname) && PartyRules.OnlyLeaderOpens(pvpMode, side)) { SummonSay(T("in a party only the leader opens this match: ask ", "有队伍时这种对局只有队长能开：请队长开（") + partyNow.leader + T("", "）")); return true; }
            if (partyNow.summon.id > 0) { SummonSay(T("your party is already being summoned", "队里正在召集：等这一次完了再开")); return true; }
            PartyPost("summon", null, "", "{\"query\":" + J(query) + "}");
            return true;
        }

        /// <summary>说一句开不成的原因：正中那一行（只写一处，STN-R123.2）；宇宙里、休闲街里写在队伍框下面。</summary>
        void SummonSay(string text) { if (InSpace || InLeisure) SayFeed(text); else Notice(text, 6f); }

        /// <summary>取到了新的队伍（TakeParty）。</summary>
        void TakeSummon()
        {
            var s = partyNow.summon;
            if (s == null) s = partyNow.summon = new SummonReply();
            if (s.id == 0) { summonSeen = summonDone = 0; return; }
            summonUntil = Time.unscaledTime + s.left;
            partyNextAt = Mathf.Min(partyNextAt, Time.unscaledTime + SummonEverySec);
            if (s.id == summonSeen) return;
            summonSeen = s.id; inviteMsg = "";
            if (InSpace) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }   // 手动飞的时候鼠标锁着：放开，才点得到按钮
        }

        /// <summary>每帧（PartyStep）：出发了就走。正在去别处的路上（取产区、连接、过场）先等它停下来。</summary>
        void SummonStep()
        {
            var s = partyNow.summon;
            if (s.id == 0 || !s.departed || s.id == summonDone) return;
            if (travelJoining || phase == Phase.Connecting || Travelling || (spaceJoining && phase != Phase.Playing)) return;
            summonDone = s.id;
            summonBy = SummonIsMine ? "" : s.by; summonSize = s.size;
            if (s.mode == "level") SummonGoLevel(s.level, s.size);
            else if (s.zone.Length == 0) SummonGoShip(s.mode);
            else SummonGo(ColonyWorld.Parse(s.zone), s.mode, s.side);
            if (SummonIsMine) arriveNote = SummonAbsent(s);   // 进了那一局再说：当场写的那句，一换局就清掉了（第五十次查看：队友答“不去”，开局的人没看到就出发了）
        }

        /// <summary>出发时没答“去”的人写成一句；都去的是空的。</summary>
        string SummonAbsent(SummonReply s)
        {
            string who = "";
            foreach (var a in s.answers) if (a.answer != 1) who += (who.Length > 0 ? T(", ", "、") : "") + a.nickname;
            return who.Length > 0 ? T("not coming this time: ", "这次没一起来：") + who : "";
        }

        /// <summary>照召集去挑战关卡：一起的进服务器的房间（关卡的内容随握手发来）；没人一起去的，自己在本机玩。</summary>
        void SummonGoLevel(string id, int size)
        {
            if (!LevelChallenge.InServerRoom(Mathf.Max(1, size))) { StartCoroutine(ChallengeAlone(id, true)); return; }
            DropEverything();
            ChallengeInRoom(id);
        }

        /// <summary>照召集去打双船、战术小队：没有产区要取，直接连。</summary>
        void SummonGoShip(string key)
        {
            DropEverything();
            BeginTravel(key == "squad" ? T("summoned: tactical squad", "召集：战术小队") : T("summoned: dual ship", "召集：双船"));
            mode = Array.IndexOf(ModeKeys, key); playingLevel = null; joinMsg = "";
            summonGoing = true; Connect(); summonGoing = false;
        }

        /// <summary>照召集出发。手上的事到此结束，和自己退出是同一回事（背包里的素材和钱，服务器在断开时送进仓库）。</summary>
        void SummonGo(ZoneId slot, string key, string sideOf)
        {
            bool claim = key == "claim", pvp = key == "pvp";
            // 开局的人是从这个产区的游历里开的：打完回这里（STN-R87，和一个人开时一样）
            int back = SummonIsMine && !claim && !pvp && !InSpace && !InLeisure && phase == Phase.Playing && CameByShip && pveZone && zone != null && zone.Mine && zone.Slot == slot ? mode : -1;
            DropEverything();
            BeginTravel(claim ? T("summoned: the fight for this zone begins", "召集：占领对局开始") : pvp && sideOf != "def" ? T("summoned: landing outside the fortress", "召集：降落在堡垒外的进攻方落点") : T("summoned: teleporting to the zone", "召集：传送到产区"));
            if (pvp) { pvpSide = sideOf; pvpAbandoned = false; pvpAfterMsg = ""; }
            mode = Array.IndexOf(ModeKeys, pvp ? "pvp" : "pve"); pveZone = !claim; pveFort = null; playingLevel = null; joinMsg = "";
            zoneBackNext = back;
            summonGoing = true;
            if (claim) { landedSlot = slot; Connect(); summonGoing = false; return; }   // 占领的场地两边按编号现算，不用先取
            zoneWant = slot; landedSlot = ZoneId.None;
            StartCoroutine(SummonJoin());
        }

        /// <summary>先取回那个产区立着的堡垒、本机登记同一份，再连（和进自己的产区同一段）。没取到：回空间站，说原因。</summary>
        System.Collections.IEnumerator SummonJoin()
        {
            yield return FlyJoin();
            summonGoing = false;
            if (phase == Phase.Menu) SummonFailed(joinMsg);
        }

        /// <summary>没进去：回空间站，消息栏说原因。</summary>
        void SummonFailed(string why)
        {
            NetClose(); phase = Phase.Menu; status = ""; travelNote = null;
            GoStation(); SayFeed(why);
        }
        /// <summary>服务器没让进：召集的那一局已经开打、打完了；或者开局的人先走、回自己的产区，队友还在里面打（正在打的产区不能游历，TPL-R43）。返回 true：处理了，不用显示“连不上”。</summary>
        bool JoinRefused()
        {
            if (phase != Phase.Connecting) return false;
            string why = lastQuery == SummonedQuery ? T("too late: that match has already started, or it is over", "没赶上：那一局已经开打，或者已经结束了")
                : backToVisit ? T("your party is still fighting in your zone: back to the station for now", "队友还在你的产区里打，现在进不去：先回空间站") : null;
            if (why == null) return false;
            transit = null; cineArt.Clear();
            SummonFailed(why);
            return true;
        }
        bool backToVisit, backNext;   // 正在从自己产区的 PvE 回同一个产区的游历（BackToZoneVisit）；连上了、连别处就清掉

        /// <summary>不管人在哪（对局、内部世界、宇宙、休闲街、本机玩关卡）、开着什么面板：都停下来，断开。</summary>
        void DropEverything()
        {
            if (InSpace) SpaceJoinFailed();
            if (leisure != null) { Destroy(leisure.gameObject); leisure = null; }
            GroundPlaceEnd(); CloseStationPanel();
            stationLeaveOpen = gearOpen = accountPanel = friendsPanel = mapOpen = parkingOpen = zoneShipOpen = zonePveOpen = zonePvpOpen = zoneDeskHere = friendBuildOpen = false;
            CineStop(); cineArt.Clear(); transit = null; enteringBuilding = -1; outerQuery = null; localToLab = false; asmTesting = false; arriveNote = "";
            if (phase == Phase.Playing && localMatch == null) SaveStats();
            NetClose(); phase = Phase.Menu; status = "";
        }

        /// <summary>召集的提示写成一句话（ServerNotice 分过来的）。是召集的返回 true。</summary>
        bool SummonNotice(byte kind, string about)
        {
            bool self = me != null && PartyRules.Same(me.nickname, about);
            switch (kind)
            {
                case Proto.NoticeSummoned: return true;   // 有弹窗，消息栏不写
                case Proto.NoticeSummonGo: Tell(about + T(" is coming", " 去")); return true;
                case Proto.NoticeSummonStay: Tell(about + T(" is not coming", " 不去")); return true;
                case Proto.NoticeSummonDepart: if (!self) Tell(T("leaving with ", "出发，跟着 ") + about); return true;
                case Proto.NoticeSummonOff: Tell(about + T(" called it off", " 的召集取消了")); return true;
                case Proto.NoticeSummonMissed: Tell(about + T(" left without you", " 已经出发了，你没赶上")); return true;
                case Proto.NoticeSummonFailed: SummonSay(T("the match could not be opened: ", "这一局没开成：") + ServerSays(about)); return true;
                default: return false;
            }
        }

        // ---- 画 ----

        string SummonWhere()
        {
            var s = partyNow.summon;
            if (s.mode == "level") return T("challenge the level: ", "挑战关卡：") + s.title;
            if (s.mode == "dualship") return T("dual ship (PvP against bots)", "双船（PvP，对面是代打）");
            if (s.mode == "squad") return T("tactical squad (PvP against bots)", "战术小队（PvP，对面是代打）");
            bool pvp = s.mode == "pvp";
            string what = s.mode == "claim" ? T("claim ", "占领 ") : pvp && s.side != "def" ? T("attack ", "攻 ") : T("defend ", "守 ");
            return what + (ZoneText(s.zone) ?? s.zone) + (pvp ? T(" (PvP against bots)", "（PvP，对面是代打）") : T(" (PvE, civ ", "（PvE，文明 ") + s.civ + T(")", "）"));
        }

        /// <summary>召集的弹窗，和邀请弹窗同一个位置、同一种画法。被召集的人：谁、去哪、还剩几秒，去、不去（答了去还能改）；开局的人：每个人的答复，出发、取消。</summary>
        void SummonPopup(float w, float h)
        {
            var s = partyNow.summon; bool mine = SummonIsMine; int answer = mine ? 0 : MySummonAnswer;
            if (!mine && answer == 2) return;   // 答了不去：收起来
            int rows = mine ? s.answers.Length : 0; bool said = inviteMsg.Length > 0;
            float tall = 138f + rows * 24f + (said ? 22f : 0f);
            var box = new Rect(w * 0.5f - 190f, Mathf.Max(60f, h * 0.5f - 50f - tall), 380f, tall);
            PartyArea(box, Color.white);
            FitLabel(new Rect(box.x + 10f, box.y + 8f, box.width - 20f, 24f), mine ? T("waiting for your party", "召集队友，等答复") : answer == 1 ? T("you are going: waiting for ", "你答应了，等出发：") + s.by : s.by + T(" summons you", " 召集你"), inkCentre);
            FitLabel(new Rect(box.x + 10f, box.y + 32f, box.width - 20f, 22f), SummonWhere(), inkCentre);
            GUI.Label(new Rect(box.x + 10f, box.y + 54f, box.width - 20f, 22f), T("", "还剩 ") + Mathf.Max(0, Mathf.CeilToInt(summonUntil - Time.unscaledTime)) + T(" s left", " 秒"), inkCentre);
            float y = box.y + 80f;
            for (int i = 0; i < rows; i++, y += 24f)
            {
                var a = s.answers[i];
                FitLabel(new Rect(box.x + 24f, y, 220f, 22f), a.nickname, inkBold);
                GUI.Label(new Rect(box.xMax - 124f, y, 100f, 22f), a.answer == 1 ? T("going", "去") : a.answer == 2 ? T("not going", "不去") : T("...", "还没答"), inkCentre);
            }
            if (said) { FitLabel(new Rect(box.x + 10f, y - 4f, box.width - 20f, 22f), inviteMsg, inkCentre); y += 22f; }
            Rect left = new Rect(box.x + 16f, y + 4f, 168f, 40f), right = new Rect(box.xMax - 184f, y + 4f, 168f, 40f);
            Color go = partyBusy ? ClayOff : ClayGo, no = partyBusy ? ClayOff : ClayWarn;
            if (mine)
            {
                PartyButton(left, T("LEAVE NOW", "出发"), go, () => PartyPost("depart", null));
                PartyButton(right, T("CALL OFF", "取消"), no, () => PartyPost("unsummon", null));
                return;
            }
            if (answer != 1) PartyButton(left, T("GO", "去"), go, () => PartyPost("go", null));
            PartyButton(answer == 1 ? new Rect(box.x + 106f, left.y, 168f, 40f) : right, answer == 1 ? T("NOT GOING AFTER ALL", "不去了") : T("STAY", "不去"), no, () => PartyPost("stay", null));
        }

        /// <summary>对局里、还没开战：等队友到齐（几个到了、一共几个）。</summary>
        void SummonWaiting(float w)
        {
            int want = !core.Rules.Pve.Pvp ? core.Rules.Pve.Party : lastQuery == SummonedQuery ? summonSize : 0;   // 坐船来打的 PvP：一方几个人里有代打，等的只是一起来的真人
            if (core.Pve.Phase != PvePhase.None || want < 2) return;
            var r = new Rect(w * 0.5f - 230f, topColumnBottom + 82f, 460f, 34f);   // 在正中那一行通知（DrawNotice）下面
            Panel(r); FitLabel(r, T("waiting for your party: ", "等队友到齐：") + core.Names.Count + " / " + want + T(" (starts by itself after half a minute)", "（到齐就开战，最多等半分钟）"), inkCentre);
        }

        /// <summary>和我在同一局里（不算空间站）的这个人的护盾值几成；自己也算。不在同一局、看不见是 -1。</summary>
        float TeammateShield(string nickname)
        {
            if (InSpace || InLeisure || InStation || phase != Phase.Playing || core.Rules == null || core.Entity < 0) return -1f;
            if (PartyRules.Same(nickname, me.nickname)) return core.Alive ? Mathf.Clamp01(core.Shield / Mathf.Max(1f, core.OwnMaxShield)) : 0f;
            foreach (var kv in core.Names)
            {
                RemoteEntity e;
                if (!PartyRules.Same(kv.Value, nickname)) continue;
                return !core.GetRemote(kv.Key, clockMs, out e) ? -1f : e.Alive ? Mathf.Clamp01(e.Shield01) : 0f;
            }
            return -1f;
        }
    }
}
