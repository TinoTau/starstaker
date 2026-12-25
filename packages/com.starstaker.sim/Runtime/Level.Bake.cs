// 关卡蓝图的定型、通关录像（2026-12-14 原样拆出：代码文件不超过 500 行）。成员：Build、ToSolid、CrateCount、BuildUnchecked、PlayRules、VerifyClear
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    public sealed partial class LevelBlueprint
    {
        // ------------------------------------------------------------------ 定型
        /// <summary>定型成模拟用的关卡。不合规矩的直接报错（先 Validate，把问题拿给人看）。</summary>
        public SolidLevel Build(int tickHz)
        {
            var problems = Validate();
            if (problems.Count > 0) throw new InvalidOperationException("level blueprint '" + Name + "' is not valid: " + string.Join("; ", problems.ToArray()));
            return BuildUnchecked(tickHz);
        }

        int CrateCount() { int n = 0; foreach (var p in Mech) if (p.Kind == MechKind.Crate) n++; return n; }

        SolidLevel BuildUnchecked(int tickHz)
        {
            // 星球、壳房间里的方块体换成跟着球面弯的方块（ARC-R156、R158），不进关卡坐标里的那一组；其余的按原来的次序，
            // 机关、隐形标记里写的方块体序号跟着换成新的序号（弯的方块不能是门、隐形的：Validate 不让）
            var table = RoomTable.ForLevel(Rooms, Size);
            var flat = new System.Collections.Generic.List<Solid>(); var curved = new System.Collections.Generic.List<CurvedPart>();
            var index = new int[Solids.Length]; var curvedIndex = new int[Solids.Length];
            for (int i = 0; i < Solids.Length; i++)
            {
                int room = table.RoomOfPoint(Solids[i].Pos);
                if (table.LevelSpace(room)) { index[i] = flat.Count; flat.Add(Solid.Of(Solids[i])); continue; }
                index[i] = -1; curvedIndex[i] = curved.Count;
                curved.Add(new CurvedPart { Room = room, Box = CurvedPart.Bend(table, room, Solids[i]) });
            }
            var statics = flat.ToArray();
            // 会动的方块体：先是蓝图里写的那几组，后面每个箱子一组（箱子的位置由对局记着，不走轨迹）
            var movers = new SolidMover[Movers.Length + CrateCount()];
            var curvedMovers = new System.Collections.Generic.List<CurvedMover>();
            var seesawCentre = new System.Collections.Generic.Dictionary<int, Vec3>();   // 跷跷板的板：锚点是跷跷板的中心
            foreach (var p in Mech) if (p.Kind == MechKind.Seesaw) { seesawCentre[p.Mover] = p.Pos; seesawCentre[p.Mover2] = p.Pos; }
            for (int m = 0; m < Movers.Length; m++)
            {
                int mroom = Movers[m].Parts.Length > 0 ? table.RoomOfPoint(Movers[m].A + Movers[m].Parts[0].Pos) : 0;
                bool bent = !table.LevelSpace(mroom);
                if (bent)
                {
                    // 球面房间里的：形状另记，这一组在关卡坐标里是空的（ARC-R166）
                    Vec3 anchorA = Movers[m].A + Movers[m].Parts[0].Pos, anchorB = Movers[m].B + Movers[m].Parts[0].Pos, centre;
                    if (seesawCentre.TryGetValue(m, out centre)) { anchorA = centre; anchorB = centre; }
                    curvedMovers.Add(CurvedMover.Make(table, mroom, m, Movers[m], anchorA, anchorB));
                }
                var parts = new Solid[bent ? 0 : Movers[m].Parts.Length];
                for (int i = 0; i < parts.Length; i++) parts[i] = Solid.Of(Movers[m].Parts[i]);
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
                    Kind = p.Kind, Pos = p.Pos, Radius = p.Radius, Latch = p.Latch, Solid = p.Solid >= 0 && p.Solid < index.Length ? index[p.Solid] : p.Solid, Mover = p.Mover,
                    Curved = p.Kind == MechKind.Door && p.Solid >= 0 && p.Solid < index.Length && index[p.Solid] < 0 ? curvedIndex[p.Solid] : -1, Mover2 = p.Mover2, Weapon = p.Weapon, Return = p.Return, Half = p.Half,
                    PeriodSec = p.PeriodSec, Who = p.Who, OnSec = p.OnSec, OffSec = p.OffSec, HoldSec = p.HoldSec, Inputs = (int[])p.Inputs.Clone(), All = p.All, Invert = p.Invert,
                    Turn = p.Turn, TurnOn = p.TurnOn, Face = p.Face, Power = p.Power, People = p.People,
                    Track = new SolidTrack { A = p.Track.A, B = p.Track.B, PeriodTicks = (int)Math.Round(p.PeriodSec * tickHz) },
                };
            }
            int nextMover = Movers.Length;
            for (int k = 0; k < mech.Length; k++)
            {
                if (mech[k].Kind != MechKind.Crate) continue;
                // 箱子自己的那一块：原点在底面中心
                var box = new SolidSet(new[] { Solid.Aligned(new Vec3(0f, Math.Max(mech[k].Half.Y, 0.01f), 0f), new Vec3(Math.Max(mech[k].Half.X, 0.01f), Math.Max(mech[k].Half.Y, 0.01f), Math.Max(mech[k].Half.Z, 0.01f))) });
                if (!table.LevelSpace(table.RoomOfPoint(mech[k].Pos))) box = new SolidSet(new Solid[0]);   // 球面房间里的箱子：形状是一块弯方块（Terrain.CrateBox），关卡坐标里没有
                movers[nextMover] = new SolidMover { Group = new SolidGroup(box, new SolidPose(mech[k].Pos, 0f)), Track = new SolidTrack { A = mech[k].Pos, B = mech[k].Pos } };
                mech[k].Mover = nextMover++;
            }
            var hiddenFlags = new bool[statics.Length];
            foreach (int h in HiddenSolids) hiddenFlags[index[h]] = true;
            var course = new InnerCourse { Side = Side, PlaneZ = PlaneZ, FailBelowY = FailBelowY, Start = Start, Goal = Goal, HasGoalZone = HasGoalZone, GoalZoneFace = GoalZoneFace, GoalZonePos = GoalZonePos, GoalZoneHalf = GoalZoneHalf, Checkpoints = (Vec3[])Checkpoints.Clone(), Guards = (LevelGuard[])Guards.Clone(), Rooms = (LevelRoom[])Rooms.Clone(), HiddenSolid = hiddenFlags, Cars = (Vec3[])Cars.Clone() };
            return new SolidLevel { Statics = new SolidSet(statics), Movers = movers, Course = course, Mech = mech.Length > 0 ? mech : null, Curved = curved.ToArray(), CurvedMovers = curvedMovers.ToArray() };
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

        public bool VerifyClear(LevelProof proof, out string why) { float sec; return VerifyClear(proof, out sec, out why); }
        /// <summary>同上；sec：从进场到碰到终点用了几秒（和对局里报的通关用时同一个算法，Inner.cs）。</summary>
        public bool VerifyClear(LevelProof proof, out float sec, out string why)
        {
            why = ""; sec = -1f;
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
                if (sim.InnerClearedTick >= 0) { sec = sim.InnerSec(p); return true; }
            }
            why = "the recording ends without reaching the goal";
            return false;
        }
    }
}
