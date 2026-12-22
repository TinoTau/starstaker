// 客户端：挂在游戏里的小场景（休闲街 LeisureApp、星系 StarSystemApp）共用的几样：拿占位材质、按颜色缓存材质、借用游戏的镜头和环境光、出去时还回去。
// 原来两边各写一遍（星系里按颜色缓存还写了两份），合到这里（STN-R119.1）。
using System.Collections.Generic;
using UnityEngine;

namespace StarStaker.P0c
{
    static class SceneKit
    {
        /// <summary>占位用的受光材质（Resources 里的 P0c/Lit；没有就按渲染管线现找一个）。</summary>
        public static Material LoadLit()
        {
            var m = Resources.Load<Material>("P0c/Lit");
            if (m != null) return m;
            var sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            return new Material(sh);
        }

        /// <summary>给材质上色（URP 的 _BaseColor、内置管线的 _Color 都设）。</summary>
        public static void Tint(Material m, Color c)
        {
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        /// <summary>照 from 复制一份、上色。</summary>
        public static Material Tinted(Material from, Color c) { var m = new Material(from); Tint(m, c); return m; }
    }

    /// <summary>按颜色缓存的材质：同一种颜色只建一份（照 From 复制、开实例化、上色）。</summary>
    sealed class MatCache
    {
        public Material From;
        readonly Dictionary<int, Material> made = new Dictionary<int, Material>();
        public Material Of(Color c)
        {
            int key = ((int)(c.r * 255f) << 16) | ((int)(c.g * 255f) << 8) | (int)(c.b * 255f);
            Material m;
            if (made.TryGetValue(key, out m)) return m;
            m = new Material(From); m.enableInstancing = true; SceneKit.Tint(m, c);
            made[key] = m;
            return m;
        }
    }

    /// <summary>借用游戏的镜头之前记下它的样子（清屏、背景色、视角、远近裁剪）和环境光，出去时原样还回去。</summary>
    struct CameraKeep
    {
        CameraClearFlags flags; Color back, ambient; float fov, near, far;
        public static CameraKeep Of(Camera cam)
        {
            return new CameraKeep { flags = cam.clearFlags, back = cam.backgroundColor, fov = cam.fieldOfView, near = cam.nearClipPlane, far = cam.farClipPlane, ambient = RenderSettings.ambientLight };
        }
        public void Restore(Camera cam)
        {
            cam.clearFlags = flags; cam.backgroundColor = back; cam.fieldOfView = fov; cam.nearClipPlane = near; cam.farClipPlane = far;
            RenderSettings.ambientLight = ambient;
        }
    }
}
