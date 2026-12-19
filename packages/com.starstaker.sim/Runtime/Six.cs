// 肉鸽 6 级效果（GDD-04-R003 至 R008）。
//
// 结构：一张表（SixEffects），每行是“哪个维度、哪类武器 → 一个效果”；效果只实现它用得着的钩子（打中时、出手时）。
// 通用代码只做两件事：在伤害结算处和出手处，把等级到了 6 的各行挨个调一遍。加一个 6 级效果 = 加一个类、在表里加一行。
// 效果落在别人身上的部分走状态表（Status.cs：缩小、死斗、标靶），落在场上的部分走场上实体（残影是一种实体，行为写在它的 Aspect 里）。
using System;

namespace StarStaker.Sim
{
    /// <summary>6 级效果的数。规则库写明的：60 秒、1/3、4 个、3 秒、25%、10%、10%、3 秒、1%；其余是占位。</summary>
    public sealed class SixRules
    {
        public int Level = 6;
        // 范围 6 级：命中使目标缩小，最低至原体积 1/3，持续 60 秒（R003）
        public float ShrinkSec = 60f, ShrinkMinVolume = 1f / 3f;
        public float ShrinkPerHit = 0.8f;        // 占位：每命中一次体积乘以这么多，直到下限
        // 速度 6 级：移动攻击时生成残影（R004、R005）
        public int ImageMax = 4;
        public float ImageSec = 3f, ImageDamage = 0.25f, ImageShield = 0.1f, ImageDeathCost = 0.1f;
        public float ImageMovingSpeed = 1f;      // 占位：出手时速度超过这么多（或正在突进）算“移动攻击”
        // 近战追踪 6 级“死斗”：双方减速；双方连续 3 秒无有效伤害时解除（R007）
        public float DuelReleaseSec = 3f;
        public float DuelSlow = 0.4f;            // 占位：移速降低这么大比例
        // 远程追踪 6 级“永久标靶”：对被标记目标分裂派生弹道，造成 1% 伤害（R008）
        public float MarkDamage = 0.01f;         // 目标最大护盾的 1%（ROG-04：用户 2026-12-10“1%按目标护盾值算”）：为的是让它没法慢慢回血
    }

    public sealed partial class Simulation
    {
        abstract class SixEffect
        {
            public int Dim; public bool Melee, Ranged; public string Name;
            /// <summary>带着这个效果的玩家用主武器打中了目标（伤害已经结算）。</summary>
            public virtual void Hit(Simulation s, int source, int target, float amount) { }
            /// <summary>带着这个效果的玩家出手了。amount 是这一击的伤害；moving：是不是在移动中出手。</summary>
            public virtual void Fire(Simulation s, int source, WeaponDef w, int weaponId, float amount, bool moving) { }
        }

        sealed class SixShrink : SixEffect
        {
            public override void Hit(Simulation s, int source, int target, float amount)
            {
                var x = s.Rules.Growth.Six;
                s.Afflict(target, StatusKind.Shrunk, s.E[source].Faction, source, false, 0f, 0, x.ShrinkSec);
                ref StatusState st = ref s.Status[(int)StatusKind.Shrunk][target];
                st.Value = Math.Max(x.ShrinkMinVolume, (st.Value <= 0f ? 1f : st.Value) * x.ShrinkPerHit);
                st.UntilTick = s.Tick + s.Ticks(x.ShrinkSec);   // 再次命中：从这一下重新算 60 秒（假设：规则库没写）
            }
        }

        sealed class SixDuel : SixEffect
        {
            public override void Hit(Simulation s, int source, int target, float amount)
            {
                s.Afflict(source, StatusKind.Duel, s.E[target].Faction, target, false, 0f, 0, s.Rules.Growth.Six.DuelReleaseSec);
                s.Afflict(target, StatusKind.Duel, s.E[source].Faction, source, false, 0f, 0, s.Rules.Growth.Six.DuelReleaseSec);
            }
        }

