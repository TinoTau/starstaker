// 关卡蓝图（统一架构 A4；ARC-R18、ARC-R71，用户 2026-12-12 08:58：“内部世界不管是横板过关还是箱庭解谜，都是允许玩家在蓝图里自己设计的……
// 必须让玩家搭建完以后自己通关一遍才能保存为蓝图进行使用或分享”；IW-028、029；IWA-08）。
// 一份内部关卡就是一份数据：方块体、会动的方块体、机关、路线。能存成文本、读回来逐字相同；能检查合不合规矩（给出每一条问题，编辑器要用）；
// 能定型成模拟用的关卡；能用一份“通关录像”（创作者的输入）重放一遍，确认他真的通关了。内置的测试关也是这种数据，没有另一条路。
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    /// <summary>关卡蓝图里一组会动的方块体：它的几块（位置相对这一组自己的原点）、从 A 到 B 来回一趟多少秒、朝向与转速。</summary>
    public sealed class LevelMover
    {
        public BlueprintPart[] Parts = new BlueprintPart[0];
        public Vec3 A, B; public float PeriodSec, YawDeg, YawDegPerSec;
        public bool Water;   // 这一组是水（ARC-R91）：规则上与平台一样——人和箱子浮在它的顶面上、它升降就把人托上托下；只是画出来是水
    }

    /// <summary>一份通关录像（IWA-08）：创作者用的主武器种类、模拟的帧率、每个 tick 的输入。LevelHash 指明它是在哪一份蓝图上通关的。</summary>
    /// JoinTick：创作者是在模拟的第几个 tick 进场的（本机试玩时房间先开、人后进）。Counts：从进场起每个 tick 之前交了几条输入（null：每个 tick 正好一条）。
    /// 重放时照这个节奏交：模拟对“这个 tick 没有输入”“一次来了两条”的处理是确定的，所以结果逐位相同。
    public sealed class LevelProof
    {
        public ulong LevelHash; public int Unit, TickHz, JoinTick;
        public InputCmd[] Inputs = new InputCmd[0];
        public byte[] Counts;

        public string ToText()
        {
            var raw = new byte[Inputs.Length * 9];
            for (int i = 0; i < Inputs.Length; i++)
            {
                var c = Inputs[i]; int o = i * 9;
                raw[o] = (byte)c.MoveX; raw[o + 1] = (byte)c.MoveZ; raw[o + 2] = (byte)c.Aim; raw[o + 3] = (byte)(c.Aim >> 8); raw[o + 4] = c.Buttons; raw[o + 5] = c.Lunge;
                raw[o + 6] = (byte)c.MoveY; raw[o + 7] = (byte)c.Pitch; raw[o + 8] = (byte)c.LungePitch;
            }
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "proof " + LevelHash.ToString("x16", inv) + " " + Unit.ToString(inv) + " " + TickHz.ToString(inv) + " " + JoinTick.ToString(inv) + "\n"
                 + "counts " + (Counts == null ? "-" : Convert.ToBase64String(Counts)) + "\n"
                 + "inputs " + Convert.ToBase64String(raw) + "\n";
        }

        public static LevelProof Parse(string text)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var lines = text.Replace("\r", "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length != 3) throw new FormatException("a recording has 3 lines (proof, counts, inputs), got " + lines.Length);
            var h = lines[0].Split(' ');
            if (h.Length != 5 || h[0] != "proof" || !lines[1].StartsWith("counts ") || !lines[2].StartsWith("inputs ")) throw new FormatException("not a recording: '" + lines[0] + "'");
            var p = new LevelProof { LevelHash = ulong.Parse(h[1], System.Globalization.NumberStyles.HexNumber, inv), Unit = int.Parse(h[2], inv), TickHz = int.Parse(h[3], inv), JoinTick = int.Parse(h[4], inv) };
            string cs = lines[1].Substring(7);
            p.Counts = cs == "-" ? null : Convert.FromBase64String(cs);
            var raw = Convert.FromBase64String(lines[2].Substring(7));
            if (raw.Length % 9 != 0) throw new FormatException("the recording's inputs are " + raw.Length + " bytes, not a multiple of 9");
            p.Inputs = new InputCmd[raw.Length / 9];
            for (int i = 0; i < p.Inputs.Length; i++)
            {
                int o = i * 9;
                p.Inputs[i] = new InputCmd { MoveX = (sbyte)raw[o], MoveZ = (sbyte)raw[o + 1], Aim = (ushort)(raw[o + 2] | raw[o + 3] << 8), Buttons = raw[o + 4], Lunge = raw[o + 5], MoveY = (sbyte)raw[o + 6], Pitch = (sbyte)raw[o + 7], LungePitch = (sbyte)raw[o + 8] };
            }
            return p;
        }
    }

    public sealed partial class LevelBlueprint
    {
        public string Name = ""; public int Version = 1;
        public bool Side; public float PlaneZ, FailBelowY, Size = 64f;   // Size：场地的边长（米）
        public Vec3 Start, Goal; public Vec3[] Checkpoints = new Vec3[0];
        public bool NoStart, NoGoal;
        /// <summary>
        /// 终点区（ARC-R206、R207）：停止按钮附近划的一块范围。GoalZonePos 是它底面的中心（关卡里的一点），GoalZoneHalf 是半宽、半高、半深，
        /// 写在底面中心那一片地面坐标里（平地上就是普通的长方体；星球、壳上横向按弧长、竖向按离球面的高度，和会动的方块体、水是同一个换算）。
        /// 这块范围里有活着的守卫，按钮就罩着、碰不到；守卫被消灭或被引出去，罩子就消失。蓝图里写成一行 “goalzone x,y,z hx,hy,hz”；没有这一行就没有终点区。
        /// </summary>
        public bool HasGoalZone; public float GoalZoneFace; public Vec3 GoalZonePos, GoalZoneHalf;   // 草稿可以还没放起点、终点（ARC-R187：没通关也能暂存）；Validate 把它算成问题，这样的关卡不能试玩、上传、开房间
        public BlueprintPart[] Solids = new BlueprintPart[0];
        public LevelMover[] Movers = new LevelMover[0];
        public MechPart[] Mech = new MechPart[0];

        // 数量上限（占位，IW-037“限制组件数量”）：超了保存不了
        public const int MaxGuards = 12;
        public LevelGuard[] Guards = new LevelGuard[0];
        public Vec3[] Cars = new Vec3[0];         // 车停在哪（ARC-R99：占位的小车）
        public const int MaxCars = 4;
        /// <summary>
        /// 房间（ARC-R126、R130 的“跨房间联动”）：关卡里的一块长方体范围（中心与半宽）。一件东西在哪个房间，看它的位置落在哪一块里；都不在的算“房间外面”。
        /// 房间只是给编辑和提示用的划分：整张关卡还是同一份模拟，机关的状态本来就是全关卡共用的，所以跨房间的联动和房间里的联动是同一套。
        /// </summary>
        public LevelRoom[] Rooms = new LevelRoom[0];
        public const int MaxRooms = 12;
        public const float MaxSize = 768f;   // 关卡（内部世界）最大多大：按产区尺寸的 768 米（ARC-R150，用户 2026-12-12 20:10）；房间不能伸到关卡外面，所以房间的上限也是它
        /// <summary>
        /// 这一点在第几个房间里（从 0 起）；不在任何房间里返回 -1。平的、壳的房间是它那块长方体；
        /// 星球房间是离球心不超过“半径 + 天花板”的一个球（ARC-R168：球是盒子的内切球，正对盒子面的地方离开球面一点就出了盒子）。
        /// 编辑器、蓝图检查、对局里的房间表都只从这里判。
        /// </summary>
        public static int RoomAt(LevelRoom[] rooms, Vec3 p)
        {
            for (int r = 0; r < rooms.Length; r++) if (InRoom(rooms[r], p)) return r;
            return -1;
        }

        static bool InRoom(LevelRoom rm, Vec3 p)
        {
            float dx = p.X - rm.Pos.X, dy = p.Y - rm.Pos.Y, dz = p.Z - rm.Pos.Z;
            if (rm.Floor == RoomFloor.Planet) { float reach = PlanetReach(rm); return dx * dx + dy * dy + dz * dz <= reach * reach; }
            float skin = rm.Floor == RoomFloor.Shell ? 1e-3f : 0f;   // 壳：正对盒子面的那六处，内壁就贴着盒子的边，差一点点算术误差也算在里面
            return Math.Abs(dx) <= rm.Half.X + skin && Math.Abs(dy) <= rm.Half.Y + skin && Math.Abs(dz) <= rm.Half.Z + skin;
        }

        /// <summary>星球房间的范围离球心多远：半径（盒子最短的半宽）+ 天花板。</summary>
        public static float PlanetReach(LevelRoom rm) { return Math.Min(rm.Half.X, Math.Min(rm.Half.Y, rm.Half.Z)) + PlanetCeiling; }

        /// <summary>
        /// 星球房间的天花板：离球面最高能到多高，= InnerRules.PlanetCeilingFlight 级滞空的跳跃高度（ARC-R168；按默认规则的跳跃高度算，内部关卡不改它）。
        /// 房间的范围与人能升到的高度都用这一个数。
        /// </summary>
        public static readonly float PlanetCeiling = new MatchRuleSet().JumpHeightAt(new InnerRules().PlanetCeilingFlight);

        /// <summary>两个房间的范围有没有重叠（星球是球，别的是长方体）。</summary>
        static bool RoomsOverlap(LevelRoom a, LevelRoom b)
        {
            const float eps = 1e-3f;
            bool pa = a.Floor == RoomFloor.Planet, pb = b.Floor == RoomFloor.Planet;
            if (pa && pb)
            {
                float dx = a.Pos.X - b.Pos.X, dy = a.Pos.Y - b.Pos.Y, dz = a.Pos.Z - b.Pos.Z, s = PlanetReach(a) + PlanetReach(b) - eps;
                return dx * dx + dy * dy + dz * dz < s * s;
            }
            if (pa || pb)
            {
                var ball = pa ? a : b; var box = pa ? b : a; float reach = PlanetReach(ball) - eps;
                float qx = Math.Max(box.Pos.X - box.Half.X, Math.Min(ball.Pos.X, box.Pos.X + box.Half.X)) - ball.Pos.X;
                float qy = Math.Max(box.Pos.Y - box.Half.Y, Math.Min(ball.Pos.Y, box.Pos.Y + box.Half.Y)) - ball.Pos.Y;
                float qz = Math.Max(box.Pos.Z - box.Half.Z, Math.Min(ball.Pos.Z, box.Pos.Z + box.Half.Z)) - ball.Pos.Z;
                return qx * qx + qy * qy + qz * qz < reach * reach;
            }
            return Math.Abs(a.Pos.X - b.Pos.X) < a.Half.X + b.Half.X - eps && Math.Abs(a.Pos.Y - b.Pos.Y) < a.Half.Y + b.Half.Y - eps && Math.Abs(a.Pos.Z - b.Pos.Z) < a.Half.Z + b.Half.Z - eps;
        }
        public int[] HiddenSolids = new int[0];   // 哪几块不动的方块体是隐形的（ARC-R110），按 Solids 里的序号，从小到大
        public const int MaxSolids = 400, MaxMech = 30, MaxCheckpoints = 20;
        public static int MaxMovers = 80;   // 占位：一张关卡最多几件会动的东西（平台、水，连同箱子；连在一起的一片水算一件）。原来 40；画面的省法做完之后调到 80（ARC-R180，负担见 2026-12-13-movers-load）
        /// <summary>通关录像最长多少秒（占位）。</summary>
        public const float MaxProofSec = 1800f;

        // ------------------------------------------------------------------ 存取
        static string F(float v) { return FloatText.Of(v); }   // 任何运行环境写出来都一样（指纹按文字算）
        static string V(Vec3 v) { return F(v.X) + "," + F(v.Y) + "," + F(v.Z); }
        static string B(bool b) { return b ? "1" : "0"; }

        static void PartText(StringBuilder sb, string word, BlueprintPart p)
        {
            sb.Append(word).Append(' ').Append(V(p.Pos)).Append(' ').Append(V(p.Half)).Append(' ').Append(F(p.Yaw)).Append(' ').Append(F(p.Pitch)).Append(' ').Append(F(p.Roll)).Append('\n');
        }

        public const string NeedsName = "the level needs a name (no spaces at its ends)";
        /// <summary>名字写在第一行：中间可以有空格（STN-R135），两头不行（读回来就没了），换行、制表符不行。</summary>
        public static bool NameOk(string name) { return !string.IsNullOrEmpty(name) && name.Trim() == name && name.IndexOfAny(new[] { '\n', '\r', '\t' }) < 0; }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("level ").Append(Name).Append(' ').Append(Version.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Side ? "side" : "box").Append(' ')
              .Append(F(PlaneZ)).Append(' ').Append(F(FailBelowY)).Append(' ').Append(F(Size)).Append('\n');
            if (!NoStart) sb.Append("start ").Append(V(Start)).Append('\n');
            foreach (var c in Checkpoints) sb.Append("checkpoint ").Append(V(c)).Append('\n');
            foreach (var g in Guards) sb.Append("guard ").Append(V(g.Pos)).Append(' ').Append(GuardKinds.Names[(int)g.Kind]).Append(g.Cloaked ? " cloaked" : "").Append(g.Patrols ? " patrol " + V(g.PatrolTo) : "").Append('\n');
            foreach (var c in Cars) sb.Append("car ").Append(V(c)).Append('\n');
            foreach (int h in HiddenSolids) sb.Append("hidden ").Append(h.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var rm in Rooms) sb.Append("room ").Append(V(rm.Pos)).Append(' ').Append(V(rm.Half)).Append(rm.Floor != RoomFloor.Flat ? " " + RoomFloors.Names[(int)rm.Floor] : "").Append('\n');
            if (!NoGoal) sb.Append("goal ").Append(V(Goal)).Append('\n');
            if (HasGoalZone) sb.Append("goalzone ").Append(V(GoalZonePos)).Append(' ').Append(V(GoalZoneHalf)).Append(GoalZoneFace != 0f ? " " + F(GoalZoneFace) : "").Append('\n');
            foreach (var p in Solids) PartText(sb, "solid", p);
            foreach (var m in Movers)
            {
                sb.Append("mover ").Append(V(m.A)).Append(' ').Append(V(m.B)).Append(' ').Append(F(m.PeriodSec)).Append(' ').Append(F(m.YawDeg)).Append(' ').Append(F(m.YawDegPerSec)).Append(m.Water ? " water" : "").Append('\n');
                foreach (var p in m.Parts) PartText(sb, "msolid", p);
            }
            foreach (var p in Mech)
            {
                sb.Append("mech ").Append(p.Kind.ToString().ToLowerInvariant());
                sb.Append(" pos=").Append(V(p.Pos)).Append(" radius=").Append(F(p.Radius)).Append(" latch=").Append(B(p.Latch));
                sb.Append(" solid=").Append(p.Solid.ToString(CultureInfo.InvariantCulture)).Append(" mover=").Append(p.Mover.ToString(CultureInfo.InvariantCulture)).Append(p.Kind == MechKind.Seesaw ? " mover2=" + p.Mover2.ToString(CultureInfo.InvariantCulture) : "").Append(p.Kind == MechKind.Shooter || p.Kind == MechKind.Hazard ? " weapon=" + (p.Weapon >= 0 && p.Weapon < MatchRuleSet.WeaponCount ? MatchRuleSet.DefaultWeapons()[p.Weapon].Name : "?") : "").Append(" return=").Append(B(p.Return));
                sb.Append(" half=").Append(V(p.Half)).Append(" a=").Append(V(p.Track.A)).Append(" b=").Append(V(p.Track.B)).Append(" period=").Append(F(p.PeriodSec));
                sb.Append(" who=").Append(p.Who.ToString().ToLowerInvariant()).Append(" on=").Append(F(p.OnSec)).Append(" off=").Append(F(p.OffSec)).Append(" hold=").Append(F(p.HoldSec));
                sb.Append(" turn=").Append(V(p.Turn)).Append(" turnon=").Append(V(p.TurnOn)).Append(p.Face != 0f ? " face=" + F(p.Face) : "");
                sb.Append(" power=").Append(F(p.Power)).Append(" people=").Append(p.People.ToString(CultureInfo.InvariantCulture));
                sb.Append(" all=").Append(B(p.All)).Append(" invert=").Append(B(p.Invert)).Append(" inputs=");
                for (int k = 0; k < p.Inputs.Length; k++) sb.Append(k > 0 ? "," : "").Append(p.Inputs[k].ToString(CultureInfo.InvariantCulture));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        static float PF(string s, int line) { return FloatText.Parse(s, "line " + line); }
        static Vec3 PV(string s, int line)
        {
            var w = s.Split(',');
            if (w.Length != 3) throw new FormatException("line " + line + ": '" + s + "' is not three numbers");
            return new Vec3(PF(w[0], line), PF(w[1], line), PF(w[2], line));
        }
        static bool PB(string s, int line) { if (s != "0" && s != "1") throw new FormatException("line " + line + ": '" + s + "' is not 0 or 1"); return s == "1"; }
        static BlueprintPart PPart(string[] w, int line)
        {
            if (w.Length != 6) throw new FormatException("line " + line + ": a solid needs position, half-size and three angles");
            return new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = PV(w[1], line), Half = PV(w[2], line), Yaw = PF(w[3], line), Pitch = PF(w[4], line), Roll = PF(w[5], line) };
        }

        public static LevelBlueprint Parse(string text)
        {
            if (text == null) throw new ArgumentNullException("text");
            var bp = new LevelBlueprint(); bool head = false, start = false, goal = false; int line = 0;
            var solids = new List<BlueprintPart>(); var movers = new List<LevelMover>(); var mparts = new List<BlueprintPart>(); var cps = new List<Vec3>(); var mech = new List<MechPart>(); var guards = new List<LevelGuard>(); var hidden = new List<int>(); var rooms = new List<LevelRoom>(); var cars = new List<Vec3>();
            Action closeMover = () => { if (movers.Count > 0) { movers[movers.Count - 1].Parts = mparts.ToArray(); mparts.Clear(); } };
            foreach (string raw in text.Split('\n'))
            {
                line++;
                string s = raw.Trim();
                if (s.Length == 0) continue;
                string[] w = s.Split(' ');
                if (w[0] != "level" && !head) throw new FormatException("line " + line + ": the text must begin with a 'level' line");
                switch (w[0])
                {
                    case "level":
                        if (head || w.Length < 7) throw new FormatException("line " + line + ": expected one 'level <name> <version> <side|box> <planeZ> <failBelowY> <size>' line");
                        int t = w.Length - 5;   // 后五格是定数，前面的都是名字：名字里可以有空格（STN-R135）
                        if (w[t + 1] != "side" && w[t + 1] != "box") throw new FormatException("line " + line + ": level kind '" + w[t + 1] + "' is not side or box");
                        bp.Name = string.Join(" ", w, 1, w.Length - 6);
                        bp.Version = int.Parse(w[t], CultureInfo.InvariantCulture); bp.Side = w[t + 1] == "side"; bp.PlaneZ = PF(w[t + 2], line); bp.FailBelowY = PF(w[t + 3], line); bp.Size = PF(w[t + 4], line); head = true;
                        break;
                    case "start": if (start || w.Length != 2) throw new FormatException("line " + line + ": expected exactly one 'start x,y,z'"); bp.Start = PV(w[1], line); start = true; break;
                    case "goal": if (goal || w.Length != 2) throw new FormatException("line " + line + ": expected exactly one 'goal x,y,z'"); bp.Goal = PV(w[1], line); goal = true; break;
                    case "goalzone":
                        if (bp.HasGoalZone || (w.Length != 3 && w.Length != 4)) throw new FormatException("line " + line + ": expected at most one 'goalzone x,y,z hx,hy,hz [face]'");
                        bp.GoalZonePos = PV(w[1], line); bp.GoalZoneHalf = PV(w[2], line); if (w.Length > 3) bp.GoalZoneFace = PF(w[3], line); bp.HasGoalZone = true; break;
                    case "guard":
                        GuardKind gk = GuardKind.Melee;
                        int gw = 3; bool gCloak = false, gPatrol = false; Vec3 gTo = new Vec3(0f, 0f, 0f);
                        if (w.Length < 3 || !GuardKinds.TryParse(w[2], out gk)) throw new FormatException("line " + line + ": expected 'guard x,y,z " + string.Join("|", GuardKinds.Names) + " [cloaked] [patrol x,y,z]'");
                        if (gw < w.Length && w[gw] == "cloaked") { gCloak = true; gw++; }
                        if (gw + 1 < w.Length && w[gw] == "patrol") { gPatrol = true; gTo = PV(w[gw + 1], line); gw += 2; }
                        if (gw != w.Length) throw new FormatException("line " + line + ": expected 'guard x,y,z " + string.Join("|", GuardKinds.Names) + " [cloaked] [patrol x,y,z]'");
                        guards.Add(new LevelGuard { Pos = PV(w[1], line), Kind = gk, Cloaked = gCloak, Patrols = gPatrol, PatrolTo = gTo });
                        break;
                    case "car":
                        if (w.Length != 2) throw new FormatException("line " + line + ": expected 'car x,y,z'");
                        cars.Add(PV(w[1], line));
                        break;
                    case "room":
                        RoomFloor rf = RoomFloor.Flat;
                        if ((w.Length != 3 && w.Length != 4) || (w.Length == 4 && (!RoomFloors.TryParse(w[3], out rf) || rf == RoomFloor.Flat))) throw new FormatException("line " + line + ": expected 'room cx,cy,cz hx,hy,hz [planet|shell]'");
                        rooms.Add(new LevelRoom { Pos = PV(w[1], line), Half = PV(w[2], line), Floor = rf });
                        break;
                    case "hidden":
                        if (w.Length != 2) throw new FormatException("line " + line + ": expected 'hidden <solid index>'");
                        hidden.Add(int.Parse(w[1], CultureInfo.InvariantCulture));
                        break;
                    case "checkpoint": if (w.Length != 2) throw new FormatException("line " + line + ": expected 'checkpoint x,y,z'"); cps.Add(PV(w[1], line)); break;
                    case "solid": closeMover(); if (movers.Count > 0) throw new FormatException("line " + line + ": 'solid' lines come before the movers"); solids.Add(PPart(w, line)); break;
                    case "mover":
                        closeMover();
                        if (w.Length != 6 && !(w.Length == 7 && w[6] == "water")) throw new FormatException("line " + line + ": a mover needs a, b, period, yaw and yaw rate, and may end with 'water'");
                        movers.Add(new LevelMover { A = PV(w[1], line), B = PV(w[2], line), PeriodSec = PF(w[3], line), YawDeg = PF(w[4], line), YawDegPerSec = PF(w[5], line), Water = w.Length == 7 });
                        break;
                    case "msolid": if (movers.Count == 0) throw new FormatException("line " + line + ": 'msolid' before any 'mover'"); mparts.Add(PPart(w, line)); break;
                    case "mech":
                    {
                        if (w.Length < 2) throw new FormatException("line " + line + ": 'mech' needs a kind");
                        MechKind kind;
                        if (!Enum.TryParse(w[1], true, out kind) || !Enum.IsDefined(typeof(MechKind), kind)) throw new FormatException("line " + line + ": mechanism kind '" + w[1] + "' is not known");
                        var p = new MechPart { Kind = kind };
                        for (int k = 2; k < w.Length; k++)
                        {
                            int eq = w[k].IndexOf('=');
                            if (eq <= 0) throw new FormatException("line " + line + ": '" + w[k] + "' is not key=value");
                            string key = w[k].Substring(0, eq), val = w[k].Substring(eq + 1);
                            switch (key)
                            {
                                case "pos": p.Pos = PV(val, line); break;
                                case "radius": p.Radius = PF(val, line); break;
                                case "latch": p.Latch = PB(val, line); break;
                                case "solid": p.Solid = int.Parse(val, CultureInfo.InvariantCulture); break;
                                case "mover": p.Mover = int.Parse(val, CultureInfo.InvariantCulture); break;
                                case "mover2": p.Mover2 = int.Parse(val, CultureInfo.InvariantCulture); break;
                                case "weapon": p.Weapon = MatchRuleSet.WeaponNamed(val); if (p.Weapon < 0) throw new FormatException("line " + line + ": there is no weapon called '" + val + "'"); break;
                                case "return": p.Return = PB(val, line); break;
                                case "half": p.Half = PV(val, line); break;
                                case "a": p.Track.A = PV(val, line); break;
                                case "b": p.Track.B = PV(val, line); break;
                                case "period": p.PeriodSec = PF(val, line); break;
                                case "who": { SensorWho who; if (!Enum.TryParse(val, true, out who) || !Enum.IsDefined(typeof(SensorWho), who)) throw new FormatException("line " + line + ": who '" + val + "' is not players, hostiles or anyone"); p.Who = who; break; }
                                case "on": p.OnSec = PF(val, line); break;
                                case "off": p.OffSec = PF(val, line); break;
                                case "hold": p.HoldSec = PF(val, line); break;
                                case "power": p.Power = PF(val, line); break;
                                case "people": p.People = int.Parse(val, CultureInfo.InvariantCulture); break;
                                case "turn": p.Turn = PV(val, line); break;
                                case "face": p.Face = PF(val, line); break;
                                case "turnon": p.TurnOn = PV(val, line); break;
                                case "all": p.All = PB(val, line); break;
                                case "invert": p.Invert = PB(val, line); break;
                                case "inputs":
                                {
                                    if (val.Length == 0) break;
                                    var ids = val.Split(','); p.Inputs = new int[ids.Length];
                                    for (int j = 0; j < ids.Length; j++) p.Inputs[j] = int.Parse(ids[j], CultureInfo.InvariantCulture);
                                    break;
                                }
                                default: throw new FormatException("line " + line + ": mechanism setting '" + key + "' is not known");
                            }
                        }
                        mech.Add(p);
                        break;
                    }
                    default: throw new FormatException("line " + line + ": unknown entry '" + w[0] + "'");
                }
            }
            closeMover();
            if (!head) throw new FormatException("the text has no 'level' line");
            bp.NoStart = !start; bp.NoGoal = !goal;   // 草稿（ARC-R187）：读得进来，Validate 会说它还缺什么
            bp.Solids = solids.ToArray(); bp.Movers = movers.ToArray(); bp.Checkpoints = cps.ToArray(); bp.Mech = mech.ToArray(); bp.Guards = guards.ToArray(); bp.HiddenSolids = hidden.ToArray(); bp.Cars = cars.ToArray(); bp.Rooms = rooms.ToArray();
            return bp;
        }

        /// <summary>这份蓝图内容的指纹（由存出来的文本算）：通关录像用它指明“是在哪一份上通关的”，改过一个字就对不上。</summary>
        public ulong Hash()
        {
            ulong h = 1469598103934665603UL;
            foreach (char c in ToText()) h = (h ^ c) * 1099511628211UL;
            return h;
        }

        /// <summary>换个名字的同一关（拼装台的草稿里名字是 draft，存、试玩、上传的时候才写上自己起的）。两头的空格去掉；空着就叫 my-level。</summary>
        public LevelBlueprint Named(string name)
        {
            var bp = Parse(ToText()); name = (name ?? "").Trim();
            bp.Name = name.Length > 0 ? name : "my-level"; return bp;
        }

    }

    /// <summary>
    /// 玩家把关卡传上服务器（IW-029、ARC-R72、ARC-R186）：蓝图的文本、一行分隔、通关录像的文本拼成一份。
    /// 服务器收到后用 Check 核对——与上传以前（Of）、挑战的成绩（LevelChallenge.Judge）同一个 VerifyClear：用正式的模拟把录像重放一遍，走到终点才收。
    /// </summary>
    public static class LevelUpload
    {
        public const string Divider = "=== clear proof ===";
        public const int MaxChars = 2 * 1024 * 1024;   // 一份最多这么多字符（占位：30 分钟的录像约 0.6 MB）

        /// <summary>拼成一份：关卡一段、录像一段。</summary>
        public static string Pack(string level, string proof) { return level + (level.EndsWith("\n", StringComparison.Ordinal) ? "" : "\n") + Divider + "\n" + proof; }

        /// <summary>核对过通关录像，拼成要传的那一份；对不上返回 null，why 说明原因。</summary>
        public static string Of(LevelBlueprint level, LevelProof proof, out string why) { return level.VerifyClear(proof, out why) ? Pack(level.ToText(), proof.ToText()) : null; }

        /// <summary>拆开、读懂、核对。合格返回蓝图（录像在 proof 里）；不合格返回 null，why 说明原因。</summary>
        public static LevelBlueprint Check(string text, out LevelProof proof, out string why)
        {
            proof = null; why = "";
            if (text == null || text.Length == 0) { why = "nothing was sent"; return null; }
            if (text.Length > MaxChars) { why = "the upload is longer than " + MaxChars + " characters"; return null; }
            text = text.Replace("\r", "");
            int at = text.IndexOf("\n" + Divider + "\n", StringComparison.Ordinal);
            if (at < 0) { why = "the upload has no '" + Divider + "' line between the level and its recording"; return null; }
            LevelBlueprint bp;
            try { bp = LevelBlueprint.Parse(text.Substring(0, at + 1)); proof = LevelProof.Parse(text.Substring(at + Divider.Length + 2)); }
            catch (FormatException e) { why = e.Message; return null; }
            if (!bp.VerifyClear(proof, out why)) return null;
            return bp;
        }
    }

}
