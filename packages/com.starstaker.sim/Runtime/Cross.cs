using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>五种主武器，按规则库 GDD-02-R009 至 R028 的次序。特性项链上的编号 = 宿主 × 4 + 供体在“其余四种”里的次序。</summary>
    public enum MainWeapon : byte { Sword = 0, Hammer = 1, Rifle = 2, Laser = 3, Grenade = 4, None = 255 }

    /// <summary>
    /// 交叉特性的数（GDD-02-R009 至 R028）。规则库写明的只有：5 秒、翻倍、0.5 秒、25%；其余全部是占位，名字都在这里。
    /// </summary>
    public sealed class CrossRules
    {
        // ---- 步枪的特性：闪避后一段时间伤害提高（R010、R014、R023、R027）：时长与倍率就是电磁步枪自己的（WeaponDef.DodgeBuffSec、DodgeBuffMul）----
        // ---- 激光的特性：连续命中同一目标增伤，换目标重置（R011、R015、R019、R028）----
        public float RampPerHit = 0.08f;      // 占位：每连续命中一次多这么多
        public float RampMax = 0.6f;          // 占位：最多多这么多
        public float RampHoldSec = 3f;        // 占位：这么久没再打中它，重置
        // ---- 剑的特性：闪避快速冷却（R013、R017、R021、R025）。压到多短用单手剑自己的 FinisherDodgeCdSec ----
        public float HighArcFor = 0.5f;       // 占位：榴弹的高抛加成到这个比例以上才算“高角度抛射”（R025）
        // ---- 锤的特性：冲击硬直（R009、R018、R022、R026）。硬直时长用双手锤自己的 StaggerSec ----
        public float FocusStaggerEverySec = 0.5f; // R022：最大聚焦期间每 0.5 秒一次
        public float LowStaggerSec = 0.2f;        // 占位：“最低等级冲击”的硬直时长
        public float BlastRadiusMul = 1.5f;       // 占位：R026 榴弹爆炸冲击范围扩大到这么多倍
        // ---- 榴弹的特性：爆炸（R012、R016、R020、R024）----
        public float SwordBlastDelaySec = 0.5f;   // R012：终结技命中后 0.5 秒
        public float SwordBlastPerLayer = 0.2f;   // 占位：每层势能，爆炸伤害是那一击的这么大比例
        public float SwordBlastRadius = 1.5f, SwordBlastRadiusPerLayer = 0.8f; // 占位
        public float HammerBlastMin = 0.2f, HammerBlastMax = 0.6f;            // 占位：蓄力从不蓄到蓄满，冲击伤害是那一击的这么大比例
        public float HammerBlastRadiusMin = 1.5f, HammerBlastRadiusMax = 4f;  // 占位
        public float FlightBonusMax = 0.25f;      // R020：飞行时间越长伤害越高，上限 25%；飞满射程时到顶
        public float LaserBlastPerFocusSec = 12f; // 占位：每聚焦 1 秒，失焦时的爆炸伤害多这么多
        public float LaserBlastCapSec = 3f;       // 占位：按最多这么久的聚焦算（“有上限”）
        public float LaserBlastRadius = 1.5f, LaserBlastRadiusPerSec = 0.6f;  // 占位
        /// <summary>交叉特性的爆炸用的武器条目（伤害类别、冲击硬直）；不在武器表里，只在这里用。</summary>
        public WeaponDef Blast = new WeaponDef { Name = "cross-blast", Class = DamageClass.Ranged, StaggerSec = 0.4f };

        /// <summary>规则库的编号（9 至 28）减 9：哪种武器上移植了哪种武器的特性。</summary>
        public static void Decode(int trait, out MainWeapon host, out MainWeapon donor)
        {
            host = donor = MainWeapon.None;
            if (trait < 0 || trait >= 20) return;
            host = (MainWeapon)(trait / 4);
            int k = trait % 4;
            donor = (MainWeapon)(k >= (int)host ? k + 1 : k);
        }

        public static MainWeapon OfUnit(int unit)
        {
            switch (unit)
            {
                case MatchRuleSet.UnitSword: return MainWeapon.Sword;
                case MatchRuleSet.UnitHammer: return MainWeapon.Hammer;
                case MatchRuleSet.UnitRifle: return MainWeapon.Rifle;
                case MatchRuleSet.UnitLaser: return MainWeapon.Laser;
                case MatchRuleSet.UnitGrenade: return MainWeapon.Grenade;
                default: return MainWeapon.None;
            }
        }
    }

    public sealed partial class Simulation
    {
        /// <summary>每个席位：项链上的交叉特性编号（-1 没有）与它此刻生效的供体（手上的主武器正是宿主才生效）。</summary>
        public int[] CrossTrait; public MainWeapon[] CrossDonor;
        int[] rampTarget, rampStacks, rampTick, focusStagTick;
        bool[] focusMaxed;
        /// <summary>表现记录（数据收集用）：触发了几次、因此多造成了多少伤害。</summary>
        public int[] CrossUses; public float[] CrossDealt;
        struct LateBlast { public int Tick, Owner, Target; public float Amount, Radius; }
        readonly List<LateBlast> lateBlasts = new List<LateBlast>();
        bool tallyOn; float dmgTally; // 开着的时候，伤害管线把扣掉的护盾累加进来（量一次爆炸实际造成了多少）

        void InitCross(int slots)
        {
            CrossTrait = new int[slots]; CrossDonor = new MainWeapon[slots];
            rampTarget = new int[slots]; rampStacks = new int[slots]; rampTick = new int[slots]; focusStagTick = new int[slots];
            focusMaxed = new bool[slots]; CrossUses = new int[slots]; CrossDealt = new float[slots];
            for (int q = 0; q < slots; q++) { CrossTrait[q] = -1; CrossDonor[q] = MainWeapon.None; rampTarget[q] = -1; }
        }

        /// <summary>换装或换主武器之后：按项链与手上的武器重新定生效的供体。</summary>
        void SetCross(int player, int trait)
        {
            int q = SlotOf[player];
            CrossTrait[q] = trait;
            MainWeapon host, donor;
            CrossRules.Decode(trait, out host, out donor);
            CrossDonor[q] = host != MainWeapon.None && host == CrossRules.OfUnit(E[player].Unit) ? donor : MainWeapon.None;
            E[player].DodgeBuffUntil = 0; rampTarget[q] = -1; rampStacks[q] = 0; focusMaxed[q] = false;
        }

        /// <summary>测试与工具用：给这名玩家手上的主武器移植 donor 的特性（等于戴上对应的特性项链；donor 就是手上这种或 None 则摘掉）。</summary>
        public void GiveCross(int player, MainWeapon donor)
        {
            var host = CrossRules.OfUnit(E[player].Unit);
            if (RogMain == null || SlotOf[player] < 0) throw new InvalidOperationException("GiveCross needs a player in a match with the growth line on");
            if (host == MainWeapon.None || donor == MainWeapon.None || donor == host) { SetCross(player, -1); return; }
            SetCross(player, (int)host * 4 + ((int)donor > (int)host ? (int)donor - 1 : (int)donor));
        }

        /// <summary>这名玩家闪避后的增伤按哪把武器的数算：手上的武器自己有（电磁步枪）就是它；移植了步枪的特性就是电磁步枪；都不是返回 null。</summary>
        WeaponDef DodgeBuffSource(int i, WeaponDef w)
        {
            if (w.DodgeBuffSec > 0f) return w;
            return DonorOf(i) == MainWeapon.Rifle ? Rules.Weapons[MatchRuleSet.WeaponRifle] : null;
        }

        MainWeapon DonorOf(int e) { int q = e >= 0 ? SlotOf[e] : -1; return RogMain == null || q < 0 ? MainWeapon.None : CrossDonor[q]; }

        void CrossUsed(int e, float extra) { int q = SlotOf[e]; CrossUses[q]++; CrossDealt[q] += extra; }

        /// <summary>剑的特性：把闪避剩余的冷却压到单手剑终结技的那个数。</summary>
        void QuickDodge(int i)
        {
            int cd = Ticks(Rules.Weapons[MatchRuleSet.WeaponSword].FinisherDodgeCdSec);
            if (E[i].M.DodgeCd > cd) E[i].M.DodgeCd = (byte)cd;
            CrossUsed(i, 0f);
        }

        /// <summary>这名玩家这一 tick 走完了运动：闪避起步的那一刻开始“闪避后伤害翻倍”；激光松开了键则算失焦。</summary>
        void CrossAfterMotor(int i, in MotorResult res, WeaponDef w)
        {
            var donor = DonorOf(i);
            if (donor == MainWeapon.None) return;
            if (w.Hitscan && E[i].FocusTicks > 0 && Tick > E[i].BeamUntilTick) { CrossFocusLost(i, w); E[i].FocusTicks = 0; }
        }

        /// <summary>出手那一刻的伤害倍率与触发（StepPlayer 里算好 amount 之后调用）。返回这一击是否带冲击硬直（锤的特性）。</summary>
        bool CrossOnFire(int i, in MotorResult res, WeaponDef w, ref float amount)
        {
            var donor = DonorOf(i);
            if (donor == MainWeapon.None) return false;
            bool overheated = res.FiredHeavy && res.Overheated;
            if (donor == MainWeapon.Sword && ((w.Momentum && res.Finisher > 0) || overheated)) QuickDodge(i); // R013、R017
            if (donor == MainWeapon.Hammer && w.Momentum && res.Finisher > 0) return true;                    // R009
            return false;
        }

        /// <summary>这一击造成硬直时用多长：武器自己有就用自己的，没有（剑、步枪移植了锤的特性）用双手锤的。</summary>
        float StaggerSecFor(WeaponDef w) { return w.StaggerSec > 0f ? w.StaggerSec : Rules.Weapons[MatchRuleSet.WeaponHammer].StaggerSec; }

        /// <summary>近战打中了（当场的或突进结束时的）：榴弹的特性在这里起爆。layers：终结技消耗的势能层数；charge：重击的蓄力程度（不是蓄力重击为负）。</summary>
        void CrossMeleeHit(int i, int target, float amount, int layers, float charge)
        {
            if (DonorOf(i) != MainWeapon.Grenade) return;
            var x = Rules.Cross;
            if (layers > 0 && CrossRules.OfUnit(E[i].Unit) == MainWeapon.Sword)
                lateBlasts.Add(new LateBlast { Tick = Tick + Ticks(x.SwordBlastDelaySec), Owner = i, Target = target, Amount = amount * x.SwordBlastPerLayer * layers, Radius = x.SwordBlastRadius + x.SwordBlastRadiusPerLayer * layers });
            else if (charge >= 0f && CrossRules.OfUnit(E[i].Unit) == MainWeapon.Hammer)
                CrossBlast(i, E[target].M.Pos, E[target].M.Y + Rules.SightHeight, amount * (x.HammerBlastMin + (x.HammerBlastMax - x.HammerBlastMin) * charge), x.HammerBlastRadiusMin + (x.HammerBlastRadiusMax - x.HammerBlastRadiusMin) * charge);
        }

        void CrossBlast(int owner, Vec2 at, float y, float amount, float radius)
        {
            tallyOn = true; dmgTally = 0f;
            BlastAt(owner, E[owner].Faction, BandOf(owner), Rules.Cross.Blast, amount, radius, 0, 0, at, y);
            tallyOn = false;
            CrossUsed(owner, dmgTally);
        }

        /// <summary>每 tick：到点的延迟爆炸（R012）。</summary>
        void StepCross()
        {
            for (int k = lateBlasts.Count - 1; k >= 0; k--)
            {
                var b = lateBlasts[k];
                if (Tick < b.Tick) continue;
                lateBlasts.RemoveAt(k);
                if (!E[b.Owner].Alive || SlotOf[b.Owner] < 0) continue;
                if (E[b.Target].Alive && E[b.Target].Deployed) CrossBlast(b.Owner, E[b.Target].M.Pos, E[b.Target].M.Y + Rules.SightHeight, b.Amount, b.Radius);
            }
        }

        /// <summary>伤害管线算完之后、扣盾之前：激光的特性（连续命中同一目标增伤）。只算手上主武器的伤害。</summary>
        float CrossRamp(int source, int target, float amount, WeaponDef w)
        {
            if (DonorOf(source) != MainWeapon.Laser || w != Rules.Weapons[Rules.Units[E[source].Unit].Weapon]) return amount;
            int q = SlotOf[source];
            var x = Rules.Cross;
            if (rampTarget[q] != target || Tick - rampTick[q] > Ticks(x.RampHoldSec)) { rampTarget[q] = target; rampStacks[q] = 0; }
            float mul = Math.Min(x.RampMax, x.RampPerHit * rampStacks[q]);
            rampStacks[q]++; rampTick[q] = Tick;
            if (mul > 0f) { CrossUses[q]++; CrossDealt[q] += amount * mul; }
            return amount * (1f + mul);
        }

        /// <summary>激光照中目标、聚焦时间加上去之后：到最大聚焦时剑的特性触发一次（R021），锤的特性每 0.5 秒给一次最低等级的冲击（R022）。</summary>
        void CrossFocus(int i, int target, WeaponDef w)
        {
            var donor = DonorOf(i);
            if (donor != MainWeapon.Sword && donor != MainWeapon.Hammer) return;
            int q = SlotOf[i];
            bool max = w.FocusSec > 0f && E[i].FocusTicks >= w.FocusSec * Rules.TickHz;
            if (!max) { focusMaxed[q] = false; return; }
            if (donor == MainWeapon.Sword) { if (!focusMaxed[q]) QuickDodge(i); }
            else if (!focusMaxed[q] || Tick >= focusStagTick[q])
            {
                focusStagTick[q] = Tick + Ticks(Rules.Cross.FocusStaggerEverySec);
                Stagger(i, target, Rules.Cross.LowStaggerSec); CrossUsed(i, 0f);
            }
            focusMaxed[q] = true;
        }

        /// <summary>激光失焦（换目标、没照到、被闪避、松开键）：榴弹的特性在原来的目标身上爆炸（R024），聚焦越久越大，有上限。在聚焦时间清零之前调用。</summary>
        void CrossFocusLost(int i, WeaponDef w)
        {
            int q = SlotOf[i];
            if (q >= 0) focusMaxed[q] = false;
            if (DonorOf(i) != MainWeapon.Grenade || E[i].FocusTicks <= 0) return;
            int t = E[i].FocusTarget;
            if (t < 0 || !E[t].Alive || !E[t].Deployed) return;
            var x = Rules.Cross;
            float sec = Math.Min(x.LaserBlastCapSec, E[i].FocusTicks / (float)Rules.TickHz);
            CrossBlast(i, E[t].M.Pos, E[t].M.Y + Rules.SightHeight, x.LaserBlastPerFocusSec * sec, x.LaserBlastRadius + x.LaserBlastRadiusPerSec * sec);
        }

        /// <summary>远程弹道出膛之后：步枪移植的特性记在弹道上（过热重击带冲击 R018；飞得越久越痛 R020）；榴弹移植锤的特性扩大爆炸范围（R026）、移植剑的特性记下是不是高抛（R025）。</summary>
        void CrossOnProjectile(int i, in MotorResult res, WeaponDef w, float highArc)
        {
            var donor = DonorOf(i);
            if (donor == MainWeapon.None) return;
            ref Projectile p = ref Proj[ProjCount - 1];
            if (w.ArcGravity > 0f)
            {
                if (donor == MainWeapon.Hammer) { p.Blast *= Rules.Cross.BlastRadiusMul; CrossUsed(i, 0f); }
                if (donor == MainWeapon.Sword && highArc >= Rules.Cross.HighArcFor) p.QuickDodge = true;
                return;
            }
            if (donor == MainWeapon.Hammer && res.FiredHeavy && res.Overheated) p.StaggerSec = StaggerSecFor(w);
            if (donor == MainWeapon.Grenade) { p.BornTick = Tick; p.FlightFull = w.Range / w.ProjectileSpeed; }
        }

        /// <summary>直射弹道打中身体：唯一的结算入口（原来两处各写一遍）。</summary>
        void ProjectileHit(int p, int target, int part)
        {
            int owner = Proj[p].Owner;
            float amount = Proj[p].Damage;
            bool muted = sixMuted; sixMuted = muted || Proj[p].Derived;
            if (Proj[p].FlightFull > 0f)
            {
                float extra = amount * Rules.Cross.FlightBonusMax * Math.Min(1f, (Tick - Proj[p].BornTick) * Dt / Proj[p].FlightFull);
                amount += extra;
                if (SlotOf[owner] >= 0) CrossUsed(owner, extra);
            }
            // 爆头（EQP-48）：锁定的弹道看出手时瞄的是不是头；没锁定的看它打中时的高度。只算玩家打出的、没有部位的目标
            if (CanHeadshot(owner, target) && (Proj[p].Lock >= 0 ? Proj[p].Head : InHead(target, Proj[p].Y))) { amount *= Rules.HeadshotMul; E[owner].Headshots++; }
            Damage(owner, Proj[p].Faction, Proj[p].Band, target, Rules.Weapons[Proj[p].Weapon], amount, Proj[p].ShotSeq, Proj[p].Id, part);
            sixMuted = muted;
            if (lastDamageHit && Proj[p].StaggerSec > 0f) { Stagger(owner, target, Proj[p].StaggerSec); if (SlotOf[owner] >= 0) CrossUsed(owner, 0f); }
        }
    }
}
