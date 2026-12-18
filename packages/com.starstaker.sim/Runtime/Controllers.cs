// AI 作为“虚拟玩家”（TDD-05 A6）：只通过 WorldView 感知（受视野限制），只通过 ICommandSink 行动。
// 三层：指挥（BotCommander）、小队（预留接口）、个体（BotIndividual）。难度参数是数据。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{

    public interface IController { void Think(WorldView view, ICommandSink sink); }

    /// <summary>小队层预留：把若干个体编组并分配目标。P0b 不实现。</summary>
    public interface ISquadPlanner { void Plan(WorldView view, ICommandSink sink); }

    /// <summary>机器人玩家的打法参数。全部是占位数据；逻辑里不写数字。</summary>
    public sealed class BotDifficulty
    {
        public object Clone() { return MemberwiseClone(); }
        // ---- 产区 PvP（第九十五节；数值都是占位）：进攻方有人拆外墙、有人护船；守方守墙，看准了出去打船 ----
        public int ZoneShipGuardEvery = 2;        // 进攻方：每这么多名代打里有一名守在船边（按本方第几个席位分；只有一个人时不守）。0：没有人守船
        public float ZoneGuardLeash = 30f;        // 守船的不追离船这么远以外的目标
        public int ZoneRaidEvery = 2;             // 守方：每这么多名代打里有一名“看准了”就出去打船。0：没有人出去
        public float ZoneRaidQuietSec = 20f;      // “看准了”：外墙这么久没挨打
        public float ZoneWallAlarmSec = 10f;      // 外墙这么久以内挨过打：守方没有目标时往挨打的地方去
        public bool ZoneObjectiveOnly;            // 专打目标（外墙、船）：对方的玩家离到 ZoneSelfDefence 以内才还手（对手档案“偷家”）
        public float ZoneSelfDefence = 10f;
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
            float leash = v.LeashFor(entity, diff);
            if (leash > 0f && target >= 0 && v.TryGet(target, out leashed) && (leashed.M.Pos - v.RoamFor(entity, diff)).LenSq > leash * leash) target = -1; // 太远的不追：回去守着
            // 专打目标的（偷家）：对方的玩家离得远就不理，接着去打外墙、打船
            if (diff.ZoneObjectiveOnly && target >= 0 && v.TryGet(target, out leashed) && leashed.Kind == EntityKind.Player && (leashed.M.Pos - me.M.Pos).LenSq > diff.ZoneSelfDefence * diff.ZoneSelfDefence) target = -1;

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
                    v.PartCentre(target, pick, out centre, out centreY);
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
            else if (!v.GuardsShip(entity, diff) && FortAssault(v, me, room, shape, w, ref move, ref aim, ref buttons, ref pitch, ref ownPitch)) target = -1;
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
                if (wi >= 0 && v.TryGet(wi, out threat))
                {
                    Vec2 away = me.M.Pos - threat.M.Pos; if (away.LenSq > 1e-6f) move = away.Normalized;
                    if (v.Rules.Units[threat.Unit].Body != null) buttons |= InputCmd.Dodge;   // 首领的招：用闪避躲（ARC-R506“躲招就是闪避”，现有的闪避，没有另加动作）
                }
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
            // 在指挥室里（刚出生、刚复活，ARC-R350）：先从大门走出去，别的都放下
            int indoors = v.Terrain.FortRoomAt(room, me.M.Pos, me.M.Y);   // 在哪一间设施的室内：先从它的大门走出去
            if (indoors >= 0) { move = (v.Terrain.FortRooms[indoors].DoorOut - me.M.Pos).Normalized; buttons = 0; lunge = 0f; vert = 0f; ownPitch = false; }
            // 站在浮着的己方堡垒上（出生、复活都在上面的指挥室里）：走到边上会被拦住（ARC-R422），所以去最近一处光柱上面那一头站着，下到地面再说（ARC-R400）
            Vec2 wayDown;
            if (indoors < 0 && v.WayDownFromAirFort(entity, out wayDown)) { Vec2 d = wayDown - me.M.Pos; move = d.LenSq > 0.04f ? d.Normalized : new Vec2(0f, 0f); lunge = 0f; vert = 0f; buttons = (byte)(buttons & ~(InputCmd.Jump | InputCmd.Dodge)); }
            // 首领读条变身时停手（ARC-R501）：代打队友打断不了读条，由真人决定要不要打断
            if (v.Growing(target)) { buttons = (byte)(buttons & ~(InputCmd.Light | InputCmd.Heavy | InputCmd.Secondary)); lunge = 0f; }
            var cmd = InputCmd.From(move, aim, buttons, lunge);
            if (ownPitch) cmd = cmd.WithVertical(0f, pitch, false);
            else if (vert != 0f) cmd = cmd.WithVertical(vert, 0f, true);
            sink.SubmitInput(entity, cmd, seq++, 0, -1f);
        }

        /// <summary>
        /// 没有敌人可打时去拿下对方的堡垒（WorldView.NativeObjective）：有土著堡垒的占领局里是土著的建筑，产区 PvP 的进攻方是守方的外墙（守船的那一名不去）。有入口的走到入口上站着（站满就渗透）；
        /// 没有入口的（指挥室只能打毁）走到够得着、中间没有别的建筑挡着的地方朝它出手——什么武器都拆得了建筑（TPL-R71；子弹、近战、激光同一条 Simulation.HitFortAlong）。
        /// 做了返回 true。
        /// </summary>
        bool FortAssault(WorldView v, Entity me, int room, ArenaShape shape, WeaponDef w, ref Vec2 move, ref float aim, ref byte buttons, ref float pitch, ref bool ownPitch)
        {
            bool entrance; Vec2 stand; int b;
            if (!v.NativeObjective(me.M.Pos, out entrance, out stand, out b)) return false;
            Vec2 to = shape.Delta(me.M.Pos, stand);
            if (entrance) { move = to.LenSq > 0.25f ? Toward(v, room, me.M.Pos, stand, to) : new Vec2(0f, 0f); return true; }
            Vec3 min, max;
            if (v.ObjectiveBox(b, stand, out min, out max))
            {
                // 朝一块墙体出手：瞄它离自己最近的那一处（一长条墙的中心可能在射程之外），不是中心
                stand = new Vec2(Math.Max(min.X + 0.3f, Math.Min(max.X - 0.3f, me.M.Pos.X)), Math.Max(min.Z + 0.3f, Math.Min(max.Z - 0.3f, me.M.Pos.Z)));
                to = shape.Delta(me.M.Pos, stand);
            }
            float eye = me.M.Y + v.Rules.SightHeight, mid = (min.Y + max.Y) * 0.5f;
            float ex = Math.Max(0f, Math.Max(min.X - me.M.Pos.X, me.M.Pos.X - max.X)), ez = Math.Max(0f, Math.Max(min.Z - me.M.Pos.Z, me.M.Pos.Z - max.Z));
            float edge = (float)Math.Sqrt(ex * ex + ez * ez);
            bool blocked = v.Terrain.FortBuildingHit(me.M.Pos, eye, stand, mid) != b;   // 先碰到的是别的建筑：打出去落在那一栋上，再走近
            if (edge > w.Range * diff.ApproachRangeFraction || blocked) { move = Toward(v, room, me.M.Pos, stand, to); return true; }
            aim = (float)Math.Atan2(to.Z, to.X);
            pitch = (float)Math.Atan2(mid - eye, Math.Max(0.5f, to.Len)); ownPitch = true;
            buttons |= InputCmd.Light;
            return true;
        }

        /// <summary>
        /// 朝 to 走的方向。delta 是按场地形状算好的位移（直走时用它）；打开了绕路的机器人玩家改问寻路。
        /// 要去的地方本身走不了（对手站在深水边上、陡坡上，寻路没有那一格）时，改去离它最近的一格能走的地。
        /// </summary>
        Vec2 Toward(WorldView v, int room, Vec2 from, Vec2 to, Vec2 delta) { return diff.Pathfind ? v.WalkDir(room, from, v.NearestWalkable(to)) : delta.Normalized; }
    }

}
