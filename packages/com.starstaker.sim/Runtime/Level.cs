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
    }

    /// <summary>一份通关录像（IWA-08）：创作者用的主武器种类、模拟的帧率、每个 tick 的输入。LevelHash 指明它是在哪一份蓝图上通关的。</summary>
    public sealed class LevelProof
    {
        public ulong LevelHash; public int Unit, TickHz;
        public InputCmd[] Inputs = new InputCmd[0];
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
            sb.Append("goal ").Append(V(Goal)).Append('\n');
            foreach (var p in Solids) PartText(sb, "solid", p);
            foreach (var m in Movers)
            {
                sb.Append("mover ").Append(V(m.A)).Append(' ').Append(V(m.B)).Append(' ').Append(F(m.PeriodSec)).Append(' ').Append(F(m.YawDeg)).Append(' ').Append(F(m.YawDegPerSec)).Append('\n');
                foreach (var p in m.Parts) PartText(sb, "msolid", p);
            }
            foreach (var p in Mech)
            {
                sb.Append("mech ").Append(p.Kind.ToString().ToLowerInvariant());
                sb.Append(" pos=").Append(V(p.Pos)).Append(" radius=").Append(F(p.Radius)).Append(" latch=").Append(B(p.Latch));
                sb.Append(" solid=").Append(p.Solid.ToString(CultureInfo.InvariantCulture)).Append(" mover=").Append(p.Mover.ToString(CultureInfo.InvariantCulture)).Append(" return=").Append(B(p.Return));
                sb.Append(" half=").Append(V(p.Half)).Append(" a=").Append(V(p.Track.A)).Append(" b=").Append(V(p.Track.B)).Append(" period=").Append(F(p.PeriodSec)).Append(" damage=").Append(F(p.Damage));
                sb.Append(" who=").Append(p.Who.ToString().ToLowerInvariant()).Append(" on=").Append(F(p.OnSec)).Append(" off=").Append(F(p.OffSec)).Append(" hold=").Append(F(p.HoldSec));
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
            var solids = new List<BlueprintPart>(); var movers = new List<LevelMover>(); var mparts = new List<BlueprintPart>(); var cps = new List<Vec3>(); var mech = new List<MechPart>();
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
                    case "checkpoint": if (w.Length != 2) throw new FormatException("line " + line + ": expected 'checkpoint x,y,z'"); cps.Add(PV(w[1], line)); break;
                    case "solid": closeMover(); if (movers.Count > 0) throw new FormatException("line " + line + ": 'solid' lines come before the movers"); solids.Add(PPart(w, line)); break;
                    case "mover":
                        closeMover();
                        if (w.Length != 6) throw new FormatException("line " + line + ": a mover needs a, b, period, yaw and yaw rate");
                        movers.Add(new LevelMover { A = PV(w[1], line), B = PV(w[2], line), PeriodSec = PF(w[3], line), YawDeg = PF(w[4], line), YawDegPerSec = PF(w[5], line) });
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
            bp.Solids = solids.ToArray(); bp.Movers = movers.ToArray(); bp.Checkpoints = cps.ToArray(); bp.Mech = mech.ToArray();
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
                if ((p.Kind == MechKind.Plate || p.Kind == MechKind.Switch || p.Kind == MechKind.Key || p.Kind == MechKind.Sensor) && p.Radius <= 0f) problems.Add(me + " needs a radius");
                if (p.Kind == MechKind.Timer && p.Inputs.Length == 0 && (p.OnSec <= 0f || p.OffSec <= 0f)) problems.Add(me + " reads nothing, so it cycles, and needs an on time and an off time");
                if (p.Kind == MechKind.Timer && p.Inputs.Length > 0 && p.HoldSec <= 0f) problems.Add(me + " reads other parts, so it is a delay, and needs a hold time");
                if (p.IsSensing && p.Inputs.Length > 0) problems.Add(me + " senses the world and cannot read other parts");
                if ((p.Kind == MechKind.Door || p.Kind == MechKind.Platform || p.Kind == MechKind.Relay) && p.Inputs.Length == 0) problems.Add(me + " reads no other part");
                foreach (int src in p.Inputs)
                {
                    if ((uint)src >= (uint)mech.Length) problems.Add(me + " reads part " + src + ", which does not exist");
                    else if (!mech[src].IsSource) problems.Add(me + " reads part " + src + " (" + mech[src].Kind + "), which gives no on/off");
                    else if (src >= k) problems.Add(me + " reads part " + src + ", which does not come before it (parts may only read earlier parts: no loops)");
                }
            }
        }

        /// <summary>这份蓝图合不合规矩：返回每一条问题（一句话一条）；空的就是可以用。保存、登记、定型之前都走这里。</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (Name.Length == 0 || Name.IndexOf(' ') >= 0) problems.Add("the level needs a name without spaces");
            if (Size < 16f || Size > 512f) problems.Add("the level size " + Size + " m is outside 16 to 512");
            if (Solids.Length == 0) problems.Add("the level has no solids");
            if (Solids.Length > MaxSolids) problems.Add("the level has " + Solids.Length + " solids; at most " + MaxSolids);
            if (Movers.Length > MaxMovers) problems.Add("the level has " + Movers.Length + " movers; at most " + MaxMovers);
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
            // 起点、检查点、终点：都要站在某块静止的方块体顶面上、在失败线以上、在场地里；横版的还要在那个平面上
            var marks = new List<KeyValuePair<string, Vec3>> { new KeyValuePair<string, Vec3>("start", Start) };
            for (int k = 0; k < Checkpoints.Length; k++) marks.Add(new KeyValuePair<string, Vec3>("checkpoint " + k, Checkpoints[k]));
            marks.Add(new KeyValuePair<string, Vec3>("goal", Goal));
            foreach (var mk in marks)
            {
                Vec3 at = mk.Value; float y;
                if (at.X < 1f || at.Z < 1f || at.X > Size - 1f || at.Z > Size - 1f) { problems.Add("the " + mk.Key + " is outside the level"); continue; }
                if (Side && Math.Abs(at.Z - PlaneZ) > 1e-3f) problems.Add("the " + mk.Key + " is not on the side-scroller's plane");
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

        SolidLevel BuildUnchecked(int tickHz)
        {
            var statics = new Solid[Solids.Length];
            for (int i = 0; i < statics.Length; i++) statics[i] = ToSolid(Solids[i]);
            var movers = new SolidMover[Movers.Length];
            for (int m = 0; m < movers.Length; m++)
            {
                var parts = new Solid[Movers[m].Parts.Length];
                for (int i = 0; i < parts.Length; i++) parts[i] = ToSolid(Movers[m].Parts[i]);
                movers[m] = new SolidMover
                {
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
                    Kind = p.Kind, Pos = p.Pos, Radius = p.Radius, Latch = p.Latch, Solid = p.Solid, Mover = p.Mover, Return = p.Return, Half = p.Half, Damage = p.Damage,
                    PeriodSec = p.PeriodSec, Who = p.Who, OnSec = p.OnSec, OffSec = p.OffSec, HoldSec = p.HoldSec, Inputs = (int[])p.Inputs.Clone(), All = p.All, Invert = p.Invert,
                    Track = new SolidTrack { A = p.Track.A, B = p.Track.B, PeriodTicks = (int)Math.Round(p.PeriodSec * tickHz) },
                };
            }
            var course = new InnerCourse { Side = Side, PlaneZ = PlaneZ, FailBelowY = FailBelowY, Start = Start, Goal = Goal, Checkpoints = (Vec3[])Checkpoints.Clone() };
            return new SolidLevel { Statics = new SolidSet(statics), Movers = movers, Course = course, Mech = mech.Length > 0 ? mech : null };
        }

        // ------------------------------------------------------------------ 通关录像（ARC-R18、ARC-R71、IWA-08）
        /// <summary>
        /// 把一份通关录像在这份蓝图上重放一遍：真的到了终点返回 true。模拟是确定的，所以创作者机器上通关了，这里重放也一定通关；
        /// 蓝图改过（指纹对不上）、录像走不到终点、录像太长，都返回 false，why 说明原因。保存成可以使用、分享的蓝图之前必须过这一关。
        /// </summary>
        public bool VerifyClear(LevelProof proof, out string why)
        {
            why = "";
            var problems = Validate();
            if (problems.Count > 0) { why = "the level is not valid: " + string.Join("; ", problems.ToArray()); return false; }
            if (proof == null) { why = "there is no recording"; return false; }
            if (proof.LevelHash != Hash()) { why = "the recording was made on a different version of this level"; return false; }
            var rules = MatchRuleSet.Create("inner-side-test", new MatchParams { Seed = 1, DynamicJoin = true });
            if (proof.TickHz != rules.TickHz) { why = "the recording was made at " + proof.TickHz + " ticks a second, the game runs at " + rules.TickHz; return false; }
            if (proof.Inputs.Length > MaxProofSec * rules.TickHz) { why = "the recording is longer than " + MaxProofSec + " s"; return false; }
            if (!MatchRuleSet.IsPlayerUnit(proof.Unit)) { why = "the recording uses unit " + proof.Unit + ", which a player cannot be"; return false; }
            rules.SolidLevel = SolidLevels.Register(this); rules.ArenaSize = Size;
            var sim = new Simulation(rules);
            int p = sim.JoinPlayer(0, proof.Unit);
            if (p < 0) { why = "the recording's player could not enter the level"; return false; }
            for (int t = 0; t < proof.Inputs.Length; t++)
            {
                sim.SubmitInput(p, proof.Inputs[t], (uint)(t + 1), 0, -1f);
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
