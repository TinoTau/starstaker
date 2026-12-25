// 进出内部世界的镜头调度（ARC-R196，用户 2026-12-13 12:56）：
// “入口到关卡，帮我设计一套摸到暗门，或者拆卸墙板，或者炸穿墙壁闯入内部世界的镜头调度，具体美术以后再做，现在留好接口就可以，
//  通关回外面是把终点变成一个紧急停止按钮，按下以后整个内部世界被开始闪烁红光提示撤离，然后玩家再次破坏墙壁离开内部世界的镜头调度。”
//
// 分成两半：
//   1. 调度（这个文件里的 InnerCinematic）：一段一段的镜头——镜头在哪、看哪、视角多大，什么时候闪白、震动、变黑。写成数据（关键帧表），不写美术。
//   2. 美术（IInnerCinematicArt）：墙、暗门、墙板、炸药、碎块、红灯这些东西长什么样、怎么动。现在是占位的方块（PlaceholderCinematicArt），
//      美术做好以后换一个实现就行，调度不用动。
//
// 坐标：每段调度有一个“锚点”和三根轴——F 朝里（闯入时从墙外指向关卡里；撤离时从人指向要破的那面墙外）、U 朝上、R 朝右。
// 关键帧里的位置都是 (R, U, F) 三个分量，相对锚点。闯入的锚点是起点；撤离的锚点是按下停止按钮之后、点“离开关卡”时人站的地方。
// 镜头调度只在客户端：闯入的这几秒还没有进场（先以观战身份连上，播完或跳过再进场），所以用时（ARC-R191、R195）从进场算，谁跳过都公平。
using System;
using StarStaker.Sim;
using UnityEngine;

namespace StarStaker.P0c
{
    // InnerEntry（闯入的方式）在模拟里（Blueprint.cs）：建筑挂的关卡用哪一种由蓝图定（ARC-R211），镜头这边照着播

    /// <summary>
    /// 进出内部世界的美术接口（ARC-R196“具体美术以后再做，现在留好接口”）。调度每一帧告诉它：哪一种、从开始过了几秒、锚点和轴在哪。
    /// 它只管画东西（墙、门、碎块、灯），不管镜头。
    /// </summary>
    public interface IInnerCinematicArt
    {
        /// <summary>闯入的这一段：t 是从开始过了几秒（0 到 InnerCinematic.Length）。墙在锚点后面 WallBack 米处、正对着 F。</summary>
        void Entry(InnerEntry kind, float t, Vector3 anchor, Vector3 f, Vector3 u, Vector3 r);
        /// <summary>撤离的这一段：t 是从开始过了几秒。要破的墙在锚点前面 ExitWall 米处、正对着 F。</summary>
        void Exit(float t, Vector3 anchor, Vector3 f, Vector3 u, Vector3 r);
        /// <summary>按下停止按钮以后整个内部世界闪金光（STN-R140.2，原来是红光；on：已经按下；t：从按下过了几秒）。</summary>
        void Alarm(bool on, float t);
        /// <summary>穿过墙以后、房间还没开好的那一段：走廊或者爬行的洞（ARC-R215）。t 是从进通道过了几秒。</summary>
        void Transit(InnerTransit tr, float t);
        /// <summary>这一段结束或被跳过：把画出来的东西收掉。</summary>
        void Clear();
    }

    /// <summary>一段镜头调度：按关键帧插值出镜头，外加闪白、震动、变黑三种画面效果。</summary>
    public sealed class InnerCinematic
    {
        /// <summary>一个关键帧：在第 T 秒，镜头在 Cam（相对锚点的 R、U、F），看着 Look，视角 Fov。</summary>
        public struct Key { public float T; public Vector3 Cam, Look; public float Fov; public Key(float t, Vector3 cam, Vector3 look, float fov) { T = t; Cam = cam; Look = look; Fov = fov; } }
        /// <summary>一个画面效果：从 T 秒开始持续 Sec 秒，强度从 Peak 降到 0（闪白、震动）或从 0 升到 Peak（变黑）。</summary>
        public struct Fx { public float T, Sec, Peak; public Fx(float t, float sec, float peak) { T = t; Sec = sec; Peak = peak; } }

        public const float WallBack = 2.2f;   // 闯入：墙在起点后面多远（占位）
        public const float ExitWall = 1.4f;   // 撤离：要破的墙在人前面多远（占位）

