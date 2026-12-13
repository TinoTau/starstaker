// 客户端联网核心（不依赖 Unity）：自己角色的预测与校正、其他单位的插值、命中与闪避的一致性统计。
// Unity 客户端和无头测试客户端用的是同一份代码，所以测试程序量出来的就是玩家会遇到的行为。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim.Net
{
    public sealed class NetMetrics
    {
        public int Inputs, Snapshots;
        public int Corrections, LargeCorrections;       // 预测与服务器不一致的次数（>5 厘米 / >50 厘米）
        public int Warps;                               // 被传送装置送走的次数：服务器送的，预测不做，不算在上面
        public double CorrectionSum, CorrectionMax;
        public readonly List<float> RttMs = new List<float>(4096);      // 输入发出到服务器确认的时间
        public readonly List<float> SnapGapMs = new List<float>(4096);  // 相邻两个快照到达的间隔
        public int RenderSamples, RenderStarved;        // 画面采样次数 / 其中没有新数据可插值（别人会定住）的次数
        public double StarvedMsSum;
        public int ShotDodged, ShotBlocked, ShotGone;  // 我瞄中的出手里：被对方闪避 / 被掩体挡住 / 目标先死了（都会明确告诉玩家，不算争议）
        public int Shots, ShotAgree, ShotClientOnly, ShotServerOnly; // 自己的出手：两边都判中 / 只有客户端看着中 / 只有服务器判中
        public int IncomingAgree, IncomingDisagree, IncomingUnseen, IncomingPhantom; // 飞向自己的弹道：闪避判定一致 / 不一致 / 服务器判了但画面上没碰到 / 画面上碰到但服务器没判
        public int Deaths, Kills;

        public static float Pct(List<float> v, double p)
        {
            if (v.Count == 0) return 0;
            var a = v.ToArray(); Array.Sort(a);
            return a[Math.Min(a.Length - 1, (int)(a.Length * p))];
        }
    }

    public struct RemoteEntity
    {
        public bool Present, Alive, Golden, Safe, Dodging, Hidden;
        public EntityKind Kind;          // 玩家、机器人还是怪物
        public int Faction, Unit, Kills, Deaths, RoundKills; // 击杀与死亡只有玩家有
        public int Room;                 // 在哪个房间（隐形的为 0，不可信）
        public Vec2 Pos; public float Y; public float Facing; public float Shield01;
        public bool Beam; public int BeamTarget;
        public float Size;               // 体型倍数（1 为正常；被肉鸽范围 6 级缩小时小于 1）
        public bool Staggered; public bool Windup; // 正在发射激光；BeamTarget 为 -1 表示没照到人
        public bool Chute, RocketUp, RocketDash, NoPower;   // 打着降落伞、火箭跳正往上冲、火箭冲刺当中、开着的车断了电（ARC-R289：画别人的车）
    }

    public struct RemoteProjectile { public int Id, Room, Weapon, Owner; public Vec2 Pos; public float Y; public float Angle; }

    public struct ClientEvent { public MatchEventType Type; public int A, B, D, P; public uint C; public float V, X, Z; public double TimeMs; } // A、B 为 -1 表示“没有”；X、Z 是事件发生的位置（米）

    public sealed class ClientCore
    {
        // ---- 配置 ----
        public int InterpDelayMs = 66;    // 占位：其他单位的显示延后量（两个快照的间隔）
        public float CorrectionEps = 0.05f;
        /// <summary>敌方弹道按“我的输入生效的那一刻”显示，而不是延后显示。这样看到子弹快到了再闪，和服务器的判定一致。</summary>
        public bool ProjectileLead = true;
        /// <summary>不可靠通道已就绪：每个输入包带上最近的若干条输入，丢了的包由后面的包补上。由使用者在通道打开后置位。</summary>
        public bool Unreliable;
        public int Redundancy = 8;

        // ---- 会话状态 ----
        public bool Welcomed, Full;
        /// <summary>非 0：服务器拒绝了握手或入场请求（Proto.Reject*），RejectText 是给人看的原因。握手被拒后服务器不会再发别的，使用者应当停下来把原因显示出来。</summary>
        public int Rejected; public string RejectText = "";
        public int Entity = -1, Faction = -1;
        /// <summary>服务器上的实体总数（握手时给出）。实体编号从 0 到 EntityCount - 1；遍历画面上的单位就按它。</summary>
        public int EntityCount;
        public int RemovedReason;        // 非 0：刚被移出（ARE-21）
        // ---- 装备（SGear）----
        public int BagSeq;                         // 每收到一次“背包变了”加一
        public int PackUsed, PackSlots;            // 背包用了几格、一共几格（EQP-65）
        public int[] PackGear = new int[0];        // 这一局捡到、放在背包里的装备：装备清单里的序号，每件一项
        public string[] Inventory = new string[0]; // 仓库里的装备，每件一段文本（Loadout.cs 的写法）
        public string Worn = "";          // 此刻穿着的整身装备的文本；空：没有穿过具体的装备
        public WearResult GearResult; public string GearReason = ""; // 最近一次换装的结果与原因
        public int GearSeq;              // 每收到一次回执加一（界面据此刷新）
        public MatchRuleSet Rules;
        public Terrain Terrain;
        /// <summary>内部关卡里每件机关的状态（没有机关时为 null）；画面用。</summary>
        public byte[] MechState;
        /// <summary>每把钥匙此刻在哪（不是钥匙的那几项没有意义）。</summary>
        public Vec3[] MechKeyAt;
        public int TerrainIndex, TerrainVersionSeen;
        public int ServerTick, RoundIndex, RoundTicksLeft, TerrainTicksLeft;
        /// <summary>内部关卡（快照里带的，ARC-R190、R201）：全队开到的检查点（-1 起点）、按下停止按钮的人（-1 还没有）。中途进来的人也一样知道。</summary>
        public int InnerCheckpoint = -1, InnerClearedBy = -1;
        public bool InnerCoverUp;   // 停止按钮的保护罩还在（终点区里有守卫，ARC-R206）
        /// <summary>从外面闯进内部世界（ARC-R210、R212、R214）：正在入口旁边倒计时、或此刻在里面的人——实体、饼图几成、在哪一栋里面（-1 不在）。画饼图和半透明的身体用。</summary>
        public int[] InfEntity = new int[0]; public float[] InfProgress = new float[0]; public int[] InfBuilding = new int[0];
        RoomTable rooms = RoomTable.Single(ArenaShape.Flat); // 房间表：握手时由规则集造出（MatchRuleSet.MakeRooms，与服务器同一个函数），地形到了交给 Terrain.SetRooms
        /// <summary>自己所在房间的形状（ARC-R155：客户端按自己所在的房间取）。观战的人在 0 号房间。</summary>
        public ArenaShape OwnShape { get { return rooms.Shape(Predicted.Room); } }
        /// <summary>room 号房间的形状。</summary>
        public ArenaShape ShapeOf(int room) { return rooms.Shape(room); }
        /// <summary>这一局的房间表。</summary>
        public RoomTable Rooms { get { return rooms; } }
        public bool Alive; public float Shield; public int RespawnTicks;
        public double OwnSweepUntilMs;        // 自己的激光横扫画到什么时候
        public float Focus01;                 // 激光聚焦进度（来自服务器）
        public double OwnBeamUntilMs; public int OwnBeamTarget = -1; public float OwnBeamPitch; // 自己这次激光出手的显示
        public MotorState Predicted;
        public MotorResult LastResult;
        public readonly NetMetrics M = new NetMetrics();
        /// <summary>PvE 对局的状态（时钟、阶段、象限、首领部位、地貌事件、能源动物）。只有开了 PvE 对局的规则集里有内容（Pve.Seen）。</summary>
        public PveView Pve;
        public GrowthView Growth;
        /// <summary>自己的护盾上限：机体的、组队的倍率、护盾属性等级（随快照下发；还没收到时按没穿装备算）。与 Simulation.MaxShieldOf 同一个算法。</summary>
        public float OwnMaxShield { get { return Rules.Units[Unit].MaxShield * Rules.Pve.PartyShield(Unit) * Rules.Equip.ShieldMul(Growth.Seen && Growth.Own && Growth.Attrs != null && !Rules.Units[Unit].Drivable ? Growth.Attrs[Attr.Shield] : 0); } }   // 开着车：车的血量，不按装备放大（与 Simulation.MaxShield 同一条）
        public readonly List<ClientEvent> Events = new List<ClientEvent>(); // 由使用者读取后清空

        // ---- 预测历史 ----
        const int Hist = 256;
        readonly InputCmd[] hCmd = new InputCmd[Hist];
        readonly MotorState[] hState = new MotorState[Hist];
        readonly uint[] hSeq = new uint[Hist];
        readonly bool[] hLive = new bool[Hist];
        readonly float[] hView = new float[Hist];
        uint nextSeq = 1;
        uint lastAck;
        float rttAvg;
        int epoch;

        // ---- 插值缓冲 ----
        const int Buf = 64;
        struct Sample { public int Tick; public RemoteEntity E; }
        Sample[][] samples = new Sample[0][];   // 每个实体一圈样本，握手时按服务器的实体总数分配
        int[] sampleHead = new int[0];
        int[] lastSeenTick = new int[0];
        byte[] terrainRx; int terrainRxAt;      // 正在接收的地形位图（分片到达）
        double tickOffsetMs = double.MaxValue; // nowMs - tick*dt 的滑动最小值：估计“这个 tick 最快多久能到”
        double lastSnapAt = -1;
        float dtMs; // 一个 tick 多少毫秒：握手时按服务器的 tick 频率定

        // ---- 弹道 ----
        struct ProjTrack { public int Id, Room, FirstTick, LastTick, Weapon, Owner, Lock; public Vec2 FirstPos, LastPos; public float Y; public float Angle; public bool Touched; }
        readonly List<ProjTrack> projs = new List<ProjTrack>(64);
        readonly Dictionary<int, HitVerdict> visualVerdict = new Dictionary<int, HitVerdict>();
        readonly Dictionary<int, double> visualAt = new Dictionary<int, double>();
        readonly Dictionary<int, double> serverIncoming = new Dictionary<int, double>(); // 服务器已判、画面尚未碰到的弹道

        // ---- 自己出手的预测 ----
        struct Ghost { public int Room; public float Arc; public bool Area; public float Y, VelY; public int Lock; public uint Seq; public Vec2 Pos, Vel; public double DieAt; public int Hit; public bool Done; public double FiredAt; public bool ServerHit; public int ServerTarget; public bool Melee; }
        readonly List<Ghost> ghosts = new List<Ghost>(32);
        const double ShotTimeoutMs = 2500;
        const float ProjTrackKeepSec = 1.5f; // 服务器不再报告的弹道，记录再留这么久（用来比对闪避判定），然后丢弃

        // ------------------------------------------------------------------ 发送
        /// <summary>
        /// 入场。带什么主武器、副武器、防具不在这条消息里：服务器按玩家存着他上一次对局结束时身上的那一身，进场就穿上（EQP-69）；第一次来是一把单手剑。
        /// </summary>
        public int WriteHello(byte[] dst, int side, int tier, string name)
        {
            if (name.Length > Proto.MaxNameChars) name = name.Substring(0, Proto.MaxNameChars); // 名字只用来显示：取前面这么多个字符
            var w = new W(dst);
            w.U8(Proto.CHello); w.U8(Proto.Version); w.U8(side); w.U8(tier); w.Str(name);
            return w.N;
        }

        /// <summary>把己方的信标（运兵舱落点，同时是集合点）放到 pos（PvE）。服务器按“堡垒旁或己方机器人附近”校验，不合法时发 PodRefused 事件。</summary>
        public int WriteBeacon(byte[] dst, Vec2 pos)
        {
            var w = new W(dst); w.U8(Proto.CBeacon); w.F32(pos.X); w.F32(pos.Z);
            return w.N;
        }

        /// <summary>给机器人下指令（GDD-06-R012）。robots 为 null 或空是己方全部（最多 255 台）；pos 是移动的终点、巡逻的另一端、维修的地点；target 用于攻击与跟随。</summary>
        public int WriteRobotOrder(byte[] dst, RobotOrderKind kind, System.Collections.Generic.IList<int> robots, Vec2 pos, int target)
        {
            int n = robots == null ? 0 : Math.Min(255, robots.Count);
            var w = new W(dst); w.U8(Proto.CRobotOrder); w.U8((int)kind); w.U8(n);
            for (int k = 0; k < n; k++) w.U16(robots[k]);
            w.F32(pos.X); w.F32(pos.Z); w.U16(target + 1);
            return w.N;
        }

        /// <summary>用掉带着的一个肉鸽元素，给主武器（onSecondary 为假）或副武器的那个维度升一级。</summary>
        public int WriteUseElement(byte[] dst, int dim, bool onSecondary)
        {
            var w = new W(dst); w.U8(Proto.CUseElement); w.U8(dim); w.U8(onSecondary ? 1 : 0);
            return w.N;
        }

        readonly MotorField field = new MotorField();
        /// <summary>
        /// 预测自己的移动时用的“场上会挡人、拉人的实体”：取自最近一次快照里的副武器实体，与服务器给玩家用的是同一种数据（Simulation.Field）。
        /// 快照里的位置、尺寸是量化过的，又晚一点，所以贴着掩体边上走偶尔会被服务器校正一小下；看不见的敌方引力雷不在快照里，被它拉动只能靠校正。
        /// </summary>
        public MotorField FieldNow()
        {
            field.Clear();
            if (!Growth.Seen || Growth.Obj == null) return field;
            for (int k = 0; k < Growth.Objects; k++)
            {
                var o = Growth.Obj[k];
                field.Add(new Obstacle { Kind = o.Kind, Flags = o.Flags, Faction = o.Faction, Room = o.Room, Pos = o.Pos, Facing = o.Facing, Width = o.Width, Arc = o.Arc, Body = o.Body, Gravity = o.Gravity, Y = o.Y, Lift = o.Lift, Top = ObjectShape.TopOf(Rules, o.Kind, o.Y, o.Body) });
            }
            return field;
        }

        /// <summary>造一辆自己存过的载具（ARC-R250）：载具的编号。造好了有 VehicleBuilt 事件，造不了有 VehicleRefused。</summary>
        public int WriteBuildVehicle(byte[] dst, string vehicleId)
        {
            var w = new W(dst); w.U8(Proto.CBuildVehicle); w.Text(vehicleId);
            return w.N;
        }

        /// <summary>换装：想穿成的整身装备（Loadout.ToString 的文本）。结果由 SGear 回来。</summary>
        public int WriteWear(byte[] dst, string loadout)
        {
            var w = new W(dst); w.U8(Proto.CWear); w.Text(loadout);
            return w.N;
        }

        /// <summary>选出生点（SQD-11）：point 是 Growth.SpawnPoints 里的序号，下一次出生时生效。</summary>
        public int WriteSpawnChoice(byte[] dst, int point)
        {
            var w = new W(dst); w.U8(Proto.CSpawn); w.U8(point);
            return w.N;
        }

        /// <summary>把背包里的一件装备扔在脚下（EQP-60）：item 是装备清单里的序号（Rules.Equip.CatalogueIndex）。</summary>
        public int WriteDropGear(byte[] dst, int item)
        {
            var w = new W(dst); w.U8(Proto.CDropGear); w.U8(0); w.U16(item);
            return w.N;
        }

        /// <summary>把背包里的一种素材整堆扔在脚下。</summary>
        public int WriteDropMaterial(byte[] dst, int material)
        {
            var w = new W(dst); w.U8(Proto.CDropGear); w.U8(1); w.U16(material);
            return w.N;
        }

        void ReadBag(ref R r)
        {
            int n = r.U16(); var items = new string[n];
            for (int k = 0; k < n; k++) items[k] = r.Str();
            PackUsed = r.U8(); PackSlots = r.U8();
            var held = new int[r.U8()];
            for (int k = 0; k < held.Length; k++) held[k] = r.U16();
            Inventory = items; PackGear = held;
        }

        /// <summary>把带着的一个肉鸽元素扔在脚下给别人。</summary>
        public int WriteDropElement(byte[] dst, int dim)
        {
            var w = new W(dst); w.U8(Proto.CDropElement); w.U8(dim);
            return w.N;
        }

        /// <summary>观战中入场（或被请出场后再进）。身上的装备同 WriteHello：服务器存着的那一身。</summary>
        public int WriteJoin(byte[] dst, int side)
        {
            var w = new W(dst); w.U8(Proto.CJoin); w.U8(side);
            RemovedReason = 0;
            return w.N;
        }

        /// <summary>
        /// 每个客户端 tick（30Hz）调用一次：记录输入、立即在本地执行（预测），并写出要发给服务器的消息。
        /// 返回消息长度；不在场或已死亡时返回 0。
        /// </summary>
        public int Tick(double nowMs, Vec2 move, float aimRad, byte buttons, byte[] dst) { return Tick(nowMs, move, aimRad, buttons, dst, 0f, 0f, true); }

        /// <summary>moveY：升降（-1..1）。autoPitch 为真时俯仰由服务器朝瞄中的目标取（MOBA 视角）；否则用 pitchRad（第一、第三人称）。</summary>
        public int Tick(double nowMs, Vec2 move, float aimRad, byte buttons, byte[] dst, float moveY, float pitchRad, bool autoPitch)
        {
            LastResult = default(MotorResult);
            if (!Welcomed || Entity < 0 || Terrain == null) return 0;
            // 近战突进距离：按我此刻画面上的目标算出，写进输入里；服务器执行同一个数，所以不会被纠正
            float lunge = 0f, lungePitch = 0f;
            if (Alive && (buttons & (InputCmd.Light | InputCmd.Heavy)) != 0)
            {
                var lw = Rules.Weapons[Rules.Units[Unit].Weapon];
                if (lw.LungeMax > 0f && Predicted.LungeCd <= 1 && Predicted.SafeLeft <= 1)
                {
                    var ldir = new Vec2((float)Math.Cos(aimRad), (float)Math.Sin(aimRad));
                    int lt = MeleeTargetOnScreen(Predicted.Pos, Predicted.Y, ldir, lw.Range + lw.LungeMax, nowMs);
                    Vec2 tp;
                    lastEntRt = RenderTick(nowMs);
                    // 前方有目标：冲到刚好够得着的位置，不冲过头；没有目标：照常往前冲
                    lunge = lw.LungeMax;
                    if (lt >= 0) buttons |= InputCmd.LungeTarget;
                    if (lt >= 0 && ScreenPos(lt, out tp))
                    {
                        // 空中突进：连同高度差一起冲向目标（ARN-28）。距离按自己所在处的坐标系算（壳体里两人的“上”方向不同）
                        float lv = 0f; RemoteEntity le; bool lst; Vec2 lrel = OwnShape.Delta(Predicted.Pos, tp); float lrelY = 0f;
                        bool gotLe = GetRemote(lt, lastEntRt, out le, out lst);
                        if (gotLe) OwnShape.Local(Predicted.Pos, Predicted.Y, le.Pos, le.Y, out lrel, out lrelY);
                        float lh = lrel.Len - lw.Range * lw.LungeStopRangeFraction;
                        if (lh < 0f) lh = 0f;
                        bool airborne = Predicted.Y > Terrain.Ground(Predicted.Room, Predicted.Pos.X, Predicted.Pos.Z, Rules.Units[Unit].Radius, Predicted.Y) + PlayerMotor.GroundEps;
                        if (airborne && gotLe) lv = lrelY;
                        lunge = (float)Math.Sqrt(lh * lh + lv * lv);
                        lungePitch = lunge > 1e-3f ? (float)Math.Atan2(lv, lh) : 0f;
                        if (lunge < InputCmd.LungeUnit) lunge = 0f; else if (lunge > lw.LungeMax) lunge = lw.LungeMax;
                    }
                }
            }
            var cmd = InputCmd.From(move, aimRad, buttons, lunge).WithVertical(moveY, pitchRad, autoPitch).WithLungePitch(lungePitch);
            if (Growth.Squad && Growth.SquadWinner >= 0) cmd = cmd.Idle();   // 分出胜负之后不能再操作人物（SQD-12）：与服务器执行的同一条
            if (Alive) cmd = PlayerMotor.GateFlask(cmd, Shield, OwnMaxShield);   // 满护盾不喝血瓶（EQP-51）：与服务器同一个函数
            uint seq = nextSeq++;
            if (Alive)
            {
                var def = Rules.Units[Unit];
                preFirePos = Predicted.Pos; preFireY = Predicted.Y;
                PlayerMotor.ApplyPending(ref Predicted, seq);
                Terrain.SetMoverTick(TickOfInput(seq));
                LastResult = PlayerMotor.Step(ref Predicted, cmd, Terrain, Rules, def, Faction, FieldNow());
                if (LastResult.FiredLight || LastResult.FiredHeavy) PredictShot(seq, nowMs, def, cmd);
            }
            int h = (int)(seq % Hist);
            hCmd[h] = cmd; hState[h] = Predicted; hSeq[h] = seq; hLive[h] = Alive; hView[h] = (float)RenderTick(nowMs);
            M.Inputs++;

            var w = new W(dst);
            int count = Unreliable ? (int)Math.Min((uint)Math.Max(1, Math.Min(Redundancy, 16)), seq) : 1;
            w.U8(Proto.CInput); w.U8(epoch); w.U32((uint)nowMs); w.U32(seq); w.U8(count);
            for (uint q = seq - (uint)(count - 1); q <= seq; q++)
            {
                int i = (int)(q % Hist);
                w.F32(hView[i]);
                w.U8((byte)hCmd[i].MoveX); w.U8((byte)hCmd[i].MoveZ); w.U16(hCmd[i].Aim); w.U8(hCmd[i].Buttons); w.U8(hCmd[i].Lunge); w.U8((byte)hCmd[i].MoveY); w.U8((byte)hCmd[i].Pitch); w.U8((byte)hCmd[i].LungePitch);
            }
            StepGhosts(nowMs);
            return w.N;
        }

        public int Unit;
        Vec2 preFirePos; float preFireY;

        // ------------------------------------------------------------------ 接收
        /// <summary>
        /// 收到服务器的一条消息。消息不合协议（太短、多出字节、编号越界、不认识的类型）时抛 ProtocolException，
        /// 说明是哪种消息、多长、错在哪；不截断、不跳过、不猜。
        /// </summary>
        public void OnMessage(byte[] data, int len, double nowMs)
        {
            var r = new R(data, 0, len);
            int type = r.U8();
            switch (type)
            {
                case Proto.SWelcome: ReadWelcome(ref r); r.Done(); break;
                case Proto.STerrain: ReadTerrain(ref r); r.Done(); break;
                case Proto.SLandform: ReadLandform(ref r); r.Done(); break;
                case Proto.SSnapshot: if (Welcomed) ReadSnapshot(ref r, nowMs); break; // 不可靠通道上的快照可能比握手先到：握手之前的丢弃
                case Proto.SRemoved: RemovedReason = r.U8(); r.Done(); Entity = -1; Faction = -1; break;
                case Proto.SGear:
                {
                    GearResult = (WearResult)r.U8(); GearReason = r.Text(); Worn = r.Text();
                    if (r.U8() != 0) ReadBag(ref r);
                    r.Done(); GearSeq++;
                    break;
                }
                case Proto.SVehicleDef:
                {
                    // 这一局多了一种载具单位（ARC-R250）：用和服务器同一个函数加，编号必须一样
                    int unit = r.U16(); string text = r.Text();
                    r.Done();
                    if (Rules == null) throw new ProtocolException("a vehicle arrived before the welcome");
                    int got = Rules.AddVehicleUnit(Blueprint.Parse(text));
                    if (got != unit) throw new ProtocolException("server added vehicle unit " + unit + ", this client made it unit " + got);
                    break;
                }
                case Proto.SBag:
                {
                    ReadBag(ref r);
                    r.Done(); BagSeq++;
                    break;
                }
                case Proto.SFull: r.Done(); Full = true; break;
                case Proto.SEvents: if (Welcomed) { r.U32(); ReadEvents(ref r, nowMs); r.Done(); } break;
                case Proto.SPong: r.U32(); r.U32(); r.Done(); break;
                case Proto.SReject:
                {
                    Rejected = r.U8(); int serverVersion = r.U8();
                    RejectText = Rejected == Proto.RejectVersion ? "server speaks protocol " + serverVersion + ", this client speaks " + Proto.Version + ": update the client build"
                               : Rejected == Proto.RejectSide ? "the server refused the chosen side (no such team in this match)"
                               : Rejected == Proto.RejectInProgress ? "this PvE match has already started; nobody can join after the start"
                               : Rejected == Proto.RejectMalformed ? "the server could not read our request (protocol " + serverVersion + " on the server, " + Proto.Version + " here)"
                               : "the server refused the request (reason " + Rejected + ")";
                    break;
                }
                default: throw new ProtocolException("unknown message type " + type + " (" + len + " bytes)");
            }
        }

        void ReadTerrain(ref R r)
        {
            if (!Welcomed) throw new ProtocolException("terrain arrived before the welcome");
            var chunk = Proto.ReadTerrainChunk(ref r, ref terrainRx, ref terrainRxAt);
            if (!chunk.Complete) return; // 大场地的位图分几片到：收齐了再换
            int n = chunk.GridN;
            TerrainIndex = chunk.TemplateIndex;
            if (Terrain == null || Terrain.N != n) Terrain = new Terrain(n);
            Terrain.SetRooms(rooms); Terrain.ApplyRules(Rules);
            var main = rooms.Shape(Terrain.MainRoom); // 按模板生成的场地都在主房间
            if (main.Shell) Terrain.CoverHeight = Terrain.RoofTop; // 壳体里的掩体比人高（ARN-30）
            if (main.Sphere) Terrain.LoadSphere(Terrain.MainRoom, Rules.TerrainTemplates[TerrainIndex], Rules.Zones); // 球壳的掩体两边用同一段代码、同一个模板名生成，不靠传输
            else Terrain.LoadBits(terrainRx);
            terrainRx = null;
            TerrainVersionSeen++;
        }

        /// <summary>
        /// 由地貌生成的地形：服务器只说“是哪一张”和当前水位。高度场由这里用服务器的同一段代码生成（逐位相同）；之后再收到只改水位。
        /// 消息里的地貌、边长、种子必须与握手里的规则集一致，否则两边不是同一张图。
        /// </summary>
        void ReadLandform(ref R r)
        {
            if (!Welcomed) throw new ProtocolException("terrain arrived before the welcome");
            var h = Proto.ReadLandform(ref r);
            if (!Rules.LandformTerrain || h.Landform != (int)Rules.Landform || h.Size != Rules.ArenaSize || h.Seed != Rules.TerrainSeed)
                throw new ProtocolException("server terrain is landform " + h.Landform + ", " + h.Size + " m, seed " + h.Seed + "; the rule set '" + Rules.Name + "' from the welcome "
                    + (Rules.LandformTerrain ? "says landform " + (int)Rules.Landform + ", " + Rules.ArenaSize + " m, seed " + Rules.TerrainSeed : "has no generated terrain"));
            if (Terrain == null)
            {
                Terrain = new Terrain(Rules.ArenaSize);
                Terrain.SetRooms(rooms); Terrain.ApplyRules(Rules);
                Terrain.LoadZone(Rules);
            }
            Terrain.SetWaterLevel(h.WaterLevel);
            if (Terrain.HasFort) Terrain.SetFortBuildings(h.FortBuildings); // 被毁的象限：墙格清掉，不再挡自己的预测
            TerrainVersionSeen++;
        }

        void ReadWelcome(ref R r)
        {
            int version = r.U8();
            if (version != Proto.Version) throw new ProtocolException("welcome is protocol " + version + ", this client speaks " + Proto.Version);
            epoch = r.U8();
            int ent = r.U16(); int fac = r.U8();
            ServerTick = (int)r.U32();
            int entityCount = r.U16();
            // 规则集：握手里是名字加因局而变的量，这里用服务器开局时的同一个函数造出同一份（Proto.ReadRuleSet）
            Rules = Proto.ReadRuleSet(ref r);
            rooms = Rules.MakeRooms(); Terrain = null; terrainRx = null; Pve = default(PveView); Growth = default(GrowthView);
            if (entityCount != EntityCount)
            {
                // 样本表按服务器的实体总数分配：再多的实体也不会被丢掉
                EntityCount = entityCount;
                samples = new Sample[entityCount][]; sampleHead = new int[entityCount]; lastSeenTick = new int[entityCount];
                for (int i = 0; i < entityCount; i++) { samples[i] = new Sample[Buf]; lastSeenTick[i] = -1; }
            }
            dtMs = 1000f / Rules.TickHz;
            Entity = ent == Proto.NoEntity ? -1 : ent;
            Faction = fac == 255 ? -1 : fac;
            Welcomed = true;
            Alive = false; // 第一个快照到来之前不做预测
            lastAck = 0; nextSeq = 1;
            System.Array.Clear(hSeq, 0, hSeq.Length); System.Array.Clear(hLive, 0, hLive.Length); // 上一局的预测历史不带进这一局
            tickOffsetMs = double.MaxValue;
        }

        void ReadSnapshot(ref R r, double nowMs)
        {
            var h = Proto.ReadSnapshotHeader(ref r, Rules != null && Rules.Inner.Enabled, Rules != null && Rules.Infiltration.Mode != InfiltrationMode.None, Rules != null && Rules.HasFortress);
            if (Terrain != null && Terrain.HasFort) Terrain.SetFortDoors(h.FortDoors);   // 门开着就不挡自己的预测（ARC-R305）
            int tick = h.Tick;
            if (M.Snapshots > 0 && tick <= ServerTick) return; // 不可靠传输下可能乱序：旧快照丢弃
            M.Snapshots++;
            if (lastSnapAt >= 0) M.SnapGapMs.Add((float)(nowMs - lastSnapAt));
            lastSnapAt = nowMs;
            ServerTick = tick;
            // 服务器时间估计：取最小偏移，并缓慢回升以适应时钟漂移
            double off = nowMs - tick * (double)dtMs;
            if (off < tickOffsetMs) tickOffsetMs = off; else tickOffsetMs += 0.02;

            if (h.Own)
            {
                Focus01 = h.Focus01;
                Shield = h.Shield;
                RespawnTicks = h.RespawnTicks;
                if (Entity >= 0) Reconcile(h.Motor, h.Ack, h.AckTime, h.Alive, nowMs);
            }
            RoundIndex = h.RoundIndex; RoundTicksLeft = h.RoundTicksLeft;
            TerrainTicksLeft = h.TerrainTicksLeft;
            TerrainIndex = h.TerrainIndex;
            InnerCheckpoint = h.InnerCheckpoint; InnerClearedBy = h.InnerClearedBy; InnerCoverUp = h.InnerCoverUp;
            InfEntity = h.InfEntity; InfProgress = h.InfProgress; InfBuilding = h.InfBuilding;

            for (int kind = 0; kind < Proto.KindCount; kind++)
            {
                int n = r.U16();
                for (int k = 0; k < n; k++)
                {
                    int id;
                    var e = Proto.ReadEntity(ref r, Rules.ArenaSize, (EntityKind)kind, out id);
                    if (id >= EntityCount) throw new ProtocolException("snapshot names entity " + id + ", but the welcome said the match has " + EntityCount);
                    if (e.Unit >= Rules.Units.Length) throw new ProtocolException("snapshot gives entity " + id + " unit " + e.Unit + ", but the rule set has " + Rules.Units.Length + " units");
                    int sh = sampleHead[id] = (sampleHead[id] + 1) % Buf;
                    samples[id][sh] = new Sample { Tick = tick, E = e };
                    lastSeenTick[id] = tick;
                    if (id == Entity) Unit = e.Unit;
                }
            }

            int pn = r.U16();
            for (int k = 0; k < pn; k++)
            {
                var p = Proto.ReadProjectile(ref r, Rules.ArenaSize);
                int at = -1;
                for (int i = 0; i < projs.Count; i++) if (projs[i].Id == p.Id) { at = i; break; }
                if (at < 0) projs.Add(new ProjTrack { Id = p.Id, Room = p.Room, FirstTick = tick, LastTick = tick, FirstPos = p.Pos, LastPos = p.Pos, Y = p.Y, Angle = p.Angle, Weapon = p.Weapon, Owner = p.Owner, Lock = p.Lock });
                else { var t = projs[at]; t.Room = p.Room; t.LastTick = tick; t.LastPos = p.Pos; t.Y = p.Y; t.Angle = p.Angle; projs[at] = t; }
            }

            ReadEvents(ref r, nowMs);
            if (Rules.Inner.Enabled)
            {
                Proto.ReadMech(ref r, Terrain, tick, ref MechState, ref MechKeyAt);
                // 有箱子的关卡：上面刚把箱子放回服务器说的位置，把还没确认的输入重放一遍（重放里自己推的那几下又推回去），预测才与箱子对得上
                if (Terrain != null && Terrain.FreeCount > 0 && Entity >= 0 && Alive && haveReplay) Replay(replayFrom, replayAck);
            }
            if (Rules.Pve.Active) { if (Proto.ReadPve(ref r, Rules.ArenaSize, ref Pve) && Rules.Growth.Enabled) Proto.ReadGrowth(ref r, Rules.ArenaSize, ref Growth); }
            else if (Rules.Growth.Enabled && r.U8() != 0) Proto.ReadGrowth(ref r, Rules.ArenaSize, ref Growth);   // 开了成长的 PvP 对局（协议 38）
            r.Done();
        }

        void ReadEvents(ref R r, double nowMs)
        {
            int en = r.U16();
            for (int k = 0; k < en; k++)
            {
                var e = Proto.ReadEvent(ref r, Rules.ArenaSize);
                e.TimeMs = nowMs;
                Events.Add(e);
                if (e.Type == MatchEventType.Hit) OnHitEvent(e, nowMs);
                else if (e.Type == MatchEventType.Kill)
                {
                    if (e.A == Entity) M.Kills++;
                    if (e.B == Entity) M.Deaths++;
                    Forget(e.B);
                }
            }
        }

        /// <summary>
        /// 机器人、怪物被摧毁后就不再出现在快照里（快照只写活着的）。远处的单位本来就隔几次才更新一次，
        /// 所以不能靠“这次没收到”来判断它没了：收到击杀事件时在这里把它从画面上拿掉。玩家不用：死了的玩家仍有计分牌那一行。
        /// </summary>
        void Forget(int id)
        {
            if ((uint)id >= (uint)EntityCount || lastSeenTick[id] < 0 || samples[id][sampleHead[id]].E.Kind == EntityKind.Player) return;
            int sh = sampleHead[id] = (sampleHead[id] + 1) % Buf;
            samples[id][sh] = new Sample { Tick = ServerTick }; // 一个“不在场”的样本：以后它再出现时不会从旧位置插值过来
            lastSeenTick[id] = -1;
        }

        // ------------------------------------------------------------------ 预测校正
        /// <summary>
        /// 序号 seq 的那条输入在服务器上是哪个 tick 执行的：服务器每个 tick 执行我一条输入，最近一张快照是 ServerTick、它已经执行到 ackSeen，
        /// 所以是 ServerTick 加上“比 ackSeen 晚几条”。会动的方块体按这个 tick 摆位置，预测才与服务器一致（IWA-06）。
        /// 输入迟到、服务器空过一个 tick 时这个对应会差一个 tick，下一张快照到了重新对齐，中间的误差由原有的校正处理。
        /// </summary>
        int TickOfInput(uint seq) { return ServerTick + (int)(seq - ackSeen); }
        uint ackSeen;

        void Reconcile(MotorState sv, uint ack, uint ackTime, bool alive, double nowMs)
        {
            ackSeen = ack;
            bool wasAlive = Alive;
            Alive = alive;
            if (ack != 0 && ack != lastAck)
            {
                float rtt = (float)(nowMs - ackTime);
                M.RttMs.Add(rtt);
                rttAvg = rttAvg <= 0f ? rtt : rttAvg + (rtt - rttAvg) * 0.1f;
                lastAck = ack;
            }
            haveReplay = false;
            if (!alive || nextSeq - ack > Hist - 2)
            {
                // 死亡、积压过多：直接采用服务器状态
                Predicted = sv;
                return;
            }
            // 服务器还没处理过我的任何输入（ack 为 0）时走下面同一条路：从服务器状态起把已发出的输入全部重放（PVE-43）
            int h = (int)(ack % Hist);
            // 只有“当时活着并且本地执行过”的那条历史才能拿来和服务器比对
            if (wasAlive && hSeq[h] == ack && hLive[h])
            {
                float err;
                if (hState[h].Warps != sv.Warps) { M.Warps++; Replay(sv, ack); return; }   // 服务器把我传送走了（预测不做传送）：从服务器状态起重放，不算预测错了
                if (MotorState.Same(in hState[h], in sv, rooms.Shape(hState[h].Room), CorrectionEps, out err))
                {
                    replayFrom = hState[h]; replayAck = ack; haveReplay = true;   // 有箱子的关卡读完机关还要重放一遍（见 ReadSnapshot）：从自己当时的状态起，结果与没重放逐位相同
                    return; // 预测正确，什么都不用做
                }
                if (err > CorrectionEps)
                {
                    M.Corrections++; M.CorrectionSum += err;
                    if (err > M.CorrectionMax) M.CorrectionMax = err;
                    if (err > 0.5f) M.LargeCorrections++;
                }
            }
            Replay(sv, ack);
        }

        MotorState replayFrom; uint replayAck; bool haveReplay;

        /// <summary>回到服务器状态，把尚未确认的输入重放一遍。</summary>
        void Replay(MotorState sv, uint ack)
        {
            replayFrom = sv; replayAck = ack; haveReplay = true;
            var s = sv;
            var def = Rules.Units[Unit];
            for (uint q = ack + 1; q < nextSeq; q++)
            {
                int i = (int)(q % Hist);
                if (hSeq[i] != q) continue;
                PlayerMotor.ApplyPending(ref s, q);
                Terrain.SetMoverTick(TickOfInput(q));
                PlayerMotor.Step(ref s, hCmd[i], Terrain, Rules, def, Faction, FieldNow());
                hState[i] = s; hLive[i] = true;
            }
            Predicted = s;
        }

        // ------------------------------------------------------------------ 插值
        /// <summary>画面此刻应当显示的服务器 tick（带小数）。</summary>
        public double RenderTick(double nowMs)
        {
            if (tickOffsetMs == double.MaxValue) return ServerTick;
            return (nowMs - tickOffsetMs - InterpDelayMs) / dtMs;
        }

        /// <summary>弹道显示用的 tick：开启 ProjectileLead 时是“我现在发出的输入在服务器上生效的那个 tick”。</summary>
        public double ProjectileTick(double nowMs)
        {
            if (!ProjectileLead || tickOffsetMs == double.MaxValue) return RenderTick(nowMs);
            return (nowMs - tickOffsetMs + rttAvg) / dtMs;
        }

        /// <summary>某个单位在画面此刻的状态。返回 false 表示它不在场。</summary>
        public bool GetRemote(int id, double nowMs, out RemoteEntity e) { bool st; return GetRemote(id, RenderTick(nowMs), out e, out st); }

        bool GetRemote(int id, double rt, out RemoteEntity e, out bool starved)
        {
            e = default(RemoteEntity); starved = false;
            if ((uint)id >= (uint)EntityCount || lastSeenTick[id] < 0) return false;
            var buf = samples[id];
            int h = sampleHead[id];
            // 多久没收到就算不在场：玩家每次快照都有；机器人、怪物在远处时每 SnapshotFarEvery 次才轮到一次
            int quiet = buf[h].E.Kind == EntityKind.Player ? 2 : Rules.SnapshotFarEvery * Rules.SnapshotEveryTicks + 2;
            if (lastSeenTick[id] < ServerTick - quiet) return false;
            if (buf[h].E.Kind != EntityKind.Player)
            {
                // 远处的机器人、怪物样本稀（每 SnapshotFarEvery 次快照一个）：把它们的显示时刻再往回拨“样本间隔 − 近处的间隔”，
                // 让显示时刻总落在两个样本之间，移动是连续的而不是一跳一跳（PVE-52）。近处的不受影响
                Sample prev = buf[(h - 1 + Buf) % Buf];
                int extra = prev.E.Present && prev.Tick < buf[h].Tick ? buf[h].Tick - prev.Tick - Rules.SnapshotNearEvery * Rules.SnapshotEveryTicks : 0;
                if (extra > 0) rt -= Math.Min(extra, (Rules.SnapshotFarEvery - Rules.SnapshotNearEvery) * Rules.SnapshotEveryTicks);
            }
            // 从最新往回找：第一个不晚于 rt 的样本 a，以及它后面的 b
            Sample b = buf[h], a = b;
            if (b.Tick <= rt) { e = b.E; starved = rt - b.Tick > 1.0; return e.Present; } // 没有更新的数据：停在最后一个样本
            for (int k = 1; k < Buf; k++)
            {
                a = buf[(h - k + Buf) % Buf];
                if (!a.E.Present || a.Tick > b.Tick) { e = b.E; return e.Present; }
                if (a.Tick <= rt) break;
                b = a;
            }
            e = b.E;
            if (a.Tick == b.Tick || !a.E.Alive || !b.E.Alive || a.E.Hidden || b.E.Hidden || a.E.Room != b.E.Room) return e.Present; // 换了房间：不插值
            float t = (float)((rt - a.Tick) / (b.Tick - a.Tick));
            var shape = rooms.Shape(b.E.Room);
            if (shape.Shell)
                {
                    // 壳体：在真实空间里插值（地面坐标在接缝处不连续）
                    V3 wa = shape.World(a.E.Pos, a.E.Y), wb = shape.World(b.E.Pos, b.E.Y);
                    if ((wb - wa).Len < Rules.InterpTeleportDist) { V3 wm = wa + (wb - wa) * t; Vec2 ip; float iy; shape.ToChart(wm.X, wm.Y, wm.Z, out ip, out iy); e.Pos = ip; e.Y = iy; }
                }
                else if (Vec2.DistSq(a.E.Pos, b.E.Pos) < Rules.InterpTeleportDist * Rules.InterpTeleportDist) { e.Pos = a.E.Pos + (b.E.Pos - a.E.Pos) * t; e.Y = a.E.Y + (b.E.Y - a.E.Y) * t; } // 瞬移（复活、换地形）不插值
            float df = b.E.Facing - a.E.Facing;
            if (df > 3.14159274f) df -= 6.28318548f; else if (df < -3.14159274f) df += 6.28318548f;
            e.Facing = a.E.Facing + df * t;
            return e.Present;
        }

        /// <summary>每次画面采样调用一次，统计“别人定住”的比例。Unity 客户端每帧调用，无头客户端每 tick 调用。</summary>
        public void SampleRender(double nowMs, double frameMs)
        {
            if (!Welcomed || M.Snapshots < 10) return;
            double rt = RenderTick(nowMs);
            M.RenderSamples++;
            if (rt - ServerTick > 1.0) { M.RenderStarved++; M.StarvedMsSum += frameMs; }
            VisualImpacts(nowMs, rt, ProjectileTick(nowMs));
        }

        public int GetProjectiles(double nowMs, List<RemoteProjectile> dst)
        {
            dst.Clear();
            double rt = ProjectileTick(nowMs);
            lastEntRt = RenderTick(nowMs);
            double newest = (nowMs - tickOffsetMs) / dtMs;
            for (int i = 0; i < projs.Count; i++)
            {
                var p = projs[i];
                // 服务器已经不再报告它（命中或消失）就不再画
                if (rt < p.FirstTick || (ProjectileLead ? newest > p.LastTick + 2.5 : rt > p.LastTick + 1)) continue;
                var pp = ProjPos(p, rt);
                float ang = p.Angle;
                if (p.Lock >= 0) { Vec2 tp; if (ScreenPos(p.Lock, out tp) && Vec2.DistSq(tp, pp) > 0.01f) ang = (float)Math.Atan2(tp.Z - pp.Z, tp.X - pp.X); }
                dst.Add(new RemoteProjectile { Id = p.Id, Room = p.Room, Weapon = p.Weapon, Owner = p.Owner, Angle = ang, Pos = pp, Y = p.Y });
            }
            return dst.Count;
        }

        /// <summary>画面上某个单位的位置：自己用预测位置，别人用插值位置。</summary>
        bool ScreenPos(int id, out Vec2 pos)
        {
            if (id == Entity) { pos = Predicted.Pos; return Alive; }
            RemoteEntity e; bool st;
            if (GetRemote(id, lastEntRt, out e, out st) && e.Alive && !e.Hidden) { pos = e.Pos; return true; }
            pos = new Vec2(0, 0); return false;
        }
        double lastEntRt;

        Vec2 ProjPos(ProjTrack p, double rt)
        {
            if (p.Lock >= 0)
            {
                // 锁定弹道：从服务器最近一次报告的位置出发，朝目标在画面上的位置追过去，不越过目标
                Vec2 tp;
                if (!ScreenPos(p.Lock, out tp)) return p.LastPos;
                Vec2 to = tp - p.LastPos; float dist = to.Len;
                float adv = Rules.Weapons[p.Weapon].ProjectileSpeed * (float)Math.Max(0.0, (rt - p.LastTick) * dtMs / 1000.0);
                return adv >= dist || dist < 1e-4f ? tp : p.LastPos + to * (adv / dist);
            }
            float speed = Rules.Weapons[p.Weapon].ProjectileSpeed;
            float d = speed * (float)((rt - p.FirstTick) * dtMs / 1000.0);
            return p.FirstPos + new Vec2((float)Math.Cos(p.Angle), (float)Math.Sin(p.Angle)) * d;
        }

        // ------------------------------------------------------------------ 闪避判定一致性（飞向自己的弹道）
        void VisualImpacts(double nowMs, double entRt, double rt)
        {
            lastEntRt = entRt;
            for (int i = projs.Count - 1; i >= 0; i--)
            {
                var p = projs[i];
                if (entRt > p.LastTick + PlayerMotor.Ticks(ProjTrackKeepSec, Rules.TickHz)) { projs.RemoveAt(i); continue; }
                if (Entity < 0 || !Alive || p.Touched || p.Owner == Entity || p.Room != Predicted.Room) continue;
                if (rt < p.FirstTick) continue;
                RemoteEntity owner;
                bool st;
                if (!GetRemote(p.Owner, entRt, out owner, out st) || owner.Faction == Faction) continue;
                float rr = Rules.Units[Unit].Radius + Rules.ProjectileHitPad;
                // 弹道每帧飞出一两米，必须按“上一帧位置到这一帧位置”的线段判定，否则会穿过去
                // 提前显示时，弹道会飞过服务器最后一次报告的位置，按其射程上限截断
                double maxTick = p.FirstTick + Rules.Weapons[p.Weapon].Range / Rules.Weapons[p.Weapon].ProjectileSpeed * 1000.0 / dtMs;
                double r0 = Math.Max(p.FirstTick, Math.Min(lastImpactRt, rt)), r1 = Math.Min(rt, ProjectileLead ? maxTick : p.LastTick + 1);
                if (r1 < r0) continue;
                if (p.Lock >= 0)
                {
                    if (p.Lock != Entity) continue;
                    if (Vec2.DistSq(ProjPos(p, rt), Predicted.Pos) > rr * rr) continue;
                    goto touched;
                }
                // 画面上的弹道只有水平位置可信（高度不插值），所以按自己身体中心的高度判：只看水平方向擦没擦到
                float tt;
                if (!HitGeometry.Segment(Rules, OwnShape, ProjPos(p, r0), ProjPos(p, r1), Predicted.Y + Rules.SightHeight, Predicted.Pos, Predicted.Y, Rules.Units[Unit].Radius, out tt)) continue;
                touched:
                p.Touched = true; projs[i] = p;
                var v = Predicted.InvulnLeft > 0 ? HitVerdict.Dodged : (Predicted.SafeLeft > 0 ? HitVerdict.SafeZone : HitVerdict.Hit);
                double at;
                if (serverIncoming.TryGetValue(p.Id, out at))
                {
                    // 服务器已经判过：现在比较
                    CompareIncoming(p.Id, v);
                    serverIncoming.Remove(p.Id);
                }
                else { visualVerdict[p.Id] = v; visualAt[p.Id] = nowMs; }
            }
            lastImpactRt = rt;
            // 超时清理
            if (visualAt.Count > 0 || serverIncoming.Count > 0) Expire(nowMs);
        }

        double lastImpactRt = double.MaxValue;
        readonly Dictionary<int, HitVerdict> serverVerdict = new Dictionary<int, HitVerdict>();
        readonly List<int> tmpKeys = new List<int>();

        void CompareIncoming(int projId, HitVerdict visual)
        {
            HitVerdict sv;
            if (!serverVerdict.TryGetValue(projId, out sv)) return;
            serverVerdict.Remove(projId);
            if (sv == visual) M.IncomingAgree++; else M.IncomingDisagree++;
        }

        void Expire(double nowMs)
        {
            tmpKeys.Clear();
            foreach (var kv in visualAt) if (nowMs - kv.Value > 1500) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) { visualAt.Remove(tmpKeys[i]); visualVerdict.Remove(tmpKeys[i]); M.IncomingPhantom++; }
            tmpKeys.Clear();
            foreach (var kv in serverIncoming) if (nowMs - kv.Value > 1500) tmpKeys.Add(kv.Key);
            for (int i = 0; i < tmpKeys.Count; i++) { serverIncoming.Remove(tmpKeys[i]); serverVerdict.Remove(tmpKeys[i]); M.IncomingUnseen++; }
        }

        void OnHitEvent(ClientEvent e, double nowMs)
        {
            if (e.B == Entity && e.P != 0 && e.D <= (int)HitVerdict.SafeZone)
            {
                // 别人的弹道打到我：记下服务器的判定，等画面上碰到时比较
                serverVerdict[e.P] = (HitVerdict)e.D;
                HitVerdict v;
                if (visualVerdict.TryGetValue(e.P, out v))
                {
                    visualVerdict.Remove(e.P); visualAt.Remove(e.P);
                    CompareIncoming(e.P, v);
                }
                else serverIncoming[e.P] = nowMs;
            }
            if (e.A == Entity)
            {
                // 我的出手被服务器判中
                for (int i = 0; i < ghosts.Count; i++)
                {
                    if (ghosts[i].Seq != e.C) continue;
                    var g = ghosts[i]; g.ServerHit = true; g.ServerTarget = e.B; ghosts[i] = g;
                    if (e.D == (int)HitVerdict.Dodged) M.ShotDodged++; else if (e.D == (int)HitVerdict.Blocked) M.ShotBlocked++; else if (e.D == (int)HitVerdict.TargetGone) M.ShotGone++;
                    return;
                }
            }
        }

        // ------------------------------------------------------------------ 命中争议（自己的出手）
        void PredictShot(uint seq, double nowMs, UnitDef def, InputCmd cmd)
        {
            var w = Rules.Weapons[def.Weapon];
            var dir = new Vec2((float)Math.Cos(Predicted.Facing), (float)Math.Sin(Predicted.Facing));
            if (w.Hitscan && LastResult.FiredHeavy)
            {
                // 激光横扫：一次打到多人，不做单发的命中预测，只画出横扫，结果以服务器为准
                OwnSweepUntilMs = nowMs + w.SweepShowSec * 1000.0;
                return;
            }
            M.Shots++;
            var g = new Ghost { Room = Predicted.Room, Seq = seq, Pos = Predicted.Pos, Y = Predicted.Y + Rules.SightHeight, FiredAt = nowMs, Hit = -1, ServerTarget = -1, Lock = -1 };
            if (w.Hitscan)
            {
                // 激光：出手即到，按玩家此刻看到的画面判定
                float bp = cmd.AutoPitch ? 0f : cmd.PitchRad;
                g.Melee = true; g.Done = true;
                g.Hit = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.SightHeight, dir, w.Range, nowMs, cmd.AutoPitch, bp);
                OwnBeamUntilMs = nowMs + 1000.0 * w.CooldownSec + 50.0; OwnBeamTarget = g.Hit; OwnBeamPitch = bp;
            }
            else if (w.ArcGravity > 0f)
            {
                // 榴弹：范围伤害，不做“瞄中了谁”的预测，只画出预测的抛物线
                M.Shots--;
                float ap;
                if (!cmd.AutoPitch) ap = cmd.PitchRad;
                else
                {
                    int at = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.SightHeight, dir, w.Range, nowMs, true, 0f);
                    RemoteEntity ae; bool ast;
                    ap = at >= 0 && GetRemote(at, RenderTick(nowMs), out ae, out ast)
                        ? Ballistics.LowArc(w.ProjectileSpeed, w.ArcGravity, (float)Math.Sqrt(Vec2.DistSq(ae.Pos, Predicted.Pos)), ae.Y - Predicted.Y) : w.ArcDefaultPitchRad;
                }
                g.Area = true; g.Arc = w.ArcGravity;
                g.Vel = dir * (w.ProjectileSpeed * (float)Math.Cos(ap)); g.VelY = w.ProjectileSpeed * (float)Math.Sin(ap);
                g.DieAt = nowMs + 1000.0 * w.ArcLifeSec;
            }
            else if (w.ProjectileSpeed <= 0f)
            {
                // 近战：按玩家此刻看到的画面判定
                g.Melee = true; g.Done = true;
                // 与服务器一致：从出手前的位置算，够得着的距离是射程加上这次突进的距离
                g.Hit = MeleeTargetOnScreen(preFirePos, preFireY + LastResult.LungedY, dir, w.Range + LastResult.Lunged, nowMs);
            }
            else
            {
                float pitch = cmd.AutoPitch ? 0f : cmd.PitchRad;
                g.Vel = dir * (w.ProjectileSpeed * (float)Math.Cos(pitch)); g.VelY = w.ProjectileSpeed * (float)Math.Sin(pitch);
                g.DieAt = nowMs + 1000.0 * w.Range / w.ProjectileSpeed;
                // 与服务器相同的判定：出手这一刻，在我的画面上瞄中了谁
                g.Lock = RayTargetOnScreen(Predicted.Pos, Predicted.Y + Rules.SightHeight, dir, w.Range, nowMs, cmd.AutoPitch, pitch);
                if (g.Lock >= 0) { g.Hit = g.Lock; g.DieAt = nowMs + 1000.0 * Rules.LockedShotLifeMul * w.Range / w.ProjectileSpeed; }
            }
            ghosts.Add(g);
        }

        /// <summary>在我此刻的画面上瞄中了谁。几何与服务器的 Simulation.AimTarget 是同一个函数（HitGeometry.Aim），这里只负责列举画面上的敌人。</summary>
        int RayTargetOnScreen(Vec2 a, float ay, Vec2 dir, float range, double nowMs, bool autoPitch, float pitch)
        {
            float cp = (float)Math.Cos(pitch), sp = (float)Math.Sin(pitch);
            double rt = RenderTick(nowMs);
            int best = -1; float bestOff = float.MaxValue;
            for (int id = 0; id < EntityCount; id++)
            {
                RemoteEntity e; bool st;
                if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Room != Predicted.Room || !Rules.IsHostile(Faction, e.Faction)) continue;
                float off;
                int part; Vec2 aimPos; float aimY;
                if (!HitGeometry.AimUnit(Rules, OwnShape, a, ay, dir, cp, sp, autoPitch, range, Rules.Units[e.Unit], e.Size, null, e.Pos, e.Y, e.Facing, out off, out part, out aimPos, out aimY) || off >= bestOff) continue;
                if (!Terrain.Los(Predicted.Room, a, ay, aimPos, aimY)) continue;
                bestOff = off; best = id;
            }
            return best;
        }

        /// <summary>画面显示比服务器晚了多少毫秒；超过弹性命中的上限时，超出部分得不到补偿。</summary>
        public float ViewDelayMs { get { return rttAvg + InterpDelayMs; } }
        public bool ViewDelayOverCap { get { return Rules != null && Rules.LagCompMaxMs > 0f && ViewDelayMs > Rules.LagCompMaxMs; } }

        /// <summary>在我此刻的画面上近战打得到谁。几何与服务器的 Simulation.MeleeTarget 是同一个函数（HitGeometry.Melee）。</summary>
        int MeleeTargetOnScreen(Vec2 from, float fromY, Vec2 dir, float range, double nowMs)
        {
            double rt = RenderTick(nowMs);
            int best = -1; float bestD = float.MaxValue;
            for (int id = 0; id < EntityCount; id++)
            {
                RemoteEntity e; bool st;
                if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Room != Predicted.Room || !Rules.IsHostile(Faction, e.Faction)) continue;
                float d2;
                int part;
                if (!HitGeometry.MeleeUnit(Rules, OwnShape, from, fromY, dir, range, Rules.Units[e.Unit], e.Size, e.Pos, e.Y, e.Facing, out d2, out part)) continue;
                if (!Terrain.Los(Predicted.Room, from, fromY + Rules.SightHeight, e.Pos, e.Y + Rules.SightHeight)) continue;
                if (d2 < bestD) { bestD = d2; best = id; }
            }
            return best;
        }

        void StepGhosts(double nowMs)
        {
            double rt = RenderTick(nowMs);
            float dt = dtMs / 1000f;
            for (int i = ghosts.Count - 1; i >= 0; i--)
            {
                var g = ghosts[i];
                var shape = rooms.Shape(g.Room); // 自己的子弹在出手时的那个房间里飞
                if (!g.Done && g.Lock >= 0)
                {
                    // 锁定的出手：自己的子弹追向目标在画面上的位置
                    RemoteEntity te; bool st2;
                    if (nowMs >= g.DieAt || !GetRemote(g.Lock, rt, out te, out st2) || !te.Alive || te.Room != g.Room) g.Done = true;
                    else
                    {
                        float sp3 = (float)Math.Sqrt(g.Vel.LenSq + g.VelY * g.VelY);
                        if (HitGeometry.Chase(shape, ref g.Pos, ref g.Y, ref g.Vel, ref g.VelY, te.Pos, te.Y + Rules.SightHeight, sp3, dt, 0f))
                        {
                            g.Pos = te.Pos; g.Y = te.Y + Rules.SightHeight; g.Done = true;
                        }
                    }
                    ghosts[i] = g;
                }
                else if (!g.Done)
                {
                    if (g.Arc > 0f) g.VelY -= g.Arc * shape.GravityScale(g.Y) * dt;
                    Vec2 a = g.Pos, b; float gya = g.Y, gyb;
                    shape.FromLocal(a, gya, g.Vel * dt, g.VelY * dt, out b, out gyb);
                    float gym = (gya + gyb) * 0.5f;
                    if (nowMs >= g.DieAt || !Terrain.Los(g.Room, a, gya, b, gyb) || Terrain.BlocksAt(g.Room, b, gyb)) g.Done = true; // BlocksAt 含“落到地面以下”
                    else
                    {
                        // 对着画面上的敌人做线段检测（与服务器同一个几何函数）
                        for (int id = 0; id < EntityCount && !g.Done; id++)
                        {
                            RemoteEntity e; bool st; float t;
                            if (id == Entity || !GetRemote(id, rt, out e, out st) || !e.Alive || e.Hidden || e.Room != g.Room || !Rules.IsHostile(Faction, e.Faction)) continue;
                            int part;
                            if (HitGeometry.SegmentUnit(Rules, shape, a, b, gym, Rules.Units[e.Unit], e.Size, e.Pos, e.Y, e.Facing, out t, out part)) { g.Hit = id; g.Done = true; }
                        }
                        shape.Carry(a, b, ref g.Vel, ref g.VelY);
                        g.Pos = b; g.Y = gyb;
                    }
                    ghosts[i] = g;
                }
                if (nowMs - g.FiredAt < ShotTimeoutMs) continue;
                if (g.Area) { ghosts.RemoveAt(i); continue; } // 范围武器不计入“瞄中与否”的统计
                // 结算这次出手
                bool clientHit = g.Hit >= 0;
                if (clientHit && g.ServerHit) M.ShotAgree++;
                else if (clientHit) M.ShotClientOnly++;
                else if (g.ServerHit) M.ShotServerOnly++;
                ghosts.RemoveAt(i);
            }
        }

        /// <summary>自己这次出手在画面上的弹道位置（用于立即显示自己的子弹）。</summary>
        public int GetOwnGhosts(List<Vec2> dst)
        {
            dst.Clear();
            for (int i = 0; i < ghosts.Count; i++) if (!ghosts[i].Done && !ghosts[i].Melee) dst.Add(ghosts[i].Pos);
            return dst.Count;
        }

        /// <summary>同上，另外给出每发子弹的高度。</summary>
        public int GetOwnGhosts(List<Vec2> dst, List<float> heights)
        {
            dst.Clear(); heights.Clear();
            for (int i = 0; i < ghosts.Count; i++) if (!ghosts[i].Done && !ghosts[i].Melee) { dst.Add(ghosts[i].Pos); heights.Add(ghosts[i].Y); }
            return dst.Count;
        }
    }
}
