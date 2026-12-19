// 产区 PvP 自动对局的“过程”（--trace）：每分钟一行，看一局是怎么僵住的（设计文档 V0.27.6 第一百三十七节）。
// 量：双方场上各有几台机器人、各自离堡垒中心最近多远、双方累计投了几舱；机器人是被谁打掉的（对方的人、对方的机器人、堡垒的武器、环境）。
using System;
using StarStaker.Sim;

sealed class Trace
{
    public readonly int[,] KilledBy = new int[2, 4];   // [被打掉的是哪一方 0 守 1 攻, 谁打的 0 人 1 机器人 2 建筑和别的 3 环境]
    public readonly int[] PodsOf = new int[2];
    int nextSec;

    public void OnEvent(Simulation s, in MatchEvent e)
    {
        var p = s.Rules.Pve;
        if (e.Type == MatchEventType.PodCalled && e.A >= 0) PodsOf[e.A == p.Attackers ? 1 : 0]++;
        if (e.Type != MatchEventType.Kill || e.B < 0 || s.E[e.B].Kind != EntityKind.Robot || s.Showdown) return;
        int side = s.E[e.B].Faction == p.Attackers ? 1 : 0;
        int by = e.A < 0 ? 3 : s.E[e.A].Kind == EntityKind.Player ? 0 : s.E[e.A].Kind == EntityKind.Robot ? 1 : 2;
        KilledBy[side, by]++;
    }

    public void Step(Simulation s)
    {
        int sec = s.MatchTick / s.Rules.TickHz;
        if (sec < nextSec) return;
        nextSec = sec + 60;
        var p = s.Rules.Pve; var c = s.Terrain.FortCentre;
        int[] n = new int[2]; float[] near = { 9999f, 9999f }; float[] man = { 9999f, 9999f };
        for (int i = 0; i < s.Count; i++)
        {
            if (!s.E[i].Alive || !s.E[i].Deployed) continue;
            int side = s.E[i].Faction == p.Attackers ? 1 : s.E[i].Faction == p.Defenders ? 0 : -1;
            if (side < 0) continue;
            float d = (s.E[i].M.Pos - c).Len;
            if (s.E[i].Kind == EntityKind.Robot) { n[side]++; near[side] = Math.Min(near[side], d); }
            else if (s.E[i].Kind == EntityKind.Player) man[side] = Math.Min(man[side], d);
        }
        Console.WriteLine(string.Format("  t={0,4}  att robots {1,3} (nearest to fort {2,4:F0}, player {3,4:F0}) pods {4,2} lost to man/robot/fort/env {5}/{6}/{7}/{8}  |  def robots {9,3} (farthest-in {10,4:F0}, player {11,4:F0}) pods {12,2} lost {13}/{14}/{15}/{16}  walls {17} fortHalf {18:F0}",
            sec, n[1], near[1], man[1], PodsOf[1], KilledBy[1, 0], KilledBy[1, 1], KilledBy[1, 2], KilledBy[1, 3],
            n[0], near[0], man[0], PodsOf[0], KilledBy[0, 0], KilledBy[0, 1], KilledBy[0, 2], KilledBy[0, 3], s.OuterWallsStanding, s.Terrain.FortHalf));
    }
}