        public readonly bool IsExit; public readonly InnerEntry Kind;
        public readonly Vector3 Anchor, F, U, R;
        readonly Key[] keys; readonly Fx[] flashes, shakes, fades;
        public float Length { get { return keys[keys.Length - 1].T; } }

        InnerCinematic(bool exit, InnerEntry kind, Vector3 anchor, Vector3 f, Vector3 u, Key[] k, Fx[] flash, Fx[] shake, Fx[] fade)
        {
            IsExit = exit; Kind = kind; Anchor = anchor; U = u.normalized; F = Vector3.ProjectOnPlane(f, U).normalized; R = Vector3.Cross(U, F);
            keys = k; flashes = flash; shakes = shake; fades = fade;
        }

        static Vector3 V(float r, float u, float f) { return new Vector3(r, u, f); }

        /// <summary>
        /// 闯入的三套调度（占位的时长与机位，ARC-R123 手感以后调）：
        /// 暗门：贴着墙的近景（手摸到墙，门缝透出光）→ 门往里转开 → 镜头穿过门洞 → 落到关卡里的起点身后。
        /// 墙板：低机位对着墙脚的检修板（螺丝弹出）→ 墙板朝镜头倒下（轻震）→ 镜头贴地钻进去 → 从洞口看见起点。
        /// 炸穿：远景（贴炸药、人退开，指示灯闪两下）→ 爆炸（闪白、重震）→ 镜头推进烟尘穿过破洞 → 起点。
        /// </summary>
        public static InnerCinematic Entry(InnerEntry kind, Vector3 start, Vector3 inward, Vector3 up)
        {
            float w = -WallBack;   // 墙在 F 方向上的位置
            switch (kind)
            {
                case InnerEntry.HiddenDoor:
                    return new InnerCinematic(false, kind, start, inward, up, new[]
                    {
                        new Key(0.0f, V(-1.1f, 1.6f, w - 2.2f), V(0f, 1.3f, w), 45f),
                        new Key(0.9f, V(-0.8f, 1.6f, w - 1.6f), V(0f, 1.3f, w), 45f),      // 手摸到墙：门缝透出光
                        new Key(1.5f, V(0f, 1.6f, w - 1.6f), V(0f, 1.4f, w + 2f), 55f),     // 门往里转开
                        new Key(2.3f, V(0f, 1.6f, w + 0.6f), V(0f, 1.4f, 2f), 60f),         // 穿过门洞
                        new Key(2.8f, V(0f, 2.2f, -3.5f), V(0f, 1.2f, 1f), 55f),            // 落到起点身后
                    }, new[] { new Fx(1.4f, 0.4f, 0.35f) }, new Fx[0], new Fx[0]);
                case InnerEntry.WallPanel:
                    return new InnerCinematic(false, kind, start, inward, up, new[]
                    {
                        new Key(0.0f, V(0.9f, 0.5f, w - 2.4f), V(0f, 0.5f, w), 50f),
                        new Key(1.0f, V(0.6f, 0.45f, w - 1.9f), V(0f, 0.5f, w), 50f),     // 螺丝弹出
                        new Key(1.4f, V(0.3f, 0.4f, w - 1.7f), V(0f, 0.4f, w), 55f),      // 墙板朝镜头倒下
                        new Key(2.3f, V(0f, 0.45f, w + 0.5f), V(0f, 0.5f, 2f), 65f),      // 贴地钻进去
                        new Key(3.0f, V(0f, 2.2f, -3.5f), V(0f, 1.2f, 1f), 55f),
                    }, new Fx[0], new[] { new Fx(1.4f, 0.3f, 0.06f) }, new Fx[0]);
                case InnerEntry.Teleporter:
                    // 传送装置（ARC-R202）：远处看着脚下的传送台，光柱升起 → 一闪，人出现 → 落到身后。没有墙
                    return new InnerCinematic(false, kind, start, inward, up, new[]
                    {
                        new Key(0.0f, V(-3.2f, 2.6f, -4.2f), V(0f, 1.0f, 0f), 45f),
                        new Key(1.2f, V(-2.4f, 2.2f, -3.4f), V(0f, 1.2f, 0f), 45f),   // 光柱升起
                        new Key(2.2f, V(0f, 2.2f, -3.5f), V(0f, 1.2f, 1f), 55f),      // 一闪，落到身后
                    }, new[] { new Fx(1.2f, 0.4f, 0.9f) }, new Fx[0], new Fx[0]);
                default:   // Blast
                    return new InnerCinematic(false, kind, start, inward, up, new[]
                    {
                        new Key(0.0f, V(-3.2f, 2.4f, w - 6f), V(0f, 1.4f, w), 45f),       // 远景：贴炸药、退开
                        new Key(0.95f, V(-2.8f, 2.2f, w - 5.2f), V(0f, 1.4f, w), 45f),    // 指示灯闪两下
                        new Key(1.3f, V(-2.6f, 2.1f, w - 4.8f), V(0f, 1.4f, w), 50f),     // 爆炸
                        new Key(2.0f, V(0f, 1.6f, w + 0.6f), V(0f, 1.4f, 3f), 60f),       // 推进烟尘、穿过破洞
                        new Key(2.6f, V(0f, 2.2f, -3.5f), V(0f, 1.2f, 1f), 55f),
                    }, new[] { new Fx(1.0f, 0.35f, 1f) }, new[] { new Fx(1.0f, 0.6f, 0.25f) }, new Fx[0]);
            }
        }

