using System;
using System.Collections.Generic;
using StarStaker.Sim;
using Xunit;

namespace StarStaker.Sim.Tests
{
    /// <summary>特性项链的交叉特性（GDD-02-R009 至 R028）。</summary>
    public sealed partial class GrowthTests
    {
        const int Hammer = MatchRuleSet.UnitHammer, Laser = MatchRuleSet.UnitLaser, Grenade = MatchRuleSet.UnitGrenade;

        Simulation WithNecklace(string weapon, int trait, out Log log, out int p, out MatchRuleSet r)
        {
            r = WithSet(SecondaryKind.Mine, 0, 0);
            var s = Start(r, out log, out p);
            Put(s, p, s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);
            s.Wear(p, Loadout.Parse((trait >= 0 ? "necklace:trait:speed1+shield2:" + trait + ";" : "") + "weapon:" + weapon + ":0-1-0;sec:mine"));
            return s;
        }

        /// <summary>按一下轻击（或给定的键），等它结算，返回这段时间里打在 target 身上的各次伤害。</summary>
        List<float> Strike(Simulation s, Log log, int p, int target, byte buttons = InputCmd.Light, double wait = 0.8)
        {
            int from = log.All.Count;
            Press(s, p, buttons);
            Wait(s, p, wait);
            var v = new List<float>();
            for (int k = from; k < log.All.Count; k++) if (log.All[k].Type == MatchEventType.Hit && log.All[k].A == p && log.All[k].B == target && log.All[k].V > 0f) v.Add(log.All[k].V);
            return v;
        }

        [Fact]
        public void TheTwentyCrossTraitsAreNumberedInTheOrderOfTheRuleBase()
        {
            // 编号 = 规则库编号减 9：宿主依次是剑、锤、步枪、激光、榴弹，每种移植其余四种
            var want = new[] { "Sword<Hammer", "Sword<Rifle", "Sword<Laser", "Sword<Grenade", "Hammer<Sword", "Hammer<Rifle", "Hammer<Laser", "Hammer<Grenade", "Rifle<Sword", "Rifle<Hammer", "Rifle<Laser", "Rifle<Grenade",
                               "Laser<Sword", "Laser<Hammer", "Laser<Rifle", "Laser<Grenade", "Grenade<Sword", "Grenade<Hammer", "Grenade<Rifle", "Grenade<Laser" };
            for (int t = 0; t < 20; t++) { MainWeapon h, d; CrossRules.Decode(t, out h, out d); Assert.Equal(want[t], h + "<" + d); }
            // 项链指定的武器不是手上这把：不生效
            Log log; int p; MatchRuleSet r;
            var s = WithNecklace("rifle", 1, out log, out p, out r);
            Assert.Equal(MainWeapon.None, s.CrossDonor[s.SlotOf[p]]);
            s = WithNecklace("sword", 1, out log, out p, out r);
            Assert.Equal(MainWeapon.Rifle, s.CrossDonor[s.SlotOf[p]]);
            Assert.NotNull(r.Equip.Check(Loadout.Parse("necklace:trait:speed1+shield2:20"), r.Growth));
        }

        [Fact]
        public void TheRifleTraitDoublesDamageForFiveSecondsAfterADodge()
        {
            // R010（剑移植步枪特性）：闪避后 5 秒伤害提高，倍率就是电磁步枪自己的（EQP-47：1.5）
            Log log; int p; MatchRuleSet r;
            var s = WithNecklace("sword", 1, out log, out p, out r);
            Vec2 home = s.E[p].M.Pos;
            int t = Native(s, p, Elite, 1.8f); s.E[t].Shield = 1e7f;
            float plain = Strike(s, log, p, t)[0];
            Press(s, p, InputCmd.Dodge); Wait(s, p, 1.0);
            Put(s, p, home.X, home.Z); Put(s, t, home.X + 1.8f, home.Z);   // 闪避、突进会把两个人都挤开，摆回原处
            float buffed = Strike(s, log, p, t)[0];
            Assert.InRange(buffed / plain, r.Weapons[MatchRuleSet.WeaponRifle].DodgeBuffMul - 0.01f, r.Weapons[MatchRuleSet.WeaponRifle].DodgeBuffMul + 0.01f);
            Wait(s, p, r.Weapons[MatchRuleSet.WeaponRifle].DodgeBuffSec);
            Put(s, p, home.X, home.Z); Put(s, t, home.X + 1.8f, home.Z);   // 闪避、突进会把两个人都挤开，摆回原处
            Assert.InRange(Strike(s, log, p, t)[0] / plain, 0.99f, 1.01f);
            Assert.True(s.CrossUses[s.SlotOf[p]] >= 1); Assert.InRange(s.CrossDealt[s.SlotOf[p]], plain * (r.Weapons[MatchRuleSet.WeaponRifle].DodgeBuffMul - 1f) - 0.5f, plain * (r.Weapons[MatchRuleSet.WeaponRifle].DodgeBuffMul - 1f) + 0.5f);
        }

