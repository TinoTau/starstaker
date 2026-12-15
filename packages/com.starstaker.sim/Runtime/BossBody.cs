// 首领的方块体与动作模组（BOSS-R01 至 R04，用户 2026-12-11 23:51；ARC-R452，用户 2026-12-15 00:49：
// “请实现首领方块体，目标是让玩家能体验类似怪物猎人的游戏方式，能够对首领进行装甲破坏，尾部断裂的效果”）。
//
// 身体是一组方块（BossBlock），挂在几根骨头上（BossBone：骨盆、躯干、头、两臂、两腿、三节尾巴）；每根骨头绕自己的关节转。
// 一个招式（BossMove）分前摇、生效、收招三段（BOSS-P02），各有固定的 tick 数；每一段把骨头从一个姿势转到下一个姿势。
// 姿势只由“哪一招、走到第几个 tick”决定（BossPose）：模拟、客户端预测、画面都从同一个函数（BossBody.Place）得到方块此刻在哪。
// 命中判定用的体积（PartVolume）由方块得出：每块方块沿它最长的一边排一串球（HitGeometry 对球判定，球面场地也认）。
// 生效段里，招式指定的那几个部位扫到谁，谁挨打（Simulation 的 BossStrike，走统一的伤害入口）。
//
// 坐标：身体自己的坐标系，Vec3 的 X 沿朝向（前）、Y 向上（离脚底的高度）、Z 向左——与 HitGeometry 里部位的 Forward、Up、Side 一一对应。
// 没有复用 VehicleRig：它一份蓝图只有“全关到全开”一个参数（加一个来回摆），首领的每根骨头各转各的；方块（Solid）是同一种。
using System;
using System.Collections.Generic;

namespace StarStaker.Sim
{
    /// <summary>首领身上一根骨头：父骨头（-1 是根）、关节在哪（站直时，身体坐标）。</summary>
    public sealed class BossBone { public string Name; public int Parent; public Vec3 Joint; }

    /// <summary>
    /// 首领身上一块方块：算在哪个部位上（PartDef 的序号）、挂在哪根骨头上、站直时的中心与三个半边长。
    /// Armour：护甲片——只是画面，部位被破坏以后不画（装甲破坏）；不出命中体积。Tip：尾尖那一截——断裂以后画成掉在地上的一截（PVE-44：只是画面，ARC-R453 甩尾的范围不变）。
    /// </summary>
    public sealed class BossBlock { public int Part, Bone; public Vec3 Centre, Half; public bool Armour, Tip; }

    /// <summary>一个姿势：每根骨头三个角（度）——偏航（向左转）、俯仰（向前倾）、滚转（向左歪）；Drop：整个身体往下沉多少米（跪倒）。</summary>
    public sealed class BossKey
    {
        public readonly float[] Angles; public float Drop;
        public BossKey(int bones) { Angles = new float[bones * 3]; }
        public BossKey Turn(int bone, float yaw, float pitch, float roll) { Angles[bone * 3] = yaw; Angles[bone * 3 + 1] = pitch; Angles[bone * 3 + 2] = roll; return this; }
    }

    /// <summary>
    /// 一个招式（BOSS-P02）。三段的时长；生效段里 Strike 这几个部位（位掩码）的体积往外再算 Reach 米，扫到的敌方身体挨一下（每招每个目标只挨一次），伤害是首领武器的伤害乘 DamageMul。
    /// GroundOnly：只打脚踩在地上的（踩踏的震波，跳起来躲得开）。ImpactOnly：只在生效段的最后一个 tick 结算（脚落地的那一下）。
    /// 什么时候出这一招：目标在身体的哪个方位（相对朝向的角度，左正右负，FromDeg 到 ToDeg；Behind 为真时是“这个范围以外”）、离身体中心不超过 MaxDist。
    /// Ready：前摇走完时的姿势；Hit：生效段走完时的姿势；收招段从 Hit 回到站直。
    /// </summary>
    public sealed class BossMove
    {
        public string Name;
        public float WindupSec, ActiveSec, RecoverSec;
        public int Strike; public float Reach, DamageMul = 1f; public bool GroundOnly, ImpactOnly;
        public float FromDeg, ToDeg, MaxDist; public bool Behind;
        public BossKey Ready, Hit;
        public float TotalSec { get { return WindupSec + ActiveSec + RecoverSec; } }
    }

