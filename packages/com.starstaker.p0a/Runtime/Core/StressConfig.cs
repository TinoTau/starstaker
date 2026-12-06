// P0a 测试配置与测试矩阵。对应 docs/design/prototype/P0a-CLIENT-STRESS.md §一、§二。
using System;
using System.Collections.Generic;

namespace StarStaker.P0a.Core
{
    public enum CameraMode { Moba = 0, ThirdPerson = 1, FirstPerson = 2 }
    /// <summary>LowPoly3D：全部单位为3D模型；HybridSprite：机器人与怪物改用面向相机的面片（2.5D 对照，M6）。</summary>
    public enum Presentation { LowPoly3D = 0, HybridSprite = 1 }
    /// <summary>Skinned：带骨骼蒙皮动画（接近真实成本）；Rigid：GPU 实例化的刚体模型（最乐观的优化上限）。</summary>
    public enum AnimMode { Skinned = 0, Rigid = 1 }

    [Serializable]
    public sealed class StressConfig
    {
        public string Id = "B";
        public string Note = "";
        public int Seed = 20261205;
        public float MapSize = 300f;          // Q5 默认 300m×300m
        public int Players = 8;               // 两队各4
        public int Robots = 200;              // 两队各半；近战与远程各半
        public int Monsters = 0;
        public int VehiclesGround = 2;
        public int VehiclesHover = 2;
        public int Turrets = 16;
        public int BuildingPieces = 1000;
        public int ModelVariety = 20;         // 1=同款，20=混合，200=全异
        public float FlyingFraction = 0.25f;
        public int MaxProjectiles = 200;
        public float DestructionIntervalSec = 30f;
        public CameraMode Camera = CameraMode.Moba;
        public Presentation Presentation = Presentation.LowPoly3D;
        public AnimMode Anim = AnimMode.Skinned;
        /// <summary>true：全部单位围绕镜头跟随的玩家交战，保证“同屏”最坏情况；false：分散在全图。</summary>
        public bool Converge = true;
        public bool PcOnly = false;           // 第一/第三人称仅 PC（GDD-01-R002.2）
        public bool JudgeAgainstGate = true;  // S 配置只记录不判定

        public int TotalUnits { get { return Players + Robots + Monsters + VehiclesGround + VehiclesHover; } }

        public StressConfig Clone() { return (StressConfig)MemberwiseClone(); }
    }

    public static class TestMatrix
    {
        public static StressConfig Baseline() { return new StressConfig(); }

        static StressConfig From(string id, string note, Action<StressConfig> edit)
        {
            var c = Baseline(); c.Id = id; c.Note = note; edit(c); return c;
        }

        /// <summary>
        /// 完整矩阵。M5（Web 多线程开/关）是构建级差异，不是运行时配置：
        /// 用两种 Web 构建各跑一遍本矩阵即可，报告中的 build.flavor 字段区分。
        /// M8（动画方式）是规格之外新增的一组，用来量化骨骼动画成本。
        /// </summary>
        public static List<StressConfig> All()
        {
            var l = new List<StressConfig>();
            l.Add(From("B", "基准：8玩家/200机器人/1000组件/混合20/MOBA/低模3D/骨骼动画", c => { }));
            l.Add(From("M1-50", "机器人50", c => c.Robots = 50));
            l.Add(From("M1-100", "机器人100", c => c.Robots = 100));
            l.Add(From("M1-300", "机器人300（超载）", c => c.Robots = 300));
            l.Add(From("M2-100", "建筑组件100", c => c.BuildingPieces = 100));
            l.Add(From("M2-500", "建筑组件500", c => c.BuildingPieces = 500));
            l.Add(From("M2-5000", "建筑组件5000", c => c.BuildingPieces = 5000));
            l.Add(From("M3-same", "模型同款", c => c.ModelVariety = 1));
            l.Add(From("M3-all200", "模型全异200", c => c.ModelVariety = 200));
            l.Add(From("M4-third", "第三人称（仅PC）", c => { c.Camera = CameraMode.ThirdPerson; c.PcOnly = true; }));
            l.Add(From("M4-first", "第一人称（仅PC）", c => { c.Camera = CameraMode.FirstPerson; c.PcOnly = true; }));
            l.Add(From("M6-sprite", "混合Sprite（2.5D对照）", c => c.Presentation = Presentation.HybridSprite));
            l.Add(From("M7-monsters50", "混合战场：怪物50", c => c.Monsters = 50));
            l.Add(From("M8-rigid", "刚体实例化（无骨骼动画，优化上限对照）", c => c.Anim = AnimMode.Rigid));
            l.Add(From("M9-spread", "单位分散在全图（大部分在镜头外，对照）", c => c.Converge = false));
            l.Add(From("S", "极限：300机器人/5000组件/全异200/50怪物（只记录不判定）", c =>
            {
                c.Robots = 300; c.BuildingPieces = 5000; c.ModelVariety = 200; c.Monsters = 50;
                c.JudgeAgainstGate = false;
            }));
            return l;
        }

        public static StressConfig Find(string id)
        {
            foreach (var c in All()) if (string.Equals(c.Id, id, StringComparison.OrdinalIgnoreCase)) return c;
            return null;
        }
    }

    /// <summary>运行参数。Web 端来自 URL 查询串，PC 端来自命令行 -p0a "run=all&amp;dur=600"。</summary>
    public sealed class RunOptions
    {
        public List<string> RunIds = new List<string>();   // 空=显示菜单
        public float DurationSec = 600f;    // 每配置测量时长（不含预热）
        public float WarmupSec = 60f;
        public int TextureSize = 0;          // 0=自动（移动256 / PC 512）
        public int Shadows = -1;             // -1=自动（PC开/移动关），0关，1开
        public string PostUrl = "";          // 可选：把结果 JSON POST 到该地址
        public string DeviceTier = "";       // 可选：手动标注档位，如 PC-low / phone-mid
        public bool IncludePcOnly = true;

        public static RunOptions Parse(string query)
        {
            var o = new RunOptions();
            if (string.IsNullOrEmpty(query)) return o;
            if (query[0] == '?') query = query.Substring(1);
            foreach (var kv in query.Split('&'))
            {
                if (kv.Length == 0) continue;
                int i = kv.IndexOf('=');
                string k = (i < 0 ? kv : kv.Substring(0, i)).Trim().ToLowerInvariant();
                string v = i < 0 ? "" : Uri.UnescapeDataString(kv.Substring(i + 1)).Trim();
                float f; int n;
                switch (k)
                {
                    case "run":
                        if (v.ToLowerInvariant() == "all") foreach (var c in TestMatrix.All()) o.RunIds.Add(c.Id);
                        else foreach (var id in v.Split(',')) if (TestMatrix.Find(id.Trim()) != null) o.RunIds.Add(TestMatrix.Find(id.Trim()).Id);
                        break;
                    case "dur": if (TryF(v, out f) && f > 0) o.DurationSec = f; break;
                    case "warm": if (TryF(v, out f) && f >= 0) o.WarmupSec = f; break;
                    case "tex": if (int.TryParse(v, out n) && n >= 16 && n <= 2048) o.TextureSize = n; break;
                    case "shadows": if (int.TryParse(v, out n)) o.Shadows = n != 0 ? 1 : 0; break;
                    case "post": o.PostUrl = v; break;
                    case "tier": o.DeviceTier = v; break;
                    case "pconly": if (int.TryParse(v, out n)) o.IncludePcOnly = n != 0; break;
                }
            }
            return o;
        }

        static bool TryF(string s, out float f)
        {
            return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out f);
        }
    }
}
