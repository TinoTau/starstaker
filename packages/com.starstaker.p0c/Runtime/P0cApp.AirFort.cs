// 空中堡垒的画面（第四步，ARC-R417、R48）：站在光柱里的人原地升起；浮空组坠落时歪着晃。都只是画面——模拟里人是站满了被送过去的，浮空组是直着落下去的。
using System;
using System.Collections.Generic;
using UnityEngine;
using StarStaker.Sim;
using StarStaker.Sim.Net;
using Terrain = StarStaker.Sim.Terrain;

namespace StarStaker.P0c
{
    public sealed partial class P0cApp
    {
        /// <summary>一个人在光柱里的样子：第几处、站的是不是上面那一头、最近一次快照里站了几成、那一次是什么时候。</summary>
        struct ColumnRide { public int Col; public bool FromTop; public float P; public double Ms; }
        readonly Dictionary<int, ColumnRide> columnRides = new Dictionary<int, ColumnRide>();
        int columnRideTick = -1;

        /// <summary>
        /// 站在光柱里的人画在哪（ARC-R417：“光柱吸人需要动画，原地升起就可以”）：按站了几成，从这一头画到那一头的半路上（两次快照之间按时间接着走）。
        /// 站满了被送过去以后，别人的位置要晚一点才跟上：在那之前接着画在那一头，不落回来再跳上去。p 是这个人此刻本来的位置。
        /// </summary>
        Vector3 OnColumn(int id, Vector3 p)
        {
            var t = core.Terrain;
            if (t == null || !t.HasFort || t.FortColumns == 0) return p;
            if (columnRideTick != core.ServerTick)
            {
                columnRideTick = core.ServerTick;
                for (int k = 0; k < core.ColEntity.Length; k++) if (!core.ColAsk[k]) columnRides[core.ColEntity[k]] = new ColumnRide { Col = core.ColAt[k], FromTop = core.ColFromTop[k], P = core.ColProgress[k], Ms = clockMs };
            }
            ColumnRide r;
            if (!columnRides.TryGetValue(id, out r)) return p;
            Vec2 up; float upY;
            if (r.Col >= t.FortColumns || !t.FortColumnTop(r.Col, out up, out upY)) { columnRides.Remove(id); return p; }
            Vec2 down = t.FortColumnBase(r.Col);
            Vector3 top = new Vector3(up.X, upY, up.Z), ground = new Vector3(down.X, t.FortColumnBaseY(r.Col), down.Z);   // 地面那一头可以在房顶上（ARC-R426）
            Vector3 from = r.FromTop ? top : ground, to = r.FromTop ? ground : top;
            var f = core.Rules.Pve.Fort;
            double rideMs = 1000.0 * t.FortColumnHeight(r.Col) / f.ColumnSpeed, age = clockMs - r.Ms;
            bool arrived = (p - to).sqrMagnitude < (p - from).sqrMagnitude;   // 人已经在那一头了
            if (arrived || age > 800.0) { columnRides.Remove(id); return p; }
            float k01 = Mathf.Clamp01(r.P + (float)(age / rideMs));
            if (age > 250.0 && r.P < 0.85f) { columnRides.Remove(id); return p; }   // 名单里没有他了、也没站满：走出了圈
            return p + (to - from) * Mathf.SmoothStep(0f, 1f, k01);
        }

        /// <summary>别人：同上，改的是画他用的那一份位置。</summary>
        void OnColumn(int id, ref RemoteEntity e)
        {
            if (columnRides.Count == 0 && core.ColEntity.Length == 0) return;
            Vector3 p = OnColumn(id, new Vector3(e.Pos.X, e.Y, e.Pos.Z));
            e.Pos = new Vec2(p.x, p.z); e.Y = p.y;
        }

        /// <summary>自己此刻是不是站在光柱图案里、等着选“进堡垒内部”还是“渗透”（游历，ARC-R425）。</summary>
        bool ColumnAsksMe()
        {
            for (int k = 0; k < core.ColEntity.Length; k++) if (core.ColEntity[k] == core.Entity && core.ColAsk[k]) return true;
            return false;
        }

        void SendColumnChoice(int choice) { int n = core.WriteColumnChoice(sendBuf, choice); NetSend(sendBuf, n); }

