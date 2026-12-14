// 按名字登记的内容（代码审查 2026-12-14：载具、堡垒、产区里的堡垒、关卡原来各有一份同样写法的登记表，而且只加不删）。
// 服务器和客户端在开房间前各登记同一份，规则集按名字选它。满了以后丢掉最早登记的（再登记一次同一个名字算最新的）。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public sealed class Registry<T> where T : class
    {
        /// <summary>最多留多少份（占位）：一个房间只用得到一两份；要有这么多份更新的登记，早先那一份才会被丢掉。</summary>
        public const int Capacity = 4096;
        readonly Dictionary<string, T> items = new Dictionary<string, T>();
        readonly LinkedList<string> order = new LinkedList<string>();
        readonly object gate = new object();

        public void Put(string name, T item)
        {
            lock (gate)
            {
                if (items.ContainsKey(name)) order.Remove(name);
                items[name] = item; order.AddLast(name);
                while (order.Count > Capacity) { items.Remove(order.First.Value); order.RemoveFirst(); }
            }
        }

        public T Find(string name) { lock (gate) { T item; return items.TryGetValue(name, out item) ? item : null; } }
        public int Count { get { lock (gate) return items.Count; } }
    }
}
