// 每名玩家的家当：产区、地主仓库、钱包（交易所的挂单在 Exchange.cs，同一个类、同一个库）。原来叫 ZoneStore，加了钱包和挂单以后改名（代码审查 2026-12-14）。
// 每名玩家的产区（WLD-48 产区是持续世界；ARC-R314 至 R318，用户 2026-12-14）：产区的地貌与种子、立在里面的那一座堡垒、地主的仓库里的素材。
// 存在服务器本机的 SQLite 文件里，一人一行。键是玩家的身份（与存装备、传关卡同一个：account:… 或 guest:…）。
// 堡垒是一份蓝图文本（坐标就是产区里的位置，ZoneFort）；素材是按 MatchRuleSet.Materials 的序号排的份数。落地算价钱、查规矩由服务器用模拟做，这里只管存取与“够不够扣”。
using System;
using System.Globalization;
using Microsoft.Data.Sqlite;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore : IDisposable
    {
        /// <summary>Health：每块零件存着的耐久，逗号分隔（ARC-R324；空的是全满）。AutoRepair：结算后自动从仓库修（ARC-R330）。</summary>
        /// <summary>RepairOwed：局内维修按比例扣、还不满一份的零头（ARC-R333 每秒扣一部分），按素材序号；攒满一份就从 Materials 里扣。</summary>
        /// <summary>Coins：这名玩家的货币（钱包，ARC-R339；存在 wallets 表里，读产区时一起读出来、写时一起写回去）。</summary>
        public sealed class Estate { public string Player, Landform, Layout, Health = ""; public int Seed; public int[] Materials; public bool AutoRepair; public float[] RepairOwed; public long Coins; }

        readonly SqliteConnection db;
        readonly object gate = new object();
        readonly int materialCount;

        /// <summary>materialCount：素材有几种（MatchRuleSet.Materials.Length）；存着的份数少于这么多种的补 0，多了报错。</summary>
        public EstateStore(string path, int materialCount)
        {
            if (materialCount <= 0) throw new ArgumentException("materialCount must be positive");
            this.materialCount = materialCount;
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS zones (player TEXT PRIMARY KEY, landform TEXT NOT NULL, seed INTEGER NOT NULL, layout TEXT NOT NULL, materials TEXT NOT NULL, updated TEXT NOT NULL, health TEXT NOT NULL DEFAULT '', autorepair INTEGER NOT NULL DEFAULT 0, owed TEXT NOT NULL DEFAULT '')";
                c.ExecuteNonQuery();
            }
            // r276、r277 建的表没有损伤与自动维修两列（ARC-R324、R330）：补上
            var have = new System.Collections.Generic.HashSet<string>();
            using (var c = db.CreateCommand()) { c.CommandText = "PRAGMA table_info(zones)"; using (var r = c.ExecuteReader()) while (r.Read()) have.Add(r.GetString(1)); }
            if (!have.Contains("health")) using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE zones ADD COLUMN health TEXT NOT NULL DEFAULT ''"; c.ExecuteNonQuery(); }
            if (!have.Contains("autorepair")) using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE zones ADD COLUMN autorepair INTEGER NOT NULL DEFAULT 0"; c.ExecuteNonQuery(); }
            if (!have.Contains("owed")) using (var c = db.CreateCommand()) { c.CommandText = "ALTER TABLE zones ADD COLUMN owed TEXT NOT NULL DEFAULT ''"; c.ExecuteNonQuery(); }
            CreateExchange();
            CreateColony();
        }

        static void CheckKey(string player) { if (string.IsNullOrEmpty(player) || player.Length > LoadoutStore.KeyMax) throw new ArgumentException("player key is empty or longer than " + LoadoutStore.KeyMax); }

        /// <summary>这名玩家的产区；还没有返回 null（第一次来，由服务器开一个新的，见 Create）。</summary>
        public Estate Get(string player)
        {
            CheckKey(player);
            lock (gate) return Read(player);
        }

        Estate Read(string player)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT landform, seed, layout, materials, health, autorepair, owed FROM zones WHERE player = $p";
                c.Parameters.AddWithValue("$p", player);
                using (var r = c.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    return new Estate { Player = player, Landform = r.GetString(0), Seed = r.GetInt32(1), Layout = r.GetString(2), Materials = ParseMaterials(r.GetString(3)), Health = r.GetString(4), AutoRepair = r.GetInt64(5) != 0, RepairOwed = ParseOwed(r.GetString(6)), Coins = CoinsOf(player) };
                }
            }
        }

        int[] ParseMaterials(string text)
        {
            var m = new int[materialCount];
            if (text.Length == 0) return m;
            string[] parts = text.Split(',');
            if (parts.Length > materialCount) throw new FormatException("a stored warehouse has " + parts.Length + " materials; the game has " + materialCount);
            for (int k = 0; k < parts.Length; k++) m[k] = int.Parse(parts[k], CultureInfo.InvariantCulture);
            return m;
        }

        /// <summary>维修的零头：与耐久同一种写法、同一个只收有限数的解析（FloatText、ZoneRepair.ListText）；全是 0 存成空的。</summary>
        float[] ParseOwed(string text)
        {
            if (text.Length == 0) return new float[materialCount];
            var o = FloatText.ParseList(text, "stored repair remainder");
            if (o.Length != materialCount) throw new FormatException("a stored repair remainder has " + o.Length + " materials; the game has " + materialCount);
            return o;
        }

        static string OwedText(float[] o)
        {
            if (o == null) return "";
            foreach (float v in o) if (v != 0f) return ZoneRepair.ListText(o);
            return "";
        }

        static string MaterialsText(int[] m)
        {
            var s = new string[m.Length];
            for (int k = 0; k < m.Length; k++) s[k] = m[k].ToString(CultureInfo.InvariantCulture);
            return string.Join(",", s);
        }

        void Write(Estate z)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT INTO zones (player, landform, seed, layout, materials, updated, health, autorepair, owed) VALUES ($p, $l, $s, $y, $m, $t, $h, $a, $o) ON CONFLICT(player) DO UPDATE SET landform = $l, seed = $s, layout = $y, materials = $m, updated = $t, health = $h, autorepair = $a, owed = $o";
                c.Parameters.AddWithValue("$o", OwedText(z.RepairOwed));
                c.Parameters.AddWithValue("$h", z.Health ?? ""); c.Parameters.AddWithValue("$a", z.AutoRepair ? 1 : 0);
                c.Parameters.AddWithValue("$p", z.Player); c.Parameters.AddWithValue("$l", z.Landform); c.Parameters.AddWithValue("$s", z.Seed);
                c.Parameters.AddWithValue("$y", z.Layout); c.Parameters.AddWithValue("$m", MaterialsText(z.Materials)); c.Parameters.AddWithValue("$t", DateTime.UtcNow.ToString("o"));
                c.ExecuteNonQuery();
            }
            SetCoins(z.Player, z.Coins);
        }

        /// <summary>开一个新产区（已经有了就原样返回已有的，不覆盖）：仓库是空的。</summary>
        public Estate Create(string player, string landform, int seed, string layout)
        {
            CheckKey(player);
            if (string.IsNullOrEmpty(landform) || string.IsNullOrEmpty(layout)) throw new ArgumentException("a zone needs a landform and a fortress layout");
            return Atomic(() =>
            {
                var have = Read(player);
                if (have != null) return have;
                var z = new Estate { Player = player, Landform = landform, Seed = seed, Layout = layout, Materials = new int[materialCount], RepairOwed = new float[materialCount], Coins = CoinsOf(player) };
                Write(z);
                return z;
            });
        }

        /// <summary>素材送进仓库（对局结束：背包里的、守方胜时地上没捡的，EQP-65.6）。产区必须已经有了。</summary>
        public void AddMaterials(string player, int[] add)
        {
            CheckKey(player);
            if (add.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts, got " + add.Length);
            Atomic(() =>
            {
                var z = Read(player);
                if (z == null) throw new InvalidOperationException("player " + player + " has no zone to put materials in");
                for (int k = 0; k < add.Length; k++) { if (add[k] < 0) throw new ArgumentException("cannot add a negative amount"); z.Materials[k] += add[k]; }
                Write(z);
                return z;
            });
        }

        /// <summary>
        /// 落地（ARC-R317、R318 多退少补）：仓库按 pay 扣（负的是退回），够扣就换上新的堡垒、返回 null；不够就什么都不变，返回每种还差多少（其余为 0）。
        /// expectLayout：算价钱时用的那一座；这期间产区里的堡垒被换过了（同一个人在别处又落了一次）就报错，不按过时的价钱扣。
        /// </summary>
        /// <summary>
        /// 读、改、写一气呵成（同一把锁）：维修、切换自动维修、结算这些要按存着的样子算的都走这里。change 返回 false 就不写。产区必须已经有了。
        /// </summary>
        public Estate Change(string player, Func<Estate, bool> change)
        {
            CheckKey(player);
            return Atomic(() =>
            {
                var z = Read(player);
                if (z == null) throw new InvalidOperationException("player " + player + " has no zone");
                if (!change(z)) return z;
                if (z.Materials.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts");
                foreach (int m in z.Materials) if (m < 0) throw new InvalidOperationException("a warehouse cannot hold a negative amount");
                if (z.Coins < 0) throw new InvalidOperationException("a wallet cannot hold a negative amount");
                Write(z);
                return z;
            });
        }

        /// <param name="newHealth">落完以后每块零件的耐久（ARC-R324，逗号分隔；空的是全满）。</param>
        public int[] Spend(string player, int[] pay, string expectLayout, string newLayout, string newHealth = "")
        {
            CheckKey(player);
            if (pay.Length != materialCount) throw new ArgumentException("a price comes as " + materialCount + " counts, got " + pay.Length);
            return Atomic(() =>
            {
                var z = Read(player);
                if (z == null) throw new InvalidOperationException("player " + player + " has no zone");
                if (z.Layout != expectLayout) throw new InvalidOperationException("the fortress in this zone changed while the price was worked out; try again");
                var shortBy = new int[materialCount]; bool enough = true;
                for (int k = 0; k < pay.Length; k++) if (z.Materials[k] < pay[k]) { shortBy[k] = pay[k] - z.Materials[k]; enough = false; }
                if (!enough) return shortBy;
                for (int k = 0; k < pay.Length; k++) z.Materials[k] -= pay[k];
                z.Layout = newLayout; z.Health = newHealth ?? "";
                Write(z);
                return (int[])null;
            });
        }

        /// <summary>
        /// 这名玩家的产区；第一次来就开一个新的：地貌平原（占位：星球与地貌的分配还没做），种子由身份算出来（同一个人每次同一张图；ARC-R321），
        /// 里面没有堡垒（ARC-R320），仓库是空的。
        /// </summary>
        public Estate Open(string player)
        {
            var z = Get(player);
            if (z != null) return z;
            ulong h = 1469598103934665603UL; foreach (char c in player) { h ^= c; h *= 1099511628211UL; }
            return Create(player, "plain", (int)(h & 0x7fffffff), new Blueprint { Name = "zone" }.ToText());
        }

        /// <summary>存着的一行读成模拟里用的样子（地貌、蓝图、每块零件的耐久都解析好）。</summary>
        public static ZoneState State(Estate z)
        {
            var layout = Blueprint.Parse(z.Layout);
            return new ZoneState { Landform = (Landform)Enum.Parse(typeof(Landform), z.Landform, true), Seed = z.Seed, Materials = z.Materials, Layout = layout,
                Health = ZoneRepair.ParseHealth(z.Health, layout.Parts.Length), AutoRepair = z.AutoRepair, RepairOwed = z.RepairOwed, Coins = z.Coins };
        }

        /// <summary>
        /// 局外维修（ARC-R325、R326、R330、R335）：素材不够的先用这名玩家的货币去交易所买回来（ARC-R339，从最低价的开始买；钱不够就能买多少买多少），
        /// 再按仓库里有的修，每种素材各修各的（ZoneRepair.Apply，与客户端显示同一段）。在 Change 里调。返回有没有修动或买到。
        /// </summary>
        public bool Repair(Estate z)
        {
            var st = State(z);
            if (st.Health == null) return false;
            var rules = ZoneState.Rules(st.Landform, st.Seed);
            var need = ZoneRepair.Need(st.Layout, st.Health, rules);
            bool bought = false;
            for (int m = 0; m < need.Length; m++)
            {
                int lack = (int)Math.Ceiling(need[m] + z.RepairOwed[m] - z.Materials[m] - 1e-4f);
                if (need[m] > 0f && lack > 0 && BuyFor(z, m, lack) > 0) bought = true;
            }
            if (!ZoneRepair.Apply(st.Layout, st.Health, z.Materials, z.RepairOwed, rules)) return bought;
            z.Health = HealthText(st.Health);
            return true;
        }

        /// <summary>每块零件的耐久存成文字；全满存成空的。</summary>
        public static string HealthText(float[] health)
        {
            foreach (float h in health) if (h < 1f) return ZoneRepair.ListText(health);
            return "";
        }

        /// <summary>
        /// PvE 对局结束的结算（ARC-R314、R319、R324、R329、R333、R345）：每人背包里的素材进他自己的仓库、捡到的钱进他的钱包；这是 landlord 的产区（不是谁的产区传 null）时，
        /// 地上没捡的进他的仓库、局内修花的记进维修的账、每栋结束时的耐久写回零件，开了自动维修的立刻修。
        /// layoutAtStart：开局时产区里那一座的蓝图文本；对不上（这一局期间被换过）就不存损伤。
        /// </summary>
        /// <summary>一名玩家带出对局的进他自己的仓库和钱包（ARC-R319、R345）。打完时每人一次（Settle）；没打完就退出的人退出时一次（ARC-R364）。</summary>
        public void TakeHome(PveCarry c) { Open(c.Player); AddMaterials(c.Player, c.Materials); AddCoins(c.Player, c.Coins); }

        public void Settle(string landlord, string layoutAtStart, PveSettlement settled)
        {
            foreach (var c in settled.Carried) TakeHome(c);
            if (landlord == null) return;
            Open(landlord);
            Change(landlord, z =>
            {
                for (int m = 0; m < z.Materials.Length; m++) z.Materials[m] += settled.Landlord[m];
                z.Coins += settled.LandlordCoins;
                ZoneRepair.Charge(z.Materials, z.RepairOwed, settled.RepairSpent);
                if (layoutAtStart != null && z.Layout == layoutAtStart && settled.BuildingHealth.Length > 0)
                    z.Health = HealthText(ZoneRepair.PerPart(Blueprint.Parse(z.Layout), settled.BuildingHealth));
                if (z.AutoRepair) Repair(z);
                return true;
            });
        }

        public void Dispose() { db.Dispose(); }
    }
}
