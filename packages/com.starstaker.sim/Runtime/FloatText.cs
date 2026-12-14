// ---- 小数写成文字：同一个 float 在任何运行环境写出来逐字相同 ----
// Unity（Mono）和服务器（.NET 8）的 float.ToString("R") 写法不一样（同一个数一边写 9 位、一边写最短的），
// 关卡、蓝图的指纹按文字算，两边就对不上（2026-12-13 在 Unity 里上传时发现：服务器说“录像对的是别的版本”）。
// 这里自己算：能读回同一个 float 的最短写法（几个一样短时取最接近的），排版与 .NET 8 的 "R" 一致，所以已有的文字不变。
namespace StarStaker.Sim
{
    using System;
    using System.Numerics;
    using System.Text;

    public static class FloatText
    {
        /// <summary>
        /// 读一个数：蓝图、关卡、产区这些从外面来的文字都走这里（代码审查 2026-12-14 A1）。只收有限的数——NaN、无穷大通得过“超过上限才报错”的检查，
        /// 进了对局会把位置算坏。what 说的是哪里的数，写进报错里。
        /// </summary>
        public static float Parse(string text, string what)
        {
            float v;
            if (!float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) || float.IsNaN(v) || float.IsInfinity(v))
                throw new FormatException(what + ": '" + text + "' is not a number");
            return v;
        }

        /// <summary>逗号分隔的一串数（空的是零个）。</summary>
        public static float[] ParseList(string text, string what)
        {
            if (string.IsNullOrEmpty(text)) return new float[0];
            string[] parts = text.Split(',');
            var v = new float[parts.Length];
            for (int k = 0; k < parts.Length; k++) v[k] = Parse(parts[k], what);
            return v;
        }

        public static string Of(float v)
        {
            if (float.IsNaN(v)) return "NaN";
            if (float.IsPositiveInfinity(v)) return "Infinity";
            if (float.IsNegativeInfinity(v)) return "-Infinity";
            int bits = BitConverter.ToInt32(BitConverter.GetBytes(v), 0);
            bool neg = bits < 0;
            int be = (bits >> 23) & 0xFF, frac = bits & 0x7FFFFF;
            if (be == 0 && frac == 0) return neg ? "-0" : "0";
            long m; int e2;
            if (be == 0) { m = frac; e2 = -149; } else { m = frac | 0x800000; e2 = be - 150; }
            bool lowerCloser = frac == 0 && be > 1;   // 2 的整次幂：下面的邻居离得近一半
            bool inclusive = (m & 1) == 0;            // 读回时一半一半取偶数：边界上的也算
            // 都乘 4 用整数：v = 4m·2^b，范围 (low, high)
            int b = e2 - 2;
            BigInteger vn = 4 * m, lo = lowerCloser ? 4 * m - 1 : 4 * m - 2, hi = 4 * m + 2, d = BigInteger.One;
            if (b >= 0) { vn <<= b; lo <<= b; hi <<= b; } else d = BigInteger.One << -b;
            // 第一位数字的位置 k：10^k ≤ v < 10^(k+1)
            int k = (int)Math.Floor(Math.Log10(Math.Abs((double)v)));
            while (Cmp(BigInteger.One, k, vn, d) > 0) k--;
            while (Cmp(BigInteger.One, k + 1, vn, d) <= 0) k++;
            for (int p = 1; p <= 9; p++)
            {
                // 四舍五入到 p 位（正好一半取偶数）
                int t = k - p + 1;
                BigInteger num = vn, den = d;
                if (t >= 0) den *= BigInteger.Pow(10, t); else num *= BigInteger.Pow(10, -t);
                BigInteger c = BigInteger.DivRem(num, den, out BigInteger rem);
                int half = BigInteger.Compare(rem * 2, den);
                if (half > 0 || (half == 0 && !c.IsEven)) c += 1;
                int kk = k;
                if (c == BigInteger.Pow(10, p)) { c /= 10; kk++; t++; }
                int cl = Cmp(c, t, lo, d), ch = Cmp(c, t, hi, d);
                bool ok = (inclusive ? cl >= 0 : cl > 0) && (inclusive ? ch <= 0 : ch < 0);
                if (ok) return Layout(neg, c.ToString(), kk);
            }
            throw new InvalidOperationException("no 9-digit form for " + bits);
        }

        // c·10^t 和 x/d 比大小
        static int Cmp(BigInteger c, int t, BigInteger x, BigInteger d)
        {
            BigInteger left = c * d, right = x;
            if (t >= 0) left *= BigInteger.Pow(10, t); else right *= BigInteger.Pow(10, -t);
            return BigInteger.Compare(left, right);
        }

        // 和 .NET 8 的 "R" 一样排：第一位数字在 10^-4 到 10^8 之间写成普通小数，否则写成 1.23E+09 这样
        static string Layout(bool neg, string digits, int k)
        {
            digits = digits.TrimEnd('0');
            if (digits.Length == 0) digits = "0";
            var sb = new StringBuilder();
            if (neg) sb.Append('-');
            if (k < -4 || k >= 9)
            {
                sb.Append(digits[0]);
                if (digits.Length > 1) sb.Append('.').Append(digits, 1, digits.Length - 1);
                sb.Append('E').Append(k < 0 ? '-' : '+').Append(Math.Abs(k).ToString("00", System.Globalization.CultureInfo.InvariantCulture));
            }
            else if (k < 0) sb.Append("0.").Append('0', -k - 1).Append(digits);
            else if (digits.Length <= k + 1) sb.Append(digits).Append('0', k + 1 - digits.Length);
            else sb.Append(digits, 0, k + 1).Append('.').Append(digits, k + 1, digits.Length - k - 1);
            return sb.ToString();
        }
    }
}
