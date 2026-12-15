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
            return n;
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
            return p.MaxMonsters + EliteWaves(p) * MaxEliteGroup(p) + p.BossSquadMax + p.Animals.MaxAlive + FortBuildingCount(rules);
        }

        /// <summary>这套规则的堡垒有几栋外墙：围墙的蓝图定型出来的建筑单位数（与 Terrain.PlaceFortress 用的是同一份蓝图、同一段定型）。</summary>
        public static int FortBuildingCount(MatchRuleSet rules) { return Forts.IsNone(rules.Pve.Fort.Layout) ? 0 : Bake.Run(Blueprints.Fort(rules.Pve.Fort), new Vec3(0f, 0f, 0f)).Units.Length; }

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
            for (int k = 0; k < Terrain.FortBuildings; k++)
            {
                Spawn(idx++, EntityKind.Structure, p.Defenders, MatchRuleSet.UnitFortBuilding, Terrain.MainRoom, Terrain.FortBuildingCorner(k, 0f), true);
                // 整平了地的堡垒都在 FortBase；产区里的堡垒每栋各自贴地（ARC-R316），取这一栋自己的墙脚
                E[octFirst + k].M.Y = Forts.IsZone(p.Fort.Layout) ? Terrain.Fort.Units[k].Min.Y : Terrain.FortBase;
            }
            InitFortPower();
            InitFortArms();   // 堡垒上的攻击组件（ARC-R298）
            InitFortRepair(); // 上一局留下的损伤、带进来的维修素材（ARC-R324、R329）
            animals = new AnimalState[animalCount];
            displaced = new bool[SlotEntity.Length]; displaceTo = new Vec2[SlotEntity.Length];
            fortField = new DistanceField(Terrain.NavN);
            Beacon = new Vec2[Rules.Factions.Length];
            for (int f = 0; f < Beacon.Length; f++) { Beacon[f] = DefaultBeacon(f); Rally[f] = Beacon[f]; } // 集合点默认就是落点：机器人落地后原地待命（GDD-06-R053）
            baseWater = Terrain.WaterLevel;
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
                if (present < p.Party) return;
                Phase = PvePhase.Swarm;
                nextEliteTick = Ticks(p.EliteEverySec); nextAnimalTick = Ticks(p.Animals.FirstSec); nextHurricaneTick = Ticks(p.HurricaneEverySec);
                for (int f = 0; f < Pods.Length; f++) Pods[f].NextProduceTick = Tick + Ticks(Rules.Pods.ProduceEverySec); // 车间从对局开始时开工
                EmitPhase(0, 0);
            }
            if (!MatchRunning) return;
            MatchTick++;
            float t = MatchTick * Dt;
            if (fortField.TerrainVersion != Terrain.Version) fortField.Build(Terrain, (int)Math.Floor(Terrain.FortCentre.X / Terrain.NavCell), (int)Math.Floor(Terrain.FortCentre.Z / Terrain.NavCell));

            // 小怪：越往后越密；同时在场有上限
            spawnAcc += (p.SpawnBasePerSec + p.SpawnRampPerMin * t / 60f) * p.SpawnMul(p.Party) * Dt;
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
            if (Phase == PvePhase.Swarm && MatchTick >= bossAt)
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
                int per = p.Behaviour.EliteGroup + p.PartyEliteExtra[p.Party], squads = p.Behaviour.EliteSquads * p.PartySquadMul[p.Party], n = per * squads, first = eliteFirst + ElitesSpawned;
                int side = squadSide;
                for (int q = 0; q < squads; q++)
                {
                    // 每一队从自己的一侧来：成队进攻的文明（3 级起）这一刻集中在 squadSide 那一侧，后面的队依次换到对面、两旁
                    Vec2 at = BigEntry(Rules.Units[p.NativeElite].Radius, 0f);
                    for (int k = 0; k < per; k++) Place(first + q * per + k, p.NativeElite, FindFree(Terrain.MainRoom, at, p.LandingSpread));
                    if (q == 0) side = squadSide;
                    squadSide = (side + (q + 1) * 2 + (q + 1) / 2) % 4;
                }
                squadSide = side;
                ElitesSpawned += n;
                EmitPhase(n, first);
            }
            StepZoneEvent(t);
            StepBossGrow();   // 首领的变身读条走完就巨大化（ARC-R475）
            StepFortPower();
            StepFortFloat();  // 空中堡垒的坠落与升回（ARC-R403、R406）
            StepFortArms();   // 堡垒上的攻击组件（ARC-R296 至 R298；原来占位的炮台 StepTurrets 删掉了）
            StepFortRepair(); // 己方玩家在附近的建筑每秒恢复 4%（ARC-R328）
            if (MatchTick >= nextAnimalTick)
            {
                nextAnimalTick = MatchTick + Ticks(rng.Range(p.Animals.EveryMinSec, p.Animals.EveryMaxSec));
                SpawnAnimal();
            }
            if (MatchRunning && MatchTick >= MatchTotalTicks) TimeUp();
        }

        void EmitPhase(int count, int entity)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.PvePhase, A = (int)Phase, B = count, C = entity };
            Events.OnEvent(in e);
        }

        void EmitZone(ZoneEvent kind, ZoneStage stage, Vec2 at, float range)
        {
            if (Events == null) return;
            var e = new MatchEvent { Tick = Tick, Type = MatchEventType.ZoneEvent, A = (int)kind, B = (int)stage, X = at.X, Z = at.Z, V = range };
            Events.OnEvent(in e);
        }

        /// <summary>把一个不在场的实体编号换成 unit、放到 at 处上场。</summary>
        int squadSerial;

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

        /// <summary>产区边界上的一点（WLD-46：怪物从荒野边界涌入）。3 级文明起成队：一段时间内集中在同一条边的同一段（PVE-10）。</summary>
        Vec2 EdgePoint(float radius)
        {
            var p = Rules.Pve;
            int side; float u;
            float c = Rules.ArenaSize * 0.5f, half = c - p.SpawnEdgeInset - radius; // 身体整个在边界以内
            if (p.Behaviour.Squads) { side = squadSide; u = squadAt + rng.Range(-p.SquadSpreadM, p.SquadSpreadM) / half; }
            else { side = rng.Range(0, 4); u = rng.Range(-1f, 1f); }
            return side == 0 ? new Vec2(c + u * half, c - half) : side == 1 ? new Vec2(c + u * half, c + half) : side == 2 ? new Vec2(c - half, c + u * half) : new Vec2(c + half, c + u * half);
        }

        /// <summary>
        /// 地面怪物从哪里进来：边界上（EdgePoint）走得到堡垒的一点；有岛的地图（群岛）边界是海，改从别的岛上来（退潮时经沙脊连通，WLD-96）。
        /// 试 SpawnTries 次都不行返回 false。
        /// </summary>
        bool GroundEntry(float radius, out Vec2 at)
        {
            var p = Rules.Pve;
            at = new Vec2(0, 0);
            for (int k = 0; k < p.SpawnTries; k++)
            {
                Vec2 edge = EdgePoint(radius);
                if (p.SwarmEntryDist > 0f) { float ang = rng.Range(0f, 6.2831853f); edge = Terrain.FortCentre + new Vec2((float)Math.Cos(ang), (float)Math.Sin(ang)) * p.SwarmEntryDist; }   // 演示场景：在堡垒周围这么远的一圈上登场
                if (Terrain.Islands.Length > 1)
                {
                    int isle = 1 + (p.Behaviour.Squads ? squadSide : rng.Range(0, Terrain.Islands.Length - 1)) % (Terrain.Islands.Length - 1);
                    float r = Terrain.IslandRadius[isle] * 0.5f;
                    edge = new Vec2(Terrain.Islands[isle].X + rng.Range(-r, r), Terrain.Islands[isle].Z + rng.Range(-r, r));
                }
                if (Terrain.CircleBlocked(Terrain.MainRoom, edge.X, edge.Z, radius) || !fortField.Reached(edge)) continue;
                at = edge;
                return true;
            }
            return false;
        }

        /// <summary>精英与首领从哪里登场：能走陆路就从边界来；没有陆路（群岛涨潮时）就在离堡垒 LandingDist、走得到的地方上岸；都不行落在堡垒旁。</summary>
        Vec2 BigEntry(float radius, float near)
        {
            var p = Rules.Pve;
            Vec2 at;
            if (p.HeavyEntryDist > 0f) near = p.HeavyEntryDist; // 测试用的旋钮：给了它，精英与首领都在这么远处登场
            if (near <= 0f && GroundEntry(radius, out at)) return at;
            float dist = near > 0f ? near : p.LandingDist;
            for (int k = 0; k < p.SpawnTries; k++)
            {
                float a = rng.Range(0f, 6.2831853f);
                at = new Vec2(Terrain.FortCentre.X + (float)Math.Cos(a) * dist, Terrain.FortCentre.Z + (float)Math.Sin(a) * dist);
                if (at.X > radius && at.Z > radius && at.X < Rules.ArenaSize - radius && at.Z < Rules.ArenaSize - radius
                    && !Terrain.CircleBlocked(Terrain.MainRoom, at.X, at.Z, radius) && fortField.Reached(at)) return at;
            }
            return DefaultBeacon(p.Defenders);
        }

        /// <summary>对局结束。Won：守方打死首领而胜；TimeUp：守到时间到，也是守方胜（PVE-58）；Lost：土著胜。土著与能源动物退场（PVE-01：首领撤退）。</summary>
        void EndMatch(PvePhase outcome)
        {
            Phase = outcome;
            Ended = true;
            Winner = outcome == PvePhase.Lost ? Rules.WildFaction : Rules.Pve.Defenders;
            for (int i = monFirst; i < octFirst; i++) E[i].Alive = false;
            MonstersAlive = 0;
            HurricaneOn = false;
            SettleLoot(outcome != PvePhase.Lost);
            EmitPhase(0, 0);
            if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.MatchEnd, A = Winner, B = (int)outcome }; Events.OnEvent(in e); }
        }

        /// <summary>时间到（PVE-01）：首领撤退，堡垒还在的每个象限随机损失一部分耐久。先定结局，再结算损伤：这时被打穿的象限不改结局。</summary>
        void TimeUp()
        {
            var p = Rules.Pve;
            if (anyGrown) { EndMatch(PvePhase.TimeUp); return; }   // 巨大化以后超时：首领直接逃跑，玩家胜利（ARC-R472）
            // 产区里还没有堡垒（ARC-R320 新产区没有初始堡垒）：谈不上守住，时间到算失败；打死首领仍算赢（ARC-R322）
            // 开局时每栋都是上一局留下、还没修的废墟（ARC-R324）：同样没有堡垒可守
            if (!Terrain.HasFort || Terrain.FortBuildingMask == 0) { EndMatch(PvePhase.Lost); return; }
            EndMatch(PvePhase.TimeUp);
            var env = Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            float full = Rules.Units[MatchRuleSet.UnitFortBuilding].MaxShield;
            for (int k = 0; k < Terrain.FortBuildings; k++)
                if (E[octFirst + k].Alive) Damage(-1, -1, 0, octFirst + k, env, full * rng.Range(p.RetreatDamageMinFrac, p.RetreatDamageMaxFrac), 0, 0, -1);
        }

        /// <summary>有实体被摧毁时（Die 调它）：象限被毁改地形，八个都没了即失败；首领被击杀即胜利（PVE-01）。</summary>
        void PveDeath(int source, int target)
        {
            if (E[target].Kind == EntityKind.Structure)
            {
                int octant = target - octFirst;
                FortBuildingsLost++;
                Terrain.SetFortBuildings(Terrain.FortBuildingMask & ~(1 << octant)); StepFortPower(); // 这个象限的墙不再挡路、挡弹道，也不再吸收伤害（PVE-07）
                Emit(MatchEventType.FortBuildingDestroyed, source, octant, E[target].M.Pos);
                if (Terrain.FortBuildingMask == 0 && MatchRunning) EndMatch(PvePhase.Lost);
                return;
            }
            if (E[target].Faction != Rules.WildFaction) return;
            NativeKills++;
            if (target >= monFirst && target < monFirst + monCount) MonstersAlive--;
            if (IsBoss(target) && BossesAlive == 0 && MatchRunning) EndMatch(PvePhase.Won); // 首领（小队）全部打死才算赢
        }

    }
}
