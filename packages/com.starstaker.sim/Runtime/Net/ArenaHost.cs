// 对局宿主（TDD-05 B1）：一场对局的模拟、连接、控制器与事件流，全部在这一个类里；与进程内其他对局互不共享状态。
// 与传输方式无关：真实服务器把 WebSocket 接进来，测试程序把内存管道接进来，压测工具接一个只计字节的出口，三者跑的是同一份代码。
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace StarStaker.Sim.Net
{
    public interface IOutbox { void Send(byte[] data, int len); }

    /// <summary>
    /// 另有一条不可靠通道的连接（WebRTC 数据通道这一类：丢了就丢了，不重传，也不卡住后面的数据）。
    /// 通道就绪后，状态快照走不可靠通道，不能丢的消息（握手、地形、事件）仍走可靠通道。
    /// </summary>
    public interface IUnreliableOutbox : IOutbox
    {
        bool UnreliableReady { get; }
        void SendUnreliable(byte[] data, int len);
    }

    public sealed class Session
    {
        public int Id;
        public IOutbox Out;
        public int Entity = -1;      // -1：观战或尚未入场
        public int Faction = -1;
        public bool Hello;
        public Loadout Saved;        // 这名玩家存着的那一身装备（上一次对局结束时身上的；第一次来是 Equip.FirstLoadout）：进场就穿上。Unit 是它的主武器
        public string Name = "";
        public int Unit;
        /// <summary>这条连接是谁（服务器按登录或访客标识给的，SetSessionKey）；没有为 null。人进了建筑的内部世界、断开外面这条连接时，按它把身体停放着（ARC-R203）。</summary>
        public string Key;
        public readonly LinkEmulator Up, Down; // 可靠通道的上行（客户端到服务器）、下行
        public readonly LinkEmulator UpD, DownD; // 不可靠通道的上行、下行
        public uint LastInSeq;       // 已收下的最新输入序号（不可靠通道上每个包带多条输入，靠它去重）
        public long BytesDown, BytesUp;
        public int Snapshots;
        public int BagSerialSent = -1; // 背包上一次发给他时的序号（Simulation.BagSerial）；不同了就重发。背包本身在模拟里（Simulation.Bag）
        public int Epoch;            // 每次入场加一。客户端在输入里带回，用来丢弃上一次入场时还在路上的输入
        public Session(int id)
        {
            Id = id; Up = new LinkEmulator(id * 4 + 1); Down = new LinkEmulator(id * 4 + 2);
            UpD = new LinkEmulator(id * 4 + 3) { Datagram = true }; DownD = new LinkEmulator(id * 4 + 4) { Datagram = true };
        }
    }

    public sealed class ArenaHost : IEventSink
    {
        public Simulation Sim { get; private set; }     // 再来一局时换成新的（Rematch）
        public MatchRuleSet Rules { get; private set; }
        readonly Dictionary<int, Session> sessions = new Dictionary<int, Session>();
        readonly List<Session> sessionList = new List<Session>();
        int nextSession = 1;

        /// <summary>
        /// 控制器（TDD-05 A6）：机器人玩家、阵营指挥都在这一张表里，每 tick 在模拟之前各想一次。
        /// Seat 不小于 0 的是占着席位的陪练机器人：有玩家要进而没有空位时让出席位。
        /// </summary>
        sealed class Ctl { public IController Brain; public WorldView View; public int Seat = -1; }
        readonly List<Ctl> controllers = new List<Ctl>();
        readonly BotDifficulty botDiff = new BotDifficulty();
        /// <summary>这台服务器上机器人玩家的打法参数（PVE-49：调 AI 的唯一入口）。服务器启动参数 --bot 字段=数值 改的就是它。</summary>
        public BotDifficulty BotTuning { get { return botDiff; } }
        public int WantedBots;
        public const float SparringLeashOutside = 40f;  // PvE 里的机器人队友不追出巡逻范围以外这么远（占位）
        public const float SparringEvadeRange = 4f;     // PvE 里的机器人队友：这么近的范围里有怪在近战前摇就走开（占位，与自动测试的“有操作”打法相同）
        public const float SparringPatrolOutside = 12f; // 守堡垒的陪练机器人巡逻到围墙外这么远（占位）

        readonly List<MatchEvent> tickEvents = new List<MatchEvent>(64);
        public readonly int[] EventCounts = new int[EventLog.TypeCount];
        public long TicksAi, TicksSim, TicksNet; // Stopwatch 计数：控制器、模拟、收发与快照各花了多少时间（压测工具读）
        readonly byte[] buf = new byte[Proto.MaxMessage];
        /// <summary>收到的不合协议的消息数，与最近一条的说明（哪个连接、什么消息、错在哪）。运行服务器的一方负责把它显示出来。</summary>
        public int BadMessages; public string LastBadMessage = "";
        byte[] terrainBits;
        int terrainVersionSent = -1;
        int terrainVersion;          // 上一个 tick 结束时的地形版本：变了就把地形重发给所有连接

        public ArenaHost(MatchRuleSet rules, int bots)
        {
            Rules = rules; baseUnits = rules.Units.Length;
            // 客户端按名字和 MatchParams 重建规则集（握手里只发这些）。开局前改过别的字段的规则集，客户端造不出来：不开局
            string changed = MatchRuleSet.FirstDifference(rules, MatchRuleSet.Create(rules.Name, rules.Params));
            if (changed != null)
                throw new InvalidOperationException("rule set '" + rules.Name + "' was changed after it was created (" + changed + "; host value first). Clients rebuild it from its name and MatchParams, so they would play by different rules. Change the named rule set in Rules.cs, or add the value to MatchParams.");
            if (rules.Pve.CivLevel > 255) throw new InvalidOperationException("rule set '" + rules.Name + "': the civilisation level is one byte in the welcome");
            if (rules.Monsters > 65535 || rules.RoundsPerTerrain > 65535) throw new InvalidOperationException("rule set '" + rules.Name + "': monsters and rounds per terrain are two bytes each in the welcome");
            // 线上各字段的宽度（Protocol.cs）：单位、武器、阵营、地形模板各一个字节，实体编号两个字节。装不下就不开局
            if (rules.Units.Length > 256 || rules.Weapons.Length > 256 || rules.FactionCount > 255 || (rules.TerrainTemplates != null && rules.TerrainTemplates.Length > 255))
                throw new InvalidOperationException("rule set '" + rules.Name + "' has more units, weapons, factions or terrain templates than one byte on the wire can name");
            WantedBots = bots;
            // 产区（生成出来的地形）里的陪练机器人绕开墙、深水与崖壁走；守堡垒的对局里它们绕着堡垒巡逻
            botDiff.Pathfind = rules.LandformTerrain || rules.Squad.Active; // 战术小队：目标（旗、对方的船）在随机墙的另一头，直走会顶在墙上
            if (rules.Pve.Active) { botDiff.RoamSpread = rules.Pve.Fort.HalfSize + SparringPatrolOutside; botDiff.EvadeWindupRange = SparringEvadeRange; botDiff.LeashRange = botDiff.RoamSpread + SparringLeashOutside; botDiff.UseGrowth = true; }
            StartSimulation();
        }

        /// <summary>按当前的规则集开一个新的模拟（开局、再来一局共用）。</summary>
        void StartSimulation()
        {
            Sim = new Simulation(Rules);
            parked.Clear(); returning.Clear(); innerStarted.Clear();   // 新的一局：上一局停放着的身体不再有
            if (Sim.Count > Proto.MaxEntities) throw new InvalidOperationException("rule set '" + Rules.Name + "' has " + Sim.Count + " entities; the wire format names at most " + Proto.MaxEntities);
            Sim.Events = this;
            terrainVersion = Sim.Terrain.Version; terrainVersionSent = -1; terrainBits = null;
            tickEvents.Clear();
            controllers.Clear();
            endedAtMs = -1;
            // 每一个会有机器人的一方都有一个自动指挥（PVE-122）：PvE 守堡垒的一方，以及有运兵舱的各方。不管有没有机器人玩家都有
            for (int f = 0; f < Rules.Factions.Length; f++)
                if (Rules.Factions[f].HasPods || (Rules.Pve.Active && f == Rules.Pve.Defenders)) AddController(new RobotCommander(), f);
            // 双船：一方全是代打时由一个指挥替他们投运兵舱；这一方有真人就留给真人投（占位：真人与代打怎么分工没有定）
            if (Rules.Squad.Active)
                for (int f = 0; f < Rules.Factions.Length; f++)
                {
                    if (!Rules.Factions[f].HasPods) continue;
                    int side = f;
                    AddController(new BotCommander(-1, new Vec2(Rules.ArenaSize * 0.5f, Rules.ArenaSize * 0.5f)) { Enabled = () => !HumanOn(side) }, f);
                }
        }

        /// <summary>这一方此刻有没有真人玩家在场。</summary>
        bool HumanOn(int faction)
        {
            for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity >= 0 && sessionList[i].Faction == faction) return true;
            return false;
        }

        double endedAtMs = -1;       // 这一局（主动 PvE、战术小队）结束时的时刻；-1：还没结束
        /// <summary>再来了几局（从 0 起）。</summary>
        public int Rematches;

        /// <summary>
        /// 再来一局（主动 PvE）：同一份规则换一个随机种子，开一个新的模拟；在场的玩家原样入场并收到新的握手回复，观战的也收到。
        /// 机器人玩家由 MaintainBots 重新补上。对局结束后过 Pve.RematchAfterSec 由 Tick 自动调用；也可以由运行服务器的一方直接调。
        /// </summary>
        public void Rematch(double nowMs)
        {
            var p = Rules.Params;
            p.Seed++;
            Rules = MatchRuleSet.Create(Rules.Name, p);
            StartSimulation();
            Rematches++;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                if (!s.Hello) continue;
                if (s.Entity >= 0) { int faction = s.Faction; s.Entity = -1; s.Faction = -1; Join(s, faction); }
                SendWelcome(s, nowMs);
            }
        }

        public int SessionCount { get { return sessionList.Count; } }

        /// <summary>重新开一局（同一份规则、同一个种子）：建筑的内部世界里所有人都走了，内部世界就重置（ARC-R220）。只在没有连接时调。</summary>
        public void Restart()
        {
            if (sessionList.Count > 0) throw new InvalidOperationException("restart only an empty room; " + sessionList.Count + " connections are still in it");
            StartSimulation();
        }

        /// <summary>接一个控制器，按 faction 阵营的视野感知。</summary>
        public void AddController(IController c, int faction) { controllers.Add(new Ctl { Brain = c, View = new WorldView(Sim, faction) }); }

        /// <summary>给每个已经在场的玩家角色接一个机器人玩家，给有运兵舱的阵营接一个指挥。用于压测与整场对局的测试。</summary>
        public void FillWithBots(BotDifficulty diff)
        {
            var r = Rules;
            for (int i = 0; i < Sim.Count; i++)
                if (Sim.E[i].Kind == EntityKind.Player && Sim.E[i].Deployed) AddController(new BotIndividual(i, diff, r.Seed * 31 + i), Sim.E[i].Faction);
            for (int f = 0; f < r.Factions.Length; f++)
            {
                if (!r.Factions[f].HasPods) continue;
                int anchor = -1;
                for (int i = 0; i < Sim.Count; i++)
                    if (Sim.E[i].Kind == EntityKind.Player && Sim.E[i].Faction == f) { anchor = i; break; }
                // 目标：场地中心（双方在中间交战）
                AddController(new BotCommander(anchor, new Vec2(r.ArenaSize * 0.5f, r.ArenaSize * 0.5f)), f);
            }
        }

        public Session GetSession(int id) { Session s; return sessions.TryGetValue(id, out s) ? s : null; }

        /// <summary>事件的旁听者（数据收集用，V0.27.0）：每个事件在宿主自己处理的同时也交给它。null：没有。</summary>
        public IEventSink Tap;
        public void OnEvent(in MatchEvent e)
        {
            tickEvents.Add(e); EventCounts[(int)e.Type]++; if (Tap != null) Tap.OnEvent(in e);
            if (e.Type == MatchEventType.InnerCleared && ReachedGoal != null)
                for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity == e.A) { ReachedGoal(sessionList[i].Id, e); break; }
            // PvE 对局结束（ARC-R314 地主仓库）：还在场的每名玩家背包里的素材、守方胜时地上没捡的（Sim.LandlordMaterials，EQP-65.6）交给服务器送进仓库
            if (e.Type == MatchEventType.MatchEnd && Rules.Pve.Active && PveSettled != null)
            {
                var packs = new List<KeyValuePair<int, int[]>>();
                for (int i = 0; i < sessionList.Count; i++)
                {
                    var s = sessionList[i];
                    if (s.Entity < 0) continue;
                    packs.Add(new KeyValuePair<int, int[]>(s.Id, (int[])Sim.MaterialsOf[Sim.SlotOf[s.Entity]].Clone()));
                }
                // 所有玩家都已经退出（ARC-R332）：不结算，产区回到开打之前（房间空了几秒就关，这里管的是空着的时候刚好打完）
                if (packs.Count > 0) PveSettled(new PveSettlement { Packs = packs, Landlord = (int[])Sim.LandlordMaterials.Clone(), BuildingHealth = Sim.FortBuildingHealth(), RepairSpent = (float[])Sim.RepairSpent.Clone() });
            }
        }

        /// <summary>PvE 对局结束时交给服务器的（ARC-R314、R324、R329）：服务器按玩家的身份送进各自的仓库，地上的送进产区主人的仓库，损伤存进产区，局内修花的从仓库扣。</summary>
        public Action<PveSettlement> PveSettled;

        public int Connect(IOutbox outbox)
        {
            var s = new Session(nextSession++) { Out = outbox };
            sessions[s.Id] = s; sessionList.Add(s);
            SetSavedLoadout(s.Id, Rules.Equip.FirstLoadout);
            return s.Id;
        }

        /// <summary>
        /// 这名玩家存着的那一身装备（EQP-69：“每次用户对局结束以后，包括PVE和PVP，都应该记录用户装备的信息，下次对局就直接使用，直到用户手动切换”）。
        /// 服务器在连接建立后、玩家入场前，把按玩家存着的那一身交进来；没交就是第一次来的那一身（一把单手剑）。自动对局与测试给玩家指定装备也走这里。
        /// 必须合规、必须有主武器（主武器决定他用哪种机体）；不是则报错。
        /// </summary>
        public void SetSavedLoadout(int id, string text)
        {
            var s = sessions[id];
            if (s.Entity >= 0) throw new InvalidOperationException("the saved loadout is set before the player enters, not while in the match");
            var lo = Loadout.Parse(text);
            string problem = Rules.Equip.Check(lo, Rules.Growth);
            if (problem != null) throw new ArgumentException("saved loadout '" + text + "' is not allowed: " + problem);
            if (lo.Items[(int)Slot.Weapon] == null) throw new ArgumentException("saved loadout '" + text + "' has no main weapon");
            s.Saved = lo; s.Unit = lo.Items[(int)Slot.Weapon].Unit;
        }

        /// <summary>玩家身上的装备变了（在堡垒里换装成功）：服务器接上它，把这一身按玩家存起来，下一次对局直接用。参数：连接编号、整身装备的文本。</summary>
        public Action<int, string> LoadoutChanged;
        /// <summary>某条连接的玩家进场了（参数：连接编号）。玩家关卡记“游玩次数”用（ARC-R192）。</summary>
        public Action<int> PlayerEntered;
        /// <summary>某条连接的玩家第一次到了内部关卡的终点（参数：连接编号、那条 InnerCleared 事件）。玩家关卡记通关、速通用（ARC-R192、R195）。</summary>
        public Action<int, MatchEvent> ReachedGoal;

        public void Disconnect(int id)
        {
            var s = GetSession(id);
            if (s == null) return;
            if (s.Entity >= 0)
            {
                // 人进了建筑的内部世界（ARC-R212）：客户端断开外面这条连接、去连里面的房间；身体留在外面原地，停放着等他回来
                if (s.Key != null) returning.Remove(s.Key);
                if (s.Key != null && Sim.IsAway(s.Entity) && !parked.ContainsKey(s.Key))
                    parked[s.Key] = new Parked { Entity = s.Entity, DeadlineMs = innerStarted.Remove(s.Key) ? double.MaxValue : lastNowMs + ParkWaitInnerSec * 1000.0 };
                else Sim.LeavePlayer(s.Entity);
            }
            sessions.Remove(id); sessionList.Remove(s);
        }

        // ---- 人在建筑的内部世界里（ARC-R203 第 2 步）：外面这一局的身体停放着，等他从里面出来、连回来再接上 ----
        sealed class Parked { public int Entity; public double DeadlineMs; public bool Done, Cleared; }
        readonly Dictionary<string, Parked> parked = new Dictionary<string, Parked>();
        /// <summary>已经连回外面、但服务器还没收到“他离开了里面的房间”的人（两条连接的先后不一定）：等那一条到了再回到入口。</summary>
        readonly Dictionary<string, Parked> returning = new Dictionary<string, Parked>();
        double lastNowMs;
        /// <summary>停放之后这么久还没连进里面的房间，就当他走了（占位）。</summary>
        public const double ParkWaitInnerSec = 30;
        /// <summary>从里面出来之后这么久还没连回外面，就当他走了（占位；撤离的镜头约 2.4 秒）。</summary>
        public const double ParkWaitBackSec = 15;

        /// <summary>这条连接是谁（服务器在连接建立后给）。</summary>
        public void SetSessionKey(int id, string key) { var s = GetSession(id); if (s != null) s.Key = key; }
        /// <summary>停放着的身体有几个（房间里没有连接、但有人在内部世界里时，房间不能关）。</summary>
        public int ParkedCount { get { return parked.Count; } }
        /// <summary>key 这个人的身体停放在这一局、人在第几栋的内部世界里；不是返回 -1。服务器按它找到开哪一栋的内部房间。</summary>
        /// 两条连接的先后不一定：客户端连里面的房间可能比服务器处理完“断开外面”还早——这时他外面的连接还挂着、身体已经在里面，也算。
        public int ParkedBuilding(string key)
        {
            if (key == null) return -1;
            Parked p; int e = -1;
            if (parked.TryGetValue(key, out p)) e = p.Entity;
            else for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Key == key && sessionList[i].Entity >= 0 && Sim.IsAway(sessionList[i].Entity)) { e = sessionList[i].Entity; break; }
            if (e < 0) return -1;
            int q = Sim.SlotOf[e];
            return q >= 0 && q < Sim.InnerAway.Length ? Sim.InnerAway[q] : -1;
        }
        readonly HashSet<string> innerStarted = new HashSet<string>();   // 已经连进里面、外面那条连接还没断开处理到的人
        /// <summary>key 这个人连进了里面的房间：在里面待多久都等他（外面那条连接还没断开处理到时，记下来，停放时照这个算）。</summary>
        public void InnerStarted(string key)
        {
            if (key == null) return;
            Parked p;
            if (parked.TryGetValue(key, out p)) p.DeadlineMs = double.MaxValue;
            else innerStarted.Add(key);
        }
        /// <summary>key 这个人离开了里面的房间。cleared：里面那一局按过停止按钮。等他连回外面时回到入口（Simulation.ReturnFromInner）。</summary>
        public void InnerDone(string key, bool cleared, double nowMs)
        {
            Parked p;
            if (key == null) return;
            if (returning.TryGetValue(key, out p))
            {
                returning.Remove(key);
                if (Sim.IsAway(p.Entity)) Sim.ReturnFromInner(p.Entity, cleared);
                return;
            }
            if (!parked.TryGetValue(key, out p)) return;
            p.Done = true; p.Cleared = cleared; p.DeadlineMs = nowMs + ParkWaitBackSec * 1000.0;
        }

        /// <summary>停放着的身体接回这条连接；人回到入口（ARC-R212）。没从里面正常出来（例如里面的房间没连上）就不算通关。</summary>
        bool Resume(Session s)
        {
            Parked p;
            if (s.Key == null || !parked.TryGetValue(s.Key, out p)) return false;
            parked.Remove(s.Key);
            s.Entity = p.Entity; s.Faction = Sim.E[p.Entity].Faction; s.Epoch++; s.LastInSeq = 0;
            if (!Sim.IsAway(p.Entity)) return true;
            if (p.Done) { Sim.ReturnFromInner(p.Entity, p.Cleared); return true; }
            // 里面那条连接的断开还没处理到：等它（InnerDone）；等不到就当没通关
            p.DeadlineMs = lastNowMs + ParkWaitBackSec * 1000.0;
            returning[s.Key] = p;
            return true;
        }

        /// <summary>等不到的停放：当他走了。</summary>
        void ExpireParked(double nowMs)
        {
            lastNowMs = nowMs;
            if (returning.Count > 0)
            {
                List<string> late = null;
                foreach (var kv in returning) if (nowMs > kv.Value.DeadlineMs) (late ?? (late = new List<string>())).Add(kv.Key);
                if (late != null) foreach (string k in late) { var p = returning[k]; returning.Remove(k); if (Sim.IsAway(p.Entity)) Sim.ReturnFromInner(p.Entity, false); }
            }
            if (parked.Count == 0) return;
            List<string> gone = null;
            foreach (var kv in parked) if (nowMs > kv.Value.DeadlineMs) (gone ?? (gone = new List<string>())).Add(kv.Key);
            if (gone == null) return;
            foreach (string k in gone) { Sim.LeavePlayer(parked[k].Entity); parked.Remove(k); }
        }

        /// <summary>传输层收到客户端数据时调用。先进上行模拟器，到时间才交给模拟。</summary>
        public void Receive(int id, byte[] data, int len, double nowMs) { Receive(id, data, len, nowMs, false); }

        /// <summary>unreliable：这条数据是从不可靠通道来的（模拟网络条件时按丢包而不是卡顿处理）。</summary>
        public void Receive(int id, byte[] data, int len, double nowMs, bool unreliable)
        {
            var s = GetSession(id);
            if (s == null) return; // 连接刚断开，它的数据还在路上
            s.BytesUp += len;
            // 握手不经过模拟器：网络档位就是握手里指定的
            var em = unreliable ? s.UpD : s.Up;
            if ((len > 0 && data[0] == Proto.CHello) || !em.Enabled) Handle(s, data, len, nowMs);
            else em.Enqueue(data, len, nowMs);
        }

        /// <summary>
        /// 处理一条客户端消息。客户端发来的东西不可信：不合协议的消息记一笔（BadMessages、LastBadMessage）后丢弃，
        /// 握手与入场请求另外回一条 SReject 说明原因，这样对方不会一直空等。别的异常是服务器自己的错，照常往上抛。
        /// </summary>
        readonly int[] orderIds = new int[256];

        void Handle(Session s, byte[] data, int len, double nowMs)
        {
            try { Dispatch(s, data, len, nowMs); }
            catch (ProtocolException e)
            {
                BadMessages++;
                LastBadMessage = "session " + s.Id + " (" + s.Name + "): " + e.Message;
                if (len > 0 && (data[0] == Proto.CHello || data[0] == Proto.CJoin)) Reject(s, Proto.RejectMalformed, nowMs);
            }
        }

        void Reject(Session s, int reason, double nowMs)
        {
            var w = new W(buf); w.U8(Proto.SReject); w.U8(reason); w.U8(Proto.Version);
            SendTo(s, w.N, nowMs);
        }

        /// <summary>入场请求里的阵营与单位是否有效；无效时回 SReject 并返回 false。不替客户端改成别的值。</summary>
        bool ValidSeat(Session s, int side, bool spectatorAllowed, double nowMs)
        {
            bool sideOk = side == Proto.SideAuto || side < Rules.Factions.Length || (spectatorAllowed && side == Proto.SideSpectator);
            if (!sideOk) { Reject(s, Proto.RejectSide, nowMs); return false; }
            return true;
        }

        void Dispatch(Session s, byte[] data, int len, double nowMs)
        {
            var r = new R(data, 0, len);
            int type = r.U8();
            switch (type)
            {
                case Proto.CHello:
                {
                    // 开头两个字节（类型、版本）的位置不随版本变：版本不符时不往下读，直接告诉对方
                    int ver = r.U8();
                    if (ver != Proto.Version) { Reject(s, Proto.RejectVersion, nowMs); return; }
                    // v42：消息里不带机体与副武器——身上的装备是服务器按玩家存着的那一身（SetSavedLoadout）
                    int side = r.U8(), tier = r.U8();
                    string name = r.Str();
                    r.Done();
                    if (s.Hello) throw new ProtocolException("second hello on one connection");
                    if (tier != Proto.TierNone && tier >= NetTier.All.Length) throw new ProtocolException("hello names network tier " + tier + "; there are " + NetTier.All.Length);
                    if (!ValidSeat(s, side, true, nowMs)) return;
                    bool resume = side != Proto.SideSpectator && s.Key != null && parked.ContainsKey(s.Key);   // 从建筑的内部世界回来：接回停放着的身体，不算新进场
                    if (side != Proto.SideSpectator && !resume && Sim.JoinClosed) { Reject(s, Proto.RejectInProgress, nowMs); return; }
                    s.Name = name;
                    if (tier != Proto.TierNone) { s.Up.Configure(NetTier.All[tier]); s.Down.Configure(NetTier.All[tier]); s.UpD.Configure(NetTier.All[tier]); s.DownD.Configure(NetTier.All[tier]); }
                    s.Hello = true;
                    if (resume) Resume(s);
                    else if (side != Proto.SideSpectator) Join(s, side == Proto.SideAuto ? -1 : side);
                    SendWelcome(s, nowMs);
                    break;
                }
                case Proto.CInput:
                {
                    // 一个包里带最近的若干条输入（旧的在前）。可靠通道上只带一条；不可靠通道上带多条，丢了的包由后面的包补上
                    int epoch = r.U8();
                    uint ct = r.U32(), lastSeq = r.U32();
                    int count = r.U8();
                    if (count < 1 || count > 16) throw new ProtocolException("input message carries " + count + " inputs; allowed 1 to 16");
                    // 不在场，或者是上一次入场时还在路上的输入：正常情况，丢弃
                    if (s.Entity < 0 || epoch != (s.Epoch & 255)) return;
                    int tickMs = 1000 / Rules.TickHz;
                    for (int k = 0; k < count; k++)
                    {
                        float view = r.F32();
                        if (float.IsNaN(view)) throw new ProtocolException("input message carries a NaN view tick");
                        var c = new InputCmd { MoveX = (sbyte)r.U8(), MoveZ = (sbyte)r.U8(), Aim = (ushort)r.U16(), Buttons = (byte)r.U8() };
                        c.Lunge = (byte)r.U8(); c.MoveY = (sbyte)r.U8(); c.Pitch = (sbyte)r.U8(); c.LungePitch = (sbyte)r.U8();
                        uint seq = lastSeq - (uint)(count - 1 - k);
                        if (seq <= s.LastInSeq || seq > lastSeq) continue; // 已经收过
                        s.LastInSeq = seq;
                        Sim.SubmitInput(s.Entity, c, seq, ct - (uint)((count - 1 - k) * tickMs), view);
                    }
                    r.Done();
                    break;
                }
                case Proto.CPing:
                {
                    uint t = r.U32();
                    r.Done();
                    var w = new W(buf); w.U8(Proto.SPong); w.U32(t); w.U32((uint)Sim.Tick);
                    SendTo(s, w.N, nowMs);
                    break;
                }
                case Proto.CLeave:
                    r.Done();
                    if (s.Entity >= 0) { Sim.LeavePlayer(s.Entity); s.Entity = -1; s.Faction = -1; }
                    break;
                case Proto.CJoin:
                {
                    int side = r.U8();
                    r.Done();
                    if (!s.Hello) throw new ProtocolException("join before hello");
                    if (s.Entity >= 0) return; // 已经在场（例如连点了两次）
                    if (!ValidSeat(s, side, false, nowMs)) return;
                    if (Sim.JoinClosed) { Reject(s, Proto.RejectInProgress, nowMs); return; }
                    Join(s, side == Proto.SideAuto ? -1 : side);
                    SendWelcome(s, nowMs);
                    break;
                }
                case Proto.CBeacon:
                {
                    float x = r.F32(), z = r.F32();
                    r.Done();
                    if (float.IsNaN(x) || float.IsNaN(z)) throw new ProtocolException("beacon message carries a NaN position");
                    if (s.Entity < 0) return; // 不在场：正常情况（刚被移出），丢弃
                    var at = new Vec2(x, z);
                    Sim.SubmitDeployPod(s.Faction, at, at); // PvE 里这条指令是放信标；位置合不合法由模拟判，不合法时发 PodRefused 事件
                    break;
                }
                case Proto.CRobotOrder:
                {
                    // 机器人的五种指令（GDD-06-R012.1）。己方参战玩家都能下（R012.2），以服务器最后收到的为准；机器人是不是己方的由模拟判
                    int kind = r.U8(), count = r.U8();
                    for (int k = 0; k < count; k++) orderIds[k] = r.U16();
                    float x = r.F32(), z = r.F32(); int target = r.U16() - 1;
                    r.Done();
                    if (kind > (int)RobotOrderKind.Repair) throw new ProtocolException("robot order kind " + kind + " does not exist");
                    if (float.IsNaN(x) || float.IsNaN(z)) throw new ProtocolException("robot order carries a NaN position");
                    if (s.Entity < 0) return;
                    var at = new Vec2(x, z);
                    if (count == 0) Sim.SubmitPlayerRobotOrder(s.Faction, -1, (RobotOrderKind)kind, at, target);
                    else for (int k = 0; k < count; k++) Sim.SubmitPlayerRobotOrder(s.Faction, orderIds[k], (RobotOrderKind)kind, at, target);
                    break;
                }
                case Proto.CBuildVehicle:
                {
                    // 对局里造载具（ARC-R250）：按编号向宿主要蓝图（服务器存的，VehicleSource），加成这一局的一个单位（新的就把蓝图发给所有人），再让模拟去造
                    string id = r.Text();
                    r.Done();
                    if (s.Entity < 0) return;
                    string text = VehicleSource != null ? VehicleSource(id) : null;
                    int unit = -1;
                    if (text != null)
                    {
                        int before = Rules.Units.Length;
                        unit = Rules.AddVehicleUnit(Blueprint.Parse(text));
                        if (unit >= before) for (int k = 0; k < sessionList.Count; k++) SendVehicleDef(sessionList[k], unit, nowMs);
                    }
                    Sim.SubmitBuildVehicle(s.Entity, unit);   // 没有这辆（unit -1）也交给模拟：它发“造不了”的事件
                    break;
                }
                case Proto.CWear:
                {
                    // 换装（GDD-05-R008）：客户端发来想穿成的整身装备。每一件都得在这名玩家的仓库里；位置、冷却、合不合规由模拟判。结果用 SGear 回给他
                    string text = r.Text();
                    r.Done();
                    if (s.Entity < 0) return;
                    if (!Sim.GrowthOn) { SendGear(s, WearResult.NotInMatch, "this match has no equipment", false, nowMs); return; }
                    Loadout lo;
                    try { lo = Loadout.Parse(text); }
                    catch (ArgumentException ex) { SendGear(s, WearResult.Invalid, ex.Message, false, nowMs); return; }
                    string missing = null;
                    foreach (string item in lo.ItemTexts()) if (!Sim.Owns(s.Entity, item)) { missing = item; break; }
                    if (missing != null) { SendGear(s, WearResult.NotOwned, "you do not own " + missing, false, nowMs); return; }
                    string why;
                    var result = Sim.TryWear(s.Entity, lo, out why);
                    if (result == WearResult.Ok)
                    {
                        // 换成了：这一身就是他存着的那一身，下一次对局直接用（EQP-69）
                        s.Saved = Sim.Worn[Sim.SlotOf[s.Entity]]; s.Unit = Sim.E[s.Entity].Unit;
                        if (LoadoutChanged != null) LoadoutChanged(s.Id, s.Saved.ToString());
                    }
                    SendGear(s, result, why, false, nowMs);
                    break;
                }
                case Proto.CDropElement:
                {
                    int dim = r.U8();
                    r.Done();
                    if (dim >= Rog.Dims) throw new ProtocolException("drop-element message names dimension " + dim + "; allowed 0 to " + (Rog.Dims - 1));
                    if (s.Entity < 0) return;
                    Sim.SubmitDropElement(s.Entity, dim);
                    break;
                }
                case Proto.CSpawn:
                {
                    int point = r.U8();
                    r.Done();
                    if (s.Entity < 0) return;
                    Sim.SubmitSpawnChoice(s.Entity, point);   // 序号合不合法由模拟判（不是己方有的就不理）
                    break;
                }
                case Proto.CDropGear:
                {
                    int what = r.U8(), item = r.U16();
                    r.Done();
                    if (what > 1) throw new ProtocolException("drop message names kind " + what + "; allowed 0 (gear) or 1 (material)");
                    if (s.Entity < 0 || !Sim.GrowthOn) return;
                    int limit = what == 0 ? Sim.Rules.Equip.Catalogue.Length : Sim.Rules.Materials.Length;
                    if (item >= limit) throw new ProtocolException("drop message names " + (what == 0 ? "item " : "material ") + item + "; there are " + limit);
                    if (what == 0) Sim.SubmitDropGear(s.Entity, item); else Sim.SubmitDropMaterial(s.Entity, item);
                    break;
                }
                case Proto.CUseElement:
                {
                    int dim = r.U8(), on = r.U8();
                    r.Done();
                    if (dim >= Rog.Dims || on > 1) throw new ProtocolException("use-element message names dimension " + dim + " and target " + on + "; allowed 0 to " + (Rog.Dims - 1) + " and 0 or 1");
                    if (s.Entity < 0) return; // 不在场：正常情况，丢弃
                    Sim.SubmitUseElement(s.Entity, dim, on == 1); // 带没带着、满没满级由模拟判
                    break;
                }
                default:
                    throw new ProtocolException("unknown message type " + type + " (" + len + " bytes)");
            }
        }

        void Join(Session s, int faction)
        {
            int e = Sim.JoinPlayer(faction, s.Unit);
            if (e < 0)
            {
                // 席位被陪练机器人占着：让出一个（优先让出玩家想进的一方）
                int pick = -1;
                for (int i = 0; i < controllers.Count; i++) if (controllers[i].Seat >= 0 && (faction < 0 || controllers[i].View.Faction == faction)) { pick = i; break; }
                if (pick >= 0) { Sim.LeavePlayer(controllers[pick].Seat); controllers.RemoveAt(pick); e = Sim.JoinPlayer(faction, s.Unit); }
            }
            if (e < 0) { var w = new W(buf); w.U8(Proto.SFull); SendTo(s, w.N, 0); return; }
            s.Entity = e; s.Faction = Sim.E[e].Faction; s.Epoch++; s.LastInSeq = 0;
            if (PlayerEntered != null) PlayerEntered(s.Id);
            if (Sim.GrowthOn) Sim.Wear(e, s.Saved); // 进场就穿上存着的那一身（没有成长线的规则集里只用得上它的主武器：Unit）
        }

        /// <summary>
        /// 握手的回复：u8 协议版本、u8 入场序号、u16 自己的实体（NoEntity 为观战）、u8 阵营（255 为无）、u32 服务器 tick、
        /// u16 实体总数（客户端按它分配）、规则集的身份（Proto.WriteRuleSet）。随后发地形。
        /// </summary>
        /// <summary>
        /// 装备的回执，走可靠通道：换装的结果与原因、此刻穿着的整身装备（没穿过为空）；withInventory 时带上仓库清单（入场时发一次）。
        /// </summary>
        void SendGear(Session s, WearResult result, string why, bool withInventory, double nowMs)
        {
            if (s.Entity < 0 || !Sim.GrowthOn) return;
            var w = new W(buf);
            w.U8(Proto.SGear); w.U8((int)result); w.Text(why ?? "");
            var worn = Sim.Worn[Sim.SlotOf[s.Entity]];
            w.Text(worn != null ? worn.ToString() : "");
            w.U8(withInventory ? 1 : 0);
            if (withInventory) { WriteBag(ref w, s); s.BagSerialSent = Sim.BagSerial[Sim.SlotOf[s.Entity]]; }
            SendTo(s, w.N, nowMs);
        }

        /// <summary>这名玩家背包里的装备：件数与各一段装备文本（有几件写几遍）。背包在模拟里（Simulation.Bag），这里只是把它写出去。</summary>
        void WriteBag(ref W w, Session s)
        {
            int q = Sim.SlotOf[s.Entity];
            int[] bag = Sim.Bag[q], pack = Sim.Pack[q];
            string[] catalogue = Sim.Rules.Equip.Catalogue;
            int n = 0;
            for (int k = 0; k < bag.Length; k++) n += bag[k] + pack[k];
            w.U16(n);
            for (int k = 0; k < bag.Length; k++) for (int c = 0; c < bag[k] + pack[k]; c++) w.Str(catalogue[k]);
            // v40：背包用了几格、一共几格；这一局捡到、放在背包里的装备（清单里的序号，有几件写几遍）
            w.U8(Sim.PackUsed(q)); w.U8(Sim.Rules.Equip.PackSlots);
            int held = 0;
            for (int k = 0; k < pack.Length; k++) held += pack[k];
            w.U8(held);
            for (int k = 0; k < pack.Length; k++) for (int c = 0; c < pack[k]; c++) w.U16(k);
        }

        /// <summary>背包变了（扔了一件、捡了一件）：把新的背包发给他，走可靠通道。</summary>
        void SendBagIfChanged(Session s, double nowMs)
        {
            if (s.Entity < 0 || !Sim.GrowthOn) return;
            int serial = Sim.BagSerial[Sim.SlotOf[s.Entity]];
            if (serial == s.BagSerialSent) return;
            s.BagSerialSent = serial;
            var w = new W(buf);
            w.U8(Proto.SBag); WriteBag(ref w, s);
            SendTo(s, w.N, nowMs);
        }

        void SendWelcome(Session s, double nowMs)
        {
            var w = new W(buf);
            w.U8(Proto.SWelcome); w.U8(Proto.Version); w.U8(s.Epoch & 255);
            w.U16(s.Entity >= 0 ? s.Entity : Proto.NoEntity);
            w.U8(s.Faction >= 0 ? s.Faction : 255);
            w.U32((uint)Sim.Tick);
            w.U16(Sim.Count);
            Proto.WriteRuleSet(ref w, Rules);
            SendTo(s, w.N, nowMs);
            SendTerrain(s, nowMs);
            for (int u = baseUnits; u < Rules.Units.Length; u++) if (Rules.Units[u].Form == 0) SendVehicleDef(s, u, nowMs);   // 全开那一种形态由客户端跟着加   // 这一局里已经造过的载具单位（中途进来的人也要有，ARC-R250）
            SendGear(s, WearResult.Ok, "", true, nowMs); // 入场的玩家：仓库清单与此刻穿着的装备
        }

        /// <summary>
        /// 地形，走可靠通道。由地貌生成的地形只发“是哪一张”与当前水位（Proto.WriteLandform），客户端自己生成；
        /// 其余的发位图：按 Proto.WriteTerrainChunk 分片（大场地一条消息装不下）。
        /// </summary>
        void SendTerrain(Session s, double nowMs)
        {
            if (Rules.LandformTerrain)
            {
                var lw = new W(buf);
                Proto.WriteLandform(ref lw, Rules, Sim.Terrain);
                SendTo(s, lw.N, nowMs);
                return;
            }
            if (terrainBits == null || terrainVersionSent != Sim.Terrain.Version) { terrainBits = Sim.Terrain.PackBits(); terrainVersionSent = Sim.Terrain.Version; }
            for (int at = 0; at < terrainBits.Length; )
            {
                var w = new W(buf);
                at += Proto.WriteTerrainChunk(ref w, Sim.TerrainIndex, Sim.Terrain.N, terrainBits, at);
                SendTo(s, w.N, nowMs);
            }
        }

        /// <summary>一种载具单位的蓝图（SVehicleDef），走可靠通道。</summary>
        void SendVehicleDef(Session s, int unit, double nowMs)
        {
            var w = new W(buf);
            w.U8(Proto.SVehicleDef); w.U16(unit); w.Text(Rules.Units[unit].Vehicle.ToText());
            SendTo(s, w.N, nowMs);
        }

        /// <summary>按编号取一辆玩家存过的载具的蓝图文本（服务器从它的存储里取；没有返回 null）。没设的宿主造不了载具。</summary>
        public Func<string, string> VehicleSource;
        int baseUnits;   // 开局时规则集里有几种单位；之后加的都是对局里造的载具

        void SendTo(Session s, int len, double nowMs) { SendTo(s, len, nowMs, false); }

        void SendTo(Session s, int len, double nowMs, bool unreliable)
        {
            s.BytesDown += len;
            if (unreliable)
            {
                if (s.DownD.Enabled) s.DownD.Enqueue(buf, len, nowMs);
                else ((IUnreliableOutbox)s.Out).SendUnreliable(buf, len);
            }
            else if (s.Down.Enabled) s.Down.Enqueue(buf, len, nowMs);
            else s.Out.Send(buf, len);
        }

        static bool HasUnreliable(Session s) { var u = s.Out as IUnreliableOutbox; return u != null && u.UnreliableReady; }

        /// <summary>把到了时间的上行、下行数据放行。可以比 Tick 调得更密，放行时间更准。</summary>
        public void Pump(double nowMs)
        {
            byte[] d;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                while (s.Up.TryDequeue(nowMs, out d)) Handle(s, d, d.Length, nowMs);
                while (s.UpD.TryDequeue(nowMs, out d)) Handle(s, d, d.Length, nowMs);
                while (s.Down.TryDequeue(nowMs, out d)) s.Out.Send(d, d.Length);
                while (s.DownD.TryDequeue(nowMs, out d)) { var u = s.Out as IUnreliableOutbox; if (u != null && u.UnreliableReady) u.SendUnreliable(d, d.Length); }
            }
        }

        public void Tick(double nowMs)
        {
            long t0 = Stopwatch.GetTimestamp();
            ExpireParked(nowMs);
            Pump(nowMs);
            if (Rules.RematchAfterSec > 0f && Sim.Ended)
            {
                if (endedAtMs < 0) endedAtMs = nowMs;
                else if (nowMs - endedAtMs >= Rules.RematchAfterSec * 1000.0) Rematch(nowMs);
            }
            MaintainBots();
            long t1 = Stopwatch.GetTimestamp();
            for (int i = 0; i < controllers.Count; i++) controllers[i].Brain.Think(controllers[i].View, Sim);
            long t2 = Stopwatch.GetTimestamp();
            tickEvents.Clear();
            Sim.Step();
            long t3 = Stopwatch.GetTimestamp();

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
                for (int i = controllers.Count - 1; i >= 0; i--) if (controllers[i].Seat == ent) controllers.RemoveAt(i);
            }

            bool terrainChanged = Sim.Terrain.Version != terrainVersion;
            terrainVersion = Sim.Terrain.Version;
            for (int i = 0; i < sessionList.Count; i++)
            {
                var s = sessionList[i];
                if (!s.Hello) continue;
                if (terrainChanged) SendTerrain(s, nowMs);
                SendBagIfChanged(s, nowMs);
                if (Sim.Tick % Rules.SnapshotEveryTicks == 0)
                {
                    if (HasUnreliable(s))
                    {
                        // 状态走不可靠通道；事件不能丢，单独走可靠通道
                        var w = new W(buf); Proto.WriteSnapshot(ref w, Sim, s.Entity, s.Faction, null);
                        SendTo(s, w.N, nowMs, true);
                        w = new W(buf); w.U8(Proto.SEvents); w.U32((uint)Sim.Tick);
                        if (Proto.WriteEvents(ref w, tickEvents, s.Entity, Rules.ArenaSize) > 0) SendTo(s, w.N, nowMs, false);
                    }
                    else { var w = new W(buf); Proto.WriteSnapshot(ref w, Sim, s.Entity, s.Faction, tickEvents); SendTo(s, w.N, nowMs); }
                    s.Snapshots++;
                }
            }
            Pump(nowMs);
            TicksAi += t2 - t1; TicksSim += t3 - t2; TicksNet += (t1 - t0) + (Stopwatch.GetTimestamp() - t3);
        }

        /// <summary>陪练机器人轮流使用的单位：默认就是玩家可选的那几种（唯一的名单在 MatchRuleSet.PlayerUnits）。</summary>
        public int[] BotUnits = (int[])MatchRuleSet.PlayerUnits.Clone();

        void MaintainBots()
        {
            int humans = 0, sparring = 0;
            for (int i = 0; i < sessionList.Count; i++) if (sessionList[i].Entity >= 0) humans++;
            for (int i = 0; i < controllers.Count; i++) if (controllers[i].Seat >= 0) sparring++;
            // 主动 PvE：陪练机器人是补位的，不算小队成员（PVE-63）。小队到齐、开战之后才补进来，否则它们先占了席位，对局在真人进场前就开战、真人反被拒之门外
            if (Rules.Pve.Active && Sim.Phase == PvePhase.None && humans < Rules.Pve.Party) return;
            int want = Math.Min(WantedBots, Sim.SlotEntity.Length - humans);
            while (sparring < want)
            {
                int unit = BotUnits[sparring % BotUnits.Length];
                int e = Sim.JoinPlayer(-1, unit);
                if (e < 0) break;
                if (Sim.GrowthOn)
                {
                    // 代打队友：随机带一种副武器，防具穿它的一套（A 或 B 随机，4 件），项链是一条与主武器相符的特性项链（EQP-67、EQP-68）
                    var pick = new Rng(Rules.Seed * 31 + e * 7919 + 17);
                    int sec = pick.Range(0, (int)SecondaryKind.Station + 1);
                    Sim.Wear(e, Rules.Equip.BotOutfit(unit, sec, pick.Range(0, 2), pick.Range(0, 5), pick.Range(0, 20)));
                }
                controllers.Add(new Ctl { Seat = e, Brain = new BotIndividual(e, botDiff, 7919 * (e + 1) + Sim.Tick), View = new WorldView(Sim, Sim.E[e].Faction) });
                sparring++;
            }
        }
    }

    /// <summary>PvE 对局结束时的结算（ArenaHost.PveSettled）。</summary>
    public sealed class PveSettlement
    {
        /// <summary>（连接编号、他背包里的素材）：只有结束时还在场的玩家（ARC-R314、R319）。</summary>
        public List<KeyValuePair<int, int[]>> Packs;
        /// <summary>送给地主的素材：守方胜、产区有主人时地上没捡的（EQP-65.6、ARC-R319）；否则全是 0。</summary>
        public int[] Landlord;
        /// <summary>每栋结束时的耐久（0 到 1，按建筑编号；ARC-R324 打坏多少留多少）。</summary>
        public float[] BuildingHealth;
        /// <summary>局内维修花掉的素材（带小数，ARC-R329）。</summary>
        public float[] RepairSpent;
    }
}
