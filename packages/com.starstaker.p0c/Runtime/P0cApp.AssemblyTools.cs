// 拼装台上拼建筑多出来的几样（STN-R126 第 3 步）：看机关动起来、看浮空组升起来、定浮空高度（升高、降低）、给一栋挂内部关卡和选闯入方式、给家具绑外观。
// 都在零件库上面一排按钮里，用得上才出现（屏幕上有按钮、不靠快捷键）；关卡和外观的列表用“打开存过的”那一块（P0cApp.AssemblyGui.cs）。算法全在 VehicleEditor、FortSpec。
using System;
using System.Collections.Generic;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        const int AsmShowParts = 0, AsmShowMech = 1, AsmShowLift = 2;
        int asmShow; float asmLiftF;                       // 看的是哪个样子；浮空组升到了几成
        int asmMechSeq = -1; float asmMechSec = -1f;       // 有没有机关（没有是 -1）、走一趟几秒；收到新的一份才重算
        int asmUnitSeq = -1; int[] asmUnitOf; BuildingUnit[] asmUnits;   // 每件零件属于哪一栋（挂关卡用）；同上
        const int AsmListNone = 0, AsmListSaved = 1, AsmListLevels = 2, AsmListLooks = 3;
        int asmListOf, asmListPage;                        // 开着的是哪一张列表、第几页
        bool asmOpenList { get { return asmListOf != AsmListNone; } }

        bool AsmCanLift { get { return asmFort != null && asmFort.LiftGroup != null && asmFort.FloatGroups > 0; } }
        float AsmMechSec
        {
            get
            {
                if (asmMechSeq == asmSeqSeen) return asmMechSec;
                asmMechSeq = asmSeqSeen; asmMechSec = -1f;
                if (!AsmFortress || asmEd.Parts.Count == 0) return asmMechSec;
                var rig = new VehicleRig(new Blueprint { Name = "f", Version = 1, Parts = asmEd.Parts.ToArray() }, true);
                if (rig.HasJoints) asmMechSec = Mathf.Max(0.001f, rig.TransformSec(FortRules.Vehicles));
                return asmMechSec;
            }
        }

        /// <summary>每帧：台上画成哪个样子。举着东西、摆家具、没有机关或浮空组了就回到平常的样子。</summary>
        List<BlueprintPart> AsmShownParts()
        {
            if (AsmHolding || AsmFurnishing || (asmShow == AsmShowMech && AsmMechSec < 0f) || (asmShow == AsmShowLift && !AsmCanLift)) asmShow = AsmShowParts;
            // 按对局里升回去的速度升（ARC-R436、R403）
            asmLiftF = asmShow == AsmShowLift ? Mathf.MoveTowards(asmLiftF, 1f, Time.unscaledDeltaTime * FortRules.Pve.Fort.FloatRiseSpeed / FortRules.Pve.Fort.FloatHeight) : 0f;
            if (asmShow == AsmShowLift) return asmEd.Lifted(asmFort.LiftGroup, asmFort.LiftHeight, asmLiftF);
            if (asmShow != AsmShowMech) return asmEd.Parts;
            // 照闲逛时那样自己来回动（ARC-R389；与 FortMechanisms.Pose 同一个节拍）
            var fr = FortRules;
            float f = FortMechanisms.Phase(Time.unscaledTimeAsDouble, AsmMechSec, fr.Pve.Fort.MechHoldSec), swing = VehicleRig.SwingAt(Time.unscaledTimeAsDouble * fr.TickHz, fr.TickHz, fr.Vehicles.SwingPeriodSec);
            return new List<BlueprintPart>(asmEd.Preview(f, swing).Parts);
        }

        /// <summary>按哪些零件定缩放：看升起来的样子时按升到头的（升的过程里不忽大忽小），别的时候按拼着的。</summary>
        List<BlueprintPart> AsmFitParts() { return asmShow == AsmShowLift && AsmCanLift ? asmEd.Lifted(asmFort.LiftGroup, asmFort.LiftHeight, 1f) : asmEd.Parts; }

        /// <summary>选中的那一件在哪个浮空组里（-1 不在）。</summary>
        int AsmFloatGroup { get { return AsmCanLift && asmPiece < 0 && asmLift >= 0 && asmLift < asmFort.LiftGroup.Length ? asmFort.LiftGroup[asmLift] : -1; } }

        /// <summary>“升高”“降低”：选中的那一件所在的浮空组整组改一档（ARC-R436、R438），顺便看着它升起来的样子。改的是浮空组件自己，整份发。</summary>
        void AsmFloatStep(int dir)
        {
            int g = AsmFloatGroup; if (g < 0) return;
            string was = AssemblyDraft.ToText(asmEd); float now = asmFort.LiftHeight[g];
            asmShow = AsmShowLift;
            if (asmEd.SetFloatHeight(asmFort.LiftGroup, asmLift, now + dir * FortRules.Pve.Fort.FloatHeightStep, FortRules.Pve.Fort) == now)
            {
                asmMsg = T("floats from " + FortRules.Pve.Fort.FloatHeightMin + " to " + FortRules.Pve.Fort.FloatHeight + " m", "只能浮 " + FortRules.Pve.Fort.FloatHeightMin.ToString("0") + " 到 " + FortRules.Pve.Fort.FloatHeight.ToString("0") + " 米"); return;
            }
            asmUndo.Add(new AsmStep { Kind = AsmReplaced, Text = was }); asmMsg = "";
            NetSend(asmBuf, core.WriteAsmSet(asmBuf, AssemblyDraft.ToText(asmEd)));
        }

        /// <summary>选中的那一件属于哪一栋；不能挂关卡的（没选中、指挥室 ARC-R354、还定型不了）返回 null。</summary>
        BuildingUnit AsmUnit()
        {
            if (!AsmFortress || AsmFurnishing || asmPiece >= 0 || asmLift < 0) return null;
            if (asmUnitSeq != asmSeqSeen)
            {
                asmUnitSeq = asmSeqSeen; asmUnitOf = null; asmUnits = null;
                try { var baked = Bake.Run(asmEd.ToBlueprint(), new Vec3(0f, 0f, 0f)); asmUnitOf = baked.UnitOfSolid; asmUnits = baked.Units; }
                catch (ArgumentException) { }
            }
            if (asmUnitOf == null || asmLift >= asmUnitOf.Length) return null;
            var u = asmUnits[asmUnitOf[asmLift]];
            return u.Kind == FacilityKind.Command && u.Class == PartClass.Facility ? null : u;
        }

        static readonly string[] AsmEntryZh = { "暗门", "墙上面板", "炸开" }, AsmEntryEn = { "hidden door", "wall panel", "blast" };

        float asmToolsTop;   // 那一排画到多高（上一次画的）：没有按钮时就是页签的上沿，空着的地方点得到台面
        /// <summary>零件库页签上面那一排：用得上的才出现，从左往右排在正中。</summary>
        void AsmTools(float left, float room, float y)
        {
            asmToolsTop = y + 28f;
            if (asmOpenList) return;
            var items = new List<AsmTool>();
            Action<string, bool, Action> add = (label, lit, act) => items.Add(new AsmTool(label, lit ? ClayAmber : Color.white, act));
            if (AsmLevel) LevelTools(items);   // 横版关卡：选中的机关（P0cApp.LevelLinks.cs）
            else if (AsmFurnishing)
            {
                bool one = asmFurnKind >= 0 || (asmFurnSel >= 0 && asmFurnSel < asmEd.Furniture.Count);
                string look = asmFurnKind >= 0 ? asmFurnLook : one ? asmEd.Furniture[asmFurnSel].Look : null;
                if (one) add(T("look: ", "外观：") + (look == null ? T("plain", "占位") : LookName(look)), look != null, AsmOpenLooks);
            }
            else if (asmPiece < 0)
            {
                if (AsmMechSec >= 0f) add(T("mechanisms", "看机关动"), asmShow == AsmShowMech, () => asmShow = asmShow == AsmShowMech ? AsmShowParts : AsmShowMech);
                if (AsmCanLift) add(T("lifted", "看升起来"), asmShow == AsmShowLift, () => asmShow = asmShow == AsmShowLift ? AsmShowParts : AsmShowLift);
                int g = AsmFloatGroup;
                if (g >= 0) { add(T("lower", "浮低"), false, () => AsmFloatStep(-1)); add(T("higher ", "浮高 ") + asmFort.LiftHeight[g].ToString("0") + T(" m", " 米"), false, () => AsmFloatStep(1)); }
                var unit = AsmUnit();
                if (unit != null)
                {
                    int k = asmEd.InnerOf(asmLift, asmUnitOf);
                    add(T("inner: ", "关卡：") + (k < 0 ? T("none", "没有") : AsmLevelName(asmEd.Inner[k].Level)), k >= 0, AsmOpenLevels);
                    if (k >= 0) { var b = asmEd.Inner[k]; add(T("way in: ", "闯入：") + T(AsmEntryEn[(int)b.Entry], AsmEntryZh[(int)b.Entry]), false, () => AsmHang(b.Level, (InnerEntry)(((int)b.Entry + 1) % AsmEntryZh.Length))); }
                }
            }
            if (items.Count == 0) return;
            // 画面窄、一排放不下时多分几排（往上加）：字不冒出按钮
            float least = AsmLevel ? 136f : 118f;   // 关卡的有的带“－”“＋”，字也长一些
            int rows = Mathf.CeilToInt(items.Count / Mathf.Max(1f, Mathf.Floor(room / least))), per = (items.Count + rows - 1) / rows;
            asmToolsTop = y - (rows - 1) * 32f - 4f;
            float bw = Mathf.Min(150f, room / (AsmLevel ? Mathf.Max(1f, Mathf.Floor(room / least)) : per));
            for (int i = 0; i < items.Count; i++)
            {
                int row = i / per, n = Mathf.Min(per, items.Count - row * per);
                var r = new Rect(left + (AsmLevel ? 0f : (room - bw * n) * 0.5f) /* 关卡的靠左排：按钮多了少了，“连线”不挪地方（Unity 第三十二次查看） */ + (i - row * per) * bw, y - row * 32f, bw - 4f, 28f);
                if (AsmToolButton(r, items[i])) return;   // 点了一个：这一排可能变了，下一遍再画
            }
        }

        /// <summary>那一排里的一格：一个按钮（Act），中间写着现在多少、两边“－”“＋”（By，按住越来越快），或者一条滑条（Slide：-180 到 180 度）。</summary>
        struct AsmTool
        {
            public readonly string Label; public readonly Color Tint; public readonly Action Act; public readonly Action<int> By; public readonly Action<float> Slide; public readonly float At;
            public AsmTool(string label, Color tint, Action act) { Label = label; Tint = tint; Act = act; By = null; Slide = null; At = 0f; }
            public AsmTool(string label, Action<int> by) { Label = label; Tint = Color.white; Act = null; By = by; Slide = null; At = 0f; }
            public AsmTool(string label, float at, Action<float> slide) { Label = label; Tint = Color.white; Act = null; By = null; Slide = slide; At = at; }
        }

        bool AsmToolButton(Rect r, AsmTool t)
        {
            if (t.Slide != null)
            {
                Panel(r); float to = GUI.HorizontalSlider(new Rect(r.x + 8f, r.y + r.height * 0.5f - 6f, r.width - 16f, 14f), t.At, -180f, 180f);
                if (Mathf.Abs(to - t.At) > 0.01f) t.Slide(to);
                return false;   // 正拖着：这一排接着画，不然滑条会断
            }
            if (t.By == null) { if (!ClayFit(r, t.Label, t.Tint)) return false; t.Act(); return true; }
            const float s = 30f;
            Panel(r); InkFit(new Rect(r.x + s, r.y, r.width - s * 2f, r.height), t.Label);
            string key = r.x.ToString("0") + "," + r.y.ToString("0");   // 按住的时候字会变（数在变），按位置认
            int n = HoldButton(new Rect(r.xMax - s, r.y, s, r.height), "+", key + "+") - HoldButton(new Rect(r.x, r.y, s, r.height), "-", key + "-");
            if (n != 0) t.By(n);
            return false;
        }

        // ---- 内部关卡 ----

        static readonly string[] AsmLevelZh = { "横版测试", "升降测试", "解谜测试", "展示关", "箱庭测试", "多房间测试" };   // 和 SolidLevels.BuiltInLevels 一一对应
        string AsmLevelName(string level)
        {
            int built = Array.IndexOf(SolidLevels.BuiltInLevels, level);
            if (built >= 0 && built < AsmLevelZh.Length) return T(level, AsmLevelZh[built]);
            foreach (var row in asmLevelNames) if (row.Key == level) return row.Value;
            return level.Length > 12 ? level.Substring(0, 6) : level;
        }
        readonly Dictionary<string, string> asmLevelNames = new Dictionary<string, string>();   // 列过的玩家关卡叫什么

        /// <summary>列出能挂在选中那一栋上的关卡：外墙配横版、设施配箱庭（ARC-R14）；第一行是取下，再是自己传的、内置的、别人传的（SolidLevels.Hangable）。</summary>
        void AsmOpenLevels()
        {
            var unit = AsmUnit(); if (unit == null) return;
            bool side = unit.Class == PartClass.Wall;
            asmListOf = AsmListLevels; asmListPage = 0; asmListMsg = T("loading...", "正在取……"); asmList.Clear();
            StartCoroutine(Http("GET", "/levels?", text => AsmLevelList(side, Rows(text, 4)), why => { asmMsg = why; AsmLevelList(side, null); }));   // 取不到：内置的照样能挂
        }

        void AsmLevelList(bool side, List<string[]> served)
        {
            var mine = new HashSet<string>();
            if (served != null) foreach (var row in served) { asmLevelNames[row[0]] = row[3]; if (row[2] == "mine") mine.Add(row[0]); }
            if (asmListOf != AsmListLevels) return;   // 列表关了、换了一张
            asmList.Clear(); asmListMsg = ""; asmList.Add(new[] { "", T("no inner level", "不挂关卡") });
            foreach (string id in SolidLevels.Hangable(side, served)) asmList.Add(new[] { id, AsmLevelName(id) + (mine.Contains(id) ? T("  (yours)", "（自己的）") : "") });
        }

        void AsmHang(string level, InnerEntry entry)
        {
            if (AsmUnit() == null) return;
            int part = asmLift; AsmExtras(e => e.SetInner(part, entry, level));
        }

        // ---- 外观 ----

        const string AsmTestLooks = "test";
        /// <summary>列出自己的 AI 识别的物体（STN-R128）；第一行是换回占位的样子。一个都没有时最后一行是测试数据（上传、识别还没做）。</summary>
        void AsmOpenLooks()
        {
            asmListOf = AsmListLooks; asmListPage = 0; asmList.Clear(); asmListMsg = T("loading...", "正在取……");
            StartCoroutine(Http("GET", "/looks?", AsmLookList, why => asmListMsg = why));
        }

        void AsmLookList(string text)
        {
            if (asmListOf != AsmListLooks) return;
            asmList.Clear(); asmListMsg = ""; asmList.Add(new[] { "", T("plain (placeholder)", "占位的样子") });
            var mine = KeepLooks(text);
            foreach (var l in mine) asmList.Add(new[] { l.Id, l.Name });
            if (mine.Count == 0) asmList.Add(new[] { AsmTestLooks, T("no recognised objects yet: give me 3 test ones", "还没有 AI 识别的物体（上传还没做）：先给三个测试的") });
        }

        /// <summary>列表里点了一行。</summary>
        void AsmListPick(string[] row)
        {
            int of = asmListOf;
            if (of == AsmListLooks && row[0] == AsmTestLooks) { StartCoroutine(Http("POST", "/looks/test-data?", AsmLookList, why => asmListMsg = why)); return; }
            asmListOf = AsmListNone; string id = row[0].Length > 0 ? row[0] : null;
            if (of == AsmListSaved) AsmOpen(row[0], row[1]);
            else if (of == AsmListLooks) AsmBindLook(id);
            else { int k = asmLift >= 0 ? asmEd.InnerOf(asmLift) : -1; if (id != null || k >= 0) AsmHang(id, k >= 0 ? asmEd.Inner[k].Entry : InnerEntry.HiddenDoor); }
        }
    }
}
