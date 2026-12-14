// 手写的内部关卡（测试关、机关一览、箱庭测试关……）（2026-12-14 原样拆出：代码文件不超过 500 行）
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    /// <summary>内置的关卡蓝图（都是测试用的；正式的官方关卡以后也放这里或者从文件读）。</summary>
    public static class Levels
    {
        static BlueprintPart Slab(float x0, float x1, float y0, float y1, float z, float hz)
        {
            return new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, z), Half = new Vec3((x1 - x0) * 0.5f, (y1 - y0) * 0.5f, hz) };
        }

        /// <summary>
        /// 横版的测试关（手写的，只为了试“能进去、能走完”和每一种机关，不是正式关卡）。64 米见方的场地，关卡在 z = 32 的平面上，沿 +x 走。
        /// 地板的顶面在 2 米高，掉到 0.5 米以下算失败。依次是：起点 → 一个 2.5 米宽的缺口（跳过去）→ 一根来回扫的杆（碰到扣护盾）→ 两级台阶（每级 1 米，要跳）→
        /// 检查点，旁边一个开关、一把钥匙 → 一个 8 米宽的缺口，对面停着一块板，打一下开关它才开过来（再打一下停住）→ 一扇锁着的门（带着钥匙走到跟前就开）→
        /// 一堵 1 米高的矮墙（跳过去）→ 检查点 → 一块压力板（踩过一次就一直通）→ 一段坡道上到 4.5 米高的平台 → 一扇门（压力板通了才开）→ 终点。
        /// 所有方块体在纵深方向都是 3 米厚（平面两侧各 1.5 米）；尺寸全部是占位。
        /// </summary>
        public static LevelBlueprint SideTest()
        {
            const float z = 32f, hz = 1.5f, top = 2f;
            float rampRun = 6f, rampRise = 2.5f, rampLen = (float)Math.Sqrt(rampRun * rampRun + rampRise * rampRise) * 0.5f;
            float rampDeg = (float)(Math.Atan2(rampRise, rampRun) * 180.0 / Math.PI);
            return new LevelBlueprint
            {
                Name = "side-test", Version = 3, Side = true, PlaneZ = z, FailBelowY = 0.5f, Size = 64f,
                Start = new Vec3(6f, top, z),
                Checkpoints = new[] { new Vec3(27.5f, top + 2f, z), new Vec3(45.5f, top + 2f, z) },
                Goal = new Vec3(57f, top + 2f + rampRise, z),
                Solids = new[]
                {
                    Slab(4f, 12f, 0f, top, z, hz),                 // 0 起点的地板
                    Slab(14.5f, 22f, 0f, top, z, hz),              // 1 缺口（12 到 14.5）之后
                    Slab(22f, 25f, 0f, top + 1f, z, hz),           // 2 第一级台阶
                    Slab(25f, 30f, 0f, top + 2f, z, hz),           // 3 第二级台阶，上面是第一个检查点
                    Slab(38f, 48f, 0f, top + 2f, z, hz),           // 4 大缺口（30 到 38）之后
                    Slab(42f, 43f, top + 2f, top + 3f, z, hz),     // 5 矮墙：1 米高（标准跳跃高度 1.2 米）
                    // 6 坡道：沿 +x 升高，下端接着 48 处的地板顶面，上端接着平台
                    new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(48f + rampRun * 0.5f, top + 2f + rampRise * 0.5f - 0.2f, z), Half = new Vec3(rampLen, 0.2f, hz), Roll = rampDeg },
                    Slab(54f, 60f, 0f, top + 2f + rampRise, z, hz),   // 7 终点的平台
                    Slab(55f, 55.6f, top + 2f + rampRise, top + 2f + rampRise + 3.5f, z, hz),   // 8 终点前的门：3.5 米高，跳不过去
                    Slab(40f, 40.6f, top + 2f, top + 2f + 3.5f, z, hz),                         // 9 大缺口之后锁着的门：要钥匙
                },
                Movers = new[]
                {
                    // 大缺口里的板：3 米长，顶面与两边齐平，12 秒一个来回；一开始停在对面，由开关控制
                    new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -0.2f, 0f), Half = new Vec3(1.5f, 0.2f, hz) } },
                        A = new Vec3(36.4f, top + 2f, z), B = new Vec3(31.6f, top + 2f, z), PeriodSec = 12f },
                },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Switch, Pos = new Vec3(26.5f, top + 2f + 0.8f, z), Radius = 0.6f },      // 0：第二级台阶上的开关，齐腰高。离缺口 3.5 米：近战出手会往前突进，放在缺口边上会冲下去
                    new MechPart { Kind = MechKind.Platform, Mover = 0, Inputs = new[] { 0 } },                              // 1：缺口里的板
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(46.8f, top + 2f, z), Radius = 0.8f, Latch = true }, // 2：第二个检查点后面的压力板
                    new MechPart { Kind = MechKind.Door, Solid = 8, Inputs = new[] { 2 } },                                  // 3：终点前的门
                    new MechPart { Kind = MechKind.Key, Pos = new Vec3(28.8f, top + 2f + 0.6f, z), Radius = 0.7f },          // 4：钥匙，在上板之前的台阶上
                    new MechPart { Kind = MechKind.Door, Solid = 9, Inputs = new[] { 4 } },                                  // 5：大缺口之后锁着的门
                    // 6：第一个缺口之后来回扫的一根杆：0.6 米宽、1.2 米高，3 秒一个来回，碰一下扣 60 护盾（标准护盾 300）
                    new MechPart { Kind = MechKind.Hazard, Half = new Vec3(0.3f, 0.6f, hz), Weapon = MatchRuleSet.WeaponTrapBar, PeriodSec = 3f,
                        Track = new SolidTrack { A = new Vec3(16.5f, top + 0.6f, z), B = new Vec3(20.5f, top + 0.6f, z) } },
                },
            };
        }

        /// <summary>
        /// 只给自动测试用的一小段横版：一块地板，上面一块“踩着才通”的压力板，旁边一台升降机——通了升到 3 米高停住，断了自己降回来（MechPart.Return）。
        /// </summary>
        /// <summary>
        /// 箱子与能源光束的测试关（ARC-R73、R74）。从左到右：
        ///   一只箱子、一块要一直压着才通的压力板、第一扇门——把箱子推到板上，门就一直开着，人从箱子上跳过去；
        ///   一台朝右的发射器、一面镜子（平时把光束反到天上）、一个打一下就翻的开关（让镜子转过去，把光束反到下面的接收器上）、第二扇门。
        /// 尺寸全是占位。
        /// </summary>
        /// <summary>
        /// 机关一览（用户 2026-12-12 16:57：“生成一个包含各种机关的关卡，让我试一下手感”）：一条平路，沿路每隔十来米摆一样机关，中间有检查点。
        /// 是用关卡编辑器的那一套摆出来的（所以在编辑器里打开能接着改）。全是占位的摆法，只为了挨个试手感，不是一张正式的关卡。
        /// 默认带剑进去（磁铁只吸带近战武器的人）。从左到右：
        ///   10 至 22 米  踩过就一直通的压力板 → 门
        ///   24 至 36 米  弹跳垫、上面一块台子；低重力的范围
        ///   38 至 56 米  检查点；往上吹的气流；滑轨
        ///   58 至 72 米  摆荡点；两级台阶、跷跷板
        ///   74 至 86 米  检查点；颠倒重力的范围，上面是天花板
        ///   88 至 106 米 天花板下的磁条；磁性开关 → 门（门就在开关的范围里）
        ///   108 至 124 米 检查点；尖刺、上下扫的横杆、一块挡弹丸的方块、朝左打的射击装置
        ///   125 至 150 米 检查点；两级台阶和一辆车（从台阶上走下去落在车顶上）；一个巡逻的守卫、一个隐形的守卫
        ///   158 至 190 米 检查点；缺口上三块隐形的平台；传送装置；终点
        /// </summary>
        /// <summary>
        /// 两个房间的测试关（箱庭；ARC-R142、R143）：房间 1 里有起点、一块踩过就一直通的压力板、传送装置的一头；
        /// 房间 2 里有传送装置的另一头、一扇由房间 1 那块压力板打开的门（跨房间联动）、门后面是终点。全是占位摆法。
        /// </summary>
        public static LevelBlueprint RoomsTest()
        {
            var ed = new LevelEditor { Name = "rooms-test", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named " + name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            const float top = 2f;
            foreach (float cx in new[] { 16f, 60f })
                for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", cx - 4f + 8f * i, top - 1f, 12f + 8f * j);   // 每个房间一块 16 x 16 的地面
            at("room 24x10", 16f, 6f, 16f); at("room 24x10", 60f, 6f, 16f);
            at("START", 11f, top + 0.9f, 11f);
            var plate = at("plate (stays)", 16f, top + 0.07f, 20f);
            var tp = at("teleporter", 21f, top + 0.1f, 16f);
            ed.MoveEnd(tp.Id, 55f, top, 16f);
            var door = at("door", 62f, top + 1.75f, 16f);
            at("GOAL", 65f, top + 0.9f, 16f);
            string why = ed.Connect(plate.Id, door.Id);
            if (why != null) throw new InvalidOperationException(why);
            return ed.ToBlueprint();
        }

        /// <summary>
        /// 星球、壳房间的测试关（ARC-R155 第 2 步）：三个“room 24x10”——平地（1 号）、星球（2 号）、壳（3 号），球的半径 5 米（盒子上下的半宽）。
        /// 起点在平地上；两个传送装置分别通到星球的 -X 一侧、壳底部的内壁上方。检查点在星球的 +X 一侧，终点在星球的 +Z 一侧。
        /// 星球、壳房间里的东西由编辑器贴着球面摆（ARC-R165）。
        /// </summary>
        public static LevelBlueprint CurvedRoomsTest()
        {
            var ed = new LevelEditor { Name = "curved-rooms", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named " + name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            const float top = 2f;
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", 12f + 8f * i, top - 1f, 12f + 8f * j);
            at("room 24x10", 16f, 6f, 16f);
            var planet = at("room 24x10", 60f, 6f, 16f); ed.NextFloor(planet.Id);                         // 星球
            var shell = at("room 24x10", 60f, 6f, 60f); ed.NextFloor(shell.Id); ed.NextFloor(shell.Id);   // 壳
            at("START", 11f, top + 0.9f, 11f);
            var toPlanet = at("teleporter", 21f, top + 0.1f, 16f); ed.MoveEnd(toPlanet.Id, 54.6f, 6f, 16f);   // 落在星球的 -X 一侧（贴着球面）
            var toShell = at("teleporter", 21f, top + 0.1f, 22f); ed.MoveEnd(toShell.Id, 60f, 1.5f, 60f);      // 落在壳的底部（贴着内壁）
            at("checkpoint", 66f, 6f, 16f);   // 星球的 +X 一侧
            at("GOAL", 60f, 6f, 22f);          // 星球的 +Z 一侧
            return ed.ToBlueprint();
        }

        /// <summary>
        /// 球面房间里的方块的测试关（ARC-R156、R158 第 3 步）：上面那张关，星球的 -Z 一侧绕着赤道摆三块（中间一块 2 x 2 x 2，两边各一块 2 x 1 x 2，跳得上去），
        /// 壳的内壁上摆两块。传送装置落点、检查点、终点附近空着。
        /// </summary>
        public static LevelBlueprint CurvedBlocksTest()
        {
            var bp = CurvedRoomsTest();
            bp.Name = "curved-blocks";
            Func<Vec3, Vec3, float, BlueprintPart> block = (pos, half, yaw) => new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = pos, Half = half, Yaw = yaw };
            var more = new System.Collections.Generic.List<BlueprintPart>(bp.Solids)
            {
                block(new Vec3(60f, 6f, 10f), new Vec3(1f, 1f, 1f), 0f),            // 星球 -Z：中心离球面 1 米（2 米高）
                block(new Vec3(63.889f, 6f, 12.111f), new Vec3(1f, 0.5f, 1f), 45f),     // 星球 +X -Z 之间：离球面 0.5 米（1 米高）
                block(new Vec3(56.111f, 6f, 12.111f), new Vec3(1f, 0.5f, 1f), -45f),    // 星球 -X -Z 之间
                block(new Vec3(60f, 6f, 55.5f), new Vec3(1.5f, 0.5f, 1f), 0f),      // 壳的 -Z 内壁上（离内壁 0.5 米）
                block(new Vec3(64.5f, 6f, 60f), new Vec3(1f, 0.5f, 1.5f), 0f),      // 壳的 +X 内壁上
            };
            bp.Solids = more.ToArray();
            return bp;
        }

        /// <summary>
        /// 球面房间里的机关的测试关（ARC-R167）：一个半径 20 米的星球（球心 (60, 24, 60)），传送装置落在它的 -X 一侧。
        /// 星球上四组“触发器 → 门”：常亮的压力板、钥匙卡、开关（近战打）、感应器，各开一扇门（门在星球上是弯方块）；下半边一块沿弧来回走的平台；
        /// 箱子、射击装置、发射器到接收器的光束、开关控制的一块会涨的水；终点在星球底下。
        /// </summary>
        public static LevelBlueprint CurvedMechsTest()
        {
            var ed = new LevelEditor { Name = "curved-mechs", Side = false, Size = 96f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named " + name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            Func<string, float, float, float, EditItem> onPlanet = (name, ax, ay, az) =>
            {
                float n = (float)Math.Sqrt(ax * ax + ay * ay + az * az);
                return at(name, 60f + ax / n * 20f, 24f + ay / n * 20f, 60f + az / n * 20f);
            };
            const float top = 2f;
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", 12f + 8f * i, top - 1f, 12f + 8f * j);
            at("room 24x10", 16f, 6f, 16f);
            var planet = at("room 24x10", 60f, 24f, 60f); planet.HalfX = 20f; planet.HalfY = 20f; planet.HalfZ = 20f; ed.NextFloor(planet.Id);
            at("START", 11f, top + 0.9f, 11f);
            var tp = at("teleporter", 21f, top + 0.1f, 16f); ed.MoveEnd(tp.Id, 41f, 24f, 60f);
            Wire(ed, onPlanet("plate (stays)", -1f, 1f, 0.15f), onPlanet("door", -0.3f, 1f, 0.7f));
            Wire(ed, onPlanet("key", -1f, 1f, -1f), onPlanet("door", 1f, 1f, 0f));
            Wire(ed, onPlanet("switch", -0.3f, 1f, -0.7f), onPlanet("door", 1f, 1f, -1f));
            Wire(ed, onPlanet("sensor", 0.7f, 1f, 0.7f), onPlanet("door", 1f, 0.4f, 1f));
            // 一块自己来回走的平台（ARC-R166）：从星球下半边 +Z 一侧沿弧走到 -Z 一侧（经过最低点）
            var plat = onPlanet("platform", 0f, -1f, 1f); plat.Sec = 12f;
            float n = (float)Math.Sqrt(2f); ed.MoveEnd(plat.Id, 60f, 24f - 20f / n, 60f - 20f / n);
            // 箱子（在传送装置落点旁边，推着沿弧走）
            onPlanet("crate", -1f, 0.3f, 0.5f);
            // 射击装置（瞄着人，弹丸沿弧飞）
            onPlanet("shooter", -0.4f, -0.5f, -1f);
            // 能源光束：发射器朝它的长边方向（关卡 X 投到那里）照，沿赤道约 6 米弧长外是接收器
            float phi0 = (float)Math.Atan2(-0.2f, 1f), phi1 = phi0 + 6f / 20f;
            onPlanet("emitter", -0.2f, 0f, 1f);
            onPlanet("receiver", (float)Math.Sin(phi1), 0f, (float)Math.Cos(phi1));
            // 一块会涨的水（开关通了涨 2 米，与平台同一套；ARC-R171）
            var water = onPlanet("water 6x6", 0.6f, -1f, -0.4f);
            float wn = (float)Math.Sqrt(0.36f + 1f + 0.16f), wr = 20f + 1.5f + 2f;
            ed.MoveEnd(water.Id, 60f + 0.6f / wn * wr, 24f - 1f / wn * wr, 60f - 0.4f / wn * wr);
            Wire(ed, onPlanet("switch", 0.9f, -1f, -0.1f), water);
            onPlanet("GOAL", -0.5f, -1f, 0f);   // 终点在星球底下（原来在赤道上，一下就走到了）
            return ed.ToBlueprint();
        }

        /// <summary>
        /// 多星球穿梭的测试关（ARC-R129；ARC-R185：传送门的逻辑和跨房间联动一样，就是两头在不同房间的传送装置）：
        /// 起点所在的平地房间 → 星球甲（半径 15）→ 星球乙（半径 10）→ 壳（半径 14，站在里面），终点在壳里。每一段都是两头都能进的传送装置。
        /// </summary>
        public static LevelBlueprint PlanetsTest()
        {
            var ed = new LevelEditor { Name = "planets", Side = false, Size = 180f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named " + name); };
            Func<string, float, float, float, EditItem> at = (name, x, y, z) => ed.Place(piece(name), x, y, z);
            Func<Vec3, float, float, float, float, Vec3> onSphere = (c, r, ax, ay, az) => { float n = (float)Math.Sqrt(ax * ax + ay * ay + az * az); return c + new Vec3(ax / n * r, ay / n * r, az / n * r); };
            Func<Vec3, float, RoomFloor, EditItem> sphere = (c, r, floor) =>
            {
                var room = at("room 24x10", c.X, c.Y, c.Z); room.HalfX = r; room.HalfY = r; room.HalfZ = r;
                while (room.Floor != floor) ed.NextFloor(room.Id);
                return room;
            };
            const float top = 2f;
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) at("floor 8x2", 12f + 8f * i, top - 1f, 12f + 8f * j);
            at("room 24x10", 16f, 6f, 16f);
            Vec3 a = new Vec3(60f, 30f, 60f), b = new Vec3(130f, 30f, 60f), c3 = new Vec3(60f, 30f, 140f);
            const float ra = 15f, rb = 10f, rc = 14f;
            sphere(a, ra, RoomFloor.Planet); sphere(b, rb, RoomFloor.Planet); sphere(c3, rc, RoomFloor.Shell);
            at("START", 11f, top + 0.9f, 11f);
            Action<Vec3, Vec3> gate = (from, to) => { var tp = at("teleporter", from.X, from.Y, from.Z); ed.MoveEnd(tp.Id, to.X, to.Y, to.Z); };
            gate(new Vec3(21f, top + 0.1f, 16f), onSphere(a, ra, -1f, 0f, 0f));                       // 平地 → 星球甲
            gate(onSphere(a, ra, 1f, 0f, 0f), onSphere(b, rb, -1f, 0f, 0f));                           // 星球甲 → 星球乙
            gate(onSphere(b, rb, 1f, 0f, 0f), onSphere(c3, rc, 0f, -1f, 0f));                          // 星球乙 → 壳（落在壳的底上，站在里面）
            var g = onSphere(c3, rc, 0f, -1f, 0.6f); at("GOAL", g.X, g.Y, g.Z);                        // 终点在壳里
            return ed.ToBlueprint();
        }

        public static LevelBlueprint Showcase()
        {
            const float top = 4f;   // 地板顶面
            var ed = new LevelEditor { Name = "showcase", Size = 200f };
            Func<string, int> piece = name => { for (int k = 0; k < LevelEditor.Catalogue.Length; k++) if (LevelEditor.Catalogue[k].Name == name) return k; throw new InvalidOperationException("no editor piece named '" + name + "'"); };
            // 放在地板上的件（脚底吸到地板顶面）；放在指定高度的件（y 是它的中心）
            Func<string, float, EditItem> onFloor = (name, x) => ed.Place(piece(name), x, top + LevelEditor.Catalogue[piece(name)].HalfY);
            Func<string, float, float, EditItem> at = (name, x, y) => ed.Place(piece(name), x, y);
            // 地板：从 6 米到 190 米，166 到 174 米留一个缺口（上面是隐形的平台）
            for (int k = 0; k <= 22; k++) if (k != 20) at("floor 8x2", 10f + 8f * k, top - 1f);
            onFloor("START", 7f);
            // 压力板 → 门
            var plate = onFloor("plate (stays)", 12f); var door = onFloor("door", 20f);
            Wire(ed, plate, door);
            // 弹跳垫、台子、低重力
            onFloor("bounce pad", 26f); at("ledge 3x0.5", 30f, 8f);
            at("low gravity", 34f, top + 3f);
            // 气流（朝上）、滑轨
            onFloor("checkpoint", 38f);
            at("wind (fan)", 43f, top + 3f);   // 目录里的气流本来就是朝上吹的
            var rail = at("rail (slide)", 47f, top + 0.2f); ed.MoveEnd(rail.Id, 55f, top + 0.2f);
            // 摆荡点、跷跷板
            at("swing point", 60f, top + 5f);
            at("block 1x1", 61.5f, top + 0.5f); at("block 2x2", 63f, top + 1f);   // 两级台阶，走上跷跷板的一头
            at("seesaw", 68f, top + 1.8f);
            // 颠倒重力，上面是天花板
            onFloor("checkpoint", 74f);
            at("gravity (upside down)", 80f, top + 3f);
            at("ledge 3x0.5", 78.5f, top + 6.25f); at("ledge 3x0.5", 81.5f, top + 6.25f);
            // 磁条、磁性开关 → 门
            var strip = at("magnet strip", 90f, top + 3.2f); ed.MoveEnd(strip.Id, 100f, top + 3.2f);
            // 磁性开关是“人在跟前才通”：门就立在它的范围里，带剑的人走过去门开着、过去了门在身后关上
            var magSwitch = at("magnet switch", 104f, top + 1.5f); var door2 = onFloor("door", 104f);
            Wire(ed, magSwitch, door2);
            // 陷阱
            onFloor("checkpoint", 108f);
            onFloor("spikes", 112f);
            var bar = at("hazard bar", 116f, top + 0.6f); ed.MoveEnd(bar.Id, 116f, top + 4f);
            at("block 1x1", 119f, top + 0.5f);                                  // 挡住弹丸：弹丸只在这块方块和装置之间飞，检查点那边打不到
            var shooter = at("shooter", 123f, top + 0.6f); for (int k = 0; k < 4; k++) ed.Rotate(shooter.Id);
            // 车、守卫
            onFloor("checkpoint", 125f);
            at("block 1x1", 126.5f, top + 0.5f); at("block 2x2", 128f, top + 1f);   // 两级台阶，从上面走下去落在车顶上
            onFloor("car (placeholder)", 130f);
            var patrol = onFloor("guard patrol (melee)", 138f); ed.MoveEnd(patrol.Id, 146f, top);
            onFloor("guard (melee, cloaked)", 149f);
            // 隐形的平台、传送装置、终点
            onFloor("checkpoint", 158f);
            at("ledge 3x0.5 (hidden)", 167.5f, top - 0.25f); at("ledge 3x0.5 (hidden)", 170.5f, top - 0.25f); at("ledge 3x0.5 (hidden)", 173.5f, top - 0.25f);
            var tele = onFloor("teleporter", 177f); ed.MoveEnd(tele.Id, 183f, top);
            onFloor("GOAL", 187f);
            var problems = ed.Problems();
            if (problems.Count > 0) throw new InvalidOperationException("the showcase level is not valid: " + string.Join("; ", problems.ToArray()));
            return ed.ToBlueprint();
        }

        /// <summary>
        /// 箱庭的第一张测试关（IW-007：“3D 箱庭，可包含多层房间、隐藏路线、跳跳乐、机关及战斗”；ARC-R14：功能设施的内部世界是箱庭）。
        /// 不锁平面：人可以前后左右走。全是占位的摆法，只为了验证“同一套方块体和机关在不锁平面的关卡里照样成立”。
        ///   底层：一整块地面（4 到 44 米见方，顶面 2 米）。起点在西北角。东南边有一个来回巡逻的守卫，守着一块踩过就一直通的压力板。
        ///   楼梯：三级台阶（每级高 1 米），上到二层。楼梯顶上是检查点。
        ///   二层（顶面 5 米，压在底层的东北角上面，下面还能走人）：西边一块楼板，尽头是一扇门（压力板开）；
        ///         门后面是一段空当，中间两块垫脚石（跳跳乐）；空当对面是东边一小块楼板，终点在上面。
        ///   隐藏路线：从楼梯顶上往东有一条隐形的走道，绕过门和空当，直接通到东边那块楼板。
        /// </summary>
        public static LevelBlueprint BoxTest()
        {
            Func<float, float, float, float, float, float, BlueprintPart> slab = (x0, x1, y0, y1, z0, z1) => new BlueprintPart
            {
                Class = PartClass.Wall, Group = -1, Pos = new Vec3((x0 + x1) * 0.5f, (y0 + y1) * 0.5f, (z0 + z1) * 0.5f), Half = new Vec3((x1 - x0) * 0.5f, (y1 - y0) * 0.5f, (z1 - z0) * 0.5f),
            };
            const float ground = 2f, upper = 5f;
            var solids = new[]
            {
                slab(4f, 44f, 0f, ground, 4f, 44f),                 // 0 底层地面
                slab(26f, 30f, ground, 3f, 26f, 28f),               // 1 台阶 1
                slab(26f, 30f, ground, 4f, 24f, 26f),               // 2 台阶 2
                slab(26f, 30f, ground, upper, 20f, 24f),            // 3 台阶 3（楼梯顶，接着二层）
                slab(24f, 34f, upper - 0.4f, upper, 4f, 20f),       // 4 二层西边的楼板（下面净高 2.6 米）
                slab(33.7f, 34.3f, upper, upper + 3f, 4f, 20f),     // 5 门（压力板开）
                slab(35.8f, 37f, upper - 0.4f, upper, 11f, 13f),    // 6 垫脚石
                slab(38.4f, 39.6f, upper - 0.4f, upper, 11f, 13f),  // 7 垫脚石
                slab(41f, 44f, upper - 0.4f, upper, 4f, 20f),       // 8 二层东边的楼板（终点）
                slab(30f, 44f, upper - 0.4f, upper, 20f, 23f),      // 9 隐形的走道（隐藏路线）
            };
            return new LevelBlueprint
            {
                Name = "box-test", Version = 1, Side = false, PlaneZ = 0f, FailBelowY = 0.5f, Size = 48f,
                Start = new Vec3(8f, ground, 8f), Goal = new Vec3(42.5f, upper, 8f),
                Checkpoints = new[] { new Vec3(28f, upper, 22f) },
                Solids = solids, HiddenSolids = new[] { 9 },
                Guards = new[] { new LevelGuard { Pos = new Vec3(36f, ground, 38f), Patrols = true, PatrolTo = new Vec3(26f, ground, 38f) } },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(36f, ground, 32f), Radius = 1f, Latch = true },   // 0 压力板：踩过就一直通
                    new MechPart { Kind = MechKind.Door, Pos = new Vec3(34f, upper, 12f), Solid = 5, Inputs = new[] { 0 } },   // 1 二层的门
                },
            };
        }

        static void Wire(LevelEditor ed, EditItem from, EditItem to)
        {
            string why = ed.Connect(from.Id, to.Id);
            if (why != null) throw new InvalidOperationException("the showcase level could not wire " + from.Kind + " to " + to.Kind + ": " + why);
        }

        public static LevelBlueprint PuzzleTest()
        {
            const float z = 32f, top = 2f;
            return new LevelBlueprint
            {
                Name = "puzzle-test", Version = 1, Side = true, PlaneZ = z, FailBelowY = 0.5f, Size = 64f,
                Start = new Vec3(6f, top, z), Goal = new Vec3(54f, top, z),
                Checkpoints = new[] { new Vec3(24f, top, z) },
                Solids = new[]
                {
                    Slab(4f, 60f, 0f, top, z, 1.5f),
                    Slab(20f, 20.6f, top, top + 3.5f, z, 1.5f),    // 1：第一扇门
                    Slab(44f, 44.6f, top, top + 3.5f, z, 1.5f),    // 2：第二扇门
                },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Crate, Pos = new Vec3(10f, top, z), Half = new Vec3(0.5f, 0.5f, 0.5f) },
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(16f, top, z), Radius = 0.8f },
                    new MechPart { Kind = MechKind.Door, Solid = 1, Inputs = new[] { 1 } },
                    new MechPart { Kind = MechKind.Switch, Pos = new Vec3(30f, top + 1f, z), Radius = 0.5f },
                    new MechPart { Kind = MechKind.Emitter, Pos = new Vec3(26f, top + 4.5f, z) },
                    new MechPart { Kind = MechKind.Mirror, Pos = new Vec3(38f, top + 4.5f, z), Half = new Vec3(0.7f, 0.06f, 0.7f), Turn = new Vec3(0f, 0f, 45f), TurnOn = new Vec3(0f, 0f, -45f), Inputs = new[] { 3 } },
                    new MechPart { Kind = MechKind.Receiver, Pos = new Vec3(38f, top + 0.5f, z), Radius = 0.4f },
                    new MechPart { Kind = MechKind.Door, Solid = 2, Inputs = new[] { 6 } },
                },
            };
        }

        public static LevelBlueprint LiftTest()
        {
            const float z = 32f, top = 2f;
            return new LevelBlueprint
            {
                Name = "lift-test", Version = 1, Side = true, PlaneZ = z, FailBelowY = 0.5f, Size = 64f,
                Start = new Vec3(6f, top, z), Goal = new Vec3(18f, top + 30f, z),
                Solids = new[] { Slab(4f, 20f, 0f, top, z, 1.5f) },
                Movers = new[]
                {
                    new LevelMover { Parts = new[] { new BlueprintPart { Class = PartClass.Wall, Group = -1, Pos = new Vec3(0f, -0.2f, 0f), Half = new Vec3(1.5f, 0.2f, 1.5f) } },
                        A = new Vec3(21.6f, top, z), B = new Vec3(21.6f, top + 3f, z), PeriodSec = 6f },
                },
                Mech = new[]
                {
                    new MechPart { Kind = MechKind.Plate, Pos = new Vec3(10f, top, z), Radius = 0.8f },
                    new MechPart { Kind = MechKind.Platform, Mover = 0, Return = true, Inputs = new[] { 0 } },
                },
            };
        }
    }
}