        sealed class SixMark : SixEffect
        {
            public override void Hit(Simulation s, int source, int target, float amount)
            {
                // 对建筑一类的目标不生效（TPL-R129“永久标靶对建筑不生效就行”）：运输船不挂标靶，也就没有按它最大护盾 1% 的派生弹道——
                // 不然拿激光枪照着船，10 秒一艘，船有多少血都一样（V0.27.6 第一百五十节）。堡垒的建筑本来就挂不上（Fire 里只认 Body）
                if (s.Rules.Units[s.E[target].Unit].Structure || s.E[target].Kind == EntityKind.Structure) return;
                s.Afflict(target, StatusKind.Mark, s.E[source].Faction, source, false, 0f, 0, -1f);
            }
            public override void Fire(Simulation s, int source, WeaponDef w, int weaponId, float amount, bool moving)
            {
                if (s.statusActive[(int)StatusKind.Mark] == 0) return;
                var x = s.Rules.Growth.Six;
                var marks = s.Status[(int)StatusKind.Mark];
                var shot = s.Rules.Weapons[MatchRuleSet.WeaponMarkShot];
                int n = 0;
                // 没有上限：被自己打中过的目标有多少个（还在射程里），就派生多少发（ROG-09，用户 2026-12-10：“有多少被命中过的目标就有多少分裂弹道”）
                for (int e = 0; e < s.Count; e++)
                {
                    if (marks[e].UntilTick <= s.Tick || marks[e].Owner != source || !s.Body(e) || s.E[e].M.Room != s.E[source].M.Room) continue;
                    Vec2 to = s.E[e].M.Pos - s.E[source].M.Pos;
                    if (to.LenSq > shot.Range * shot.Range) continue;
                    // 派生弹道：锁定被标记的目标，掩体挡得住（锁定弹道本来如此，R008.3）；它自己不再触发任何 6 级效果（R008.2）
                    s.SpawnProjectile(source, to.Normalized, 0f, shot, MatchRuleSet.WeaponMarkShot, s.MaxShieldOf(e) * x.MarkDamage, 0);
                    ref Projectile p = ref s.Proj[s.ProjCount - 1];
                    p.Lock = e; p.Derived = true;
                    p.DieTick = s.Tick + s.Ticks(s.Rules.LockedShotLifeMul * shot.Range / shot.ProjectileSpeed) + s.Ticks(s.Rules.LockedShotGraceSec);
                    n++;
                }
                if (n > 0) s.SixUsed(source, this, n);
            }
        }

        sealed class SixImages : SixEffect
        {
            public override void Fire(Simulation s, int source, WeaponDef w, int weaponId, float amount, bool moving)
            {
                if (!moving) return;
                var x = s.Rules.Growth.Six;
                int mine = 0;
                for (int k = 0; k < s.ObjectCount; k++) if (s.Objects[k].Kind == SecondaryKind.Afterimage && s.Objects[k].Owner == source) mine++;
                if (mine >= x.ImageMax) return;   // 满额：不再生成（淘汰哪一个规则库列为未核实，pending GDD-04-R006）
                float hp = s.MaxShieldOf(source) * x.ImageShield;
                var o = new FieldObject { Kind = SecondaryKind.Afterimage, Owner = source, Faction = s.E[source].Faction, Room = s.E[source].M.Room, Pos = s.E[source].M.Pos, Facing = s.E[source].M.Facing, BornTick = s.Tick,
                                          DieTick = s.Tick + s.Ticks(x.ImageSec), Hp = hp, MaxHp = hp, Lift = s.Rules.SightHeight /* 打得中的那个球在身体中心的高度 */, Flags = ObjFlags.Hittable | ObjFlags.Uncounted, ArmTick = s.Tick + s.Ticks(w.CooldownSec) };
                s.AddObject(o, Trait.None, false);
                s.SixUsed(source, this, 1);
            }
        }