        /// <summary>
        /// 镜头穿过墙的那一刻（秒）。从堡垒外面闯进去时（ARC-R215），这之前的一段在外面那栋建筑的墙上播，这之后的一段在关卡里的起点播，中间接通道。
        /// 传送装置没有墙：整段都在关卡里播。
        /// </summary>
        public static float CutTime(InnerEntry kind)
        {
            switch (kind)
            {
                case InnerEntry.HiddenDoor: return 2.3f;
                case InnerEntry.WallPanel: return 2.3f;
                case InnerEntry.Blast: return 2.0f;
                default: return 0f;
            }
        }

        /// <summary>
        /// 撤离（占位）：镜头摆到人的侧后方 → 一拳（闪白、震动），墙破开，外面的光照进来 → 镜头跟着人穿出去 → 拉远、变黑，回到外面。
        /// at：人站的地方；outward：要破的那面墙在哪个方向（横版是关卡平面的背后，箱庭是人朝着的方向）。
        /// </summary>
        public static InnerCinematic Exit(Vector3 at, Vector3 outward, Vector3 up)
        {
            float w = ExitWall;
            return new InnerCinematic(true, InnerEntry.HiddenDoor, at, outward, up, new[]
            {
                new Key(0.0f, V(-2.4f, 1.8f, -2.4f), V(0f, 1.2f, w), 50f),
                new Key(0.5f, V(-2.0f, 1.7f, -2.0f), V(0f, 1.2f, w), 50f),      // 一拳：墙破开
                new Key(1.6f, V(0f, 1.7f, w + 0.8f), V(0f, 1.6f, w + 6f), 60f), // 跟着人穿出去
                new Key(2.4f, V(0f, 3.5f, w + 7f), V(0f, 1.2f, w + 1f), 55f),   // 拉远
            }, new[] { new Fx(0.5f, 0.25f, 0.8f) }, new[] { new Fx(0.5f, 0.45f, 0.2f) }, new[] { new Fx(1.9f, 0.5f, 1f) });
        }

        Vector3 World(Vector3 local) { return Anchor + R * local.x + U * local.y + F * local.z; }

        /// <summary>第 t 秒的镜头。</summary>
        public void Camera(float t, out Vector3 pos, out Quaternion rot, out float fov)
        {
            int k = 0;
            while (k < keys.Length - 2 && t > keys[k + 1].T) k++;
            var a = keys[k]; var b = keys[Math.Min(k + 1, keys.Length - 1)];
            float s = b.T > a.T ? Mathf.Clamp01((t - a.T) / (b.T - a.T)) : 1f;
            s = s * s * (3f - 2f * s);   // 两头慢中间快
            Vector3 cam = World(Vector3.Lerp(a.Cam, b.Cam, s)), look = World(Vector3.Lerp(a.Look, b.Look, s));
            float shake = Level(shakes, t, false);
            if (shake > 0f) cam += (R * (Mathf.PerlinNoise(t * 31f, 0f) - 0.5f) + U * (Mathf.PerlinNoise(0f, t * 29f) - 0.5f)) * 2f * shake;
            pos = cam; rot = Quaternion.LookRotation(look - cam, U); fov = Mathf.Lerp(a.Fov, b.Fov, s);
        }

