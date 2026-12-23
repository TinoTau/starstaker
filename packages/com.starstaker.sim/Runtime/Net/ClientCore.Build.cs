// 客户端：当场建造（对局模版 5b-2，TPL-R15）。发请求（WriteBuildPlace、WriteBuildRemove），收新的一座（SFortLayout）、结果（SBuild）、能花的素材（SFunds）。
using System;
using System.IO;
using System.Text;

namespace StarStaker.Sim.Net
{
    public sealed partial class ClientCore
    {
        /// <summary>产区里此刻当场建出来的那一座（没有是 null）；每换一次 FortLayoutSeq 加一（画面据此重建）。</summary>
        public Blueprint FortLayout; public int FortLayoutSeq;
        /// <summary>
        /// 在建的建筑（SBuildPace，STN-R72）：按栋——还要多少步（0 是不在建）、旁边站定了几个人；每收到一次 BuildPaceSeq 加一。
        /// 画面在收到的那一刻记下时间，之后照 BuildPace.Done01 自己往前推（服务器只在快慢变了的时候再发）。
        /// </summary>
        public int[] BuildLeft = new int[0], BuildHelp = new int[0]; public int BuildPaceSeq;
        /// <summary>游历里的供电（SFortPower，STN-R119.2）：每栋停摆的原因、发电、用电。对局里看 Pve.FortDown、Pve.PowerSupply。</summary>
        public BuildingDown[] VisitDown = new BuildingDown[0]; public int VisitSupply, VisitDemand;
        /// <summary>最近一次放、拆的结果：做的是什么（Proto.BuildPlace、BuildRemove）、成没成、没成的原因；每收到一次 BuildSeq 加一。</summary>
        public int BuildAction; public bool BuildOk; public string BuildReason = ""; public int BuildSeq;
        /// <summary>此刻能拿来建造的素材（按素材序号）；没收到过是 null。</summary>
        public int[] BuildFunds;
        /// <summary>停车场里收着的车（单位编号，按造出来的先后；TPL-R44）；没收到过是空的。</summary>
        public int[] Garage = new int[0];
        /// <summary>机器人车间门口展示位上模特的单位（TPL-R50）；没有是 -1。</summary>
        public int ShowcaseUnit = -1;
        MemoryStream layoutBytes;

        /// <summary>在 (x, z) 放自己存的堡垒 fortId 里的第 building 栋，转 quarterTurns 个直角。结果由 SBuild 回来。</summary>
        public int WriteBuildPlace(byte[] dst, string fortId, int building, float x, float z, int quarterTurns)
        {
            var w = new W(dst); w.U8(Proto.CBuild); w.U8(Proto.BuildPlace); w.Text(fortId); w.U8(building); w.F32(x); w.F32(z); w.U8(quarterTurns & 3);
            return w.N;
        }

        /// <summary>在 (x, z) 摆一台机器人（which：这一局能出的第几种，Rules.Pods.PodUnitDefs 的下标）。结果由 SBuild 回来。</summary>
        public int WriteBuildRobot(byte[] dst, int which, float x, float z)
        {
            var w = new W(dst); w.U8(Proto.CBuild); w.U8(Proto.BuildRobot); w.U8(which); w.F32(x); w.F32(z);
            return w.N;
        }

        /// <summary>从停车场选收着的第 index 台停到车位上（TPL-R44、R45）。结果由 SBuild 回来。</summary>
        public int WriteBuildPickVehicle(byte[] dst, int index)
        {
            var w = new W(dst); w.U8(Proto.CBuild); w.U8(Proto.BuildPickVehicle); w.U8(index);
            return w.N;
        }

        /// <summary>停车场“出击”：收着的第 index 台直接摆到车位外面（STN-R99.4、R100）。结果由 SBuild 回来。</summary>
        public int WriteBuildSortieVehicle(byte[] dst, int index)
        {
            var w = new W(dst); w.U8(Proto.CBuild); w.U8(Proto.BuildSortieVehicle); w.U8(index);
            return w.N;
        }

        /// <summary>拆掉产区里的第 building 栋。</summary>
        public int WriteBuildRemove(byte[] dst, int building)
        {
            var w = new W(dst); w.U8(Proto.CBuild); w.U8(Proto.BuildRemove); w.U8(building);
            return w.N;
        }