    /// <summary>首领此刻的姿势由什么决定：Kind 0 站着、1 起是第几招（BossBody.Moves 的序号加 1）、Down 是被打出硬直跪倒；Ticks 是这一招（或跪倒）走了几个 tick。</summary>
    public struct BossPose
    {
        public const byte Idle = 0, Down = 255;
        public byte Kind; public int Ticks;
        public bool Same(BossPose o) { return Kind == o.Kind && Ticks == o.Ticks; }
    }

    /// <summary>命中判定用的一个球（身体坐标）：算在哪个部位上。</summary>
    public struct PartVolume { public int Part; public float Forward, Side, Up, Radius; }

    public enum BossPhase : byte { None = 0, Windup = 1, Active = 2, Recover = 3 }

    /// <summary>一种首领的身体：骨头、方块、招式。写在单位定义上（UnitDef.Body），与部位（UnitDef.Parts）配套。</summary>
    public sealed class BossBody
    {
        public BossBone[] Bones; public BossBlock[] Blocks; public BossMove[] Moves;
        public BossKey DownKey;                 // 硬直时跪倒的姿势（BOSS-P04：倒地是所有人的输出窗口——头低下来，近战够得着）
        public float DownBlendSec = 0.4f;       // 占位：跪下去用多久
        public float TurnDegPerSec = 90f;       // 占位：每秒转多少度（转得慢，玩家才绕得到身后去砍尾巴）
        public float MoveGapSec = 0.6f;         // 占位：两招之间至少隔这么久
        public float OpeningMul = 1.2f;         // 占位：收招段是破绽，这时挨的打乘这么多（BOSS-P04）
        public int[] MainBlock;                 // 每个部位的“主方块”（掉素材、自动瞄准指的那一处）：Blocks 里第一块不是护甲的
        int[] volFirst;                         // 每块方块的球从第几个起（护甲片没有球）
        public int VolumeCount { get; private set; }
        public float Bound { get; private set; }  // 站直时离身体中心最远的那一点的水平距离（粗筛用）

        /// <summary>搭好骨头、方块、招式以后调一次：数出每块出几个球、每个部位的主方块。</summary>
        public BossBody Finish(int parts)
        {
            MainBlock = new int[parts]; for (int k = 0; k < parts; k++) MainBlock[k] = -1;
            volFirst = new int[Blocks.Length + 1];
            int n = 0; float bound = 0f;
            for (int b = 0; b < Blocks.Length; b++)
            {
                volFirst[b] = n;
                var bl = Blocks[b];
                if (bl.Part < 0 || bl.Part >= parts) throw new ArgumentException("boss block " + b + " names part " + bl.Part + " of " + parts);
                if (!bl.Armour) { n += Balls(bl.Half); if (MainBlock[bl.Part] < 0) MainBlock[bl.Part] = b; }
                bound = Math.Max(bound, (float)Math.Sqrt(bl.Centre.X * bl.Centre.X + bl.Centre.Z * bl.Centre.Z) + Math.Max(bl.Half.X, Math.Max(bl.Half.Y, bl.Half.Z)));
            }
            volFirst[Blocks.Length] = n; VolumeCount = n; Bound = bound;
            for (int k = 0; k < parts; k++) if (MainBlock[k] < 0) throw new ArgumentException("boss part " + k + " has no block");
            return this;
        }

        // 一块方块出几个球：球的半径取三个半边长里中间的那个，沿最长的一边排，排到盖住为止
        static void Sizes(Vec3 h, out float longest, out float radius, out int axis)
        {
            axis = h.X >= h.Y && h.X >= h.Z ? 0 : h.Y >= h.Z ? 1 : 2;
            longest = axis == 0 ? h.X : axis == 1 ? h.Y : h.Z;
            float a = axis == 0 ? h.Y : h.X, b = axis == 2 ? h.Y : h.Z;
            radius = Math.Max(a, b);
        }
        static int Balls(Vec3 h) { float l, r; int ax; Sizes(h, out l, out r, out ax); return Math.Max(1, (int)Math.Ceiling(l / r - 0.25f)); }

        public static int TicksOf(float sec, int tickHz) { return Math.Max(1, (int)Math.Round(sec * tickHz)); }