        [Fact]
        public void TheLaserTraitRampsOnOneTargetAndResetsOnAnother()
        {
            // R019（步枪移植激光特性）：连续命中同一目标增伤，切换目标重置
            Log log; int p; MatchRuleSet r;
            var s = WithNecklace("rifle", 10, out log, out p, out r);
            int a = Native(s, p, Elite, 6f); s.E[a].Shield = 1e7f;
            float first = Strike(s, log, p, a)[0], second = Strike(s, log, p, a)[0], third = Strike(s, log, p, a)[0];
            Assert.InRange(second / first, 1f + r.Cross.RampPerHit - 0.005f, 1f + r.Cross.RampPerHit + 0.005f);
            Assert.InRange(third / first, 1f + 2f * r.Cross.RampPerHit - 0.005f, 1f + 2f * r.Cross.RampPerHit + 0.005f);
            for (int k = 0; k < 6; k++) Strike(s, log, p, a);
            Assert.InRange(Strike(s, log, p, a)[0] / first, 1f + r.Cross.RampMax - 0.005f, 1f + r.Cross.RampMax + 0.005f); // 有上限
            Put(s, a, s.E[p].M.Pos.X - 40f, s.E[p].M.Pos.Z);                           // 挪到身后远处（不让它死：死掉的位置会被下一只复用，编号相同）
            int b = Native(s, p, Elite, 6f); s.E[b].Shield = 1e7f;
            Assert.InRange(Strike(s, log, p, b)[0] / first, 0.99f, 1.01f);
        }

        [Fact]
        public void TheGrenadeTraitOnARifleHitsHarderTheLongerTheShotFlies()
        {
            // R020（步枪移植榴弹特性）：飞行时间越长伤害越高，额外增伤上限 25%
            Log log; int p; MatchRuleSet r;
            var s = WithNecklace("rifle", 11, out log, out p, out r);
            float range = r.Weapons[MatchRuleSet.WeaponRifle].Range, dmg = r.Weapons[MatchRuleSet.WeaponRifle].Damage;
            int near = Native(s, p, Elite, 3f); s.E[near].Shield = 1e7f;
            float close = Strike(s, log, p, near)[0];
            s.E[near].Alive = false;
            int far = Native(s, p, Elite, range - 1f); s.E[far].Shield = 1e7f;
            float distant = Strike(s, log, p, far)[0];
            Assert.InRange(close, dmg, dmg * 1.08f);
            Assert.InRange(distant, dmg * 1.18f, dmg * (1f + r.Cross.FlightBonusMax) + 0.01f);
        }

        [Fact]
        public void TheHammerTraitWidensAGrenadeBlastAndTheSwordTraitCutsTheDodgeCooldownOnAnOverheatedShot()
        {
            // R026（榴弹移植锤特性）：扩大爆炸冲击范围
            Func<int, float> blast = trait =>
            {
                Log log; int p; MatchRuleSet r;
                var s = WithNecklace("grenade", trait, out log, out p, out r);
                Press(s, p, InputCmd.Light); Wait(s, p, 3.0);
                foreach (var e in log.All) if (e.Type == MatchEventType.Explode && e.A == p) return e.V;
                return -1f;
            };
            float plain = blast(-1), wide = blast(17);
            Assert.True(plain > 0f);
            Assert.InRange(wide / plain, 1.49f, 1.51f);
            // R017（步枪移植剑特性）：过热重击快速冷却闪避
            Func<int, int> cooldownAfterOverheat = trait =>
            {
                Log log; int p; MatchRuleSet r;
                var s = WithNecklace("rifle", trait, out log, out p, out r);
                s.E[p].M.Heat = (byte)r.Weapons[MatchRuleSet.WeaponRifle].HeatMax; s.E[p].M.DodgeCd = 200;
                Press(s, p, InputCmd.Heavy); Wait(s, p, 0.5);
                return s.E[p].M.DodgeCd;
            };
            int quick = PlayerMotor.Ticks(MatchRuleSet.Create("pve-zone").Weapons[MatchRuleSet.WeaponSword].FinisherDodgeCdSec, 30);
            Assert.True(cooldownAfterOverheat(-1) > 150);
            Assert.InRange(cooldownAfterOverheat(8), 0, quick);
        }

