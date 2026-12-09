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
        public int NearestVisibleHostile(Vec2 p, float range) { return s.NearestHostile(p, range, Faction, Faction); }
        /// <summary>看得见、离 p 不超过 range 的敌方单位里，单位种类是 unit、护盾最少的那个（并列取编号小的）；没有返回 -1。几个人都问它就会打同一个：集火。</summary>
        public int WeakestVisibleOfUnit(Vec2 p, float range, int unit)
        {
            int best = -1; float bestShield = float.MaxValue;
            for (int j = 0; j < s.Count; j++)
            {
                if (!s.E[j].Alive || !s.E[j].Deployed || s.E[j].Unit != unit || !s.Vis[Faction][j] || !s.Rules.IsHostile(Faction, s.E[j].Faction)) continue;
                if (Vec2.DistSq(p, s.E[j].M.Pos) > range * range) continue;
                if (s.E[j].Shield < bestShield) { bestShield = s.E[j].Shield; best = j; }
            }
            return best;
        }
        public int NearestWindingHostile(Vec2 p, float range) { return s.NearestWindingHostile(p, range, Faction); }
        public void ThreatsBySide(Vec2 centre, float range, int[] count, Vec2[] nearest) { s.ThreatsBySide(centre, range, Faction, count, nearest); }
        public int EntityCount { get { return s.Count; } }
        public int PodCharges { get { return Faction < s.Pods.Length ? s.Pods[Faction].Charges : 0; } }
        public int PodUnitsRemaining { get { return Faction < s.Pods.Length ? s.Pods[Faction].Remaining : 0; } }
        public Vec2 SpawnOf(int faction) { return s.Rules.Factions[faction].Spawn; }
        /// <summary>地面上从 from 去 to 该往哪个方向走：能直走就直走，否则沿寻路场绕开墙、深水与崖壁（与机器人、怪物用的是同一个函数）。</summary>
        public Vec2 WalkDir(Vec2 from, Vec2 to) { return s.WalkDir(from, to, null); }
        /// <summary>看得见的单位 e 各部位的状态；它没有部位（或看不见）返回 null。</summary>
        public PartState[] PartsOf(int e) { return CanSee(e) ? s.Parts[e] : null; }
        public Vec2 Rally { get { return s.Rally[Faction]; } }
        // ---- 局内成长（自己一方的玩家才问得到）----
        public bool GrowthOn { get { return s.GrowthOn; } }
        bool Mine(int e) { return s.GrowthOn && (uint)e < (uint)s.Count && s.SlotOf[e] >= 0 && s.E[e].Faction == Faction; }
        public bool Carries(int e, int dim) { return Mine(e) && s.Carry[s.SlotOf[e]][dim]; }
        public bool MainFull(int e, int dim) { return !Mine(e) || s.RogMain[s.SlotOf[e]][dim] >= s.Rules.Growth.MainMax; }
        public bool SecFull(int e, int dim) { return !Mine(e) || s.RogSec[s.SlotOf[e]][dim] >= s.Rules.Growth.SecMax; }
        /// <summary>副武器此刻能用的话是哪一种（SecondaryKind 的数值）；没带或没有次数返回 -1。</summary>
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
                if ((s.Objects[k].Flags & ObjFlags.NoBlast) == 0 && s.NearestHostile(s.Objects[k].Pos, s.Objects[k].Radius, Faction, -1) >= 0) return 2;
            }
            return state;
        }
        /// <summary>离 e 最近、range 以内、他还捡得起来（那一种没带着）也用得上（主武器或副武器那个维度没满）的元素在哪；没有返回 false。</summary>
        public bool NearestPickup(int e, float range, out Vec2 pos)
        {
            pos = new Vec2(0, 0);
            if (!Mine(e)) return false;
            float best = range * range; bool found = false;
            for (int k = 0; k < s.PickupCount; k++)
            {
                int dim = s.Pickups[k].Dim;
                if (Carries(e, dim) || (MainFull(e, dim) && SecFull(e, dim))) continue;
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
        public bool UseGrowth;                // 用局内成长：捡到的元素马上用在主武器上（满了用在副武器上），副武器充好了、时机合适就用。八角笼的陪练为假（那里也没有成长）
        public float PickupSeekRange = 30f;   // 这么近以内地上有自己用得上的元素就走过去捡（照样出手）
        public float SmokeBelowShield = 0.5f; // 护盾低于这个比例才扔烟
        public float BarrierWithin = 8f;      // 目标进到这么近才立屏障
        public float StationWithin = 20f;     // 目标进到这么近才放能量站
        public float EvadeWindupRange = 0f;   // 大于 0：这么近的范围里有敌方机器人或怪物在近战前摇，就先朝反方向走开（照样出手）。0：不躲。八角笼的陪练为 0
        // ---- 走位 ----
        public float ApproachRangeFraction = 0.8f;      // 离目标超过“射程 × 这个比例”就靠近
        public float RetreatRangeFraction = 0.4f;       // 远程武器：离目标不到“射程 × 这个比例”就后退
        public float ComboApproachRangeFraction = 0.7f; // 剑与锤：离目标超过“射程 × 这个比例”就贴上去
        public float FireRangeSlack = 0.5f;             // 不带突进的武器：目标在射程之外这么多米以内也出手
        // ---- 出手 ----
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
        public bool Pathfind;                     // 靠近目标、游走时绕开墙、深水与崖壁（WorldView.WalkDir）。产区里的机器人玩家打开；八角笼的陪练保持直走（手感基线，PVE-32）
    }

    /// <summary>个体层：操作一个玩家角色。</summary>
    public sealed class BotIndividual : IController
    {
        readonly int entity;
        readonly BotDifficulty diff;
        readonly Rng rng;
        int target = -1;
        uint seq = 1;
        Vec2 roam;

        public BotIndividual(int entity, BotDifficulty diff, int seed) { this.entity = entity; this.diff = diff; rng = new Rng(seed); }

        public void Think(WorldView v, ICommandSink sink)
        {
            Entity me;
            if (!v.TryGet(entity, out me) || !me.Alive) return;
            var def = v.Rules.Units[me.Unit];
            var w = v.Rules.Weapons[def.Weapon];
            if ((v.Tick + entity) % PlayerMotor.Ticks(diff.ReactionSec, v.TickHz) == 0)
            {
                target = v.NearestVisibleHostile(me.M.Pos, def.SightRange);
                if (diff.FocusEliteRange > 0f && v.Rules.Pve.Active) { int elite = v.WeakestVisibleOfUnit(me.M.Pos, diff.FocusEliteRange, v.Rules.Pve.NativeElite); if (elite >= 0) target = elite; }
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
            if (target >= 0 && v.TryGet(target, out t) && t.Alive)
            {
                Vec2 to = v.Terrain.Shape.Delta(me.M.Pos, t.M.Pos);
                float d = to.Len;
                targetDist = d;
                float aimError = rng.Range(-diff.AimErrorRad, diff.AimErrorRad);
                aim = (float)Math.Atan2(to.Z, to.X) + aimError;
                bool los = v.Terrain.Los(me.M.Pos, t.M.Pos);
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
                    Vec2 toPart = v.Terrain.Shape.Delta(me.M.Pos, centre);
                    aim = (float)Math.Atan2(toPart.Z, toPart.X) + aimError;
                    pitch = (float)Math.Atan2(centreY - (me.M.Y + v.Rules.SightHeight), toPart.Len);
                    ownPitch = true;
                    los = v.Terrain.Los(me.M.Pos, me.M.Y + v.Rules.SightHeight, centre, centreY);
                }
                if (d > w.Range * diff.ApproachRangeFraction || !los) move = Toward(v, me.M.Pos, t.M.Pos, to);
                else if (w.ProjectileSpeed > 0f && d < w.Range * diff.RetreatRangeFraction) move = to.Normalized * -1f;
                bool canLunge = w.LungeMax > 0f && me.M.LungeCd == 0;
                if (w.Momentum)
                {
                    float reach = w.Range + (canLunge ? w.LungeMax : 0f);
                    if (d > w.Range * diff.ComboApproachRangeFraction) move = Toward(v, me.M.Pos, t.M.Pos, to);
                    buttons |= ComboAi.Pick(diff, w, me.M.LastAct, me.M.Momentum, me.M.DodgeCd, me.M.ChargeTicks, d, reach, los, v.TickHz, rng.Next01());
                    if ((buttons & InputCmd.Light) != 0 && canLunge) { lunge = Math.Min(w.LungeMax, d - w.Range * w.LungeStopRangeFraction); if (lunge < InputCmd.LungeUnit) lunge = 0f; }
                }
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
                if (roam.LenSq == 0 || v.Terrain.Shape.Delta(me.M.Pos, roam).LenSq < diff.RoamArriveDist * diff.RoamArriveDist || v.Tick % PlayerMotor.Ticks(diff.RoamRepickSec, v.TickHz) == 0)
                {
                    // 没有目标时朝集合点附近游走
                    Vec2 c = v.Roam;
                    roam = new Vec2(c.X + rng.Range(-diff.RoamSpread, diff.RoamSpread), c.Z + rng.Range(-diff.RoamSpread, diff.RoamSpread));
                    if (v.Terrain.Shape.Sphere) roam = new Vec2(rng.Range(0f, v.Terrain.Shape.Chart), rng.Range(0f, v.Terrain.Shape.Chart)); // 球壳：整个内壁都可以去
                    else if (v.Terrain.Shape.Shell) roam = new Vec2(v.Terrain.Shape.WrapU(c.X + rng.Range(-diff.ShellRoamSpread, diff.ShellRoamSpread)), diff.ShellRoamEdgeMargin + rng.Range(0f, v.Terrain.Shape.Width - 2f * diff.ShellRoamEdgeMargin));
                }
                move = Toward(v, me.M.Pos, roam, v.Terrain.Shape.Delta(me.M.Pos, roam));
                aim = (float)Math.Atan2(move.Z, move.X);
            }
            Vec2 element;
            if (diff.UseGrowth && v.NearestPickup(entity, diff.PickupSeekRange, out element)) move = Toward(v, me.M.Pos, element, v.Terrain.Shape.Delta(me.M.Pos, element));
            if (diff.EvadeWindupRange > 0f)
            {
                Entity threat;
                int wi = v.NearestWindingHostile(me.M.Pos, diff.EvadeWindupRange);
                if (wi >= 0 && v.TryGet(wi, out threat)) { Vec2 away = me.M.Pos - threat.M.Pos; if (away.LenSq > 1e-6f) move = away.Normalized; }
            }
            if (diff.UseGrowth && v.GrowthOn)
            {
                for (int dim = 0; dim < Rog.Dims; dim++)
                    if (v.Carries(entity, dim) && !(v.MainFull(entity, dim) && v.SecFull(entity, dim))) sink.SubmitUseElement(entity, dim, v.MainFull(entity, dim));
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
            var cmd = InputCmd.From(move, aim, buttons, lunge);
            if (ownPitch) cmd = cmd.WithVertical(0f, pitch, false);
            sink.SubmitInput(entity, cmd, seq++, 0, -1f);
        }

        /// <summary>朝 to 走的方向。delta 是按场地形状算好的位移（直走时用它）；打开了绕路的机器人玩家改问寻路。</summary>
        Vec2 Toward(WorldView v, Vec2 from, Vec2 to, Vec2 delta) { return diff.Pathfind ? v.WalkDir(from, to) : delta.Normalized; }
    }

    /// <summary>指挥层：投放运兵舱并给全体机器人下达集合点。</summary>
    public sealed class BotCommander : IController
    {
        readonly int anchorEntity; // 以哪个己方角色为投放参照
        readonly Vec2 objective;
        public float ThinkSec = 1f;     // 每隔这么久决策一次（占位）
        public float ReorderSec = 15f;  // 每隔这么久给全体机器人重新下一次集合指令（占位）
        public BotCommander(int anchorEntity, Vec2 objective) { this.anchorEntity = anchorEntity; this.objective = objective; }

        public void Think(WorldView v, ICommandSink sink)
        {
            if (v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            Entity a;
            if (v.PodCharges > 0 && v.PodUnitsRemaining > 0 && v.TryGet(anchorEntity, out a) && a.Alive)
                sink.SubmitDeployPod(v.Faction, a.M.Pos, objective);
            if (v.Tick % PlayerMotor.Ticks(ReorderSec, v.TickHz) == 0)
                sink.SubmitRobotOrder(v.Faction, -1, RobotOrderKind.Move, objective, objective, -1);
        }
    }

    /// <summary>
    /// 守堡垒一方的指挥（PvE 的机器人玩家用）：每隔一阵看离堡垒最近的敌人在哪里，把全体机器人调过去（移动指令：途中遇敌即交战，到达后自动寻敌，GDD-06-R012）。
    /// 没有敌人逼近时把机器人收回信标所在的默认位置。
    /// </summary>
    public sealed class FortCommander : IController
    {
        public float ThinkSec = 2f;        // 每隔这么久决策一次（占位）
        public float GuardRange = 80f;     // 敌人离堡垒中心这么近才调兵（占位）
        public float StandOff = 6f;        // 调到离那个敌人这么远的地方，朝堡垒一侧（占位）
        public float MaxSortie = 30f;      // 调兵的地点离围墙最多这么远（占位）：敌人再远也只迎到这里，不把堡垒丢下

        readonly int[] count = new int[4], want = new int[4], have = new int[4];
        readonly Vec2[] nearest = new Vec2[4];
        readonly List<int> robots = new List<int>();

        /// <summary>
        /// 每隔 ThinkSec：看堡垒四面各有多少敌人逼近（GuardRange 以内），按比例把机器人分到各面去迎（每面至少留给有敌人的那一面一台）；
        /// 机器人优先留在自己现在所在的那一面，只有多出来的才调去缺人的一面，免得来回换防。没有敌人逼近时不下令（机器人留在原地或信标处）。
        /// </summary>
        public void Think(WorldView v, ICommandSink sink)
        {
            if (!v.HasFort || v.Tick % PlayerMotor.Ticks(ThinkSec, v.TickHz) != 0) return;
            v.ThreatsBySide(v.FortCentre, GuardRange, count, nearest);
            int threats = count[0] + count[1] + count[2] + count[3];
            if (threats == 0) return;
            robots.Clear();
            for (int e = 0; e < v.EntityCount; e++)
            {
                Entity r;
                if (v.TryGet(e, out r) && r.Alive && r.Kind == EntityKind.Robot && r.Faction == v.Faction) robots.Add(e);
            }
            if (robots.Count == 0) return;
            // 每一面想要多少台：按敌人数的比例，零头给敌人最多的一面
            int given = 0, most = 0;
            for (int k = 0; k < 4; k++) { want[k] = robots.Count * count[k] / threats; given += want[k]; have[k] = 0; if (count[k] > count[most]) most = k; }
            want[most] += robots.Count - given;
            float limit = v.Rules.Pve.Fort.HalfSize + MaxSortie;
            // 第一遍：留在自己这一面、名额还没满的，原地迎敌；第二遍：剩下的调去还缺人的一面
            for (int pass = 0; pass < 2; pass++)
                for (int q = 0; q < robots.Count; q++)
                {
                    if (robots[q] < 0) continue;
                    Entity r; v.TryGet(robots[q], out r);
                    int side = Simulation.SideOf(r.M.Pos - v.FortCentre);
                    if (pass == 1) { side = 0; for (int k = 1; k < 4; k++) if (want[k] - have[k] > want[side] - have[side]) side = k; }
                    else if (have[side] >= want[side]) continue;
                    have[side]++;
                    Vec2 at = nearest[side] + (v.FortCentre - nearest[side]).Normalized * StandOff;
                    Vec2 outward = at - v.FortCentre;
                    if (outward.Len > limit) at = v.FortCentre + outward.Normalized * limit;
                    sink.SubmitRobotOrder(v.Faction, robots[q], RobotOrderKind.Move, at, at, -1);
                    robots[q] = -1;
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
