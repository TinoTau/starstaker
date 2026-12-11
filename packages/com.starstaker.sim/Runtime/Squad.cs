// 战术小队 PvP（GDD-12 摘要：“小队无机器人”“摧毁对方船”“20分钟死斗”；用户 2026-12-11 13:27 的裁定 SQD-01 至 SQD-07）。
// 这里放的是“按目标分胜负”的那一层：运输船、中场的旗、20 分钟决战，以及开局发的肉鸽升级道具。
// 胜利方式是一张表（SquadRules.WinConditions 里写名字），每一种是一个 IWinEvaluator；以后加新的胜利方式只加一个类、在 WinEvaluators.Create 里登记一个名字。
using System;

namespace StarStaker.Sim
{
    /// <summary>对局是怎么分出胜负的（MatchEnd 事件的 B）。</summary>
    public enum WinReason { None = 0, ShipDestroyed = 1, FlagHeld = 2, LastStanding = 3 }

    public sealed class SquadRules
    {
        /// <summary>这份规则集按“目标”分胜负（战术小队）。为 false 时下面全部不起作用。</summary>
        public bool Active;
        /// <summary>胜利方式，逗号分开，按写的次序判定（同一个 tick 里先写的优先）：ship 摧毁对方运输船、flag 中场占旗、showdown 决战全灭。</summary>
        public string WinConditions = "ship,flag,showdown";
        public int UpgradeItems = 15;        // 开局每人 15 个肉鸽升级道具，升哪一项由玩家自己选（SQD-02）
        // ---- 运输船（SQD-03）。数值与位置都是占位：归档只有“摧毁对方船”“运输船可摧毁”----
        public float ShipBehindSpawn = 8f;   // 占位：船停在本方出生点背后（远离场地中心的一侧）这么远
        // ---- 出生点（SQD-11，用户 2026-12-11 17:56：“给运输船设置多个出生点，相互用掩体隔离，玩家可以选择出生位置，避免被对方包围堵截”）。个数与摆法是占位 ----
        public int SpawnPoints = 3;          // 占位：每条船几个出生点
        public float SpawnRing = 9f;         // 占位：出生点离船心这么远，朝场地中心的一侧排成一段弧
        public float SpawnArcDeg = 70f;      // 占位：从船看过去，相邻两个出生点隔这么多度
        public float SpawnClear = 2.5f;      // 占位：出生点周围这么大的范围里没有墙
        public float SpawnCoverBeyond = 4f;  // 占位：隔开相邻出生点的掩体，从船边一直伸到比出生点还远这么多
        // ---- 中场的旗（SQD-04）----
        public float FlagRadius = 6f;        // 占位：站进旗周围这么大的圈里算在占旗
        public float FlagHoldSec = 600f;     // 先占满 10 分钟的一方直接胜利（累计）
        // ---- 决战（SQD-05）----
        public float ShowdownAtSec = 1200f;  // 20 分钟进入决战：之后玩家不能复活，先全灭对方的一方获胜
        // ---- 双船（DSH）：小队的框架加机器人和运兵舱 ----
        public int ItemsPerRobotKill = 0;    // 击杀对方的一台机器人，击杀它的玩家得到这么多个升级道具（DSH-04）；战术小队没有机器人，是 0
        /// <summary>这份规则集有没有中场的旗（胜利方式里写了 flag）。</summary>
        public bool HasFlag { get { return ("," + WinConditions + ",").Contains(",flag,"); } }
        public float RematchAfterSec = 20f;  // 占位（与主动 PvE 相同）：对局结束后过这么久，服务器自动再开一局；0 不自动开
    }

    /// <summary>运输船被摧毁的一方输：只剩一方的船还在，那一方胜。几艘船在同一个 tick 里被摧毁时，最后被摧毁的那一方胜（没有平局）。</summary>
    public sealed class ShipWinner : IWinEvaluator
    {
        public int Evaluate(Simulation s)
        {
            int alive = -1, n = 0, last = -1;
            for (int f = 0; f < s.ShipEntity.Length; f++)
            {
                int e = s.ShipEntity[f];
                if (e < 0) continue;
                if (s.E[e].Alive) { alive = f; n++; }
                else if (last < 0 || s.OutSeq[f] > s.OutSeq[last]) last = f;
            }
            if (n > 1 || last < 0) return -1;         // 还有不止一艘，或一艘都没被摧毁
            return s.Decide(n == 1 ? alive : last, WinReason.ShipDestroyed);
        }
    }

