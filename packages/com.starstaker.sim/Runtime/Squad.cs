// 战术小队 PvP（GDD-12 摘要：“小队无机器人”“摧毁对方船”“20分钟死斗”；用户 2026-12-11 13:27 的裁定 SQD-01 至 SQD-07）。
// 这里放的是“按目标分胜负”的那一层：运输船、中场的旗、20 分钟决战，以及开局发的肉鸽升级道具。
// 胜利方式是一张表（SquadRules.WinConditions 里写名字），每一种是一个 IWinEvaluator；以后加新的胜利方式只加一个类、在 WinEvaluators.Create 里登记一个名字。
using System;

namespace StarStaker.Sim
{
    /// <summary>对局是怎么分出胜负的（MatchEnd 事件的 B）。</summary>
    public enum WinReason { None = 0, ShipDestroyed = 1, FlagHeld = 2, LastStanding = 3, WallsDown = 4, TimeUp = 5 }

    public sealed class SquadRules
    {
        // ---- 运输船（SQD-03）。数值与位置都是占位：归档只有“摧毁对方船”“运输船可摧毁”----
        public float ShipBehindSpawn = 8f;   // 占位：船停在本方出生点背后（远离场地中心的一侧）这么远
        // ---- 出生点（SQD-11，用户 2026-12-11 17:56：“给运输船设置多个出生点，相互用掩体隔离，玩家可以选择出生位置，避免被对方包围堵截”）。个数与摆法是占位 ----
        public int SpawnPoints = 3;          // 占位：每条船几个出生点
        public float SpawnRing = 9f;         // 占位：出生点离船心这么远，朝场地中心的一侧排成一段弧
        public float SpawnArcDeg = 70f;      // 占位：从船看过去，相邻两个出生点隔这么多度
        public float SpawnClear = 2.5f;      // 占位：出生点周围这么大的范围里没有墙
        public float SpawnCoverBeyond = 4f;  // 占位：隔开相邻出生点的掩体，从船边一直伸到比出生点还远这么多
        // ---- 场地（SQD-13，用户 2026-12-11：“暂时还是用随机地图来测吧，大不了随机地貌随机地形生成半张地图，然后生成对称的另一半”）----
        /// <summary>
        /// 这种玩法会出现哪些地貌，逗号分开：flat（平地加随机墙段）、plain、desert、canyon、archipelago、ruins。每一局按种子从里面挑一种；
        /// 挑到的那种摆不下船和出生点（落在水里、崖上，或者走不到中场）就顺着这张表换下一种。测试与试玩可以只写一种。
        /// </summary>
        public string Landforms = "flat,plain,desert,canyon,archipelago,ruins";
        // ---- 中场的旗（SQD-04）----
        public float FlagRadius = 6f;        // 占位：站进旗周围这么大的圈里算在占旗
        public float FlagHoldSec = 600f;     // 先占满 10 分钟的一方直接胜利（累计）
    }

    public sealed partial class Simulation
    {
        /// <summary>中场的旗：此刻谁在占（只有一方的人站在圈里时是那一方；没人或不止一方为 -1），以及每一方累计占了多少 tick。</summary>
        public int FlagHolder = -1; public int[] FlagHeldTicks = new int[0];
        public Vec2 FlagPos;
        /// <summary>已经进入决战（玩家不能复活）。</summary>
        public bool Showdown;
        /// <summary>每名玩家（席位）还剩几个肉鸽升级道具。</summary>
        public int[] UpgradeItems;
        /// <summary>分出胜负的原因（还没分出为 None）。</summary>
        public WinReason WonBy;

        /// <summary>按目标分胜负的玩法（战术小队、双船）已经分出胜负：玩家不能再操作人物，也不再有伤害（SQD-12，用户 2026-12-11 17:56：“对局结束以后跳出结算画面，玩家无法操作人物”）。</summary>
        /// 产区 PvP 也是（2026-12-19 在 Unity 里看到：结算画面出来以后双方还在打，堡垒接着被拆、守方代打追着人打）。
        public bool MatchOver { get { return Ended && Rules.Pve.Pvp; } }

        /// <summary>每方的出生点（[阵营][第几个]）；每个座位选的是第几个。</summary>
        public Vec2[][] SquadSpawns = new Vec2[0][];
        public int[] SpawnChoice = new int[0];
        /// <summary>产区 PvP：“自动挑”的序号（线上也是这个数）。</summary>
        public const int AutoSpawn = 255;
        /// <summary>这个座位选的复活点；产区 PvP 里没选过是 -1（自动）。</summary>
        public int SpawnChoiceOf(int slot) { return slot >= 0 && slot < SpawnChoice.Length ? SpawnChoice[slot] : -1; }

        /// <summary>玩家选出生点（SQD-11）：下一次出生（入场、复活）时生效。不是自己一方有的序号就不理。</summary>
        /// 产区 PvP（TPL-R80“给几个固定的复活点”）：同一条指令；没选过、或选了 AutoSpawn 的人去附近对方玩家最少的那一个（FixedSpawn）。
        /// 在指挥室里复活的一方（STN-R80“可以让玩家选择复活在哪一间”）：也是这一条指令，序号是第几间指挥室；只能选还在的那一间
        /// （产区 PvP 里被打掉的也能选：全打掉以后在它的废墟上复活，TPL-R82）。没选过、选了 AutoSpawn 的是序号最小的那一间（CommandSpawn）。
        public void SubmitSpawnChoice(int entity, int point)
        {
            if ((uint)entity >= (uint)Count || E[entity].Kind != EntityKind.Player || SlotOf[entity] < 0) return;
            int f = E[entity].Faction;
            bool rooms = UsesCommandRoom(entity);
            if (!rooms && ((uint)f >= (uint)SquadSpawns.Length || SquadSpawns[f] == null)) return;   // 这一方没有可选的复活点
            if (SpawnChoice.Length != SlotEntity.Length) { SpawnChoice = new int[SlotEntity.Length]; for (int s = 0; s < SpawnChoice.Length; s++) SpawnChoice[s] = -1; }
            if (point == AutoSpawn) { SpawnChoice[SlotOf[entity]] = -1; return; }
            if (rooms) { if ((uint)point >= (uint)Terrain.CommandRooms.Length || (!Rules.Pve.Pvp && !Terrain.CommandAlive(point))) return; }
            else if ((uint)point >= (uint)SquadSpawns[f].Length) return;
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

        /// <summary>中场的旗（SQD-04）：圈里只有一方的活人，那一方就在占；累计。老的小队那一套和产区 PvP 那一套上的小队（Pve.PvpFlag）走的是这同一段。</summary>
        void StepFlag()
        {
            int holder = -1; bool contested = false; float r2 = Rules.Squad.FlagRadius * Rules.Squad.FlagRadius;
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
            for (int i = 0; i < Count; i++)
                if (E[i].Kind == EntityKind.Robot && E[i].Alive) EnvDamage(i, 1e9f);
            for (int f = 0; f < Pods.Length; f++) { Pods[f].Charges = 0; Pods[f].Remaining = 0; }
            drops.Clear();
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