        /// <summary>第 move 招走到第 ticks 个 tick 时在哪一段；k 是这一段走了几成（0 到 1）。走完了返回 None。</summary>
        public BossPhase PhaseOf(int move, int ticks, int tickHz, out float k)
        {
            var m = Moves[move];
            int w = TicksOf(m.WindupSec, tickHz), a = TicksOf(m.ActiveSec, tickHz), r = TicksOf(m.RecoverSec, tickHz);
            if (ticks < w) { k = ticks / (float)w; return BossPhase.Windup; }
            if (ticks < w + a) { k = (ticks - w + 1) / (float)a; return BossPhase.Active; }
            if (ticks < w + a + r) { k = (ticks - w - a + 1) / (float)r; return BossPhase.Recover; }
            k = 1f; return BossPhase.None;
        }
        public int TotalTicks(int move, int tickHz) { var m = Moves[move]; return TicksOf(m.WindupSec, tickHz) + TicksOf(m.ActiveSec, tickHz) + TicksOf(m.RecoverSec, tickHz); }

        static float Ease(float k) { return k * k * (3f - 2f * k); }

        /// <summary>此刻每根骨头的三个角与下沉多少：写进 angles（长度 Bones × 3），返回下沉的米数。</summary>
        float AnglesAt(BossPose p, int tickHz, float[] angles)
        {
            BossKey from = null, to = null; float k = 0f;
            if (p.Kind == BossPose.Down) { to = DownKey; k = Math.Min(1f, p.Ticks / (float)TicksOf(DownBlendSec, tickHz)); }
            else if (p.Kind != BossPose.Idle && p.Kind <= Moves.Length)
            {
                var m = Moves[p.Kind - 1];
                switch (PhaseOf(p.Kind - 1, p.Ticks, tickHz, out k))
                {
                    case BossPhase.Windup: to = m.Ready; break;
                    case BossPhase.Active: from = m.Ready; to = m.Hit; break;
                    case BossPhase.Recover: from = m.Hit; break;
                }
            }
            float e = Ease(k), drop = (from != null ? from.Drop : 0f) * (1f - e) + (to != null ? to.Drop : 0f) * e;
            for (int i = 0; i < angles.Length; i++) angles[i] = (from != null ? from.Angles[i] : 0f) * (1f - e) + (to != null ? to.Angles[i] : 0f) * e;
            return drop;
        }

        /// <summary>一份工作区（免得每个 tick 新开数组）：每根骨头的朝向与关节位置、每块方块摆好的样子。一头首领一份。</summary>
        public sealed class Work
        {
            public readonly float[] Angles; public readonly Vec3[] AxF, AxU, AxS, Joint; public readonly Solid[] Blocks; public readonly PartVolume[] Volumes;
            public BossPose At; public bool Has;
            public Work(BossBody b)
            {
                int n = b.Bones.Length;
                Angles = new float[n * 3]; AxF = new Vec3[n]; AxU = new Vec3[n]; AxS = new Vec3[n]; Joint = new Vec3[n];
                Blocks = new Solid[b.Blocks.Length]; Volumes = new PartVolume[b.VolumeCount];
            }
        }

        static Vec3 Mul(Vec3 f, Vec3 u, Vec3 s, Vec3 v) { return f * v.X + u * v.Y + s * v.Z; }