    /// <summary>中场占旗：累计占满 FlagHoldSec 的一方胜。</summary>
    public sealed class FlagWinner : IWinEvaluator
    {
        public int Evaluate(Simulation s)
        {
            int need = s.Ticks(s.Rules.Squad.FlagHoldSec);
            for (int f = 0; f < s.FlagHeldTicks.Length; f++)
                if (s.FlagHeldTicks[f] >= need) return s.Decide(f, WinReason.FlagHeld);
            return -1;
        }
    }

    /// <summary>
    /// 决战：进入决战后玩家不能复活，先全灭对方的一方获胜。没有平局：双方的最后一人在同一个 tick 里倒下时，按击杀时间算，后倒下的那一方胜
    /// （击杀时间记到毫秒：tick 的时刻；同一个 tick 里的先后按结算次序，见 Simulation.SquadDeath）。
    /// </summary>
    public sealed class LastStandingWinner : IWinEvaluator
    {
        public int Evaluate(Simulation s)
        {
            if (!s.Showdown) return -1;
            int standing = -1, n = 0, last = -1, teams = 0;
            for (int f = 0; f < s.Rules.Factions.Length; f++)
            {
                if (s.Rules.Factions[f].Players <= 0 || !s.SquadFielded[f]) continue;   // 从头到尾没有人上过场的一方不算
                teams++;
                if (s.PlayersAlive(f) > 0) { standing = f; n++; }
                else if (last < 0 || s.OutSeq[f] > s.OutSeq[last]) last = f;
            }
            if (teams < 2 || n > 1) return -1;
            return s.Decide(n == 1 ? standing : last, WinReason.LastStanding);
        }
    }

