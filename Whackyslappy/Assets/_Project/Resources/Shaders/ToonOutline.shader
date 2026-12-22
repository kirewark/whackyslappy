// Toon plus an ink outline (inverted hull) for characters and the glove.
Shader "WhackySlappy/ToonOutline"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _TrimColor ("Trim colour (below trim height)", Color) = (0.2,0.2,0.3,1)
        _TrimHeight ("Trim height in V", Range(0,1)) = 0
        _Glossiness ("Highlight", Range(0,1)) = 0.12
        _Rim ("Rim light", Range(0,2)) = 0.7
        _Jelly ("Reacts to slaps", Range(0,1)) = 0
        _OutlineColor ("Ink", Color) = (0.13,0.08,0.16,1)
        _OutlineWidth ("Ink width (m at 4 m)", Range(0,0.05)) = 0.012
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Name "FORWARD"
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex ToonVert
            #pragma fragment ToonFrag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma target 3.0
            #include "WsToon.cginc"
            ENDCG
        }
        Pass
        {
            Name "SHADOWCASTER"
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex ToonShadowVert
            #pragma fragment ToonShadowFrag
            #pragma multi_compile_shadowcaster
            #pragma target 3.0
            #include "WsToon.cginc"
            ENDCG
        }
        Pass
        {
            Name "INK"
            Tags { "LightMode"="Always" }
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "WsCommon.cginc"
            float4 _OutlineColor, _Color;
            float _OutlineWidth, _Jelly;
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 tint : TEXCOORD1; };
            v2f vert(appdata_full v)
            {
                v2f o;
                float3 wp = WsJelly(mul(unity_ObjectToWorld, v.vertex).xyz, _Jelly);
                float d = distance(wp, _WorldSpaceCameraPos);
                wp += UnityObjectToWorldNormal(v.normal) * _OutlineWidth * clamp(d * 0.25, 0.35, 2.5);
                o.wp = wp;
                o.tint = v.color.rgb;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float3 ink = lerp(_OutlineColor.rgb, _Color.rgb * i.tint * 0.12, 0.45);
                return float4(WsHaze(ink, i.wp), 1);
            }
            ENDCG
        }
    }
}
