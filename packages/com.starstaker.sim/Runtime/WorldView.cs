// 控制器看到的世界（WorldView）（2026-12-14 原样拆出：代码文件不超过 500 行）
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
        /// <summary>己方玩家单位 e 站在浮着的己方堡垒上时该往哪走才下得去（最近一处光柱上面那一头，Simulation.WayDownFromAirFort）。</summary>
        public bool WayDownFromAirFort(int e, out Vec2 to) { return s.WayDownFromAirFort(e, out to); }
        /// <summary>room 号房间里离 p 最近、看得见的敌人。</summary>
        public int NearestVisibleHostile(int room, Vec2 p, float range) { return s.NearestHostile(room, p, range, Faction, Faction); }
        /// <summary>room 号房间里从 from 看 to 是不是被烟挡着。</summary>
        public bool SmokeBlocksSight(int room, Vec2 from, Vec2 to) { return s.SmokeBlocksSight(Faction, room, from, to); }
        /// <summary>己方单位 e 够得着的、看得见的最近敌人（地面近战单位不算天生会飞的目标，与它自己找目标同一个判断）；没有返回 -1。</summary>
        public int NearestHostileFor(int e, float range) { return s.NearestHostileForRobot(e, s.E[e].M.Pos, range); }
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
        /// <summary>这只首领正在读条变身（ARC-R475）：代打队友这时停手（ARC-R501）。</summary>
        public bool Growing(int e) { return e >= 0 && s.Growing(e); }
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
        /// <summary>看得见的单位 e 的部位 part 此刻在哪（它的方块体按此刻的姿势摆出来的那一处，ARC-R452）。</summary>
        public void PartCentre(int e, int part, out Vec2 c, out float cy) { float r; s.PartCentreOf(e, part, out c, out cy, out r); }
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
                if (dim == Pickup.Coins) { }                                                             // 一堆钱：不占背包，总是值得捡（ARC-R345）
                else if (s.Pickups[k].IsMaterial) { if (s.MaterialRoom(s.SlotOf[e], s.Pickups[k].Material) <= 0) continue; } // 素材：背包里放得下就值得捡（EQP-65）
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
}
