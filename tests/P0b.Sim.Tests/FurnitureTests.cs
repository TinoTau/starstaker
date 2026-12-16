// 设施屋里的家具（ARC-R445、R446）：玩家在蓝图编辑时自己摆；只是画面。另：摞着的建筑落到产区跟着脚下那一栋放、机器人落在空中堡垒底下的地面上（r320）。
using System;
using Xunit;

namespace StarStaker.Sim.Tests
{
    public class FurnitureTests
    {
        static readonly MatchRuleSet R = MatchRuleSet.Create("pve-zone");
        static readonly Terrain Ground = ZoneFort.Ground(R);
        static int Piece(string name) { int k = Array.FindIndex(VehicleEditor.FortCatalogue, p => p.Name == name); Assert.True(k >= 0, name); return k; }
        static Vec3 V(float x, float y, float z) { return new Vec3(x, y, z); }
        static float Wall { get { return R.Pve.Fort.Command.WallThick; } }
        static float Scale { get { return R.Pve.Fort.Command.Scale; } }

        static VehicleEditor Fort(out int energy, out int command, out int bar)
        {
            var e = new VehicleEditor(true) { Name = "furnished fort" };
            energy = e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            command = e.PlaceOnGround(Piece("command room"), 0f, 12f, 0f, 0f, 0f);
            bar = e.PlaceOnGround(Piece("bar"), 6f, 0f, 0f, 0f, 0f);
            return e;
        }

        // 目录里有二十来种占位家具，词不重样；摆一件：吸到格子上、整件夹在屋里；转 90 度占的地方跟着换；指挥室和不是设施的不能摆；一座设施最多 24 件
        [Fact]
        public void ThePlayerFurnishesAFacilityFromACatalogueOfPlaceholders()
        {
            Assert.InRange(Furnishings.All.Length, 15, 40);
            for (int a = 0; a < Furnishings.All.Length; a++) for (int b = a + 1; b < Furnishings.All.Length; b++) Assert.NotEqual(Furnishings.All[a].Word, Furnishings.All[b].Word);
            int energy, command, bar; var e = Fort(out energy, out command, out bar);
            Assert.True(e.CanFurnish(bar)); Assert.True(e.CanFurnish(energy)); Assert.False(e.CanFurnish(command));
            int counter = Furnishings.IndexOfWord("counter"), stool = Furnishings.IndexOfWord("stool");
            int k = e.AddFurniture(bar, counter, -1.13f, 0.6f, 0, Wall, Scale);
            Assert.Equal(0, k); Assert.Equal(-1.25f, e.Furniture[k].X); Assert.Equal(0.5f, e.Furniture[k].Z);   // 吸到 0.25 米的格子上
            // 摆到墙外去：夹回屋里（整件在净空以内）
            int far = e.AddFurniture(bar, counter, 9f, 9f, 0, Wall, Scale);
            float hx, hz; Furnishings.Extent(e.Furniture[far], Scale, out hx, out hz);
            float inX = e.Parts[bar].Half.X - Wall, inZ = e.Parts[bar].Half.Z - Wall;
            Assert.True(e.Furniture[far].X + hx <= inX + 1e-4f); Assert.True(e.Furniture[far].Z + hz <= inZ + 1e-4f);
            // 转 90 度：长的一边换了方向
            float hx0 = hx, hz0 = hz;
            e.MoveFurniture(far, 0f, 0f, 1, Wall, Scale);
            Furnishings.Extent(e.Furniture[far], Scale, out hx, out hz);
            Assert.Equal(hz0, hx, 4); Assert.Equal(hx0, hz, 4);
            // 点在它身上找得到它；拿掉
            Assert.Equal(far, e.FurnitureAt(bar, 0f, 0f, Scale)); Assert.Equal(-1, e.FurnitureAt(bar, 2.2f, 2.2f, Scale));
            e.RemoveFurniture(far);
            Assert.Equal(1, e.FurnitureIn(bar));
            Assert.Equal(-1, e.AddFurniture(command, stool, 0f, 0f, 0, Wall, Scale));          // 指挥室里的东西是固定的
            for (int n = 0; n < 40; n++) e.AddFurniture(bar, stool, -2f + (n % 8) * 0.5f, -2f + (n / 8) * 0.5f, 0, Wall, Scale);
            Assert.Equal(Furnishings.MaxPerFacility, e.FurnitureIn(bar));
            Assert.True(e.FortSpec(R).Valid, string.Join("; ", e.FortSpec(R).Problems.ToArray()));
        }

