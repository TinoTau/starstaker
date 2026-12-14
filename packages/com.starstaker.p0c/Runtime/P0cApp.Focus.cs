// 指挥室大门上的两面“透镜”（用户 2026-12-14）：
// ARC-R376、R377：“屋里可以切换视角，对着门外看也能看到外面，但需要有景深……”，“景深的意思是使用凹透镜的效果，把门外的事物都缩小，看上去就不会有巨型单位从门口经过了”。
// ARC-R378：“我发现从门外看室内，物品太小了，能否给门外看室内也加一个放大镜，能看到放大的物体？”——选的是“门洞里的放大镜”“只在第三、第一人称”。
// 人在指挥室里变小了（ARC-R371）。第一、第三人称下：自己在屋里，屋外的一切缩小；自己在屋外，透过门洞看到的屋里放大。比例都是人变小的那个比例。
// 实现在 ArenaView.Lens.cs。
using UnityEngine;
using StarStaker.Sim;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>每帧开头、画任何东西之前调。俯视时两面透镜都不开。每间功能设施的大门都有（ARC-R358）。</summary>
        void CommandLens()
        {
            var t = core.Terrain;
            if (t.FortRooms.Length == 0 || !CloseView) { view.SetLens(1f, -1, null); return; }
            var c = core.Rules.Pve.Fort.Command;
            float w = Mathf.SmoothStep(0f, 1f, commandZoom);   // 进出屋的过渡
            if (w > 0f) view.SetLens(Mathf.Lerp(1f, t.CommandScale, w), lastIndoorRoom, c);
            else view.SetLens(1f / t.CommandScale, -1, c);
        }
    }
}
