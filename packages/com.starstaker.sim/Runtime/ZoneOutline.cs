// 产区上堡垒的粗略轮廓（轨道上的远眺图、低空飞过时看到的样子）。
//   STN-R48：“只需要模糊的远眺图就可以，但是不要太模糊，能让人看清楚产区建设程度，是刚刚开始建设，还是建设满了”；
//   TPL-R38：别人的产区也要画轮廓，“可以异步更新轮廓，不需要那么精确”；
//   TPL-R42、R43：“每个星球一个记录，定时更新”，五分钟更新一次——服务器按星球存一份（每个有主人的产区一条轮廓），客户端取这一份。
// 轮廓：把产区分成 16×16 格，每格记这一格里最高的零件有多高（四分之一米一档，最高 63.5 米）；有港口（停机坪）的格子另记。
// 服务器算轮廓、客户端画轮廓，都用这一段；占位堡垒、土著堡垒的轮廓客户端按同一段自己算。
using System;
using System.Globalization;
using System.Text;

namespace StarStaker.Sim
{
    public static class ZoneOutline
    {
        public const int Grid = 16;
        /// <summary>格子里记的数：0 是空的；1 到 254 是最高的零件有多高（四分之一米一档）；Port 是有港口（停机坪）。</summary>
        public const byte Port = 255;
        const float Step = 0.25f;

        /// <summary>这一座的轮廓（Grid × Grid 格，按行、x 先走）；null 或没有零件的是全 0。产区多大按 PvE 产区的规则集（和落地用的同一个数）。</summary>
        public static byte[] Of(Blueprint bp)
        {
            var cells = new byte[Grid * Grid];
            if (bp == null || bp.Parts.Length == 0) return cells;
            float cell = ZoneState.Rules(Landform.Plain, 0).ArenaSize / Grid;
            var baked = Bake.Run(bp, new Vec3(0f, 0f, 0f));
            for (int s = 0; s < baked.Solids.Items.Length; s++)
            {
                var sd = baked.Solids.Items[s];
                bool port = baked.Parts[s].Class == PartClass.Facility && baked.Parts[s].Kind == FacilityKind.Port;
                int tall = Math.Max(1, Math.Min(Port - 1, (int)Math.Ceiling((sd.Max.Y - sd.Min.Y) / Step)));
                int x0 = Clamp((int)Math.Floor(sd.Min.X / cell)), x1 = Clamp((int)Math.Floor(sd.Max.X / cell));
                int z0 = Clamp((int)Math.Floor(sd.Min.Z / cell)), z1 = Clamp((int)Math.Floor(sd.Max.Z / cell));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int k = z * Grid + x;
                        if (port) cells[k] = Port;
                        else if (cells[k] != Port && tall > cells[k]) cells[k] = (byte)tall;
                    }
            }
            return cells;
        }

        static int Clamp(int v) { return v < 0 ? 0 : v >= Grid ? Grid - 1 : v; }

        /// <summary>一格有多高（米）：空的是 0；港口按一层楼算。</summary>
        public static float Height(byte cell) { return cell == Port ? 4f : cell * Step; }

        public static bool Empty(byte[] cells) { foreach (byte c in cells) if (c != 0) return false; return true; }

        /// <summary>写成文字（每格两个十六进制数字，一共 512 个字）。</summary>
        public static string ToText(byte[] cells)
        {
            var sb = new StringBuilder(cells.Length * 2);
            foreach (byte c in cells) sb.Append(c.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        public static byte[] Parse(string text)
        {
            if (text == null || text.Length != Grid * Grid * 2) throw new FormatException("a zone outline is " + (Grid * Grid * 2) + " hex digits");
            var cells = new byte[Grid * Grid];
            for (int k = 0; k < cells.Length; k++) cells[k] = byte.Parse(text.Substring(k * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return cells;
        }
    }
}
