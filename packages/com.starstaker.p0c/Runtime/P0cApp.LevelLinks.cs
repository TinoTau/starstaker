// 拼装台上横版关卡的机关（第 3 步，STN-R85.1、R135）：连线（先点“连线”再点另一件，或者按住一件拖过去，ARC-R80）、剪线、两头的东西单独挪一头、改设置；颜色和数字的标签（ARC-R130），旁观的人也看得到。
// 规矩全在 LevelEditor.Settings.cs、LevelEditor.Wires.cs（有测试）；按钮排在零件库上面那一排（AsmToolRows）。标签和旧编辑器是同一段（LinkLabels）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        int lvWire;                                            // 点了“连线”、等着点另一头的那一件（0 没有）
        int lvDrag; bool lvDragOn; Vector2 lvDragFrom; Vec3 lvDragHand; float lvDragRest; Vector3 lvWireTo;   // 按住的那一件、拖开了没有、从屏幕哪里按下的、没拖就松手时手去哪、线此刻拖到关卡里哪一点
        int lvEnd;                                             // 正在单独挪一头：0 不是、LevelFar 另一头、LevelNear 它自己这一头（挪的是 lvTaken）
        const int LevelFar = 1, LevelNear = 2;
        const float LevelDragPixels = 12f;                     // 按住以后挪开多少像素才算在拖线（占位）
        LevelEditor lvTagsOf; int lvTagsSel; Matrix4x4 lvTagsAt;   // 台子上此刻画着的那一份、选中的那一件、怎么换到画面里（标签用；没画是 null）

        // ---- 连线 ----

        /// <summary>“连线”：选中的那一件等着连，接着点另一件；再按一下不连了。</summary>
        void LevelWire() { lvWire = lvWire != 0 ? 0 : lvSel; asmMsg = ""; }

        void LevelLink(int one, int other)
        {
            string before = lvText, why = lv.Link(one, other);
            if (why != null) { asmMsg = LevelWireWhy(why, lv.Find(other)); return; }   // 没连上：还等着，接着点别的
            lvWire = 0; lvSel = one; LevelSend(before);
            if (lvText != before) asmMsg = T("linked: the wire shows while either end is picked", "连上了：选中它们的任何一头就画出线");
        }

        void LevelCut(int from, int to) { string before = lvText; lv.Disconnect(from, to); LevelSend(before); }

        /// <summary>连不上的原因（LevelEditor.Link、Connect 的英文）翻成中文；other 是后点的那一件。</summary>
        string LevelWireWhy(string why, EditItem other)
        {
            string name = other != null ? LevelPieceName(LevelEditor.PieceOf(other)) : "?", zh = ZhOf(levelWireZh, why);
            if (zh == null) zh = why.Contains("gives no on/off") ? "这两件都不是开关一类的：要有一头是压力板、开关、感应器这些" : why.Contains("not controlled") ? name + "不受开关控制，连不上" : null;
            return zh != null ? T(why, zh) : why;
        }
        static readonly string[][] levelWireZh =
        {
            new[] { LevelEditor.AlreadyLinked, "这两件已经连着了" }, new[] { "a part cannot read itself", "不能自己连自己：点另一件" }, new[] { "a key only opens doors", "钥匙卡只能开门" },
            new[] { "that would make a loop", "连上就绕成一圈了，不行" }, new[] { "a wall that blasts break", "可破坏的墙是炸开的，不接开关" }, new[] { "nothing there", "那里没有东西" },
        };

        /// <summary>按住一件能连线的拖到另一件上（ARC-R80“拖一条线”）：拖的时候镜头不动，松手连上；没拖开就松手和点一下一样。</summary>
        void LevelDragWire(Vector3 origin)
        {
            if (lvDrag == 0) return;
            var p = Pointer.current;
            if (p == null || LevelHolding || lv.Find(lvDrag) == null) { lvDrag = 0; return; }
            Vector2 at = p.position.ReadValue(); EditItem it; Vec3 on; float rest = float.NaN;
            if (!lvDragOn && (at - lvDragFrom).magnitude > LevelDragPixels * GuiScale) { lvDragOn = true; lvWire = 0; }
            bool hit = LevelAtScreen(at, origin, null, out it, out on, ref rest);
            if (hit) lvWireTo = new Vector3(on.X, on.Y, lv.Side ? lv.PlaneZ : on.Z);
            if (p.press.isPressed) return;
            int from = lvDrag; lvDrag = 0;
            if (!lvDragOn) { LevelHandTo(lvDragHand); lvRest = lvDragRest; return; }
            lvDragOn = false;
            if (hit && it != null && it.Id != from) LevelLink(from, it.Id);
        }

        // ---- 单独挪一头 ----

        /// <summary>只挪第 id 件的一头：手跳到那一头，“摆上”才算；“放下”就留在原处。</summary>
        void LevelTakeEnd(int id, int end)
        {
            var it = lv.Find(id); if (it == null) return;
            LevelDrop(); lvTaken = id; lvEnd = end; lvWire = 0;
            LevelHandTo(lv.Middle(it, end == LevelFar)); lvRest = float.NaN; asmMsg = "";
        }

        // ---- 零件库上面那一排 ----

        /// <summary>选中的那一件用得上的：连线、单独挪一头、设置、剪断它的每一根线。没选中东西时是场地多大；举着东西时没有。</summary>
        void LevelTools(List<AsmTool> items)
        {
            if (LevelHolding) return;
            var it = lv.Find(lvSel);
            if (it == null) { items.Add(new AsmTool(T("ground ", "场地 ") + lv.Size.ToString("0") + T(" m", " 米"), n => LevelLive(() => lv.Grow(n)))); return; }   // 没选中东西：场地多大
            int id = it.Id;
            if (LevelEditor.Links(it)) items.Add(new AsmTool(lvWire != 0 ? T("tap the other part", "点另一件……") : T("LINK", "连线"), lvWire != 0 ? ClayAmber : ClayCool, LevelWire));
            if (LevelEditor.TwoEnded(it.Kind))
            {
                items.Add(new AsmTool(T("move bright end", "只挪亮的那头"), Color.white, () => LevelTakeEnd(id, LevelNear)));
                items.Add(new AsmTool(T("move dim end", "只挪暗的那头"), Color.white, () => LevelTakeEnd(id, LevelFar)));
            }
            foreach (var set in LevelEditor.SettingsOf(it, lv.Side))
            {
                var s = set; bool on; string label = LevelSettingName(it, s, out on);
                if (label == null) continue;
                Action<int> by = n => LevelLive(() => lv.Adjust(id, s, n));
                if (s == LevelSetting.Latch || s == LevelSetting.Return || s == LevelSetting.All || s == LevelSetting.Invert || s == LevelSetting.Who) items.Add(new AsmTool(label, on ? ClayAmber : Color.white, () => by(1)));
                else items.Add(new AsmTool(label, by));
                if (s == LevelSetting.RollOn) items.Add(new AsmTool(lv.Side ? T("when on: turn 45°", "通了再转 45°") : T("when on: tilt 45°", "通了再歪 45°"), Color.white, () => by(9)));
                if (s == LevelSetting.Yaw) items.Add(new AsmTool("", it.Yaw, v => LevelLive(() => lv.SetYaw(id, Mathf.Round(v)))));                // 拖到哪就是哪（ARC-R138“不限角度”）
                if (s == LevelSetting.YawOn) items.Add(new AsmTool("", it.YawOn, v => LevelLive(() => lv.SetYaw(id, Mathf.Round(v), true))));
            }
            var no = lv.LinkNumbers();
            foreach (int src in it.Inputs) { int from = src; items.Add(new AsmTool(T("cut ", "剪断 ") + no[from] + " " + LevelNameOf(from), ArenaView.LinkColor(no[from]), () => LevelCut(from, id))); }
            foreach (var o in lv.Items) if (o.Inputs.Contains(id)) { int to = o.Id; items.Add(new AsmTool(T("cut to ", "剪断 到") + LevelNameOf(to), ArenaView.LinkColor(no[id]), () => LevelCut(id, to))); }
        }
        string LevelNameOf(int id) { var it = lv.Find(id); return it != null ? LevelPieceName(LevelEditor.PieceOf(it)) : "?"; }

        /// <summary>一个设置此刻写成什么（按钮上的字）；on：开着的亮起来。</summary>
        string LevelSettingName(EditItem it, LevelSetting s, out bool on)
        {
            on = s == LevelSetting.Latch ? it.Latch : s == LevelSetting.Return ? it.Return : s == LevelSetting.All ? it.All : s == LevelSetting.Invert && it.Invert;
            switch (s)
            {
                case LevelSetting.Latch: return T("stays on", "踩过就一直通");
                case LevelSetting.Return: return it.Kind == EditKind.Teleporter ? T("both ways", "两头都能进") : T("comes back", "断了就回来");
                case LevelSetting.All: return T("needs all", "全部通才算");
                case LevelSetting.Invert: return T("inverted", "反过来");
                case LevelSetting.Who: return it.Who == SensorWho.Players ? T("senses players", "认玩家") : it.Who == SensorWho.Hostiles ? T("senses enemies", "认敌人") : T("senses anyone", "谁都认");
                case LevelSetting.People: return it.People == 0 ? T("anyone", "谁踩都行") : T(it.People + " people", "要 " + it.People + " 个人");
                case LevelSetting.Sec: return (it.Kind == EditKind.Platform ? T("trip ", "来回 ") : T("on ", "通 ")) + it.Sec.ToString("0.#") + T(" s", " 秒");
                case LevelSetting.OnSec: return T("on ", "通 ") + it.OnSec.ToString("0.#") + T(" s", " 秒");
                case LevelSetting.OffSec: return T("off ", "断 ") + it.OffSec.ToString("0.#") + T(" s", " 秒");
                case LevelSetting.Power:
                    string v = it.Power.ToString("0.#");
                    return it.Kind == EditKind.LowGravity ? T("gravity x", "重力 ×") + v : it.Kind == EditKind.Swing ? T("rope ", "绳长 ") + v + T(" m", " 米") : it.Kind == EditKind.Bounce ? T("bounce ", "弹高 ") + v + T(" m", " 米") : T("speed ", "每秒 ") + v + T(" m/s", " 米");
                case LevelSetting.RollOn: return (lv.Side ? T("on: ", "通了 ") : T("on, tilted ", "通了歪 ")) + Mathf.RoundToInt(it.RollOn) + "°";
                case LevelSetting.Wide: return T("wide ", "宽 ") + (it.HalfX * 2f).ToString("0.#") + T(" m", " 米");
                case LevelSetting.Tall: return T("tall ", "高 ") + (it.HalfY * 2f).ToString("0.#") + T(" m", " 米");
                case LevelSetting.Radius: return T("radius ", "半径 ") + Mathf.Min(it.HalfX, Mathf.Min(it.HalfY, it.HalfZ)).ToString("0.#") + T(" m", " 米");
                case LevelSetting.Deep: return T("deep ", "深 ") + (it.HalfZ * 2f).ToString("0.#") + T(" m", " 米");
                case LevelSetting.Yaw: return LevelOnSphere(it) ? T("turn", "水平转") : T("faces ", "水平 ") + Mathf.RoundToInt(it.Yaw) + "°";   // 球面上各处的 0 度不一样，写数字没有用
                case LevelSetting.YawOn: return LevelOnSphere(it) ? T("on: turn", "通了水平转") : T("on, faces ", "通了水平 ") + Mathf.RoundToInt(it.YawOn) + "°";
                default: return null;
            }
        }

        bool LevelOnSphere(EditItem it) { return lv.OnBall(it.Pos, false); }

        // ---- 颜色和数字的标签 ----

        /// <summary>台子上的关卡：标签写在画面上（拼的人、旁观的人都有，STN-R135；箱庭的旁观者只有颜色，STN-R142.5）。横版：人在板的背面时不写。</summary>
        void LevelTags(float w, float h)
        {
            if (lvTagsOf == null || cam == null || lvTagsOf.Side && lvTagsAt.inverse.MultiplyPoint3x4(cam.transform.position).z > lvTagsOf.PlaneZ) return;
            LinkLabels(lvTagsOf, lvTagsSel, lvTagsAt, w, h, lvTagsOf.ShowsNumbers(Assembling));
        }

        /// <summary>
        /// 联动的标签（ARC-R130）：触发器上一个带底色的编号；读它的每一件上是它读的那些编号（同样的颜色）。
        /// at：关卡坐标换到画面里（旧编辑器里就是原样，台子上的缩小模型是 ArenaView.LevelModelMatrix）；selected：选中的那一件；numbered：写不写编号（不写就只有颜色，名字里也没有“第几个”）。
        /// </summary>
        void LinkLabels(LevelEditor of, int selected, Matrix4x4 at, float w, float h, bool numbered)
        {
            var numbers = of.LinkNumbers(); var balls = of.CurvedTable();
            float scale = Screen.width / w; Vector3 eyeAt = at.inverse.MultiplyPoint3x4(cam.transform.position); var eye = new Vec3(eyeAt.x, eyeAt.y, eyeAt.z);
            var gone = of == lv ? lv.InTheWay(eye, lvHand.At, LevelRoomHeld) : null;
            // 房间的名字：按摆放的先后叫 room 1、room 2……写在它的一个上角
            int roomNo = 0;
            foreach (var it in of.Items)
            {
                if (it.Kind != EditKind.Room) continue;
                roomNo++;
                var corner = new Vec3(it.Pos.X - it.HalfX, it.CentreY + it.HalfY, it.Pos.Z); if (LevelEditor.Behind(corner, balls, eye, gone)) continue;   // 在别的星球后面：不写
                Vector3 rp = cam.WorldToScreenPoint(at.MultiplyPoint3x4(new Vector3(corner.X, corner.Y, corner.Z)));
                if (rp.z > 0f) GUI.Label(new Rect(rp.x / scale + 4f, h - rp.y / scale, 120f, 20f), LevelEditor.RoomName(roomNo - 1));
            }
            // 选中的那件连到别的房间的联动：写出对面在哪个房间（ARC-R130）
            var sel = of.Find(selected);
            if (sel != null)
            {
                int tra, trb;
                if (of.TeleportAcross(sel, out tra, out trb))
                {
                    // 两头在不同房间的传送装置（ARC-R185）：两头各写对面在哪个房间，与跨房间联动同一种写法
                    Vector3 pa = cam.WorldToScreenPoint(at.MultiplyPoint3x4(new Vector3(sel.Pos.X, sel.Pos.Y, sel.Pos.Z))), pb = cam.WorldToScreenPoint(at.MultiplyPoint3x4(new Vector3(sel.PosB.X, sel.PosB.Y, sel.PosB.Z)));
                    if (pa.z > 0f) GUI.Label(new Rect(pa.x / scale + 16f, h - pa.y / scale - 26f, 240f, 20f), "-> to " + LevelEditor.RoomName(trb) + (sel.Return ? T(" (both ways)", "（两头都能进）") : ""));
                    if (pb.z > 0f) GUI.Label(new Rect(pb.x / scale + 16f, h - pb.y / scale - 26f, 240f, 20f), (sel.Return ? "<-> " : "<- ") + "from " + LevelEditor.RoomName(tra));
                }
                var cross = of.CrossRoomLinks(sel.Id); var linkNames = of.LinkNames();
                var mid = of.Middle(sel); Vector3 cp = cam.WorldToScreenPoint(at.MultiplyPoint3x4(new Vector3(mid.X, mid.Y, mid.Z)));
                for (int k = 0; k < cross.Count && cp.z > 0f; k++)
                {
                    // 写在数字标签旁边：编号、方向、对面那一件的名字（ARC-R143、R147：room-房间_第几个连接件）
                    int no; string tag = numbered && numbers.TryGetValue(cross[k].From ? cross[k].Other : sel.Id, out no) ? no + ": " : "";
                    // 两头写的是同一个名字——那个开关的（ARC-R151）：开关这头 to，受控机关那头 from
                    string name; if (!linkNames.TryGetValue(cross[k].From ? cross[k].Other : sel.Id, out name)) name = "?";
                    if (!numbered) name = LevelEditor.RoomName(cross[k].From ? cross[k].Room : of.RoomOf(sel));
                    GUI.Label(new Rect(cp.x / scale + 16f, h - cp.y / scale - 44f - k * 18f, 240f, 20f), tag + (cross[k].From ? "from " : "to ") + name);
                }
            }
            if (numbers.Count == 0) return;
            var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            style.normal.textColor = Color.black;
            foreach (var it in of.Items)
            {
                if (of.Unseen(it, balls, eye, gone)) continue;   // 在星球背面、壳朝着镜头的那半边墙上：不写
                var m = of.Middle(it); Vector3 sp = cam.WorldToScreenPoint(at.MultiplyPoint3x4(new Vector3(m.X, m.Y, m.Z)));
                if (sp.z <= 0f) continue;
                float x = sp.x / scale, y = h - sp.y / scale, slot = 0f;
                int own;
                if (numbers.TryGetValue(it.Id, out own)) { EdLinkTag(x, y - 20f, own, true, style, numbered); slot = 1f; }
                for (int k = 0; k < it.Inputs.Count; k++)
                {
                    int n;
                    if (numbers.TryGetValue(it.Inputs[k], out n)) EdLinkTag(x + (k - (it.Inputs.Count - 1) * 0.5f) * 20f, y + (slot > 0f ? 2f : -20f), n, false, style, numbered);
                }
            }
        }

        /// <summary>一个标签：触发器自己的是大一点的实心方块，读它的那一头是小一点的、带一圈深色边。</summary>
        void EdLinkTag(float x, float y, int number, bool source, GUIStyle style, bool numbered)
        {
            float s = source ? 20f : 16f;
            var r = new Rect(x - s * 0.5f, y, s, s);
            var old = GUI.color;
            if (!source) { GUI.color = new Color(0.1f, 0.1f, 0.12f); GUI.DrawTexture(new Rect(r.x - 2f, r.y - 2f, s + 4f, s + 4f), Texture2D.whiteTexture); }
            GUI.color = ArenaView.LinkColor(number); GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
            if (numbered) GUI.Label(r, number.ToString(), style);
        }

    }
}
