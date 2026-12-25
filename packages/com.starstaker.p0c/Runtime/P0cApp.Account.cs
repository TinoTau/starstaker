// 登录（TPL-R173 至 R176，归档 V0.27.6 第一百八十二节；服务器那一半在 server/StarStaker.Server/AccountApi.cs）：
//   第一次进游戏先起昵称（一个输入框，起完就进）——起了昵称就是一个账号，没设密码时只认这个浏览器（cookie）或这台机器（本机存的令牌）。
//   设了密码可以在客户端和别的浏览器登录；改昵称前要先设账号名（要有密码）；设了密码才能交易。
//   令牌：网页版不碰它（浏览器的 cookie 自己带着）；客户端（桌面、编辑器）存在本机，网页请求和对局连接都放在请求头里。
//   第一次拿到值钱的东西（首领部位材料）、第一次打开拍卖行时，没设密码的提醒一次。
using System;
using System.Collections;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        [Serializable] sealed class AccountReply { public string token = "", nickname = "", login = "", error = ""; public long account; public bool password; }

        AccountReply me;          // 此刻登录的账号；null：还不知道（要先问服务器），或者没登录
        bool accountScreen;       // 起昵称、登录的那一页开着（TPL-R176：先起昵称再进）
        bool accountLoginMode;    // 那一页是“我已经有账号：登录”
        bool accountPanel;        // 游戏里的账号面板（屏幕右侧的账号键打开）
        bool accountChecking;
        Action afterAccount;      // 知道是谁以后接着做的（连那一局）
        string acNick = "", acName = "", acPass = "", acOld = "", acNew = "", acLogin = "", acMsg = "";

        const string SessionKey = "starstaker_session", OldGuestPref = "starstaker_player";
        static string SessionToken { get { return WebEnv.IsWeb ? "" : PlayerPrefs.GetString(SessionKey, ""); } }
        static void KeepSession(string token) { if (WebEnv.IsWeb) return; PlayerPrefs.SetString(SessionKey, token ?? ""); PlayerPrefs.Save(); }
        /// <summary>编辑器菜单（P0cTools）向服务器说“我是谁”用的令牌：和游戏里存的是同一个。</summary>
        public static string SessionTokenForTools() { return PlayerPrefs.GetString(SessionKey, ""); }
        /// <summary>登录以前这台设备用过的游客标识（有的话）：起昵称时交给服务器，原来的家当并进新账号（只一次）。</summary>
        static string OldGuestKey() { string k = PlayerPrefs.GetString(OldGuestPref, ""); return k.Length > 0 ? k : null; }

        /// <summary>连一局之前先知道是谁：知道了返回 false（直接连）；不知道先问服务器，没登录就开起昵称那一页，好了再做 then。</summary>
        bool NeedAccount(Action then)
        {
            if (me != null) return false;
            afterAccount = then;
            if (!accountChecking) StartCoroutine(CheckAccount());
            return true;
        }

        IEnumerator CheckAccount()
        {
            accountChecking = true;
            yield return Http("GET", "/account/me", AccountReady, why => { if (LoggedOut(why)) { accountScreen = true; acMsg = ""; } else status = why; });
            accountChecking = false;
        }
        static bool LoggedOut(string why) { return why.Contains("not logged in") || why.Contains("log in again"); }

        /// <summary>服务器回了账号（起昵称、登录、查自己、改了什么）：记下来；带着新令牌的存起来；有等着的就接着做。</summary>
        void AccountReady(string text)
        {
            var r = JsonUtility.FromJson<AccountReply>(text);
            if (!string.IsNullOrEmpty(r.token)) KeepSession(r.token);
            me = r; accountScreen = false; acMsg = ""; acPass = ""; acOld = ""; acNew = "";
            partyPoll.NextAt = 0f;   // 队伍也重取（P0cApp.Party.cs 的 PartyStep）
            LoadFriends();   // 头顶金色、好友键上的请求数要用（P0cApp.Friends.cs）
            var then = afterAccount; afterAccount = null;
            if (then != null) then();
        }

        /// <summary>服务器说登录过期了（别的请求里）：忘掉，下次连局时重新登录。</summary>
        void AccountLost() { me = null; KeepSession(""); }

        /// <summary>出错时服务器回的 {"error": "..."} 取出原因、换成中文。</summary>
        string Reason(string why)
        {
            if (why.StartsWith("{", StringComparison.Ordinal)) { try { var r = JsonUtility.FromJson<AccountReply>(why); if (!string.IsNullOrEmpty(r.error)) why = r.error; } catch (ArgumentException) { } }
            return ServerSays(why);
        }

        static string J(string s) { return "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        void AccountPost(string path, string json, string doneMsg = "", Action done = null)
        {
            acMsg = T("...", "……");
            StartCoroutine(Http("POST", path, text => { AccountReady(text); acMsg = doneMsg; if (done != null) done(); }, why => acMsg = Reason(why), json));
        }

        /// <summary>起昵称、登录的那一页（还没进游戏时盖住一切）。</summary>
        void AccountScreen(float w, float h)
        {
            ClayStyles();
            float bw = Mathf.Min(480f, w - 40f);
            GUILayout.BeginArea(new Rect(w * 0.5f - bw * 0.5f, h * 0.18f, bw, h * 0.64f), boxStyle);
            GUILayout.Label("StarStaker", big);
            if (!accountLoginMode)
            {
                GUILayout.Label(T("Pick a nickname to start playing. Set a password later to log in on other devices.", "起个昵称就能开始玩。以后设了密码，就能在客户端和别的浏览器登录。"));
                acNick = GUILayout.TextField(acNick, 24, GUILayout.Height(34));
                if (GUILayout.Button(T("START", "开始玩"), GUILayout.Height(42)))
                {
                    string old = OldGuestKey();
                    AccountPost("/account/start", "{\"nickname\":" + J(acNick) + (old != null ? ",\"guest\":" + J(old) : "") + "}", "", () => { PlayerPrefs.DeleteKey(OldGuestPref); PlayerPrefs.Save(); });   // 原来的家当并进来了：游客标识不再用
                }
                if (GUILayout.Button(T("I already have an account: log in", "我已经有账号：登录"), GUILayout.Height(32))) { accountLoginMode = true; acMsg = ""; }
            }
            else
            {
                GUILayout.Label(T("account name (or nickname, if you never set one)", "账号名（没设过账号名的填昵称）"));
                acName = GUILayout.TextField(acName, 24, GUILayout.Height(32));
                GUILayout.Label(T("password", "密码"));
                acPass = GUILayout.PasswordField(acPass, '*', 128, GUILayout.Height(32));
                if (GUILayout.Button(T("LOG IN", "登录"), GUILayout.Height(42))) AccountPost("/account/login", "{\"name\":" + J(acName) + ",\"password\":" + J(acPass) + "}");
                if (GUILayout.Button(T("back: pick a new nickname", "返回：起一个新昵称"), GUILayout.Height(32))) { accountLoginMode = false; acMsg = ""; }
            }
            if (acMsg.Length > 0) GUILayout.Label(acMsg);
            GUILayout.EndArea();
        }

        /// <summary>游戏里的账号面板：设密码、设账号名、改昵称、退出（全是按钮，TPL-R170）。</summary>
        void AccountPanel(float w, float h)
        {
            if (me == null) { accountPanel = false; return; }
            ClayStyles();
            var area = new Rect(20f, 60f, Mathf.Min(460f, w - 40f), h - 120f);
            SolidBack(area);   // P0cApp.Friends.cs：垫一块不透明的底，字看得清
            GUILayout.BeginArea(area, boxStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label(T("ACCOUNT", "账号"), big);
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(80f), GUILayout.Height(32))) accountPanel = false;
            GUILayout.EndHorizontal();
            bool hasLogin = !string.IsNullOrEmpty(me.login);
            GUILayout.Label(T("nickname: ", "昵称：") + me.nickname + "    " + T("account name: ", "账号名：") + (hasLogin ? me.login : T("not set", "没设")) + "    " + T("password: ", "密码：") + (me.password ? T("set", "已设") : T("not set", "没设")));
            if (!me.password) GUILayout.Label(T("Without a password this account lives only in this browser or on this machine, and cannot trade.", "没设密码：账号只在这个浏览器（或这台机器）上，清了数据就找不回来，也不能交易。"));
            // 密码
            if (me.password) { GUILayout.Label(T("old password", "旧密码")); acOld = GUILayout.PasswordField(acOld, '*', 128, GUILayout.Height(30)); }
            GUILayout.Label(T("new password (at least 8 characters)", "新密码（至少 8 位）"));
            acNew = GUILayout.PasswordField(acNew, '*', 128, GUILayout.Height(30));
            if (GUILayout.Button(me.password ? T("CHANGE PASSWORD (other devices log out)", "改密码（别的设备会退出）") : T("SET PASSWORD", "设密码"), GUILayout.Height(34)))
                AccountPost("/account/password", "{" + (me.password ? "\"old\":" + J(acOld) + "," : "") + "\"password\":" + J(acNew) + "}", T("password saved", "密码设好了"));
            // 账号名：改昵称之前要有（TPL-R175）
            if (!hasLogin)
            {
                GUILayout.Label(T("account name: only for logging in, cannot be changed; needed before changing the nickname", "账号名：只用来登录，设了不能改；改昵称之前要先设") + (me.password ? "" : T(" (uses the new password above)", "（同时用上面填的新密码）")));
                acLogin = GUILayout.TextField(acLogin, 24, GUILayout.Height(30));
                if (GUILayout.Button(T("SET ACCOUNT NAME", "设账号名"), GUILayout.Height(34)))
                    AccountPost("/account/login-name", "{\"name\":" + J(acLogin) + (me.password ? "" : ",\"password\":" + J(acNew)) + "}", T("account name set", "账号名设好了"));
            }
            // 昵称
            GUILayout.Label(hasLogin ? T("new nickname", "新昵称") : T("set an account name first to change the nickname", "先设账号名才能改昵称"));
            if (hasLogin)
            {
                acNick = GUILayout.TextField(acNick, 24, GUILayout.Height(30));
                if (GUILayout.Button(T("CHANGE NICKNAME", "改昵称"), GUILayout.Height(34))) AccountPost("/account/nickname", "{\"nickname\":" + J(acNick) + "}", T("nickname changed", "昵称改好了"));
            }
            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(T("LOG OUT", "退出登录"), GUILayout.Height(34))) LogOut(false);
            if (GUILayout.Button(T("LOG OUT EVERYWHERE", "所有设备都退出"), GUILayout.Height(34))) LogOut(true);
            GUILayout.EndHorizontal();
            if (acMsg.Length > 0) GUILayout.Label(acMsg);
            GUILayout.EndArea();
        }

        /// <summary>退出：服务器作废会话（网页版顺带清掉 cookie），本机忘掉令牌，离开这一局，回到起昵称、登录那一页。</summary>
        void LogOut(bool everywhere)
        {
            StartCoroutine(Http("POST", "/account/logout", text => { }, why => { }, everywhere ? "{\"all\":true}" : "{}"));
            AccountLost(); accountPanel = false; friendsPanel = false; friendsNow = new FriendsReply(); friendNames.Clear(); frMsg = ""; frNick = ""; arriveNote = "";   // 换号：不留上一个号的提示（Unity 查看 r545）
            ForgetParty();
            NetClose(); phase = Phase.Menu; status = "";
            accountScreen = true; accountLoginMode = true; afterAccount = GoStation;
            acMsg = ""; acNick = ""; acLogin = ""; acName = ""; acPass = "";   // 回到登录页：不留上一个号的话和名字
        }

        /// <summary>没设密码时提醒一次（每个原因各一次，记在本机）：第一次拿到首领部位材料、第一次打开拍卖行（TPL-R176）。</summary>
        void RemindPassword(string why)
        {
            if (me == null || me.password) return;
            string key = "starstaker_pw_hint_" + me.account + "_" + why;   // 按账号记（同一台机器上的新号也提醒一次，Unity 查看 r539）
            if (PlayerPrefs.GetInt(key, 0) == 1) return;
            PlayerPrefs.SetInt(key, 1); PlayerPrefs.Save();
            Feed(T("Set a password (ACCOUNT key, right): without one you cannot use the auction house", "设个密码吧（右侧“账号”键）：没密码不能用拍卖行、换设备找不回"));   // 消息栏一行写得下（Unity 查看 r537）
        }
    }
}