        /// <summary>
        /// 把身体摆成姿势 p：w.Blocks 是每块方块（身体坐标：中心、三条轴——Solid 的 X、Y、Z 就是前、上、左），w.Volumes 是命中用的球。
        /// 同一个姿势再问不重算。模拟、客户端预测、画面都从这里取。
        /// </summary>
        public Work Place(BossPose p, int tickHz, Work w)
        {
            if (w.Has && w.At.Same(p)) return w;
            float drop = AnglesAt(p, tickHz, w.Angles);
            for (int b = 0; b < Bones.Length; b++)
            {
                double y = w.Angles[b * 3] * Math.PI / 180.0, pt = w.Angles[b * 3 + 1] * Math.PI / 180.0, r = w.Angles[b * 3 + 2] * Math.PI / 180.0;
                float cy = (float)Math.Cos(y), sy = (float)Math.Sin(y), cp = (float)Math.Cos(pt), sp = (float)Math.Sin(pt), cr = (float)Math.Cos(r), sr = (float)Math.Sin(r);
                // 自己的转动 = 偏航 · 俯仰 · 滚转。偏航：前转向左；俯仰：上倒向前（前压向下）；滚转：上歪向左。三列是前、上、左三条轴转完以后的样子
                Vec3 pf = new Vec3(cp, -sp, 0f), pu = new Vec3(sp * cr, cp * cr, sr), ps = new Vec3(-sp * sr, -cp * sr, cr);   // 俯仰 · 滚转
                Vec3 lf = new Vec3(cy * pf.X - sy * pf.Z, pf.Y, sy * pf.X + cy * pf.Z), lu = new Vec3(cy * pu.X - sy * pu.Z, pu.Y, sy * pu.X + cy * pu.Z), ls = new Vec3(cy * ps.X - sy * ps.Z, ps.Y, sy * ps.X + cy * ps.Z);
                int par = Bones[b].Parent;
                if (par < 0) { w.AxF[b] = lf; w.AxU[b] = lu; w.AxS[b] = ls; w.Joint[b] = new Vec3(Bones[b].Joint.X, Bones[b].Joint.Y - drop, Bones[b].Joint.Z); }
                else
                {
                    Vec3 f = w.AxF[par], u = w.AxU[par], s = w.AxS[par];
                    w.AxF[b] = Mul(f, u, s, lf); w.AxU[b] = Mul(f, u, s, lu); w.AxS[b] = Mul(f, u, s, ls);
                    w.Joint[b] = w.Joint[par] + Mul(f, u, s, Bones[b].Joint - Bones[par].Joint);
                }
            }
            int n = 0;
            for (int i = 0; i < Blocks.Length; i++)
            {
                var bl = Blocks[i]; int b = bl.Bone;
                var s = new Solid { Half = bl.Half, AxisX = w.AxF[b], AxisY = w.AxU[b], AxisZ = w.AxS[b] };
                s.Centre = w.Joint[b] + Mul(w.AxF[b], w.AxU[b], w.AxS[b], bl.Centre - Bones[b].Joint);
                w.Blocks[i] = s;
                if (bl.Armour) continue;
                float longest, radius; int axis; Sizes(bl.Half, out longest, out radius, out axis);
                int balls = Balls(bl.Half);
                Vec3 along = axis == 0 ? s.AxisX : axis == 1 ? s.AxisY : s.AxisZ;
                for (int k = 0; k < balls; k++)
                {
                    float off = balls == 1 ? 0f : -(longest - radius) + 2f * (longest - radius) * k / (balls - 1);
                    Vec3 c = s.Centre + along * off;
                    w.Volumes[n++] = new PartVolume { Part = bl.Part, Forward = c.X, Up = c.Y, Side = c.Z, Radius = radius };
                }
            }
            w.At = p; w.Has = true;
            return w;
        }

        /// <summary>第 b 块方块的球是 Volumes 里从哪到哪（护甲片是空的）。</summary>
        public void VolumesOfBlock(int b, out int first, out int end) { first = volFirst[b]; end = volFirst[b + 1]; }
    }

    /// <summary>内置的首领身体（占位的造型与数值）。</summary>
    public static class BossBodies
    {
        public const int Pelvis = 0, Torso = 1, Head = 2, ArmL = 3, ArmR = 4, LegL = 5, LegR = 6, Tail1 = 7, Tail2 = 8, Tail3 = 9;
        public const int MoveTail = 0, MoveStomp = 1, MoveClawR = 2, MoveClawL = 3;

        static BossBlock B(int part, int bone, float f, float u, float s, float hf, float hu, float hs) { return new BossBlock { Part = part, Bone = bone, Centre = new Vec3(f, u, s), Half = new Vec3(hf, hu, hs) }; }
        static BossBlock Plate(int part, int bone, float f, float u, float s, float hf, float hu, float hs) { var b = B(part, bone, f, u, s, hf, hu, hs); b.Armour = true; return b; }

