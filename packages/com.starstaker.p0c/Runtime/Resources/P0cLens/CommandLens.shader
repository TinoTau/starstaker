// 指挥室大门上的“放大镜”（ARC-R378）用的着色器：一个着色器，靠材质上的几个开关当四种用——
// 1 圈出门洞（只写模板）；2 把门洞里的深度清到最远、涂上地面的颜色；3 画门洞里放大的屋内（只画在圈出来的地方）；4 把门洞的深度补回去。
// 没有贴图，颜色用 _Color，带一点按太阳方向的明暗（_MainLightPosition 是渲染管线给的全局量）。
Shader "StarStaker/CommandLens"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _StencilComp ("Stencil Comp", Float) = 3
        _StencilPass ("Stencil Pass", Float) = 0
        _ZTest ("ZTest", Float) = 4
        _ZWrite ("ZWrite", Float) = 1
        _ColorMask ("ColorMask", Float) = 15
        _Far ("Push to far plane", Float) = 0
        _Flat ("No shading", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry+30" }
        Pass
        {
            Stencil { Ref 1 Comp [_StencilComp] Pass [_StencilPass] }
            ZTest [_ZTest]
            ZWrite [_ZWrite]
            ColorMask [_ColorMask]
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Far, _Flat;
            float4 _MainLightPosition;
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.n = UnityObjectToWorldNormal(v.normal);
                if (_Far > 0.5)
                {
                    #if defined(UNITY_REVERSED_Z)
                    o.pos.z = o.pos.w * 0.00001;
                    #else
                    o.pos.z = o.pos.w * 0.99999;
                    #endif
                }
                return o;
            }
            fixed4 frag(v2f i, fixed facing : VFACE) : SV_Target
            {
                float3 n = normalize(i.n) * (facing > 0 ? 1.0 : -1.0);
                float l = _Flat > 0.5 ? 1.0 : 0.45 + 0.55 * saturate(dot(n, _MainLightPosition.xyz));
                return fixed4(_Color.rgb * l, 1);
            }
            ENDCG
        }
    }
}
