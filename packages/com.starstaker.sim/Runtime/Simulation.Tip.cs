// 车会翻：模拟里的那一半（STN-R96.2、R103、R104；细节设计第二节第 3、4 条）。坡、台阶在 PlayerMotor.TipCheck（服务器和客户端预测同一段）。
// 这里：被炸、被重击（挨的那一下的硬直就是冲击，CMB-16 爆炸带冲击；沿用硬直那一套，不另起一套冲击数）、被别的载具撞；翻了扣车的耐久。
// 变形以后的车只在被巨大化的首领（有方块体的，ARC-R452）的技能击中、被别的载具撞时翻（STN-R103）。
using System;

namespace StarStaker.Sim
{
    public sealed partial class Simulation
    {
        /// <summary>开着蓝图搭的载具、这一下能翻的那个人；否则 null。</summary>
        UnitDef TippableCar(int e)
        {
            if (e < 0 || !E[e].Alive || E[e].Kind != EntityKind.Player) return null;
            var def = Rules.Units[E[e].Unit];
            return def.Vehicle != null && def.Lays != null && E[e].M.FlipLeft == 0 ? def : null;
        }

        /// <summary>挨了一下带冲击的（Stagger 的入口调）：硬直秒数 × ImpactPerStaggerSec ÷ 车重，大过被推那个方向的倾翻余量就往那边翻。</summary>
        public void TipByImpact(int source, int target, float staggerSec)
        {
            var def = TippableCar(target);
            if (def == null || staggerSec <= 0f) return;
            bool giant = source >= 0 && Rules.Units[E[source].Unit].Body != null;   // 巨大化以后的首领（有方块体）
            if (def.Form == 1 && !giant) return;                                     // 变形以后：只有巨大化首领的技能打得翻（STN-R103）
            Vec2 push = source >= 0 ? E[target].M.Pos - E[source].M.Pos : new Vec2(0f, 0f);
            if (push.LenSq < 1e-6f) push = VehicleLays.World(E[target].M.Facing, 2);   // 不知道从哪来的：往后推
            TipIfOver(target, def, VehicleLays.DirOf(E[target].M.Facing, push), staggerSec * Rules.Vehicles.ImpactPerStaggerSec / Math.Max(MinMass, def.Mass));
        }

        /// <summary>
        /// 被别的载具撞（每个 tick 在玩家走完之后查）：敌对的两辆车刚碰上（这一步之前还没挨着）、迎面的相对车速不低于 RamMinSpeed：
        /// 各自按“相对车速 × 对方车重 × RamPerSpeed ÷ 自己车重”往离开对方的方向比倾翻余量。变形以后的也算（STN-R103）。
        /// 友军的车互相穿过（PVE-47），不算撞。
        /// </summary>
        void CheckRams()
        {
            var vr = Rules.Vehicles;
            for (int i = 0; i < Count; i++)
            {
                var di = TippableCar(i);
                if (di == null) continue;
                for (int j = i + 1; j < Count; j++)
                {
                    var dj = TippableCar(j);
                    if (dj == null || E[j].M.Room != E[i].M.Room || !Rules.IsHostile(E[i].Faction, E[j].Faction)) continue;
                    Vec2 d = E[j].M.Pos - E[i].M.Pos; float reach = di.Radius + dj.Radius, dist = d.Len;
                    if (dist >= reach || dist < 1e-4f) continue;
                    Vec2 was = (E[j].M.Pos - E[j].M.Vel * Dt) - (E[i].M.Pos - E[i].M.Vel * Dt);
                    if (was.Len < reach) continue;                                          // 早就挨着了：不是这一下撞的
                    Vec2 n = d * (1f / dist);
                    float closing = Vec2.Dot(E[i].M.Vel - E[j].M.Vel, n);
                    if (closing < vr.RamMinSpeed) continue;
                    float hitI = closing * dj.Mass * vr.RamPerSpeed / Math.Max(MinMass, di.Mass), hitJ = closing * di.Mass * vr.RamPerSpeed / Math.Max(MinMass, dj.Mass);
                    TipIfOver(i, di, VehicleLays.DirOf(E[i].M.Facing, n * -1f), hitI);
                    TipIfOver(j, dj, VehicleLays.DirOf(E[j].M.Facing, n), hitJ);
                }
            }
        }
        const float MinMass = 0.1f;   // 车重的下限（吨）：不除以 0