        /// <summary>
        /// 巨大化的土著首领（PVE-23），约 9 米高的人形、拖一条 6 米多的尾巴：头、胸壳、双手（连手臂）、双脚（连腿）、尾巴（三节，尾尖那一节是断裂时掉的三分之一，PVE-44）。
        /// 每个部位外面有护甲片（胸甲、头冠、护臂、护胫、尾鳞），部位被破坏以后掉下来。
        /// 招式（ARC-R455，用户 2026-12-15：爪击横扫、踩踏、甩尾）；前摇 1 到 1.5 秒、收招 1 到 2 秒（ARC-R454“体型不变，前后摇拉长”；占位）。
        /// </summary>
        public static BossBody Chief()
        {
            const int head = MatchRuleSet.PartHead, chest = MatchRuleSet.PartChest, handL = MatchRuleSet.PartHandL, handR = MatchRuleSet.PartHandR,
                      footL = MatchRuleSet.PartFootL, footR = MatchRuleSet.PartFootR, tail = MatchRuleSet.PartTail;
            var body = new BossBody();
            // 巨大化以后是四脚着地的动物形态（ARC-R462）：身子横着，前爪（手）、后腿（脚）四条腿撑地，尾巴拖在身后。
            // 身体坐标：+x 朝前、+y 朝上、+z 朝左。肩高 3 米多，从鼻尖到尾尖 14 米多。全是占位，等美术。
            body.Bones = new[]
            {
                new BossBone { Name = "pelvis", Parent = -1,     Joint = new Vec3(-2.0f, 3.2f, 0f) },
                new BossBone { Name = "torso",  Parent = Pelvis, Joint = new Vec3(-1.0f, 3.3f, 0f) },
                new BossBone { Name = "head",   Parent = Torso,  Joint = new Vec3(3.0f, 3.6f, 0f) },
                new BossBone { Name = "arm-l",  Parent = Torso,  Joint = new Vec3(2.0f, 3.0f, 1.7f) },
                new BossBone { Name = "arm-r",  Parent = Torso,  Joint = new Vec3(2.0f, 3.0f, -1.7f) },
                new BossBone { Name = "leg-l",  Parent = Pelvis, Joint = new Vec3(-2.2f, 3.0f, 1.7f) },
                new BossBone { Name = "leg-r",  Parent = Pelvis, Joint = new Vec3(-2.2f, 3.0f, -1.7f) },
                new BossBone { Name = "tail-1", Parent = Pelvis, Joint = new Vec3(-3.2f, 3.2f, 0f) },
                new BossBone { Name = "tail-2", Parent = Tail1,  Joint = new Vec3(-5.2f, 2.8f, 0f) },
                new BossBone { Name = "tail-3", Parent = Tail2,  Joint = new Vec3(-7.2f, 2.3f, 0f) },
            };
            var tip = B(tail, Tail3, -8.2f, 2.1f, 0f, 1.1f, 0.38f, 0.38f); tip.Tip = true;
            body.Blocks = new[]
            {
                // 每个部位的第一块是它的主方块；护甲片（Plate）：头壳、胸壳（背上）、爪尖、后腿的护胫、尾巴上的鳞
                B(head, Head, 4.0f, 3.7f, 0f, 1.0f, 0.8f, 0.9f), B(head, Head, 5.3f, 3.3f, 0f, 0.5f, 0.4f, 0.55f), Plate(head, Head, 3.9f, 4.62f, 0f, 0.9f, 0.14f, 0.7f),
                B(chest, Torso, 1.0f, 3.4f, 0f, 2.0f, 1.1f, 1.5f), B(chest, Pelvis, -2.2f, 3.3f, 0f, 1.2f, 1.0f, 1.4f), Plate(chest, Torso, 1.0f, 4.62f, 0f, 1.8f, 0.14f, 1.3f),
                B(handL, ArmL, 2.6f, 0.4f, 1.7f, 0.9f, 0.4f, 0.7f), B(handL, ArmL, 2.0f, 1.7f, 1.7f, 0.55f, 1.3f, 0.55f), Plate(handL, ArmL, 3.6f, 0.4f, 1.7f, 0.3f, 0.3f, 0.6f),
                B(handR, ArmR, 2.6f, 0.4f, -1.7f, 0.9f, 0.4f, 0.7f), B(handR, ArmR, 2.0f, 1.7f, -1.7f, 0.55f, 1.3f, 0.55f), Plate(handR, ArmR, 3.6f, 0.4f, -1.7f, 0.3f, 0.3f, 0.6f),
                B(footL, LegL, -1.8f, 0.4f, 1.7f, 0.9f, 0.4f, 0.7f), B(footL, LegL, -2.2f, 1.7f, 1.7f, 0.6f, 1.3f, 0.6f), Plate(footL, LegL, -2.2f, 1.5f, 1.7f, 0.75f, 0.7f, 0.75f),
                B(footR, LegR, -1.8f, 0.4f, -1.7f, 0.9f, 0.4f, 0.7f), B(footR, LegR, -2.2f, 1.7f, -1.7f, 0.6f, 1.3f, 0.6f), Plate(footR, LegR, -2.2f, 1.5f, -1.7f, 0.75f, 0.7f, 0.75f),
                B(tail, Tail2, -6.2f, 2.5f, 0f, 1.1f, 0.45f, 0.45f), B(tail, Tail1, -4.2f, 3.0f, 0f, 1.1f, 0.55f, 0.55f), tip, Plate(tail, Tail1, -4.2f, 3.63f, 0f, 1.0f, 0.1f, 0.5f),
            };
            int n = body.Bones.Length;
            // 倒地（硬直、腿被打倒，ARC-R473）：整个身子趴到地上，四条腿往两边摊开，头和尾巴都落到近战够得着的高度
            body.DownKey = new BossKey(n) { Drop = 2.0f }.Turn(Head, 0f, 18f, 0f)
                .Turn(ArmL, 0f, -70f, 35f).Turn(ArmR, 0f, -70f, -35f).Turn(LegL, 0f, 70f, 35f).Turn(LegR, 0f, 70f, -35f).Turn(Tail1, 0f, 12f, 0f);
            body.Moves = new BossMove[4];
            // 甩尾：打绕到身后去的人。尾巴先卷到一边，再一路甩到另一边，三节一节比一节甩得多；后半身跟着拧
            body.Moves[MoveTail] = new BossMove
            {
                Name = "tail-sweep", WindupSec = 1.4f, ActiveSec = 0.5f, RecoverSec = 1.8f, Strike = 1 << tail, Reach = 0.6f, DamageMul = 1.2f,
                Behind = true, FromDeg = -100f, ToDeg = 100f, MaxDist = 10.5f,
                Ready = new BossKey(n).Turn(Pelvis, -20f, 0f, 0f).Turn(Torso, 20f, 0f, 0f).Turn(Tail1, -45f, 0f, 0f).Turn(Tail2, -30f, 0f, 0f).Turn(Tail3, -25f, 0f, 0f),
                Hit = new BossKey(n).Turn(Pelvis, 20f, 0f, 0f).Turn(Torso, -20f, 0f, 0f).Turn(Tail1, 45f, 0f, 0f).Turn(Tail2, 30f, 0f, 0f).Turn(Tail3, 25f, 0f, 0f),
            };
            // 踩踏：前半身抬起来、两只前爪一起跺下去，震波打前爪边一圈站在地上的（跳起来躲得开）
            body.Moves[MoveStomp] = new BossMove
            {
                Name = "stomp", WindupSec = 1.2f, ActiveSec = 0.25f, RecoverSec = 1.5f, Strike = (1 << handL) | (1 << handR), Reach = 2.4f, DamageMul = 1.3f, GroundOnly = true, ImpactOnly = true,
                FromDeg = -110f, ToDeg = 110f, MaxDist = 5.2f,
                Ready = new BossKey(n).Turn(Torso, 0f, -32f, 0f).Turn(Head, 0f, 20f, 0f).Turn(ArmL, 0f, -25f, 0f).Turn(ArmR, 0f, -25f, 0f).Turn(Tail1, 0f, 10f, 0f),
                Hit = new BossKey(n).Turn(Torso, 0f, 4f, 0f).Turn(Head, 0f, 10f, 0f),
            };
            // 前爪横扫（右爪）：前半身拧向右边，右爪离地往前伸，从右往左贴着地面扫过去
            body.Moves[MoveClawR] = new BossMove
            {
                Name = "claw-right", WindupSec = 1.0f, ActiveSec = 0.35f, RecoverSec = 1.2f, Strike = 1 << handR, Reach = 2.0f,
                FromDeg = -85f, ToDeg = 30f, MaxDist = 7.5f,
                Ready = new BossKey(n).Turn(Torso, -40f, 0f, 0f).Turn(ArmR, 0f, -65f, 0f).Turn(Head, 20f, 0f, 0f),
                Hit = new BossKey(n).Turn(Torso, 40f, 0f, 0f).Turn(ArmR, 0f, -65f, 0f).Turn(Head, -20f, 0f, 0f),
            };
            // 前爪横扫（左爪）：上一招的镜像
            body.Moves[MoveClawL] = new BossMove
            {
                Name = "claw-left", WindupSec = 1.0f, ActiveSec = 0.35f, RecoverSec = 1.2f, Strike = 1 << handL, Reach = 2.0f,
                FromDeg = -30f, ToDeg = 85f, MaxDist = 7.5f,
                Ready = new BossKey(n).Turn(Torso, 40f, 0f, 0f).Turn(ArmL, 0f, -65f, 0f).Turn(Head, -20f, 0f, 0f),
                Hit = new BossKey(n).Turn(Torso, -40f, 0f, 0f).Turn(ArmL, 0f, -65f, 0f).Turn(Head, 20f, 0f, 0f),
            };
            return body.Finish(7);
        }
    }
}
