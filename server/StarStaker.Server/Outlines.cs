// 堡垒轮廓的记录（TPL-R42：“堡垒轮廓的同步最好是每个星球一个记录，定时更新就好，而不是每个用户进出都要请求最新数据”；TPL-R43：五分钟更新）。
// 服务器每颗星球存一份：这颗星球上每个有主人的产区立着的那一座的粗略轮廓（ZoneOutline，16×16 格）。启动时和之后每 5 分钟按存着的产区重算一遍；
// 客户端进宇宙时每颗星球取一次这一份（GET /colony/outlines?planet=），产区的内容改了，最晚 5 分钟以后别人才看得到（TPL-R38“可以异步更新，不需要那么精确”）。
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using StarStaker.Sim;

static partial class Program
{
    const int OutlineEverySec = 300;   // TPL-R43：五分钟更新
    /// <summary>每颗星球（ColonyWorld.Planets 的序号）一份：一行一个有主人的产区“编号 轮廓文字”。整份换，不改里面。</summary>
    static volatile string[] outlineRecords = new string[0];
    static Timer outlineTimer;

    static void StartOutlines() { outlineTimer = new Timer(_ => RefreshOutlines(), null, TimeSpan.Zero, TimeSpan.FromSeconds(OutlineEverySec)); }

    static void RefreshOutlines()
    {
        try
        {
            var sb = new StringBuilder[ColonyWorld.Planets.Length];
            for (int p = 0; p < sb.Length; p++) sb[p] = new StringBuilder();
            foreach (var z in estates.ColonyOwners())
            {
                int p = ColonyWorld.PlanetIndex(z.Planet);
                if (p < 0) continue;
                byte[] cells;
                try { cells = ZoneOutline.Of(Blueprint.Parse(z.Layout)); }
                catch (Exception e) when (e is FormatException || e is ArgumentException || e is InvalidOperationException) { Console.WriteLine("outlines: zone " + z.Slot + " could not be read: " + e.Message); continue; }
                sb[p].Append(z.Number).Append(' ').Append(ZoneOutline.ToText(cells)).Append('\n');
            }
            var records = new string[sb.Length];
            for (int p = 0; p < sb.Length; p++) records[p] = sb[p].ToString();
            outlineRecords = records;
        }
        catch (Exception e) { Console.WriteLine("outlines: could not be refreshed: " + e.Message); }   // 这一轮没算成：留着上一份，下一轮再算
    }

    /// <summary>这颗星球的那一份（还没算过是空的）。</summary>
    static string OutlinesOf(int planet) { var r = outlineRecords; return planet >= 0 && planet < r.Length ? r[planet] : ""; }
}
