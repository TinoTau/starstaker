// 每名玩家的家当：产区、地主仓库、钱包（交易所的挂单在 Exchange.cs，同一个类、同一个库）。原来叫 ZoneStore，加了钱包和挂单以后改名（代码审查 2026-12-14）。
// 仓库和钱包跟人走（一人一份，不管有几个产区，TPL-R21、R37）；产区的内容按“星球 + 编号”存（Colony.cs）。Estate 是“这个人的仓库、钱包，加上他的一个产区”。
// 存在服务器本机的 SQLite 文件里。键是玩家的身份（与存装备、传关卡同一个：account:… 或 guest:…）。r404 以前的存档都是测试数据，打开时整份清掉（ClearTestSaves，TPL-R40、R41）。
// 堡垒是一份蓝图文本（坐标就是产区里的位置，ZoneFort）；素材在内存里是按 MatchRuleSet.Materials 的序号排的份数；存进数据库是 warehouse 表里一行一种（按名字认，TPL-R19）。落地算价钱、查规矩由服务器用模拟做，这里只管存取与“够不够扣”。
using System;
using System.Globalization;
using Microsoft.Data.Sqlite;
using StarStaker.Sim;
using StarStaker.Sim.Net;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore : IDisposable
    {
        /// <summary>
        /// Health：每块零件存着的耐久，逗号分隔（ARC-R324；空的是全满）。AutoRepair：结算后自动从仓库修（ARC-R330）。
        /// RepairOwed：局内维修按比例扣、还不满一份的零头（ARC-R333 每秒扣一部分），按素材序号；攒满一份就从 Materials 里扣。
        /// Coins：这名玩家的货币（钱包，ARC-R339；存在 wallets 表里，读产区时一起读出来、写时一起写回去）。
        /// </summary>
        public sealed class Estate { public string Player, Landform, Layout, Health = "", Name = "", BuiltAt = "", Power = ""; /* BuiltAt：每块零件什么时候建成（STN-R72.2；空的是都建好了） */ public ZoneId Slot = ZoneId.None; public int Seed; public int[] Materials; public bool AutoRepair; public float[] RepairOwed; public long Coins; }

        readonly SqliteConnection db;
        readonly object gate = new object();
        readonly int materialCount;
        readonly string[] materialNames;

        /// <summary>
        /// materialNames：游戏里现在有哪些素材（MatchRuleSet.Materials，顺序就是对局里的序号）。
        /// 仓库按“谁、哪种素材、多少”一行一行存（warehouse 表，TPL-R19：“难道不应该用关系表吗？以后还有更多新素材”）：按名字认，加新素材不用动已有的行；
        /// 表里有、游戏里现在没有的名字原样留着不动（以后素材改名、下架，存货不丢）。
        /// </summary>
        public EstateStore(string path, string[] materialNames)
        {
            if (materialNames == null || materialNames.Length == 0) throw new ArgumentException("materialNames must list at least one material");
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (string n in materialNames) if (string.IsNullOrEmpty(n) || !seen.Add(n)) throw new ArgumentException("material names must be non-empty and different: '" + n + "'");
            this.materialNames = (string[])materialNames.Clone();
            materialCount = materialNames.Length;
            db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
            db.Open();
            ClearTestSaves();
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS warehouse (player TEXT NOT NULL, material TEXT NOT NULL, amount INTEGER NOT NULL, owed REAL NOT NULL DEFAULT 0, PRIMARY KEY (player, material))";
                c.ExecuteNonQuery();
            }
            CreateExchange();
            CreateColony();
            CreateRobots();
            CreateFormations();
            CreateGear();
            CreatePieceMarket();   // 在机器人、装备两张表之后：它要把老的挂单搬过来
            CreateGearFavorites();
            CreateLoose();
        }

        /// <summary>
        /// r404 以前每人一份的老产区（zones 表）连同仓库、钱包、挂单都是测试数据：存档里还有 zones 表，就把这几张表整个删掉，再按新的样子建（TPL-R40：“原来的产区数据都是用来测试的，直接删除即可”；TPL-R41：仓库、钱包也清掉）。
        /// zones 表删了以后就不会再清第二次。colony_zones 早先只记“归谁”的那一版、更早的 colony_slots（代码已经不读）一起删，新建的 colony_zones 一开始就带着内容的几列。
        /// </summary>
        void ClearTestSaves()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'zones'";
                if ((long)c.ExecuteScalar() == 0) return;
            }
            using (var tx = db.BeginTransaction())
            {
                foreach (string table in new[] { "zones", "warehouse", "wallets", "orders", "colony_zones", "colony_slots", "moved_zones" })
                    using (var c = db.CreateCommand()) { c.Transaction = tx; c.CommandText = "DROP TABLE IF EXISTS " + table; c.ExecuteNonQuery(); }
                tx.Commit();
            }
        }

        /// <summary>读这个人的仓库：每种素材的份数、维修的零头（按 materialNames 的顺序）。</summary>
        void ReadWarehouse(string player, out int[] amounts, out float[] owed)
        {
            amounts = new int[materialCount]; owed = new float[materialCount];
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT material, amount, owed FROM warehouse WHERE player = $p";
                c.Parameters.AddWithValue("$p", player);
                using (var r = c.ExecuteReader())
                    while (r.Read())
                    {
                        int k = Array.IndexOf(materialNames, r.GetString(0));
                        if (k < 0) continue;   // 游戏里现在没有的名字：留在表里，不进这一局的仓库
                        amounts[k] = (int)r.GetInt64(1); owed[k] = (float)r.GetDouble(2);
                    }
            }
        }

        void WriteWarehouseRow(string player, string material, int amount, float owed)
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "INSERT INTO warehouse (player, material, amount, owed) VALUES ($p, $m, $a, $o) ON CONFLICT(player, material) DO UPDATE SET amount = $a, owed = $o";
                c.Parameters.AddWithValue("$p", player); c.Parameters.AddWithValue("$m", material); c.Parameters.AddWithValue("$a", amount); c.Parameters.AddWithValue("$o", (double)owed);
                c.ExecuteNonQuery();
            }
        }

        static void CheckKey(string player) { if (string.IsNullOrEmpty(player) || player.Length > LoadoutStore.KeyMax) throw new ArgumentException("player key is empty or longer than " + LoadoutStore.KeyMax); }

        /// <summary>
        /// 这名玩家的家当：仓库、钱包（跟人走，TPL-R21、R37），加上他的一个产区的内容。slot：哪一号（必须是他的，否则报错）；不给就是他最早得到的那一个。
        /// 还没有产区的人：Slot 是 None，Layout 是空的，仓库和钱包照样有（没存过就是空的）。
        /// </summary>
        public Estate Get(string player, ZoneId slot = default(ZoneId))
        {
            CheckKey(player);
            lock (gate) return Read(player, slot);
        }

        Estate Read(string player, ZoneId slot)
        {
            var z = new Estate { Player = player, Landform = "plain", Layout = EmptyLayout, Coins = CoinsOf(player) };
            var mine = slot.Valid ? ReadZones("planet = $v AND number = " + slot.Number.ToString(CultureInfo.InvariantCulture), slot.PlanetName) : ReadZones("owner = $v", player);
            if (slot.Valid && (mine.Count == 0 || mine[0].Owner != player)) throw new InvalidOperationException("zone " + slot + " is not yours");
            if (mine.Count > 0) Fill(z, mine[0]);
            ReadWarehouse(player, out z.Materials, out z.RepairOwed);
            return z;
        }

        /// <summary>
        /// 进 PvE 对局时押下这个人的仓库并读出来（TPL-R59）：押和读在同一把锁里，和卖、局外修建、维修之间没有空当（它们在同一把锁里先问 WarehouseLocks.CheckFree）。
        /// 被别的对局押着返回 null（这一局能花的只有投进船里的）。
        /// </summary>
        public int[] HoldWarehouse(string player, object match)
        {
            CheckKey(player);
            lock (gate) return WarehouseLocks.Hold(player, match) ? (int[])Read(player, default(ZoneId)).Materials.Clone() : null;
        }

        /// <summary>这个人仓库里此刻每种素材有几份（只看，不押）。</summary>
        public int[] Stock(string player) { CheckKey(player); lock (gate) return (int[])Read(player, default(ZoneId)).Materials.Clone(); }

        static void Fill(Estate z, ColonyZone c) { z.Slot = c.Slot; z.Landform = c.Landform; z.Seed = c.Seed; z.Layout = c.Layout; z.Health = c.Health; z.AutoRepair = c.AutoRepair; z.Name = c.Name; z.BuiltAt = c.BuiltAt; z.Power = c.Power; }

        /// <summary>
        /// 这个人眼里的这一号产区（看别人的产区、去游历时用，TPL-R37）：内容是这一号存着的，仓库和钱包是这个人的；不管这一号是不是他的。没有主人返回 null。
        /// 原来服务器 Api.cs 里手拼一份（代码审查 12-17 第三节），和 Read 是同一段。
        /// </summary>
        public Estate Seen(string player, ZoneId slot)
        {
            CheckKey(player);
            lock (gate)
            {
                var list = ReadZones("planet = $v AND number = " + slot.Number.ToString(CultureInfo.InvariantCulture), slot.PlanetName);
                if (list.Count == 0) return null;
                var z = new Estate { Player = player, Coins = CoinsOf(player) };
                Fill(z, list[0]);
                ReadWarehouse(player, out z.Materials, out z.RepairOwed);
                return z;
            }
        }

        void Write(Estate z)
        {
            if (z.Materials.Length != materialCount || (z.RepairOwed != null && z.RepairOwed.Length != materialCount)) throw new ArgumentException("a warehouse lists " + materialCount + " materials");
            if (z.Slot.Valid)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "UPDATE colony_zones SET layout = $y, health = $h, autorepair = $a, name = $m, built_at = $b, power = $w WHERE planet = $p AND number = $n AND owner = $o";
                    c.Parameters.AddWithValue("$y", z.Layout); c.Parameters.AddWithValue("$h", z.Health ?? ""); c.Parameters.AddWithValue("$a", z.AutoRepair ? 1 : 0); c.Parameters.AddWithValue("$m", z.Name ?? ""); c.Parameters.AddWithValue("$b", z.BuiltAt ?? ""); c.Parameters.AddWithValue("$w", z.Power ?? "");
                    c.Parameters.AddWithValue("$p", z.Slot.PlanetName); c.Parameters.AddWithValue("$n", z.Slot.Number); c.Parameters.AddWithValue("$o", z.Player);
                    if (c.ExecuteNonQuery() == 0) throw new InvalidOperationException("zone " + z.Slot + " is no longer " + z.Player + "'s");
                }
            else if (z.Layout != EmptyLayout || !string.IsNullOrEmpty(z.Health) || z.AutoRepair) throw new InvalidOperationException("player " + z.Player + " has no zone to keep a fortress in: claim one first");
            for (int k = 0; k < materialCount; k++) WriteWarehouseRow(z.Player, materialNames[k], z.Materials[k], z.RepairOwed == null ? 0f : z.RepairOwed[k]);
            SetCoins(z.Player, z.Coins);
        }

        /// <summary>素材送进仓库（对局结束：背包里的、守方胜时地上没捡的，EQP-65.6）。</summary>
        public void AddMaterials(string player, int[] add)
        {
            CheckKey(player);
            if (add.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts, got " + add.Length);
            Atomic(() =>
            {
                var z = Read(player, ZoneId.None);
                for (int k = 0; k < add.Length; k++) { if (add[k] < 0) throw new ArgumentException("cannot add a negative amount"); z.Materials[k] += add[k]; }
                Write(z);
                return z;
            });
        }

        /// <summary>
        /// 读、改、写一气呵成（同一把锁）：维修、切换自动维修、结算这些要按存着的样子算的都走这里。change 返回 false 就不写。slot：他的哪一个产区（不给是最早的那一个）。
        /// </summary>
        public Estate Change(string player, Func<Estate, bool> change, ZoneId slot = default(ZoneId))
        {
            CheckKey(player);
            return Atomic(() =>
            {
                var z = Read(player, slot);
                if (!change(z)) return z;
                if (z.Materials.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts");
                foreach (int m in z.Materials) if (m < 0) throw new InvalidOperationException("a warehouse cannot hold a negative amount");
                if (z.Coins < 0) throw new InvalidOperationException("a wallet cannot hold a negative amount");
                Write(z);
                return z;
            });
        }

        /// <summary>
        /// 落地（ARC-R317、R318 多退少补）：仓库按 pay 扣（负的是退回），够扣就换上新的堡垒、返回 null；不够就什么都不变，返回每种还差多少（其余为 0）。
        /// expectLayout：算价钱时用的那一座；这期间产区里的堡垒被换过了（同一个人在别处又落了一次）就报错，不按过时的价钱扣。
        /// </summary>
        /// <param name="newHealth">落完以后每块零件的耐久（ARC-R324，逗号分隔；空的是全满）。</param>
        /// <param name="newBuiltAt">落完以后每块零件什么时候建成（STN-R72.2，BuildPace.BuiltAtText；空的是都建好了）。</param>
        /// <param name="payer">谁付素材：null 是地主自己；地主的好友在这个产区里加建时是那名好友——从好友自己的仓库扣，落下的归地主（STN-R72.1“花自己的仓库，建的归地主”）。</param>
        /// <param name="fromLoose">素材早就付过了（产区里现场拼的那一座粘到地上，STN-R126.2）：从这一号没粘地的账上出（LooseBuildings.cs），不动谁的仓库。</param>
        public int[] Spend(string player, int[] pay, string expectLayout, string newLayout, string newHealth = "", ZoneId slot = default(ZoneId), string newBuiltAt = "", string payer = null, bool fromLoose = false)
        {
            CheckKey(player);
            if (pay.Length != materialCount) throw new ArgumentException("a price comes as " + materialCount + " counts, got " + pay.Length);
            return Atomic(() =>
            {
                if (payer == player) payer = null;
                if (payer != null) CheckKey(payer);
                if (!fromLoose) WarehouseLocks.CheckFree(payer ?? player);   // 局外修建从仓库扣：仓库押在对局里时不行（TPL-R59）
                var z = Read(player, slot);
                if (!z.Slot.Valid) throw new InvalidOperationException("player " + player + " has no zone");
                if (z.Layout != expectLayout) throw new InvalidOperationException("the fortress in this zone changed while the price was worked out; try again");
                var purse = payer == null ? z : Read(payer, default(ZoneId));   // 付素材的那一份家当
                var from = fromLoose ? ReadLoose(slot) : purse.Materials;
                var shortBy = new int[materialCount]; bool enough = true;
                for (int k = 0; k < pay.Length; k++) if (from[k] < pay[k]) { shortBy[k] = pay[k] - from[k]; enough = false; }
                if (!enough) return shortBy;
                for (int k = 0; k < pay.Length; k++) from[k] -= pay[k];
                if (fromLoose) WriteLoose(slot, from);
                z.Layout = newLayout; z.Health = newHealth ?? ""; z.BuiltAt = newBuiltAt ?? "";
                Write(z);
                if (payer != null) Write(purse);
                return (int[])null;
            });
        }

        /// <summary>
        /// 面对面交易（STN-R72.4“不抽税”）：a 给 b 素材 giveA、钱 coinsA，b 给 a 素材 giveB、钱 coinsB——两个人的仓库和钱包在同一笔里动，不会只成一半。
        /// 成了返回 null；谁的什么不够、谁的仓库押在对局里（TPL-R59），返回原因，什么都不变。
        /// </summary>
        public string Trade(string a, int[] giveA, long coinsA, string b, int[] giveB, long coinsB)
        {
            CheckKey(a); CheckKey(b);
            if (a == b) throw new ArgumentException("a trade needs two different players");
            if (giveA.Length != materialCount || giveB.Length != materialCount) throw new ArgumentException("a trade lists " + materialCount + " materials for each side");
            if (coinsA < 0 || coinsB < 0) throw new ArgumentException("a trade cannot move a negative amount of coins");
            foreach (int v in giveA) if (v < 0) throw new ArgumentException("a trade cannot move a negative amount of a material");
            foreach (int v in giveB) if (v < 0) throw new ArgumentException("a trade cannot move a negative amount of a material");
            return Atomic(() =>
            {
                try { WarehouseLocks.CheckFree(a); WarehouseLocks.CheckFree(b); }
                catch (InvalidOperationException e) { return e.Message; }
                var za = Read(a, default(ZoneId)); var zb = Read(b, default(ZoneId));
                for (int m = 0; m < materialCount; m++)
                {
                    if (za.Materials[m] < giveA[m]) return "one side offers " + giveA[m] + " " + materialNames[m] + " but has " + za.Materials[m];
                    if (zb.Materials[m] < giveB[m]) return "one side offers " + giveB[m] + " " + materialNames[m] + " but has " + zb.Materials[m];
                }
                if (za.Coins < coinsA) return "one side offers " + coinsA + " coins but has " + za.Coins;
                if (zb.Coins < coinsB) return "one side offers " + coinsB + " coins but has " + zb.Coins;
                for (int m = 0; m < materialCount; m++) { za.Materials[m] += giveB[m] - giveA[m]; zb.Materials[m] += giveA[m] - giveB[m]; }
                za.Coins += coinsB - coinsA; zb.Coins += coinsA - coinsB;
                Write(za); Write(zb);
                return (string)null;
            });
        }

        /// <summary>
        /// 存着的一行读成模拟里用的样子（地貌、蓝图、每块零件的耐久都解析好）。now：现在是从 1970 年起的第几秒（EstateStore.UnixNow；不给就看系统的钟）——
        /// 在建的零件按它算成“还要多少秒”（STN-R72.2）。
        /// </summary>
        public static ZoneState State(Estate z, long now = -1)
        {
            var layout = Blueprint.Parse(z.Layout);
            if (now < 0) now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return new ZoneState { Slot = z.Slot, Landform = (Landform)Enum.Parse(typeof(Landform), z.Landform, true), Seed = z.Seed, Materials = z.Materials, Layout = layout,
                Health = ZoneRepair.ParseHealth(z.Health, layout.Parts.Length), AutoRepair = z.AutoRepair, RepairOwed = z.RepairOwed, Coins = z.Coins, Name = z.Name ?? "", Power = z.Power ?? "",
                BuildLeft = BuildPace.LeftSeconds(BuildPace.ParseBuiltAt(z.BuiltAt, layout.Parts.Length), now) };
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

        /// <summary>一名玩家带出对局的进他自己的仓库和钱包（ARC-R319、R345）。打完时每人一次（Settle）；没打完就退出的人退出时一次（ARC-R364）。</summary>
        public void TakeHome(PveCarry c)
        {
            if (c.Materials.Length != materialCount) throw new ArgumentException("materials come as " + materialCount + " counts, got " + c.Materials.Length);
            if (c.Coins < 0) throw new ArgumentException("cannot add a negative amount");
            Change(c.Player, z =>   // 一个人带回来的是一笔事务（审查第三节）
            {
                for (int m = 0; m < materialCount; m++) { if (c.Materials[m] < 0) throw new ArgumentException("cannot add a negative amount"); z.Materials[m] += c.Materials[m]; }
                z.Coins += c.Coins;
                // 对局里当场建造净花掉的从他的仓库扣（TPL-R21）；负的是拆了别人放的、退给他的。仓库里不够扣的（对局期间在别处花掉了）扣到 0 为止
                if (c.Spent != null) for (int m = 0; m < materialCount; m++) z.Materials[m] = Math.Max(0, z.Materials[m] - c.Spent[m]);
                // 局内修堡垒花的（带小数）从修的那个人的仓库扣：整份扣、零头记着（ARC-R333；TPL-R35：和建造同一本账，谁修谁付）
                if (c.Repair != null) ZoneRepair.Charge(z.Materials, z.RepairOwed, c.Repair);
                return true;
            });
        }

        /// <param name="claimBy">占领无主产区的那一局（slot 是占的那一号；landlord 是 null）：守方赢了、这一号还没有主人，就归他——打完时立着的那一座带着损伤、
        /// 留下的机器人和载具一起存进这一号（TPL-R04、R37、R41）。返回这一次占下来没有。</param>
        /// 整份结算是一个事务（代码审查 12-17 第三节“结算分好几笔事务”）：中途出错就全部不算，不会有人拿了、有人没拿。
        /// <summary>
        /// PvE 对局结束的结算（ARC-R314、R319、R324、R329、R333、R345）：每人背包里的素材进他自己的仓库、捡到的钱进他的钱包；这是 landlord 的产区（不是谁的产区传 null）时，
        /// 地上没捡的进他的仓库、局内修花的记进维修的账、每栋结束时的耐久写回零件，开了自动维修的立刻修。
        /// layoutAtStart：开局时产区里那一座的蓝图文本；对不上（这一局期间被换过）就不存损伤。slot：打的是地主的哪一个产区。
        /// </summary>
        public bool Settle(string landlord, string layoutAtStart, PveSettlement settled, ZoneId slot = default(ZoneId), string claimBy = null)
        {
            return Atomic(() =>
            {
                foreach (var c in settled.Carried) TakeHome(c);
                if (claimBy != null)
                {
                    if (!settled.DefendersWon || OwnerOf(slot) != null) return false;   // 没打赢、或者已经有主人（先到先得，不在这里换主人）
                    Claim(slot, claimBy, settled.BuiltLayout, settled.BuiltLayout == null ? "" : HealthText(settled.BuiltPartHealth), settled.Kept);
                    return true;
                }
                if (landlord == null) return false;
                foreach (string item in settled.LandlordGear) AddGear(landlord, item);   // 守方胜时地上没捡的装备：进地主的装备库（EQP-65）
                Change(landlord, z =>
                {
                    for (int m = 0; m < z.Materials.Length; m++) z.Materials[m] += settled.Landlord[m];
                    z.Coins += settled.LandlordCoins;
                    if (layoutAtStart != null && z.Layout == layoutAtStart && settled.BuiltPartHealth != null)
                    {
                        // 守自己产区的对局里当场建的（STN-R72；先定第 5 条：打完留在产区上、归地主，不论谁付的素材）：产区换成打完时立着的那一座，
                        // 每块零件带着打完时的损伤；还在建的按建成算（TPL-R41）
                        z.Layout = settled.BuiltLayout ?? EmptyLayout; z.Health = settled.BuiltLayout == null ? "" : HealthText(settled.BuiltPartHealth); z.BuiltAt = "";
                    }
                    else if (layoutAtStart != null && z.Layout == layoutAtStart && settled.BuildingHealth.Length > 0)
                    {
                        z.Health = HealthText(ZoneRepair.PerPart(Blueprint.Parse(z.Layout), settled.BuildingHealth));
                        z.BuiltAt = "";   // 对局开打时在建的按建成算，打完也是建成的
                    }
                    if (z.AutoRepair) Repair(z);
                    // 留在产区上的机器人和载具（5f-3）：在自己产区开的 PvE（layoutAtStart 不是 null），不论输赢都换成这一局打完时的（TPL-R41）
                    if (layoutAtStart != null && z.Slot.Valid) WriteKept(z.Slot, settled.Kept);
                    // 产区满 16 台时拆掉的上一局留下来的车，素材退进主人的仓库（TPL-R47）
                    for (int m = 0; m < z.Materials.Length && m < settled.LandlordRefund.Length; m++) z.Materials[m] += settled.LandlordRefund[m];
                    return true;
                }, slot);
                return false;
            });
        }

        public void Dispose() { db.Dispose(); }
    }
}
