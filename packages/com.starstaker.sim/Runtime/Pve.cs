// 主动 PvE 对局（V0.26.9）：对局的节奏、土著的进攻、堡垒的八个象限、地貌的招牌事件、能源动物。
// 这是 Simulation 的另一半：全部是确定性的对局状态，由规则集里的数据（PveRules）驱动；伤害一律走 Simulation.Damage 那一条管线。
// 原型 P1k（单机的 ZonePve.cs，2026-12-15 已删除）里的逻辑只在这里有一份。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        public PvePhase Phase;
        public int MatchTick;                 // 对局开始以来的 tick（第一名玩家入场时开始计）
        public int ElitesSpawned, MonstersAlive, NativeKills, AnimalsCaptured, FortBuildingsLost;
        int bossFirst = -1;
        /// <summary>这一局的首领有几只（PVE-105：文明 5 级是首领小队，其余是一只）。登场时定下。</summary>
        public int BossCount = 1;
        /// <summary>首领的实体编号（没开 PvE 为 -1）。首领小队时是其中还活着的第一只（界面的首领血条、部位显示跟着它）；都死了是第一只。</summary>
        public int BossEntity
        {
            get
            {
                if (bossFirst < 0) return -1;
                for (int k = 0; k < BossCount; k++) if (E[bossFirst + k].Alive) return bossFirst + k;
                return bossFirst;
            }
        }
        /// <summary>首领小队里第 k 只的实体（没开 PvE、k 出界为 -1）。</summary>
        public int BossAt(int k) { return bossFirst >= 0 && k >= 0 && k < BossCount ? bossFirst + k : -1; }
        public bool IsBoss(int e) { return bossFirst >= 0 && e >= bossFirst && e < bossFirst + BossCount; }
        public int BossesAlive { get { int n = 0; if (bossFirst >= 0) for (int k = 0; k < BossCount; k++) if (E[bossFirst + k].Alive) n++; return n; } }
        bool bossesOut;   // 首领登场了没有
        /// <summary>首领（小队）剩下的护盾占总量的多少：0 到 1。死了的算 0；还没登场是 1。</summary>
        public float BossLeft01
        {
            get
            {
                if (bossFirst < 0) return 0f;
                if (!bossesOut) return 1f;
                float left = 0f, max = 0f;
                // 打死的护盾是 0；时间到了撤走的（PVE-58）不在场但护盾还留着，照样算进“剩下的”
                for (int k = 0; k < BossCount; k++) { max += MaxShieldOf(bossFirst + k); left += Math.Max(0f, E[bossFirst + k].Shield); }
                return max > 0f ? left / max : 0f;
            }
        }
        public Vec2[] Beacon;                 // 每个阵营的信标：运兵舱的落点（GDD-06-R037、R052）
        // 外墙的八段各自最近一次挨打：哪个 tick、那格墙外侧的位置（机器人去守的地方）。按段分开记：几段同时挨打时机器人各去离自己最近的一段，
        // 不会被“最近挨打的那一处”来回牵着跑（2026-12-10 实测：只记一处时，一群机器人在堡垒里穿来穿去）
        public readonly int[] BuildingHitTick = NeverHit();
        public readonly Vec2[] BuildingHitAt = new Vec2[Terrain.MaxFortBuildings];
        static int[] NeverHit() { var a = new int[Terrain.MaxFortBuildings]; for (int k = 0; k < a.Length; k++) a[k] = int.MinValue / 2; return a; }
        // 地貌事件此刻的状态（画面与测试读）
        public bool HurricaneOn; public Vec2 HurricanePos;
        public ZoneStage WormStage = ZoneStage.End; public float WormHeadX, WormCentreX;
        public bool Flooded, RoofBroken, LandBridges;

        int monFirst, monCount, eliteFirst, eliteCount, animalFirst, animalCount, octFirst;
        /// <summary>运输船是哪个实体（Pve.Ship）；没有是 -1。每方一艘的对局（双船，Pve.ShipEachSide）里是 0 方的那一艘，后面挨着 1 方的。</summary>
        public int PveShipEntity = -1;
        /// <summary>f 方的运输船是哪个实体；这一方没有船是 -1。</summary>
        public int PveShipOf(int f) { return PveShipEntity < 0 || f < 0 || f >= Rules.Factions.Length || !Rules.Pve.HasShip(f) ? -1 : Rules.Pve.ShipEachSide ? PveShipEntity + f : PveShipEntity; }
        /// <summary>实体 e 是不是场上的一艘运输船。</summary>
        public bool IsPveShip(int e) { return PveShipEntity >= 0 && e >= PveShipEntity && e < PveShipEntity + ShipCount(Rules); }
        static int ShipCount(MatchRuleSet rules) { return !rules.Pve.Ship ? 0 : rules.Pve.ShipEachSide ? rules.Factions.Length : 1; }
        int monScan, nextEliteTick, nextAnimalTick, nextHurricaneTick, squadSide, wormCycle = -1;
        float spawnAcc, squadAt, baseWater;
        Vec2 hurricaneEnd;
        int weakWall = -1, weakTick = -1;
        DistanceField fortField;              // 朝堡垒中心的寻路场：常备一张，地形变了才重算
        struct AnimalState { public int NeedTicks, LeaveTick; public float Near; }
        AnimalState[] animals;
        bool[] displaced; Vec2[] displaceTo;  // 按席位：被卷走、冲走的玩家，过一会儿出现在哪里

        public int MatchTicksLeft { get { return Math.Max(0, MatchTotalTicks - MatchTick); } }
        /// <summary>主动 PvE 开战之后不再接受加入（PVE-51）。别的对局、还没开战的 PvE 都是开着的。</summary>
        public bool JoinClosed { get { return Rules.Pve.Active && Phase != PvePhase.None; } }
        public bool MatchRunning { get { return Phase == PvePhase.Swarm || Phase == PvePhase.Boss; } }
        public int FortBuildingEntity(int octant) { return octFirst + octant; }
        public int AnimalFirst { get { return animalFirst; } }
        public int AnimalSlots { get { return animalCount; } }
        /// <summary>能源动物的捕获进度 0 到 1；这个实体不是在场的能源动物时为负。</summary>
        public float AnimalProgress(int entity)
        {
            int k = entity - animalFirst;
            if (animals == null || (uint)k >= (uint)animalCount || !E[entity].Alive) return -1f;
            return animals[k].Near / animals[k].NeedTicks;
        }

        static int EliteWaves(PveRules p)
        {
            int n = 0;
            for (float t = p.EliteEverySec; t < p.MatchSec - p.BossLastSec; t += p.EliteEverySec) n++;
            return p.Timed || p.Pvp ? n : Math.Max(1, n);   // 不限时的局精英一直来（位置循环用，见 StepPve）：至少留一波的位置
        }

        static int MaxEliteGroup(PveRules p)
        {
            int g = 0;
            int mul = 1, extra = 0;
            foreach (int m in p.PartySquadMul) mul = Math.Max(mul, m);
            foreach (int e in p.PartyEliteExtra) extra = Math.Max(extra, e);
            foreach (var c in p.Civ) g = Math.Max(g, (c.EliteGroup + extra) * c.EliteSquads * mul);
            return g;
        }

        /// <summary>PvE 对局要用的实体：小怪的名额、精英、首领、能源动物、堡垒的八个象限。开局时都不在场（象限除外）。</summary>
        static int PveEntityCount(MatchRuleSet rules)
        {
            var p = rules.Pve;
            return p.MaxMonsters + EliteWaves(p) * MaxEliteGroup(p) + p.BossSquadMax + p.Animals.MaxAlive + (p.Build.Enabled ? Terrain.MaxFortBuildings : FortBuildingCount(rules)) + ShipCount(rules) + GarrisonSlots(rules, p.Party);
        }

        /// <summary>这套规则的堡垒有几栋外墙：围墙的蓝图定型出来的建筑单位数（与 Terrain.PlaceFortress 用的是同一份蓝图、同一段定型）。</summary>
        public static int FortBuildingCount(MatchRuleSet rules) { int natives; return FortBuildingCount(rules, out natives) + natives; }
        /// <summary>同上，分两边数（TPL-R58）：返回归守方玩家的栋数，natives 是归土著的（用到前 Pve.Fort.NativeParts 块零件的）。</summary>
        public static int FortBuildingCount(MatchRuleSet rules, out int natives)
        {
            natives = 0;
            if (Forts.IsNone(rules.Pve.Fort.Layout)) return 0;
            var baked = Bake.Run(Blueprints.Fort(rules.Pve.Fort), new Vec3(0f, 0f, 0f));
            var native = new bool[baked.Units.Length];
            for (int i = 0; i < rules.Pve.Fort.NativeParts && i < baked.UnitOfSolid.Length; i++) native[baked.UnitOfSolid[i]] = true;
            foreach (bool x in native) if (x) natives++;
            return baked.Units.Length - natives;
        }

        void InitPve(int idx)
        {
            var p = Rules.Pve;
            int wild = Rules.WildFaction;
            monFirst = idx; monCount = p.MaxMonsters;
            for (int k = 0; k < monCount; k++) Spawn(idx++, EntityKind.Monster, wild, (short)p.NativeGrunt, Terrain.MainRoom, new Vec2(0, 0), false);
            eliteFirst = idx; eliteCount = EliteWaves(p) * MaxEliteGroup(p);
            for (int k = 0; k < eliteCount; k++) Spawn(idx++, EntityKind.Monster, wild, (short)p.NativeElite, Terrain.MainRoom, new Vec2(0, 0), false);
            bossFirst = idx;
            for (int k = 0; k < p.BossSquadMax; k++) Spawn(idx++, EntityKind.Monster, wild, (short)p.NativeBoss, Terrain.MainRoom, new Vec2(0, 0), false);
            animalFirst = idx; animalCount = p.Animals.MaxAlive;
            for (int k = 0; k < animalCount; k++) Spawn(idx++, EntityKind.Monster, Rules.NeutralFaction, MatchRuleSet.UnitAnimalLow, Terrain.MainRoom, new Vec2(0, 0), false);
            octFirst = idx;
            if (Terrain.FortBuildings > BuildingHitTick.Length) throw new InvalidOperationException("the fortress has " + Terrain.FortBuildings + " wall buildings; the wall-under-attack record holds " + BuildingHitTick.Length);
            for (int k = 0; k < Terrain.FortBuildings; k++) SpawnFortBuilding(k);
            idx = octFirst + (p.Build.Enabled ? Terrain.MaxFortBuildings : Terrain.FortBuildings);   // 当场建造：建筑的位置按上限留好（FortBuild.cs）
            // 运输船（Pve.Ship）：停在船的落点上，是个打得着的东西，归带它来的那一方（占领局是守方玩家，产区 PvP 是进攻方，双船每方一艘）；被打掉，它的主人就输了（见 PveDeath）
            if (p.Ship)
            {
                PveShipEntity = idx;
                for (int f = 0; f < Rules.Factions.Length; f++) if (p.HasShip(f)) Spawn(idx++, EntityKind.Monster, f, MatchRuleSet.UnitShip, Terrain.MainRoom, Terrain.ShipSpotOf(f), true);
            }
            InitGarrison(ref idx);   // 有土著堡垒的占领局：驻军的位置（别的对局是 0 个，NativeGarrison.cs）
            InitFortPower();
            InitFortArms();   // 堡垒上的攻击组件（ARC-R298）
            InitFortRepair(); // 上一局留下的损伤、带进来的维修素材（ARC-R324、R329）
            if (p.PvpFlag) { FlagPos = Terrain.FlagSpot; FlagHeldTicks = new int[Rules.Factions.Length]; }   // 小队：中场的旗（位置是场地定的）
            if (p.Pvp) SquadSpawns = Terrain.SquadSpawns;   // 产区 PvP 双方的固定复活点（场地定的，Terrain.PlaceSpawnRings）
            if (p.Warehouse) InitBuildFunds();   // 仓库带进对局（所有 PvE；PvP 禁用仓库，TPL-R34）
            if (p.Build.Enabled) InitFortBuild();
            animals = new AnimalState[animalCount];
            displaced = new bool[SlotEntity.Length]; displaceTo = new Vec2[SlotEntity.Length];
            fortField = new DistanceField(Terrain.NavN);
            Beacon = new Vec2[Rules.Factions.Length];
            for (int f = 0; f < Beacon.Length; f++) { Beacon[f] = DefaultBeacon(f); Rally[f] = Beacon[f]; } // 集合点默认就是落点：机器人落地后原地待命（GDD-06-R053）
            baseWater = Terrain.WaterLevel;
        }

        /// <summary>这一局按几个人算（等几个人到齐才开战、怪多少、掉落上限）：开局给的人数（Pve.Party）；有人答应了没来，就是真的到了的那几个（StartWithThosePresent）。</summary>
        public int PartySize { get; private set; }
        /// <summary>还没开战、不再等没到的人（STN-R160“人数和难度照实际进去的人算”）：照此刻在场的人数开战。已经开战了就什么都不做。产区 PvP 不走这里（ArenaHost.StartWithThosePresent 分开）。</summary>
        public void StartWithThosePresent()
        {
            if (Phase != PvePhase.None || !Rules.Pve.Active || Rules.Pve.Pvp) return;
            int present = 0;
            for (int q = 0; q < SlotEntity.Length; q++) if (E[SlotEntity[q]].Deployed) present++;
            PartySize = Math.Max(1, Math.Min(PartySize, present));
        }

        // ------------------------------------------------------------------ 对局的节奏（PVE-01）
        void StepPve()
        {
            var p = Rules.Pve;
            if (Phase == PvePhase.None)
            {
                // 小队全员入场时开战（PVE-63）；人没到齐时钟不走
                int present = 0;
                for (int q = 0; q < SlotEntity.Length; q++) if (E[SlotEntity[q]].Deployed) present++;
                if (p.Pvp ? !BothSidesReady() : present < PartySize) return;   // 产区 PvP：双方各到齐 Party 个人（人数一样，TPL-R80）
                Phase = PvePhase.Swarm;
                nextEliteTick = Ticks(p.EliteEverySec); nextAnimalTick = Ticks(p.Animals.FirstSec); nextHurricaneTick = Ticks(p.HurricaneEverySec);
                for (int f = 0; f < Pods.Length; f++) Pods[f].NextProduceTick = Tick + Ticks(Rules.Pods.ProduceEverySec); // 车间从对局开始时开工
                PlaceGarrison();   // 有土著堡垒的：驻军上岗
                EmitPhase(0, 0);
            }
            if (!MatchRunning) return;
            MatchTick++;
            float t = MatchTick * Dt;
            if (fortField.TerrainVersion != Terrain.Version) fortField.Build(Terrain, (int)Math.Floor(Terrain.FortCentre.X / Terrain.NavCell), (int)Math.Floor(Terrain.FortCentre.Z / Terrain.NavCell));

            if (p.Pvp) StepPvp(); else StepNatives(t);   // 进攻的是谁：别的玩家（Pve.Pvp.cs），还是土著
            StepZoneEvent(t);
            StepBossGrow();   // 首领的变身读条走完就巨大化（ARC-R475）
            if (Rules.Pve.Build.Enabled) StepConstruction();   // 当场建造的建筑往前建一步（FortBuild.cs）
            StepFortPower();
            StepFortFloat();  // 空中堡垒的坠落与升回（ARC-R403、R406）
            StepFortArms();   // 堡垒上的攻击组件（ARC-R296 至 R298；原来占位的炮台 StepTurrets 删掉了）
            StepFortRepair(); // 己方玩家在附近的建筑每秒恢复 4%（ARC-R328）
            if (!p.Pvp && MatchTick >= nextAnimalTick)
            {
                nextAnimalTick = MatchTick + Ticks(rng.Range(p.Animals.EveryMinSec, p.Animals.EveryMaxSec));
                SpawnAnimal();
            }
            if (MatchRunning && NativeFortTaken()) EndMatch(PvePhase.Won);   // 有土著堡垒的占领局：拿下了就赢（TPL-R04、R55）
            if (MatchRunning && p.Pvp) PvpVerdict();   // 产区 PvP：外墙全毁、决战里全灭（Pve.Pvp.cs）
            if (MatchRunning && Rules.Pve.Timed && MatchTick >= MatchTotalTicks) TimeUp();
        }

        /// <summary>土著这一步来多少（PvE）：小怪越往后越密，精英一波一波来，最后一段首领登场。</summary>
        void StepNatives(float t)
        {
            var p = Rules.Pve;
            // 小怪：越往后越密；同时在场有上限
            spawnAcc += (p.SpawnBasePerSec + p.SpawnRampPerMin * t / 60f) * p.SpawnMul(PartySize) * Dt;
            // 3 级文明起按小队来（PVE-111）：攒够一队才一起进场，每一队换一处边界；1、2 级一只一只来，四面都有
            int batch = p.Behaviour.Squads ? Math.Max(1, p.SquadSize) : 1;
            while (spawnAcc >= batch)
            {
                spawnAcc -= batch;
                if (p.Behaviour.Squads) { squadSerial++; squadSide = (squadSide + 1 + rng.Range(0, 3)) % 4; squadAt = rng.Range(-p.SquadCentreFrac, p.SquadCentreFrac); }
                for (int b = 0; b < batch; b++)
                if (MonstersAlive < p.MonsterCap) SpawnSwarm(t);
            }
            int bossAt = Ticks(p.MatchSec) - Ticks(p.BossLastSec);
            if (Phase == PvePhase.Swarm && MatchTick >= bossAt && !Rules.Pve.HasNativeFort)   // 有土著堡垒的：首领是驻军，守在指挥室旁，派来的兵里不出首领（第六十五节第 5 条）
            {
                // 最后一段：首领登场，不再来精英
                Phase = PvePhase.Boss;
                // 文明 5 级是首领小队（PVE-105），在同一处登场，彼此错开一个身位
                BossCount = p.CivLevel >= p.BossSquadFromCiv ? Math.Max(1, Math.Min(p.BossSquad, p.BossSquadMax)) : 1;
                float br = Rules.Units[p.NativeBoss].Radius;
                Vec2 entry = BigEntry(br, p.BossEntryDist);
                for (int k = 0; k < BossCount; k++)
                    Place(bossFirst + k, p.NativeBoss, k == 0 ? entry : FindFree(Terrain.MainRoom, entry + new Vec2((float)Math.Cos(k * 2.0943951f), (float)Math.Sin(k * 2.0943951f)) * (br * 2.5f), br * 2f));
                bossesOut = true;
                EmitPhase(1, bossFirst);
            }
            else if (Phase == PvePhase.Swarm && MatchTick >= nextEliteTick)
            {
                nextEliteTick += Ticks(p.EliteEverySec);
                int per = p.Behaviour.EliteGroup + p.PartyEliteExtra[PartySize], squads = p.Behaviour.EliteSquads * p.PartySquadMul[PartySize], n = per * squads, first = eliteFirst + eliteNext % eliteCount, placed = 0;
                int side = squadSide;
                for (int q = 0; q < squads; q++)
                {
                    // 每一队从自己的一侧来：成队进攻的文明（3 级起）这一刻集中在 squadSide 那一侧，后面的队依次换到对面、两旁
                    Vec2 at = BigEntry(Rules.Units[p.NativeElite].Radius, 0f);
                    for (int k = 0; k < per; k++)
                    {
                        // 位置循环用：不限时的局（有土著堡垒的占领局）精英比开局留的波数多，从头再用；那个位置上的还活着，这一只就不来。
                        // 原来一直往后写，写出精英的位置，把首领、能源动物、建筑的实体盖掉（审查 r420 至 r440 X2）。限时的局每个位置只用一次，和原来一样
                        int e = eliteFirst + (eliteNext + q * per + k) % eliteCount; Vec2 land = FindFree(Terrain.MainRoom, at, p.LandingSpread);
                        if (E[e].Alive) continue;
                        Place(e, p.NativeElite, land); placed++;
                    }
                    if (q == 0) side = squadSide;
                    squadSide = (side + (q + 1) * 2 + (q + 1) / 2) % 4;
                }
                squadSide = side;
                eliteNext += n; ElitesSpawned += placed;
                EmitPhase(placed, first);
            }
        }

        /// <summary>
        /// 有土著堡垒的占领局（TPL-R04、R55）：土著的外墙每一段被毁或被渗透（可以混着）、土著的设施每一座被渗透或被毁，就拿下了。
        /// 指挥室不能渗透、只能打毁（ARC-R354）。别的对局（没有土著的建筑）一直是 false。
        /// </summary>
        public bool NativeFortTaken()
        {
            if (!NativeFortStanding) return false;
            for (int k = 0; k < Terrain.FortBuildings; k++) if (Terrain.FortBuildingIsNative(k) && !NativeBuildingTaken(k)) return false;
            return true;
        }

        /// <summary>这一局立着土著堡垒、每栋的状态也有了（胜负、代打找目标先问这一句）。</summary>
        public bool NativeFortStanding { get { return Rules.Pve.HasNativeFort && Terrain.HasFort && FortDown.Length == Terrain.FortBuildings; } }

        /// <summary>还没拿下的土著建筑几栋（没有土著堡垒是 0）。</summary>
        public int NativeBuildingsLeft()
        {
            int n = 0;
            if (NativeFortStanding) for (int k = 0; k < Terrain.FortBuildings; k++) if (Terrain.FortBuildingIsNative(k) && !NativeBuildingTaken(k)) n++;
            return n;
        }

        /// <summary>第 k 栋（土著的）此刻拿下了没有。</summary>
        public bool NativeBuildingTaken(int k) { return NativeBuildingTaken(Terrain.Fort.Units[k], Terrain.FortBuildingAlive(k), FortDown[k]); }

        /// <summary>一栋土著建筑拿下了没有：打毁了，或者被渗透了（指挥室只能打毁，ARC-R354）。胜负（NativeFortTaken）、代打、客户端的界面（还剩几段、几座）用的是这同一条。</summary>
        public static bool NativeBuildingTaken(BuildingUnit u, bool alive, BuildingDown down) { return !alive || ((down & BuildingDown.Infiltrated) != 0 && !u.IsCommand); }

        void EmitPhase(int count, int entity) { Emit(MatchEventType.PvePhase, (int)Phase, count, new Vec2(0f, 0f), entity); }

        void EmitZone(ZoneEvent kind, ZoneStage stage, Vec2 at, float range) { Emit(MatchEventType.ZoneEvent, (int)kind, (int)stage, at, 0, range); }

        /// <summary>把一个不在场的实体编号换成 unit、放到 at 处上场。</summary>
        int squadSerial;
        int eliteNext;   // 下一只精英用精英位置里的第几个（循环用）

        /// <summary>
        /// 成队的小怪追玩家的范围有限（PVE-114）：从盯上玩家的那一刻所在的位置算，追出 SquadChaseDist 就放弃，
        /// 之后 SquadGiveUpSec 内不再理玩家（回去拆堡垒）。玩家靠走位就能甩开一个小队。在每次重新找目标之后调用。
        /// </summary>
        void SquadChase(int i)
        {
            var p = Rules.Pve;
            bool onPlayer = E[i].Target >= 0 && E[E[i].Target].Kind == EntityKind.Player;
            if (!onPlayer) { E[i].Chasing = false; return; }
            if (Tick < E[i].NoChaseUntil) { E[i].Target = -1; E[i].Chasing = false; return; }
            if (!E[i].Chasing)
            {
                if (Vec2.DistSq(E[i].M.Pos, E[E[i].Target].M.Pos) > p.SquadNoticeDist * p.SquadNoticeDist) { E[i].Target = -1; return; }
                E[i].Chasing = true; E[i].ChaseFrom = E[i].M.Pos; return;
            }
            if (Vec2.DistSq(E[i].M.Pos, E[i].ChaseFrom) <= p.SquadChaseDist * p.SquadChaseDist) return;
            E[i].Target = -1; E[i].Chasing = false; E[i].NoChaseUntil = Tick + Ticks(p.SquadGiveUpSec);
        }

        void Place(int i, int unit, Vec2 at)
        {
            Spawn(i, EntityKind.Monster, E[i].Faction, (short)unit, Terrain.MainRoom, at, true);
            if (RogMain != null) GiveNpcSecondary(i);
        }

        /// <summary>
        /// 刷一只小怪。飞行还是地面、有没有投射角色，由地貌的安排（LandMatchRules）与文明等级的行为（CivBehaviour）决定；
        /// 地面怪物的出生点必须走得到堡垒（WLD-47：不会飞的只走陆路），找不到这样的点这一只就不刷。
        /// </summary>
        void SpawnSwarm(float t)
        {
            var p = Rules.Pve;
            var land = p.Lands[(int)Rules.Landform];
            bool groundOk = t >= land.GroundFromSec && t < land.GroundUntilSec, flyOk = t >= land.FlyersFromSec && land.FlyerShare > 0f;
            if (!groundOk && !flyOk) return;
            bool fly = !groundOk || (flyOk && rng.Next01() < land.FlyerShare);
            int unit = fly ? p.NativeFlyer : p.Behaviour.Shooters && rng.Next01() < p.ShooterShare ? p.NativeShooter : p.NativeGrunt;
            Vec2 at;
            if (fly) at = RoofBroken ? FindFree(Terrain.MainRoom, Terrain.RoofHole, p.LandingSpread) : EdgePoint(Rules.Units[unit].Radius); // 破顶之后，飞行怪物从破口涌入（WLD-117）
            else if (!GroundEntry(Rules.Units[unit].Radius, out at)) return;
            int free = -1;
            int reuse = Ticks(p.SlotReuseSec);
            for (int k = 0; k < monCount && free < 0; k++)
            {
                int i = monFirst + (monScan + k) % monCount;
                if (!E[i].Deployed || (!E[i].Alive && Tick >= E[i].RespawnTick + reuse)) free = i;
            }
            if (free < 0) return;
            monScan = free - monFirst + 1;
            Place(free, unit, at);
            if (p.Behaviour.Squads) E[free].Squad = squadSerial;
            MonstersAlive++;
        }

        /// <summary>
        /// 对局结束（产区上的对局只有这一个出口）。Won：守方胜（PvE 打死首领、拿下土著堡垒；产区 PvP 打掉对方的船、决战里全灭对方）；TimeUp：守到时间到，也是守方胜（PVE-58）；
        /// Lost：进攻的一方胜（土著，或产区 PvP 的进攻方玩家）。土著与能源动物退场（PVE-01：首领撤退）。
        /// </summary>
        void EndMatch(PvePhase outcome)
        {
            Phase = outcome;
            Ended = true;
            Winner = outcome == PvePhase.Draw ? -1 : outcome == PvePhase.Lost ? (Rules.Pve.Pvp ? Rules.Pve.Attackers : Rules.WildFaction) : Rules.Pve.Defenders;
            for (int i = monFirst; i < octFirst; i++) E[i].Alive = false;
            for (int k = 0; k < garCount; k++) E[garFirst + k].Alive = false;   // 驻军排在建筑和船后面，不在上面那一段里
            MonstersAlive = 0;
            HurricaneOn = false;
            SettleLoot(outcome != PvePhase.Lost);
            EmitPhase(0, 0);
            Emit(MatchEventType.MatchEnd, Winner, (int)outcome, new Vec2(0f, 0f));
        }

        /// <summary>时间到（PVE-01）：首领撤退，堡垒还在的每个象限随机损失一部分耐久。先定结局，再结算损伤：这时被打穿的象限不改结局。</summary>
        void TimeUp()
        {
            var p = Rules.Pve;
            if (anyGrown) { EndMatch(PvePhase.TimeUp); return; }   // 巨大化以后超时：首领直接逃跑，玩家胜利（ARC-R472）
            // 产区里还没有堡垒（ARC-R320 新产区没有初始堡垒）：谈不上守住，时间到算失败；打死首领仍算赢（ARC-R322）
            // 开局时每栋都是上一局留下、还没修的废墟（ARC-R324）：同样没有堡垒可守
            if (!Terrain.HasFort || (Terrain.FortBuildingMask & Terrain.FortDefenderBits).IsEmpty) { EndMatch(PvePhase.Lost); return; }   // 只看守方玩家的（土著的建筑不算，审查 D13）
            EndMatch(PvePhase.TimeUp);
            for (int k = 0; k < Terrain.FortBuildings; k++)
                if (E[octFirst + k].Alive && !Terrain.FortBuildingIsNative(k)) EnvDamage(octFirst + k, FortBuildingFull(k) * rng.Range(p.RetreatDamageMinFrac, p.RetreatDamageMaxFrac));
        }

        /// <summary>第 k 栋归哪个阵营：土著的建筑是土著阵营（墙上的武器打玩家、玩家打得到它，TPL-R55），别的归守方玩家。</summary>
        short FortBuildingUnit(int k) { return (short)(Terrain.FortBuildingIsNative(k) ? MatchRuleSet.UnitNativeBuilding : MatchRuleSet.UnitFortBuilding); }
        /// <summary>第 k 栋的满耐久（土著的、玩家的各是各的，TPL-R58）。</summary>
        public float FortBuildingFull(int k) { return Rules.FortBuildingFull(Terrain.FortBuildingIsNative(k)); }
        int FortBuildingFaction(int k) { return Terrain.FortBuildingIsNative(k) ? Rules.WildFaction : Rules.Pve.Defenders; }

        /// <summary>第 k 栋的实体上场（开局、当场建造重新定型以后）：整平了地的堡垒都在 FortBase；产区里的堡垒每栋各自贴地（ARC-R316），取这一栋自己的墙脚。</summary>
        void SpawnFortBuilding(int k)
        {
            int e = octFirst + k;
            Spawn(e, EntityKind.Structure, FortBuildingFaction(k), FortBuildingUnit(k), Terrain.MainRoom, Terrain.FortBuildingCorner(k, 0f), true);
            E[e].M.Y = Forts.IsZone(Rules.Pve.Fort.Layout) ? Terrain.Fort.Units[k].Min.Y : Terrain.FortBase;
        }

        /// <summary>有实体被摧毁时（Die 调它）：象限被毁改地形，八个都没了即失败；首领被击杀即胜利（PVE-01）。</summary>
        void PveDeath(int source, int target)
        {
            if (IsPveShip(target)) { if (MatchRunning) { if (Rules.Pve.Pvp) WonBy = WinReason.ShipDestroyed; EndMatch(E[target].Faction == Rules.Pve.Defenders ? PvePhase.Lost : PvePhase.Won); } return; }   // 运输船被打掉，它的主人输：占领失败（TPL-R16）；产区 PvP 是守方赢（TPL-R12）；双船是对方赢
            if (E[target].Kind == EntityKind.Structure)
            {
                int octant = target - octFirst;
                if (!Terrain.FortBuildingIsNative(octant)) FortBuildingsLost++;   // 土著的建筑被打毁不算守方损失的（TPL-R58）
                Terrain.SetFortBuildings(Terrain.FortBuildingMask.Without(octant)); StepFortPower(); // 这个象限的墙不再挡路、挡弹道，也不再吸收伤害（PVE-07）
                Emit(MatchEventType.FortBuildingDestroyed, source, octant, E[target].M.Pos);
                if (Terrain.FortBuildingMask.IsEmpty && MatchRunning && !Rules.Pve.Ship && !Rules.Pve.Pvp) EndMatch(PvePhase.Lost);   // 带船的那一局（占领无主产区）输赢看运输船（TPL-R16）；守自己产区的对局能当场建造（STN-R72）也照旧——建筑全没了算输；产区 PvP 只看外墙、每步判一次（StepPvp）
                return;
            }
            if (E[target].Faction != Rules.WildFaction) return;
            NativeKills++;
            if (target >= monFirst && target < monFirst + monCount) MonstersAlive--;
            if (IsBoss(target) && BossesAlive == 0 && MatchRunning && !Rules.Pve.HasNativeFort) EndMatch(PvePhase.Won); // 首领（小队）全部打死才算赢；有土著堡垒的占领局打死首领不算赢（第六十五节第 4 条）
        }

    }
}
