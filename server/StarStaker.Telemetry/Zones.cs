// 每名玩家的产区（WLD-48 产区是持续世界；ARC-R314 至 R318，用户 2026-12-14）：产区的地貌与种子、立在里面的那一座堡垒、地主的仓库里的素材。
// 存在服务器本机的 SQLite 文件里，一人一行。键是玩家的身份（与存装备、传关卡同一个：account:… 或 guest:…）。
// 堡垒是一份蓝图文本（坐标就是产区里的位置，ZoneFort）；素材是按 MatchRuleSet.Materials 的序号排的份数。落地算价钱、查规矩由服务器用模拟做，这里只管存取与“够不够扣”。
using System;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace StarStaker.Telemetry
{
    public sealed class ZoneStore : IDisposable
    {
        /// <summary>Health：每块零件存着的耐久，逗号分隔（ARC-R324；空的是全满）。AutoRepair：结算后自动从仓库修（ARC-R330）。</summary>
        /// <summary>RepairOwed：局内维修按比例扣、还不满一份的零头（ARC-R333 每秒扣一部分），按素材序号；攒满一份就从 Materials 里扣。</summary>
        public sealed class Zone { public string Player, Landform, Layout, Health = ""; public int Seed; public int[] Materials; public bool AutoRepair; public float[] RepairOwed; }

        readonly SqliteConnection db;
        readonly object gate = new object();
        readonly int materialCount;

        /// <summary>materialCount：素材有几种（MatchRuleSet.Materials.Length）；存着的份数少于这么多种的补 0，多了报错。</summary>
        public ZoneStore(string path, int materialCount)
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
        }

        static void CheckKey(string player) { if (string.IsNullOrEmpty(player) || player.Length > LoadoutStore.KeyMax) throw new ArgumentException("player key is empty or longer than " + LoadoutStore.KeyMax); }

        /// <summary>这名玩家的产区；还没有返回 null（第一次来，由服务器开一个新的，见 Create）。</summary>
        public Zone Get(string player)
        {
            CheckKey(player);
            lock (gate) return Read(player);
        }

        Zone Read(string player)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT landform, seed, layout, materials, health, autorepair, owed FROM zones WHERE player = $p";
                c.Parameters.AddWithValue("$p", player);
                using (var r = c.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    return new Zone { Player = player, Landform = r.GetString(0), Seed = r.GetInt32(1), Layout = r.GetString(2), Materials = ParseMaterials(r.GetString(3)), Health = r.GetString(4), AutoRepair = r.GetInt64(5) != 0, RepairOwed = ParseOwed(r.GetString(6)) };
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

        float[] ParseOwed(string text)
        {
            var o = new float[materialCount];
            if (text.Length == 0) return o;
            string[] parts = text.Split(',');
            if (parts.Length != materialCount) throw new FormatException("a stored repair remainder has " + parts.Length + " materials; the game has " + materialCount);
            for (int k = 0; k < parts.Length; k++) o[k] = float.Parse(parts[k], CultureInfo.InvariantCulture);
            return o;
        }

        static string OwedText(float[] o)
        {
            if (o == null) return "";
            bool any = false; foreach (float v in o) if (v != 0f) any = true;
            if (!any) return "";
            var s = new string[o.Length];
            for (int k = 0; k < o.Length; k++) s[k] = o[k].ToString("0.######", CultureInfo.InvariantCulture);
            return string.Join(",", s);
        }

        static string MaterialsText(int[] m)
        {
            var s = new string[m.Length];
            for (int k = 0; k < m.Length; k++) s[k] = m[k].ToString(CultureInfo.InvariantCulture);
            return string.Join(",", s);
        }

        void Write(Zone z)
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
        }

        /// <summary>开一个新产区（已经有了就原样返回已有的，不覆盖）：仓库是空的。</summary>
        public Zone Create(string player, string landform, int seed, string layout)
        {
            CheckKey(player);
            if (string.IsNullOrEmpty(landform) || string.IsNullOrEmpty(layout)) throw new ArgumentException("a zone needs a landform and a fortress layout");
            lock (gate)
            {
                var have = Read(player);
                if (have != null) return have;
                var z = new Zone { Player = player, Landform = landform, Seed = seed, Layout = layout, Materials = new int[materialCount], RepairOwed = new float[materialCount] };
                Write(z);
                return z;
            }
        }

        /// <summary>素材送进仓库（对局结束：背包里的、守方胜时地上没捡的，EQP-65.6）。产区必须已经有了。</summary>
        public void AddMaterials(string player, int[] add)
        {
            CheckKey(player);
            if (add.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts, got " + add.Length);
            lock (gate)
            {
                var z = Read(player);
                if (z == null) throw new InvalidOperationException("player " + player + " has no zone to put materials in");
                for (int k = 0; k < add.Length; k++) { if (add[k] < 0) throw new ArgumentException("cannot add a negative amount"); z.Materials[k] += add[k]; }
                Write(z);
            }
        }

        /// <summary>
        /// 落地（ARC-R317、R318 多退少补）：仓库按 pay 扣（负的是退回），够扣就换上新的堡垒、返回 null；不够就什么都不变，返回每种还差多少（其余为 0）。
        /// expectLayout：算价钱时用的那一座；这期间产区里的堡垒被换过了（同一个人在别处又落了一次）就报错，不按过时的价钱扣。
        /// </summary>
        /// <summary>
        /// 读、改、写一气呵成（同一把锁）：维修、切换自动维修、结算这些要按存着的样子算的都走这里。change 返回 false 就不写。产区必须已经有了。
        /// </summary>
        public Zone Change(string player, Func<Zone, bool> change)
        {
            CheckKey(player);
            lock (gate)
            {
                var z = Read(player);
                if (z == null) throw new InvalidOperationException("player " + player + " has no zone");
                if (change(z))
                {
                    if (z.Materials.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts");
                    foreach (int m in z.Materials) if (m < 0) throw new InvalidOperationException("a warehouse cannot hold a negative amount");
                    Write(z);
                }
                return z;
            }
        }

        /// <param name="newHealth">落完以后每块零件的耐久（ARC-R324，逗号分隔；空的是全满）。</param>
        public int[] Spend(string player, int[] pay, string expectLayout, string newLayout, string newHealth = "")
        {
            CheckKey(player);
            if (pay.Length != materialCount) throw new ArgumentException("a price comes as " + materialCount + " counts, got " + pay.Length);
            lock (gate)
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
                return null;
            }
        }

        public void Dispose() { db.Dispose(); }
    }
}
