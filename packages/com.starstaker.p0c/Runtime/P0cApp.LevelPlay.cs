// 拼装台的关卡（横版、箱庭同一段）：试玩、通关、上传（第 4 步，STN-R135；ARC-R72 自己通关一遍才能给别人用，ARC-R187 没通关只能存着）。
// 在操作台上挑中一关以后（P0cApp.LevelConsole.cs）：挑从起点还是从第几个检查点开始；从检查点开始的走到终点不算通关（STN-R136.1，LocalMatch.From）。
// 从起点走到终点：录像记进 Clears（按关卡内容认，改了一点就对不上；LevelClears 有测试），回拼装台“上传”就亮；录像也写在本机，关了游戏再开还算。
using System;
using System.IO;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // ---- 自己通关过的 ----

        LevelClears clears; const int ClearFiles = 50;   // 本机最多留几份通关录像（占位），多了删最旧的
        LevelClears Clears { get { return clears ?? (clears = new LevelClears(ClearLoad, ClearSave)); } }
        static string ClearDir { get { return Path.Combine(Application.persistentDataPath, "levels", "clears"); } }
        static string ClearLoad(string key)
        {
            try { string f = Path.Combine(ClearDir, key + ".proof.txt"); return File.Exists(f) ? File.ReadAllText(f) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }
        void ClearSave(string key, string proof)
        {
            try
            {
                Directory.CreateDirectory(ClearDir); File.WriteAllText(Path.Combine(ClearDir, key + ".proof.txt"), proof);
                var all = new DirectoryInfo(ClearDir).GetFiles("*.proof.txt"); Array.Sort(all, (a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                for (int k = ClearFiles; k < all.Length; k++) all[k].Delete();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Feed(T("the clear could not be written to this device: upload before you quit", "通关录像没能写到本机：退出游戏以前先上传")); }
        }

        string lvKeyOf; ulong lvKey;                 // 正在拼的这一份的指纹（文本变了才重算）
        const string UploadedKey = "level_uploaded"; string lvUploaded;   // 最后传上去的是哪一份（指纹和名字）；记在这台设备上
        void LevelUploaded(string which) { lvUploaded = which; PlayerPrefs.SetString(UploadedKey, which); PlayerPrefs.Save(); }
        bool LevelUploadedNow { get { if (lvUploaded == null) lvUploaded = PlayerPrefs.GetString(UploadedKey, ""); return LevelClearedNow && lvUploaded == LevelUploadName(); } }
        /// <summary>正在拼的这一份自己通关过。</summary>
        bool LevelClearedNow
        {
            get
            {
                if (lv == null) return false;
                if (lvKeyOf != lvText) { lvKeyOf = lvText; lvKey = LevelClears.KeyOf(LevelBlueprint.Parse(lvText)); }
                return Clears.Has(lvKey);
            }
        }

        // ---- 上传 ----

        void LevelUploadButton(Rect r)
        {
            bool cleared = LevelClearedNow, done = LevelUploadedNow;
            if (ClayFit(r, done ? T("UPLOADED", "上传过了") : cleared ? T("UPLOAD: others can play it", "上传，给别人玩") : T("UPLOAD (clear it yourself first)", "上传（先自己通关）"), cleared && !done && !asmBusy ? ClayGo : ClayOff) && !asmBusy) LevelUploadNow(cleared, done);
        }
        string LevelUploadName() { return lvKey + " " + asmNames[(int)AsmKind].Trim(); }

        void LevelUploadNow(bool cleared, bool done)
        {
            if (done) { asmMsg = T("this one is already uploaded", "这一份已经传上去了"); return; }
            if (!cleared) { asmMsg = T("clear it yourself first: play it from the start at the level console", "先自己通关：到操作台，从起点走到终点；改过以后要重新通关"); return; }
            string why, name = LevelUploadName(), body = Clears.Upload(LevelBlueprint.Parse(lvText).Named(asmNames[(int)AsmKind]), out why);
            if (body == null) { asmMsg = T("not uploaded: ", "没传上：") + (lvProblem != null ? LevelProblem(lvProblem) : T(why, "通关录像对不上，从起点再通关一遍")); return; }
            asmBusy = true; asmMsg = T("uploading...", "正在上传……");
            StartCoroutine(UploadLevel(body,
                _ => { asmBusy = false; LevelUploaded(name); asmMsg = T("uploaded: others can play it, and you can hang it on ", "传上去了：别人能玩了，也能挂到你建筑的") + LevelHangsOn; },
                no => { asmBusy = false; asmMsg = T("not uploaded: ", "没传上：") + no; }));
        }

        /// <summary>这一种关卡挂在哪（ARC-R14：外墙配横版、功能设施配箱庭）。</summary>
        string LevelHangsOn { get { return BoxBuilding ? T("a facility", "功能设施上") : T("a wall", "外墙上"); } }

        // ---- 试玩 ----

        bool lvTrySaved;   // 这一次试玩的是存过的那一份（不是台子上正在拼的）
        void LevelTryStart(LevelBlueprint bp, bool saved, int from)
        {
            CloseStationPanel(); LeaveStationQuietly(); lvTrySaved = saved;
            innerEntry = InnerEntry.HiddenDoor;   // 空间站里不选闯入方式，都是暗门（STN-R146.3）；对局里、游历里照那一栋挂的（EnterBuildingIfInside）
            StartLocal(bp, from); localToLab = true;
        }

        /// <summary>挑中的那一关还差什么；不差就挑从哪开始——起点，或者哪一个检查点。draft：台子上正在拼的那一份（拼的时候最后选中的检查点标出来）。</summary>
        void LevelTryBody(LevelBlueprint bp, bool draft)
        {
            if (!ReferenceEquals(lvTryOf, bp)) { lvTryOf = bp; var list = bp.Validate(); lvTryWhy = list.Count > 0 ? list[0] : null; }
            if (lvTryWhy != null) { GUILayout.Label(T("this level cannot be played yet: ", "这一关还不能试玩：") + LevelProblem(lvTryWhy), small); return; }
            if (GUILayout.Button(T("from the START (clear it this way, then you can upload)", "从起点开始（这样走到终点才算通关，才能上传）"), GUILayout.Height(40))) panelDo = () => LevelTryStart(bp, !draft, -1);
            if (bp.Checkpoints.Length == 0) return;
            GUILayout.Label(T("or practise from a checkpoint; reaching the goal then does not count as a clear:", "从检查点开始，先试手感；这样走到终点不算通关："), small);
            for (int k = 0; k < bp.Checkpoints.Length; k++)
            {
                var c = bp.Checkpoints[k]; int from = k; bool picked = draft && lvCheckpoint.X == c.X && lvCheckpoint.Y == c.Y && lvCheckpoint.Z == c.Z;
                int inRoom = LevelBlueprint.RoomAt(bp.Rooms, c); var floor = inRoom < 0 ? RoomFloor.Flat : bp.Rooms[inRoom].Floor;
                string at = c.X.ToString("0.##") + (bp.Side ? "" : T(", ", " 米，深 ") + c.Z.ToString("0.##")) + T(", ", " 米，高 ") + c.Y.ToString("0.##");
                if (GUILayout.Button((picked ? "> " : "") + T("checkpoint ", "第 ") + (k + 1) + (floor != RoomFloor.Flat ? T("  (on ", " 个检查点（在") + (floor == RoomFloor.Planet ? T("the planet ", "星球 ") : T("the shell ", "壳 ")) + LevelEditor.RoomName(inRoom) + T(")", " 上）") : T("  (" + at + " m)", " 个检查点（横 " + at + " 米）")) + (picked ? T("  - the one you picked", "——刚才选中的") : ""), GUILayout.Height(32))) panelDo = () => LevelTryStart(bp, !draft, from);
            }
        }
        LevelBlueprint lvTryOf; string lvTryWhy;   // 验证过的那一份、它还差什么（换了一份才重算）
        Vec3 lvCheckpoint = new Vec3(float.NaN, 0f, 0f);   // 拼的时候最后选中的那个检查点在哪（LevelFrame 记）

        /// <summary>试玩自己的关卡，走到终点以后写什么；不是在操作台试玩的是 null。</summary>
        string LevelTryGoal()
        {
            if (localMatch == null || !localToLab || playingLevel != null) return null;
            return localMatch.From >= 0 ? T("goal reached; from a checkpoint it is no clear", "到终点了。从检查点开始的，不算通关") : lvTrySaved ? T("you cleared it: OPEN it at the pad and you can UPLOAD", "你自己通关了：到拼装台打开这一份就能上传")
                : T("you cleared it: back at the pad you can UPLOAD", "你自己通关了：回拼装台就能上传");
        }
        /// <summary>顶上关卡名字后面写从哪开始的。</summary>
        string LevelTryFrom() { return localMatch != null && localMatch.From >= 0 ? T(" (from checkpoint " + (localMatch.From + 1) + ")", "（从第 " + (localMatch.From + 1) + " 个检查点开始）") : ""; }
    }
}
