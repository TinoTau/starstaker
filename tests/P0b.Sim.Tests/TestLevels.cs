// 只有测试用的两张关卡：星球、壳房间各一间的最小样子。原来是旧关卡编辑器列表里的“曲面房间”“曲面方块”，旧编辑器删掉时从游戏里拿出来（STN-R156）。
using System;

namespace StarStaker.Sim.Tests
{
    static class TestLevels
    {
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
    }
}