        /// <summary>残影（速度 6 级）：一种场上实体。没有碰撞；每隔主人的轻击间隔打一次离它最近的敌人，伤害是轻击的 25%；被打掉时主人扣最大护盾的 10%。</summary>
        sealed class AfterimageBase : Aspect
        {
            public override bool Tick(Simulation s, int k)
            {
                if (s.Tick < s.Objects[k].ArmTick) return false;
                int owner = s.Objects[k].Owner;
                if (!s.E[owner].Alive || s.SlotOf[owner] < 0) return false;
                int weaponId = s.Rules.Units[s.E[owner].Unit].Weapon;
                var w = s.Rules.Weapons[weaponId];
                Vec2 at = s.Objects[k].Pos; float y = s.Objects[k].Y;
                float reach = w.ArcGravity > 0f ? w.MobaArcDistance : w.Range;
                int room = s.Objects[k].Room;
                int t = s.NearestHostile(room, at, reach, s.Objects[k].Faction, s.Objects[k].Faction);
                s.Objects[k].ArmTick = s.Tick + s.Ticks(w.CooldownSec);
                if (t < 0 || !s.Terrain.Los(room, at, y + s.Rules.SightHeight, s.E[t].M.Pos, s.E[t].M.Y + s.Rules.SightHeight)) return false;
                float amount = w.Damage * s.Rules.Growth.Six.ImageDamage;
                s.sixMuted = true;   // 残影不继承其他肉鸽效果（R005.3）
                if (w.ProjectileSpeed > 0f)
                {
                    Vec2 h = s.E[t].M.Pos - at; float dy = s.E[t].M.Y - y, l3 = (float)Math.Sqrt(h.LenSq + dy * dy);
                    s.SpawnProjectile(owner, l3 > 1e-4f ? h * (1f / l3) : h, l3 > 1e-4f ? dy / l3 : 0f, w, weaponId, amount, 0);
                    ref Projectile p = ref s.Proj[s.ProjCount - 1];
                    p.Pos = at; p.Y = y + s.Rules.SightHeight; p.Derived = true;
                    if (w.ArcGravity > 0f) { p.Arc = true; p.Blast = w.BlastRadius; p.DieTick = s.Tick + s.Ticks(w.ArcLifeSec); }
                }
                else s.Damage(owner, s.Objects[k].Faction, s.Terrain.Band(y), t, w, amount, 0, 0, -1);
                s.sixMuted = false;
                return false;
            }
            public override void Destroyed(Simulation s, in FieldObject o)
            {
                if (!s.E[o.Owner].Alive) return;
                // 扣本体最大护盾的 10%（R005.5）；不会因此直接死（假设：规则库没写）
                s.E[o.Owner].Shield = Math.Max(1f, s.E[o.Owner].Shield - s.MaxShieldOf(o.Owner) * s.Rules.Growth.Six.ImageDeathCost);
            }
        }

        /// <summary>6 级效果表：维度、武器类别 → 效果。</summary>
        static readonly SixEffect[] SixEffects =
        {
            new SixShrink { Name = "shrink", Dim = Rog.Range, Melee = true, Ranged = true },   // R003
            new SixImages { Name = "images", Dim = Rog.Speed, Melee = true, Ranged = true },   // R004、R005
            new SixDuel   { Name = "duel",   Dim = Rog.Track, Melee = true },                  // R007
            new SixMark   { Name = "mark",   Dim = Rog.Track, Ranged = true },                 // R008
        };
        public static string SixName(int k) { return SixEffects[k].Name; }
        public static int SixCount { get { return SixEffects.Length; } }

        /// <summary>表现记录：SixUses[席位][表里第几行] 触发了几次。</summary>
        public int[][] SixUses;
        bool sixMuted; // 派生出来的攻击（残影的、标靶的派生弹道）结算期间为真：它们不再触发 6 级效果

        void SixUsed(int e, SixEffect fx, int n) { SixUses[SlotOf[e]][Array.IndexOf(SixEffects, fx)] += n; }

