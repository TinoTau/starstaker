// 主动 PvE 对局（V0.26.9）：对局的节奏、土著的进攻、堡垒的八个象限、地貌的招牌事件、能源动物。
// 这是 Simulation 的另一半：全部是确定性的对局状态，由规则集里的数据（PveRules）驱动；伤害一律走 Simulation.Damage 那一条管线。
// 原型 P1k（ZonePve.cs）里的逻辑只在这里有一份。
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

        public int MatchTicksLeft { get { return Math.Max(0, Ticks(Rules.Pve.MatchSec) - MatchTick); } }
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
        public static int FortBuildingCount(MatchRuleSet rules) { return Bake.Run(Blueprints.Fort(rules.Pve.Fort), new Vec3(0f, 0f, 0f)).Units.Length; }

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
                E[octFirst + k].M.Y = Terrain.FortBase;
            }
            InitFortPower();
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
            StepFortPower();
            StepTurrets();
            if (MatchTick >= nextAnimalTick)
            {
                nextAnimalTick = MatchTick + Ticks(rng.Range(p.Animals.EveryMinSec, p.Animals.EveryMaxSec));
                SpawnAnimal();
            }
            if (MatchRunning && MatchTick >= Ticks(p.MatchSec)) TimeUp();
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

        // ------------------------------------------------------------------ 土著拆堡垒（PVE-08、PVE-10）
        /// <summary>堡垒此刻最薄弱的象限：还在的里面耐久最少的；都没了返回 -1。每 tick 只算一次。</summary>
        int WeakestFortBuilding()
        {
            if (weakTick == Tick) return weakWall;
            weakTick = Tick; weakWall = -1;
            float least = float.MaxValue;
            int among = Terrain.FortSiegeMask; // 先外墙、后功能设施（ARC-R43）
            for (int k = 0; k < Terrain.FortBuildings; k++)
                if ((among & (1 << k)) != 0 && E[octFirst + k].Alive && E[octFirst + k].Shield < least) { least = E[octFirst + k].Shield; weakWall = k; }
            return weakWall;
        }

        /// <summary>
        /// 没有可打的单位时，一个土著朝哪里走、要不要出手（返回移动方向）。
        /// 远处：朝进攻点去——堡垒中心；4 级文明起是最薄弱象限的那一角；飞行怪物 5 级之前各打各的，只去中心（CivBehaviour）。
        /// 离要拆的墙不到 SiegeApproach：直接朝最近的那格墙去，够得着就停下来打。近战拆最下面还在的一层，投射从远处打上层。
        /// </summary>
        Vec2 NativeAdvance(int i, UnitDef def)
        {
            var p = Rules.Pve;
            var civ = p.Behaviour;
            var w = Rules.Weapons[def.Weapon];
            bool melee = w.ProjectileSpeed <= 0f, flying = def.FlyHeight > 0f;
            int corner = civ.TargetWeakest && (!flying || civ.AirGroundCoordinated) ? WeakestFortBuilding() : -1;
            if ((Tick + i) % retargetTicks == 0 || (E[i].SiegeBuilding >= 0 && (Terrain.FortSiegeMask & (1 << E[i].SiegeBuilding)) == 0))
                E[i].SiegeBuilding = Terrain.NearestSiegeBuilding(E[i].M.Pos, p.SiegeApproach, corner, out E[i].SiegePos);
            if (E[i].SiegeBuilding < 0)
            {
                if (corner < 0) return SteerTo(i, Terrain.FortCentre, fortField);
                return SteerTo(i, Terrain.FortBuildingCorner(corner, p.Fort.WeakPointOutside));
            }
            Vec2 to = E[i].SiegePos - E[i].M.Pos;
            float d = to.Len, range = w.Range;
            E[i].M.Facing = (float)Math.Atan2(to.Z, to.X);
            if (d > (melee ? range + def.Radius + p.SiegeReach : range)) return to.Normalized;
            if (Tick < E[i].NextAttackTick) return new Vec2(0, 0);
            E[i].NextAttackTick = Tick + Ticks(w.CooldownSec);
            StatusOnAttack(i);
            // 外墙挨打了：记下时间和地点（那一格墙朝外 WallStandOff 处），自动指挥据此把没有指令的机器人都调过去（PVE-124）
            Vec2 outward = E[i].SiegePos - Terrain.FortCentre;
            BuildingHitTick[E[i].SiegeBuilding] = Tick;
            BuildingHitAt[E[i].SiegeBuilding] = E[i].SiegePos + (outward.Len > 1e-3f ? outward.Normalized : new Vec2(1, 0)) * p.WallStandOff;
            float amount = w.Damage * PartMul(i, PartEffect.DamageMul);
            if (melee) Damage(i, E[i].Faction, BandOf(i), octFirst + E[i].SiegeBuilding, w, amount, 0, 0, -1);
            else Shoot(i, E[i].SiegePos, Terrain.FortBuildingAimHeight(E[i].SiegeBuilding) - (E[i].M.Y + Rules.SightHeight), w, def.Weapon, amount);
            return new Vec2(0, 0);
        }

        // ------------------------------------------------------------------ 信标（GDD-06-R037、R052 至 R054）
        /// <summary>默认落点：堡垒旁（南墙外）；没有堡垒的规则集是阵营出生点。</summary>
        Vec2 DefaultBeacon(int f)
        {
            if (!Terrain.HasFort) return Rules.Factions[f].Spawn;
            return new Vec2(Terrain.FortCentre.X, Terrain.FortCentre.Z - Terrain.FortHalf - Rules.Pods.DefaultBeaconOutside);
        }

        /// <summary>信标只能在堡垒旁，或己方机器人附近。</summary>
        bool BeaconValid(int f, Vec2 pos)
        {
            var pr = Rules.Pods;
            if (Terrain.HasFort && Vec2.DistSq(pos, Terrain.FortCentre) <= pr.BeaconFortDist * pr.BeaconFortDist) return true;
            for (int i = Pods[f].First; i < Pods[f].First + pr.TotalUnits; i++)
                if (E[i].Alive && Vec2.DistSq(E[i].M.Pos, pos) <= pr.BeaconRobotDist * pr.BeaconRobotDist) return true;
            return false;
        }

        /// <summary>放信标（指令 SubmitDeployPod 在 PvE 里的含义）：位置不合法就拒绝并说明原因；rally 是机器人落地后去的集合点（R052：两者是两个东西）。</summary>
        void PlaceBeacon(int f, Vec2 pos, Vec2 rally)
        {
            int refuse = Terrain.CircleBlocked(Terrain.MainRoom, pos.X, pos.Z, Rules.SpawnClearRadius) ? RefusedBlocked : !BeaconValid(f, pos) ? RefusedNoFriendly : 0;
            if (refuse != 0) { Emit(MatchEventType.PodRefused, f, refuse, pos); return; }
            Beacon[f] = pos; Rally[f] = rally; Pods[f].RallySet = true;
            Emit(MatchEventType.BeaconPlaced, f, 0, pos);
        }

        // ------------------------------------------------------------------ 外墙上的武器（PVE-72，占位）
        /// <summary>每个还在的象限一座：冷却好了就打墙角 Range 以内最近的敌人，直接命中（走同一条伤害管线，来源是那个象限）。象限被毁，它的武器也没了。</summary>
        void StepTurrets()
        {
            var w = Rules.Weapons[MatchRuleSet.WeaponFortTurret];
            if (w.Damage <= 0f) return;
            for (int k = 0; k < Terrain.FortBuildings; k++)
            {
                int e = octFirst + k;
                if (!Terrain.FortBuildingIsWall(k)) continue; // 占位的炮台只长在外墙上；功能设施没有武器
                if (!FortBuildingWorking(k) || Tick < E[e].NextAttackTick) continue; // 被毁、断电、被渗透都不开火（ARC-06）
                int t = NearestHostile(E[e].M.Room, Terrain.FortBuildingCorner(k, 0f), w.Range, E[e].Faction, -1);
                if (t < 0) continue;
                E[e].NextAttackTick = Tick + Ticks(w.CooldownSec);
                Damage(e, E[e].Faction, BandOf(e), t, w, w.Damage, 0, 0, -1);
            }
        }

        // ------------------------------------------------------------------ 地貌的招牌事件（PVE-13、WLD-114 至 117）
        // 事件对玩家、机器人、怪物一视同仁：挪位置走 Displace，伤害走伤害管线（来源是环境：没有阵营，不分敌我）。
        void StepZoneEvent(float t)
        {
            var p = Rules.Pve;
            var land = p.Lands[(int)Rules.Landform];
            if (land.Event == ZoneEvent.Flood || land.Event == ZoneEvent.Tide)
                for (int i = 0; i < Count; i++)
                    if (Body(i) && Terrain.WaterLevel - E[i].M.Y <= Terrain.DeepWaterDepth && Terrain.WaterDepth(E[i].M.Pos.X, E[i].M.Pos.Z) <= Terrain.DeepWaterDepth) E[i].LastDry = E[i].M.Pos;
            switch (land.Event)
            {
                case ZoneEvent.Hurricane: StepHurricane(); break;
                case ZoneEvent.Sandworm: StepSandworm(t); break;
                case ZoneEvent.Flood: StepFlood(t); break;
                case ZoneEvent.Tide:
                {
                    SetWater(Rules.Land.TideLevel(t));
                    bool open = t >= land.GroundFromSec && t < land.GroundUntilSec; // 退潮：沙脊露出水面，各岛连通
                    if (open != LandBridges) { LandBridges = open; EmitZone(ZoneEvent.Tide, open ? ZoneStage.Start : ZoneStage.End, Terrain.FortCentre, 0f); }
                    break;
                }
                case ZoneEvent.RoofBreak:
                    if (!RoofBroken && t >= land.FlyersFromSec)
                    {
                        RoofBroken = true;
                        EmitZone(ZoneEvent.RoofBreak, ZoneStage.Start, Terrain.RoofHole, p.RoofBreakRadius); // 只通知客户端画特效，不造成伤害（PVE-60）
                    }
                    break;
            }
        }

        /// <summary>水位按 WaterStep 的台阶变（每变一次寻路格要重算）；回到开局的水位时取原值。</summary>
        void SetWater(float level)
        {
            float step = Rules.Pve.WaterStep;
            float q = (float)Math.Round(level / step) * step;
            float next = Math.Abs(q - baseWater) < step * 0.5f ? baseWater : q, before = Terrain.WaterLevel;
            if (next == before) return;
            Terrain.SetWaterLevel(next);
            if (next < before) return;
            // 水涨上来漫过了站着的单位（PVE-55）：送回最近站过的岸上。飞着的、悬停的脚不在水里，不受影响
            var cause = Rules.Pve.Lands[(int)Rules.Landform].Event;
            for (int i = 0; i < Count; i++)
                if (Body(i) && Tick >= E[i].CarryEndTick && next - E[i].M.Y > Terrain.DeepWaterDepth) Displace(i, Shore(E[i].LastDry, Rules.Units[E[i].Unit].Radius), cause);
        }

        /// <summary>离 p 最近、放得下一个单位的干地：p 自己就行时返回 p；否则一圈一圈往外找（步长与圈数是 Pve.ShoreStep、ShoreRings）。</summary>
        Vec2 Shore(Vec2 p, float radius)
        {
            var r = Rules.Pve;
            if (!Terrain.CircleBlocked(Terrain.MainRoom, p.X, p.Z, radius)) return p;
            for (int ring = 1; ring <= r.ShoreRings; ring++)
                for (int k = 0; k < r.ShoreDirections; k++)
                {
                    float a = 6.2831853f * k / r.ShoreDirections;
                    float x = p.X + (float)Math.Cos(a) * ring * r.ShoreStep, z = p.Z + (float)Math.Sin(a) * ring * r.ShoreStep;
                    if (x > r.SpawnEdgeInset && z > r.SpawnEdgeInset && x < Rules.ArenaSize - r.SpawnEdgeInset && z < Rules.ArenaSize - r.SpawnEdgeInset && !Terrain.CircleBlocked(Terrain.MainRoom, x, z, radius)) return new Vec2(x, z);
                }
            throw new InvalidOperationException("no dry ground within " + r.ShoreRings * r.ShoreStep + " m of (" + p.X + ", " + p.Z + ") to put a unit swept by the water");
        }

        /// <summary>
        /// 把一个单位卷到 to（飓风、暴雨、涨水；PVE-55、61）：用 DisplaceSec 这么久，期间不能行动。没有伤害，不计死亡。
        /// 机器人、怪物在这段时间里沿直线贴地被带过去；玩家这段时间不在场上、到点出现在目的地
        /// （这样他的客户端不必预测一次自己没做的移动，与复活走同一条路），途中的样子由客户端按 Displaced 事件画。
        /// </summary>
        void Displace(int i, Vec2 to, ZoneEvent cause)
        {
            if (Tick < E[i].CarryEndTick) return; // 已经在被卷走的路上：不重新起算
            if (E[i].Kind == EntityKind.Player)
            {
                int q = SlotOf[i];
                displaced[q] = true; displaceTo[q] = to;
                E[i].Alive = false; E[i].M.Vel = new Vec2(0, 0);
                E[i].RespawnTick = Tick + Ticks(Rules.Pve.CarrySec(cause));
            }
            else
            {
                E[i].CarryFrom = E[i].M.Pos; E[i].CarryTo = to; E[i].CarryStartTick = Tick; E[i].CarryEndTick = Tick + Ticks(Rules.Pve.CarrySec(cause));
                E[i].M.Vel = new Vec2(0, 0); E[i].M.VelY = 0f;
                E[i].Target = -1; E[i].SiegeBuilding = -1;
                if (E[i].Kind == EntityKind.Robot) { E[i].Order = RobotOrderKind.Move; E[i].OrderPos = to; } // 留在被吹到、冲到的地方，等新的指令
            }
            Emit(MatchEventType.Displaced, i, (int)cause, to);
        }

        /// <summary>飓风（WLD-114）：每隔一阵横穿产区一次，路线随机。罩住的单位没躲在墙边（PVE-09）就被吹到最近的边界；罩住堡垒时拆墙。首领吹不动。</summary>
        void StepHurricane()
        {
            var p = Rules.Pve;
            float c = Rules.ArenaSize * 0.5f;
            if (!HurricaneOn && MatchTick >= nextHurricaneTick)
            {
                nextHurricaneTick += Ticks(p.HurricaneEverySec);
                float a = rng.Range(0f, 6.2831853f), b = a + 3.14159265f + rng.Range(-p.HurricaneTurnRad, p.HurricaneTurnRad), r = c * p.HurricanePathFrac;
                HurricanePos = new Vec2(c + (float)Math.Cos(a) * r, c + (float)Math.Sin(a) * r);
                hurricaneEnd = new Vec2(c + (float)Math.Cos(b) * r, c + (float)Math.Sin(b) * r);
                HurricaneOn = true;
                EmitZone(ZoneEvent.Hurricane, ZoneStage.Start, HurricanePos, p.HurricaneRadius);
            }
            if (!HurricaneOn) return;
            Vec2 d = hurricaneEnd - HurricanePos;
            float step = p.HurricaneSpeed * Dt;
            if (d.Len <= step) { HurricaneOn = false; EmitZone(ZoneEvent.Hurricane, ZoneStage.End, HurricanePos, p.HurricaneRadius); return; }
            HurricanePos = HurricanePos + d.Normalized * step;
            float r2 = p.HurricaneRadius * p.HurricaneRadius, edge = p.HurricaneEdgeInset;
            for (int i = 0; i < Count; i++)
            {
                if (!Body(i) || Rules.Units[E[i].Unit].Immovable || Vec2.DistSq(E[i].M.Pos, HurricanePos) > r2 || Terrain.NearWall(E[i].M.Pos, p.ShelterDist)) continue;
                Vec2 at = E[i].M.Pos;
                if (Math.Abs(at.X - c) >= Math.Abs(at.Z - c)) at.X = at.X >= c ? Rules.ArenaSize - edge : edge;
                else at.Z = at.Z >= c ? Rules.ArenaSize - edge : edge;
                Displace(i, FindFree(Terrain.MainRoom, at, p.HurricaneEdgeSpread), ZoneEvent.Hurricane);
            }
            if (Terrain.HasFort && Math.Abs(HurricanePos.X - Terrain.FortCentre.X) < Terrain.FortHalf + p.HurricaneRadius && Math.Abs(HurricanePos.Z - Terrain.FortCentre.Z) < Terrain.FortHalf + p.HurricaneRadius)
            {
                var env = Rules.Weapons[MatchRuleSet.WeaponEnvironment];
                for (int k = 0; k < Terrain.FortBuildings; k++)
                    if (E[octFirst + k].Alive) Damage(-1, -1, 0, octFirst + k, env, p.HurricaneFortDps * Dt, 0, 0, -1);
            }
        }

        /// <summary>
        /// 沙虫（WLD-76、81 至 83）：每一轮在流沙带上随机取一段，先是沙面隆起的预兆，然后虫头从这一段的一头穿到另一头。
        /// 虫身经过处，站在流沙上的单位不分敌我都被吃掉；首领每一轮只被咬一口，扣总血量的 WormBossFraction（PVE-59）；飞着的、跳在半空的没事。
        /// </summary>
        void StepSandworm(float t)
        {
            var p = Rules.Pve;
            int cycle = (int)(t / p.WormCycleSec);
            float phase = t - cycle * p.WormCycleSec, c = Rules.ArenaSize * 0.5f;
            if (cycle != wormCycle)
            {
                wormCycle = cycle;
                WormCentreX = c + rng.Range(-1f, 1f) * (c - p.WormStretch);
                WormStage = ZoneStage.Warning; WormHeadX = WormCentreX - p.WormStretch;
                EmitZone(ZoneEvent.Sandworm, ZoneStage.Warning, new Vec2(WormCentreX, Terrain.Curve(0, WormCentreX)), p.WormStretch);
            }
            if (phase < p.WormWarnSec) return;
            if (phase >= p.WormWarnSec + p.WormPassSec)
            {
                if (WormStage == ZoneStage.Start) { WormStage = ZoneStage.End; EmitZone(ZoneEvent.Sandworm, ZoneStage.End, new Vec2(WormHeadX, Terrain.Curve(0, WormCentreX)), p.WormStretch); }
                return;
            }
            WormHeadX = WormCentreX - p.WormStretch + (phase - p.WormWarnSec) / p.WormPassSec * (2f * p.WormStretch + p.WormBody);
            if (WormStage == ZoneStage.Warning) { WormStage = ZoneStage.Start; EmitZone(ZoneEvent.Sandworm, ZoneStage.Start, new Vec2(WormHeadX, Terrain.Curve(0, WormCentreX)), p.WormStretch); }
            var env = Rules.Weapons[MatchRuleSet.WeaponEnvironment];
            for (int i = 0; i < Count; i++)
            {
                if (!Body(i) || Rules.Units[E[i].Unit].FlyHeight > 0f) continue;
                Vec2 at = E[i].M.Pos;
                if (at.X > WormHeadX + p.WormHead || at.X < WormHeadX - p.WormBody || !Terrain.Quicksand(at.X, at.Z)) continue;
                if (E[i].M.Y > Terrain.FieldHeight(at.X, at.Z) + p.WormAirClear) continue;
                if (!IsBoss(i)) { Damage(-1, -1, 0, i, env, p.WormDamage, 0, 0, -1); continue; }
                if (wormBitBossCycle == wormCycle) continue;
                wormBitBossCycle = wormCycle;
                Damage(-1, -1, 0, i, env, p.WormBossFraction * MaxShieldOf(i), 0, 0, -1);
            }
        }
        int wormBitBossCycle = -1; // 这一轮沙虫已经咬过首领

        /// <summary>暴雨（WLD-115）：到点时所有单位（连飞行的）被冲到各自最近那条峡谷的出口；谷底的水涨起来，停一阵，再退下去。</summary>
        void StepFlood(float t)
        {
            var p = Rules.Pve;
            if (!Flooded && t >= p.FloodAtSec)
            {
                Flooded = true;
                EmitZone(ZoneEvent.Flood, ZoneStage.Start, Terrain.FortCentre, 0f);
                for (int i = 0; i < Count; i++)
                {
                    if (!Body(i)) continue;
                    int curve = Terrain.NearestCurve(E[i].M.Pos.X, E[i].M.Pos.Z);
                    float x = Rules.ArenaSize - p.FloodMouthInset - rng.Next01() * p.FloodMouthSpread;
                    Displace(i, FindFree(Terrain.MainRoom, new Vec2(x, Terrain.Curve(curve, x) + p.FloodBankOffset + rng.Next01() * p.FloodBankSpread), p.LandingSpread), ZoneEvent.Flood);
                }
            }
            if (!Flooded) return;
            float rise = t < p.FloodAtSec + p.FloodRiseSec ? (t - p.FloodAtSec) / p.FloodRiseSec
                       : t < p.FloodHoldUntilSec ? 1f
                       : t < p.FloodFallUntilSec ? 1f - (t - p.FloodHoldUntilSec) / (p.FloodFallUntilSec - p.FloodHoldUntilSec) : 0f;
            float floor = baseWater > Terrain.NoWater ? baseWater : 0f;
            SetWater(rise > 0f ? floor + rise * p.FloodRise : baseWater);
        }

        // ------------------------------------------------------------------ 能源动物（PVE-12、SPC-18 至 21）
        void SpawnAnimal()
        {
            var a = Rules.Pve.Animals;
            int free = -1, players = 0;
            for (int k = 0; k < animalCount && free < 0; k++) if (!E[animalFirst + k].Alive) free = animalFirst + k;
            for (int q = 0; q < SlotEntity.Length; q++) if (E[SlotEntity[q]].Alive) players++;
            if (free < 0 || players == 0) return;
            // 出现在随机一名玩家周围
            int pick = rng.Range(0, players), near = -1;
            for (int q = 0; q < SlotEntity.Length && near < 0; q++) if (E[SlotEntity[q]].Alive && pick-- == 0) near = SlotEntity[q];
            float ang = rng.Range(0f, 6.2831853f), dist = rng.Range(a.SpawnDistMin, a.SpawnDistMax), max = Rules.ArenaSize - a.EdgeMargin;
            var at = new Vec2(E[near].M.Pos.X + (float)Math.Cos(ang) * dist, E[near].M.Pos.Z + (float)Math.Sin(ang) * dist);
            at.X = Math.Max(a.EdgeMargin, Math.Min(max, at.X)); at.Z = Math.Max(a.EdgeMargin, Math.Min(max, at.Z));
            bool high = rng.Next01() < a.HighShare;
            Place(free, high ? MatchRuleSet.UnitAnimalHigh : MatchRuleSet.UnitAnimalLow, FindFree(Terrain.MainRoom, at, Rules.Pve.LandingSpread));
            // 要紧跟这么久才抓得到（PVE-12：10 到 20 秒；低级短，高级长）
            float need = high ? rng.Range(a.HighNeedMinSec, a.HighNeedMaxSec) : rng.Range(a.LowNeedMinSec, a.LowNeedMaxSec);
            animals[free - animalFirst] = new AnimalState { NeedTicks = Ticks(need), LeaveTick = MatchTick + Ticks(a.LifeSec) };
            Emit(MatchEventType.AnimalAppeared, free, high ? 1 : 0, E[free].M.Pos);
        }

        /// <summary>
        /// 能源动物的个体行为：玩家靠近到 FleeRange 就背着他跑（走的是与别的单位同一条移动规则，跑不过水和崖壁）；
        /// 有玩家紧跟在 FollowRange 以内，进度每 tick 加一，否则按 LoseMul 倍往回掉；进度满了被那名玩家捕获。太久没人抓到就离开。
        /// </summary>
        void AnimalBrain(int i, UnitDef def)
        {
            var a = Rules.Pve.Animals;
            int k = i - animalFirst, near = -1;
            float best = float.MaxValue;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int pl = SlotEntity[q];
                if (!E[pl].Alive || !E[pl].Deployed) continue;
                float d2 = Vec2.DistSq(E[pl].M.Pos, E[i].M.Pos);
                if (d2 < best) { best = d2; near = pl; }
            }
            Vec2 run = new Vec2(0, 0);
            if (near >= 0 && best < a.FleeRange * a.FleeRange)
            {
                run = (E[i].M.Pos - E[near].M.Pos).Normalized;
                if (run.LenSq > 0f) E[i].M.Facing = (float)Math.Atan2(run.Z, run.X);
            }
            E[i].M.Vel = run * def.Speed;
            if (near >= 0 && best <= a.FollowRange * a.FollowRange) animals[k].Near += 1f;
            else animals[k].Near = Math.Max(0f, animals[k].Near - a.LoseMul);
            if (animals[k].Near >= animals[k].NeedTicks)
            {
                E[i].Alive = false;
                AnimalsCaptured++;
                if (Events != null) { var e = new MatchEvent { Tick = Tick, Type = MatchEventType.AnimalCaptured, A = near, B = i, C = E[i].Unit == MatchRuleSet.UnitAnimalHigh ? 1 : 0, X = E[i].M.Pos.X, Z = E[i].M.Pos.Z }; Events.OnEvent(in e); }
            }
            else if (MatchTick >= animals[k].LeaveTick)
            {
                E[i].Alive = false;
                Emit(MatchEventType.AnimalLeft, i, 0, E[i].M.Pos);
            }
        }
    }
}
