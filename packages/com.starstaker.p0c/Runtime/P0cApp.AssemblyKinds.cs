// 拼装台上载具、建筑两种（STN-R85.1、R126）不一样的地方：零件库分几页、零件叫什么、还差什么、存在哪、试验台怎么试；换一种来拼。
// 一样的（举起、旋转、拼上、撤销、旁观）在 P0cApp.Assembly.cs；手和镜头在 P0cApp.AssemblyHand.cs；界面在 P0cApp.AssemblyGui.cs。
using StarStaker.Sim;
using StarStaker.Sim.Net;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        // 自己的草稿、名字：每种一份（最后一次收到的；走到试验台试、不拼了以后摆在台子上都用它）
        readonly AssemblyDraft[] asmMine = { new AssemblyDraft(AssemblyKind.Vehicle), new AssemblyDraft(AssemblyKind.Fort), new AssemblyDraft(AssemblyKind.Level), new AssemblyDraft(AssemblyKind.BoxLevel) };
        static readonly string[] AsmFirstNames = { "my-vehicle", "my-building", "my-level", "my-box-level" };   // 建筑不叫 my-fortress：同名保存会换掉旧编辑器存的那一份（ARC-R337）
        readonly string[] asmNames = (string[])AsmFirstNames.Clone();
        int asmPage;   // 建筑的零件库翻到第几页

        const string AsmKindKey = "assembly_kind", AsmLevelKindKey = "assembly_level_kind";
        /// <summary>人在拼关卡的那间房里（内部世界安保测试房间，STN-R145）。</summary>
        bool InLevelRoom { get { return InStation && core.Entity >= 0 && AssemblyPad.InLevelRoom(core.Predicted.Pos); } }
        /// <summary>这间房的台子上拼哪一种：默认是上次在这里拼的那一种（STN-R126.3 第 2 条），记在这台设备上。蓝图试验场是载具、建筑，安保测试房间是横版、箱庭关卡，各记各的。</summary>
        AssemblyKind AsmLabKind
        {
            get
            {
                if (InLevelRoom) return PlayerPrefs.GetInt(AsmLevelKindKey, 0) == (int)AssemblyKind.BoxLevel ? AssemblyKind.BoxLevel : AssemblyKind.Level;
                return PlayerPrefs.GetInt(AsmKindKey, 0) == (int)AssemblyKind.Fort ? AssemblyKind.Fort : AssemblyKind.Vehicle;
            }
            set { string key = AssemblyDraft.IsLevel(value) ? AsmLevelKindKey : AsmKindKey; if (PlayerPrefs.GetInt(key, 0) == (int)value) return; PlayerPrefs.SetInt(key, (int)value); PlayerPrefs.Save(); }
        }

        // 跟着 asmEd（收到新的一份时和手上的一起换），不直接看 core.AsmDraft：消息到了、这一帧还没处理的时候两边不会对不上
        bool AsmFortress { get { return asmEd != null && asmEd.Fortress; } }
        AssemblyKind AsmKind { get { return asmKindNow; } }
        /// <summary>正在拼的这一种的零件库。</summary>
        VehiclePiece[] AsmPieces { get { return AsmFortress ? VehicleEditor.FortCatalogue : VehicleEditor.Catalogue; } }
        /// <summary>手一下挪多远（拼的东西自己的米）：建筑 1 米（STN-R126.3 第 4 条）。</summary>
        float AsmStepSize { get { return AsmFortress ? 1f : 0.25f; } }
        string AsmPath { get { return AsmPathOf(AsmKind); } }
        static string AsmPathOf(AssemblyKind kind) { return AssemblyDraft.Paths[(int)kind]; }
        /// <summary>名字能写成什么样：关卡的可以有空格（STN-R135；两头的存的时候去掉），载具、建筑照旧。</summary>
        static string AsmNameOf(AssemblyKind kind, string name) { return AssemblyDraft.IsLevel(kind) ? name.Replace("\n", "").Replace("\r", "").Replace("\t", " ") : VehicleEditor.SafeName(name); }

        // 起的名字记在这台设备上（草稿里没有名字）：关了游戏再开，还是那个名字（Unity 第三十二次查看：变回 my-level，再传会多出一份）
        readonly bool[] asmNameRead = new bool[AssemblyDraft.Kinds]; const string AsmNameKey = "assembly_name_";
        void AsmNameLoad(int k) { if (asmNameRead[k]) return; asmNameRead[k] = true; asmNames[k] = PlayerPrefs.GetString(AsmNameKey + k, asmNames[k]); }
        void AsmRename(AssemblyKind kind, string name)
        {
            int k = (int)kind; name = AsmNameOf(kind, name); if (name == asmNames[k]) return;
            asmNames[k] = name; PlayerPrefs.SetString(AsmNameKey + k, name);
        }

        /// <summary>台子上方的“载具”“建筑”“横版关卡”“箱庭关卡”：换一种来拼（各有各的草稿，都存着）。</summary>
        void AsmSwitch(AssemblyKind kind)
        {
            if (kind == AsmKind) return;
            AsmDrop(); asmMsg = "";
            NetSend(asmBuf, core.WriteAsmOpen(asmBuf, kind));
        }

        /// <summary>收到台子上新的一份：重建编辑器、验证；是自己的就记下来。换了一种：手上的、能撤销的、再来一件的都不作数了。</summary>
        void AsmReceived()
        {
            var d = core.AsmDraft; int k = (int)d.Kind;
            if (core.AsmMode != Proto.AsmNone || !AsmLevel) asmKindNow = d.Kind;   // 不拼了、去试玩：服务器没有给哪一份（空的，写着载具），拼关卡的还记得是关卡，撤销不清（Unity 第四十二次查看）
            if (AsmLevel) LevelReceived(d); else { lv = null; lvPending = 0; }
            if (core.AsmMode == Proto.AsmOwn) AsmNameLoad(k);
            asmEd = d.Editor(asmNames[k]);
            asmSpec = AsmFortress || AsmLevel ? null : asmEd.Spec(new VehicleRules());
            asmFort = AsmFortress ? asmEd.FortSpec(FortRules) : null;   // 挂的关卡在不在只有服务器认得：存的时候查
            if (core.AsmMode != Proto.AsmOwn) { asmFurnKind = -1; asmListOf = AsmListNone; asmWasOwn = false; return; }
            bool onSite = AsmFortress && !core.AsmAt.Lab;
            if (!onSite) { asmMine[k] = d; asmGot[k] = true; }   // 现场拼的那一座不是自己存着的草稿：台子上摆的、试验台试的还是原来那份
            AsmFurnitureReceived();
            if (!core.AsmAt.Lab && LooseMayBuild) PlayerPrefs.SetInt(LooseKindKey, k);   // 产区里上次拼的是哪一种（P0cApp.Loose.cs）
            if (onSite && !asmWasOwn) AsmHandStart();   // 接着拼一座大的：手按离它正中多远伸，不是固定的脚前
            asmWasOwn = true;
            if (asmOwnKind == k) return;
            asmOwnKind = k; asmPiece = -1; asmUndo.Clear(); asmAgain = false; asmPage = 0; asmListOf = AsmListNone; asmShow = AsmShowParts; asmFurnKind = asmFurnSel = -1; asmFurnAgain = false; AsmHandStart();
            if (core.AsmAt.Lab) AsmLabKind = d.Kind;
        }
        // 自己上次拼的：走进那间房时先向服务器要一次（每种一次），不用先打开拼装台——原来没打开过时台子是空的，试验台说“还没有零件”（Unity 第四十三次查看）
        readonly bool[] asmGot = new bool[AssemblyDraft.Kinds]; readonly float[] asmGetAt = new float[AssemblyDraft.Kinds]; const float AsmGetAgainSec = 15f;
        void AsmFetchMine()
        {
            bool levels = InLevelRoom;
            for (int i = 0; i < AssemblyDraft.Kinds; i++)
            {
                int k = i; if (asmGot[k] || AssemblyDraft.IsLevel((AssemblyKind)k) != levels || Time.unscaledTime < asmGetAt[k]) continue;
                asmGetAt[k] = Time.unscaledTime + AsmGetAgainSec;   // 没取到的隔一会儿再要
                StartCoroutine(Http("GET", AsmPathOf((AssemblyKind)k) + "/draft", text =>
                {
                    if (asmGot[k]) return;   // 等的时候已经打开拼装台收到了
                    asmGot[k] = true; AsmNameLoad(k); var d = new AssemblyDraft((AssemblyKind)k);
                    if (text.Length > 0 && d.Set(text) == null) asmMine[k] = d;
                }, why => { }));
            }
        }
        int asmOwnKind; bool asmWasOwn;   // 上一次收到时是不是自己在拼
        /// <summary>要存、要试的是哪一份：正在拼的就是它（现场拼的也是），不然是自己上次拼的那一份。</summary>
        AssemblyDraft AsmDraftOf(AssemblyKind kind) { return Assembling && AsmKind == kind ? core.AsmDraft : asmMine[(int)kind]; }

        /// <summary>自己拼的那一份存成蓝图的样子（建筑挪到正中，VehicleEditor.Recentre）。</summary>
        Blueprint AsmBlueprint(AssemblyKind kind) { var e = AsmDraftOf(kind).Editor(asmNames[(int)kind]); e.Recentre(); return e.ToBlueprint(); }

        // ---- 零件库 ----

        /// <summary>建筑的零件库：外墙和门、设施、武器和机关，再加一页家具（AsmFurniturePage，不在零件目录里）。载具只有一页。</summary>
        static int AsmPageOf(VehiclePiece p) { return p.Class == PartClass.Facility ? 1 : p.Class == PartClass.Vehicle ? 2 : 0; }
        string AsmPageName(int page) { return page == 0 ? T("walls", "外墙") : page == 1 ? T("facilities", "设施") : page == 2 ? T("weapons, mechanisms", "武器和机关") : T("furniture", "家具"); }

        // 载具零件库里每一件的中文名（和 VehicleEditor.Catalogue 一一对应）
        static readonly string[] AsmPieceZh = { "方块", "平板", "长条", "驾驶座", "机器人核心", "轮子", "腿", "履带", "浮空器", "转动关节", "伸缩", "摆动", "火炮", "激光炮", "锯片", "铁笼", "火箭", "风扇" };
        static readonly string[] AsmPieceEn = { "block", "plate", "beam", "seat", "robot core", "wheel", "leg", "track", "hover", "hinge", "slider", "swing", "cannon", "laser", "saw", "cage", "rocket", "fan" };

        /// <summary>载具零件按种类叫什么（走法也用它）：按种类找零件库里的那一件，加了零件不用改下标。</summary>
        string AsmMoveName(VehicleKind k)
        {
            int i = System.Array.FindIndex(VehicleEditor.Catalogue, c => c.Kind == k);
            return i >= 0 && i < AsmPieceZh.Length ? T(AsmPieceEn[i], AsmPieceZh[i]) : k.ToString().ToLowerInvariant();
        }

        /// <summary>正在拼的这一种零件库里第 k 件的名字。建筑的从零件自己取：设施用表里的名字，墙、板写尺寸，武器和机关与载具的同一个名字。</summary>
        string AsmPieceName(int k)
        {
            var p = AsmPieces[k];
            if (!AsmFortress) return k < AsmPieceZh.Length ? T(AsmPieceEn[k], AsmPieceZh[k]) : p.Name;
            string x = (p.Half.X * 2f).ToString("0"), z = (p.Half.Z * 2f).ToString("0");
            if (p.Class == PartClass.Facility) return T(p.Name, Facilities.Of(p.Facility).NameZh);
            if (p.Class == PartClass.Door) return T("door", "门");
            if (p.Class == PartClass.Wall) return p.Half.Y > 1f ? T("wall " + x + " m", "墙 " + x + " 米") : T("slab " + x + "x" + z, "板 " + x + "×" + z);
            return p.Kind == VehicleKind.Hover ? T("float", "浮空组件") : AsmMoveName(p.Kind);
        }

        // ---- 顶上写的 ----

        string asmMsgSeen = ""; float asmMsgUntil;

        /// <summary>服务器说的话、刚做的事：写 5 秒就让开，换回“还差什么”（Unity 第二十八次查看：“没有可以撤销的”一直占着这一行）。没有是空的。</summary>
        string AsmSaying()
        {
            if (asmMsg != asmMsgSeen) { asmMsgSeen = asmMsg; asmMsgUntil = Time.unscaledTime + 5f; }
            if (asmMsg.Length > 0 && !asmBusy && Time.unscaledTime > asmMsgUntil) asmMsg = asmMsgSeen = "";
            return asmMsg;
        }

        /// <summary>第二行：服务器说的话；合规了接着做什么；还差什么。</summary>
        string AsmState()
        {
            string said = AsmSaying(); if (said.Length > 0) return said;
            if (AsmOnSite) return LooseState();
            var problems = asmFort != null ? asmFort.Problems : asmSpec != null ? asmSpec.Problems : null;
            if (problems != null && problems.Count > 0) return T("still missing: ", "还差：") + AsmProblem(problems[0]);
            if (asmFort != null) return T("it is valid: SAVE, then the test rig at the far end", "合规了：保存，再到房间另一头的试验台走进去看");
            if (asmSpec == null) return "";
            if (asmSpec.Unmanned) return InStation ? T("unmanned (robot core, no seat): nobody drives it, it takes RTS orders. SAVE it", "无人车（有核心、没驾驶座）：没人能开，听 RTS 指令。可以保存")
                : T("unmanned (robot core, no seat): MAKE IT and it waits here for your orders (paid from your warehouse now)", "无人车（有核心、没驾驶座）：造出来就停在这里等你的指令（这时从仓库扣素材）");
            return InStation ? T("ready to drive: SAVE, then the test rig at the far end", "能开了：保存，再到房间另一头的试验台试开") : T("ready to drive: GET IN AND DRIVE (paid from your warehouse now)", "能开了：上车开走（这时从仓库扣素材）");
        }

        /// <summary>第三行：载具能开的时候写性能；建筑一直写几段外墙、几座设施、发电用电、几件（ARC-R302）。没有就是空的。</summary>
        string AsmFigures()
        {
            if (asmFort != null)
            {
                int walls = 0; foreach (var p in asmEd.Parts) if (p.Class == PartClass.Wall) walls++;
                // 连着的墙算一栋（ARC-R39）：两个数都写，免得以为少了几段
                return asmEd.Parts.Count == 0 ? LoosePrice().TrimStart() : T("walls ", "外墙 ") + walls + (walls > asmFort.Walls && asmFort.Walls > 0 ? T(" (" + asmFort.Walls + " joined)", " 段（连成 " + asmFort.Walls + " 栋）") : T("", " 段")) + T("   facilities ", "   设施 ") + asmFort.Facilities + T("   doors ", " 座   门 ") + asmFort.Doors
                    + T("   power ", " 扇   发电 ") + asmFort.Supply.ToString("0") + T(" / needs ", "   用电 ") + asmFort.Demand.ToString("0") + T("   parts ", "   零件 ") + asmEd.Parts.Count + "/" + FortSpec.MaxParts + LoosePrice();
            }
            if (asmSpec == null || !asmSpec.Valid) return "";
            return T("moves on ", "走法 ") + AsmMoveName(asmSpec.Move) + T("   speed ", "   速度 ") + asmSpec.Speed.ToString("0.0") + " m/s" + T("   mass ", "   重 ") + asmSpec.Mass.ToString("0.0") + " t" + T("   load ", "   载重 ") + (asmSpec.Load * 100f).ToString("0") + "%"
                + T("   shield ", "   护盾 ") + asmSpec.MaxShield.ToString("0") + (asmSpec.HasCore && asmSpec.HasSeat ? T("   core: takes orders when nobody drives", "   有核心：没人开时听指令") : "");
        }

        /// <summary>这座建筑还差什么（FortSpec 的英文原因）翻成中文；不是建筑的那几句返回 null。</summary>
        static string AsmFortProblem(string why)
        {
            if (why.Contains("needs an energy facility")) return "要有一座能源设施";
            if (why.StartsWith(ZoneFort.OverlapsStanding, System.StringComparison.Ordinal)) return "和已有的建筑冲突：挪开一点";
            if (why.Contains("attackers' landing ground")) return "压在进攻方落点上（那一块不能建）";
            if (why.Contains("is outside the zone")) return "离产区边缘太近";
            if (why == FortSpec.NeedsCommandRoom) return "要有一间指挥室";
            if (why.Contains(" power but makes "))
            {
                var n = System.Text.RegularExpressions.Regex.Matches(why, "[0-9]+");
                return n.Count < 2 ? "电不够" : "电不够：用电 " + n[0].Value + "，只发 " + n[1].Value + "——再加能源设施";
            }
            if (why.Contains("is not attached to a wall")) return "有一件武器、门、机关或浮空组件没粘在建筑上";
            if (why.Contains("in front of its door clear")) return "有零件压在载具车间或机器人车间门口（那里要空着）";
            if (why.Contains("goes below the ground")) return "有零件沉到地下了";
            if (why.Contains("too far from the fortress centre")) return "有零件离正中太远了（最多 " + FortSpec.MaxHalf.ToString("0") + " 米）";
            if (why.Contains("a fortress holds at most") || why.Contains("one fortress holds at most"))
                return why.Contains(" doors;") ? "门太多了（最多 " + StarStaker.Sim.Terrain.MaxFortDoors + " 扇）" : why.Contains(" float ") ? "浮空组件太多了（最多 " + StarStaker.Sim.Terrain.MaxFortFloats + " 件）"
                    : why.Contains(" buildings;") ? "建筑太多了（最多 " + StarStaker.Sim.Terrain.MaxFortBuildings + " 栋）" : "零件太多了（最多 " + FortSpec.MaxParts + " 件）";
            if (why.Contains("already has inner level")) return "两栋连成了一栋，各挂着一张内部关卡：只能留一张";
            return null;
        }

        /// <summary>这辆车还缺什么（VehicleSpec 的英文原因）：常见的翻成中文（Unity 查看 r567：顶上写的是英文）。</summary>
        string AsmProblem(string why)
        {
            string fort = AsmFortProblem(why);
            if (fort != null) return T(why, fort);
            if (why.Contains("needs parts")) return T(why, "还没有零件");
            if (why.Contains("driver seat or a robot core")) return T(why, "要有一个驾驶座或机器人核心");
            if (why.StartsWith("one robot core only", System.StringComparison.Ordinal)) return T(why, "只能有一个机器人核心");
            if (why.Contains("wheel, leg, track or hover")) return T(why, "至少要有一个轮子、腿、履带或浮空器");
            if (why.StartsWith("too heavy", System.StringComparison.Ordinal))
            {
                // “too heavy: 1.7 t on 1.5 t of carrying”：两个数照抄（Unity 查看 r573：括号里是英文）
                var nums = System.Text.RegularExpressions.Regex.Matches(why, @"[0-9]+(\.[0-9]+)?");
                return T(why, "太重了：车重 " + (nums.Count > 0 ? nums[0].Value : "?") + " 吨，贴地的移动组件托得动 " + (nums.Count > 1 ? nums[1].Value : "?") + " 吨——多装几个贴地的轮子、腿或履带");
            }
            if (why.StartsWith("the parts are not all attached", System.StringComparison.Ordinal)) return T(why, "零件没有全粘在一起");
            if (why.StartsWith("one driver seat only", System.StringComparison.Ordinal)) return T(why, "只能有一个驾驶座");
            if (why.StartsWith("too big", System.StringComparison.Ordinal)) return T(why, "太大了");
            return why;
        }

        // ---- 试验台 ----

        /// <summary>试验台（房间另一头，TPL-R141）：试台子上最后拼的那一种（关卡在安保测试房间的操作台上试，P0cApp.LevelPlay.cs）。只收合规的，不合规说还差什么（STN-R126.3 第 8 条）。</summary>
        void AssemblyTestDrive() { if (AsmLabKind == AssemblyKind.Fort) AsmTryFort(); else AsmTryVehicle(); }

        static MatchRuleSet fortRules;        // 验证堡垒用的规则集（PvE 的，与服务器收上传时同一个）
        static MatchRuleSet FortRules { get { if (fortRules == null) fortRules = MatchRuleSet.Create("pve-zone"); return fortRules; } }
        static int FortTryCase { get { int k = System.Array.IndexOf(PveTestCases.Names, "free vehicles, no monsters"); if (k < 0) throw new System.InvalidOperationException("the PvE test case 'free vehicles, no monsters' is gone"); return k; } }   // 试堡垒用大厅里的哪一种测试情况

        /// <summary>试编号是 id 的那座堡垒的那一局（拼装台的试验台也用它）。</summary>
        static string FortTryQuery(string id)
        {
            string q = "?mode=pve&fort=" + id + "&bots=0";
            foreach (string s in PveTestCases.Sets[FortTryCase].Split(' ')) if (s.Length > 0) q += "&set=" + System.Uri.EscapeDataString(s);
            return q;
        }

        /// <summary>试建筑：存上去、本机登记同一份，进一局没有怪的 PvE 走进去看；离开回蓝图试验场。</summary>
        void AsmTryFort()
        {
            var bp = AsmBlueprint(AssemblyKind.Fort);
            var spec = FortSpec.Of(bp, FortRules);
            if (!spec.Valid) { Feed(T("this building is not valid yet: ", "这座建筑还不合规：") + AsmProblem(spec.Problems[0])); return; }
            AsmSave(AssemblyKind.Fort, id =>
            {
                Forts.Register(bp, FortRules);
                LeaveStationQuietly(); stationRoom = StationRoomKind.Blueprint.ToString();
                ConnectTo(FortTryQuery(id), false);
            });
        }

        /// <summary>试验台（房间另一头，TPL-R141）试开拼好的车：要合规；存上去、本机登记同一份，进联网的载具试验场；离开试验场回到蓝图试验场。</summary>
        void AsmTryVehicle()
        {
            var draft = asmMine[(int)AssemblyKind.Vehicle]; string name = asmNames[(int)AssemblyKind.Vehicle];
            var spec = draft.Editor(name).Spec(new VehicleRules());
            if (!spec.Valid) { Feed(T("this vehicle cannot drive yet: ", "这辆车还开不了：") + AsmProblem(spec.Problems[0])); return; }
            if (spec.Unmanned) { Feed(T("an unmanned vehicle has no driver seat: nobody test-drives it", "无人车没有驾驶座：不能上试验台开")); return; }
            AsmSave(AssemblyKind.Vehicle, id =>
            {
                // 本机登记同一份（服务器按编号取出存的那一份、照同一个函数登记，名字由内容算，两边一样）。原来拿这个名字去比编号：
                // 自从编号每次随机给（TPL-R60）就永远对不上，悄悄地不开（Unity 查看 r567：试验台按 G 没反应；旧编辑器的试开也是这样）
                Vehicles.Register(draft.Editor(name).ToBlueprint(), new VehicleRules());
                LeaveStationQuietly(); stationRoom = StationRoomKind.Blueprint.ToString(); asmTesting = true;
                ConnectTo("?mode=vehicleyard&vehicle=" + id + "&bots=0", false);
            });
        }
    }
}