        /// <summary>闪白的强度（0 到 1）。</summary>
        public float Flash(float t) { return Level(flashes, t, false); }
        /// <summary>变黑的强度（0 到 1）。</summary>
        public float Fade(float t) { return Level(fades, t, true); }

        static float Level(Fx[] fx, float t, bool rising)
        {
            float v = 0f;
            foreach (var e in fx)
            {
                if (t < e.T) continue;
                float u = Mathf.Clamp01((t - e.T) / e.Sec);
                v = Mathf.Max(v, e.Peak * (rising ? u : 1f - u));
            }
            return v;
        }
    }

    /// <summary>
    /// 通道（ARC-R215，用户 2026-12-13 17:08：“把黑屏加载用动画替代……玩家钻进墙，或者通过暗门进入时会有一段移动过程，根据加载时间长短改变走廊或者洞口爬行的长短”）：
    /// 穿过墙以后、要去的那一局还没连好的这段时间，镜头在一条通道里往前走。暗门是能直着走的走廊；墙板（裂缝）和炸穿是要爬的低矮洞口。
    /// 通道是一节一节接出来的：房间没开好就一直往前，加载多久通道就有多长；开好了（并且至少走了 MinSec 秒），前面出现亮着的出口，走过去就到。
    /// 出来的时候（撤离以后连回外面）也走同一种通道。通道画在离场地很远的地方（Origin），四面封闭，看不见场地。
    /// </summary>
    public sealed class InnerTransit
    {
        public readonly InnerEntry Kind; public readonly bool Crawl;
        /// <summary>走廊里走多快、洞里爬多快（米每秒，占位）。</summary>
        public readonly float Speed;
        /// <summary>通道至少走这么久，连得再快也不一闪而过（占位）。</summary>
        public const float MinSec = 1f;
        /// <summary>连好以后，出口出现在前面多远（米，占位）。</summary>
        public const float EndAhead = 4f;
        /// <summary>通道画在哪里：场地下面很远，四面封闭。</summary>
        public static readonly Vector3 Origin = new Vector3(0f, -3000f, 0f);
        float endAt = -1f;

        public InnerTransit(InnerEntry kind)
        {
            Kind = kind; Crawl = kind != InnerEntry.HiddenDoor; Speed = Crawl ? 1.6f : 3f;
        }

        /// <summary>第 t 秒走到了通道里的哪一米。</summary>
        public float Dist(float t) { return t * Speed; }
        /// <summary>出口在通道里的哪一米；还没出现是 -1。</summary>
        public float EndAt { get { return endAt; } }
        /// <summary>连好了：出口出现在前面（只出现一次）。</summary>
        public void Open(float t) { if (endAt < 0f) endAt = Dist(t) + EndAhead; }
        /// <summary>走到了出口。</summary>
        public bool Done(float t) { return endAt >= 0f && Dist(t) >= endAt - 0.3f; }
        /// <summary>快到出口时画面渐白（0 到 1）。</summary>
        public float Flash(float t) { return endAt < 0f ? 0f : Mathf.Clamp01(1f - (endAt - Dist(t)) / 1.5f) * 0.9f; }

        /// <summary>第 t 秒的镜头：走廊里是站着走（轻微晃动），洞里是贴地爬（一起一伏、左右摆）。</summary>
        public void Camera(float t, out Vector3 pos, out Quaternion rot, out float fov)
        {
            float d = Dist(t);
            float h = Crawl ? 0.45f : 1.6f, bob = Crawl ? Mathf.Sin(t * 6f) * 0.05f : Mathf.Sin(t * 8f) * 0.03f, sway = Crawl ? Mathf.Sin(t * 3f) * 0.05f : 0f;
            pos = Origin + new Vector3(sway, h + bob, d);
            rot = Quaternion.LookRotation(new Vector3(0f, Crawl ? -0.05f : -0.02f, 1f), Vector3.up);
            fov = Crawl ? 70f : 60f;
        }
    }

    /// <summary>占位的美术（ARC-R196、R198：黏土风格的资产做好以后换掉）：几块灰色的方块当墙、门、墙板、碎块，一个红点当炸药的指示灯。</summary>
    public sealed class PlaceholderCinematicArt : IInnerCinematicArt
    {
        readonly GameObject[] parts = new GameObject[6];
        static readonly Color WallCol = new Color(0.62f, 0.58f, 0.52f), DoorCol = new Color(0.5f, 0.46f, 0.4f), LampCol = new Color(1f, 0.15f, 0.1f), LightCol = new Color(1f, 0.92f, 0.6f);