    /// <summary>几种胜利方式合在一起：按次序问，第一个给出结果的算数。</summary>
    public sealed class AnyWinner : IWinEvaluator
    {
        readonly IWinEvaluator[] parts;
        public AnyWinner(IWinEvaluator[] parts) { this.parts = parts; }
        public int Evaluate(Simulation s)
        {
            for (int k = 0; k < parts.Length; k++) { int w = parts[k].Evaluate(s); if (w >= 0) return w; }
            return -1;
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>每一方的运输船是哪个实体（没有为 -1）。</summary>
        public int[] ShipEntity = new int[0];
        /// <summary>中场的旗：此刻谁在占（只有一方的人站在圈里时是那一方；没人或不止一方为 -1），以及每一方累计占了多少 tick。</summary>
        public int FlagHolder = -1; public int[] FlagHeldTicks = new int[0];
        public Vec2 FlagPos;
        /// <summary>已经进入决战（玩家不能复活）。</summary>
        public bool Showdown;
        /// <summary>对局开始（第一名玩家上场）以来的 tick。</summary>
        public int SquadTick;
        /// <summary>每名玩家（席位）还剩几个肉鸽升级道具。</summary>
        public int[] UpgradeItems;
        /// <summary>这一方有没有人上过场。</summary>
        public bool[] SquadFielded = new bool[0];
        /// <summary>
        /// 每一方“出局”的先后（船被摧毁、最后一人倒下）：数越大越晚。OutMs 是那一刻的对局时间（毫秒）。
        /// 模拟按 tick 走（30 Hz，一个 tick 约 33 毫秒），同一个 tick 里的先后按伤害结算的次序排——这是确定的，但不是真实的毫秒差。
        /// </summary>
        public int[] OutSeq = new int[0]; public long[] OutMs = new long[0];
        int outCounter;
        /// <summary>分出胜负的原因（还没分出为 None）。</summary>
        public WinReason WonBy;

        public int TicksToShowdown { get { return Math.Max(0, Ticks(Rules.Squad.ShowdownAtSec) - SquadTick); } }

        /// <summary>胜利方式给出结果时记下原因。</summary>
        public int Decide(int faction, WinReason why) { WonBy = why; return faction; }

        public int PlayersAlive(int faction)
        {
            int n = 0;
            for (int q = 0; q < SlotEntity.Length; q++) { int e = SlotEntity[q]; if (E[e].Deployed && E[e].Alive && E[e].Faction == faction) n++; }
            return n;
        }

        int SquadEntityCount(MatchRuleSet rules) { return rules.Squad.Active ? rules.Factions.Length : 0; }

        void InitSquad(int idx)
        {
            var q = Rules.Squad;
            int factions = Rules.Factions.Length;
            ShipEntity = new int[factions]; FlagHeldTicks = new int[factions]; SquadFielded = new bool[factions]; OutSeq = new int[factions]; OutMs = new long[factions];
            // 旗在场地正中；正中被墙占着就挪到最近的空地上（场地的墙是随机生成的）
            Vec2 centre = new Vec2(Rules.ArenaSize * 0.5f, Rules.ArenaSize * 0.5f);
            FlagPos = ClearSpot(centre, 1f, true);
            for (int f = 0; f < factions; f++)
            {
                ShipEntity[f] = -1;
                if (Rules.Factions[f].Players <= 0) continue;
                // 船停在出生点背后：从场地中心指向出生点的方向再往外
                Vec2 spawn = Rules.Factions[f].Spawn, outward = (spawn - centre).Normalized;
                Vec2 at = spawn + outward * q.ShipBehindSpawn;
                float edge = Rules.Units[MatchRuleSet.UnitShip].Radius + 1f;
                at = new Vec2(Math.Min(Rules.ArenaSize - edge, Math.Max(edge, at.X)), Math.Min(Rules.ArenaSize - edge, Math.Max(edge, at.Z)));
                at = ClearSpot(at, Rules.Units[MatchRuleSet.UnitShip].Radius, true);
                Spawn(idx, EntityKind.Monster, f, MatchRuleSet.UnitShip, at, true);
                ShipEntity[f] = idx++;
                PlaceSquadSpawns(f, at, outward * -1f);
            }
            SpawnChoice = new int[SlotEntity.Length];
            for (int s = 0; s < SpawnChoice.Length; s++) SpawnChoice[s] = q.SpawnPoints / 2;   // 没选过的人出生在中间那个
        }

        /// <summary>按目标分胜负的玩法（战术小队、双船）已经分出胜负：玩家不能再操作人物，也不再有伤害（SQD-12，用户 2026-12-11 17:56：“对局结束以后跳出结算画面，玩家无法操作人物”）。</summary>
        public bool MatchOver { get { return Ended && Rules.Squad.Active; } }

        /// <summary>每方的出生点（[阵营][第几个]）；每个座位选的是第几个。</summary>
        public Vec2[][] SquadSpawns = new Vec2[0][];
        public int[] SpawnChoice = new int[0];

        /// <summary>
        /// 一条船的出生点（SQD-11）：在船朝场地中心的一侧排成一段弧，相邻两个之间从船边砌一道掩体隔开——堵在一个出生点外面的人看不见、打不到从另一个出生点出来的人。
        /// 出生点周围清出一块空地；摆不下（出了场地）时报错。两方用同一套算法，场地关于中心对称时出生点也对称。
        /// </summary>
        void PlaceSquadSpawns(int f, Vec2 ship, Vec2 inward)
        {
            var q = Rules.Squad;
            if (q.SpawnPoints < 1) throw new ArgumentException("Squad.SpawnPoints must be at least 1");
            if (SquadSpawns.Length != Rules.Factions.Length) SquadSpawns = new Vec2[Rules.Factions.Length][];
            var pts = new Vec2[q.SpawnPoints];
            float shipR = Rules.Units[MatchRuleSet.UnitShip].Radius, size = Rules.ArenaSize;
            double baseAng = Math.Atan2(inward.Z, inward.X), arc = q.SpawnArcDeg * Math.PI / 180.0;
            for (int k = 0; k < pts.Length; k++)
            {
                double ang = baseAng + (k - (pts.Length - 1) * 0.5) * arc;
                pts[k] = new Vec2(ship.X + q.SpawnRing * (float)Math.Cos(ang), ship.Z + q.SpawnRing * (float)Math.Sin(ang));
                if (pts[k].X < 2f || pts[k].Z < 2f || pts[k].X > size - 2f || pts[k].Z > size - 2f)
                    throw new InvalidOperationException("spawn point " + k + " of side " + f + " falls outside the arena at (" + pts[k].X + ", " + pts[k].Z + "): fewer points, a smaller arc or a ship further from the edge");
            }
            // 掩体：相邻两个出生点正中间的方向上，从船边伸出去
            for (int k = 0; k + 1 < pts.Length; k++)
            {
                double ang = baseAng + (k + 0.5 - (pts.Length - 1) * 0.5) * arc;
                var dir = new Vec2((float)Math.Cos(ang), (float)Math.Sin(ang));
                Terrain.AddWall(ship + dir * (shipR + 1.5f), ship + dir * (q.SpawnRing + q.SpawnCoverBeyond));
            }
            for (int k = 0; k < pts.Length; k++) Terrain.ClearDisc(pts[k], q.SpawnClear);
            SquadSpawns[f] = pts;
        }

        /// <summary>玩家选出生点（SQD-11）：下一次出生（入场、复活）时生效。不是自己一方有的序号就不理。</summary>
        public void SubmitSpawnChoice(int entity, int point)
        {
            if ((uint)entity >= (uint)Count || E[entity].Kind != EntityKind.Player || SlotOf[entity] < 0) return;
            int f = E[entity].Faction;
            if ((uint)f >= (uint)SquadSpawns.Length || SquadSpawns[f] == null || (uint)point >= (uint)SquadSpawns[f].Length) return;
            SpawnChoice[SlotOf[entity]] = point;
        }

        /// <summary>代打用：己方哪个出生点附近的敌方玩家最少（一样多时取序号小的）。</summary>
        public int QuietestSpawn(int faction, float radius)
        {
            if ((uint)faction >= (uint)SquadSpawns.Length || SquadSpawns[faction] == null) return 0;
            int best = 0, bestN = int.MaxValue;
            for (int k = 0; k < SquadSpawns[faction].Length; k++)
            {
                int n = 0;
                for (int s = 0; s < SlotEntity.Length; s++)
                {
                    int e = SlotEntity[s];
                    if (E[e].Deployed && E[e].Alive && E[e].Faction != faction && Vec2.DistSq(E[e].M.Pos, SquadSpawns[faction][k]) <= radius * radius) n++;
                }
                if (n < bestN) { bestN = n; best = k; }
            }
            return best;
        }

        /// <summary>
        /// 离 want 最近、放得下半径 radius 的一块空地：先看 want 本身，再一圈一圈往外找（每圈 1 米、16 个方向），找到场地边为止；找不到报错。
        /// reachable：还要求每一方从出生点都能走到它跟前（场地的墙是随机生成的，正中可能是一个四面是墙的小格子——旗、船放在那里谁也到不了）。
        /// </summary>
        Vec2 ClearSpot(Vec2 want, float radius, bool reachable)
        {
            float size = Rules.ArenaSize;
            var field = reachable ? new DistanceField(Terrain.NavN) : null;
            for (int ring = 0; ring <= (int)size; ring++)
                for (int k = 0; k < (ring == 0 ? 1 : 16); k++)
                {
                    double ang = k * Math.PI / 8.0;
                    Vec2 at = new Vec2(want.X + ring * (float)Math.Cos(ang), want.Z + ring * (float)Math.Sin(ang));
                    if (at.X < radius || at.Z < radius || at.X > size - radius || at.Z > size - radius) continue;
                    if (Terrain.CircleBlocked(at.X, at.Z, radius)) continue;
                    if (!reachable) return at;
                    // 走得到：朝它跟前一圈里的某一点算一张寻路场，每一方的出生点都在场里
                    bool all = false;
                    for (int side = 0; side < 8 && !all; side++)
                    {
                        double sa = side * Math.PI / 4.0;
                        Vec2 near = new Vec2(at.X + (radius + 1f) * (float)Math.Cos(sa), at.Z + (radius + 1f) * (float)Math.Sin(sa));
                        if (near.X < 1f || near.Z < 1f || near.X > size - 1f || near.Z > size - 1f || Terrain.CircleBlocked(near.X, near.Z, 0.6f)) continue;
                        field.Build(Terrain, (int)Math.Floor(near.X / Terrain.NavCell), (int)Math.Floor(near.Z / Terrain.NavCell));
                        all = true;
                        for (int f = 0; f < Rules.Factions.Length && all; f++) if (Rules.Factions[f].Players > 0 && !field.Reached(Rules.Factions[f].Spawn)) all = false;
                    }
                    if (all) return at;
                }
            throw new InvalidOperationException("no clear" + (reachable ? ", reachable" : "") + " ground of radius " + radius + " anywhere near (" + want.X + ", " + want.Z + ")");
        }

        /// <summary>每个 tick：对局的钟、进入决战、旗的占领。</summary>
        void StepSquad()
        {
            var q = Rules.Squad;
            bool anyone = false;
            for (int s = 0; s < SlotEntity.Length; s++) { int e = SlotEntity[s]; if (E[e].Deployed) { anyone = true; SquadFielded[E[e].Faction] = true; } }
            if (!anyone || Ended) return;
            SquadTick++;
            if (!Showdown && SquadTick >= Ticks(q.ShowdownAtSec)) { Showdown = true; ShowdownRobots(); Emit(MatchEventType.Showdown, 0, 0, FlagPos); }
            if (!q.HasFlag) return;
            // 旗：圈里只有一方的活人，那一方就在占；累计
            int holder = -1; bool contested = false; float r2 = q.FlagRadius * q.FlagRadius;
            for (int s = 0; s < SlotEntity.Length; s++)
            {
                int e = SlotEntity[s];
                if (!E[e].Deployed || !E[e].Alive || Vec2.DistSq(E[e].M.Pos, FlagPos) > r2) continue;
                if (holder < 0) holder = E[e].Faction; else if (holder != E[e].Faction) contested = true;
            }
            FlagHolder = contested ? -1 : holder;
            if (FlagHolder >= 0) FlagHeldTicks[FlagHolder]++;
        }

        /// <summary>
        /// 进入决战时机器人的处理（GDD-06-R011、R043）：临时机器人报废，没投放的运兵舱与充能作废。
        /// 现在只有临时机器人（用户 2026-12-11：“暂时只有临时机器人，不做永久机器人”），所以是在场的机器人全部报废；永久机器人变掩体那一条等有了永久机器人再做。
        /// </summary>
        void ShowdownRobots()
        {
            var env = Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            for (int i = 0; i < Count; i++)
                if (E[i].Kind == EntityKind.Robot && E[i].Alive) Damage(-1, -1, 0, i, env, 1e9f, 0, 0, -1);
            for (int f = 0; f < Pods.Length; f++) { Pods[f].Charges = 0; Pods[f].Remaining = 0; }
            drops.Clear();
        }

        /// <summary>有实体被摧毁时：击杀对方机器人的玩家得升级道具（双船，DSH-04）；记下每一方“出局”的先后（船没了；决战里最后一人倒下）。</summary>
        void SquadDeath(int source, int target)
        {
            int perKill = Rules.Squad.ItemsPerRobotKill;
            if (perKill > 0 && E[target].Kind == EntityKind.Robot && source >= 0 && E[source].Kind == EntityKind.Player && E[source].Faction != E[target].Faction && UpgradeItems != null && SlotOf[source] >= 0)
                UpgradeItems[SlotOf[source]] += perKill;
            int f = E[target].Faction;
            if (f >= OutSeq.Length) return;
            bool ship = ShipEntity[f] == target;
            bool wiped = E[target].Kind == EntityKind.Player && Showdown && PlayersAlive(f) == 0;
            if (!ship && !wiped) return;
            OutSeq[f] = ++outCounter;
            OutMs[f] = (long)SquadTick * 1000L / Rules.TickHz;
        }

        /// <summary>用掉一个升级道具给某一项升一级（没有那一种元素在手时走这里）。</summary>
        bool SpendUpgradeItem(int q)
        {
            if (UpgradeItems == null || UpgradeItems[q] <= 0) return false;
            UpgradeItems[q]--;
            return true;
        }
    }
}