        /// <summary>
        /// 游历时站在光柱图案里：屏幕下方出现两个图示，选一样（ARC-R425：“应该出现选项，是进入堡垒内部还是渗透，都使用简单图示来表达”）。
        /// 占位画法：左边一个向上的箭头托着一块板（进堡垒内部），右边一面裂开的墙（渗透）。只有图示，玩家自己点按钮，没有快捷键、没有字
        /// （ARC-R427：“用图示法，让玩家自己选择按钮，不需要快捷键”）；第一、第三人称里等着选的时候放开鼠标（P0cApp.Input）。
        /// </summary>
        void DrawColumnChoice(float w, float h)
        {
            if (core.Rules == null || !ColumnAsksMe()) return;
            const float size = 84f, gap = 36f;
            float x0 = w * 0.5f - size - gap * 0.5f, y0 = h * 0.62f;
            var keep = GUI.color; var px = Texture2D.whiteTexture;
            for (int c = 0; c < 2; c++)
            {
                var box = new Rect(x0 + c * (size + gap), y0, size, size);
                GUI.color = new Color(0.05f, 0.08f, 0.1f, 0.78f); GUI.DrawTexture(box, px);
                float cx = box.x + size * 0.5f, top = box.y + 13f;
                if (c == 0)
                {
                    // 向上的箭头：箭头尖（一层比一层宽的横条）、箭杆，上面一块板
                    GUI.color = new Color(0.45f, 0.95f, 1f, 1f);
                    GUI.DrawTexture(new Rect(cx - 26f, top, 52f, 5f), px);
                    for (int k = 0; k < 6; k++) GUI.DrawTexture(new Rect(cx - 3f - k * 3.5f, top + 12f + k * 4f, 6f + k * 7f, 4f), px);
                    GUI.DrawTexture(new Rect(cx - 5f, top + 36f, 10f, 22f), px);
                }
                else
                {
                    // 一面墙，中间一道曲折的裂缝
                    GUI.color = new Color(0.62f, 0.6f, 0.56f, 1f); GUI.DrawTexture(new Rect(cx - 26f, top, 52f, 58f), px);
                    GUI.color = new Color(1f, 0.85f, 0.35f, 1f);
                    for (int k = 0; k < 7; k++) GUI.DrawTexture(new Rect(cx - 6f + (k % 2 == 0 ? 0f : 7f), top + 2f + k * 8f, 6f, 9f), px);
                }
                GUI.color = new Color(1f, 1f, 1f, 0f);
                if (GUI.Button(box, GUIContent.none)) SendColumnChoice(c == 0 ? Simulation.ColumnEnter : Simulation.ColumnInfiltrate);
            }
            GUI.color = keep;
        }

        const float AirCamRange = 22f, AirCamBack = 1.2f, AirCamLift = 0.5f, AirCamPerSec = 14f;   // 占位：离浮空组多近算“头顶附近”、每浮高一米镜头退多远、看的点抬多高、过渡的快慢
        float airCam;

        /// <summary>
        /// 俯视时，人在地面上、附近头顶有浮着的堡垒：返回它浮了多高（米，平滑过渡过的），镜头按它退远、抬高；没有是 0。
        /// 人站在浮着的堡垒上面、或者离得远时不动镜头。
        /// </summary>
        float AirFortOverhead(Vector3 me)
        {
            float want = 0f; var t = core.Terrain;
            if (t != null && t.HasFort && t.FortLift.Length > 0)
                for (int g = 0; g < t.FortLift.Length; g++)
                {
                    if (t.FortLift[g] < core.Rules.Pve.Fort.FloatNavClear) continue;
                    float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue, bottom = float.MaxValue;
                    for (int i = 0; i < t.Fort.Solids.Items.Length; i++)
                    {
                        if (t.Fort.LiftGroup[i] != g) continue;
                        var s = t.Fort.Solids.Items[i];
                        x0 = Mathf.Min(x0, s.Min.X); x1 = Mathf.Max(x1, s.Max.X); z0 = Mathf.Min(z0, s.Min.Z); z1 = Mathf.Max(z1, s.Max.Z); bottom = Mathf.Min(bottom, s.Min.Y);
                    }
                    float dx = Mathf.Max(0f, Mathf.Max(x0 - me.x, me.x - x1)), dz = Mathf.Max(0f, Mathf.Max(z0 - me.z, me.z - z1));
                    if (me.y < bottom - 1f && dx * dx + dz * dz <= AirCamRange * AirCamRange) want = Mathf.Max(want, t.FortLift[g]);
                }
            airCam = Mathf.MoveTowards(airCam, want, AirCamPerSec * Time.unscaledDeltaTime);
            return airCam;
        }

        float[] fortLiftSeen = new float[0]; bool[] fortFalling = new bool[0]; Matrix4x4[] fortTilt = new Matrix4x4[0];
        double[] fortFallMs = new double[0]; Matrix4x4[] fortTumble = new Matrix4x4[0];
        const float TumbleSec = 2.6f;   // 设施从开始坠落到滚落停稳用这么久（占位；整组直着落下来只要一秒半）

