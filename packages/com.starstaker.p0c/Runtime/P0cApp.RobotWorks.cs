// PvP 机器人在客户端的界面（V0.27.6 第一百一十九节；TPL-R98、R101、R102、R104）。规矩和价目在模拟包的 RobotForge，存档和扣素材在服务器（/robots），这里只是界面。
//   制造中心（空间站里走到机器跟前按 G）：两个大按钮——造一台（主武器随机，TPL-R105）、买修理包。造好的进仓库，这里不列清单。
//   机器人仓库：一堆一堆的格子（没强化的按主武器一堆，强化的按主武器加词条一堆，要修的另一堆，一堆最多 100 台）；点一堆可以强化一台、拆一台、修一台。
//   编组运兵舱（P0cApp.RobotPods.cs）：把一堆一堆拖进 10 个运兵舱。
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>仓库里的一堆（RobotForge.StackKey 相同的机器人，最多 RobotForge.StackMax 台）。</summary>
        sealed class RobotStack { public string Key; public ForgedRobot Sample; public readonly List<long> Ids = new List<long>(); }

        bool worksOpen; int worksView;                    // 面板开着；0 制造、1 机器人仓库
        string worksMsg = "";                             // 上一次的结果：服务器说的话，或者“造出了一台……”
        int[] worksStock = new int[0]; int worksKits;     // 仓库里的素材数、修理包数
        readonly List<ForgedRobot> worksRobots = new List<ForgedRobot>();
        readonly List<RobotStack> worksStacks = new List<RobotStack>();
        int worksPart = MatchRuleSet.MatTail;             // 强化用哪种部位材料
        string worksPick;                                 // 仓库里点中的那一堆
        long worksNewest = -1;                            // 上一次看到的最大编号（认出刚造出来的那台）

        void ToggleRobotWorks() { worksOpen = !worksOpen; worksView = 0; worksMsg = ""; worksPick = null; if (worksOpen) WorksAsk("GET", "/robots", "", null); }

        /// <summary>向服务器要一次：成功就照它回的整张表更新（said 不是 null 时交给它写一句结果），不成就把它说的话写在面板上。</summary>
        void WorksAsk(string method, string path, string query, System.Func<string> said)
        {
            StartCoroutine(Http(method, path + "?" + IdentityQuery() + query, text => { ReadWorks(text); worksMsg = said != null ? said() : ""; }, why => worksMsg = why));
        }

        /// <summary>读服务器回的表（RobotsApi.cs）：materials 一行、kits 一行，后面一行一台机器人；再分成堆。</summary>
        void ReadWorks(string text)
        {
            worksRobots.Clear(); worksStacks.Clear();
            foreach (string line in text.Split('\n'))
            {
                string[] f = line.Split(' ');
                if (f[0] == "materials") { worksStock = new int[f.Length - 1]; for (int m = 0; m < worksStock.Length; m++) int.TryParse(f[m + 1], out worksStock[m]); }
                else if (f[0] == "kits" && f.Length >= 2) int.TryParse(f[1], out worksKits);
                else if (f[0] == "robot" && f.Length >= 8)
                    worksRobots.Add(new ForgedRobot { Id = long.Parse(f[1]), Kind = f[2], Usable = f[3] == "1", Part = int.Parse(f[4]), Rog = int.Parse(f[5]), Weapon = f[6] == "-" ? "" : f[6], Enhance = f[7] == "-" ? "" : f[7] });
            }
            foreach (var r in worksRobots)
            {
                string key = RobotForge.StackKey(r);
                var s = worksStacks.Find(x => x.Key == key && x.Ids.Count < RobotForge.StackMax);
                if (s == null) { s = new RobotStack { Key = key, Sample = r }; worksStacks.Add(s); }
                s.Ids.Add(r.Id);
            }
            PodsAfterRead();
        }

        int WorksHave(int material) { return material < worksStock.Length ? worksStock[material] : 0; }
        /// <summary>这台拿的主武器的名字（老数据没有武器的写兵种）。</summary>
        string KindZh(ForgedRobot r) { return r.Weapon.Length > 0 ? r.Weapon : r.Kind == "robot-melee" ? T("melee", "近战") : T("ranged", "远程"); }

        /// <summary>一堆写成两行：第一行主武器（没强化的是兵种），第二行词条和肉鸽维度。</summary>
        string StackText(ForgedRobot r)
        {
            string head = (r.Usable ? "" : T("[repair] ", "〔要修〕")) + (r.Enhanced ? "★ " : "") + KindZh(r);
            if (!r.Enhanced) return head;
            string affix = r.Enhance.Replace("speed", T("spd", "速")).Replace("flight", T("air", "飞")).Replace("shield", T("shd", "盾")).Replace("regen", T("reg", "回")).Replace("+", " ");
            return head + "\n" + affix + " · " + T(Rog.Names[r.Rog], RogZh[r.Rog]);
        }

        /// <summary>造出来的是什么（认最大编号那台）。</summary>
        string WorksMade()
        {
            ForgedRobot last = null; foreach (var r in worksRobots) if (last == null || r.Id > last.Id) last = r;
            if (last == null || last.Id <= worksNewest) return "";
            worksNewest = last.Id;
            return T("made a ", "造出了一台 ") + KindZh(last) + T(" robot: it is in the robot warehouse", " 机器人，放进机器人仓库了");
        }

        void RobotWorksPanel(float w, float h)
        {
            var box = new Rect(w * 0.5f - 300f, 70f, 600f, Mathf.Min(h - 120f, 520f));
            Panel(box);
            GUILayout.BeginArea(new Rect(box.x + 16f, box.y + 12f, box.width - 32f, box.height - 24f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(worksView == 0 ? T("ROBOT WORKS", "机器人制造中心") : T("ROBOT WAREHOUSE", "机器人仓库"), inkBig);
            if (GUILayout.Button(worksView == 0 ? T("robot warehouse (", "机器人仓库（") + worksRobots.Count + T(")", " 台）") : T("back to making", "回制造"), GUILayout.Width(190f), GUILayout.Height(32))) { worksView = 1 - worksView; worksPick = null; worksMsg = ""; }
            if (GUILayout.Button(T("close", "关上"), GUILayout.Width(80f), GUILayout.Height(32))) worksOpen = false;
            GUILayout.EndHorizontal();
            if (worksView == 0) WorksMakeView(); else WorksStoreView(box.width - 32f);
            if (worksMsg.Length > 0) GUILayout.Label(worksMsg, inkBold);
            GUILayout.EndArea();
        }

        /// <summary>制造：两个大按钮。造出来的拿哪种主武器是随机的（TPL-R104、R105）。</summary>
        void WorksMakeView()
        {
            GUILayout.Label(T("core ", "高级素材 ") + WorksHave(MatchRuleSet.MatCore) + T("    repair kits ", "    修理包 ") + worksKits, ink);
            GUILayout.Space(6);
            if (GUILayout.Button(T("MAKE A ROBOT (core x", "造一台机器人（高级素材 x") + RobotForge.MakeCore + T(") with a random main weapon", "）主武器随机"), GUILayout.Height(48)))
            {
                foreach (var r in worksRobots) if (r.Id > worksNewest) worksNewest = r.Id;
                WorksAsk("POST", "/robots/make", "", WorksMade);
            }
            GUILayout.Space(6);
            if (GUILayout.Button(T("BUY A REPAIR KIT (core x", "买一个修理包（高级素材 x") + RobotForge.KitCore + T(")", "）"), GUILayout.Height(48))) WorksAsk("POST", "/robots/kit", "", () => T("bought: put kits on robots when you load the pods before a PvP match", "买好了：PvP 开局前编组运兵舱时装到机器人身上"));
        }

        /// <summary>画一堆的格子（按钮）；返回这一下是不是点了它。</summary>
        bool StackTile(Rect r, RobotStack s, int count, bool picked)
        {
            var old = GUI.color; if (picked) GUI.color = new Color(1f, 0.9f, 0.5f);
            bool hit = GUI.Button(r, StackText(s.Sample));
            GUI.color = old;
            GUI.Label(new Rect(r.xMax - 40f, r.y + 2f, 38f, 20f), "x" + count, inkBold);   // 数量写在右上角：右下角会压住第二行词条
            return hit;
        }

        /// <summary>机器人仓库：一堆一格。点一堆，下面出“拆一台”“修一台”。</summary>
        void WorksStoreView(float width)
        {
            if (worksStacks.Count == 0) { GUILayout.Label(T("empty: make robots at the works", "空的：到制造那一页造"), ink); return; }
            const float tw = 136f, th = 64f; int perRow = Mathf.Max(1, (int)(width / (tw + 6f)));
            var area = GUILayoutUtility.GetRect(width, ((worksStacks.Count + perRow - 1) / perRow) * (th + 6f));
            for (int i = 0; i < worksStacks.Count; i++)
            {
                var s = worksStacks[i];
                if (StackTile(new Rect(area.x + (i % perRow) * (tw + 6f), area.y + (i / perRow) * (th + 6f), tw, th), s, s.Ids.Count, worksPick == s.Key)) worksPick = worksPick == s.Key ? null : s.Key;
            }
            var pick = worksStacks.Find(x => x.Key == worksPick);
            // 强化用哪种首领部位材料（TPL-R91）：点一堆没强化的，再点“强化一台”——主武器不变，词条和肉鸽维度随机，不能重来
            GUILayout.Label(T("enhance with (chief part, 1 each):", "强化用的首领部位材料（一次 1 份）："), ink);
            GUILayout.BeginHorizontal();
            for (int m = MatchRuleSet.MatCrest; m <= MatchRuleSet.MatTail; m++)
                if (GUILayout.Toggle(worksPart == m, ShortMaterial(m) + " " + WorksHave(m), GUI.skin.button, GUILayout.Height(28))) worksPart = m;
            GUILayout.EndHorizontal();
            if (pick == null) { GUILayout.Label(T("tap a stack: enhance, dismantle or repair one of it", "点一堆：强化一台、拆一台、修一台"), ink); return; }
            var one = pick.Sample; long last = pick.Ids[pick.Ids.Count - 1];
            bool back = one.Enhanced && RobotForge.IsPartMaterial(one.Part);
            GUILayout.BeginHorizontal();
            if (!one.Enhanced && one.Usable && GUILayout.Button(T("ENHANCE ONE (random, cannot be redone)", "强化一台（随机，不能重来）"), GUILayout.Height(40)))
                WorksAsk("POST", "/robots/enhance", "&id=" + last + "&material=" + MaterialNames[worksPart], () => { var r = worksRobots.Find(x => x.Id == last); return r == null ? "" : T("enhanced: ", "强化出了：") + StackText(r).Replace("\n", "  "); });
            // 拆解只退强化用的那份部位材料（TPL-R102）；同一堆里各台用的材料可能不同，退的是拆掉那台用的
            if (GUILayout.Button(T("DISMANTLE ONE", "拆一台") + (back ? T(" (back: 1 part material)", "（退 1 份部位材料）") : T(" (nothing back)", "（什么都不退）")), GUILayout.Height(40)))
                WorksAsk("POST", "/robots/dismantle", "&id=" + last, () => T("dismantled one", "拆掉了一台"));
            if (!one.Usable && GUILayout.Button(T("REPAIR ONE (hide x", "修一台（普通素材 x") + RobotForge.RepairCommon + T(")", "）"), GUILayout.Height(40)))
                WorksAsk("POST", "/robots/repair", "&id=" + last, () => T("repaired one", "修好了一台"));
            GUILayout.EndHorizontal();
        }

        // ---- 对局里：原地修理中、决战里当掩体的机器人（Pve.Roster.cs）。服务器只发一条 RobotRepair 事件，这里记下它修到什么时候 ----
        readonly Dictionary<int, float> repairUntil = new Dictionary<int, float>();

        void RobotRepairSeen(int robot, bool mine)
        {
            repairUntil[robot] = Time.realtimeSinceStartup + RobotForge.ReviveSec;
            Feed(mine ? T("one of your robots used its repair kit: it is cover for 10 s, then back at full shield", "我方一台机器人用掉了修理包：原地当 10 秒掩体，然后满血")
                      : T("an enemy robot used its repair kit: it cannot be hurt for 10 s, then it is back at full shield", "对方一台机器人用掉了修理包：10 秒里打不动，然后满血"));
        }

        /// <summary>一种主武器在机器人身上画成什么样（占位：一个方块的位置、大小、颜色）。加一种武器就在表里加一行。</summary>
        struct WeaponProp { public Vector3 Offset, Size; public Color Color; }
        static readonly Dictionary<string, WeaponProp> weaponProps = new Dictionary<string, WeaponProp>
        {
            { "rifle",   new WeaponProp { Offset = new Vector3(0.65f, 0.95f, 0f),    Size = new Vector3(0.9f, 0.12f, 0.12f),  Color = new Color(0.16f, 0.17f, 0.2f) } },    // 步枪：朝前一根深色细管
            { "laser",   new WeaponProp { Offset = new Vector3(0.8f, 0.95f, 0f),     Size = new Vector3(1.3f, 0.1f, 0.1f),    Color = new Color(0.25f, 0.9f, 1f) } },       // 激光：更长的青色细管
            { "grenade", new WeaponProp { Offset = new Vector3(0.45f, 1.1f, 0f),     Size = new Vector3(0.55f, 0.3f, 0.3f),   Color = new Color(0.45f, 0.55f, 0.2f) } },    // 榴弹：又短又粗的橄榄色炮筒
            { "sword",   new WeaponProp { Offset = new Vector3(0.55f, 0.9f, 0.5f),   Size = new Vector3(1.2f, 0.08f, 0.22f),  Color = new Color(0.88f, 0.9f, 0.95f) } },    // 剑：身侧朝前的一片银色
            { "hammer",  new WeaponProp { Offset = new Vector3(0.4f, 1.55f, 0.45f),  Size = new Vector3(0.5f, 0.42f, 0.65f),  Color = new Color(0.85f, 0.5f, 0.2f) } },     // 锤：举在肩上的一块橙色锤头
        };

        /// <summary>机器人手里的主武器（单位名是“身板+武器”，RobotForge.UnitFor）：按表画一件道具。别的机器人（PvE 的爪、弹）不画。</summary>
        void DrawRobotWeapon(int unit, float facing, Vector3 at)
        {
            string name = core.Rules.Units[unit].Name; int plus = name.IndexOf('+');
            WeaponProp prop;
            if (plus >= 0 && weaponProps.TryGetValue(name.Substring(plus + 1), out prop)) view.DrawProp(at, facing, prop.Offset, prop.Size, prop.Color);
        }

        /// <summary>
        /// 修理中、当掩体的机器人的标记。修理中：脚下一大圈黄色、头上转着的维修加号（和建筑在修时是同一个标志），10 秒；
        /// 决战里还站着的机器人都是打不坏的掩体（GDD-06-R011）：脚下一圈灰色。占位画法。
        /// </summary>
        void DrawRobotCover(int id, Vector3 at)
        {
            if (!ZonePvpMatch) return;
            float until;
            bool fixing = repairUntil.TryGetValue(id, out until) && until > Time.realtimeSinceStartup;
            if (fixing) { view.DrawMarker(at, new Color(1f, 0.85f, 0.2f), 2.6f); view.DrawRepairSign(at + Vector3.up * 2.6f); }
            else if (pvpShowdownAt >= 0f) view.DrawMarker(at, new Color(0.6f, 0.6f, 0.65f), 1.8f);
        }
    }
}
