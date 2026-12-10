// 自动瞄准选谁（只是“朝哪里瞄”的决定，命中判定不在这里）。放在模拟包里是为了能测：客户端把候选目标离准星（俯视时是鼠标）的屏幕距离算好交进来。
using System.Collections.Generic;

namespace StarStaker.Sim
{
    public enum AimPickKind { None = 0, Body = 1, Eye = 2 }

    public static class AimAssist
    {
        /// <summary>
        /// 规则（ROG-08、ROG-10，用户 2026-12-10）：
        /// - 第一、第三人称（closeView）只有主武器追踪等级大于 0 才有自动瞄准——追踪与爆头二选一，没升追踪的要自己瞄；俯视一直有（鼠标给不出高度）。
        /// - 候选是敌人的身体和敌方打得中的真眼，离准星不到 pickPx 才算指着。
        /// - 第一、第三人称，以及俯视下的近战：谁离准星近瞄谁，所以抬高枪口就换到头顶的眼上。
        /// - 俯视下的远程武器：眼优先——有眼在 pickPx 以内就瞄眼（哪怕敌人的身体更近）；指着某个敌人而他头顶（水平 eyeOverDist 以内）有眼，也瞄那只眼。
        /// bodyPx、eyePx：各候选离准星的屏幕距离（在镜头后面的给 float.MaxValue）；bodyPos、eyePos：它们在场地上的位置。返回选中的种类，index 是它在各自列表里的下标。
        /// </summary>
        public static AimPickKind Pick(bool closeView, int trackLevel, bool ranged, float pickPx, float eyeOverDist,
            IList<float> bodyPx, IList<Vec2> bodyPos, IList<float> eyePx, IList<Vec2> eyePos, out int index)
        {
            index = -1;
            if (closeView && trackLevel <= 0) return AimPickKind.None;
            var kind = AimPickKind.None; float best = pickPx;
            for (int i = 0; i < bodyPx.Count; i++) if (bodyPx[i] < best) { best = bodyPx[i]; index = i; kind = AimPickKind.Body; }
            bool eyeFirst = !closeView && ranged;
            float eyeBest = eyeFirst ? pickPx : best; int eye = -1;
            for (int k = 0; k < eyePx.Count; k++) if (eyePx[k] < eyeBest) { eyeBest = eyePx[k]; eye = k; }
            if (eye < 0 && eyeFirst && kind == AimPickKind.Body)
                for (int k = 0; k < eyePos.Count && eye < 0; k++)
                    if (Vec2.DistSq(eyePos[k], bodyPos[index]) <= eyeOverDist * eyeOverDist) eye = k;
            if (eye >= 0) { index = eye; return AimPickKind.Eye; }
            return kind;
        }
    }
}
