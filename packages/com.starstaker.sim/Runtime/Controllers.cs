// AI 作为“虚拟玩家”（TDD-05 A6）：只通过 WorldView 感知（受视野限制），只通过 ICommandSink 行动。
// 三层：指挥（BotCommander）、小队（预留接口）、个体（BotIndividual）。难度参数是数据。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>某个阵营眼中的世界。看不见的敌人取不到（GDD-01-R013.1）。</summary>
    public sealed class WorldView
    {
        readonly Simulation s;
        public readonly int Faction;
        public WorldView(Simulation sim, int faction) { s = sim; Faction = faction; }
        public int Tick { get { return s.Tick; } }
        public int TickHz { get { return s.Rules.TickHz; } }
        public Terrain Terrain { get { return s.Terrain; } }
        public MatchRuleSet Rules { get { return s.Rules; } }
        public bool CanSee(int e) { return (uint)e < (uint)s.Count && s.Vis[Faction][e]; }
        public bool TryGet(int e, out Entity copy)
        {
            if (!CanSee(e)) { copy = default(Entity); return false; }
            copy = s.E[e]; return true;
        }
        /// <summary>room 号房间里离 p 最近、看得见的敌人。</summary>
        public int NearestVisibleHostile(int room, Vec2 p, float range) { return s.NearestHostile(room, p, range, Faction, Faction); }
        /// <summary>room 号房间里从 from 看 to 是不是被烟挡着。</summary>
        public bool SmokeBlocksSight(int room, Vec2 from, Vec2 to) { return s.SmokeBlocksSight(Faction, room, from, to); }
        /// <summary>己方单位 e 够得着的、看得见的最近敌人（地面近战单位不算天生会飞的目标，与它自己找目标同一个判断）；没有返回 -1。</summary>
        public int NearestHostileFor(int e, float range) { return s.NearestHostile(s.E[e].M.Room, s.E[e].M.Pos, range, Faction, Faction, s.GroundMelee(s.E[e].Unit)); }
        /// <summary>看得见（烟也算）、离 p 不超过 range 的敌方近战单位里最近的一个；没有返回 -1。</summary>
        public int NearestVisibleMeleeHostile(int room, Vec2 p, float range)
        {
            int best = -1; float bestD = range * range;
            for (int j = 0; j < s.Count; j++)
            {
                if (s.E[j].M.Room != room || !s.E[j].Alive || !s.E[j].Deployed || !s.Vis[Faction][j] || !s.Rules.IsHostile(Faction, s.E[j].Faction)) continue;
                if (s.Rules.Weapons[s.Rules.Units[s.E[j].Unit].Weapon].Class != DamageClass.Melee) continue;
                float d = Vec2.DistSq(p, s.E[j].M.Pos);
                if (d >= bestD || s.SmokeBlocksSight(Faction, room, p, s.E[j].M.Pos)) continue;
                bestD = d; best = j;
            }
            return best;
        }
        /// <summary>看得见、离 p 不超过 range 的敌方单位里，单位种类是 unit、护盾最少的那个（并列取编号小的）；没有返回 -1。几个人都问它就会打同一个：集火。</summary>
        public int WeakestVisibleOfUnit(int room, Vec2 p, float range, int unit)
        {
            int best = -1; float bestShield = float.MaxValue;
            for (int j = 0; j < s.Count; j++)
            {
                if (s.E[j].M.Room != room || !s.E[j].Alive || !s.E[j].Deployed || s.E[j].Unit != unit || !s.Vis[Faction][j] || !s.Rules.IsHostile(Faction, s.E[j].Faction)) continue;
                if (Vec2.DistSq(p, s.E[j].M.Pos) > range * range) continue;
                if (s.E[j].Shield < bestShield) { bestShield = s.E[j].Shield; best = j; }
            }
            return best;
        }
        public int NearestWindingHostile(int room, Vec2 p, float range) { return s.NearestWindingHostile(room, p, range, Faction); }
        public int EntityCount { get { return s.Count; } }
        public int PodCharges { get { return Faction < s.Pods.Length ? s.Pods[Faction].Charges : 0; } }
        public int PodUnitsRemaining { get { return Faction < s.Pods.Length ? s.Pods[Faction].Remaining : 0; } }
        public Vec2 SpawnOf(int faction) { return s.Rules.Factions[faction].Spawn; }
        /// <summary>地面上从 from 去 to 该往哪个方向走：能直走就直走，否则沿寻路场绕开墙、深水与崖壁（与机器人、怪物用的是同一个函数）。</summary>
        public Vec2 WalkDir(int room, Vec2 from, Vec2 to) { return s.WalkDir(room, from, to, null); }

        /// <summary>
        /// from 是不是站在走不了的地方（寻路格不通：深水边上或深水里、陡坡上）。是的话 escape 给出照通行规则（Terrain.MoveBlocked）能走出去的方向：
        /// 陡坡上朝下；脚下有水就朝水浅的一边（地面升高的方向）；周围探不出高低（水底是平的）就朝最近的一格能走的地。
        /// 只有带高度场的场地（地貌）才有这种地方；平地场地一律返回 false。
        /// </summary>
        public bool OffWalkableGround(Vec2 from, out Vec2 escape)
        {
            escape = new Vec2(0f, 0f);
            var t = s.Terrain;
            if (t.H == null) return false;
            float cell = t.NavCell; int n = t.NavN, cx = (int)Math.Floor(from.X / cell), cz = (int)Math.Floor(from.Z / cell);
            if ((uint)cx >= (uint)n || (uint)cz >= (uint)n || t.NavOpen(cx, cz)) return false;
            const float probe = 0.5f, flat = 0.02f;   // 量坡向用的步长（米）；高度差不到 flat 就当作平的。几何上的量，不是玩法数值
            bool steep = t.Steep(from.X, from.Z);
            if (steep || t.WaterDepth(from.X, from.Z) > 0f)
            {
                // 十六个方向各探一步：陡坡上挑地面降得最多的，水里挑地面升得最多的。
                // 水底几乎是平的（哪边都升不了 flat）时，在不变深的方向里挑最朝着“最近的一格能走的地”的那个
                float here = t.FieldHeight(from.X, from.Z), bestGain = flat, bestToward = -2f;
                Vec2 level = new Vec2(0f, 0f), toFirm = steep ? new Vec2(0f, 0f) : (NearestWalkable(from) - from).Normalized;
                for (int k = 0; k < 16; k++)
                {
                    double ang = k * Math.PI / 8.0;
                    var d = new Vec2((float)Math.Cos(ang), (float)Math.Sin(ang));
                    float gain = t.FieldHeight(from.X + d.X * probe, from.Z + d.Z * probe) - here;
                    if (steep) gain = -gain;
                    if (gain > bestGain) { bestGain = gain; escape = d; }
                    float toward = d.X * toFirm.X + d.Z * toFirm.Z;
                    if (!steep && gain >= 0f && toward > bestToward) { bestToward = toward; level = d; }
                }
                if (bestGain > flat) return true;
                if (bestToward > -2f) { escape = level; return true; }
            }
            escape = (NearestWalkable(from) - from).Normalized;
            return true;
        }

        /// <summary>离 p 最近的一格能走的地的中心；p 自己那格能走（或场地没有高度场、整张图都走不了）就是 p。</summary>
        public Vec2 NearestWalkable(Vec2 p)
        {
            var t = s.Terrain;
            if (t.H == null) return p;
            float cell = t.NavCell; int n = t.NavN, cx = (int)Math.Floor(p.X / cell), cz = (int)Math.Floor(p.Z / cell);
            if ((uint)cx >= (uint)n || (uint)cz >= (uint)n || t.NavOpen(cx, cz)) return p;
            float best = float.MaxValue; Vec2 firm = p;
            for (int ring = 1; ring < n && best == float.MaxValue; ring++)
                for (int dz = -ring; dz <= ring; dz++)
                    for (int dx = -ring; dx <= ring; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                        int x = cx + dx, z = cz + dz;
                        if ((uint)x >= (uint)n || (uint)z >= (uint)n || !t.NavOpen(x, z)) continue;
                        var c = new Vec2((x + 0.5f) * cell, (z + 0.5f) * cell);
                        float d = Vec2.DistSq(c, p);
                        if (d < best) { best = d; firm = c; }
                    }
            return firm;
        }

        /// <summary>看得见的单位 e 各部位的状态；它没有部位（或看不见）返回 null。</summary>
        public PartState[] PartsOf(int e) { return CanSee(e) ? s.Parts[e] : null; }
        public Vec2 Rally { get { return s.Rally[Faction]; } }
        /// <summary>己方的信标（运兵舱的落点）；没有信标的对局里是集合点。</summary>
        public Vec2 Beacon { get { return s.Beacon != null ? s.Beacon[Faction] : s.Rally[Faction]; } }
        /// <summary>己方守的堡垒外墙最近 sec 秒内有没有哪一段挨过打；at：其中离 near 最近的那一段挨打处的墙外侧。不守堡垒的一方永远是没有。</summary>
        public bool WallAlarm(float sec, Vec2 near, out Vec2 at)
        {
            at = near;
            if (!s.Rules.Pve.Active || Faction != s.Rules.Pve.Defenders) return false;
            int since = s.Tick - PlayerMotor.Ticks(sec, TickHz); float best = float.MaxValue;
            for (int k = 0; k < s.BuildingHitTick.Length; k++)
            {
                if (s.BuildingHitTick[k] < since) continue;
                float d = Vec2.DistSq(near, s.BuildingHitAt[k]);
                if (d < best) { best = d; at = s.BuildingHitAt[k]; }
            }
            return best < float.MaxValue;
        }
        // ---- 局内成长（自己一方的玩家才问得到）----
        public bool GrowthOn { get { return s.GrowthOn; } }
        bool Mine(int e) { return s.GrowthOn && (uint)e < (uint)s.Count && s.SlotOf[e] >= 0 && s.E[e].Faction == Faction; }
        public bool Carries(int e, int dim) { return Mine(e) && s.Carry[s.SlotOf[e]][dim]; }
        /// <summary>己方此刻活着、在场的任何一名玩家；没有返回 -1。</summary>
        public int AnyAlivePlayer()
        {
            for (int q = 0; q < s.SlotEntity.Length; q++) { int e = s.SlotEntity[q]; if (s.E[e].Deployed && s.E[e].Alive && s.E[e].Faction == Faction) return e; }
            return -1;
        }
        /// <summary>己方哪个出生点附近的敌方玩家最少（SQD-11）。</summary>
        public int QuietestSpawn(float radius) { return s.QuietestSpawn(Faction, radius); }
        /// <summary>自己还剩几个升级道具（战术小队）。</summary>
        public int UpgradeItems(int e) { return Mine(e) && s.UpgradeItems != null ? s.UpgradeItems[s.SlotOf[e]] : 0; }
        public int MainLevelOf(int e, int dim) { return Mine(e) ? s.RogMain[s.SlotOf[e]][dim] : 0; }
        public int SecLevelOf(int e, int dim) { return Mine(e) ? s.RogSec[s.SlotOf[e]][dim] : 0; }

        /// <summary>
        /// 这名代打没有目标时往哪里去。战术小队里按目标分工（数值在 BotDifficulty）：一部分去打对方的运输船；其余去中场占旗，
        /// 己方的船边上来了敌方玩家就回防；进入决战之后都去中场找人。别的玩法是 Roam。
        /// </summary>
        public Vec2 RoamFor(int e, BotDifficulty d)
        {
            if (!s.Rules.Squad.Active) return Roam;
            int own = s.ShipEntity[Faction], foe = -1;
            for (int f = 0; f < s.ShipEntity.Length; f++) if (f != Faction && s.ShipEntity[f] >= 0 && s.E[s.ShipEntity[f]].Alive) foe = s.ShipEntity[f];
            // 决战：都去找人。先到中场；隔一阵没分出胜负就去对方的船那边，再回中场，来回换（两边都这样走，总会碰上）。
            // 以前只守在中场：大场地上双方各蹲一头、互相看不见，打到时间到也分不出胜负
            if (s.Showdown) return foe >= 0 && (s.Tick / PlayerMotor.Ticks(d.ShowdownSweepSec, s.Rules.TickHz)) % 2 == 1 ? s.E[foe].M.Pos : s.FlagPos;
            // 分工按“本方第几个座位”定，不按实体编号：两边同一个座位（同一种主武器）做同一件事，双方对称
            int seat = 0;
            for (int q = 0; q < s.SlotEntity.Length && s.SlotEntity[q] != e; q++) if (s.E[s.SlotEntity[q]].Faction == Faction) seat++;
            if (d.SquadShipAttackEvery > 0 && foe >= 0 && seat % d.SquadShipAttackEvery == d.SquadShipAttackEvery - 1) return s.E[foe].M.Pos;
            if (d.SquadDefendRadius > 0f && own >= 0 && s.E[own].Alive)
            {
                float r2 = d.SquadDefendRadius * d.SquadDefendRadius;
                for (int q = 0; q < s.SlotEntity.Length; q++)
                {
                    int p = s.SlotEntity[q];
                    if (s.E[p].Deployed && s.E[p].Alive && s.E[p].Faction != Faction && Vec2.DistSq(s.E[p].M.Pos, s.E[own].M.Pos) <= r2) return s.E[own].M.Pos;
                }
            }
            return s.FlagPos;
        }
        public bool MainFull(int e, int dim) { return !Mine(e) || s.RogMain[s.SlotOf[e]][dim] >= s.Rules.Growth.MainMax; }
        public bool SecFull(int e, int dim) { return !Mine(e) || s.RogSec[s.SlotOf[e]][dim] >= s.Rules.Growth.SecMax; }
        /// <summary>副武器此刻能用的话是哪一种（SecondaryKind 的数值）；没带或没有次数返回 -1。</summary>
        /// <summary>离 e 最近、range 以内、他这一方看得见的敌方可击中实体（真眼、能量站）的球心在哪、多高；没有返回 false。</summary>
        public bool NearestHostileObject(int e, float range, out Vec2 pos, out float y)
        {
            pos = new Vec2(0, 0); y = 0f;
            if (!GrowthOn) return false;
            float best = range * range; bool found = false;
            for (int k = 0; k < s.ObjectCount; k++)
            {
                if (s.Objects[k].Room != s.E[e].M.Room || (s.Objects[k].Flags & ObjFlags.Hittable) == 0 || !s.Rules.IsHostile(Faction, s.Objects[k].Faction) || !s.ObjectVisibleTo(Faction, in s.Objects[k])) continue;
                float d = Vec2.DistSq(s.E[e].M.Pos, s.Objects[k].Pos);
                if (d < best) { best = d; pos = s.Objects[k].Pos; y = s.Objects[k].Y + s.Objects[k].Lift; found = true; }
            }
            return found;
        }
        public int SecondaryReady(int e) { return Mine(e) && s.SecCharges[s.SlotOf[e]] > 0 ? s.SecKind[s.SlotOf[e]] : -1; }
        /// <summary>e 的副武器此刻带着哪些套装效果。</summary>
        public Trait SecondaryTraits(int e) { return Mine(e) ? s.SecTraits[s.SlotOf[e]] : Trait.None; }
        /// <summary>e 有没有等着遥控的实体在场（三角雷 B4）：0 没有；1 有，还不该引爆；2 有，而且它的爆炸范围里有敌人（不爆炸的掩体永远是 1）。有的时候再按副武器键是引爆，不是扔新的。</summary>
        public int RemoteState(int e)
        {
            if (!Mine(e)) return 0;
            int state = 0;
            for (int k = 0; k < s.ObjectCount; k++)
            {
                if (s.Objects[k].Owner != e || (s.Objects[k].Flags & ObjFlags.Remote) == 0) continue;
                state = 1;
                if ((s.Objects[k].Flags & ObjFlags.NoBlast) == 0 && s.NearestHostile(s.Objects[k].Room, s.Objects[k].Pos, s.Objects[k].Radius, Faction, -1) >= 0) return 2;
            }
            return state;
        }
        /// <summary>离 e 最近、range 以内、值得他去捡的东西在哪：还捡得起来也用得上的元素、没满时的血瓶充能、背包放得下的素材；没有返回 false。</summary>
        public bool NearestPickup(int e, float range, out Vec2 pos)
        {
            pos = new Vec2(0, 0);
            if (!Mine(e)) return false;
            float best = range * range; bool found = false;
            for (int k = 0; k < s.PickupCount; k++)
            {
                int dim = s.Pickups[k].Dim;
                if (s.Pickups[k].Room != s.E[e].M.Room || dim == Pickup.Gear) continue;                 // 别人扔在地上的装备：代打不去捡（那是玩家之间递东西用的）
                if (s.Pickups[k].IsMaterial) { if (s.MaterialRoom(s.SlotOf[e], s.Pickups[k].Material) <= 0) continue; } // 素材：背包里放得下就值得捡（EQP-65）
                else if (dim == Pickup.FlaskCharge) { if (s.E[e].M.FlaskCharges >= s.Rules.Growth.Flask.Charges) continue; } // 血瓶的充能：没满就值得去捡
                else if (Carries(e, dim) || (MainFull(e, dim) && SecFull(e, dim)) || s.PackUsed(s.SlotOf[e]) >= s.Rules.Equip.PackSlots) continue; // 元素也占一格（EQP-67）
                float d = Vec2.DistSq(s.E[e].M.Pos, s.Pickups[k].Pos);
                if (d < best) { best = d; pos = s.Pickups[k].Pos; found = true; }
            }
            return found;
        }
        /// <summary>有堡垒的对局里堡垒的中心与围墙的半宽（没有堡垒时 HasFort 为假）。</summary>
        public bool HasFort { get { return s.Terrain.HasFort; } }
        public Vec2 FortCentre { get { return s.Terrain.FortCentre; } }
        public float FortHalf { get { return s.Terrain.FortHalf; } }
        /// <summary>没有目标时去哪里找：守堡垒的玩法是堡垒，有运兵舱的玩法是集合点，否则是场地中心。</summary>
        public Vec2 Roam { get { return s.Terrain.HasFort ? s.Terrain.FortCentre : s.Rules.Factions[Faction].HasPods ? s.Rally[Faction] : new Vec2(s.Rules.ArenaSize * 0.5f, s.Rules.ShellWidth > 0f ? s.Rules.ShellWidth * 0.5f : s.Rules.ArenaSize * 0.5f); } }
    }

    public interface IController { void Think(WorldView view, ICommandSink sink); }

    /// <summary>小队层预留：把若干个体编组并分配目标。P0b 不实现。</summary>
    public interface ISquadPlanner { void Plan(WorldView view, ICommandSink sink); }

    /// <summary>机器人玩家的打法参数。全部是占位数据；逻辑里不写数字。</summary>
    public sealed class BotDifficulty
    {
        public float ReactionSec = 0.2f;      // 反应时间：每隔这么久重新找一次目标
        public float DodgeBelowShield = 0.4f; // 护盾低于这个比例且闪避转好就闪避
        public float AimErrorRad = 0.05f;     // 瞄准的随机偏差
        public float LeashRange = 0f;         // 大于 0：不追离集合点（WorldView.Roam，守堡垒时是堡垒）这么远以外的目标，自己走出去了就回来。0：不限。八角笼的陪练为 0
        public float FocusEliteRange = 0f;    // 大于 0：这么近以内有精英就先打精英，并且打护盾最少的那只（几个机器人玩家自然打同一只：集火，PVE-89）。0：只打最近的
        // ---- 战术小队（SQD-03 至 05）：代打怎么对待目标 ----
        public int SquadShipAttackEvery = 3;  // 每这么多名代打里有一名去打对方的运输船（按实体编号分）；0：没有人专门去打船。其余的去中场占旗
        public float SquadDefendRadius = 25f; // 敌方玩家离己方运输船这么近以内，去占旗的那些代打回防；0：不回防
        public bool SpendUpgradeItems = true; // 开局的升级道具马上用掉：主武器三项轮着升，升满了再升副武器
        public bool UseGrowth;                // 用局内成长：捡到的元素马上用在主武器上（满了用在副武器上），副武器充好了、时机合适就用。八角笼的陪练为假（那里也没有成长）
        public float PickupSeekRange = 30f;   // 这么近以内地上有自己用得上的元素就走过去捡（照样出手）
        public float SmokeBelowShield = 0.5f; // 护盾低于这个比例才扔烟
        public float FlaskBelowShield = 0.35f; // 护盾低于这个比例、血瓶还有，就喝一口（EQP-33）
        public float HuntEyesRange = 0f;      // 大于 0：这么近以内有看得见的敌方真眼、能量站就先去打它——近战够不着就跳起来打，远程抬枪瞄准（EQP-32）。0：不管
        public float BarrierWithin = 8f;      // 目标进到这么近才立屏障
        public float StationWithin = 20f;     // 目标进到这么近才放能量站
        // 烟雾弹只挡视线、不是掩体（用户 2026-12-10 21:11）：目标被烟挡住以后，这么久以内照样朝最后看见它的地方打（近战朝那里走）。
        // 没有它，代打看不见就不开枪，烟在对局数据里成了挡子弹的掩体。占位
        public float BlindFireSec = 5f;
        // ---- 满级飞行的近战打法（2026-12-10：量“飞行对近战的作用”要有会飞的代打；全部是占位）----
        // 近战在纵向只够得着 MeleeVertical 以内，对双方都一样：飞在这之上，地面的近战打不到自己，自己也打不到它。
        // 打法：靠近的路上飞在够不着的高度，到了跟前降到够得着的高度出手；护盾低、对手又是飞不上来的近战时，升上去等护盾回来
        // 满级飞行的远程：悬停、专打近战，不追击（用户 2026-12-10 21:27）。看得见近战就先打近战；目标在射程外不追过去，停在原地等它进来
        public bool FlyHover = true;
        public float FlyClear = 0.5f;         // 飞在“目标脚底 + MeleeVertical + 这么多米”的高度。0：不用飞行
        public float FlyStrikeBelow = 0.4f;   // 出手时降到“目标脚底 + MeleeVertical − 这么多米”
        public float FlyDiveLead = 3f;        // 目标进到“够得着的距离 + 这么多米”就开始降
        public float FlyHoldBand = 0.2f;      // 离想要的高度这么近以内就停住，不再升降
        public float FlySinkInput = 0.3f;     // 往下调高度时的下降输入（1 是全速俯冲）
        public float EvadeWindupRange = 0f;   // 大于 0：这么近的范围里有敌方机器人或怪物在近战前摇，就先朝反方向走开（照样出手）。0：不躲。八角笼的陪练为 0
        // ---- 走位 ----
        public float ApproachRangeFraction = 0.8f;      // 离目标超过“射程 × 这个比例”就靠近
        public float RetreatRangeFraction = 0.4f;       // 远程武器：离目标不到“射程 × 这个比例”就后退
        public float ComboApproachRangeFraction = 0.7f; // 剑与锤：离目标超过“射程 × 这个比例”就贴上去
        public float FireRangeSlack = 0.5f;             // 不带突进的武器：目标在射程之外这么多米以内也出手
        // ---- 出手 ----
        // 横扫接照射的武器：目标在横扫距离里、还没聚焦满，就先横扫再照射（EQP-62）。默认关：横扫之后 1.5 秒不能出手，
        // 对玩家这样的目标，换来的满倍率抵不上这段空档（实测对步枪 0.79 到 0.68，对近战 0.39 到 0.25）；对血厚的目标才划算
        public bool SweepOpener = false;
        public float SweepChance = 0.1f;      // 激光：目标在横扫距离内时，每 tick 用横扫的概率
        public float HeavyChance = 0.25f;     // 没有积热机制的武器：每次出手用重击的概率
        // ---- 没有目标时的游走 ----
        public float RoamSpread = 12f;        // 游走点散布在集合点周围这么大的范围内（米）
        public float RoamArriveDist = 4f;     // 离游走点这么近就换下一个（米）
        public float RoamRepickSec = 8f;      // 每隔这么久无论如何换一个游走点
        public float ShellRoamSpread = 30f;   // 圆筒场地：沿内壁一圈方向的散布范围（米）
        public float ShellRoamEdgeMargin = 2f;// 圆筒场地：游走点离两端至少这么远（米）
        // ---- 连招（ComboAi）----
        public int FinishAtMomentum = 2;          // 势能攒到这么多层就放终结技
        public float FinishEarlyChance = 0.25f;   // 只有 1 层时提前放终结技的概率
        public float LightRepeatChance = 0.5f;    // 够不着重击时改用轻击的概率（剑）
        public float DodgeEngageExtra = 4f;       // 目标在“够得着的距离 + 这么多米”以内，用闪避贴上去
        public float ChargedHeavyReachExtra = 1f; // 蓄力武器：目标在“射程 + 这么多米”以内就开始蓄力
        public float ChargeGiveUpExtra = 6f;      // 蓄力中目标跑出“射程 + 这么多米”就松手
        // ---- 走路 ----
        public float ShowdownSweepSec = 40f;      // 占位：决战里每隔这么久在“中场”与“对方的船”之间换一次集合点
        public float SpawnAvoidRadius = 15f;      // 占位：选出生点时，数每个出生点这么大范围里的敌方玩家，去最少的那个（SQD-11）
        public bool Pathfind;                     // 靠近目标、游走时绕开墙、深水与崖壁（WorldView.WalkDir）。产区里的机器人玩家打开；八角笼的陪练保持直走（手感基线，PVE-32）
    }

    /// <summary>个体层：操作一个玩家角色。</summary>
    public sealed class BotIndividual : IController
    {
        readonly int entity;
        readonly BotDifficulty diff;
        readonly Rng rng;
        int target = -1;
        Vec2 lastSeen; int lastSeenTick = int.MinValue; bool blind; // 目标最后一次看得见时在哪、是哪一刻；blind：现在是隔着烟朝那里打
        uint seq = 1;
        Vec2 roam;

        public BotIndividual(int entity, BotDifficulty diff, int seed) { this.entity = entity; this.diff = diff; rng = new Rng(seed); }

        public void Think(WorldView v, ICommandSink sink)
        {
            Entity me;
            if (!v.TryGet(entity, out me)) return;
            if (!me.Alive)
            {
                // 倒下的时候选下一次的出生点（SQD-11）：挑敌方玩家最少的那个，不往被堵的地方出生
                if (v.Rules.Squad.Active && me.Deployed && (v.Tick + entity) % v.TickHz == 0) sink.SubmitSpawnChoice(entity, v.QuietestSpawn(diff.SpawnAvoidRadius));
                return;
            }
            var def = v.Rules.Units[me.Unit];
            var w = v.Rules.Weapons[def.Weapon];
            int room = me.M.Room; var shape = v.Terrain.ShapeOf(room); // 自己所在房间的形状（ARC-R155）
            bool hover = diff.FlyHover && v.Rules.CanFly(me.M.Flight) && w.Class == DamageClass.Ranged;
            if ((v.Tick + entity) % PlayerMotor.Ticks(diff.ReactionSec, v.TickHz) == 0)
            {
                int seen = v.NearestVisibleHostile(room, me.M.Pos, def.SightRange);
                Entity lost;
                // 没有看得见的敌人，而刚才的目标是被烟挡住的：留着它，朝最后看见的地方打
                blind = seen < 0 && target >= 0 && v.Tick - lastSeenTick <= PlayerMotor.Ticks(diff.BlindFireSec, v.TickHz) && v.TryGet(target, out lost) && lost.Alive && lost.M.Room == room && v.SmokeBlocksSight(room, me.M.Pos, lost.M.Pos);
                if (!blind) target = seen;
                if (hover && seen >= 0) { int melee = v.NearestVisibleMeleeHostile(room, me.M.Pos, def.SightRange); if (melee >= 0) target = melee; }
                if (diff.FocusEliteRange > 0f && v.Rules.Pve.Active) { int elite = v.WeakestVisibleOfUnit(room, me.M.Pos, diff.FocusEliteRange, v.Rules.Pve.NativeElite); if (elite >= 0) target = elite; }
            }
            Entity leashed;
            if (diff.LeashRange > 0f && target >= 0 && v.TryGet(target, out leashed) && (leashed.M.Pos - v.Roam).LenSq > diff.LeashRange * diff.LeashRange) target = -1; // 太远的不追：回去守着

            Vec2 move = new Vec2(0, 0);
            float aim = me.M.Facing;
            byte buttons = 0;
            float lunge = 0f;
            float pitch = 0f; bool ownPitch = false; // 打带部位的目标时自己取俯仰，瞄准选中的那个部位
            float targetDist = -1f;
            Entity t;
            if (target >= 0 && v.TryGet(target, out t) && t.Alive && t.M.Room == room)
            {
                if (blind) t.M.Pos = lastSeen; else { lastSeen = t.M.Pos; lastSeenTick = v.Tick; }
                Vec2 to = shape.Delta(me.M.Pos, t.M.Pos);
                float d = to.Len;
                targetDist = d;
                float aimError = rng.Range(-diff.AimErrorRad, diff.AimErrorRad);
                aim = (float)Math.Atan2(to.Z, to.X) + aimError;
                bool los = v.Terrain.Los(room, me.M.Pos, t.M.Pos);
                var parts = v.Rules.Units[t.Unit].Parts;
                if (parts.Length > 0 && w.Class == DamageClass.Ranged && w.ArcGravity <= 0f)
                {
                    // 直射的远程武器打带部位的目标（首领）：从“自己的编号”那个部位起，找第一个还有进度的，朝它的球心瞄
                    var state = v.PartsOf(target);
                    int pick = entity % parts.Length;
                    for (int k = 0; k < parts.Length; k++)
                    {
                        int c = (entity + k) % parts.Length;
                        if (state != null && !HitGeometry.PartFinished(parts[c], in state[c])) { pick = c; break; }
                    }
                    Vec2 centre; float centreY;
                    HitGeometry.PartCentre(parts[pick], t.M.Pos, t.M.Y, t.M.Facing, out centre, out centreY);
                    Vec2 toPart = shape.Delta(me.M.Pos, centre);
                    aim = (float)Math.Atan2(toPart.Z, toPart.X) + aimError;
                    pitch = (float)Math.Atan2(centreY - (me.M.Y + v.Rules.SightHeight), toPart.Len);
                    ownPitch = true;
                    los = v.Terrain.Los(room, me.M.Pos, me.M.Y + v.Rules.SightHeight, centre, centreY);
                }
                if (d > w.Range * diff.ApproachRangeFraction || !los) move = Toward(v, room, me.M.Pos, t.M.Pos, to);
                else if (w.ProjectileSpeed > 0f && d < w.Range * diff.RetreatRangeFraction) move = to.Normalized * -1f;
                if (hover && d > w.Range * diff.ApproachRangeFraction) move = new Vec2(0f, 0f); // 悬停：不追
                // 横扫接照射的武器（激光）：目标已经在横扫的距离里、还没被自己扫过、聚焦也没满，就先扫一下。不为了扫而特意贴上去
                // （试过“贴到 8 米里起手”：对步枪从 0.79 掉到 0.48，走进去挨的打比换来的满倍率多）
                bool sweepOpen = diff.SweepOpener && w.SweepPrimeSec > 0f && me.FocusTicks < w.FocusSec * v.TickHz && !(t.SweptBy == entity && v.Tick <= t.SweptUntil);
                bool canLunge = w.LungeMax > 0f && me.M.LungeCd == 0;
                if (w.Momentum)
                {
                    float reach = w.Range + (canLunge ? w.LungeMax : 0f);
                    if (d > w.Range * diff.ComboApproachRangeFraction) move = Toward(v, room, me.M.Pos, t.M.Pos, to);
                    buttons |= ComboAi.Pick(diff, w, me.M.LastAct, me.M.Momentum, me.M.DodgeCd, me.M.ChargeTicks, d, reach, los, v.TickHz, rng.Next01());
                    if ((buttons & InputCmd.Light) != 0 && canLunge) { lunge = Math.Min(w.LungeMax, d - w.Range * w.LungeStopRangeFraction); if (lunge < InputCmd.LungeUnit) lunge = 0f; }
                }
                else if (sweepOpen && d <= w.SweepRange && los) buttons |= InputCmd.Heavy; // 横扫起手（EQP-62）：还没聚焦满，先扫一下，接上的照射直接是满倍率
                else if (w.SweepRange > 0f && d <= w.SweepRange && los && rng.Next01() < diff.SweepChance) buttons |= InputCmd.Heavy; // 激光横扫：贴近时偶尔用
                else if (d <= w.Range + (canLunge ? w.LungeMax : diff.FireRangeSlack) && los)
                {
                    buttons |= (w.HeatMax > 0 && me.M.Heat >= w.HeatMax) || (w.HeatMax == 0 && w.SweepRange == 0f && rng.Next01() < diff.HeavyChance) ? InputCmd.Heavy : InputCmd.Light;
                    if (canLunge) { lunge = Math.Min(w.LungeMax, d - w.Range * w.LungeStopRangeFraction); if (lunge < InputCmd.LungeUnit) lunge = 0f; }
                }
                if (me.Shield < def.MaxShield * diff.DodgeBelowShield && me.M.DodgeCd == 0) buttons |= InputCmd.Dodge;
            }
            else
            {
                target = -1;
                if (roam.LenSq == 0 || shape.Delta(me.M.Pos, roam).LenSq < diff.RoamArriveDist * diff.RoamArriveDist || v.Tick % PlayerMotor.Ticks(diff.RoamRepickSec, v.TickHz) == 0)
                {
                    // 没有目标时朝集合点附近游走
                    Vec2 c = v.RoamFor(entity, diff);
                    roam = new Vec2(c.X + rng.Range(-diff.RoamSpread, diff.RoamSpread), c.Z + rng.Range(-diff.RoamSpread, diff.RoamSpread));
                    if (shape.Sphere) roam = new Vec2(rng.Range(0f, shape.Chart), rng.Range(0f, shape.Chart)); // 球壳：整个内壁都可以去
                    else if (shape.Shell) roam = new Vec2(shape.WrapU(c.X + rng.Range(-diff.ShellRoamSpread, diff.ShellRoamSpread)), diff.ShellRoamEdgeMargin + rng.Range(0f, shape.Width - 2f * diff.ShellRoamEdgeMargin));
                }
                move = Toward(v, room, me.M.Pos, roam, shape.Delta(me.M.Pos, roam));
                aim = (float)Math.Atan2(move.Z, move.X);
            }
            Vec2 element;
            if (diff.UseGrowth && v.NearestPickup(entity, diff.PickupSeekRange, out element)) move = Toward(v, room, me.M.Pos, element, shape.Delta(me.M.Pos, element));
            if (diff.EvadeWindupRange > 0f)
            {
                Entity threat;
                int wi = v.NearestWindingHostile(room, me.M.Pos, diff.EvadeWindupRange);
                if (wi >= 0 && v.TryGet(wi, out threat)) { Vec2 away = me.M.Pos - threat.M.Pos; if (away.LenSq > 1e-6f) move = away.Normalized; }
            }
            if (diff.UseGrowth && v.GrowthOn)
            {
                for (int dim = 0; dim < Rog.Dims; dim++)
                    if (v.Carries(entity, dim) && !(v.MainFull(entity, dim) && v.SecFull(entity, dim))) sink.SubmitUseElement(entity, dim, v.MainFull(entity, dim));
                if (diff.SpendUpgradeItems && v.UpgradeItems(entity) > 0)
                {
                    // 升级道具（战术小队）：主武器三项里最低的那一项先升，都满了再升副武器最低的一项；一个 tick 用一个
                    int low = -1; bool sec = false;
                    for (int dim = 0; dim < Rog.Dims; dim++) if (!v.MainFull(entity, dim) && (low < 0 || v.MainLevelOf(entity, dim) < v.MainLevelOf(entity, low))) low = dim;
                    if (low < 0) { sec = true; for (int dim = 0; dim < Rog.Dims; dim++) if (!v.SecFull(entity, dim) && (low < 0 || v.SecLevelOf(entity, dim) < v.SecLevelOf(entity, low))) low = dim; }
                    if (low >= 0) sink.SubmitUseElement(entity, low, sec);
                }
                int kind = targetDist >= 0f ? v.SecondaryReady(entity) : -1;
                var g = v.Rules.Growth;
                bool use = false;
                switch (kind)
                {
                    case (int)SecondaryKind.Mine: use = targetDist <= g.Mine.ThrowDist + v.Rules.Weapons[MatchRuleSet.WeaponTriMine].BlastRadius; break;
                    case (int)SecondaryKind.Smoke:
                        // 普通的烟是保命用的；带套装的烟（毒素、迷彩）是进攻用的：敌人进到扔得到的地方就扔
                        use = me.Shield < def.MaxShield * diff.SmokeBelowShield || (v.SecondaryTraits(entity) != Trait.None && targetDist <= g.Smoke.ThrowDist + g.Smoke.Radius);
                        break;
                    case (int)SecondaryKind.Eye: use = true; break;
                    case (int)SecondaryKind.Barrier: use = targetDist <= diff.BarrierWithin; break;
                    case (int)SecondaryKind.Station: use = targetDist <= diff.StationWithin; break;
                }
                int remote = v.RemoteState(entity);
                if (remote != 0) use = remote == 2; // 有等着遥控的雷：只在炸得到人的时候按（按了是引爆）
                if (use) buttons |= InputCmd.Secondary;
            }
            if (diff.UseGrowth && v.GrowthOn)
            {
                // 血瓶：护盾低了就喝（喝的时候运动状态自己会挡掉出手）
                if (me.Shield < def.MaxShield * diff.FlaskBelowShield && me.M.FlaskCharges > 0 && me.M.FlaskLeft == 0) buttons |= InputCmd.Flask;
                // 打真眼（EQP-32）：近战走到它底下，够不着就起跳、升到够得着的高度再挥；远程站住，自己抬枪瞄它
                Vec2 eyePos; float eyeY;
                if (diff.HuntEyesRange > 0f && v.NearestHostileObject(entity, diff.HuntEyesRange, out eyePos, out eyeY))
                {
                    var n = v.Rules.Growth.SetNumbers;
                    Vec2 to = shape.Delta(me.M.Pos, eyePos);
                    float dist = to.Len, dy = eyeY - (me.M.Y + v.Rules.SightHeight);
                    if (dist > 0.3f) aim = (float)Math.Atan2(to.Z, to.X);
                    buttons &= unchecked((byte)~(InputCmd.Light | InputCmd.Heavy | InputCmd.Dodge | InputCmd.Jump));
                    lunge = 0f;
                    bool melee = w.ProjectileSpeed <= 0f && !w.Hitscan && w.ArcGravity <= 0f;
                    if (melee)
                    {
                        float reach = w.Range + v.Rules.Growth.ObjectBodyRadius - 0.3f;
                        move = dist > reach ? Toward(v, room, me.M.Pos, eyePos, to) : new Vec2(0f, 0f);
                        if (dist <= reach + 0.5f)
                        {
                            // 离地的高度要超过“眼离出手高度的差”，这一下才是冲着眼去的（否则打的是底下的人）
                            float air = me.M.Y - v.Terrain.FieldHeight(me.M.Pos.X, me.M.Pos.Z);
                            if (Math.Abs(dy) <= n.MeleeVerticalReach && Math.Abs(dy) < air) buttons |= InputCmd.Light;
                            else if (air < 0.05f) buttons |= InputCmd.Jump;
                        }
                        ownPitch = false;
                    }
                    else
                    {
                        move = dist > w.Range * 0.8f ? Toward(v, room, me.M.Pos, eyePos, to) : new Vec2(0f, 0f);
                        ownPitch = true; pitch = (float)Math.Atan2(dy, Math.Max(0.5f, dist));
                        if (dist <= w.Range) buttons |= InputCmd.Light;
                    }
                }
            }
            float vert = 0f;
            Entity ft;
            if (diff.FlyClear > 0f && v.Rules.CanFly(me.M.Flight) && !ownPitch && target >= 0 && v.TryGet(target, out ft) && ft.Alive)
            {
                bool melee = w.Class == DamageClass.Melee; // 远程不用降下来：一直飞在够不着的高度，枪口自己朝下
                var tw = v.Rules.Weapons[v.Rules.Units[ft.Unit].Weapon];
                bool cannotFollow = tw.Class == DamageClass.Melee && !v.Rules.CanFly(ft.M.Flight);
                bool rest = cannotFollow && me.Shield < def.MaxShield * diff.DodgeBelowShield;
                float reach = w.Range + (w.LungeMax > 0f && me.M.LungeCd == 0 ? w.LungeMax : 0f);
                bool strike = melee && !rest && targetDist <= reach + diff.FlyDiveLead;
                float want = ft.M.Y + v.Rules.MeleeVertical + (strike ? -diff.FlyStrikeBelow : diff.FlyClear);
                float off = want - me.M.Y;
                if (off > diff.FlyHoldBand) buttons |= InputCmd.Jump;
                else if (off < -diff.FlyHoldBand) vert = -diff.FlySinkInput;
                // 够不着的高度上不出手（白挥一下、白用一次突进）
                if (melee && Math.Abs(ft.M.Y - me.M.Y) > v.Rules.MeleeVertical) { buttons &= unchecked((byte)~(InputCmd.Light | InputCmd.Heavy)); lunge = 0f; }
            }
            // 落在走不了的地方（深水里、陡坡上——跳过去、飞着打完落下来、被打飞过去）：寻路没有这一格，朝目标直走又被通行规则挡住
            // （深水里只能往浅处走，陡坡只能往下走，Terrain.MoveBlocked）。照这条规则走出去，别的先放下
            Vec2 escape;
            if (diff.Pathfind && v.OffWalkableGround(me.M.Pos, out escape)) { move = escape; vert = 0f; }
            // 寻路带着走上石桥这类顶棚，桥面比脚下高出一截（崖边的地面略低于桥面）：迈不上去，跳得上去就起跳
            if (diff.Pathfind && move.LenSq > 0.01f && v.Terrain.H != null)
            {
                Vec2 ahead = me.M.Pos + move.Normalized * (def.Radius + 0.5f);
                if (v.Terrain.Kind((int)Math.Floor(ahead.X), (int)Math.Floor(ahead.Z)) == 3)
                {
                    float step = v.Terrain.RoofTop - me.M.Y;
                    if (step > Terrain.StepEps && step <= v.Rules.JumpHeight) buttons |= InputCmd.Jump;
                }
            }
            var cmd = InputCmd.From(move, aim, buttons, lunge);
            if (ownPitch) cmd = cmd.WithVertical(0f, pitch, false);
            else if (vert != 0f) cmd = cmd.WithVertical(vert, 0f, true);
            sink.SubmitInput(entity, cmd, seq++, 0, -1f);
        }

        /// <summary>
        /// 朝 to 走的方向。delta 是按场地形状算好的位移（直走时用它）；打开了绕路的机器人玩家改问寻路。
        /// 要去的地方本身走不了（对手站在深水边上、陡坡上，寻路没有那一格）时，改去离它最近的一格能走的地。
        /// </summary>
        Vec2 Toward(WorldView v, int room, Vec2 from, Vec2 to, Vec2 delta) { return diff.Pathfind ? v.WalkDir(room, from, v.NearestWalkable(to)) : delta.Normalized; }
    }

    /// <summary>指挥层（机器人玩家一方）：投放运兵舱，集合点定在 objective。落地后的机器人由 RobotCommander 调度（PVE-122）。</summary>
    public sealed class BotCommander : IController
    {
        readonly int anchorEntity; // 以哪个己方角色为投放参照
        readonly Vec2 objective;
        public float ThinkSec = 1f;     // 每隔这么久决策一次（占位）
        public BotCommander(int anchorEntity, Vec2 objective) { this.anchorEntity = anchorEntity; this.objective = objective; }
        /// <summary>不为 null 时：返回 false 的时候不投放（联网房间里这一方有真人，运兵舱留给真人来投）。</summary>
        public Func<bool> Enabled;

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            if (v.PodCharges <= 0 || v.PodUnitsRemaining <= 0 || (Enabled != null && !Enabled())) return;
            // 投放参照：指定的那个角色；没有指定（联网房间：座位上的人随时进出）就用己方此刻任何一名活着的玩家
            int anchor = anchorEntity >= 0 ? anchorEntity : v.AnyAlivePlayer();
            Entity a;
            if (anchor >= 0 && v.TryGet(anchor, out a) && a.Alive) sink.SubmitDeployPod(v.Faction, a.M.Pos, objective);
        }
    }

    /// <summary>
    /// 机器人的自动指挥（PVE-122，用户 2026-12-10：“不管是PVE还是PVP对局，都应该有一个AI指挥，确保机器人在没有收到指令时均匀铺开进行索敌，
    /// 发现对方单位后附近的机器人向其聚拢进行攻击，目标被消灭或者脱离战斗以后机器人继续均匀铺开”）。每一方一个，PvE、PvP 同一份。
    /// 只管玩家没指挥过的机器人（PVE-121）。三件事，按先后：
    /// 1. 外墙正在挨打：全部调到挨打的那格墙外侧，几段同时挨打时各去离自己最近的一段（PVE-124，用户 2026-12-10：“优先保护外墙，如果外墙收到攻击，没有命令的机器人就应该都向外墙移动”）；
    /// 2. 看得见的敌人离某台机器人不到 GatherRange：这台朝它去（移动指令：到了自动交战），同一个敌人最多 GatherMax 台（PVE-125）；正在打的不打扰；
    /// 3. 其余的围绕信标均匀铺开（“围绕信标位置铺开就行”）：各占圆周上均匀的一格，圆的大小随台数变，保持相邻两台相隔约 SpreadSpacing。
    /// </summary>
    public sealed class RobotCommander : IController
    {
        public float ThinkSec = 1f;          // 每隔这么久决策一次（占位）
        public float GatherRange = 60f;      // 看得见的敌人离机器人不到这么远，这台机器人就向它聚拢（占位；用户 2026-12-10：“援助范围变大”，原为 25）
        public float SpreadSpacing = 8f;     // 铺开时相邻两台相隔约这么远（占位）
        public float SpreadMinRadius = 8f;   // 圆的半径不小于这么多（占位）
        public float WallAlarmSec = 5f;      // 外墙最近这么久以内挨过打就算正在挨打（占位）
        public float SlotSlack = 2f;         // 现在的指令地点离该去的那一格不到这么远就不重新下令（占位）
        public float GatherSlack = 4f;       // 聚拢时：现在的指令地点离那个敌人不到这么远就不重新下令（占位；敌人在动，免得每次都重下）
        public int GatherMax = 6;            // 同时向同一个敌人聚拢（含已经在打它的）的机器人最多这么多台（占位；PVE-125，用户 2026-12-10：“限制同时向一个敌人聚拢的机器人数量”）

        readonly List<int> robots = new List<int>();
        readonly List<float> angles = new List<float>();
        int[] onFoe = new int[0];            // 这一轮里每个敌人身上已经有几台（按实体编号）

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            Vec2 centre = v.Beacon;
            // 归自动指挥管的机器人，按绕信标的角度排好（角度相同按编号），依次占圆周上均匀的各格：这样相邻的机器人去相邻的格，不互相穿插
            robots.Clear(); angles.Clear();
            for (int e = 0; e < v.EntityCount; e++)
            {
                Entity r;
                if (!v.TryGet(e, out r) || !r.Alive || r.Kind != EntityKind.Robot || r.Faction != v.Faction || r.PlayerOrdered) continue;
                float a = (float)Math.Atan2(r.M.Pos.Z - centre.Z, r.M.Pos.X - centre.X);
                int at = robots.Count;
                while (at > 0 && angles[at - 1] > a) at--;
                robots.Insert(at, e); angles.Insert(at, a);
            }
            int n = robots.Count;
            // 先数一遍：已经在打某个敌人的机器人占着那个敌人的名额
            if (onFoe.Length < v.EntityCount) onFoe = new int[v.EntityCount];
            Array.Clear(onFoe, 0, onFoe.Length);
            for (int k = 0; k < n; k++) { Entity r; v.TryGet(robots[k], out r); if (r.Target >= 0) onFoe[r.Target]++; }
            float radius = Math.Max(SpreadMinRadius, n * SpreadSpacing / (2f * (float)Math.PI));
            for (int k = 0; k < n; k++)
            {
                Entity r; v.TryGet(robots[k], out r);
                Vec2 want, wall; float slack;
                if (v.WallAlarm(WallAlarmSec, r.M.Pos, out wall)) { want = wall; slack = SlotSlack; }   // 几段同时挨打：去离自己最近的一段
                else
                {
                    if (r.Target >= 0) continue;   // 正在打：不打扰
                    int foe = v.NearestHostileFor(robots[k], GatherRange);
                    if (foe >= 0 && onFoe[foe] < GatherMax) { onFoe[foe]++; Entity f; v.TryGet(foe, out f); want = f.M.Pos; slack = GatherSlack; }   // 名额满了的不去，留在自己的格子上
                    else
                    {
                        double a = angles[0] + 2.0 * Math.PI * k / n;   // 第一格在排第一的那台机器人自己的方向上：它只需要径向走，整个圆不会无故转动
                        want = centre + new Vec2((float)Math.Cos(a), (float)Math.Sin(a)) * radius; slack = SlotSlack;
                    }
                }
                if (r.Order != RobotOrderKind.Move || Vec2.DistSq(r.OrderPos, want) > slack * slack)
                    sink.SubmitRobotOrder(v.Faction, robots[k], RobotOrderKind.Move, want, want, -1);
            }
        }
    }

    /// <summary>
    /// 机器人怎么打连招（GDD-02-R002）：尽量按“闪避→轻击→重击→闪避”攒势能，攒到 2 层以上就反向衔接放终结技。
    /// 服务器上的机器人与联网测试里的机器人共用这一份。
    /// </summary>
    public static class ComboAi
    {
        public static byte Pick(BotDifficulty diff, WeaponDef w, byte lastAct, int momentum, int dodgeCd, int chargeTicks, float d, float reach, bool los, int hz, float roll)
        {
            if (!los) return 0;
            if (w.ChargeMaxSec > 0f)
            {
                // 双手锤：蓄力中够不着就继续按着追，蓄满且够得着才松手
                int full = PlayerMotor.Ticks(w.ChargeMaxSec, hz);
                if (chargeTicks > 0) return (chargeTicks >= full && d <= w.Range) || d > w.Range + diff.ChargeGiveUpExtra ? (byte)0 : InputCmd.Heavy;
            }
            bool heavyOk = w.ChargeMaxSec > 0f ? d <= w.Range + diff.ChargedHeavyReachExtra : d <= w.Range;
            bool lightOk = d <= reach;
            bool wantFinish = momentum >= diff.FinishAtMomentum || (momentum == 1 && roll < diff.FinishEarlyChance);
            switch (lastAct)
            {
                case PlayerMotor.ActDodge:
                    if (wantFinish && heavyOk) return InputCmd.Heavy;       // 闪避后直接重击：终结技
                    return lightOk ? InputCmd.Light : (byte)0;              // 闪避→轻击
                case PlayerMotor.ActLight:
                    if (heavyOk) return InputCmd.Heavy;                     // 轻击→重击
                    if (w.ChargeMaxSec > 0f) return lightOk ? InputCmd.Light : (byte)0; // 锤：够不着就继续用轻击突进追，不站着等
                    return lightOk && roll < diff.LightRepeatChance ? InputCmd.Light : (byte)0;
                case PlayerMotor.ActHeavy:
                    if (!wantFinish && dodgeCd == 0 && d <= reach + diff.DodgeEngageExtra) return InputCmd.Dodge; // 重击→闪避
                    return lightOk ? InputCmd.Light : (byte)0;              // 重击→轻击：有势能就是终结技
                default:
                    if (dodgeCd == 0 && d <= reach + diff.DodgeEngageExtra && d > w.Range) return InputCmd.Dodge; // 用闪避贴上去，开一轮连招
                    return lightOk ? InputCmd.Light : (byte)0;
            }
        }
    }
}
