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

    public sealed class LevelBlueprint
    {
        public string Name = ""; public int Version = 1;
        public bool Side; public float PlaneZ, FailBelowY, Size = 64f;   // Size：场地的边长（米）
        public Vec3 Start, Goal; public Vec3[] Checkpoints = new Vec3[0];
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
        /// <summary>这一点在第几个房间里（从 0 起）；不在任何房间里返回 -1。</summary>
        public static int RoomAt(LevelRoom[] rooms, Vec3 p)
        {
            for (int r = 0; r < rooms.Length; r++)
                if (Math.Abs(p.X - rooms[r].Pos.X) <= rooms[r].Half.X && Math.Abs(p.Y - rooms[r].Pos.Y) <= rooms[r].Half.Y && Math.Abs(p.Z - rooms[r].Pos.Z) <= rooms[r].Half.Z) return r;
            return -1;
        }
        public int[] HiddenSolids = new int[0];   // 哪几块不动的方块体是隐形的（ARC-R110），按 Solids 里的序号，从小到大
        public const int MaxSolids = 400, MaxMovers = 40, MaxMech = 30, MaxCheckpoints = 20;
        /// <summary>通关录像最长多少秒（占位）。</summary>
        public const float MaxProofSec = 1800f;

        // ------------------------------------------------------------------ 存取
        static string F(float v) { return v.ToString("R", CultureInfo.InvariantCulture); }
        static string V(Vec3 v) { return F(v.X) + "," + F(v.Y) + "," + F(v.Z); }
        static string B(bool b) { return b ? "1" : "0"; }

        static void PartText(StringBuilder sb, string word, BlueprintPart p)
        {
            sb.Append(word).Append(' ').Append(V(p.Pos)).Append(' ').Append(V(p.Half)).Append(' ').Append(F(p.Yaw)).Append(' ').Append(F(p.Pitch)).Append(' ').Append(F(p.Roll)).Append('\n');
        }

        public string ToText()
        {
            var sb = new StringBuilder();
            sb.Append("level ").Append(Name).Append(' ').Append(Version.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(Side ? "side" : "box").Append(' ')
              .Append(F(PlaneZ)).Append(' ').Append(F(FailBelowY)).Append(' ').Append(F(Size)).Append('\n');
            sb.Append("start ").Append(V(Start)).Append('\n');
            foreach (var c in Checkpoints) sb.Append("checkpoint ").Append(V(c)).Append('\n');
            foreach (var g in Guards) sb.Append("guard ").Append(V(g.Pos)).Append(' ').Append(GuardKinds.Names[(int)g.Kind]).Append(g.Cloaked ? " cloaked" : "").Append(g.Patrols ? " patrol " + V(g.PatrolTo) : "").Append('\n');
            foreach (var c in Cars) sb.Append("car ").Append(V(c)).Append('\n');
            foreach (int h in HiddenSolids) sb.Append("hidden ").Append(h.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (var rm in Rooms) sb.Append("room ").Append(V(rm.Pos)).Append(' ').Append(V(rm.Half)).Append(rm.Floor != RoomFloor.Flat ? " " + RoomFloors.Names[(int)rm.Floor] : "").Append('\n');
            sb.Append("goal ").Append(V(Goal)).Append('\n');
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
                sb.Append(" solid=").Append(p.Solid.ToString(CultureInfo.InvariantCulture)).Append(" mover=").Append(p.Mover.ToString(CultureInfo.InvariantCulture)).Append(p.Kind == MechKind.Seesaw ? " mover2=" + p.Mover2.ToString(CultureInfo.InvariantCulture) : "").Append(" return=").Append(B(p.Return));
                sb.Append(" half=").Append(V(p.Half)).Append(" a=").Append(V(p.Track.A)).Append(" b=").Append(V(p.Track.B)).Append(" period=").Append(F(p.PeriodSec)).Append(" damage=").Append(F(p.Damage));
                sb.Append(" who=").Append(p.Who.ToString().ToLowerInvariant()).Append(" on=").Append(F(p.OnSec)).Append(" off=").Append(F(p.OffSec)).Append(" hold=").Append(F(p.HoldSec));
                sb.Append(" turn=").Append(V(p.Turn)).Append(" turnon=").Append(V(p.TurnOn));
                sb.Append(" power=").Append(F(p.Power)).Append(" people=").Append(p.People.ToString(CultureInfo.InvariantCulture));
                sb.Append(" all=").Append(B(p.All)).Append(" invert=").Append(B(p.Invert)).Append(" inputs=");
                for (int k = 0; k < p.Inputs.Length; k++) sb.Append(k > 0 ? "," : "").Append(p.Inputs[k].ToString(CultureInfo.InvariantCulture));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        static float PF(string s, int line) { float v; if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) throw new FormatException("line " + line + ": '" + s + "' is not a number"); return v; }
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
                        if (head || w.Length != 7) throw new FormatException("line " + line + ": expected one 'level <name> <version> <side|box> <planeZ> <failBelowY> <size>' line");
                        if (w[3] != "side" && w[3] != "box") throw new FormatException("line " + line + ": level kind '" + w[3] + "' is not side or box");
                        bp.Name = w[1]; bp.Version = int.Parse(w[2], CultureInfo.InvariantCulture); bp.Side = w[3] == "side"; bp.PlaneZ = PF(w[4], line); bp.FailBelowY = PF(w[5], line); bp.Size = PF(w[6], line); head = true;
                        break;
                    case "start": if (start || w.Length != 2) throw new FormatException("line " + line + ": expected exactly one 'start x,y,z'"); bp.Start = PV(w[1], line); start = true; break;
                    case "goal": if (goal || w.Length != 2) throw new FormatException("line " + line + ": expected exactly one 'goal x,y,z'"); bp.Goal = PV(w[1], line); goal = true; break;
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
                                case "return": p.Return = PB(val, line); break;
                                case "half": p.Half = PV(val, line); break;
                                case "a": p.Track.A = PV(val, line); break;
                                case "b": p.Track.B = PV(val, line); break;
                                case "period": p.PeriodSec = PF(val, line); break;
                                case "damage": p.Damage = PF(val, line); break;
                                case "who": { SensorWho who; if (!Enum.TryParse(val, true, out who) || !Enum.IsDefined(typeof(SensorWho), who)) throw new FormatException("line " + line + ": who '" + val + "' is not players, hostiles or anyone"); p.Who = who; break; }
                                case "on": p.OnSec = PF(val, line); break;
                                case "off": p.OffSec = PF(val, line); break;
                                case "hold": p.HoldSec = PF(val, line); break;
                                case "power": p.Power = PF(val, line); break;
                                case "people": p.People = int.Parse(val, CultureInfo.InvariantCulture); break;
                                case "turn": p.Turn = PV(val, line); break;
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
            if (!start || !goal) throw new FormatException("the level needs one 'start' and one 'goal'");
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

        // ------------------------------------------------------------------ 检查
        /// <summary>机关清单合不合规矩。每一条问题一句话，加进 problems；没有问题就什么都不加。Terrain 加载关卡与 Validate 用的是这同一段。</summary>
        public static void CheckMech(MechPart[] mech, int solids, SolidMover[] movers, List<string> problems)
        {
            if (mech.Length > MaxMech) problems.Add("the level has " + mech.Length + " mechanism parts; at most " + MaxMech);
            var doorOf = new Dictionary<int, int>(); var platformOf = new Dictionary<int, int>();
            for (int k = 0; k < mech.Length; k++)
            {
                var p = mech[k]; string me = "mechanism " + k + " (" + p.Kind + ")";
                if (p.Kind == MechKind.Door)
                {
                    if ((uint)p.Solid >= (uint)solids) problems.Add(me + " names solid " + p.Solid + " of " + solids);
                    else if (doorOf.ContainsKey(p.Solid)) problems.Add(me + " and mechanism " + doorOf[p.Solid] + " are both the door for solid " + p.Solid);
                    else doorOf[p.Solid] = k;
                }
                if (p.Kind == MechKind.Seesaw)
                {
                    foreach (int m2 in new[] { p.Mover, p.Mover2 })
                    {
                        if ((uint)m2 >= (uint)movers.Length) { problems.Add(me + " names mover " + m2 + " of " + movers.Length); continue; }
                        if (platformOf.ContainsKey(m2)) problems.Add(me + " and mechanism " + platformOf[m2] + " both control mover " + m2); else platformOf[m2] = k;
                        if (movers[m2].Track.PeriodTicks < 4 || movers[m2].Track.A.Y <= movers[m2].Track.B.Y) problems.Add(me + ": each end of a seesaw travels from its high point (a) down to its low point (b) and needs a travel time");
                    }
                    if (p.Mover == p.Mover2) problems.Add(me + " needs two different ends");
                }
                if (p.Kind == MechKind.Platform)
                {
                    if ((uint)p.Mover >= (uint)movers.Length) problems.Add(me + " names mover " + p.Mover + " of " + movers.Length);
                    else
                    {
                        if (platformOf.ContainsKey(p.Mover)) problems.Add(me + " and mechanism " + platformOf[p.Mover] + " both control mover " + p.Mover); else platformOf[p.Mover] = k;
                        if (p.Return && movers[p.Mover].Track.PeriodTicks <= 0) problems.Add(me + " is a go-and-return platform but its mover does not travel");
                    }
                }
                if (p.Kind == MechKind.Hazard && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f || p.Damage <= 0f)) problems.Add(me + " needs a size and a damage");
                if ((p.Kind == MechKind.Plate || p.Kind == MechKind.Switch || p.Kind == MechKind.Key || p.Kind == MechKind.Sensor || p.Kind == MechKind.Receiver) && p.Radius <= 0f) problems.Add(me + " needs a radius");
                if ((p.Kind == MechKind.Crate || p.Kind == MechKind.Mirror) && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f)) problems.Add(me + " needs a size");
                if (p.Kind == MechKind.Bounce && (p.Radius <= 0f || p.Power <= 0f)) problems.Add(me + " needs a radius and a height to bounce to");
                if (p.Kind == MechKind.Gravity && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f || p.Power == 0f || p.Power > 3f || p.Power < -3f)) problems.Add(me + " needs a size and a gravity between -3 and 3 times normal (negative: upside down), not 0");
                if (p.Kind == MechKind.Magnet && (p.Track.B - p.Pos).Len < 1f) problems.Add(me + " needs to be at least 1 m long");
                if (p.Kind == MechKind.MagnetSwitch && p.Radius <= 0f) problems.Add(me + " needs a radius");
                if (p.Kind == MechKind.Door && p.Latch && p.Inputs.Length > 0) problems.Add(me + " is a wall that blasts break, so it cannot also read other parts");
                if (p.Kind == MechKind.Swing && p.Radius < 1f) problems.Add(me + " needs a rope at least 1 m long");
                if (p.Kind == MechKind.Rail && (p.Power <= 0f || (p.Track.B - p.Pos).Len < 1f)) problems.Add(me + " needs a speed, and to be at least 1 m long");
                if (p.Kind == MechKind.Wind && (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f || p.Power <= 0f)) problems.Add(me + " needs a size and a speed");
                if (p.Kind == MechKind.Plate && (p.People < 0 || p.People > 4)) problems.Add(me + " asks for " + p.People + " people; 0 to 4");
                if (p.Kind == MechKind.Shooter && (p.PeriodSec <= 0f || p.Damage <= 0f)) problems.Add(me + " needs a firing interval and a damage");
                if (p.Kind == MechKind.Teleport && (p.Radius <= 0f || (p.Track.B - p.Pos).Len < p.Radius * 2f)) problems.Add(me + " needs a radius, and its two ends at least two radii apart");
                if (p.Kind == MechKind.Plate && (p.HoldSec < 0f || (p.HoldSec > 0f && p.Latch))) problems.Add(me + " is either a countdown plate or one that stays on, not both");
                if (p.Kind == MechKind.Timer && p.Inputs.Length == 0 && (p.OnSec <= 0f || p.OffSec <= 0f)) problems.Add(me + " reads nothing, so it cycles, and needs an on time and an off time");
                if (p.Kind == MechKind.Timer && p.Inputs.Length > 0 && p.HoldSec <= 0f) problems.Add(me + " reads other parts, so it is a delay, and needs a hold time");
                if (p.IsSensing && p.Inputs.Length > 0) problems.Add(me + " senses the world and cannot read other parts");
                if (((p.Kind == MechKind.Door && !p.Latch) || p.Kind == MechKind.Platform || p.Kind == MechKind.Relay) && p.Inputs.Length == 0) problems.Add(me + " reads no other part");
                foreach (int src in p.Inputs)
                {
                    if ((uint)src >= (uint)mech.Length) problems.Add(me + " reads part " + src + ", which does not exist");
                    else if (!mech[src].IsSource) problems.Add(me + " reads part " + src + " (" + mech[src].Kind + "), which gives no on/off");
                    else if (src >= k) problems.Add(me + " reads part " + src + ", which does not come before it (parts may only read earlier parts: no loops)");
                }
            }
        }

        /// <summary>这份蓝图合不合规矩：返回每一条问题（一句话一条）；空的就是可以用。保存、登记、定型之前都走这里。</summary>
        static float Dist3(Vec3 a, Vec3 b) { float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dy * dy + dz * dz); }

        /// <summary>点 p 离守卫 g 的岗位多远：站岗的是一个点，巡逻的是它来回走的那一段路。</summary>
        static float PostDist(LevelGuard g, Vec3 p)
        {
            if (!g.Patrols) return Dist3(g.Pos, p);
            Vec3 d = g.PatrolTo - g.Pos; float len2 = Vec3.Dot(d, d);
            if (len2 < 1e-6f) return Dist3(g.Pos, p);
            float t = Vec3.Dot(p - g.Pos, d) / len2; t = t < 0f ? 0f : t > 1f ? 1f : t;
            return Dist3(g.Pos + d * t, p);
        }

        /// <summary>what 在 p：落在星球、壳的房间里就记一条问题（见 Validate 里的说明）。</summary>
        void NotOnCurvedYet(List<string> problems, string what, Vec3 p)
        {
            int r = RoomAt(Rooms, p);
            if (r >= 0 && Rooms[r].Floor != RoomFloor.Flat)
                problems.Add(what + " is in room " + (r + 1) + ", which has a " + RoomFloors.Names[(int)Rooms[r].Floor] + " floor; for now only the start, checkpoints, goal and teleporter ends can be there (blocks and other parts on a curved floor come in the next step)");
        }

        public List<string> Validate()
        {
            var problems = new List<string>();
            if (Name.Length == 0 || Name.IndexOf(' ') >= 0) problems.Add("the level needs a name without spaces");
            if (Size < 16f || Size > MaxSize) problems.Add("the level size " + Size + " m is outside 16 to " + MaxSize);
            if (Solids.Length == 0) problems.Add("the level has no solids");
            if (Solids.Length > MaxSolids) problems.Add("the level has " + Solids.Length + " solids; at most " + MaxSolids);
            if (Movers.Length > MaxMovers) problems.Add("the level has " + Movers.Length + " movers; at most " + MaxMovers);
            if (Guards.Length > MaxGuards) problems.Add("the level has " + Guards.Length + " guards; at most " + MaxGuards);
            // 守卫追不到重生的地方（ARC-R106，用户 2026-12-12 13:29：“不应该追到重生点”）：起点、检查点都要在每个守卫的追踪距离之外
            if (Cars.Length > MaxCars) problems.Add("the level has " + Cars.Length + " cars; at most " + MaxCars);
            for (int c = 0; c < Cars.Length; c++) if (Side && Math.Abs(Cars[c].Z - PlaneZ) > 1e-3f) problems.Add("car " + c + " is not on the side-scroller's plane");
            if (Rooms.Length > MaxRooms) problems.Add("the level has " + Rooms.Length + " rooms; at most " + MaxRooms);
            for (int a = 0; a < Rooms.Length; a++)
            {
                if (Rooms[a].Half.X <= 0f || Rooms[a].Half.Y <= 0f || Rooms[a].Half.Z <= 0f) problems.Add("room " + (a + 1) + " has no size");
                if (Rooms[a].Floor != RoomFloor.Flat && Side) problems.Add("room " + (a + 1) + " has a " + RoomFloors.Names[(int)Rooms[a].Floor] + " floor; side-scroller levels only have flat rooms");
                // 房间可以放大（ARC-R145），但不能伸到关卡外面：关卡的大小有上限（Size 的检查），所以房间也就有了上限
                if (Rooms[a].Pos.X - Rooms[a].Half.X < -1e-3f || Rooms[a].Pos.X + Rooms[a].Half.X > Size + 1e-3f || (!Side && (Rooms[a].Pos.Z - Rooms[a].Half.Z < -1e-3f || Rooms[a].Pos.Z + Rooms[a].Half.Z > Size + 1e-3f))) problems.Add("room " + (a + 1) + " reaches outside the level");
                for (int b = a + 1; b < Rooms.Length; b++)
                    if (Math.Abs(Rooms[a].Pos.X - Rooms[b].Pos.X) < Rooms[a].Half.X + Rooms[b].Half.X - 1e-3f && Math.Abs(Rooms[a].Pos.Y - Rooms[b].Pos.Y) < Rooms[a].Half.Y + Rooms[b].Half.Y - 1e-3f && Math.Abs(Rooms[a].Pos.Z - Rooms[b].Pos.Z) < Rooms[a].Half.Z + Rooms[b].Half.Z - 1e-3f)
                        problems.Add("rooms " + (a + 1) + " and " + (b + 1) + " overlap");
            }
            // 星球、壳的房间（ARC-R154、R156）：重构第 2 步做到“走得进去、绕着球走、从传送装置进出”。里面暂时只能放起点、检查点、终点和传送装置的两头；
            // 方块体、别的机关、守卫、车贴着球面摆是第 3 步（R158 的弯方块）。在那之前放进去的东西会按关卡坐标算，和球面对不上，所以这里先拦下
            for (int s = 0; s < Solids.Length; s++) NotOnCurvedYet(problems, "solid " + s, Solids[s].Pos);
            for (int m = 0; m < Movers.Length; m++) NotOnCurvedYet(problems, "mover " + m, Movers[m].A);
            for (int k = 0; k < Mech.Length; k++) if (Mech[k].Kind != MechKind.Teleport) NotOnCurvedYet(problems, "mechanism " + k + " (" + Mech[k].Kind + ")", Mech[k].Pos);
            for (int g = 0; g < Guards.Length; g++) { NotOnCurvedYet(problems, "guard " + g, Guards[g].Pos); if (Guards[g].Patrols) NotOnCurvedYet(problems, "guard " + g + "'s patrol end", Guards[g].PatrolTo); }
            for (int c = 0; c < Cars.Length; c++) NotOnCurvedYet(problems, "car " + c, Cars[c]);
            for (int h = 0; h < HiddenSolids.Length; h++)
            {
                if (HiddenSolids[h] < 0 || HiddenSolids[h] >= Solids.Length) problems.Add("hidden solid " + HiddenSolids[h] + " does not exist");
                if (h > 0 && HiddenSolids[h] <= HiddenSolids[h - 1]) problems.Add("hidden solids must be listed once each, in rising order");
            }
            float leash = new InnerRules().GuardLeash;
            for (int g = 0; g < Guards.Length; g++)
            {
                if (PostDist(Guards[g], Start) <= leash) problems.Add("guard " + g + " can chase players to the start (it is " + PostDist(Guards[g], Start).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " m away; keep guards more than " + leash + " m from it)");
                for (int c = 0; c < Checkpoints.Length; c++) if (PostDist(Guards[g], Checkpoints[c]) <= leash) problems.Add("guard " + g + " can chase players to checkpoint " + c + " (keep guards more than " + leash + " m from it)");
            }
            for (int g = 0; g < Guards.Length; g++) if (Side && Guards[g].Patrols && Math.Abs(Guards[g].PatrolTo.Z - PlaneZ) > 1e-3f) problems.Add("guard " + g + "'s patrol point is not on the side-scroller's plane");
            for (int g = 0; g < Guards.Length; g++) if (Side && Math.Abs(Guards[g].Pos.Z - PlaneZ) > 1e-3f) problems.Add("guard " + g + " is not on the side-scroller's plane");
            if (Checkpoints.Length > MaxCheckpoints) problems.Add("the level has " + Checkpoints.Length + " checkpoints; at most " + MaxCheckpoints);
            for (int i = 0; i < Solids.Length; i++) if (Solids[i].Half.X <= 0f || Solids[i].Half.Y <= 0f || Solids[i].Half.Z <= 0f) problems.Add("solid " + i + " has no size");
            for (int m = 0; m < Movers.Length; m++)
            {
                if (Movers[m].Parts.Length == 0) problems.Add("mover " + m + " has no solids");
                foreach (var p in Movers[m].Parts) if (p.Half.X <= 0f || p.Half.Y <= 0f || p.Half.Z <= 0f) problems.Add("a solid of mover " + m + " has no size");
                if (Movers[m].PeriodSec < 0f) problems.Add("mover " + m + " has a negative period");
            }
            if (problems.Count > 0) return problems;   // 几何都不成立，后面的检查没有意义
            var level = BuildUnchecked(30);
            CheckMech(Mech, Solids.Length, level.Movers, problems);
            if (Movers.Length + CrateCount() > MaxMovers) problems.Add("the level has " + Movers.Length + " movers and " + CrateCount() + " crates; at most " + MaxMovers + " together");
            // 箱子：一开始要放得下（不嵌在方块体里）
            for (int k = 0; k < Mech.Length; k++)
            {
                if (Mech[k].Kind != MechKind.Crate || Mech[k].Half.X <= 0f || Mech[k].Half.Y <= 0f || Mech[k].Half.Z <= 0f) continue;
                var box = Solid.Aligned(new Vec3(Mech[k].Pos.X, Mech[k].Pos.Y + Mech[k].Half.Y, Mech[k].Pos.Z), Mech[k].Half);
                foreach (var st in level.Statics.Items) if (box.Touches(st, -Terrain.CrateSkin)) { problems.Add("mechanism " + k + " (Crate) starts inside a solid"); break; }
                if (Side && Math.Abs(Mech[k].Pos.Z - PlaneZ) > 1e-3f) problems.Add("mechanism " + k + " (Crate) is not on the side-scroller's plane");
            }
            // 起点、检查点、终点：都要站在某块静止的方块体顶面上、在失败线以上、在场地里；横版的还要在那个平面上
            var marks = new List<KeyValuePair<string, Vec3>> { new KeyValuePair<string, Vec3>("start", Start) };
            for (int k = 0; k < Checkpoints.Length; k++) marks.Add(new KeyValuePair<string, Vec3>("checkpoint " + k, Checkpoints[k]));
            marks.Add(new KeyValuePair<string, Vec3>("goal", Goal));
            var table = Rooms.Length <= MaxRooms ? RoomTable.ForLevel(Rooms, Size) : null;
            foreach (var mk in marks)
            {
                Vec3 at = mk.Value; float y;
                if (at.X < 1f || at.Z < 1f || at.X > Size - 1f || at.Z > Size - 1f) { problems.Add("the " + mk.Key + " is outside the level"); continue; }
                if (Side && Math.Abs(at.Z - PlaneZ) > 1e-3f) problems.Add("the " + mk.Key + " is not on the side-scroller's plane");
                // 星球、壳的房间里（ARC-R155 第 2 步）：地面就是那个球面。起点、检查点要站在球面上（与“站在方块体顶面上”同一个容差）；终点可以悬空，但不能钻进球面里
                var spot = table != null ? table.ToRoom(at) : new Spot(0, new Vec2(at.X, at.Z), at.Y);
                if (table != null && !table.LevelSpace(spot.Room))
                {
                    bool ok = mk.Key == "goal" ? spot.Y >= -0.05f : Math.Abs(spot.Y) <= 0.05f;
                    if (!ok) problems.Add("the " + mk.Key + " does not stand on the " + RoomFloors.Names[(int)Rooms[spot.Room - 1].Floor] + " floor of room " + spot.Room + " (it is " + spot.Y.ToString("0.00", CultureInfo.InvariantCulture) + " m above it)");
                    continue;
                }
                if (mk.Key == "goal") { if (at.Y < FailBelowY) problems.Add("the goal is below the fail line"); continue; }   // 终点可以悬空（跳起来碰到、坐升降机上去）
                if (!level.Statics.GroundBelow(at.X, at.Z, 1e4f, out y) || Math.Abs(y - at.Y) > 0.05f) problems.Add("the " + mk.Key + " does not stand on top of a solid with open sky above it");
                else if (at.Y < FailBelowY) problems.Add("the " + mk.Key + " is below the fail line");
            }
            return problems;
        }

        // ------------------------------------------------------------------ 定型
        /// <summary>定型成模拟用的关卡。不合规矩的直接报错（先 Validate，把问题拿给人看）。</summary>
        public SolidLevel Build(int tickHz)
        {
            var problems = Validate();
            if (problems.Count > 0) throw new InvalidOperationException("level blueprint '" + Name + "' is not valid: " + string.Join("; ", problems.ToArray()));
            return BuildUnchecked(tickHz);
        }

        static Solid ToSolid(BlueprintPart p) { return Solid.Turned(p.Pos, p.Half, p.Yaw, p.Pitch, p.Roll); }

        int CrateCount() { int n = 0; foreach (var p in Mech) if (p.Kind == MechKind.Crate) n++; return n; }

        SolidLevel BuildUnchecked(int tickHz)
        {
            var statics = new Solid[Solids.Length];
            for (int i = 0; i < statics.Length; i++) statics[i] = ToSolid(Solids[i]);
            // 会动的方块体：先是蓝图里写的那几组，后面每个箱子一组（箱子的位置由对局记着，不走轨迹）
            var movers = new SolidMover[Movers.Length + CrateCount()];
            for (int m = 0; m < Movers.Length; m++)
            {
                var parts = new Solid[Movers[m].Parts.Length];
                for (int i = 0; i < parts.Length; i++) parts[i] = ToSolid(Movers[m].Parts[i]);
                movers[m] = new SolidMover
                {
                    Water = Movers[m].Water,
                    Group = new SolidGroup(new SolidSet(parts), new SolidPose()),
                    Track = new SolidTrack { A = Movers[m].A, B = Movers[m].B, PeriodTicks = (int)Math.Round(Movers[m].PeriodSec * tickHz), YawDeg = Movers[m].YawDeg, YawDegPerTick = Movers[m].YawDegPerSec / tickHz },
                };
            }
            // 机关：每局一份自己的（对局里不改蓝图）；周期障碍的轨迹在这里从秒换成 tick
            var mech = new MechPart[Mech.Length];
            for (int k = 0; k < mech.Length; k++)
            {
                var p = Mech[k];
                mech[k] = new MechPart
                {
                    Kind = p.Kind, Pos = p.Pos, Radius = p.Radius, Latch = p.Latch, Solid = p.Solid, Mover = p.Mover, Mover2 = p.Mover2, Return = p.Return, Half = p.Half, Damage = p.Damage,
                    PeriodSec = p.PeriodSec, Who = p.Who, OnSec = p.OnSec, OffSec = p.OffSec, HoldSec = p.HoldSec, Inputs = (int[])p.Inputs.Clone(), All = p.All, Invert = p.Invert,
                    Turn = p.Turn, TurnOn = p.TurnOn, Power = p.Power, People = p.People,
                    Track = new SolidTrack { A = p.Track.A, B = p.Track.B, PeriodTicks = (int)Math.Round(p.PeriodSec * tickHz) },
                };
            }
            int nextMover = Movers.Length;
            for (int k = 0; k < mech.Length; k++)
            {
                if (mech[k].Kind != MechKind.Crate) continue;
                // 箱子自己的那一块：原点在底面中心
                var box = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, Math.Max(mech[k].Half.Y, 0.01f), 0f), new Vec3(Math.Max(mech[k].Half.X, 0.01f), Math.Max(mech[k].Half.Y, 0.01f), Math.Max(mech[k].Half.Z, 0.01f))) });
                movers[nextMover] = new SolidMover { Group = new SolidGroup(box, new SolidPose(mech[k].Pos, 0f)), Track = new SolidTrack { A = mech[k].Pos, B = mech[k].Pos } };
                mech[k].Mover = nextMover++;
            }
            var hiddenFlags = new bool[Solids.Length];
            foreach (int h in HiddenSolids) hiddenFlags[h] = true;
            var course = new InnerCourse { Side = Side, PlaneZ = PlaneZ, FailBelowY = FailBelowY, Start = Start, Goal = Goal, Checkpoints = (Vec3[])Checkpoints.Clone(), Guards = (LevelGuard[])Guards.Clone(), Rooms = (LevelRoom[])Rooms.Clone(), HiddenSolid = hiddenFlags, Cars = (Vec3[])Cars.Clone() };
            return new SolidLevel { Statics = new SolidSet(statics), Movers = movers, Course = course, Mech = mech.Length > 0 ? mech : null };
        }

        // ------------------------------------------------------------------ 通关录像（ARC-R18、ARC-R71、IWA-08）
        /// <summary>
        /// 把一份通关录像在这份蓝图上重放一遍：真的到了终点返回 true。模拟是确定的，所以创作者机器上通关了，这里重放也一定通关；
        /// 蓝图改过（指纹对不上）、录像走不到终点、录像太长，都返回 false，why 说明原因。保存成可以使用、分享的蓝图之前必须过这一关。
        /// </summary>
        /// <summary>试玩、通关验证用的规则集：两处是同一份（本机试玩的房间 LocalMatch 与 VerifyClear）。蓝图必须合规矩。</summary>
        public MatchRuleSet PlayRules()
        {
            return MatchRuleSet.Create(MatchRuleSet.InnerLevelPrefix + SolidLevels.Register(this), new MatchParams { Seed = 1, DynamicJoin = true });
        }

        public bool VerifyClear(LevelProof proof, out string why)
        {
            why = "";
            var problems = Validate();
            if (problems.Count > 0) { why = "the level is not valid: " + string.Join("; ", problems.ToArray()); return false; }
            if (proof == null) { why = "there is no recording"; return false; }
            if (proof.LevelHash != Hash()) { why = "the recording was made on a different version of this level"; return false; }
            var rules = PlayRules();
            if (proof.TickHz != rules.TickHz) { why = "the recording was made at " + proof.TickHz + " ticks a second, the game runs at " + rules.TickHz; return false; }
            int ticks = proof.Counts == null ? proof.Inputs.Length : proof.Counts.Length;
            if (proof.JoinTick < 0 || proof.JoinTick + ticks > MaxProofSec * rules.TickHz || proof.Inputs.Length > MaxProofSec * rules.TickHz * 3) { why = "the recording is longer than " + MaxProofSec + " s"; return false; }
            if (proof.Counts != null) { int sum = 0; foreach (byte c in proof.Counts) sum += c; if (sum != proof.Inputs.Length) { why = "the recording's rhythm does not match its inputs"; return false; } }
            if (!MatchRuleSet.IsPlayerUnit(proof.Unit)) { why = "the recording uses unit " + proof.Unit + ", which a player cannot be"; return false; }
            var sim = new Simulation(rules);
            for (int t = 0; t < proof.JoinTick; t++) sim.Step();
            int p = sim.JoinPlayer(0, proof.Unit);
            if (p < 0) { why = "the recording's player could not enter the level"; return false; }
            int next = 0;
            for (int t = 0; t < ticks; t++)
            {
                int n = proof.Counts == null ? 1 : proof.Counts[t];
                for (int k = 0; k < n; k++, next++) sim.SubmitInput(p, proof.Inputs[next], (uint)(next + 1), 0, -1f);
                sim.Step();
                if (sim.InnerClearedTick >= 0) return true;
            }
            why = "the recording ends without reaching the goal";
            return false;
        }
    }

    /// <summary>内置的关卡蓝图（都是测试用的；正式的官方关卡以后也放这里或者从文件读）。</summary>
    public static class Levels
    {
        static BlueprintPart Slab(float x0, float x1, float y0, float y1, float z, float hz)
        {
            return new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, z), Half = new Vec3((x1 - x0) * 0.5f, (y1 - y0) * 0.5f, hz) };
        }

        /// <summary>
        /// 横版的测试关（手写的，只为了试“能进去、能走完”和每一种机关，不是正式关卡）。64 米见方的场地，关卡在 z = 32 的平面上，沿 +x 走。
        /// 地板的顶面在 2 米高，掉到 0.5 米以下算失败。依次是：起点 → 一个 2.5 米宽的缺口（跳过去）→ 一根来回扫的杆（碰到扣护盾）→ 两级台阶（每级 1 米，要跳）→
        /// 检查点，旁边一个开关、一把钥匙 → 一个 8 米宽的缺口，对面停着一块板，打一下开关它才开过来（再打一下停住）→ 一扇锁着的门（带着钥匙走到跟前就开）→
        /// 一堵 1 米高的矮墙（跳过去）→ 检查点 → 一块压力板（踩过一次就一直通）→ 一段坡道上到 4.5 米高的平台 → 一扇门（压力板通了才开）→ 终点。
        /// 所有方块体在纵深方向都是 3 米厚（平面两侧各 1.5 米）；尺寸全部是占位。
        /// </summary>
        public static LevelBlueprint SideTest()
        {
            const float z = 32f, hz = 1.5f, top = 2f;
            float rampRun = 6f, rampRise = 2.5f, rampLen = (float)Math.Sqrt(rampRun * rampRun + rampRise * rampRise) * 0.5f;
            float rampDeg = (float)(Math.Atan2(rampRise, rampRun) * 180.0 / Math.PI);
            return new LevelBlueprint
            {
                Name = "side-test", Version = 3, Side = true, PlaneZ = z, FailBelowY = 0.5f, Size = 64f,
                Start = new Vec3(6f, top, z),
                Checkpoints = new[] { new Vec3(27.5f, top + 2f, z), new Vec3(45.5f, top + 2f, z) },
                Goal = new Vec3(57f, top + 2f + rampRise, z),
                Solids = new[]
                {
                    Slab(4f, 12f, 0f, top, z, hz),                 // 0 起点的地板
                    Slab(14.5f, 22f, 0f, top, z, hz),              // 1 缺口（12 到 14.5）之后
                    Slab(22f, 25f, 0f, top + 1f, z, hz),           // 2 第一级台阶
                    Slab(25f, 30f, 0f, top + 2f, z, hz),           // 3 第二级台阶，上面是第一个检查点
                    Slab(38f, 48f, 0f, top + 2f, z, hz),           // 4 大缺口（30 到 38）之后
                    Slab(42f, 43f, top + 2f, top + 3f, z, hz),     // 5 矮墙：1 米高（标准跳跃高度 1.2 米）
                    // 6 坡道：沿 +x 升高，下端接着 48 处的地板顶面，上端接着平台
                    new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(48f + rampRun * 0.5f, top + 2f + rampRise * 0.5f - 0.2f, z), Half = new Vec3(rampLen, 0.2f, hz), Roll = rampDeg },
                    Slab(54f, 60f, 0f, top + 2f + rampRise, z, hz),   // 7 终点的平台
                    Slab(55f, 55.6f, top + 2f + rampRise, top + 2f + rampRise + 3.5f, z, hz),   // 8 终点前的门：3.5 米高，跳不过去
                    Slab(40f, 40.6f, top + 2f, top + 2f + 3.5f, z, hz),                         // 9 大缺口之后锁着的门：要钥匙
                },
                Movers = new[]
                {
                    // 大缺口里的板：3 米长，顶面与两边齐平，12 秒一个来回；一开始停在对面，由开关控制
                    new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -0.2f, 0f), Half = new Vec3(1.5f, 0.2f, hz) } },
                        A = new Vec3(36.4f, top + 2f, z), B = new Vec3(31.6f, top + 2f, z), PeriodSec = 12f },
                },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Switch, Pos = new Vec3(26.5f, top + 2f + 0.8f, z), Radius = 0.6f },      // 0：第二级台阶上的开关，齐腰高。离缺口 3.5 米：近战出手会往前突进，放在缺口边上会冲下去
                    new MechPart { Kind = MechKind.Platform, Mover = 0, Inputs = new[] { 0 } },                              // 1：缺口里的板
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(46.8f, top + 2f, z), Radius = 0.8f, Latch = true }, // 2：第二个检查点后面的压力板
                    new MechPart { Kind = MechKind.Door, Solid = 8, Inputs = new[] { 2 } },                                  // 3：终点前的门
                    new MechPart { Kind = MechKind.Key, Pos = new Vec3(28.8f, top + 2f + 0.6f, z), Radius = 0.7f },          // 4：钥匙，在上板之前的台阶上
                    new MechPart { Kind = MechKind.Door, Solid = 9, Inputs = new[] { 4 } },                                  // 5：大缺口之后锁着的门
                    // 6：第一个缺口之后来回扫的一根杆：0.6 米宽、1.2 米高，3 秒一个来回，碰一下扣 60 护盾（标准护盾 300）
                    new MechPart { Kind = MechKind.Hazard, Half = new Vec3(0.3f, 0.6f, hz), Damage = 60f, PeriodSec = 3f,
                        Track = new SolidTrack { A = new Vec3(16.5f, top + 0.6f, z), B = new Vec3(20.5f, top + 0.6f, z) } },
                },
            };
        }

        /// <summary>
        /// 只给自动测试用的一小段横版：一块地板，上面一块“踩着才通”的压力板，旁边一台升降机——通了升到 3 米高停住，断了自己降回来（MechPart.Return）。
        /// </summary>
        /// <summary>
        /// 箱子与能源光束的测试关（ARC-R73、R74）。从左到右：
        ///   一只箱子、一块要一直压着才通的压力板、第一扇门——把箱子推到板上，门就一直开着，人从箱子上跳过去；
        ///   一台朝右的发射器、一面镜子（平时把光束反到天上）、一个打一下就翻的开关（让镜子转过去，把光束反到下面的接收器上）、第二扇门。
        /// 尺寸全是占位。
        /// </summary>
        /// <summary>
        /// 机关一览（用户 2026-12-12 16:57：“生成一个包含各种机关的关卡，让我试一下手感”）：一条平路，沿路每隔十来米摆一样机关，中间有检查点。
        /// 是用关卡编辑器的那一套摆出来的（所以在编辑器里打开能接着改）。全是占位的摆法，只为了挨个试手感，不是一张正式的关卡。
        /// 默认带剑进去（磁铁只吸带近战武器的人）。从左到右：
        ///   10 至 22 米  踩过就一直通的压力板 → 门
        ///   24 至 36 米  弹跳垫、上面一块台子；低重力的范围
        ///   38 至 56 米  检查点；往上吹的气流；滑轨
        ///   58 至 72 米  摆荡点；两级台阶、跷跷板
        ///   74 至 86 米  检查点；颠倒重力的范围，上面是天花板
        ///   88 至 106 米 天花板下的磁条；磁性开关 → 门（门就在开关的范围里）
        ///   108 至 124 米 检查点；尖刺、上下扫的横杆、一块挡弹丸的方块、朝左打的射击装置
        ///   125 至 150 米 检查点；两级台阶和一辆车（从台阶上走下去落在车顶上）；一个巡逻的守卫、一个隐形的守卫
        ///   158 至 190 米 检查点；缺口上三块隐形的平台；传送装置；终点
        /// </summary>
        /// <summary>
        /// 两个房间的测试关（箱庭；ARC-R142、R143）：房间 1 里有起点、一块踩过就一直通的压力板、传送装置的一头；
        /// 房间 2 里有传送装置的另一头、一扇由房间 1 那块压力板打开的门（跨房间联动）、门后面是终点。全是占位摆法。
        /// </summary>
        public static LevelBlueprint RoomsTest()
        {
            var ed = new LevelEditor { Name = "rooms-test", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named " + name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            const float top = 2f;
            foreach (float cx in new[] { 16f, 60f })
                for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", cx - 4f + 8f * i, top - 1f, 12f + 8f * j);   // 每个房间一块 16 x 16 的地面
            at("room 24x10", 16f, 6f, 16f); at("room 24x10", 60f, 6f, 16f);
            at("START", 11f, top + 0.9f, 11f);
            var plate = at("plate (stays)", 16f, top + 0.07f, 20f);
            var tp = at("teleporter", 21f, top + 0.1f, 16f);
            ed.MoveEnd(tp.Id, 55f, top, 16f);
            var door = at("door", 62f, top + 1.75f, 16f);
            at("GOAL", 65f, top + 0.9f, 16f);
            string why = ed.Connect(plate.Id, door.Id);
            if (why != null) throw new InvalidOperationException(why);
            return ed.ToBlueprint();
        }

        /// <summary>
        /// 星球、壳房间的测试关（ARC-R155 第 2 步）：三个“room 24x10”——平地（1 号）、星球（2 号）、壳（3 号），球的半径 5 米（盒子上下的半宽）。
        /// 起点在平地上；两个传送装置分别通到星球的 -X 一侧、壳底部的内壁上方。检查点在星球的 +X 一侧，终点在星球的 +Z 一侧。
        /// 编辑器摆东西还不会贴着球面吸附（第 5 步），所以星球上的检查点、终点直接写准坐标。
        /// </summary>
        public static LevelBlueprint CurvedRoomsTest()
        {
            var ed = new LevelEditor { Name = "curved-rooms", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named " + name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            const float top = 2f;
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", 12f + 8f * i, top - 1f, 12f + 8f * j);
            at("room 24x10", 16f, 6f, 16f);
            var planet = at("room 24x10", 60f, 6f, 16f); ed.NextFloor(planet.Id);                         // 星球
            var shell = at("room 24x10", 60f, 6f, 60f); ed.NextFloor(shell.Id); ed.NextFloor(shell.Id);   // 壳
            at("START", 11f, top + 0.9f, 11f);
            var toPlanet = at("teleporter", 21f, top + 0.1f, 16f); ed.MoveEnd(toPlanet.Id, 54.6f, 6f, 16f);   // 落在星球的 -X 一侧、离球面 0.4 米
            var toShell = at("teleporter", 21f, top + 0.1f, 22f); ed.MoveEnd(toShell.Id, 60f, 1.5f, 60f);      // 落在壳底部的内壁上方 0.5 米
            at("checkpoint", 65f, 6f, 16f);
            at("GOAL", 60f, 6f, 21.5f);
            var bp = ed.ToBlueprint();
            bp.Checkpoints[0] = new Vec3(65f, 6f, 16f); bp.Goal = new Vec3(60f, 6f, 21.5f);   // 星球的 +X 一侧、+Z 一侧，正好在球面上
            return bp;
        }

        public static LevelBlueprint Showcase()
        {
            const float top = 4f;   // 地板顶面
            var ed = new LevelEditor { Name = "showcase", Size = 200f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named '" + name + "'"); };
            // 放在地板上的件（脚底吸到地板顶面）；放在指定高度的件（y 是它的中心）
            Func<string, float, EditItem> onFloor = (name, x) => ed.Place(piece(name), x, top + LevelEditor.Catalogue[piece(name)].HalfY);
            Func<string, float, float, EditItem> at = (name, x, y) => ed.Place(piece(name), x, y);
            // 地板：从 6 米到 190 米，166 到 174 米留一个缺口（上面是隐形的平台）
            for (int k = 0; k <= 22; k++) if (k != 20) at("floor 8x2", 10f + 8f * k, top - 1f);
            onFloor("START", 7f);
            // 压力板 → 门
            var plate = onFloor("plate (stays)", 12f); var door = onFloor("door", 20f);
            Wire(ed, plate, door);
            // 弹跳垫、台子、低重力
            onFloor("bounce pad", 26f); at("ledge 3x0.5", 30f, 8f);
            at("low gravity", 34f, top + 3f);
            // 气流（朝上）、滑轨
            onFloor("checkpoint", 38f);
            at("wind (fan)", 43f, top + 3f);   // 目录里的气流本来就是朝上吹的
            var rail = at("rail (slide)", 47f, top + 0.2f); ed.MoveEnd(rail.Id, 55f, top + 0.2f);
            // 摆荡点、跷跷板
            at("swing point", 60f, top + 5f);
            at("block 1x1", 61.5f, top + 0.5f); at("block 2x2", 63f, top + 1f);   // 两级台阶，走上跷跷板的一头
            at("seesaw", 68f, top + 1.8f);
            // 颠倒重力，上面是天花板
            onFloor("checkpoint", 74f);
            at("gravity (upside down)", 80f, top + 3f);
            at("ledge 3x0.5", 78.5f, top + 6.25f); at("ledge 3x0.5", 81.5f, top + 6.25f);
            // 磁条、磁性开关 → 门
            var strip = at("magnet strip", 90f, top + 3.2f); ed.MoveEnd(strip.Id, 100f, top + 3.2f);
            // 磁性开关是“人在跟前才通”：门就立在它的范围里，带剑的人走过去门开着、过去了门在身后关上
            var magSwitch = at("magnet switch", 104f, top + 1.5f); var door2 = onFloor("door", 104f);
            Wire(ed, magSwitch, door2);
            // 陷阱
            onFloor("checkpoint", 108f);
            onFloor("spikes", 112f);
            var bar = at("hazard bar", 116f, top + 0.6f); ed.MoveEnd(bar.Id, 116f, top + 4f);
            at("block 1x1", 119f, top + 0.5f);                                  // 挡住弹丸：弹丸只在这块方块和装置之间飞，检查点那边打不到
            var shooter = at("shooter", 123f, top + 0.6f); for (int k = 0; k < 4; k++) ed.Rotate(shooter.Id);
            // 车、守卫
            onFloor("checkpoint", 125f);
            at("block 1x1", 126.5f, top + 0.5f); at("block 2x2", 128f, top + 1f);   // 两级台阶，从上面走下去落在车顶上
            onFloor("car (placeholder)", 130f);
            var patrol = onFloor("guard patrol (melee)", 138f); ed.MoveEnd(patrol.Id, 146f, top);
            onFloor("guard (melee, cloaked)", 149f);
            // 隐形的平台、传送装置、终点
            onFloor("checkpoint", 158f);
            at("ledge 3x0.5 (hidden)", 167.5f, top - 0.25f); at("ledge 3x0.5 (hidden)", 170.5f, top - 0.25f); at("ledge 3x0.5 (hidden)", 173.5f, top - 0.25f);
            var tele = onFloor("teleporter", 177f); ed.MoveEnd(tele.Id, 183f, top);
            onFloor("GOAL", 187f);
            var problems = ed.Problems();
            if (problems.Count > 0) throw new InvalidOperationException("the showcase level is not valid: " + string.Join("; ", problems.ToArray()));
            return ed.ToBlueprint();
        }

        /// <summary>
        /// 箱庭的第一张测试关（IW-007：“3D 箱庭，可包含多层房间、隐藏路线、跳跳乐、机关及战斗”；ARC-R14：功能设施的内部世界是箱庭）。
        /// 不锁平面：人可以前后左右走。全是占位的摆法，只为了验证“同一套方块体和机关在不锁平面的关卡里照样成立”。
        ///   底层：一整块地面（4 到 44 米见方，顶面 2 米）。起点在西北角。东南边有一个来回巡逻的守卫，守着一块踩过就一直通的压力板。
        ///   楼梯：三级台阶（每级高 1 米），上到二层。楼梯顶上是检查点。
        ///   二层（顶面 5 米，压在底层的东北角上面，下面还能走人）：西边一块楼板，尽头是一扇门（压力板开）；
        ///         门后面是一段空当，中间两块垫脚石（跳跳乐）；空当对面是东边一小块楼板，终点在上面。
        ///   隐藏路线：从楼梯顶上往东有一条隐形的走道，绕过门和空当，直接通到东边那块楼板。
        /// </summary>
        public static LevelBlueprint BoxTest()
        {
            Func<float, float, float, float, float, float, BlueprintPart> slab = (x0, x1, y0, y1, z0, z1) => new BlueprintPart
            {
                Class = PartClass.Wall, Group = -1, Pos = new Vec3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), Half = new Vec3((x1 - x0) * 0.5f, (y1 - y0) * 0.5f, (z1 - z0) * 0.5f),
            };
            const float ground = 2f, upper = 5f;
            var solids = new[]
            {
                slab(4f, 44f, 0f, ground, 4f, 44f),                 // 0 底层地面
                slab(26f, 30f, ground, 3f, 26f, 28f),               // 1 台阶 1
                slab(26f, 30f, ground, 4f, 24f, 26f),               // 2 台阶 2
                slab(26f, 30f, ground, upper, 20f, 24f),            // 3 台阶 3（楼梯顶，接着二层）
                slab(24f, 34f, upper - 0.4f, upper, 4f, 20f),       // 4 二层西边的楼板（下面净高 2.6 米）
                slab(33.7f, 34.3f, upper, upper + 3f, 4f, 20f),     // 5 门（压力板开）
                slab(35.8f, 37f, upper - 0.4f, upper, 11f, 13f),    // 6 垫脚石
                slab(38.4f, 39.6f, upper - 0.4f, upper, 11f, 13f),  // 7 垫脚石
                slab(41f, 44f, upper - 0.4f, upper, 4f, 20f),       // 8 二层东边的楼板（终点）
                slab(30f, 44f, upper - 0.4f, upper, 20f, 23f),      // 9 隐形的走道（隐藏路线）
            };
            return new LevelBlueprint
            {
                Name = "box-test", Version = 1, Side = false, PlaneZ = 0f, FailBelowY = 0.5f, Size = 48f,
                Start = new Vec3(8f, ground, 8f), Goal = new Vec3(42.5f, upper, 8f),
                Checkpoints = new[] { new Vec3(28f, upper, 22f) },
                Solids = solids, HiddenSolids = new[] { 9 },
                Guards = new[] { new LevelGuard { Pos = new Vec3(36f, ground, 38f), Patrols = true, PatrolTo = new Vec3(26f, ground, 38f) } },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(36f, ground, 32f), Radius = 1f, Latch = true },   // 0 压力板：踩过就一直通
                    new MechPart { Kind = MechKind.Door, Pos = new Vec3(34f, upper, 12f), Solid = 5, Inputs = new[] { 0 } },   // 1 二层的门
                },
            };
        }

        static void Wire(LevelEditor ed, EditItem from, EditItem to)
        {
            string why = ed.Connect(from.Id, to.Id);
            if (why != null) throw new InvalidOperationException("the showcase level could not wire " + from.Kind + " to " + to.Kind + ": " + why);
        }

        public static LevelBlueprint PuzzleTest()
        {
            const float z = 32f, top = 2f;
            return new LevelBlueprint
            {
                Name = "puzzle-test", Version = 1, Side = true, PlaneZ = z, FailBelowY = 0.5f, Size = 64f,
                Start = new Vec3(6f, top, z), Goal = new Vec3(54f, top, z),
                Checkpoints = new[] { new Vec3(24f, top, z) },
                Solids = new[]
                {
                    Slab(4f, 60f, 0f, top, z, 1.5f),
                    Slab(20f, 20.6f, top, top + 3.5f, z, 1.5f),    // 1：第一扇门
                    Slab(44f, 44.6f, top, top + 3.5f, z, 1.5f),    // 2：第二扇门
                },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Crate, Pos = new Vec3(10f, top, z), Half = new Vec3(0.5f, 0.5f, 0.5f) },
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(16f, top, z), Radius = 0.8f },
                    new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } },
                    new MechPart { Kind = MechKind.Switch, Pos = new Vec3(30f, top + 1f, z), Radius = 0.5f },
                    new MechPart { Kind = MechKind.Emitter, Pos = new Vec3(26f, top + 4.5f, z) },
                    new MechPart { Kind = MechKind.Mirror, Pos = new Vec3(38f, top + 4.5f, z), Half = new Vec3(0.7f, 0.06f, 0.7f), Turn = new Vec3(0f, 0f, 45f), TurnOn = new Vec3(0f, 0f, -45f), Inputs = new[] { 3 } },
                    new MechPart { Kind = MechKind.Receiver, Pos = new Vec3(38f, top + 0.5f, z), Radius = 0.4f },
                    new MechPart { Kind = MechKind.Door, Solid = 2, Inputs = new[] { 6 } },
                },
            };
        }

        public static LevelBlueprint LiftTest()
        {
            const float z = 32f, top = 2f;
            return new LevelBlueprint
            {
                Name = "lift-test", Version = 1, Side = true, PlaneZ = z, FailBelowY = 0.5f, Size = 64f,
                Start = new Vec3(6f, top, z), Goal = new Vec3(18f, top + 30f, z),
                Solids = new[] { Slab(4f, 20f, 0f, top, z, 1.5f) },
                Movers = new[]
                {
                    new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -0.2f, 0f), Half = new Vec3(1.5f, 0.2f, 1.5f) } },
                        A = new Vec3(21.6f, top, z), B = new Vec3(21.6f, top + 3f, z), PeriodSec = 6f },
                },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, top, z), Radius = 0.8f },
                    new MechPart { Kind = MechKind.Platform, Mover = 0, Return = true, Inputs = new[] { 0 } },
                },
            };
        }
    }
}
