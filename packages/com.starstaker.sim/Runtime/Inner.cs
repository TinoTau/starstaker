// 内部世界的对局那一半（统一架构 A4 第一步；IW-006、010 至 012、020 的检查点与起终点；ARC-R60 至 R63）。
// 关卡的几何是方块体（Terrain.Solids、Movers），路线是 Terrain.Course；这里只有三件事：
//   出现在哪（起点或碰到过的最后一个检查点）、什么时候算失败（掉下去；被打倒走原有的死亡）、什么时候算通关（碰到终点）。
// 横版把人锁在一个平面上是移动的规则，写在 Motor.Step 里（服务器与客户端预测共用）。
using System;

namespace StarStaker.Sim
{
    /// <summary>有人到了终点就通关：合作闯关只有一方，赢的就是这一方。（“要不要所有人都到”没有裁定，占位。）</summary>
    public sealed class InnerGoalWinner : IWinEvaluator
    {
        public int Evaluate(Simulation s) { return s.InnerClearedTick >= 0 ? 0 : -1; }
    }

    public sealed partial class Simulation
    {
        /// <summary>按席位：碰到过的最后一个检查点（-1 是起点）、失败了几次。</summary>
        public int[] InnerCheckpoint = new int[0], InnerFails = new int[0];
        /// <summary>通关的那个 tick；没通关为 -1。</summary>
        public int InnerClearedTick = -1;

        void InitInner()
        {
            if (Terrain.Course == null) throw new InvalidOperationException("rule set '" + Rules.Name + "' is an inner world but its level '" + Rules.SolidLevel + "' has no course (start, checkpoints, goal)");
            InnerCheckpoint = new int[SlotEntity.Length]; InnerFails = new int[SlotEntity.Length];
            for (int q = 0; q < InnerCheckpoint.Length; q++) InnerCheckpoint[q] = -1;
        }

        /// <summary>这名玩家此刻该出现在哪：起点，或他碰到过的最后一个检查点（ARC-R63）。</summary>
        Vec2 InnerSpawn(int i)
        {
            var c = Terrain.Course; int cp = InnerCheckpoint[SlotOf[i]];
            Vec3 at = cp < 0 ? c.Start : c.Checkpoints[cp];
            return new Vec2(at.X, at.Z);
        }

        static bool Near(Vec3 mark, Vec2 pos, float y, float r)
        {
            float dx = mark.X - pos.X, dy = mark.Y - y, dz = mark.Z - pos.Z;
            return dx * dx + dy * dy + dz * dz <= r * r;
        }

        void StepInner()
        {
            if (Ended) return;
            var c = Terrain.Course; float r = Rules.Inner.CheckpointRadius;
            for (int q = 0; q < SlotEntity.Length; q++)
            {
                int i = SlotEntity[q];
                if (!E[i].Deployed || !E[i].Alive) continue;
                // 掉下去了：算一次失败，过 RetrySec 回到检查点。被打倒走的是原有的死亡，同样在 Die 里记一次失败
                if (E[i].M.Y < c.FailBelowY) { Die(-1, -1, i); continue; }
                // 检查点只往前记：碰到编号更大的才换
                for (int k = c.Checkpoints.Length - 1; k > InnerCheckpoint[q]; k--)
                    if (Near(c.Checkpoints[k], E[i].M.Pos, E[i].M.Y, r)) { InnerCheckpoint[q] = k; Emit(MatchEventType.InnerCheckpoint, i, k, E[i].M.Pos); break; }
                if (InnerClearedTick < 0 && Near(c.Goal, E[i].M.Pos, E[i].M.Y, r)) { InnerClearedTick = Tick; Emit(MatchEventType.InnerCleared, i, InnerFails[q], E[i].M.Pos); }
            }
        }
    }
}