        /// <summary>
        /// 浮空组坠落时，上面的设施各自滚落（ARC-R434：“内部设施滚落的效果”）。只是画面：模拟里设施和这一组一起直着落到原处、照常在（ARC-R402）。
        /// 占位画法：平台先掉下去，设施晚一步——各自翻一整圈、往外甩出去一截再回来，TumbleSec 以后正着停在它落地的位置上。每块零件一个矩阵（不滚的是单位矩阵）。
        /// 要在 FortTilts 之后调（用它记下的“哪一组什么时候开始坠落”）。
        /// </summary>
        Matrix4x4[] FortTumbles(Terrain t)
        {
            int n = t.Fort.Solids.Items.Length;
            if (fortTumble.Length != n) fortTumble = new Matrix4x4[n];
            for (int i = 0; i < n; i++)
            {
                fortTumble[i] = Matrix4x4.identity;
                int g = t.Fort.LiftGroup[i];
                if (g < 0 || g >= fortFallMs.Length || fortFallMs[g] < 0.0 || t.Fort.Parts[i].Class != PartClass.Facility) continue;
                float k = (float)((clockMs - fortFallMs[g]) * 0.001) / TumbleSec;
                float full = t.FortFloatHeight[g];
                if (k >= 1f) continue;
                var s = t.Fort.Solids.Items[i];
                Vector3 centre = new Vector3(s.Centre.X, s.Centre.Y, s.Centre.Z);
                float lag = Mathf.Max(0f, full * (1f - k * k) - t.FortLift[g]);              // 比平台晚落：此刻画得比它实际的位置高这么多
                float a = i * 2.399963f;                                                      // 每座朝不同的方向甩
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                Vector3 shift = Vector3.up * lag + outward * (3f * Mathf.Sin(Mathf.PI * k));
                var roll = Quaternion.AngleAxis(360f * k, Vector3.Cross(Vector3.up, outward));
                fortTumble[i] = Matrix4x4.Translate(centre + shift) * Matrix4x4.Rotate(roll) * Matrix4x4.Translate(-centre);
            }
            return fortTumble;
        }


        /// <summary>
        /// 每个浮空组此刻歪成什么样（ARC-R48 留下的读法：坠落是整组直着落到地面，翻滚只是画面）。占位画法：坠落的半路上绕着这一组的中心歪着晃，
        /// 开始坠落和落地那一下都是正的（落地以后就是地面上的建筑）。升回去的时候不晃。
        /// </summary>
        Matrix4x4[] FortTilts(Terrain t)
        {
            int n = t.FortLift.Length;
            if (fortTilt.Length != n) { fortLiftSeen = (float[])t.FortLift.Clone(); fortFalling = new bool[n]; fortTilt = new Matrix4x4[n]; fortFallMs = new double[n]; for (int g = 0; g < n; g++) fortFallMs[g] = -1.0; }
            float now = (float)(clockMs * 0.001);
            for (int g = 0; g < n; g++)
            {
                float lift = t.FortLift[g], full = t.FortFloatHeight[g];
                if (lift < fortLiftSeen[g] - 1e-4f) { if (!fortFalling[g] && fortLiftSeen[g] >= full) fortFallMs[g] = clockMs; fortFalling[g] = true; }   // 从浮着的高度开始往下掉：记下时刻（设施滚落从这里算）
                else if (lift > fortLiftSeen[g] + 1e-4f) { fortFalling[g] = false; fortFallMs[g] = -1.0; }
                if (lift <= 0f || lift >= full) fortFalling[g] = false;
                fortLiftSeen[g] = lift;
                fortTilt[g] = Matrix4x4.identity;
                if (!fortFalling[g]) continue;
                Vector3 lo = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), hi = -lo;
                for (int i = 0; i < t.Fort.Solids.Items.Length; i++)
                {
                    if (t.Fort.LiftGroup[i] != g) continue;
                    var s = t.Fort.Solids.Items[i];
                    lo = Vector3.Min(lo, new Vector3(s.Min.X, s.Min.Y, s.Min.Z)); hi = Vector3.Max(hi, new Vector3(s.Max.X, s.Max.Y, s.Max.Z));
                }
                Vector3 pivot = (lo + hi) * 0.5f;
                float k = Mathf.Sin(Mathf.PI * (1f - lift / full));
                var rot = Quaternion.Euler(14f * k * Mathf.Sin(now * 5f + g), 0f, 9f * k * Mathf.Cos(now * 3.7f + g * 2f));
                fortTilt[g] = Matrix4x4.Translate(pivot) * Matrix4x4.Rotate(rot) * Matrix4x4.Translate(-pivot);
            }
            return fortTilt;
        }
    }
}
