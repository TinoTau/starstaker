// 客户端：玩家的 AI 识别的物体（STN-R128；服务器 LooksApi.cs）。家具绑着编号，画的时候按编号取一次物体（名字、比例），取不到就画占位的样子。模型文件还没有。
using System.Collections.Generic;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        readonly Dictionary<string, FurnitureLook> lookBook = new Dictionary<string, FurnitureLook>();   // 取过的；值是 null：正在取、或者没有这一个

        /// <summary>编号是 id 的物体；没绑（null）、还没取到、没有这一个都返回 null。第一次问的时候去取。</summary>
        FurnitureLook LookOf(string id)
        {
            if (id == null) return null;
            FurnitureLook l;
            if (lookBook.TryGetValue(id, out l)) return l;
            lookBook[id] = null;
            StartCoroutine(Http("GET", "/looks/" + id + "?", text => KeepLooks(text), why => { }));
            return null;
        }

        string LookName(string id) { var l = LookOf(id); return l != null ? l.Name : id.Substring(0, 6); }

        /// <summary>服务器回的几行记进 lookBook，返回这几个。</summary>
        List<FurnitureLook> KeepLooks(string text)
        {
            var list = new List<FurnitureLook>();
            foreach (var row in Rows(text, 5))
            {
                var l = new FurnitureLook { Id = row[0], Name = row[1], HalfX = FloatText.Parse(row[2], "look"), HalfY = FloatText.Parse(row[3], "look"), HalfZ = FloatText.Parse(row[4], "look") };
                lookBook[l.Id] = l; list.Add(l);
            }
            return list;
        }
    }
}
