// 试验箱的收藏（愿望单；V0.27.6 第一百七十五至一百七十七节；TPL-R156“收藏以后身上的整套装备就保存在试验箱的收藏页面的列表里，以便下次可以直接领取这一身”；
// TPL-R166“收藏编号是指一共只有20个编号，玩家可以把自己选定的一身装备挂在某个编号下”）。
// 每个玩家有 FavoriteSlots 个编号，一个编号下面挂一身装备的文本（Loadout 的写法：主武器、五件防具、项链、副武器）；再挂一身就把原来的换掉。
// 存的只是“这一身长什么样”，不是装备本身：领的时候自己没有的那几件是临时装备（Simulation.TrialKit.cs）。合不合规由对局宿主在领的时候查，这里只管存取。
using System;
using System.Collections.Generic;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        public const int FavoriteSlots = GearForge.FavoriteSlots;   // 一共这么多个编号（规矩的数在模拟包里）
        public const int FavoriteTextMax = 600;     // 一身的文本最长多少（七件加副武器）

        void CreateGearFavorites()
        {
            using (var c = db.CreateCommand())
            {
                // gear_favorites 是 r525 那一版（一条一条往后加、没有编号），只用了不到一天：删掉，换成按编号的
                c.CommandText = "DROP TABLE IF EXISTS gear_favorites; CREATE TABLE IF NOT EXISTS gear_favorite_slots (owner TEXT NOT NULL, slot INTEGER NOT NULL, loadout TEXT NOT NULL, PRIMARY KEY (owner, slot))";
                c.ExecuteNonQuery();
            }
        }

        static void CheckFavoriteSlot(int slot) { if (slot < 1 || slot > FavoriteSlots) throw new ArgumentException("favourites are numbered 1 to " + FavoriteSlots); }

        /// <summary>这个人每个编号下挂着的那一身：下标 0 是 1 号；没挂东西的是 null。</summary>
        public string[] FavoritesOf(string player)
        {
            CheckKey(player);
            var slots = new string[FavoriteSlots];
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT slot, loadout FROM gear_favorite_slots WHERE owner = $o";
                    c.Parameters.AddWithValue("$o", player);
                    using (var r = c.ExecuteReader()) while (r.Read()) { int slot = r.GetInt32(0); if (slot >= 1 && slot <= FavoriteSlots) slots[slot - 1] = r.GetString(1); }
                }
            return slots;
        }

        /// <summary>把一身挂在某个编号下（原来挂着的换掉）。</summary>
        public void SetFavorite(string player, int slot, string loadout)
        {
            CheckKey(player); CheckFavoriteSlot(slot);
            if (string.IsNullOrEmpty(loadout) || loadout.Length > FavoriteTextMax) throw new ArgumentException("a favourite is a loadout of at most " + FavoriteTextMax + " characters");
            Atomic(() =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "INSERT INTO gear_favorite_slots (owner, slot, loadout) VALUES ($o, $s, $l) ON CONFLICT (owner, slot) DO UPDATE SET loadout = $l";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$s", slot); c.Parameters.AddWithValue("$l", loadout);
                    c.ExecuteNonQuery();
                }
                return true;
            });
        }

        /// <summary>把某个编号清空。本来就空着返回 false。</summary>
        public bool ClearFavorite(string player, int slot)
        {
            CheckKey(player); CheckFavoriteSlot(slot);
            return Atomic(() =>
            {
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "DELETE FROM gear_favorite_slots WHERE owner = $o AND slot = $s";
                    c.Parameters.AddWithValue("$o", player); c.Parameters.AddWithValue("$s", slot);
                    return c.ExecuteNonQuery() > 0;
                }
            });
        }
    }
}
