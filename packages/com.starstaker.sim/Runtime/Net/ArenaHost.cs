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
        // 面对面交易（ArenaHost.Trade.cs）：窗口开着的对方、我发起了在等回答的人、向我发起的人（都是连接编号，-1 没有）；我放进窗口的；我确认了没有
        public int TradeWith = -1, TradeAsk = -1, TradeAskedBy = -1; public TradeOffer TradeGive = new TradeOffer(); public bool TradeOk;
        // 拼装台（ArenaHost.Assembly.cs）：正在拼的那一份（每种一份 Drafts，第一次拼那一种时从服务器取）、在不在拼、在看谁拼（连接编号，-1 没有）、问过的好友关系（按对方身份）
        public AssemblyDraft Draft; public readonly AssemblyDraft[] Drafts = new AssemblyDraft[AssemblyDraft.Kinds]; public bool Assembling; public LooseFort Loose; /* 产区里现场拼、抬着的那一座（ArenaHost.Loose.cs） */ public int Watching = -1; public AssemblySpot AsmAt; public readonly System.Collections.Generic.Dictionary<string, bool> FriendOf = new System.Collections.Generic.Dictionary<string, bool>();
        public bool TrialWorn;       // 上一个 tick 身上穿着试验箱领的临时装备（ArenaHost.Gear.cs 的 TrackTrialKit：从穿着变成没穿着，就把现在这一身发给他）
        public int Faction = -1;
        public bool Hello;
        public string Nickname;      // 他的昵称（服务器按登录给的，SetSessionName；头顶显示，TPL-R177）；没有登录的（代打、测试）是 null。和握手里客户端自报的 Name 不是一回事
        public Loadout Saved;        // 这名玩家存着的那一身装备（上一次对局结束时身上的；第一次来是 Equip.FirstLoadout）：进场就穿上。Unit 是它的主武器
        /// <summary>这名玩家有的每一件装备的文本（服务器在入场前交进来，SetOwnedGear；跟着他扔、捡随时改）；null 是没交：仓库里是整张测试清单（测试、自动对局）。</summary>
        public System.Collections.Generic.List<string> Owned;
        public string Name = "";
        public int Unit;
        /// <summary>这条连接是谁（服务器按登录或访客标识给的，SetSessionKey）；没有为 null。人进了建筑的内部世界、断开外面这条连接时，按它把身体停放着（ARC-R203）。</summary>
        public string Key;
        /// <summary>坐船来时自己挑的落点（产区里的坐标，服务器按连接地址里的 land= 给的，SetArrival）；Arrives 为 false 是没挑。</summary>
        public Vec2 Arrive; public bool Arrives;
        /// <summary>上一次当场建造的请求是什么时候（毫秒；限频用，BuildRules.RequestGapSec）。</summary>
        public double LastBuildMs = double.NegativeInfinity;
        public readonly LinkEmulator Up, Down; // 可靠通道的上行（客户端到服务器）、下行
        public readonly LinkEmulator UpD, DownD; // 不可靠通道的上行、下行
        public uint LastInSeq;       // 已收下的最新输入序号（不可靠通道上每个包带多条输入，靠它去重）
        public long BytesDown, BytesUp;
        public int Snapshots;
        public int[] GarageSent;       // 上一次发给他的停车场里收着的车（SGarage）；变了才重发
        public int ShowcaseSent = -2;  // 上一次发给他的展示位上的模特（SGarage）
        public int[] FundsSent;        // 上一次发给他的“能拿来建造的素材”（SFunds）；变了才重发
        public int BagSerialSent = -1; // 背包上一次发给他时的序号（Simulation.BagSerial）；不同了就重发。背包本身在模拟里（Simulation.Bag）
        public int Epoch;            // 每次入场加一。客户端在输入里带回，用来丢弃上一次入场时还在路上的输入
        public Session(int id)
        {
            Id = id; Up = new LinkEmulator(id * 4 + 1); Down = new LinkEmulator(id * 4 + 2);
            UpD = new LinkEmulator(id * 4 + 3) { Datagram = true }; DownD = new LinkEmulator(id * 4 + 4) { Datagram = true };
        }
    }

    public sealed partial class ArenaHost : IEventSink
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
        public const float SparringEvadeRange = 4f;     // PvE 里的机器人队友：这么近的范围里有怪在近战前摇就走开（占位，与自动测试的“有操作”打法相同）
        /// <summary>PvE 里代打队友的追踪范围：与没有指令的机器人同一个数（ARC-R469），从堡垒中心量。</summary>
        public static float PveBotLeash(MatchRuleSet rules) { return rules.Pve.Fort.HalfSize + rules.Pve.RobotLeashOutside; }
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
            botDiff.Pathfind = rules.LandformTerrain;   // 对称地貌（小队、双船）也是生成出来的地形：目标（旗、对方的船）在随机墙的另一头，直走会顶在墙上
            if (rules.Pve.Active) { botDiff.RoamSpread = rules.Pve.Fort.HalfSize + SparringPatrolOutside; botDiff.EvadeWindupRange = SparringEvadeRange; botDiff.LeashRange = PveBotLeash(rules); botDiff.UseGrowth = true; }   // 代打队友与机器人同一个追踪范围（ARC-R469）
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
            AddPvpCommanders();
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
            ReleaseWarehouses();   // 上一局押着的仓库先放开（出错重开时上一局没结算）；还在的人进新的一局时再押上（TPL-R59）
            leftEarly.Clear();
            var p = Rules.Params;
            p.Seed++;
            Rules = MatchRuleSet.Create(Rules.Name, p);
            gearAnnounced.Clear();   // 新的规则集：装备表回到了清单原样，进场的人再各自加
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
                // 按玩家的身份（SetSessionKey）；身体停在建筑的内部世界里的人也算在场（代码审查 2026-12-14 B9）。没带身份的人没有仓库
                var carried = new List<PveCarry>();
                for (int i = 0; i < sessionList.Count; i++)
                {
                    var s = sessionList[i];
                    if (s.Entity >= 0 && s.Key != null) carried.Add(CarriedBy(s.Key, s.Entity, true));
                }
                foreach (var kv in parked) carried.Add(CarriedBy(kv.Key, kv.Value.Entity, true));
                bool anyone = parked.Count > 0;
                for (int i = 0; i < sessionList.Count && !anyone; i++) anyone = sessionList[i].Entity >= 0;
                // 所有玩家都已经退出（ARC-R332）：不结算，产区回到开打之前（房间空了几秒就关，这里管的是空着的时候刚好打完）。
                // 各人背包里的在他退出时已经带走了（ARC-R364，LeaveMatch）
                if (anyone) AddSpent(carried);   // 早走的人建造花的也在这时结（没人在场就不结，ARC-R332）
                int kept;
                if (anyone) PveSettled(new PveSettlement { DefendersWon = Sim.Phase == PvePhase.Won, Carried = carried, LandlordGear = LandlordGearTexts(), LandlordCoins = Sim.LandlordCoins, Landlord = (int[])Sim.LandlordMaterials.Clone(), BuildingHealth = Sim.FortBuildingHealth(),
                    BuiltLayout = Rules.Pve.Build.Enabled && Sim.FortLayout != null ? Sim.FortLayout.ToText() : null, BuiltPartHealth = Rules.Pve.Build.Enabled ? Sim.FortPartHealth() : null,
                    Kept = new ZoneKeeps { Robots = UnitNames(Sim.KeptRobotUnits()), Vehicles = VehicleTexts(Sim.KeptVehicleUnits(out kept)), Shown = kept, ShownByLandlord = Sim.ShownByLandlord,
                        RobotShown = Sim.ShowcaseUnit >= 0 ? Rules.Units[Sim.ShowcaseUnit].Name : null },
                    LandlordRefund = (int[])Sim.LandlordRefund.Clone() });
                ReleaseWarehouses();   // 结算完了：押着的仓库都放开（TPL-R59）
            }
        }

        /// <summary>PvE 对局结束时交给服务器的（ARC-R314、R324、R329）：服务器按玩家的身份送进各自的仓库，地上的送进产区主人的仓库，损伤存进产区，局内修花的从仓库扣。</summary>
        public Action<PveSettlement> PveSettled;
        /// <summary>
        /// 一名玩家在 PvE 对局打完之前退出（ARC-R364，用户 2026-12-14“没打完也能带走背包里的，包括钱”）：他背包里的素材、捡到的钱交给服务器送进他自己的仓库和钱包。
        /// 建筑、花掉的素材不在这里：都退出了就回滚（ARC-R332）。打完以后才走的人已经在 PveSettled 里结过，不再给。
        /// </summary>
        public Action<PveCarry> PveLeft;

        /// <summary>settle：对局打完了的结算——连同他这一局建造净花掉的（没打完就走的不带：见 RememberSpent、ARC-R332）。</summary>
        PveCarry CarriedBy(string key, int entity, bool settle = false)
        {
            int q = Sim.SlotOf[entity];
            return new PveCarry { Player = key, Materials = Sim.TakeHomeMaterials(q), Coins = Sim.CoinsOf[q], Spent = settle && Rules.Pve.Warehouse ? (int[])Sim.BuildSpentOf[q].Clone() : null, Repair = settle && Rules.Pve.Warehouse ? (float[])Sim.RepairSpentOf[q].Clone() : null };
        }

        /// <summary>一名玩家离开这一局（断开、或停放着等不到）：PvE 没打完的先让他把背包带走（ARC-R364），再从对局里拿掉。key 为 null 的人没有仓库。</summary>
        void LeaveMatch(string key, int entity)
        {
            // 仓库押到打完的只有地主（TPL-R75 第 4 条“只有地主的仓库需要在对战中冻结，其他人就是进进出出而已”，选“乙”）：
            // 别人离开时这一局建造、维修花的和背包一起当场结清（CarriedBy 的 settle），仓库随后放开；地主花的照旧记着，打完一起结、都走了没打完就不结（ARC-R332）
            bool now = key != null && Rules.Pve.Active && !Sim.Ended && PveLeft != null && Sim.E[entity].Deployed, landlord = HeldToTheEnd(key);
            if (now) { PveLeft(CarriedBy(key, entity, !landlord)); Sim.EmptyPockets(entity); }   // 带走了的从席位上清掉：再进同一个席位不会再带一次（审查 S3）
            if (landlord || !now) RememberSpent(key, entity);
            ReleaseIfSettled(key);
            Sim.LeavePlayer(entity);
        }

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
            LetGo(s, lastNowMs);   // 抬着的那一座放回原处（ArenaHost.Loose.cs）
            if (s.Entity >= 0)
            {
                // 人进了建筑的内部世界（ARC-R212）：客户端断开外面这条连接、去连里面的房间；身体留在外面原地，停放着等他回来
                if (s.Key != null) returning.Remove(s.Key);
                if (s.Key != null && Sim.IsAway(s.Entity) && !parked.ContainsKey(s.Key))
                    parked[s.Key] = new Parked { Entity = s.Entity, DeadlineMs = innerStarted.Remove(s.Key) ? double.MaxValue : lastNowMs + ParkWaitInnerSec * 1000.0 };
                else LeaveMatch(s.Key, s.Entity);
            }
            sessions.Remove(id); sessionList.Remove(s);
            ReturnLooseIfEmpty();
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
        public void SetSessionName(int id, string name) { var s = GetSession(id); if (s != null) s.Nickname = name; }
        /// <summary>这条连接的玩家坐船来时自己挑的落点（入场前给）。</summary>
        public void SetArrival(int id, Vec2 at) { var s = GetSession(id); if (s != null) { s.Arrive = at; s.Arrives = true; } }
        /// <summary>停放着的身体有几个（房间里没有连接、但有人在内部世界里时，房间不能关）。</summary>
        public int ParkedCount { get { return parked.Count; } }
        /// <summary>key 这个人的身体停放在这一局、人在第几栋的内部世界里；不是返回 -1。服务器按它找到开哪一栋的内部房间。
        /// 两条连接的先后不一定：客户端连里面的房间可能比服务器处理完“断开外面”还早——这时他外面的连接还挂着、身体已经在里面，也算。</summary>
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
            foreach (string k in gone) { LeaveMatch(k, parked[k].Entity); parked.Remove(k); }
            ReturnLooseIfEmpty();
        }

    }

    /// <summary>一名玩家带出对局的东西（一人一份；以后装备、元素带出也加在这里）：背包里的素材（按素材序号）、这一局捡到的货币（ARC-R345）。</summary>
    public sealed class PveCarry
    {
        public string Player; public int[] Materials; public int Coins;
        /// <summary>这一局当场建造净花掉的素材（按素材序号；拆了别人放的会是负的），从他的仓库扣；null 是没有（TPL-R21）。</summary>
        public int[] Spent;
        /// <summary>这一局他修堡垒花掉的素材（带小数，ARC-R329；TPL-R35：从修的那个人的仓库扣）。整份从仓库扣、零头记着（ARC-R333）；null 是没有。</summary>
        public float[] Repair;
    }

    /// <summary>PvE 对局结束时的结算（ArenaHost.PveSettled）。</summary>
    public sealed class PveSettlement
    {
        /// <summary>守方赢了（打死了首领；没有堡垒的那种 PvE 也是打死首领算赢，ARC-R322）。占领无主产区的那一局看它（STN-R51）。</summary>
        public bool DefendersWon;
        /// <summary>守方胜时地上没捡的装备（EQP-65：直接送进地主的仓库）：每件一段文本。</summary>
        public string[] LandlordGear = new string[0];
        /// <summary>每人带出对局的东西：结束时还在场的、带着身份的玩家，身体停在内部世界里的也算（ARC-R314、R319）。</summary>
        public List<PveCarry> Carried = new List<PveCarry>();
        /// <summary>地上没捡的钱里按没捡的素材同一条规矩送给地主的（ARC-R345）。</summary>
        public int LandlordCoins;
        /// <summary>送给地主的素材：守方胜、产区有主人时地上没捡的（EQP-65.6、ARC-R319）；否则全是 0。</summary>
        public int[] Landlord;
        /// <summary>每栋结束时的耐久（0 到 1，按建筑编号；ARC-R324 打坏多少留多少）。</summary>
        public float[] BuildingHealth;
        /// <summary>
        /// 当场建造的对局（占领无主产区）结束时产区里立着的那一座（蓝图文字；什么都没建是 null）和每块零件的耐久（0 到 1）：占领成功时存进这一号产区（TPL-R04、R37）。
        /// 还在建的照当时涨到的血量记；被打成废墟的是 0。别的对局是 null。
        /// </summary>
        public string BuiltLayout; public float[] BuiltPartHealth;
        /// <summary>
        /// 打完时留在产区上的机器人（兵种的名字）和载具（蓝图文字），对局模版 5f-3（TPL-R17、R37、R41）：服务器存进这一号产区，下一局开局时摆回来（ArenaHost.PlaceKept）。
        /// 守自己产区的 PvE 不论输赢都存；占领对局只在占领成功时存。
        /// </summary>
        public ZoneKeeps Kept = new ZoneKeeps();
        /// <summary>拆掉的上一局留下来的车退的素材（产区最多 16 台，TPL-R47；付钱的人不在这一局的账上）：进产区主人的仓库（按素材序号；不是谁的产区就没人收）。</summary>
        public int[] LandlordRefund = new int[0];
    }
}
