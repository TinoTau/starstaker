// 对局宿主：产区 PvP 的测试期入口（设计文档 V0.27.6 第九十九节）。对面是代打：真人坐在选好的一方，另一方和己方缺的席位由代打按“对手档案”
// （OpponentProfiles：主武器、肉鸽等级、一身装备、打法——和自动对局工具 P1p.ZonePvp 同一张表）补齐，双方人数一样（TPL-R80）。
// 没有真人的一方由一个代打指挥投运兵舱；有真人的一方留给真人投（和双船同一个做法）。正式的真人对真人匹配是第七步。
using System;

namespace StarStaker.Sim.Net
{
    public sealed partial class ArenaHost
    {
        /// <summary>产区 PvP：真人坐哪一方（阵营编号；-1 是不指定，按客户端握手里选的）。</summary>
        public int PvpHumanSide = -1;
        /// <summary>产区 PvP：对面代打的档案、己方代打队友的档案（null 是不补代打：真人对真人）。</summary>
        public OpponentProfile PvpFoe, PvpAlly;
        /// <summary>产区 PvP：等几个真人到齐了才补代打、开战（开战以后不能再进人，和 PvE 一样）。</summary>
        public int PvpHumans = 1;

        /// <summary>坐进席位的真人有几个（观战的、代打都不算）。</summary>
        int SeatedHumans { get { int n = 0; for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity >= 0) n++; return n; } }

        /// <summary>
        /// 还没开战、不再等没到的人（召集来的，STN-R160）：照到了的人数开战。PvE 是怪和难度按到了的人数（Simulation.StartWithThosePresent）；
        /// 坐船来打的 PvP 是不再等那几个真人，一方几个人不变，空着的位子由代打补。一个都没到就等头一个；打到一半有人走了，位子空着，不换成代打。没有这种阶段的（关卡）什么都不做。
        /// </summary>
        public void StartWithThosePresent()
        {
            if (!Rules.Pve.Pvp) { Sim.StartWithThosePresent(); return; }
            if (Sim.Phase == PvePhase.None) PvpHumans = SeatedHumans;
        }

        /// <summary>产区 PvP：一方没有真人时替他们投运兵舱的代打指挥（开局、再来一局都接上）。</summary>
        void AddPvpCommanders()
        {
            if (!Rules.Pve.Pvp) return;
            foreach (int f in new[] { Rules.Pve.Defenders, Rules.Pve.Attackers })
            {
                int side = f;
                AddController(new BotCommander(-1, Sim.Terrain.FortCentre) { Enabled = () => !HumanOn(side) }, f);
            }
        }

        /// <summary>产区 PvP 里一方现在有几个人在场（真人和代打都算）。</summary>
        int PvpSeated(int faction)
        {
            int n = 0;
            for (int q = 0; q < Sim.SlotEntity.Length; q++) { int e = Sim.SlotEntity[q]; if (Sim.E[e].Deployed && Sim.E[e].Faction == faction) n++; }
            return n;
        }

        /// <summary>
        /// 产区 PvP 的代打：真人到齐（PvpHumans 个）以后，把双方都补到每方 Party 个人，随即开战。对面的照 PvpFoe 那一档穿戴、打法，己方的照 PvpAlly。
        /// </summary>
        void MaintainPvpBots()
        {
            if (PvpFoe == null || Sim.Ended) return;
            if (SeatedHumans < Math.Max(1, PvpHumans)) return;
            int need = Math.Max(1, Rules.Pve.Party);
            foreach (int f in new[] { Rules.Pve.Defenders, Rules.Pve.Attackers })
            {
                var profile = f == PvpHumanSide ? (PvpAlly ?? PvpFoe) : PvpFoe;
                for (int have = PvpSeated(f); have < need; have++)
                {
                    int unit = BotUnits[have % BotUnits.Length];
                    int e = Sim.JoinPlayer(f, unit);
                    if (e < 0) break;
                    OpponentProfiles.Dress(Sim, e, profile, unit, new Rng(Rules.Seed * 31 + e * 7919 + 17));
                    Sim.MarkBot(e);
                    controllers.Add(new Ctl { Seat = e, Brain = new BotIndividual(e, profile.Style(botDiff), 7919 * (e + 1) + Sim.Tick), View = new WorldView(Sim, f) });
                }
            }
        }
    }
}
