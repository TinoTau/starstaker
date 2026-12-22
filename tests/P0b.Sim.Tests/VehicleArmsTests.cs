// 载具的攻击组件（V2b；ARC-R264、R268、R269、R271）：按住攻击键时各自瞄准、轮流开火，各有冷却；锯齿碰到就扣、跟着机构摆；
// 铁笼要前摇、落下来套住了才算抓到。
using System;
using System.Collections.Generic;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class VehicleArmsTests
    {
        internal sealed class Log : IEventSink
        {
            public readonly List<MatchEvent> All = new List<MatchEvent>();
            public void OnEvent(in MatchEvent e) { All.Add(e); }
            public List<MatchEvent> Of(MatchEventType t) { var l = new List<MatchEvent>(); foreach (var e in All) if (e.Type == t) l.Add(e); return l; }
        }

        // warbuggy 里各件零件的下标（Vehicles.WarBuggy 的先后）
        const int Cannon = 6, Laser = 7, Cage = 8, Saw = 10;

        internal sealed class Rig
        {
            public MatchRuleSet R; public Simulation S; public Log L = new Log(); public int P, Unit; uint seq;
            public void Run(int ticks, byte buttons) { Run(ticks, new Vec2(0f, 0f), buttons); }
            public void Run(int ticks, Vec2 move, byte buttons) { for (int t = 0; t < ticks; t++) { S.SubmitInput(P, InputCmd.From(move, 0f, buttons), seq++, 0, -1f); S.Step(); } }
            /// <summary>开着的车停在堡垒外面的空地上，车头朝 +x。</summary>
            public Vec2 Park()
            {
                var at = S.Terrain.FortCentre + new Vec2(S.Terrain.FortHalf + 20f, 0f);
                Put(S, P, at.X, at.Z);
                S.E[P].M.Facing = 0f;
                return at;
            }
        }

        internal static void Put(Simulation s, int e, float x, float z)
        {
            s.E[e].Deployed = true; s.E[e].Alive = true;
            s.E[e].M.Pos = new Vec2(x, z); s.E[e].M.Vel = new Vec2(0, 0);
            s.E[e].M.Y = s.Terrain.FieldHeight(x, z); s.E[e].M.PeakY = s.E[e].M.Y; s.E[e].M.VelY = 0f;
        }

        /// <summary>
        /// PvE 一局（不刷小怪、外墙武器不开火、造车不花素材），在车间门口造一辆 bp（默认 warbuggy）、等组装好坐进去。animals：出能源动物（跑不动的）。
        /// energy：能源设施发多少电（不给就用规则集的：200，建筑用掉 100，剩下的够车用，ARC-R274、R279）。
        /// </summary>
        internal static Rig Drive(bool animals = false, Blueprint bp = null, float energy = -1f)
        {
            var g = new Rig();
            g.R = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 5, Landform = Landform.Plain, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, LagCompMaxMs = 350f,
                Tuning = new[] { "Pve.SpawnBasePerSec=0", "Pve.SpawnRampPerMin=0", "Pve.EliteEverySec=100000", "Vehicles.BuildCostScale=0" } });
            g.R.Pve.Fort.WeaponsFire = false;   // 堡垒上的攻击组件不开火（这里只看车上的）
            g.R.Inner.CarCrushDamage = 0f;   // 碾压另算（这里只看攻击组件）
            g.R.Pods.ProduceEverySec = 1e6f;
            if (energy >= 0f) g.R.Pve.Fort.EnergyOutput = energy;
            if (animals) { g.R.Pve.Animals.FirstSec = 1f; g.R.Pve.Animals.EveryMinSec = 1e6f; g.R.Pve.Animals.EveryMaxSec = 2e6f; g.R.Units[MatchRuleSet.UnitAnimalLow].Speed = 0f; g.R.Units[MatchRuleSet.UnitAnimalHigh].Speed = 0f; }
            else g.R.Pve.Animals.FirstSec = 1e6f;
            g.S = new Simulation(g.R); g.S.Events = g.L;
            g.P = Outdoors.Out(g.S, g.S.JoinPlayer(g.R.Pve.Defenders, MatchRuleSet.UnitRifle)); g.S.Step();
            g.Unit = g.R.AddVehicleUnit(bp ?? Vehicles.WarBuggy());
            int car = g.S.BuildVehicle(g.P, g.Unit);
            Assert.True(car >= 0);
            g.Run(g.R.TickHz * 10 + 2, 0);
            g.S.E[g.P].M.Pos = g.S.E[car].M.Pos + new Vec2(g.R.Units[g.Unit].Radius + 0.8f, 0f); g.S.E[g.P].M.Y = g.S.E[car].M.Y; g.S.E[g.P].M.VelY = 0f; g.S.E[g.P].M.PeakY = g.S.E[g.P].M.Y;
            g.Run(5, 0); g.Run(1, InputCmd.Jump); g.Run(10, 0);
            Assert.True(g.S.IsDriving(g.P));
            return g;
        }

        /// <summary>一只土著小怪放到 (x,z)，一直硬直着（只当靶子）。</summary>
        internal static int Target(Simulation s, float x, float z)
        {
            for (int i = 0; i < s.BossEntity; i++)
            {
                if (s.E[i].Kind != EntityKind.Monster || s.E[i].Faction != s.Rules.WildFaction || s.E[i].Alive) continue;
                s.E[i].Unit = (short)s.Rules.Pve.NativeGrunt; s.E[i].Shield = s.Rules.Units[s.E[i].Unit].MaxShield; s.E[i].Target = -1; s.E[i].SiegeBuilding = -1;
                Put(s, i, x, z);
                s.E[i].M.StaggerLeft = 1000000;
                return i;
            }
            throw new InvalidOperationException("no free native slot");
        }

        /// <summary>当作这一局（算作 PvP）已经分出胜负。</summary>
        internal static void Decide(Simulation s) { s.Rules.Pve.Attackers = 1 - s.Rules.Pve.Defenders; s.Ended = true; Assert.True(s.MatchOver); }

        // 分出胜负以后（结算画面出来了）：开着车一直按着攻击键也不再开火（r614）
        [Fact]
        public void HoldingTheTriggerFiresNothingOnceTheMatchIsDecided()
        {
            var g = Drive(); Vec2 at = g.Park();
            Target(g.S, at.X + 10f, at.Z);
            g.Run(g.R.TickHz * 3, InputCmd.Light);
            Assert.NotEmpty(g.L.Of(MatchEventType.VehicleFire));
            Decide(g.S); g.L.All.Clear();
            g.Run(g.R.TickHz * 3, InputCmd.Light);
            Assert.Empty(g.L.Of(MatchEventType.VehicleFire));
        }

        // ARC-R269“开火时所有组件各自瞄准轮流开火”、R271“装弹或者冷却时间”：不按攻击键不开火；按着时火炮、激光炮轮流，各自隔冷却再来；火炮从它摆在车上的位置出手
        [Fact]
        public void HoldingAttackFiresTheArmsInTurnsEachOnItsOwnCooldown()
        {
            var g = Drive();
            var at = g.Park();
            int t = Target(g.S, at.X + 9f, at.Z);
            float full = g.S.E[t].Shield;
            g.Run(g.R.TickHz * 2, 0);
            Assert.Empty(g.L.Of(MatchEventType.VehicleFire));
            Assert.Equal(full, g.S.E[t].Shield);
            int projBefore = g.S.ProjCount;
            g.Run(2, InputCmd.Light);                                           // 按键下一个 tick 生效（与变形键一样：车在玩家的输入之前走）
            var fires = g.L.Of(MatchEventType.VehicleFire);
            Assert.Single(fires);
            Assert.Equal(Cannon, fires[0].B); Assert.Equal(t, fires[0].C);   // 先轮到蓝图里排在前面的火炮
            Assert.Equal(projBefore + 1, g.S.ProjCount);
            // 火炮从车头上面出手（零件在 (0.9, 1.45, 0)，车头朝 +x）
            var me = g.S.E[g.P];
            Assert.InRange(fires[0].X - me.M.Pos.X, 0.85f, 0.95f);
            Assert.InRange(fires[0].Z - me.M.Pos.Z, -0.05f, 0.05f);
            g.Run(g.R.TickHz * 4, InputCmd.Light);
            fires = g.L.Of(MatchEventType.VehicleFire);
            Assert.Equal(Laser, fires[1].B);                                    // 再轮到激光炮
            Assert.True(fires[1].Tick - fires[0].Tick >= (int)Math.Round(g.R.Vehicles.ArmTurnSec * g.R.TickHz));
            int lastCannon = -1, lastLaser = -1, cannons = 0, lasers = 0;
            foreach (var f in fires)
            {
                if (f.B == Cannon) { if (lastCannon >= 0) Assert.True(f.Tick - lastCannon >= (int)Math.Round(g.R.Weapons[MatchRuleSet.WeaponVehicleCannon].CooldownSec * g.R.TickHz)); lastCannon = f.Tick; cannons++; }
                else if (f.B == Laser) { if (lastLaser >= 0) Assert.True(f.Tick - lastLaser >= (int)Math.Round(g.R.Weapons[MatchRuleSet.WeaponVehicleLaser].CooldownSec * g.R.TickHz)); lastLaser = f.Tick; lasers++; }
                else Assert.True(false, "only the cannon and the laser have a target here");
            }
            Assert.InRange(cannons, 2, 3); Assert.InRange(lasers, 3, 4);
            Assert.True(g.S.E[t].Shield < full - g.R.Weapons[MatchRuleSet.WeaponVehicleLaser].Damage * 2f);
            // 放开攻击键：不再开火
            g.Run(1, 0);                                                        // 放开的那一下也是下一个 tick 才生效
            int n = g.L.Of(MatchEventType.VehicleFire).Count;
            g.Run(g.R.TickHz * 3, 0);
            Assert.Equal(n, g.L.Of(MatchEventType.VehicleFire).Count);
        }

        // ARC-R269“锯齿可以随着运动机构摆动，碰到就伤害”：不用按键，碰着就扣；变形时关节把锯齿举起来，就碰不着原来碰得着的
        [Fact]
        public void TheSawHurtsWhatItTouchesAndSwingsAwayWithItsHinge()
        {
            var g = Drive();
            g.R.Vehicles.FanPushSpeed = 0f;   // 车头的风扇会把靶子吹出锯齿够得着的地方（风扇另有一项测）
            var at = g.Park();
            float radius = g.R.Units[g.R.Pve.NativeGrunt].Radius, reach = 0.5f + g.R.Vehicles.SawReach + radius;
            int t = Target(g.S, at.X + 2.2f + reach - 0.15f, at.Z);          // 锯齿中心在车头前 2.2 米：刚好碰得着
            float full = g.S.E[t].Shield;
            g.Run(g.R.TickHz, 0);
            var saw = g.R.Weapons[MatchRuleSet.WeaponVehicleSaw];
            float perHit = saw.Damage * g.R.Vehicles.SawSizeMul[(int)g.R.Units[g.S.E[g.P].Unit].VehicleSize];   // 没变形：不乘 10 倍，按载具大小乘（ARC-R285）
            Assert.InRange(full - g.S.E[t].Shield, perHit * 1.5f, perHit * 2.5f);   // 一秒两下
            // 变形：关节往上转 60 度，锯齿中心退到车头前 1.9 米、抬高
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz, 0);
            Assert.Equal(1, g.R.Units[g.S.E[g.P].Unit].Form);
            float before = g.S.E[t].Shield;
            g.Run(g.R.TickHz * 2, 0);
            Assert.Equal(before, g.S.E[t].Shield);
            // 变回来：又碰得着
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            Assert.True(g.S.E[t].Shield < before);
        }

        // ARC-R285“把变形后的载具作为对抗boss小队的手段……近战的锯齿攻击力应该被大幅强化”：变形以后每下乘 10 倍，再按载具大小乘。
        // 一辆车头装着伸缩杆挑着锯齿的车：没变形时够不着前面的靶子；变形以后锯齿伸出去 1 米，砍得很重
        [Fact]
        public void TransformedSawsHitHardEnoughToFightTheChief()
        {
            var bp = Vehicles.Buggy();
            var slider = new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Slider, Group = -1, Pos = new Vec3(1.65f, 0.9f, 0f), Half = new Vec3(0.15f, 0.15f, 0.15f), Roll = -90f, Travel = 1f };
            var blade = new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Saw, Group = -1, Pos = new Vec3(1.86f, 0.9f, 0f), Half = new Vec3(0.06f, 0.5f, 0.5f) };
            var parts = new List<BlueprintPart>(bp.Parts) { slider, blade };
            bp = new Blueprint { Name = "saw-ram", Version = 1, Parts = parts.ToArray() };
            var spec = VehicleSpec.Of(bp, MatchRuleSet.Create("pve-zone").Vehicles);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            var g = Drive(bp: bp);
            var at = g.Park();
            int t = Target(g.S, at.X + 4.2f, at.Z);
            g.S.E[t].Unit = (short)g.R.Pve.NativeElite; g.S.E[t].Shield = 5000f;   // 首领小队里的精英（单次伤害上限按它的最大护盾算，靶子要够结实）
            g.Run(g.R.TickHz, 0);
            Assert.Equal(5000f, g.S.E[t].Shield);                                   // 没变形：够不着
            g.Run(1, InputCmd.Transform); g.Run(g.R.TickHz * 2, 0);
            var def = g.R.Units[g.S.E[g.P].Unit];
            Assert.Equal(1, def.Form);
            float before = g.S.E[t].Shield;
            g.Run(g.R.TickHz, 0);
            var saw = g.R.Weapons[MatchRuleSet.WeaponVehicleSaw];
            float perHit = saw.Damage * g.R.Vehicles.SawTransformedMul * g.R.Vehicles.SawSizeMul[(int)def.VehicleSize];
            Assert.Equal(60f * g.R.Vehicles.SawSizeMul[(int)def.VehicleSize], perHit);
            Assert.Equal(2f * perHit, before - g.S.E[t].Shield);                    // 一秒两下
        }

        /// <summary>buggy 车头装一个转轴朝上的来回摆的机构，挑着一片横着的锯齿：开着车时锯齿左右来回扫（ARC-R260“横向摆动”）。</summary>
        static Blueprint SwingSaw(float travel)
        {
            var bp = Vehicles.Buggy();
            var swing = new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Swing, Group = -1, Pos = new Vec3(1.65f, 0.9f, 0f), Half = new Vec3(0.15f, 0.15f, 0.15f), Pitch = -90f, Travel = travel };
            var blade = new BlueprintPart { Class = PartClass.Vehicle, Vehicle = VehicleKind.Saw, Group = -1, Pos = new Vec3(2.3f, 0.9f, 0f), Half = new Vec3(0.5f, 0.06f, 0.5f) };
            var parts = new List<BlueprintPart>(bp.Parts) { swing, blade };
            return new Blueprint { Name = "swing-saw-" + travel, Version = 1, Parts = parts.ToArray() };
        }

        // ARC-R260“纵向和横向摆动”（ARC-R287 照建议先做）：来回摆的机构不参与变形（一种形态）；摆的时候锯齿跟着扫，车底不动
        [Fact]
        public void ASwingSweepsItsSawBackAndForthWithoutAddingAForm()
        {
            var r = MatchRuleSet.Create("pve-zone");
            var spec = VehicleSpec.Of(SwingSaw(45f), r.Vehicles);
            Assert.True(spec.Valid, string.Join("; ", spec.Problems.ToArray()));
            Assert.Null(spec.FormB);                                                 // 只有来回摆的：一种形态
            Assert.True(spec.Rig.HasSwing && !spec.Rig.HasForms);
            Assert.Equal(0f, spec.Rig.TransformSec(r.Vehicles));
            var left = spec.Rig.Pose(0f, 1f); var right = spec.Rig.Pose(0f, -1f);
            int saw = 7;
            Assert.Equal(VehicleKind.Saw, left.Parts[saw].Vehicle);
            Assert.True(Math.Abs(left.Parts[saw].Pos.Z - right.Parts[saw].Pos.Z) > 0.8f);   // 左右各摆 45 度
            for (int i = 0; i < 6; i++) Assert.Equal(spec.Blueprint.Parts[i].Pos.Y, left.Parts[i].Pos.Y);   // 车身、轮子不动（锯齿摆动不把车顶起来）
            Assert.InRange(VehicleRig.SwingAt(0, 30, 1.2f), -1e-4f, 1e-4f);
            Assert.InRange(VehicleRig.SwingAt(9, 30, 1.2f), 0.999f, 1.001f);             // 四分之一个来回摆到头
            // 开着车：靶子在车头斜前方，锯齿只在摆到那一边时扫得到；不摆的锯齿扫不到
            float hurt = 0f, still = 0f;
            for (int k = 0; k < 2; k++)
            {
                var g = Drive(bp: SwingSaw(k == 0 ? 45f : 0f));
                var at = g.Park();
                int t = Target(g.S, at.X + 2.4f, at.Z + 1.4f);
                int t2 = Target(g.S, at.X + 2.4f, at.Z - 1.4f);
                float full = g.S.E[t].Shield + g.S.E[t2].Shield;
                g.Run(g.R.TickHz * 3, 0);
                float lost = full - g.S.E[t].Shield - g.S.E[t2].Shield;
                if (k == 0) hurt = lost; else still = lost;
            }
            Assert.True(hurt > 0f, "the swinging saw never reached the targets");
            Assert.Equal(0f, still);
        }

        // ARC-R268“铁笼抓能源动物时需要一个前摇，有判定范围，套住了才算抓住”
        [Fact]
        public void TheCageNeedsAWindupAndOnlyCatchesAnAnimalItEncloses()
        {
            var g = Drive(animals: true);
            var at = g.Park();
            g.Run(g.R.TickHz * 2, 0);
            var appeared = g.L.Of(MatchEventType.AnimalAppeared);
            Assert.Single(appeared);
            int a = appeared[0].A;
            Put(g.S, a, at.X - 6f, at.Z);                                     // 铁笼挂在车尾（-1.85 米）：离它 4 米多，扔得到
            g.Run(2, InputCmd.Light);
            var cage = g.L.Of(MatchEventType.VehicleCage);
            Assert.Single(cage);
            Assert.Equal(Cage, cage[0].B); Assert.Equal(0, cage[0].C); Assert.Equal(a, cage[0].D);
            Assert.InRange(cage[0].X, at.X - 6.05f, at.X - 5.95f);
            // 前摇当中被挪开了：落下来没套住
            Put(g.S, a, at.X - 6f, at.Z + 3f);
            int windup = (int)Math.Round(g.R.Vehicles.CageWindupSec * g.R.TickHz);
            g.Run(windup - 2, 0);
            Assert.Single(g.L.Of(MatchEventType.VehicleCage));                   // 还没落下
            g.Run(3, 0);
            cage = g.L.Of(MatchEventType.VehicleCage);
            Assert.Equal(2, cage.Count); Assert.Equal(2, cage[1].C);
            Assert.True(g.S.E[a].Alive);
            // 冷却好了再扔，这回它没动：套住了，算这名玩家抓到的
            g.Run(g.R.TickHz * 4, InputCmd.Light);
            g.Run(windup + 2, 0);
            cage = g.L.Of(MatchEventType.VehicleCage);
            Assert.Equal(1, cage[cage.Count - 1].C);
            Assert.False(g.S.E[a].Alive);
            var cap = g.L.Of(MatchEventType.AnimalCaptured);
            Assert.Single(cap); Assert.Equal(g.P, cap[0].A); Assert.Equal(a, cap[0].B);
            Assert.Equal(1, g.S.AnimalsCaptured);
        }
    }

}