        /// <summary>收一片（ArenaHost.SendPieces 的写法）；到了最后一片返回整段文字，没到返回 null。</summary>
        static string TakePiece(ref R r, ref MemoryStream sofar, string what)
        {
            int flags = r.U8(), n = r.U16();
            var piece = new byte[n]; r.Bytes(piece, 0, n);
            r.Done();
            if ((flags & 1) != 0) sofar = new MemoryStream();
            if (sofar == null) throw new ProtocolException("a later piece of a " + what + " arrived without its first piece");
            sofar.Write(piece, 0, n);
            if ((flags & 2) == 0) return null;
            string all = Encoding.UTF8.GetString(sofar.ToArray());
            sofar = null;
            return all;
        }

        MemoryStream levelBytes;
        /// <summary>这一局的关卡（玩家搭的，内置的不发）：登记下来，紧跟着的握手里规则集按名字找它（STN-R149）。</summary>
        void ReadLevel(ref R r)
        {
            string text = TakePiece(ref r, ref levelBytes, "level");
            if (text == null) return;
            try { SolidLevels.Register(LevelBlueprint.Parse(text)); }
            catch (Exception e) when (e is FormatException || e is ArgumentException) { throw new ProtocolException("the level from the server cannot be used: " + e.Message); }
        }

        void ReadFortLayout(ref R r)
        {
            string all = TakePiece(ref r, ref layoutBytes, "fortress layout");
            if (!Welcomed || Terrain == null) throw new ProtocolException("a fortress layout arrived before the terrain");
            if (!Rules.Pve.Build.Live) throw new ProtocolException("a fortress layout arrived in rule set '" + Rules.Name + "', where the fortress does not change during the match");
            if (all == null) return;
            int cut = all.IndexOf('\n');
            if (cut < 0) throw new ProtocolException("a fortress layout has no health line");
            string health = all.Substring(0, cut), text = all.Substring(cut + 1);
            try
            {
                FortLayout = text.Length == 0 ? null : Blueprint.Parse(text);
                BuiltFort.Apply(Rules, Terrain, FortLayout, health);   // 和服务器同一个函数：场地、每栋的血量上限两边一样
            }
            catch (Exception e) when (e is FormatException || e is ArgumentException) { throw new ProtocolException("the fortress layout from the server cannot be used: " + e.Message); }
            VisitDown = new BuildingDown[0];   // 栋的编号变了：供电等紧跟着的 SFortPower
            BuildLeft = new int[0]; BuildHelp = new int[0]; BuildPaceSeq++;   // 栋的编号变了：在建的进度等紧跟着的 SBuildPace
            FortLayoutSeq++; TerrainVersionSeen++;
        }

        void ReadBuildPace(ref R r)
        {
            int n = r.U8();
            if (!Welcomed || Terrain == null) throw new ProtocolException("build progress arrived before the terrain");
            int buildings = Terrain.FortBuildings;
            var left = new int[buildings]; var help = new int[buildings];
            for (int k = 0; k < n; k++)
            {
                int b = r.U8(), l = r.U16(), h = r.U8();
                if (b >= buildings) throw new ProtocolException("build progress names building " + b + "; the fortress has " + buildings);
                left[b] = l; help[b] = h;
            }
            r.Done();
            BuildLeft = left; BuildHelp = help; BuildPaceSeq++;
        }

        void ReadFortPower(ref R r)
        {
            int n = r.U8();
            if (!Welcomed || Terrain == null) throw new ProtocolException("power arrived before the terrain");
            var down = new BuildingDown[n];
            for (int b = 0; b < n; b++) down[b] = (BuildingDown)r.U8();
            VisitSupply = r.U16(); VisitDemand = r.U16();
            r.Done();
            VisitDown = down;
        }

        void ReadBuild(ref R r)
        {
            BuildAction = r.U8(); BuildOk = r.U8() != 0; BuildReason = r.Text();
            r.Done(); BuildSeq++;
        }

        void ReadGarage(ref R r)
        {
            int n = r.U8();
            var units = new int[n];
            for (int k = 0; k < n; k++) { units[k] = r.U16(); if (units[k] >= Rules.Units.Length || Rules.Units[units[k]].Vehicle == null) throw new ProtocolException("the parking lists unit " + units[k] + ", which is not a vehicle of this match"); }
            int show = r.U16();
            r.Done();
            if (show != 0xFFFF && show >= Rules.Units.Length) throw new ProtocolException("the showcase names unit " + show + ", which this match does not have");
            Garage = units; ShowcaseUnit = show == 0xFFFF ? -1 : show;
        }

        void ReadFunds(ref R r)
        {
            int n = r.U8();
            var have = new int[n];
            for (int m = 0; m < n; m++) have[m] = (int)r.U32();
            r.Done();
            BuildFunds = have;
        }
    }
}