        GameObject Part(int k, Color c)
        {
            if (parts[k] == null)
            {
                parts[k] = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(parts[k].GetComponent<Collider>());
                parts[k].name = "inner-cinematic-" + k;
                parts[k].GetComponent<Renderer>().sharedMaterial = SceneKit.LoadLit();   // 不用方块自带的材质：打出来的包里没有它的着色器，画成品红（Unity 第四十七次查看）
            }
            parts[k].SetActive(true);
            parts[k].GetComponent<Renderer>().material.color = c;
            return parts[k];
        }

        static void Place(GameObject g, Vector3 centre, Vector3 f, Vector3 u, Vector3 size, Quaternion turn)
        {
            g.transform.position = centre;
            g.transform.rotation = Quaternion.LookRotation(f, u) * turn;
            g.transform.localScale = size;
        }

        public void Entry(InnerEntry kind, float t, Vector3 a, Vector3 f, Vector3 u, Vector3 r)
        {
            if (kind == InnerEntry.Teleporter)
            {
                // 传送台：脚下一块扁平的台子；光柱从台子上升起，1.2 秒闪过以后收掉（ARC-R202）
                Place(Part(0, new Color(0.45f, 0.5f, 0.6f)), a + u * 0.05f, f, u, new Vector3(1.6f, 0.1f, 1.6f), Quaternion.identity);
                float rise = Mathf.Clamp01(t / 1.2f);
                if (t < 1.4f) Place(Part(1, new Color(0.6f, 0.9f, 1f)), a + u * (rise * 1.5f), f, u, new Vector3(1.0f, rise * 3f, 1.0f), Quaternion.identity);
                else Hide(1);
                Hide(2); Hide(3); Hide(4); Hide(5);
                return;
            }
            Vector3 wall = a - f * InnerCinematic.WallBack;
            // 墙：门洞两边两块、门洞上面一块（门、墙板、炸开的洞都在中间那一格）
            Place(Part(0, WallCol), wall - r * 1.6f + u * 1.6f, f, u, new Vector3(2.2f, 3.2f, 0.4f), Quaternion.identity);
            Place(Part(1, WallCol), wall + r * 1.6f + u * 1.6f, f, u, new Vector3(2.2f, 3.2f, 0.4f), Quaternion.identity);
            Place(Part(2, WallCol), wall + u * 2.85f, f, u, new Vector3(1.0f, 0.7f, 0.4f), Quaternion.identity);
            switch (kind)
            {
                case InnerEntry.HiddenDoor:
                {
                    // 门轴在左边：0.9 秒开始发光，1.5 秒转开 100 度
                    float open = Mathf.SmoothStep(0f, 100f, Mathf.InverseLerp(0.9f, 1.5f, t));
                    Vector3 hinge = wall - r * 0.5f;
                    var door = Part(3, t > 0.9f ? Color.Lerp(DoorCol, LightCol, 0.35f) : DoorCol);
                    Quaternion turn = Quaternion.AngleAxis(-open, Vector3.up);
                    Place(door, hinge + (Quaternion.AngleAxis(-open, u) * r) * 0.5f + u * 1.25f, f, u, new Vector3(1.0f, 2.5f, 0.12f), turn);
                    Hide(4); Hide(5);
                    break;
                }
                case InnerEntry.WallPanel:
                {
                    // 墙板在墙脚：1.0 秒螺丝弹出（板子抖一下），1.4 秒朝外倒下
                    float fall = Mathf.SmoothStep(0f, 90f, Mathf.InverseLerp(1.2f, 1.6f, t));
                    float jitter = t > 1.0f && t < 1.2f ? Mathf.Sin(t * 120f) * 0.02f : 0f;
                    Vector3 foot = wall - f * 0.25f + r * jitter;
                    Place(Part(3, DoorCol), foot + (Quaternion.AngleAxis(-fall, r) * u) * 0.45f, f, u, new Vector3(1.0f, 0.9f, 0.08f), Quaternion.AngleAxis(fall, Vector3.right));
                    // 门洞上半截还是墙（只有墙脚开了洞）
                    Place(Part(4, WallCol), wall + u * 1.7f, f, u, new Vector3(1.0f, 1.6f, 0.4f), Quaternion.identity);
                    Hide(5);
                    break;
                }
                default:
                {
                    // 炸药贴在墙上、指示灯闪两下；1.0 秒炸开：中间那一格没了，碎块往外飞
                    if (t < 1.0f)
                    {
                        Place(Part(3, WallCol), wall + u * 1.25f, f, u, new Vector3(1.0f, 2.5f, 0.4f), Quaternion.identity);
                        bool blink = (t > 0.55f && t < 0.65f) || (t > 0.8f && t < 0.9f);
                        Place(Part(4, blink ? LampCol : new Color(0.3f, 0.1f, 0.1f)), wall - f * 0.25f + u * 1.2f, f, u, new Vector3(0.25f, 0.25f, 0.1f), Quaternion.identity);
                        Hide(5);
                    }
                    else
                    {
                        float k = t - 1.0f;
                        Place(Part(3, WallCol), wall - f * (k * 4f) + u * (1.2f + k * 2f - 4.9f * k * k) + r * (k * 1.5f), f, u, Vector3.one * 0.4f, Quaternion.Euler(k * 300f, k * 200f, 0f));
                        Place(Part(4, WallCol), wall - f * (k * 3.2f) + u * (0.8f + k * 3f - 4.9f * k * k) - r * (k * 2f), f, u, Vector3.one * 0.3f, Quaternion.Euler(k * 250f, 0f, k * 280f));
                        Place(Part(5, WallCol), wall - f * (k * 2.6f) + u * (1.8f + k * 1f - 4.9f * k * k), f, u, Vector3.one * 0.35f, Quaternion.Euler(0f, k * 320f, k * 150f));
                    }
                    break;
                }
            }
        }

