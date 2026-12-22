// 测试共用：按名字找建筑零件库里的零件（原来二十来个测试类各写一份，r614 合到这里）。用的地方写 using static StarStaker.Sim.Tests.FortPieces。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    static class FortPieces
    {
        /// <summary>建筑零件库（VehicleEditor.FortCatalogue）里叫 name 的是第几件；没有就是测试写错了。</summary>
        public static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
    }
}
