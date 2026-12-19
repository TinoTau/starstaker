// 产区 PvP 里每一方带进来的自有机器人（永久、强化；TPL-R85、R88、R98、R101；设计文档 V0.27.6 第一百一十六节）。
// 名单（SetRoster）在开战前交进来，一方 Pods.TotalUnits 个位置：第 k 个运兵舱投的是第 k×PodSize 到 (k+1)×PodSize-1 个位置，位置空着（null）的是临时机器人。
// 玩家开局前把仓库里一堆一堆的机器人拖进 10 个运兵舱（TPL-R104），就是在填这张表。
//   强化   每台各自一份：四项属性、一个 3 级肉鸽维度、一种玩家的主武器（单位是 RobotForge.UnitName 那一个）。没强化的永久机器人和临时的一样。
//   修理包 被打掉时身上还有修理包：用掉它，原地修 RobotForge.ReviveSec 秒——这段时间不动、不出手、不受伤害、照样挡路挡子弹（掩体），修完满血
//          （TPL-R88“原地满血复活”；TPL-R108：这是用修理包复活，和玩家下的“维修”指令是两回事）。
//   决战   临时机器人报废；在场的自有机器人变成打不坏的掩体，到打完为止（GDD-06-R011）。
// 打完以后服务器按 RosterKitsUsed、RosterOut 扣修理包、收回使用资格（EstateStore.SettleRobots）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        ForgedRobot[][] roster; int[][] rosterKitsUsed; bool[][] rosterOut;
        int[] kitsLeft, coverUntil;   // 按实体：身上还有几个修理包；当掩体当到哪一步（0 不是掩体；int.MaxValue 到打完）
        Vec2[] coverAt;               // 当掩体时钉在哪（别的机器人挤它也不挪）

        /// <summary>这一方带进来的名单（没有是空表）。</summary>
        public ForgedRobot[] RosterOf(int faction) { return roster != null && roster[faction] != null ? roster[faction] : new ForgedRobot[0]; }
        public int RosterKitsUsed(int faction, int index) { return rosterKitsUsed[faction][index]; }
        public bool RosterOut(int faction, int index) { return rosterOut[faction][index]; }
        /// <summary>实体 e 正在当掩体（用了修理包、修理中，或者决战里的自有机器人）：不动、不出手、不受伤害。</summary>
        public bool Covering(int e) { return coverUntil != null && coverUntil[e] > Tick; }
        /// <summary>实体 e 身上还有几个修理包（不是名单里的机器人是 0）。</summary>
        public int KitsLeft(int e) { return kitsLeft != null ? kitsLeft[e] : 0; }

        /// <summary>交名单：只有产区 PvP、只能在这一方投第一个运兵舱以前。不合规矩的（没有这种兵、强化读不了、修理包超数、没有使用资格、超过额度）报错。</summary>
        public void SetRoster(int faction, ForgedRobot[] robots)
        {
            if (!Rules.Pve.Pvp) throw new InvalidOperationException("only a zone PvP match takes a robot roster");
            if (Pods[faction].PodsUsed > 0) throw new InvalidOperationException("the roster must be set before the first pod is called");
            if (robots.Length > Rules.Pods.TotalUnits) throw new ArgumentException("a side brings at most " + Rules.Pods.TotalUnits + " robots, not " + robots.Length);
            foreach (var r in robots)
            {
                if (r == null) continue;   // 空位：这个位置投下来的是临时机器人（一舱里可以只放几台自己的，TPL-R104）
                if (Rules.UnitNamed(RobotForge.UnitName(r)) < 0) throw new ArgumentException("robot " + r.Id + ": this match has no unit '" + RobotForge.UnitName(r) + "'");
                RobotForge.ParseEnhance(r.Enhance);
                if (r.Enhanced && (r.Rog < 0 || r.Rog >= Rog.Dims)) throw new ArgumentException("robot " + r.Id + ": rogue dimension " + r.Rog);
                if (r.Kits < 0 || r.Kits > RobotForge.MaxKits) throw new ArgumentException("robot " + r.Id + " carries " + r.Kits + " repair kits; the most is " + RobotForge.MaxKits);
                if (!r.Usable) throw new ArgumentException("robot " + r.Id + " needs a repair before it can be used again");
            }
            if (roster == null) { roster = new ForgedRobot[Pods.Length][]; rosterKitsUsed = new int[Pods.Length][]; rosterOut = new bool[Pods.Length][]; kitsLeft = new int[E.Length]; coverUntil = new int[E.Length]; coverAt = new Vec2[E.Length]; }
            roster[faction] = robots; rosterKitsUsed[faction] = new int[robots.Length]; rosterOut[faction] = new bool[robots.Length];
        }

        /// <summary>实体 e 是名单里的第几台；不是名单里的（临时机器人、别的单位）是 -1。</summary>
        int RosterIndex(int e)
        {
            if (roster == null || E[e].Kind != EntityKind.Robot) return -1;
            int f = E[e].Faction; if (f < 0 || f >= roster.Length || roster[f] == null) return -1;
            int j = e - Pods[f].First;
            return j >= 0 && j < roster[f].Length && roster[f][j] != null ? j : -1;
        }

        Rng tempWeaponRng;

        /// <summary>
        /// 运兵舱里的 e（CallPod 里，紧跟在 EnhanceRobot 后面）：轮到名单里的一台，就换成它的主武器、强化、肉鸽维度、修理包；
        /// 不是名单里的是临时机器人——随机一种主武器（TPL-R105“临时机器人是随机武器”；用自己的随机数，不打乱别处的序列）。只有产区 PvP 的规则集有这些单位。
        /// </summary>
        void EquipRoster(int e)
        {
            int j = RosterIndex(e);
            if (j < 0)
            {
                if (!Rules.Pve.Pvp) return;
                if (tempWeaponRng == null) tempWeaponRng = new Rng(Rules.Seed ^ 0x54454D50);
                E[e].Unit = (short)Rules.UnitNamed(RobotForge.UnitFor(RobotForge.RollWeapon(tempWeaponRng)));
                if (kitsLeft != null) kitsLeft[e] = 0;
                return;
            }
            var r = roster[E[e].Faction][j];
            E[e].Unit = (short)Rules.UnitNamed(RobotForge.UnitName(r));
            if (robotEnhance == null) robotEnhance = new byte[E.Length][];
            byte[] row = null;
            if (r.Enhanced) { int[] p = RobotForge.ParseEnhance(r.Enhance); row = new byte[p.Length]; for (int a = 0; a < p.Length; a++) row[a] = (byte)p[a]; }
            robotEnhance[e] = row; robotRog[e] = (byte)(r.Enhanced ? r.Rog + 1 : 0);
            kitsLeft[e] = r.Kits;
        }

        /// <summary>名单里的机器人护盾归零（Die 的开头）：有修理包就用一个、原地当掩体修起来，返回 true（没死）；没有就记下它退出本局，照常死。</summary>
        bool KitRevive(int target)
        {
            int j = RosterIndex(target); if (j < 0) return false;
            int f = E[target].Faction;
            if (kitsLeft[target] <= 0 || MatchOver) { rosterOut[f][j] = true; return false; }
            kitsLeft[target]--; rosterKitsUsed[f][j]++;
            E[target].Shield = 1f; E[target].M.Vel = new Vec2(0, 0); E[target].Target = -1;
            coverUntil[target] = Tick + Ticks(RobotForge.ReviveSec); coverAt[target] = E[target].M.Pos;
            Emit(MatchEventType.RobotRepair, target, kitsLeft[target], E[target].M.Pos);
            return true;
        }

        /// <summary>每一步：当掩体的钉在原地；用修理包修好了的满血、不再是掩体。</summary>
        void StepRoster()
        {
            if (roster == null) return;
            for (int f = 0; f < roster.Length; f++)
            {
                if (roster[f] == null) continue;
                for (int j = 0; j < roster[f].Length; j++)
                {
                    int e = Pods[f].First + j;
                    if (coverUntil[e] == 0) continue;
                    if (coverUntil[e] > Tick) { E[e].M.Pos = coverAt[e]; E[e].M.Vel = new Vec2(0, 0); if (coverUntil[e] != int.MaxValue) E[e].Shield = 1f; continue; }   // 钉在原地；修理中护盾不自己涨，修完一下给满
                    coverUntil[e] = 0;
                    if (E[e].Alive) E[e].Shield = MaxShieldOf(e);
                }
            }
        }

        /// <summary>进决战：在场的自有机器人变成打不坏的掩体（在 ShowdownRobots 把机器人都报废之前调，它们挨不到那一下）。</summary>
        void ShowdownRoster()
        {
            if (roster == null) return;
            for (int f = 0; f < roster.Length; f++)
                for (int j = 0; roster[f] != null && j < roster[f].Length; j++)
                {
                    int e = Pods[f].First + j;
                    if (roster[f][j] != null && E[e].Alive && E[e].Deployed) { coverUntil[e] = int.MaxValue; coverAt[e] = E[e].M.Pos; E[e].M.Vel = new Vec2(0, 0); E[e].Target = -1; }
                }
        }
    }
}
