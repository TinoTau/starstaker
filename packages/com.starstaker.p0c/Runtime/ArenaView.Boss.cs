// 画面：首领的方块体（ARC-R452）。全部是占位画法（美术以后再做）。成员：DrawBoss、DrawBossPiece、DrawTelegraph。
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    public sealed partial class ArenaView
    {
        static readonly Color BossFlesh = new Color(0.62f, 0.2f, 0.2f), BossBroken = new Color(0.86f, 0.42f, 0.14f), BossArmour = new Color(0.78f, 0.74f, 0.66f), BossCut = new Color(0.55f, 0.05f, 0.05f);

        static Matrix4x4 BlockMatrix(in Solid s, float grow)
        {
            var m = Matrix4x4.identity;
            m.SetColumn(0, new Vector4(s.AxisX.X, s.AxisX.Y, s.AxisX.Z, 0f) * (2f * s.Half.X * grow));
            m.SetColumn(1, new Vector4(s.AxisY.X, s.AxisY.Y, s.AxisY.Z, 0f) * (2f * s.Half.Y * grow));
            m.SetColumn(2, new Vector4(s.AxisZ.X, s.AxisZ.Y, s.AxisZ.Z, 0f) * (2f * s.Half.Z * grow));
            m.SetColumn(3, new Vector4(s.Centre.X, s.Centre.Y, s.Centre.Z, 1f));
            return m;
        }

        /// <summary>
        /// 首领：按摆好的方块一块一块画（placed 与命中判定是同一份 BossBody.Place）。stage(part) 是各部位的阶段：
        /// 完好——肉是暗红色，外面的护甲片是浅色；被破坏——护甲片掉了（不画），肉变成橙色（装甲破坏，PVE-93 打这里有加成）；
        /// 断裂——尾尖那一截不画，断口画一块暗红（掉下来的那一截由 DrawBossPiece 画在地上，PVE-44）。
        /// falling(part) 在 0 到 1 之间：这个部位刚被破坏，护甲片还在往下掉——按它掉了几成画在半路上。
        /// 卡肉（ARC-R456）：hitPart 这个部位的方块整体挪 hitShake（抖）、颜色按 hitFlash 往白里靠。
        /// </summary>
        public void DrawBoss(Vector3 p, float facing, BossBody body, BossBody.Work placed, System.Func<int, int> stage, System.Func<int, float> falling, int faction, float shield01, int hitPart, Vector3 hitShake, float hitFlash)
        {
            var root = Trs(p, -facing * Mathf.Rad2Deg, Vector3.one);
            float top = 0f;
            for (int i = 0; i < body.Blocks.Length; i++)
            {
                var bl = body.Blocks[i]; var s = placed.Blocks[i];
                int st = stage(bl.Part);
                bool struck = bl.Part == hitPart;
                if (struck) s.Centre = new Vec3(s.Centre.X + hitShake.x, s.Centre.Y + hitShake.y, s.Centre.Z + hitShake.z);
                top = Mathf.Max(top, s.Centre.Y + bl.Half.Y);
                if (bl.Tip && st == PartState.Severed)
                {
                    // 断口：尾尖原来接着的那一头画一小块暗红
                    Vector3 stump = new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z) + new Vector3(s.AxisX.X, s.AxisX.Y, s.AxisX.Z) * bl.Half.X;
                    Draw(box, lit, root * Matrix4x4.TRS(stump, Quaternion.identity, Vector3.one * (bl.Half.Y * 2.4f)), BossCut);
                    continue;
                }
                if (bl.Armour)
                {
                    if (st == PartState.Intact) { Draw(box, lit, root * BlockMatrix(in s, 1f), struck ? Color.Lerp(BossArmour, Color.white, hitFlash) : BossArmour); continue; }
                    float k = falling(bl.Part);
                    if (k <= 0f || k >= 1f) continue;
                    // 正在掉：往下落、往外翻，落到地面为止
                    var m = BlockMatrix(in s, 1f);
                    Vector3 at = m.GetColumn(3); Vector3 outward = new Vector3(at.x, 0f, at.z).normalized;
                    at += outward * (1.5f * k) + Vector3.down * Mathf.Min(at.y - 0.2f, 12f * k * k);
                    m.SetColumn(3, new Vector4(at.x, at.y, at.z, 1f));
                    Draw(box, lit, root * m * Matrix4x4.Rotate(Quaternion.Euler(200f * k, 0f, 140f * k)), BossArmour);
                    continue;
                }
                Color flesh = st >= PartState.Broken ? BossBroken : BossFlesh;
                Draw(box, lit, root * BlockMatrix(in s, 1f), struck ? Color.Lerp(flesh, Color.white, hitFlash * 0.7f) : flesh);
            }
            if (shield01 >= 0f) DrawBar(p + Vector3.up * (top + 0.6f), 2.4f, shield01, faction);
        }

        /// <summary>掉在地上的一截（断下来的尾尖，PVE-44；只是画面）：躺在 at 处。</summary>
        public void DrawBossPiece(Vector3 at, float yawDeg, Vec3 half)
        {
            Draw(box, lit, Matrix4x4.TRS(at + Vector3.up * half.Y, Quaternion.Euler(0f, yawDeg, 0f), new Vector3(half.X * 2f, half.Y * 2f, half.Z * 2f)), BossFlesh);
            Draw(box, lit, Matrix4x4.TRS(at + Vector3.up * half.Y, Quaternion.Euler(0f, yawDeg, 0f), Vector3.one) * Matrix4x4.TRS(new Vector3(half.X, 0f, 0f), Quaternion.identity, Vector3.one * (half.Y * 2.2f)), BossCut);
        }

        /// <summary>招式将要打到的地方（BOSS-P05：俯视时前摇期间画在地面上）：一个红色的圆，k 是前摇走了几成（越接近出手越实）。</summary>
        public void DrawTelegraph(Vector3 at, float radius, float k)
        {
            float a = Alpha; Alpha = 0.25f + 0.45f * k;
            DrawMarker(at, new Color(0.95f, 0.15f, 0.1f), radius * 2f);
            Alpha = a;
        }

        /// <summary>卡肉时打中的地方迸出的碎屑（ARC-R456）：几小块从 at 朝 outward 一带散开、往下落；k 是飞了几成。护甲：亮黄的火花；已经破坏的部位：血肉色。</summary>
        public void DrawHitChips(Vector3 at, Vector3 outward, float k, bool armour)
        {
            Color c = armour ? new Color(1f, 0.9f, 0.35f) : new Color(0.8f, 0.12f, 0.1f);
            Vector3 side = Vector3.Cross(outward, Vector3.up); if (side.sqrMagnitude < 1e-4f) side = Vector3.right; side.Normalize();
            Vector3 up = Vector3.Cross(side, outward);
            float size = (armour ? 0.16f : 0.22f) * (1f - 0.6f * k);
            for (int i = 0; i < 7; i++)
            {
                float a = i * 0.9f, spread = 0.9f + 0.25f * (i % 3);
                Vector3 dir = (outward + side * (Mathf.Cos(a) * spread) + up * (Mathf.Sin(a) * spread)).normalized;
                Vector3 pos = at + dir * ((armour ? 3.2f : 2.2f) * k) + Vector3.down * (4f * k * k);
                Draw(box, unlit, Matrix4x4.TRS(pos, Quaternion.Euler(300f * k * (i + 1), 200f * k, 0f), Vector3.one * size), c);
            }
        }

        static readonly Color GrowGreen = new Color(0.3f, 0.85f, 0.35f), GrowRed = new Color(0.92f, 0.22f, 0.2f);

        /// <summary>
        /// 首领变身的读条（ARC-R475、R476、R483、R484、R486）：一根线条，没有小格、没有文字。画法参考魔兽世界里怪物的读条——
        /// 紧贴在头顶血条的下面、和血条一样宽、比血条略矮，深色底加一圈细边，左边一个小方块（法术图标的位置），条从左往右填。
        /// 颜色一开始是绿的，玩家打得越多越红；被命中时条会回退（服务器发来的进度变小）。at 是头顶血条的中心，width 是血条的宽度。占位画法。
        /// </summary>
        public void DrawGrowBar(Vector3 at, float width, float time01, int hits, int need)
        {
            const float tall = 0.11f, gap = 0.13f, edge = 0.03f;
            float done = need > 0 ? Mathf.Clamp01(hits / (float)need) : 0f;
            Color c = Color.Lerp(GrowGreen, GrowRed, done);
            Vector3 mid = at + BarFacing * new Vector3(0f, -gap, 0f);
            float w = Mathf.Max(0.02f, width * Mathf.Clamp01(time01));
            Draw(box, unlit, Matrix4x4.TRS(mid, BarFacing, new Vector3(width + edge * 2f, tall + edge * 2f, 0.01f)), BarBack);
            Draw(box, unlit, Matrix4x4.TRS(mid + BarFacing * new Vector3(-(width - w) * 0.5f, 0f, -0.02f), BarFacing, new Vector3(w, tall, 0.01f)), c);
            // 左边的小方块（图标的位置）：和条同色
            float icon = tall + edge * 2f;
            Draw(box, unlit, Matrix4x4.TRS(mid + BarFacing * new Vector3(-(width * 0.5f + edge + icon * 0.5f + 0.02f), 0f, 0f), BarFacing, new Vector3(icon, icon, 0.01f)), BarBack);
            Draw(box, unlit, Matrix4x4.TRS(mid + BarFacing * new Vector3(-(width * 0.5f + edge + icon * 0.5f + 0.02f), 0f, -0.02f), BarFacing, new Vector3(icon - edge * 2f, icon - edge * 2f, 0.01f)), c);
        }
}
}