        // 家具写进蓝图文本（furn 行）、读回来一样、编辑器再打开还在；删掉那座设施家具跟着没、别的设施的家具编号跟着挪；
        // 手改成摆在屋外、摆进指挥室的蓝图不合规；没有家具的蓝图文本和原来一字不差
        [Fact]
        public void FurnitureIsSavedInTheBlueprintAndFollowsItsFacility()
        {
            int energy, command, bar; var e = Fort(out energy, out command, out bar);
            string plain = e.ToBlueprint().ToText();
            Assert.DoesNotContain("\nfurn ", plain);
            e.AddFurniture(bar, Furnishings.IndexOfWord("counter"), -1.25f, 0.5f, 1, Wall, Scale);
            e.AddFurniture(energy, Furnishings.IndexOfWord("crate"), 1f, -1f, 0, Wall, Scale);
            var bp = e.ToBlueprint(); string text = bp.ToText();
            Assert.Contains("furn " + bar + " counter -1.25 0.5 1", text);
            Assert.StartsWith(plain, text);                                                    // 家具行加在后面，前面的一字不差
            var back = Blueprint.Parse(text);
            Assert.Equal(2, back.Furniture.Length); Assert.Equal(text, back.ToText());
            Assert.NotEqual(Blueprint.Parse(plain).ContentId(), back.ContentId());
            var again = VehicleEditor.FromBlueprint(back);
            Assert.Equal(2, again.Furniture.Count);
            // 删掉能源设施（它排在酒吧前面）：它的箱子没了，酒吧的柜台还在、编号往前挪了一位
            again.Remove(energy);
            Assert.Single(again.Furniture); Assert.Equal(bar - 1, again.Furniture[0].Part);
            Assert.Equal(PartClass.Facility, again.Parts[again.Furniture[0].Part].Class); Assert.Equal(FacilityKind.Bar, again.Parts[again.Furniture[0].Part].Kind);
            // 手改的：摆在屋外、摆进指挥室、摆在不是设施的零件上——都不合规
            foreach (string bad in new[] { "furn " + bar + " counter 9 0 0\n", "furn " + command + " stool 0 0 0\n", "furn 99 stool 0 0 0\n" })
                Assert.False(FortSpec.Of(Blueprint.Parse(plain + bad), R, null).Valid);
            Assert.Throws<FormatException>(() => Blueprint.Parse(plain + "furn " + bar + " throne 0 0 0\n"));
        }

