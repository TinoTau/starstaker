// 聊天里的一句（STN-R170）：服务器推给客户端的（SChat）和客户端手上存着的是同一样东西。频道的键怎么写见服务器的 Chat.cs。
namespace StarStaker.Sim.Net
{
    /// <summary>Id 越大越晚；Channel 频道的键；Nickname 谁说的；Items 话里夹着的物品（ChatItems.cs）。</summary>
    public sealed class ChatWords { public long Id; public string Channel, Nickname, Text; public string[] Items = new string[0]; }
}