        /// <summary>
        /// 下车推一把（STN-R96.3“下车推一把”、细节设计第二节第 5 条、STN-R99.2“需要推两下，微微惩罚玩家乱开车”）：人在车外，站在翻倒的车旁边
        /// （车身外沿 PushReach 米以内），按住“推一把”（变形键那一位：人在车外时它没有别的用处）PushSec 秒，车往离正着更近的那边翻一次——
        /// 侧倒、车头车尾着地推一下就正；四脚朝天先推到侧倒，再推一下才正。往哪边翻：能翻正的几个方向里，最顺着人推的方向（人到车）的那一个。
        /// 推完一下要再按住一会儿才推下一下。
        /// </summary>
        void StepPush(int i, int q)
        {
            if (pushTicks == null || pushTicks.Length != SlotEntity.Length) pushTicks = new int[SlotEntity.Length];
            if ((LastInput[q].Buttons & InputCmd.Transform) == 0) { pushTicks[q] = 0; return; }
            int car = LyingCarNear(i);
            if (car < 0) { pushTicks[q] = 0; return; }
            if (++pushTicks[q] < Math.Max(1, Ticks(Rules.Vehicles.PushSec))) return;
            pushTicks[q] = 0;
            Vec2 push = E[car].M.Pos - E[i].M.Pos;
            int best = -1; float bestAlong = float.MinValue; int bestRank = PlayerMotor.Rank(E[car].M.Lay);
            for (int d = 0; d < 4; d++)
            {
                int rank = PlayerMotor.Rank(VehicleLays.Next(E[car].M.Lay, d));
                float along = Vec2.Dot(VehicleLays.World(E[car].M.Facing, d), push);
                if (rank < bestRank || (best >= 0 && rank == bestRank && along > bestAlong)) { best = d; bestRank = rank; bestAlong = along; }
            }
            if (best < 0) return;
            E[car].M.Lay = VehicleLays.Next(E[car].M.Lay, best);   // 客户端看倒向变了就补间翻过去（快照里带倒向）
        }
        int[] pushTicks;

        /// <summary>人 i 旁边（车身外沿 PushReach 米以内、同一个房间、高度差不大）翻倒着停着的车；没有返回 -1。</summary>
        public int LyingCarNear(int i)
        {
            int best = -1; float bestD = float.MaxValue;
            for (int c = 0; c < Count; c++)
            {
                if (!E[c].IsCar || !E[c].Alive || E[c].M.Lay == Lay.Upright || E[c].M.Room != E[i].M.Room || Math.Abs(E[c].M.Y - E[i].M.Y) > Rules.BodyHeight) continue;
                float reach = Rules.Units[E[c].Unit].Radius + Rules.Vehicles.PushReach, d = (E[c].M.Pos - E[i].M.Pos).LenSq;
                if (d <= reach * reach && d < bestD) { bestD = d; best = c; }
            }
            return best;
        }

        void TipIfOver(int e, UnitDef def, int dir, float hit)
        {
            if (hit <= def.Lays[(int)E[e].M.Lay].Margin[dir]) return;
            PlayerMotor.Tip(ref E[e].M, dir, Rules);
            Tipped(e);
        }

        /// <summary>车翻了一次：掉最大耐久的 FlipDamage（车里的人不受伤，STN-R100 第 4 条；耐久就是开车的人的护盾）。坡、台阶翻的由 PlayerMotor 报上来，也走这里。</summary>
        void Tipped(int e) { if (E[e].Alive) FallDamage(e, MaxShieldOf(e) * Rules.Vehicles.FlipDamage); }
    }
}