        public void Exit(float t, Vector3 a, Vector3 f, Vector3 u, Vector3 r)
        {
            Vector3 wall = a + f * InnerCinematic.ExitWall;
            Place(Part(0, WallCol), wall - r * 1.6f + u * 1.6f, f, u, new Vector3(2.2f, 3.2f, 0.4f), Quaternion.identity);
            Place(Part(1, WallCol), wall + r * 1.6f + u * 1.6f, f, u, new Vector3(2.2f, 3.2f, 0.4f), Quaternion.identity);
            Place(Part(2, WallCol), wall + u * 2.85f, f, u, new Vector3(1.0f, 0.7f, 0.4f), Quaternion.identity);
            if (t < 0.5f) { Place(Part(3, WallCol), wall + u * 1.25f, f, u, new Vector3(1.0f, 2.5f, 0.4f), Quaternion.identity); Hide(4); Hide(5); return; }
            float k = t - 0.5f;   // 破开：中间那一格碎成几块往外飞，外面的光照进来
            Place(Part(3, WallCol), wall + f * (k * 4f) + u * (1.2f + k * 2f - 4.9f * k * k), f, u, Vector3.one * 0.45f, Quaternion.Euler(k * 300f, k * 180f, 0f));
            Place(Part(4, WallCol), wall + f * (k * 3f) + u * (0.7f + k * 2.5f - 4.9f * k * k) + r * (k * 1.6f), f, u, Vector3.one * 0.3f, Quaternion.Euler(0f, k * 260f, k * 300f));
            Place(Part(5, LightCol), wall + f * 2.5f + u * 1.4f, f, u, new Vector3(1.1f, 2.6f, 0.05f), Quaternion.identity);   // 外面的光（占位：一块亮的板）
        }

        // ---- 通道（ARC-R215）：一节 2 米，画镜头前后几节；每节地面、顶、两边的墙，走廊每节一盏灯 ----
        const float SegLen = 2f; const int Segs = 10;
        readonly GameObject[] tube = new GameObject[Segs * 5 + 2];
        static readonly Color HallCol = new Color(0.55f, 0.52f, 0.47f), HallFloor = new Color(0.4f, 0.38f, 0.35f), HoleCol = new Color(0.35f, 0.3f, 0.26f), RubbleCol = new Color(0.45f, 0.42f, 0.38f), CapCol = new Color(0.05f, 0.05f, 0.06f);

        GameObject Tube(int k, Color c)
        {
            if (tube[k] == null)
            {
                tube[k] = GameObject.CreatePrimitive(PrimitiveType.Cube);
                UnityEngine.Object.Destroy(tube[k].GetComponent<Collider>());
                tube[k].name = "inner-transit-" + k;
                tube[k].GetComponent<Renderer>().sharedMaterial = SceneKit.LoadLit();
            }
            tube[k].SetActive(true);
            tube[k].GetComponent<Renderer>().material.color = c;
            return tube[k];
        }
        void HideTube(int k) { if (tube[k] != null) tube[k].SetActive(false); }

