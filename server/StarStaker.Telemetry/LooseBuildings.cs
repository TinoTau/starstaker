// 产区里现场拼、还没粘在地上的建筑押着的素材（STN-R126.3 第 10 条）：拼上一件从拼的人的仓库扣，拿下来退给他；粘到地上时算进那一座的价钱（Spend 的 fromLoose）。
// 每个产区一本账：每种素材押着多少。房间里拼的样子不存；人都走了、产区开打了，房间说收走多少就从账上退给地主多少。
// 服务器中途关了：房间没了，账还在——下次启动时整本退给地主（ReturnAllLoose）。
using System;
using System.Collections.Generic;
using StarStaker.Sim;

namespace StarStaker.Telemetry
{
    public sealed partial class EstateStore
    {
        void CreateLoose()
        {
            using (var c = db.CreateCommand())
            {
                c.CommandText = "CREATE TABLE IF NOT EXISTS loose_materials (planet TEXT NOT NULL, number INTEGER NOT NULL, material TEXT NOT NULL, amount INTEGER NOT NULL, PRIMARY KEY (planet, number, material))";
                c.ExecuteNonQuery();
            }
        }

        /// <summary>这一号产区的账上押着多少（按素材的序号）。</summary>
        public int[] LooseHeld(ZoneId slot) { lock (gate) return ReadLoose(slot); }

        int[] ReadLoose(ZoneId slot)
        {
            var held = new int[materialCount];
            using (var c = db.CreateCommand())
            {
                c.CommandText = "SELECT material, amount FROM loose_materials WHERE planet = $p AND number = $n";
                c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number);
                using (var r = c.ExecuteReader()) while (r.Read()) { int k = Array.IndexOf(materialNames, r.GetString(0)); if (k >= 0) held[k] = (int)r.GetInt64(1); }
            }
            return held;
        }

        /// <summary>账上改成 held。调用的人在 Atomic 里。</summary>
        void WriteLoose(ZoneId slot, int[] held)
        {
            for (int m = 0; m < materialCount; m++)
                using (var c = db.CreateCommand())
                {
                    if (held[m] < 0) throw new InvalidOperationException("zone " + slot + " holds fewer materials for unfinished buildings than are taken out");
                    c.CommandText = held[m] == 0 ? "DELETE FROM loose_materials WHERE planet = $p AND number = $n AND material = $m"
                        : "INSERT INTO loose_materials (planet, number, material, amount) VALUES ($p, $n, $m, $a) ON CONFLICT(planet, number, material) DO UPDATE SET amount = $a";
                    c.Parameters.AddWithValue("$p", slot.PlanetName); c.Parameters.AddWithValue("$n", slot.Number); c.Parameters.AddWithValue("$m", materialNames[m]); if (held[m] > 0) c.Parameters.AddWithValue("$a", held[m]);
                    c.ExecuteNonQuery();
                }
        }

        /// <summary>
        /// 现场拼的一步：payer 付 cost（记到这一号的账上），back 里的每个人拿回他当初付的（从账上出）——同一笔里做完。
        /// 换一份的时候退回来的能接着用。成了返回 null；付的人仓库不够、押在对局里（TPL-R59）返回原因，什么都不变。
        /// </summary>
        public string PayLoose(ZoneId slot, string payer, int[] cost, Dictionary<string, int[]> back)
        {
            CheckKey(payer);
            if (!slot.Valid) throw new ArgumentException("unfinished buildings stand in a zone that has an owner");
            return Atomic(() =>
            {
                if (Array.Exists(cost, c => c > 0))
                {
                    try { WarehouseLocks.CheckFree(payer); } catch (InvalidOperationException e) { return e.Message; }
                    int[] have = (int[])Read(payer, default(ZoneId)).Materials.Clone(), mine;
                    if (back.TryGetValue(payer, out mine)) for (int m = 0; m < materialCount; m++) have[m] += mine[m];
                    string lack = PartCost.Shortage(cost, have, materialNames);
                    if (lack != null) return lack;
                }
                var held = ReadLoose(slot);
                foreach (var kv in back) { AddMaterials(kv.Key, kv.Value); for (int m = 0; m < materialCount; m++) held[m] -= kv.Value[m]; }
                string why = TakeMaterials(payer, cost, materialNames);
                if (why != null) throw new InvalidOperationException(why);   // 上面查过：不会走到；走到了整笔不算
                for (int m = 0; m < materialCount; m++) held[m] += cost[m];
                WriteLoose(slot, held);
                return (string)null;
            });
        }

        /// <summary>这一号没粘地的收走了：amounts 这么多从账上退给现在的地主。返回地主是谁；没有主人返回 null，账不动。</summary>
        public string ReturnLoose(ZoneId slot, int[] amounts)
        {
            return Atomic(() =>
            {
                var z = Zone(slot);
                if (z == null) return null;
                var held = ReadLoose(slot);
                for (int m = 0; m < materialCount; m++) held[m] -= amounts[m];
                WriteLoose(slot, held); AddMaterials(z.Owner, amounts);
                return z.Owner;
            });
        }

        /// <summary>服务器启动时：上次关的时候还押着的（没粘地的建筑那时就没了）全退给各自的地主。返回退了几个产区。</summary>
        public int ReturnAllLoose()
        {
            var slots = new List<ZoneId>();
            lock (gate)
                using (var c = db.CreateCommand())
                {
                    c.CommandText = "SELECT DISTINCT planet, number FROM loose_materials";
                    using (var r = c.ExecuteReader()) while (r.Read()) slots.Add(ColonyWorld.Of(r.GetString(0), (int)r.GetInt64(1)));
                }
            int n = 0;
            foreach (var s in slots) if (ReturnLoose(s, LooseHeld(s)) != null) n++;
            return n;
        }
    }
}
