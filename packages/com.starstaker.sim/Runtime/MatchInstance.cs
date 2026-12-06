// 对局实例（TDD-05 B1）：一场对局的模拟、连接、控制器与事件流。与进程内其他实例互不共享状态。
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace StarStaker.Sim
{
    public enum InstanceKind : byte { Match = 0, Hub = 1, PersistentZone = 2 } // P0b 只实现 Match

    public enum ConnectionRole : byte { Participant = 0, Spectator = 1 } // TDD-05 A9

    public sealed class Connection
    {
        public ConnectionRole Role;
        public int Faction;  // 观战者为 -1
        public int Entity;   // 观战者为 -1
        public long BytesSent;
        public int Snapshots;
    }

    /// <summary>
    /// 快照序列化。每个实体 8 字节，每发弹道 5 字节，不做增量压缩，
    /// 因此量出来的是带宽的上限。迷雾中未获知的敌方状态不写入（GDD-01-R013.1）。
    /// </summary>
    public static class SnapshotWriter
    {
        public static int Write(Simulation s, Connection c, byte[] buf)
        {
            int o = 0;
            buf[o++] = (byte)s.Tick; buf[o++] = (byte)(s.Tick >> 8); buf[o++] = (byte)(s.Tick >> 16); buf[o++] = (byte)(s.Tick >> 24);
            int countAt = o; o += 2;
            int n = 0;
            float q = 65535f / s.Rules.ArenaSize;
            bool[] vis = c.Role == ConnectionRole.Spectator ? null : s.Vis[c.Faction];
            for (int i = 0; i < s.Count; i++)
            {
                if (!s.E[i].Alive || !s.E[i].Deployed) continue;
                if (vis != null && !vis[i]) continue;
                ushort x = (ushort)(s.E[i].Pos.X * q), z = (ushort)(s.E[i].Pos.Z * q);
                buf[o++] = (byte)i; buf[o++] = (byte)(i >> 8);
                buf[o++] = (byte)x; buf[o++] = (byte)(x >> 8);
                buf[o++] = (byte)z; buf[o++] = (byte)(z >> 8);
                buf[o++] = (byte)(int)((s.E[i].Facing + 3.14159274f) * (255f / 6.28318548f));
                buf[o++] = (byte)(int)(255f * s.E[i].Shield / s.Rules.Units[s.E[i].Unit].MaxShield);
                n++;
            }
            buf[countAt] = (byte)n; buf[countAt + 1] = (byte)(n >> 8);

            int pAt = o; o += 2;
            int pn = 0;
            Vec2 center = c.Entity >= 0 ? s.E[c.Entity].Pos : new Vec2(0, 0);
            const float projRange2 = 60f * 60f;
            for (int p = 0; p < s.ProjCount; p++)
            {
                if (c.Entity >= 0 && Vec2.DistSq(s.Proj[p].Pos, center) > projRange2) continue;
                ushort x = (ushort)(s.Proj[p].Pos.X * q), z = (ushort)(s.Proj[p].Pos.Z * q);
                buf[o++] = (byte)x; buf[o++] = (byte)(x >> 8);
                buf[o++] = (byte)z; buf[o++] = (byte)(z >> 8);
                buf[o++] = (byte)s.Proj[p].Weapon;
                pn++;
            }
            buf[pAt] = (byte)pn; buf[pAt + 1] = (byte)(pn >> 8);
            return o;
        }

        public static int MaxSize(Simulation s) { return 8 + s.Count * 8 + 65536 * 5; }
    }

    /// <summary>事件流的默认消费者：按类型计数，并保留最近的事件（供计分牌、回放等读取）。</summary>
    public sealed class EventLog : IEventSink
    {
        public readonly int[] CountByType = new int[16];
        public readonly List<MatchEvent> Recent = new List<MatchEvent>(1024);
        public int Capacity = 4096;
        public void OnEvent(in MatchEvent e)
        {
            CountByType[(int)e.Type]++;
            if (Recent.Count >= Capacity) Recent.RemoveRange(0, Capacity / 2);
            Recent.Add(e);
        }
    }

    public sealed class MatchInstance
    {
        public readonly InstanceKind Kind = InstanceKind.Match;
        public readonly Simulation Sim;
        public readonly List<Connection> Connections = new List<Connection>();
        public readonly List<IController> Controllers = new List<IController>();
        readonly List<WorldView> controllerViews = new List<WorldView>();
        public readonly EventLog Log = new EventLog();
        readonly byte[] snapBuf;
        public long TicksAi, TicksSim, TicksSnapshot; // Stopwatch 计数

        public MatchInstance(MatchRuleSet rules)
        {
            Sim = new Simulation(rules);
            Sim.Events = Log;
            snapBuf = new byte[SnapshotWriter.MaxSize(Sim)];
        }

        public void AddController(IController c, int faction)
        {
            Controllers.Add(c);
            controllerViews.Add(new WorldView(Sim, faction));
        }

        /// <summary>给每个玩家角色接一个连接和一个机器人玩家，给有运兵舱的阵营接一个指挥。用于压测。</summary>
        public void FillWithBots(BotDifficulty diff, int spectators)
        {
            var r = Sim.Rules;
            for (int i = 0; i < Sim.Count; i++)
            {
                if (Sim.E[i].Kind != EntityKind.Player) continue;
                Connections.Add(new Connection { Role = ConnectionRole.Participant, Faction = Sim.E[i].Faction, Entity = i });
                AddController(new BotIndividual(i, diff, r.Seed * 31 + i), Sim.E[i].Faction);
            }
            for (int f = 0; f < r.Factions.Length; f++)
            {
                if (!r.Factions[f].HasPods) continue;
                int anchor = -1;
                for (int i = 0; i < Sim.Count; i++)
                    if (Sim.E[i].Kind == EntityKind.Player && Sim.E[i].Faction == f) { anchor = i; break; }
                // 目标：场地中心（双方在中间交战）
                AddController(new BotCommander(anchor, new Vec2(r.ArenaSize * 0.5f, r.ArenaSize * 0.5f)), f);
            }
            for (int k = 0; k < spectators; k++)
                Connections.Add(new Connection { Role = ConnectionRole.Spectator, Faction = -1, Entity = -1 });
        }

        public void Step()
        {
            long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < Controllers.Count; i++) Controllers[i].Think(controllerViews[i], Sim);
            long t1 = Stopwatch.GetTimestamp();
            Sim.Step();
            long t2 = Stopwatch.GetTimestamp();
            if (Sim.Tick % Sim.Rules.SnapshotEveryTicks == 0)
            {
                for (int i = 0; i < Connections.Count; i++)
                {
                    var c = Connections[i];
                    c.BytesSent += SnapshotWriter.Write(Sim, c, snapBuf);
                    c.Snapshots++;
                }
            }
            long t3 = Stopwatch.GetTimestamp();
            TicksAi += t1 - t0; TicksSim += t2 - t1; TicksSnapshot += t3 - t2;
        }
    }
}
