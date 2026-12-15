using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>肉鸽 6 级效果（GDD-04-R003 至 R008）。</summary>
    public sealed partial class GrowthTests
    {
        Simulation AtSix(int unit, int dim, out Log log, out int p, out MatchRuleSet r)
        {
            r = WithSet(SecondaryKind.Smoke, 0, 0);
            var s = Start(r, out log, out p, unit);
            Put(s, p, s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);
            s.RogMain[s.SlotOf[p]][dim] = 6;
            return s;
        }

        [Fact]
        public void RangeSixShrinksWhatItHitsDownToAThirdForSixtySeconds()
        {
            Log log; int p; MatchRuleSet r;
            var s = AtSix(Rifle, Rog.Range, out log, out p, out r);
            int t = Native(s, p, Elite, 6f); s.E[t].Shield = 1e7f;
            Strike(s, log, p, t);
            Assert.True(s.HasStatus(t, StatusKind.Shrunk));
            Assert.InRange(s.Status[(int)StatusKind.Shrunk][t].Value, r.Growth.Six.ShrinkPerHit - 0.001f, r.Growth.Six.ShrinkPerHit + 0.001f);
            for (int k = 0; k < 8; k++) Strike(s, log, p, t);
            Assert.InRange(s.Status[(int)StatusKind.Shrunk][t].Value, 1f / 3f - 0.001f, 1f / 3f + 0.001f);   // 最低至原体积 1/3
            Wait(s, p, r.Growth.Six.ShrinkSec - 2.0); Assert.True(s.HasStatus(t, StatusKind.Shrunk));
            Wait(s, p, 3.0); Assert.False(s.HasStatus(t, StatusKind.Shrunk));
            Assert.True(s.SixUses[s.SlotOf[p]][0] >= 1);
        }

        [Fact]
        public void AShrunkTargetIsSimplySmallerSoShotsThatWouldHaveClippedItNowMiss()
        {
            // ROG-01（用户 2026-12-10）：“是玩家把敌人缩小，导致更难命中对方，不用做任何命中率数值调整”——缩小只改身体的大小，命中判定跟着变
            Log log; int p; MatchRuleSet r;
            var s = AtSix(Rifle, Rog.Range, out log, out p, out r);
            int t = Native(s, p, Elite, 6f); s.E[t].Shield = 1e7f;
            Assert.Equal(1f, s.SizeOf(t));
            for (int k = 0; k < 9; k++) Strike(s, log, p, t);
            float small = (float)Math.Pow(1.0 / 3.0, 1.0 / 3.0);
            Assert.InRange(s.SizeOf(t), small - 0.001f, small + 0.001f);                              // 体积 1/3 → 长度约 0.69
            // 一条从它身边擦过的线：离中心 0.85 个身体半径。原来的大小打得中，缩小之后打不中
            var def = r.Units[Elite]; Vec2 c = s.E[t].M.Pos; float y = s.E[t].M.Y + r.SightHeight, off = def.Radius * 0.85f;
            Vec2 a = new Vec2(c.X - 5f, c.Z + off), b = new Vec2(c.X + 5f, c.Z + off);
            float at; int part;
            Assert.True(HitGeometry.SegmentUnit(r, s.Terrain.ShapeOf(0), a, b, y, def, 1f, null, c, s.E[t].M.Y, 0f, out at, out part));
            Assert.False(HitGeometry.SegmentUnit(r, s.Terrain.ShapeOf(0), a, b, y, def, s.SizeOf(t), null, c, s.E[t].M.Y, 0f, out at, out part));
        }

        [Fact]
        public void SpeedSixLeavesAfterimagesThatFightAndCostTheirOwnerShieldWhenKilled()
        {
            Log log; int p; MatchRuleSet r;
            var s = AtSix(Rifle, Rog.Speed, out log, out p, out r);
            var x = r.Growth.Six;
            int t = Native(s, p, Elite, 8f); s.E[t].Shield = 1e7f;
            Press(s, p, InputCmd.Light); Wait(s, p, 0.5);                                // 站着打：不出残影
            Assert.Equal(0, s.ObjectCount);
            int images = 0;
            for (int k = 0; k < 90; k++)
            {
                s.SubmitInput(p, InputCmd.From(new Vec2(0, 1), 0f, InputCmd.Light), seq++, 0, -1f); s.Step();   // 边横着走边打
                int n = 0; for (int j = 0; j < s.ObjectCount; j++) if (s.Objects[j].Kind == SecondaryKind.Afterimage) n++;
                images = Math.Max(images, n);
            }
            Assert.Equal(x.ImageMax, images);                                            // 最多同时 4 个
            // 回归（在 Unity 里试玩时发现）：带着残影的状态发给客户端，客户端要读得出来——原来它只认五种副武器，残影一出现就报协议错误
            while (s.Tick % r.Pve.StateEverySnapshots != 0) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 1), 0f, InputCmd.Light), seq++, 0, -1f); s.Step(); }
            {
                var buf = new byte[StarStaker.Sim.Net.Proto.MaxMessage];
                var w = new StarStaker.Sim.Net.W(buf);
                StarStaker.Sim.Net.Proto.WriteSnapshot(ref w, s, p, 0, null);
                var rd = new StarStaker.Sim.Net.R(buf, 0, w.N);
                rd.U8(); StarStaker.Sim.Net.Proto.ReadSnapshotHeader(ref rd, false, false, r.HasFortress);   // v83：有堡垒的局快照头里多了门的位掩码（ARC-R305）
                for (int kind = 0; kind < StarStaker.Sim.Net.Proto.KindCount; kind++) { int n = rd.U16(); for (int k = 0; k < n; k++) { int id; StarStaker.Sim.Net.Proto.ReadEntity(ref rd, r.ArenaSize, (EntityKind)kind, out id); } }
                int pn = rd.U16(); for (int k = 0; k < pn; k++) StarStaker.Sim.Net.Proto.ReadProjectile(ref rd, r.ArenaSize);
                rd.U16();
                var pve = new StarStaker.Sim.Net.PveView(); var g = new StarStaker.Sim.Net.GrowthView();
                StarStaker.Sim.Net.Proto.ReadPve(ref rd, r.ArenaSize, 0, ref pve);
                StarStaker.Sim.Net.Proto.ReadGrowth(ref rd, r.ArenaSize, ref g);
                rd.Done();
                int seen = 0; for (int k = 0; k < g.Objects; k++) if (g.Obj[k].Kind == SecondaryKind.Afterimage) seen++;
                Assert.True(seen > 0, "the client read no afterimage from the snapshot");
            }
            float max = s.MaxShieldOf(p);
            int img = -1; for (int j = 0; j < s.ObjectCount; j++) if (s.Objects[j].Kind == SecondaryKind.Afterimage) img = j;
            Assert.InRange(s.Objects[img].Hp, max * x.ImageShield - 0.01f, max * x.ImageShield + 0.01f);
            // 残影自己会打：伤害是轻击的 25%
            float quarter = r.Weapons[MatchRuleSet.WeaponRifle].Damage * x.ImageDamage; bool sawQuarter = false;
            foreach (var e in log.All) if (e.Type == MatchEventType.Hit && e.A == p && e.B == t && Math.Abs(e.V - quarter) < 0.05f) sawQuarter = true;
            Assert.True(sawQuarter, "no afterimage ever hit for a quarter of a light attack");
            // 被打掉：主人扣最大护盾的 10%
            s.E[p].Shield = max; float before = s.E[p].Shield;
            Assert.True(s.ObjectStops(0, r.WildFaction, s.Objects[img].Pos + new Vec2(2f, 0f), s.Objects[img].Pos - new Vec2(2f, 0f), 1e6f));
            Assert.InRange(before - s.E[p].Shield, max * x.ImageDeathCost - 0.5f, max * x.ImageDeathCost + 0.5f);
            Wait(s, p, x.ImageSec + 0.5);                                                 // 各自 3 秒后消失
            int left = 0; for (int j = 0; j < s.ObjectCount; j++) if (s.Objects[j].Kind == SecondaryKind.Afterimage) left++;
            Assert.Equal(0, left);
        }

        [Fact]
        public void MeleeTrackSixSlowsBothFightersUntilNeitherHasLandedABlowForThreeSeconds()
        {
            Log log; int p; MatchRuleSet r;
            var s = AtSix(MatchRuleSet.UnitSword, Rog.Track, out log, out p, out r);
            int t = Native(s, p, Elite, 1.8f); s.E[t].Shield = 1e7f;
            Strike(s, log, p, t, InputCmd.Light, 0.4);
            Assert.True(s.HasStatus(t, StatusKind.Duel)); Assert.True(s.HasStatus(p, StatusKind.Duel));
            Wait(s, p, 0.1);
            Assert.Equal((byte)Math.Round(100f * r.Growth.Six.DuelSlow), s.E[p].M.Slow);           // 玩家的减速进了运动状态（客户端能预测）
            Wait(s, p, r.Growth.Six.DuelReleaseSec - 1.0);
            Put(s, p, s.E[t].M.Pos.X - 1.8f, s.E[t].M.Pos.Z);
            Strike(s, log, p, t, InputCmd.Light, 0.4);                                              // 又打中一下：重新计时
            Wait(s, p, r.Growth.Six.DuelReleaseSec - 1.0);
            Assert.True(s.HasStatus(p, StatusKind.Duel));
            Wait(s, p, 1.5);
            Assert.False(s.HasStatus(p, StatusKind.Duel)); Assert.False(s.HasStatus(t, StatusKind.Duel));
            Wait(s, p, 0.1); Assert.Equal(0, s.E[p].M.Slow);
        }

        [Fact]
        public void RangedTrackSixMarksATargetAndEveryLaterShotSendsATinyTrackingShotAfterItUntilSmokeClearsTheMark()
        {
            Log log; int p; MatchRuleSet r;
            var s = AtSix(Rifle, Rog.Track, out log, out p, out r);
            int marked = Native(s, p, Elite, 6f, 4f); s.E[marked].Shield = 1e7f;
            s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), (float)Math.Atan2(4f, 6f), InputCmd.Light), seq++, 0, -1f); s.Step();
            for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), (float)Math.Atan2(4f, 6f), 0), seq++, 0, -1f); s.Step(); }
            Assert.True(s.HasStatus(marked, StatusKind.Mark));
            // 朝别处开枪：派生弹道追着被标记的那个去，伤害是它最大护盾的 1%，它自己不再派生
            int from = log.All.Count;
            s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), -1.2f, InputCmd.Light), seq++, 0, -1f); s.Step();
            // ROG-06：派生弹道双方和双方的友军都看得到（靠它互相定位）；普通的子弹没有这回事；看到的是弹道，人并没有因此暴露
            int friend = s.JoinPlayer(s.E[p].Faction, Rifle); int tracers = 0, plain = 0;
            for (int k = 0; k < 30; k++)
            {
                s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), -1.2f, 0), seq++, 0, -1f); s.Step();
                if (tracers + plain > 0) continue;                                                     // 出膛的那一个 tick 看一次
                for (int j = 0; j < s.ProjCount; j++)
                {
                    if (s.Proj[j].Owner != p) continue;
                    if (s.Proj[j].Weapon == MatchRuleSet.WeaponMarkShot) { tracers++; Assert.True(s.TracerShownTo(j, friend)); Assert.True(s.TracerShownTo(j, marked)); Assert.True(s.TracerShownTo(j, p)); }
                    else { plain++; Assert.False(s.TracerShownTo(j, friend)); Assert.False(s.TracerShownTo(j, marked)); }
                }
            }
            Assert.Equal(1, tracers); Assert.Equal(1, plain);
            var tiny = new List<float>();
            for (int k = from; k < log.All.Count; k++) if (log.All[k].Type == MatchEventType.Hit && log.All[k].A == p && log.All[k].B == marked && log.All[k].V > 0f) tiny.Add(log.All[k].V);
            Assert.Single(tiny);
            float one = r.Units[Elite].MaxShield * r.Growth.Six.MarkDamage;                           // 目标最大护盾的 1%（ROG-04）
            Assert.InRange(tiny[0], one * 0.95f, one * 1.05f);
            Wait(s, p, 5.0); Assert.True(s.HasStatus(marked, StatusKind.Mark));                       // 不会自己到期
            // 烟雾清掉标靶（R008.4）
            Put(s, p, s.E[marked].M.Pos.X - r.Growth.Smoke.ThrowDist, s.E[marked].M.Pos.Z);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 2.0);
            Assert.False(s.HasStatus(marked, StatusKind.Mark));
        }
    }
}
