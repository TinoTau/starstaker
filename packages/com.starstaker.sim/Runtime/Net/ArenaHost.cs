// 八角笼的服务器端会话逻辑。与传输方式无关：真实服务器把 WebSocket 接进来，
// 测试程序把内存管道接进来，两者跑的是同一份代码。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public interface IOutbox { void Send(byte[] data, int len); }

    public sealed class Session
    {
        public int Id;
        public IOutbox Out;
        public int Entity = -1;      // -1：观战或尚未入场
        public int Faction = -1;
        public bool Hello;
        public string Name = "";
        public int Unit;
        public readonly LinkEmulator Up, Down; // 上行（客户端到服务器）、下行
        public long BytesDown, BytesUp;
        public int Snapshots;
        public int Epoch;            // 每次入场加一。客户端在输入里带回，用来丢弃上一次入场时还在路上的输入
        public Session(int id) { Id = id; Up = new LinkEmulator(id * 2 + 1); Down = new LinkEmulator(id * 2 + 2); }
    }

    public sealed class ArenaHost : IEventSink
    {
        public readonly Simulation Sim;
        public readonly MatchRuleSet Rules;
        readonly Dictionary<int, Session> sessions = new Dictionary<int, Session>();
        readonly List<Session> sessionList = new List<Session>();
        int nextSession = 1;

        sealed class Bot { public int Entity; public int Faction; public int Unit; public BotIndividual Brain; public WorldView View; }
        readonly List<Bot> bots = new List<Bot>();
        readonly BotDifficulty botDiff = new BotDifficulty();
        public int WantedBots;
        /// <summary>仅用于对照测试：下行快照按不可靠传输模拟。</summary>
        public bool DatagramDownlink;

        readonly List<MatchEvent> tickEvents = new List<MatchEvent>(64);
        public readonly int[] EventCounts = new int[16];
        readonly byte[] buf = new byte[65536];
        byte[] terrainBits;
        int terrainVersionSent = -1;

        public ArenaHost(MatchRuleSet rules, int bots)
        {
            Rules = rules;
            Sim = new Simulation(rules);
            Sim.Events = this;
            WantedBots = bots;
        }

        public int SessionCount { get { return sessionList.Count; } }
        public Session GetSession(int id) { Session s; return sessions.TryGetValue(id, out s) ? s : null; }

        public void OnEvent(in MatchEvent e) { tickEvents.Add(e); EventCounts[(int)e.Type]++; }

        public int Connect(IOutbox outbox)
        {
            var s = new Session(nextSession++) { Out = outbox };
            sessions[s.Id] = s; sessionList.Add(s);
            return s.Id;
        }

        public void Disconnect(int id)
        {
            var s = GetSession(id);
            if (s == null) return;
            if (s.Entity >= 0) Sim.LeavePlayer(s.Entity);
            sessions.Remove(id); sessionList.Remove(s);
        }

        /// <summary>传输层收到客户端数据时调用。先进上行模拟器，到时间才交给模拟。</summary>
        public void Receive(int id, byte[] data, int len, double nowMs)
        {
            var s = GetSession(id);
            if (s == null || len < 1) return;
            s.BytesUp += len;
            // 握手不经过模拟器：网络档位就是握手里指定的
            if (data[0] == Proto.CHello || !s.Up.Enabled) Handle(s, data, len, nowMs);
            else s.Up.Enqueue(data, len, nowMs);
        }

        void Handle(Session s, byte[] data, int len, double nowMs)
        {
            var r = new R(data, 0, len);
            int type = r.U8();
            switch (type)
            {
                case Proto.CHello:
                {
                    if (!r.Ok(4)) return;
                    int ver = r.U8(), side = r.U8(), unit = r.U8(), tier = r.U8();
                    if (ver != Proto.Version) return;
                    s.Name = r.Ok(1) ? r.Str() : "";
                    s.Unit = unit <= 1 ? unit : 0;
                    if (tier < NetTier.All.Length) { s.Up.Configure(NetTier.All[tier]); s.Down.Configure(NetTier.All[tier]); s.Down.Datagram = DatagramDownlink; }
                    s.Hello = true;
                    if (side != Proto.SideSpectator) Join(s, side == Proto.SideAuto ? -1 : (side <= 1 ? side : -1));
                    SendWelcome(s, nowMs);
                    break;
                }
                case Proto.CInput:
                {
                    if (!r.Ok(19) || s.Entity < 0) return;
                    uint seq = r.U32(), ct = r.U32();
                    float view = r.F32();
                    if (float.IsNaN(view)) view = -1f;
                    var c = new InputCmd { MoveX = (sbyte)r.U8(), MoveZ = (sbyte)r.U8(), Aim = (ushort)r.U16(), Buttons = (byte)r.U8() };
                    c.Lunge = (byte)r.U8();
                    if (r.U8() != (s.Epoch & 255)) return;
                    Sim.SubmitInput(s.Entity, c, seq, ct, view);
                    break;
                }
                case Proto.CPing:
                {
                    if (!r.Ok(4)) return;
                    var w = new W(buf); w.U8(Proto.SPong); w.U32(r.U32()); w.U32((uint)Sim.Tick);
                    SendTo(s, w.N, nowMs);
                    break;
                }
                case Proto.CLeave:
                    if (s.Entity >= 0) { Sim.LeavePlayer(s.Entity); s.Entity = -1; s.Faction = -1; }
                    break;
                case Proto.CJoin:
                {
                    if (!r.Ok(2) || s.Entity >= 0) return;
                    int side = r.U8(), unit = r.U8();
                    s.Unit = unit <= 1 ? unit : 0;
                    Join(s, side == Proto.SideAuto ? -1 : (side <= 1 ? side : -1));
                    SendWelcome(s, nowMs);
                    break;
                }
            }
        }

        void Join(Session s, int faction)
        {
            int e = Sim.JoinPlayer(faction, s.Unit);
            if (e < 0 && bots.Count > 0)
            {
                // 席位被陪练机器人占着：让出一个（优先让出玩家想进的一方）
                int pick = -1;
                for (int i = 0; i < bots.Count; i++) if (faction < 0 || bots[i].Faction == faction) { pick = i; break; }
                if (pick >= 0) { Sim.LeavePlayer(bots[pick].Entity); bots.RemoveAt(pick); e = Sim.JoinPlayer(faction, s.Unit); }
            }
            if (e < 0) { var w = new W(buf); w.U8(Proto.SFull); SendTo(s, w.N, 0); return; }
            s.Entity = e; s.Faction = Sim.E[e].Faction; s.Epoch++;
        }

        void SendWelcome(Session s, double nowMs)
        {
            var w = new W(buf);
            w.U8(Proto.SWelcome); w.U8(Proto.Version); w.U8(s.Epoch & 255);
            w.U16(s.Entity >= 0 ? s.Entity : Proto.NoEntity);
            w.U8(s.Faction >= 0 ? s.Faction : 255);
            w.U8(Rules.TickHz); w.F32(Rules.ArenaSize); w.U8(Rules.Octagon ? 1 : 0);
            w.U8(Rules.ElasticHit ? 1 : 0); w.F32(Rules.ElasticPad); w.F32(Rules.LagCompMaxMs);
            w.U32((uint)Sim.Tick); w.Str(Rules.Name);
            w.U8(Rules.Zones.Count);
            for (int i = 0; i < Rules.Zones.Count; i++)
            {
                var z = Rules.Zones[i];
                w.F32(z.Min.X); w.F32(z.Min.Z); w.F32(z.Max.X); w.F32(z.Max.Z); w.U8((int)z.Flags); w.U8(z.Owner);
            }
            SendTo(s, w.N, nowMs);
            SendTerrain(s, nowMs);
        }

        void SendTerrain(Session s, double nowMs)
        {
            if (terrainBits == null || terrainVersionSent != Sim.Terrain.Version) { terrainBits = Sim.Terrain.PackBits(); terrainVersionSent = Sim.Terrain.Version; }
            var w = new W(buf);
            w.U8(Proto.STerrain); w.U8(Sim.TerrainIndex); w.U16(Sim.Terrain.N); w.Bytes(terrainBits);
            SendTo(s, w.N, nowMs);
        }

        void SendTo(Session s, int len, double nowMs)
        {
            s.BytesDown += len;
            if (s.Down.Enabled) s.Down.Enqueue(buf, len, nowMs);
            else s.Out.Send(buf, len);
        }

        /// <summary>把到了时间的上行、下行数据放行。可以比 Tick 调得更密，放行时间更准。</summary>
        public void Pump(double nowMs)
        {
            byte[] d;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                while (s.Up.TryDequeue(nowMs, out d)) Handle(s, d, d.Length, nowMs);
                while (s.Down.TryDequeue(nowMs, out d)) s.Out.Send(d, d.Length);
            }
        }

        public void Tick(double nowMs)
        {
            Pump(nowMs);
            MaintainBots();
            for (int i = 0; i < bots.Count; i++) bots[i].Brain.Think(bots[i].View, Sim);
            tickEvents.Clear();
            int terrainBefore = Sim.Terrain.Version;
            Sim.Step();

            // 被移出的玩家（ARE-21）：通知并转为场边观战；可以立刻再进（ARE-32）
            for (int k = 0; k < tickEvents.Count; k++)
            {
                if (tickEvents[k].Type != MatchEventType.Removed) continue;
                int ent = tickEvents[k].A;
                for (int i = 0; i < sessionList.Count; i++)
                {
                    var s = sessionList[i];
                    if (s.Entity != ent) continue;
                    s.Entity = -1; s.Faction = -1;
                    var w = new W(buf); w.U8(Proto.SRemoved); w.U8(tickEvents[k].B);
                    SendTo(s, w.N, nowMs);
                }
                for (int i = bots.Count - 1; i >= 0; i--) if (bots[i].Entity == ent) bots.RemoveAt(i);
            }

            bool terrainChanged = Sim.Terrain.Version != terrainBefore;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                if (!s.Hello) continue;
                if (terrainChanged) SendTerrain(s, nowMs);
                if (Sim.Tick % Rules.SnapshotEveryTicks == 0) { SendTo(s, WriteSnapshot(s), nowMs); s.Snapshots++; }
            }
            Pump(nowMs);
        }

        void MaintainBots()
        {
            int humans = 0;
            for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity >= 0) humans++;
            int want = Math.Min(WantedBots, Sim.SlotEntity.Length - humans);
            while (bots.Count < want)
            {
                int unit = bots.Count % 2;
                int e = Sim.JoinPlayer(-1, unit);
                if (e < 0) break;
                bots.Add(new Bot { Entity = e, Faction = Sim.E[e].Faction, Unit = unit, Brain = new BotIndividual(e, botDiff, 7919 * (e + 1) + Sim.Tick), View = new WorldView(Sim, Sim.E[e].Faction) });
            }
        }

        int WriteSnapshot(Session s)
        {
            var w = new W(buf);
            var sim = Sim;
            w.U8(Proto.SSnapshot); w.U32((uint)sim.Tick);
            int me = s.Entity;
            if (me >= 0)
            {
                int q = sim.SlotOf[me];
                w.U32(sim.LastSeq[q]); w.U32(sim.LastClientTime[q]); w.U8(1);
                var m = sim.GetMotor(me);
                w.F32(m.Pos.X); w.F32(m.Pos.Z); w.F32(m.Vel.X); w.F32(m.Vel.Z); w.F32(m.Facing);
                w.U16(m.DodgeCd); w.U8(m.InvulnLeft); w.U8(m.DashLeft); w.U8(m.AttackCd); w.U16(m.SafeLeft);
                w.F32(m.DashDir.X); w.F32(m.DashDir.Z); w.U8(m.Heat);
                w.U8(m.StallLeft); w.U16(m.LungeCd); w.F32(m.DashSpeed); w.U8(m.Ammo);
                w.F32(sim.E[me].Shield); w.U8(sim.E[me].Alive ? 1 : 0);
                w.U16(sim.E[me].Alive ? 0 : Math.Max(0, sim.E[me].RespawnTick - sim.Tick));
            }
            else { w.U32(0); w.U32(0); w.U8(0); }

            w.U16(sim.RoundIndex); w.U16(sim.RoundTicksLeft);
            int tt = sim.TicksUntilTerrainChange;
            w.U32(tt < 0 ? 0xFFFFFFFFu : (uint)tt); w.U8(sim.TerrainIndex);

            // 参战者：计分牌是公开的（ARE-08），所以每个在场玩家都有一行；迷雾中的敌人不带位置（GDD-01-R013.1）
            bool[] vis = s.Faction >= 0 ? sim.Vis[s.Faction] : null; // 观战者看全场（A9）
            float qp = 65535f / Rules.ArenaSize;
            int countAt = w.N; w.U8(0);
            int n = 0;
            for (int k = 0; k < sim.SlotEntity.Length; k++)
            {
                int i = sim.SlotEntity[k];
                if (!sim.E[i].Deployed) continue;
                int flags = (sim.E[i].Alive ? Proto.FAlive : 0) | (sim.E[i].Golden ? Proto.FGolden : 0)
                          | (sim.E[i].SafeLeft > 0 ? Proto.FSafe : 0) | (sim.E[i].InvulnLeft > 0 ? Proto.FDodge : 0);
                bool hidden = sim.E[i].Alive && vis != null && !vis[i];
                if (hidden) flags |= Proto.FHidden;
                w.U8(i); w.U8(flags); w.U8((sim.E[i].Faction & 15) | (sim.E[i].Unit << 4));
                w.U16(hidden ? 0 : (int)(sim.E[i].Pos.X * qp)); w.U16(hidden ? 0 : (int)(sim.E[i].Pos.Z * qp));
                float fa = sim.E[i].Facing % 6.28318548f; if (fa < 0) fa += 6.28318548f;
                w.U8(hidden ? 0 : (int)(fa * (256f / 6.28318548f)) & 255);
                w.U8(hidden ? 0 : (int)(255f * sim.E[i].Shield / Rules.Units[sim.E[i].Unit].MaxShield));
                w.U8(Math.Min(255, sim.E[i].Kills)); w.U8(Math.Min(255, sim.E[i].Deaths)); w.U8(Math.Min(255, sim.E[i].RoundKills));
                n++;
            }
            buf[countAt] = (byte)n;

            countAt = w.N; w.U8(0); n = 0;
            for (int p = 0; p < sim.ProjCount && n < 255; p++)
            {
                w.U16(sim.Proj[p].Id);
                w.U16((int)(sim.Proj[p].Pos.X * qp)); w.U16((int)(sim.Proj[p].Pos.Z * qp));
                float a = (float)Math.Atan2(sim.Proj[p].Vel.Z, sim.Proj[p].Vel.X); if (a < 0) a += 6.28318548f;
                w.U16((int)(a * (65536f / 6.28318548f)) & 0xFFFF);
                w.U8(sim.Proj[p].Weapon); w.U8(sim.Proj[p].Owner); w.U8(sim.Proj[p].Lock >= 0 ? sim.Proj[p].Lock : 255);
                n++;
            }
            buf[countAt] = (byte)n;

            countAt = w.N; w.U8(0); n = 0;
            for (int k = 0; k < tickEvents.Count && n < 255; k++)
            {
                var e = tickEvents[k];
                // 命中事件只发给当事人；其余事件公开
                if (e.Type == MatchEventType.Hit && e.A != me && e.B != me) continue;
                w.U8((int)e.Type); w.U8(e.A & 255); w.U8(e.B & 255); w.U32((uint)e.C); w.U8(e.D); w.U16(e.P); w.U16((int)Math.Min(65535f, e.V * 10f));
                n++;
            }
            buf[countAt] = (byte)n;
            return w.N;
        }
    }
}