        // 对局里：摆了家具的设施屋里画的是玩家摆的那几件；没摆的还是种类表里固定的（能源设施有、酒吧没有）
        [Fact]
        public void TheRoomShowsThePlayersFurnitureOrTheBuiltInPropsWhenThereIsNone()
        {
            int energy, command, bar; var e = Fort(out energy, out command, out bar);
            e.AddFurniture(bar, Furnishings.IndexOfWord("counter"), -1.25f, 0.5f, 1, Wall, Scale);
            e.AddFurniture(bar, Furnishings.IndexOfWord("stool"), 0.5f, 0.5f, 0, Wall, Scale);
            string name = Forts.Register(e.ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            var t = new Simulation(r).Terrain;
            FacilityRoom barRoom = null, energyRoom = null;
            foreach (var room in t.FortRooms) { if (room.Kind == FacilityKind.Bar) barRoom = room; if (room.Kind == FacilityKind.Energy) energyRoom = room; }
            Assert.Equal(2, barRoom.Props.Length);
            var counter = Furnishings.All[Furnishings.IndexOfWord("counter")];
            Assert.Equal(-1.25f, barRoom.Props[0].X); Assert.Equal(counter.HalfZ, barRoom.Props[0].HalfX); Assert.Equal(counter.HalfX, barRoom.Props[0].HalfZ);   // 转了 90 度
            Assert.Equal(Facilities.Of(FacilityKind.Energy).Props.Length, energyRoom.Props.Length); Assert.True(energyRoom.Props.Length > 0);
            // 没摆家具的酒吧：空着（ARC-R445）
            int a, b, c; string bare = Forts.Register(Fort(out a, out b, out c).ToBlueprint(), R);
            var t2 = new Simulation(MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + bare } })).Terrain;
            foreach (var room in t2.FortRooms) if (room.Kind == FacilityKind.Bar) Assert.Empty(room.Props);
        }

        // 落到产区：家具跟着它的设施（新落的带着蓝图里的；再落一座别的，原来那座留着的设施家具还在）
        [Fact]
        public void FurnitureComesAlongWhenTheFortressIsPlacedInAZone()
        {
            int energy, command, bar; var e = Fort(out energy, out command, out bar);
            e.AddFurniture(bar, Furnishings.IndexOfWord("counter"), -1.25f, 0.5f, 1, Wall, Scale);
            var s0 = R.Factions[0].Spawn;
            var first = ZoneFort.Place(null, e.ToBlueprint(), s0.X + 60f, s0.Z, 0, true, R, Ground);
            Assert.True(first.Valid, string.Join("; ", first.Problems.ToArray()));
            Assert.Single(first.Result.Furniture);
            Assert.Equal(FacilityKind.Bar, first.Result.Parts[first.Result.Furniture[0].Part].Kind);
            var post = new VehicleEditor(true) { Name = "post" };
            post.PlaceOnGround(Piece("wall post 2 m"), 0f, 0f, 0f, 0f, 0f);
            var second = ZoneFort.Place(first.Result, post.ToBlueprint(), s0.X + 90f, s0.Z + 30f, 0, false, R, Ground);
            Assert.True(second.Valid, string.Join("; ", second.Problems.ToArray()));
            Assert.Single(second.Result.Furniture);
            Assert.Equal(FacilityKind.Bar, second.Result.Parts[second.Result.Furniture[0].Part].Kind);
        }

        // r320：不浮空的也一样——设施立在板上，落到不平的地上，设施跟着板放，底还贴着板的顶
        [Fact]
        public void AFacilityStandingOnASlabIsPlacedWithTheSlabOnUnevenGround()
        {
            var e = new VehicleEditor(true) { Name = "stacked" };
            e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("command room"), -14f, 12f, 0f, 0f, 0f);
            int slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 6f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));
            int bar = e.Attach(Piece("bar"), slab, n, hit, 0f, 0f, 0f);
            var s0 = R.Factions[0].Spawn; int found = 0;
            for (float dx = 30f; dx < 140f && found < 3; dx += 4f)
                for (float dz = -60f; dz <= 60f && found < 3; dz += 4f)
                {
                    float x = s0.X + dx, z = s0.Z + dz, lo = float.MaxValue, hi = float.MinValue;
                    for (float ax = -4f; ax <= 4f; ax += 1f) for (float az = -4f; az <= 4f; az += 1f) { float h = Ground.FieldHeight(x + 6f + ax, z + az); lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
                    if (hi - lo < 0.5f) continue;
                    var p = ZoneFort.Place(null, e.ToBlueprint(), x, z, 0, true, R, Ground);
                    if (!p.Valid) continue;
                    found++;
                    var bp = p.Result;
                    Assert.Equal(bp.Parts[slab].Pos.Y + bp.Parts[slab].Half.Y, bp.Parts[bar].Pos.Y - bp.Parts[bar].Half.Y, 3);
                }
            Assert.True(found > 0);
        }

        // r320：运兵舱落在空中堡垒底下——机器人落在地面上，不落进头顶浮着的屋子里
        [Fact]
        public void RobotsFromAPodLandOnTheGroundUnderAFloatingRoom()
        {
            var e = new VehicleEditor(true) { Name = "air fort pods" };
            e.PlaceOnGround(Piece("energy facility"), -14f, 0f, 0f, 0f, 0f);
            e.PlaceOnGround(Piece("robot workshop"), -14f, -10f, 0f, 0f, 0f);
            int slab = e.PlaceOnGround(Piece("slab 8 x 8 m"), 6f, 0f, 0f, 0f, 0f);
            Vec3 hit, n;
            Assert.Equal(slab, e.Ray(V(6f, 20f, 0f), V(0f, -1f, 0f), out hit, out n));
            e.Attach(Piece("command room"), slab, n, hit, 0f, 0f, 0f);
            Assert.Equal(slab, e.Ray(V(6f, 0.5f, 20f), V(0f, 0f, -1f), out hit, out n));
            e.Attach(Piece("float component (lifts what it is glued to)"), slab, n, hit, 0f, 0f, 0f);
            string name = Forts.Register(e.ToBlueprint(), R);
            var r = MatchRuleSet.Create("pve-zone", new MatchParams { Seed = 3, TerrainSeed = 1, CivLevel = 1, Party = 1, DynamicJoin = true, Tuning = new[] { "Pve.Fort.Layout=" + name } });
            r.Pve.Build.RobotCostCommon = 0; r.Pve.Build.RobotCostCore = 0;   // 这条测的不是机器人的价钱：车间出机器人不收素材（默认每台 2 普通 + 1 高级，从带进对局的仓库扣，TPL-R32 至 R34）
            r.Pve.SpawnBasePerSec = 0f; r.Pve.SpawnRampPerMin = 0f; r.Pve.EliteEverySec = 5e4f; r.Pve.Animals.FirstSec = 1e6f; r.Pve.HurricaneEverySec = 1e6f;
            var s = new Simulation(r); s.JoinPlayer(r.Pve.Defenders, MatchRuleSet.UnitRifle); var t = s.Terrain;
            for (int k = 0; k < 6; k++) s.Step();
            var b = t.Fort.Solids.Items[slab]; Vec2 under = new Vec2(b.Centre.X, b.Centre.Z);
            int landed = 0;
            for (int k = 0; k < 150 * r.TickHz && landed == 0; k++)
            {
                if (k % 30 == 0) s.SubmitDeployPod(r.Pve.Defenders, under, under);
                s.Step();
                for (int i = 0; i < s.Count; i++)
                    if (s.E[i].Kind == EntityKind.Robot && s.E[i].Alive && s.E[i].Deployed) { landed++; Assert.True(s.E[i].M.Y < t.FieldHeight(s.E[i].M.Pos.X, s.E[i].M.Pos.Z) + 1f, "a robot landed at y " + s.E[i].M.Y); }
            }
            Assert.True(landed > 0);
        }
    }
}
