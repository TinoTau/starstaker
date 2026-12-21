// 火箭与风扇（V2c）：ARC-R266、R281 至 R283 火箭能转向，没变形时跳（落下来砸人）、变形后冲刺，支数越多越猛、三支到顶，跳和冲共用冷却；
// ARC-R267 风扇吹开前面的小怪，吹走敌方的弹丸。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleRocketFanTests
    {
        // ARC-R283“如果没有变形时，火箭可以作为一个载具跳跃的机关，也有冷却时间”；R266“在变形之后可以作为载具闪避的方式”；
        // R282 火箭能转向：冲刺朝玩家推的方向，不看火箭装在哪、朝哪。没有火箭的车不跳也不闪避
        [Fact]
        public void RocketsJumpBeforeTransformingAndDashWhereYouSteerAfter()
        {
            var g = VehicleArmsTests.Drive();
            g.R.Vehicles.FanPushSpeed = 0f;
            var at = g.Park();
            g.Run(3, 0);
            var v = g.R.Vehicles;
            float ground = g.S.E[g.P].M.Y, shield = g.S.E[g.P].Shield;
            Vec2 p0 = g.S.E[g.P].M.Pos;
            g.Run(1, InputCmd.Dodge); g.Run(g.R.TickHz / 2, 0);
            Assert.InRange((g.S.E[g.P].M.Pos - p0).Len, 0f, 0.01f);                // 没变形：闪避键不冲
            // 跳：升起来、落回地面、不掉血
            g.Run(1, InputCmd.Jump);
            float peak = ground;
            for (int k = 0; k < g.R.TickHz * 2; k++) { g.Run(1, 0); peak = Math.Max(peak, g.S.E[g.P].M.Y); }
            Assert.True(peak - ground > 1.5f, "rose " + (peak - ground));
            Assert.InRange(g.S.E[g.P].M.Y - ground, -0.05f, 0.05f);
            Assert.Equal(shield, g.S.E[g.P].Shield);
            // 冷却没好：跳不起来
            g.Run(1, InputCmd.Jump); g.Run(5, 0);
            Assert.InRange(g.S.E[g.P].M.Y - ground, -0.05f, 0.05f);
            // 变形以后：跳跃键不跳，闪避键朝推的方向（侧面）冲，火箭明明是朝车头装的
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            Assert.Equal(1, g.R.Units[g.S.E[g.P].Unit].Form);
            g.Run((int)(v.RocketCooldownSec * g.R.TickHz), 0);
            float y1 = g.S.E[g.P].M.Y;
            g.Run(1, InputCmd.Jump); g.Run(5, 0);
            Assert.InRange(g.S.E[g.P].M.Y - y1, -0.05f, 0.05f);
            p0 = g.S.E[g.P].M.Pos;
            g.Run(1, new Vec2(-1f, 0f), InputCmd.Dodge); g.Run((int)Math.Round(v.RocketDashSec[1] * g.R.TickHz) + 6, 0);   // 往左推（车头朝 +x，左边是 +z；摇杆相对车头，STN-R96.1）
            Vec2 d = g.S.E[g.P].M.Pos - p0;
            Assert.True(d.Z > v.RocketDashSpeed[1] * v.RocketDashSec[1] * 0.8f && Math.Abs(d.X) < 0.5f, "dashed " + d.X + ", " + d.Z);
            // 没有火箭的车
            var b = VehicleArmsTests.Drive(bp: Vehicles.Buggy());
            b.Park(); b.Run(3, 0);
            p0 = b.S.E[b.P].M.Pos; float yb = b.S.E[b.P].M.Y;
            b.Run(1, InputCmd.Jump); b.Run(5, 0); b.Run(1, InputCmd.Dodge); b.Run(b.R.TickHz / 2, 0);
            Assert.InRange((b.S.E[b.P].M.Pos - p0).Len, 0f, 0.01f);
            Assert.InRange(b.S.E[b.P].M.Y - yb, -0.05f, 0.05f);
        }

        // ARC-R281“冲多远和冲多块都与火箭数量有关，不过不是线性关系，3个火箭闪避距离和速度达到上限”
        [Fact]
        public void MoreRocketsDashFasterAndFartherUpToThree()
        {
            var v = MatchRuleSet.Create("pve-zone").Vehicles;
            Assert.Equal(3, v.RocketDashSpeed.Length); Assert.Equal(3, v.RocketDashSec.Length); Assert.Equal(3, v.RocketJumpSpeed.Length);
            float[] dist = new float[4];
            for (int n = 1; n <= 4; n++) dist[n - 1] = DashWith(n);
            Assert.True(dist[0] < dist[1] && dist[1] < dist[2], dist[0] + " " + dist[1] + " " + dist[2]);
            Assert.True(dist[1] - dist[0] < dist[0] && dist[2] - dist[1] < dist[1] - dist[0], "not slowing down: " + dist[0] + " " + dist[1] + " " + dist[2]);   // 不是线性的：一支比一支加得少
            Assert.InRange(dist[3] - dist[2], -0.05f, 0.05f);                                                                                                   // 第四支不再加
        }

        /// <summary>warbuggy 换成 n 支火箭（摆在车身顶上四个角），变形以后朝前冲一次，冲了多远。</summary>
        static float DashWith(int n)
        {
            var g = VehicleArmsTests.Drive(bp: WarBuggyWith(n));
            g.R.Vehicles.FanPushSpeed = 0f;
            g.Park(); g.Run(3, 0);
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            Vec2 p0 = g.S.E[g.P].M.Pos;
            g.Run(1, new Vec2(0f, 1f), InputCmd.Dodge); g.Run(g.R.TickHz, 0);   // 往前推（摇杆相对车头）
            return (g.S.E[g.P].M.Pos - p0).Len;
        }

        static Blueprint WarBuggyWith(int n)
        {
            var war = Vehicles.WarBuggy();
            var parts = new System.Collections.Generic.List<BlueprintPart>();
            foreach (var p in war.Parts) if (p.Vehicle != VehicleKind.Rocket) parts.Add(p);
            float[,] slot = { { -1f, 0.7f }, { -1f, -0.7f }, { 1f, 0.7f }, { 1f, -0.7f } };
            for (int k = 0; k < n; k++) parts.Add(new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Rocket, Group = -1, Pos = new Vec3(slot[k, 0], 1.35f, slot[k, 1]), Half = new Vec3(0.4f, 0.15f, 0.15f) });
            return new Blueprint { Name = "rockets-" + n, Version = 1, Parts = parts.ToArray() };
        }

        /// <summary>一只土著飞行单位，放在 (x,z) 离地 lift 米处，一直硬直着（只当靶子）。</summary>
        static int Flyer(Simulation s, float x, float z, float lift)
        {
            int t = VehicleArmsTests.Target(s, x, z);
            s.E[t].Unit = (short)s.Rules.Pve.NativeFlyer; s.E[t].Shield = s.Rules.Units[s.E[t].Unit].MaxShield;
            s.E[t].M.Y += lift; s.E[t].M.PeakY = s.E[t].M.Y;
            return t;
        }

        // ARC-R284“对于地面载具来说，火箭跳跃可以对空中单位造成碰撞伤害”：跳上去撞到头顶飞着的，一次跳只撞一下；地上的不算（落地砸的另算）
        [Fact]
        public void AGroundVehicleRocketJumpRamsFlyersOverhead()
        {
            var g = VehicleArmsTests.Drive(bp: WarBuggyWith(3));
            g.R.Vehicles.FanPushSpeed = 0f;
            var at = g.Park();
            g.Run(3, 0);
            int f = Flyer(g.S, at.X + 0.5f, at.Z, 7f);
            g.Run(2, 0);
            float full = g.S.E[f].Shield, lift = g.S.E[f].M.Y - g.S.Terrain.FieldHeight(at.X + 0.5f, at.Z);
            Assert.True(lift > 5f, "the flyer sank to " + lift);
            g.Run(1, InputCmd.Jump); g.Run(g.R.TickHz * 2, 0);
            var size = g.R.Units[g.S.E[g.P].Unit].VehicleSize;
            Assert.Equal(full - g.R.Vehicles.StompDamage[(int)size], g.S.E[f].Shield);   // 上去、下来各经过一次，只算一下
        }

        // ARC-R284“对浮空载具来说，火箭的用途是在空中冲刺，可以对空中单位造成碰撞伤害”：闪避键冲，跳跃键不跳；冲的路上撞到飞着的扣，地上的小怪不算。
        // 土著飞行单位离地 10 米：用一辆 10 米长的浮空车（越大飞得越高，ARC-R244：离地约 9.6 米）
        [Fact]
        public void AHoverVehicleDashesThroughTheAirAndRamsFlyers()
        {
            var parts = new[]
            {
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Body, Group = -1, Pos = new Vec3(0f, 0.75f, 0f), Half = new Vec3(5f, 0.25f, 0.8f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Seat, Group = -1, Pos = new Vec3(0f, 1.4f, 0f), Half = new Vec3(0.4f, 0.4f, 0.4f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Rocket, Group = -1, Pos = new Vec3(-2f, 1.15f, 0f), Half = new Vec3(0.4f, 0.15f, 0.15f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Hover, Group = -1, Pos = new Vec3(-4f, 0.25f, 0f), Half = new Vec3(0.5f, 0.25f, 0.7f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Hover, Group = -1, Pos = new Vec3(-1.5f, 0.25f, 0f), Half = new Vec3(0.5f, 0.25f, 0.7f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Hover, Group = -1, Pos = new Vec3(1.5f, 0.25f, 0f), Half = new Vec3(0.5f, 0.25f, 0.7f) },
                new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Hover, Group = -1, Pos = new Vec3(4f, 0.25f, 0f), Half = new Vec3(0.5f, 0.25f, 0.7f) },
            };
            var bp = new Blueprint { Name = "rocket-barge", Version = 1, Parts = parts };
            var spec = VehicleSpec.Of(bp, MatchRuleSet.Create("pve-zone").Vehicles);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            var g = VehicleArmsTests.Drive(bp: bp);
            var at = g.Park();
            g.Run(g.R.TickHz * 5, 0);                                                 // 升到浮空的高度
            var me = g.R.Units[g.S.E[g.P].Unit];
            Assert.True(me.Mobility.Hover);
            float y0 = g.S.E[g.P].M.Y;
            g.Run(1, InputCmd.Jump); g.Run(10, 0);
            Assert.InRange(g.S.E[g.P].M.Y - y0, -0.05f, 0.05f);                       // 不跳
            var v = g.R.Vehicles;
            float d = v.RocketDashSpeed[0] * v.RocketDashSec[0], reach = me.Radius + g.R.Units[g.R.Pve.NativeFlyer].Radius + v.StompReach;
            Vec2 p0 = g.S.E[g.P].M.Pos;
            int f = Flyer(g.S, p0.X + reach + d * 0.5f, p0.Z, 0f);                     // 冲之前够不着，冲过去撞上
            int grunt = VehicleArmsTests.Target(g.S, p0.X + reach + d * 0.5f, p0.Z + 1f);
            g.S.E[f].Shield = 500f;
            g.Run(2, 0);
            Assert.True(g.S.E[f].M.Y - g.S.E[g.P].M.Y > 0f && g.S.E[f].M.Y < g.S.E[g.P].M.Y + me.Height, "the flyer is not at the barge's height");
            Assert.Equal(500f, g.S.E[f].Shield);
            float gFull = g.S.E[grunt].Shield;
            g.S.E[g.P].M.Pos = p0;
            g.Run(1, new Vec2(0f, 1f), InputCmd.Dodge); g.Run((int)Math.Round(v.RocketDashSec[0] * g.R.TickHz) + 4, 0);   // 往前推（摇杆相对车头）
            Assert.True(g.S.E[g.P].M.Pos.X - p0.X > d * 0.5f, "dashed " + (g.S.E[g.P].M.Pos.X - p0.X));
            Assert.Equal(500f - v.StompDamage[(int)me.VehicleSize], g.S.E[f].Shield);
            Assert.Equal(gFull, g.S.E[grunt].Shield);
        }

        // ARC-R294“火箭跳本身没伤害，如果被外墙挡了一下就应该解除火箭跳本身的无摔落伤害”：顶着堡垒的外墙跳，半空中被墙挡住，火箭跳就不算了（落地不砸人、照常摔）
        [Fact]
        public void ARocketJumpBlockedByTheOuterWallStopsCountingAsARocketJump()
        {
            var g = VehicleArmsTests.Drive();
            g.R.Vehicles.FanPushSpeed = 0f;
            var me = g.R.Units[g.S.E[g.P].Unit];
            var fc = g.S.Terrain.FortCentre;
            VehicleArmsTests.Put(g.S, g.P, fc.X + g.S.Terrain.FortHalf + me.Radius + 0.3f, fc.Z + g.S.Terrain.FortHalf * 0.5f);   // 贴着东边外墙的外面（避开墙正中的门）
            g.S.E[g.P].M.Facing = (float)Math.PI;                                       // 车头朝墙（-x），油门往前（摇杆相对车头，STN-R96.1）
            g.Run(g.R.TickHz / 2, new Vec2(0f, 1f), 0);                                 // 先开过去顶着墙
            float ground = g.S.E[g.P].M.Y;
            g.Run(1, new Vec2(0f, 1f), InputCmd.Jump);                                  // 顶着墙起跳
            bool cleared = false;
            for (int k = 0; k < g.R.TickHz / 2 && !cleared; k++)
            {
                g.Run(1, new Vec2(0f, 1f), 0);                                          // 朝墙里推
                if (!g.S.E[g.P].M.RocketJump && g.S.E[g.P].M.Y > ground + 0.3f) cleared = true;
            }
            Assert.True(cleared, "the wall never stopped the rocket jump in the air");
            // 不挡着的火箭跳：落地还是不摔（ARC-R283），在别的测试里
        }

        // ARC-R293“载具变形后的远程攻击也可以适当提高对boss的伤害”：变形以后火炮、激光炮打首领乘 RangedBossMul；没变形照旧
        [Fact]
        public void TransformedRangedArmsHitTheChiefHarder()
        {
            var g = VehicleArmsTests.Drive();
            g.R.Vehicles.FanPushSpeed = 0f;
            var at = g.Park();
            g.Run(3, 0);
            int b = g.S.BossEntity;
            VehicleArmsTests.Put(g.S, b, at.X + 11f, at.Z);
            g.S.E[b].Unit = (short)g.R.Pve.NativeBoss; g.S.E[b].M.StaggerLeft = 1000000; g.S.E[b].Shield = 100000f;
            g.Run(3, 0);
            float before = g.S.E[b].Shield;
            int fires0 = g.L.Of(MatchEventType.VehicleFire).Count;
            g.Run(g.R.TickHz * 4, InputCmd.Light); g.Run(g.R.TickHz, 0);
            float closed = before - g.S.E[b].Shield; int shotsClosed = g.L.Of(MatchEventType.VehicleFire).Count - fires0;
            Assert.True(closed > 0f && shotsClosed > 0);
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 5, 0);                  // 变完、冷却也都好了
            Assert.Equal(1, g.R.Units[g.S.E[g.P].Unit].Form);
            before = g.S.E[b].Shield; fires0 = g.L.Of(MatchEventType.VehicleFire).Count;
            g.Run(g.R.TickHz * 4, InputCmd.Light); g.Run(g.R.TickHz, 0);
            float open = before - g.S.E[b].Shield; int shotsOpen = g.L.Of(MatchEventType.VehicleFire).Count - fires0;
            Assert.Equal(shotsClosed, shotsOpen);
            Assert.InRange(open / closed, g.R.Vehicles.RangedBossMul * 0.95f, g.R.Vehicles.RangedBossMul * 1.05f);
        }

        // ARC-R267：风扇把前面的小怪推开、把敌方飞来的弹丸吹走（车不挨打）；断了电不吹
        [Fact]
        public void TheFanBlowsGruntsAndEnemyShotsAway()
        {
            var g = VehicleArmsTests.Drive();
            var at = g.Park();
            g.Run(3, 0);
            // 风扇在车头右前方 (1.6, 0.9, 0.6)，朝 +x 吹
            int t = VehicleArmsTests.Target(g.S, at.X + 4.5f, at.Z + 0.6f);
            float x0 = g.S.E[t].M.Pos.X;
            g.Run(g.R.TickHz / 2, 0);
            Assert.True(g.S.E[t].M.Pos.X - x0 > g.R.Vehicles.FanPushSpeed * 0.3f);
            g.S.E[t].Alive = false; g.S.E[t].Deployed = false;
            // 一颗敌方弹丸从前面朝车飞来
            float shield = g.S.E[g.P].Shield;
            var sling = g.R.Weapons[MatchRuleSet.WeaponNativeSling];
            int n = g.S.ProjCount;
            if (n == g.S.Proj.Length) Array.Resize(ref g.S.Proj, n * 2);
            g.S.Proj[n] = new Projectile { Room = g.S.E[g.P].M.Room, Pos = new Vec2(at.X + 5.5f, at.Z + 0.6f), Vel = new Vec2(-sling.ProjectileSpeed, 0f), Y = g.S.E[g.P].M.Y + 0.9f, Owner = t, Faction = (byte)g.R.WildFaction,
                Weapon = (short)MatchRuleSet.WeaponNativeSling, DieTick = g.S.Tick + g.R.TickHz * 3, Damage = 20f, Lock = -1, Part = -1, Id = 60000 };
            g.S.ProjCount = n + 1;
            g.Run(g.R.TickHz, 0);
            Assert.Equal(shield, g.S.E[g.P].Shield);
            for (int k = 0; k < g.S.ProjCount; k++) if (g.S.Proj[k].Id == 60000) Assert.True(g.S.Proj[k].Vel.X > 0f);
            // 断了电：不吹
            g.R.Pve.Fort.EnergyOutput = 100f; g.Run(2, 0);
            Assert.True(g.S.E[g.P].M.NoPower);
            t = VehicleArmsTests.Target(g.S, at.X + 4.5f, at.Z + 0.6f);
            x0 = g.S.E[t].M.Pos.X;
            g.Run(g.R.TickHz / 2, 0);
            Assert.InRange(g.S.E[t].M.Pos.X - x0, -0.01f, 0.01f);
        }
    }
}
