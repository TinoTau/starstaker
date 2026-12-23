// 自己通关过的关卡（ARC-R72“必须自己通关一遍”、STN-R135 第 4 步）：试玩从起点走到终点，录像记在这里；拼装台的“上传”亮不亮、传什么都问它。
// 按内容认：关卡改了一点就对不上，要重新通关；改回原样又对得上。名字不算内容：起名、改名不用重新通关（录像里写的指纹换成改名以后的，服务器照样整份重放核对）。
// 存在哪由外面给（load、save：客户端存在本机文件里，关了游戏再开还在）；不给就只记在内存里。
using System;
using System.Collections.Generic;
using System.Globalization;

namespace StarStaker.Sim
{
    public sealed class LevelClears
    {
        readonly Func<string, string> load; readonly Action<string, string> save;
        readonly Dictionary<ulong, LevelProof> known = new Dictionary<ulong, LevelProof>();   // null：找过，没有
        public LevelClears(Func<string, string> load = null, Action<string, string> save = null) { this.load = load; this.save = save; }

        /// <summary>这一关除了名字以外的指纹。</summary>
        public static ulong KeyOf(LevelBlueprint level) { return level.Named("level").Hash(); }
        static string FileOf(ulong key) { return key.ToString("x16", CultureInfo.InvariantCulture); }

        /// <summary>记下一次通关。proof 是 null（没通关、从检查点开始的）、录的不是这一关：不记，原来记着的也不动。</summary>
        public bool Keep(LevelBlueprint level, LevelProof proof)
        {
            if (proof == null || proof.LevelHash != level.Hash()) return false;
            ulong key = KeyOf(level); known[key] = proof;
            if (save != null) save(FileOf(key), proof.ToText());
            return true;
        }

        LevelProof Find(ulong key)
        {
            LevelProof p; if (known.TryGetValue(key, out p)) return p;
            string text = load != null ? load(FileOf(key)) : null;
            if (text != null) try { p = LevelProof.Parse(text); } catch (Exception e) when (e is FormatException || e is OverflowException) { p = null; }   // 文件坏了：当作没通关过
            known[key] = p; return p;
        }

        public bool Has(ulong key) { return Find(key) != null; }

        /// <summary>要传上服务器的那一份（LevelUpload.Of 核对过）；没通关过、录像走不到终点返回 null，why 说明原因。</summary>
        public string Upload(LevelBlueprint level, out string why)
        {
            var p = Find(KeyOf(level));
            if (p == null) { why = NotCleared; return null; }
            return LevelUpload.Of(level, new LevelProof { LevelHash = level.Hash(), Unit = p.Unit, TickHz = p.TickHz, JoinTick = p.JoinTick, Inputs = p.Inputs, Counts = p.Counts }, out why);
        }
        public const string NotCleared = "clear this level yourself first, from the start";
    }
}