        public void Transit(InnerTransit tr, float t)
        {
            for (int k = 0; k < parts.Length; k++) Hide(k);
            float d = tr.Dist(t), w = tr.Crawl ? 1.1f : 1.8f, h = tr.Crawl ? 0.95f : 2.7f;
            Color wall = tr.Kind == InnerEntry.Blast ? RubbleCol : tr.Crawl ? HoleCol : HallCol, floor = tr.Crawl ? wall * 0.85f : HallFloor;
            int first = Mathf.FloorToInt(d / SegLen) - 1;
            for (int s = 0; s < Segs; s++)
            {
                int n = first + s; float z0 = n * SegLen;
                bool beyond = tr.EndAt >= 0f && z0 >= tr.EndAt;
                for (int k = 0; k < 5; k++) if (beyond) HideTube(s * 5 + k);
                if (beyond) continue;
                // 爬的洞：每节稍微歪一点、高矮不一，像挖出来的；走廊是规整的
                float jag = tr.Crawl ? (Mathf.PerlinNoise(n * 0.37f, 0.5f) - 0.5f) * 0.15f : 0f;
                Vector3 c = InnerTransit.Origin + new Vector3(0f, 0f, z0 + SegLen * 0.5f);
                Tube(s * 5 + 0, floor).transform.SetPositionAndRotation(c + new Vector3(0f, -0.05f, 0f), Quaternion.identity);
                tube[s * 5 + 0].transform.localScale = new Vector3(w + 0.4f, 0.1f, SegLen);
                Tube(s * 5 + 1, wall * 0.8f).transform.SetPositionAndRotation(c + new Vector3(jag, h + jag + 0.05f, 0f), Quaternion.identity);
                tube[s * 5 + 1].transform.localScale = new Vector3(w + 0.4f, 0.1f, SegLen);
                Tube(s * 5 + 2, wall).transform.SetPositionAndRotation(c + new Vector3(-w * 0.5f - 0.05f + jag, h * 0.5f, 0f), Quaternion.Euler(0f, 0f, jag * 20f));
                tube[s * 5 + 2].transform.localScale = new Vector3(0.1f, h + 0.2f, SegLen);
                Tube(s * 5 + 3, wall).transform.SetPositionAndRotation(c + new Vector3(w * 0.5f + 0.05f - jag, h * 0.5f, 0f), Quaternion.Euler(0f, 0f, -jag * 20f));
                tube[s * 5 + 3].transform.localScale = new Vector3(0.1f, h + 0.2f, SegLen);
                if (!tr.Crawl) { Tube(s * 5 + 4, LightCol).transform.SetPositionAndRotation(c + new Vector3(0f, h - 0.08f, 0f), Quaternion.identity); tube[s * 5 + 4].transform.localScale = new Vector3(0.5f, 0.06f, 0.2f); }
                else HideTube(s * 5 + 4);
            }
            int capK = Segs * 5, endK = Segs * 5 + 1;
            if (tr.EndAt < 0f)
            {
                // 还没连好：前面是看不见尽头的黑（一块黑板封住，跟着往前挪）
                Tube(capK, CapCol).transform.SetPositionAndRotation(InnerTransit.Origin + new Vector3(0f, h * 0.5f, (first + Segs) * SegLen), Quaternion.identity);
                tube[capK].transform.localScale = new Vector3(w + 0.4f, h + 0.4f, 0.1f);
                HideTube(endK);
            }
            else
            {
                // 连好了：出口是一块亮的板
                HideTube(capK);
                Tube(endK, LightCol).transform.SetPositionAndRotation(InnerTransit.Origin + new Vector3(0f, h * 0.5f, tr.EndAt), Quaternion.identity);
                tube[endK].transform.localScale = new Vector3(w + 0.4f, h + 0.4f, 0.1f);
            }
        }

        public void Alarm(bool on, float t) { }   // 占位：金光闪烁先画在屏幕上（P0cApp 的提示层）；美术做好以后在这里让场景里的灯一起闪

        void Hide(int k) { if (parts[k] != null) parts[k].SetActive(false); }
        public void Clear() { for (int k = 0; k < parts.Length; k++) Hide(k); for (int k = 0; k < tube.Length; k++) HideTube(k); }
    }
}