        [Fact]
        public void TwoMinesGoingOffTogetherAndTakingAnEyeWithThemLeaveTheFieldConsistent()
        {
            // 回归：三角雷爆炸打掉别的实体之后，同一个 tick 里后面的实体曾按已经失效的序号处理，把场上的个数减成负数（PvP 里真眼对三角雷会崩）
            Log log; int p;
            var r = WithSet(SecondaryKind.Mine, 0, 0);
            var s = Start(r, out log, out p);
            Put(s, p, s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.1);
            Assert.Equal(1, s.ObjectCount);
            var mine = s.Objects[0];
            var eye = mine; eye.Faction = (byte)r.WildFaction; eye.Flags = ObjFlags.Hittable | ObjFlags.NoBlast; eye.MaxHp = 1f; eye.Hp = 0.1f; eye.DieTick = int.MaxValue; eye.Id = 900;
            var second = mine; second.Id = 901;
            s.Objects[0] = eye; s.Objects[1] = mine; s.Objects[2] = second; s.ObjectCount = 3;
            Wait(s, p, 5.0);
            Assert.Equal(0, s.ObjectCount);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.1);                           // 之后还能照常放
            Assert.InRange(s.ObjectCount, 0, 1);
            Assert.Throws<InvalidOperationException>(() => s.RemoveObject(5));         // 去掉不存在的实体是程序错误，不再悄悄把个数减掉
        }

        [Fact]
        public void ALaserSweepReachesAnOverheadEyeOnlyWhenAimedUpAtItAndAHammerSwingOnlyFromAJump()
        {
            // EQP-45：激光重击的横扫按光束实际扫过的高度算，默认的光束不粗，头顶的真眼要抬枪瞄才扫得到
            Log log; int p;
            var r = WithSet(SecondaryKind.Eye, 0, 0);
            var s = Start(r, out log, out p, Laser);
            Put(s, p, s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.3);                          // 自己放一只眼，借它的“真眼”那一套行为
            Assert.Equal(1, s.ObjectCount);
            var w = r.Weapons[MatchRuleSet.WeaponLaser];
            float dist = w.SweepRange * 0.6f, lift = r.Growth.SetNumbers.OverheadHeight;
            Func<Simulation, int, int, FieldObject> eye = (sim, who, id) =>
            {
                Vec2 at = sim.E[who].M.Pos + new Vec2(dist, 0f);
                return new FieldObject { Kind = SecondaryKind.Eye, Faction = (byte)r.WildFaction, Owner = who, Pos = at, Y = sim.Terrain.FieldHeight(at.X, at.Z), Lift = lift, Radius = 10f, Hp = 5f, MaxHp = 5f,
                                         DieTick = int.MaxValue, AspectSet = sim.Objects[0].AspectSet, Flags = ObjFlags.Hittable, Id = id };
            };
            Func<Simulation, bool> there = sim => { for (int k = 0; k < sim.ObjectCount; k++) if (sim.Objects[k].Id == 998) return true; return false; };
            s.Objects[s.ObjectCount++] = eye(s, p, 998);
            Wait(s, p, 0.1);
            Press(s, p, InputCmd.Heavy); Wait(s, p, 0.8);                               // 平着扫：从它下面扫过去
            Assert.True(there(s), "a level sweep reached the overhead eye");
            float pitch = (float)Math.Atan2(lift - r.SightHeight, dist);
            Wait(s, p, 2.0);                                                            // 重击的间隔过去
            for (int k = 0; k < 20; k++) { s.SubmitInput(p, InputCmd.From(new Vec2(0, 0), 0f, k == 0 ? InputCmd.Heavy : (byte)0).WithVertical(0f, pitch, false), seq++, 0, -1f); s.Step(); } // 前摇期间一直抬着枪
            Assert.False(there(s), "a sweep aimed up at the overhead eye missed it");

            // EQP-46：锤的重击是范围攻击（没蓄够是横挥），打真眼只看高度够不够——站在地上够不着头顶的眼，跳起来挥才够得着
            s = Start(r, out log, out p, Hammer);
            Put(s, p, s.Terrain.FortCentre.X - 200f, s.Terrain.FortCentre.Z);
            Press(s, p, InputCmd.Secondary); Wait(s, p, 0.3);
            dist = 1.5f;
            s.Objects[s.ObjectCount++] = eye(s, p, 998);
            Wait(s, p, 0.1);
            Press(s, p, InputCmd.Heavy, 3); Wait(s, p, 0.8);                            // 蓄 0.1 秒就松开：横挥
            Assert.Equal(0, s.E[p].M.SpinLeft);
            Assert.True(there(s), "a swing from the ground reached the overhead eye");
            Press(s, p, InputCmd.Jump);
            for (int k = 0; k < 40 && there(s); k++) Press(s, p, k % 8 < 3 ? InputCmd.Heavy : (byte)0);   // 在空中反复横挥
            Assert.False(there(s), "a swing from a jump never reached the overhead eye");
        }
    }
}