        bool SixApplies(SixEffect fx, int source, WeaponDef w)
        {
            if (MainLevel(source, fx.Dim) < Rules.Growth.Six.Level) return false;
            return w.Class == DamageClass.Melee ? fx.Melee : fx.Ranged;
        }

        /// <summary>伤害结算之后：玩家用手上的主武器打中了目标。</summary>
        void SixHit(int source, int target, float amount, WeaponDef w)
        {
            if (sixMuted || w != Rules.Weapons[Rules.Units[E[source].Unit].Weapon]) return;
            for (int k = 0; k < SixEffects.Length; k++)
            {
                if (!SixApplies(SixEffects[k], source, w)) continue;
                int before = statusActiveTotal;
                SixEffects[k].Hit(this, source, target, amount);
                if (statusActiveTotal != before) SixUses[SlotOf[source]][k]++;
            }
        }

        /// <summary>玩家出手之后。</summary>
        void SixFire(int source, in MotorResult res, WeaponDef w, int weaponId, float amount)
        {
            bool moving = res.Lunged > 0f || E[source].M.Vel.LenSq > Rules.Growth.Six.ImageMovingSpeed * Rules.Growth.Six.ImageMovingSpeed;
            for (int k = 0; k < SixEffects.Length; k++)
                if (SixApplies(SixEffects[k], source, w)) SixEffects[k].Fire(this, source, w, weaponId, amount, moving);
        }

        /// <summary>死斗：两人里任何一个造成了有效伤害，两人的计时都重新开始（“双方连续 3 秒无有效伤害时解除”）。</summary>
        void DuelRefresh(int source)
        {
            ref StatusState st = ref Status[(int)StatusKind.Duel][source];
            if (st.UntilTick <= Tick) return;
            int until = Tick + Ticks(Rules.Growth.Six.DuelReleaseSec);
            st.UntilTick = until;
            int other = st.Owner;
            if (other >= 0 && Status[(int)StatusKind.Duel][other].UntilTick > Tick) Status[(int)StatusKind.Duel][other].UntilTick = until;
        }

        /// <summary>
        /// 实体 e 此刻的体型倍数（长度上的）：被缩小时是体积比例的立方根，最小约 0.69；没被缩小是 1。
        /// 缩小的全部作用就是这个：身体变小，所有命中判定（瞄准吸附、弹道、近战）用的身体半径跟着变小，更难打中——
        /// 所以把别人打小是双刃剑（ROG-01：用户 2026-12-10“是玩家把敌人缩小，导致更难命中对方，不用做任何命中率数值调整”）。
        /// </summary>
        public float SizeOf(int e)
        {
            if (Status == null || statusActive[(int)StatusKind.Shrunk] == 0 || !HasStatus(e, StatusKind.Shrunk)) return 1f;
            return (float)Math.Pow(Status[(int)StatusKind.Shrunk][e].Value, 1.0 / 3.0);
        }

        /// <summary>
        /// 这条弹道是不是“双方都看得到”的那种，并且观看者 viewer 属于它的两头之一（开枪的人一方，或它追的那个人一方）。
        /// 永久标靶的派生弹道如此（ROG-06）：双方和双方的友军都看得到这条弹道，靠它互相定位；看到的只是弹道，不是开枪的人和被追的人本身。
        /// </summary>
        public bool TracerShownTo(int p, int viewer)
        {
            if (!Rules.Weapons[Proj[p].Weapon].Tracer || viewer < 0) return false;
            int f = E[viewer].Faction;
            return f == Proj[p].Faction || (Proj[p].Lock >= 0 && f == E[Proj[p].Lock].Faction);
        }

        /// <summary>状态带来的移速倍率（死斗的减速）：玩家的经运动状态里的 Slow 走客户端预测，机器人与怪物在算速度的地方乘上。</summary>
        float StatusSpeedMul(int e) { return Status != null && statusActive[(int)StatusKind.Duel] > 0 && HasEffect(e, StatusEffect.Slow) ? 1f - Rules.Growth.Six.DuelSlow : 1f; }
    }
}
