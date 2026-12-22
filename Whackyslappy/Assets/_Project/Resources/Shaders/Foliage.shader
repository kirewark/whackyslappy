// Fluffy tree crowns: every vertex holds a leaf-clump centre, the quad is opened
// toward the viewer here, and the normal comes from the crown's round shape.
// Vertex colour: rgb = leaf colour, a = depth inside the crown (0 inner, 1 outer).
Shader "WhackySlappy/Foliage"
{
    Properties { _MainTex ("Leaf clump mask", 2D) = "white" {} }
    CGINCLUDE
    #include "WsCommon.cginc"
    #include "AutoLight.cginc"
    sampler2D _MainTex;
    struct appdata
    {
        float4 vertex : POSITION;
        float3 normal : NORMAL;
        float4 color : COLOR;
        float2 uv : TEXCOORD0;
        float2 size : TEXCOORD1; // x = half size, y = phase
    };
    float3 Open(appdata v)
    {
        float3 wp = v.vertex.xyz;
        float2 w = WsWind(wp.xz, v.size.y);
        wp.xz += w * 0.16 * saturate(wp.y * 0.25);
        wp.y += sin(_WsClock * 1.9 + v.size.y * 6.283) * 0.015;
        float a = v.size.y * 6.283 + (w.x - 0.2) * 0.5;
        float2 c = (v.uv * 2.0 - 1.0) * v.size.x;
        c = float2(c.x * cos(a) - c.y * sin(a), c.x * sin(a) + c.y * cos(a));
        return wp + UNITY_MATRIX_V[0].xyz * c.x + UNITY_MATRIX_V[1].xyz * c.y;
    }
    ENDCG
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma target 3.0
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 wp : TEXCOORD1;
                float3 n : TEXCOORD2;
                float4 col : TEXCOORD3;
                SHADOW_COORDS(4)
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                o.wp = Open(v);
                o.pos = mul(UNITY_MATRIX_VP, float4(o.wp, 1));
                o.uv = v.uv;
                o.n = v.normal;
                o.col = v.color;
                TRANSFER_SHADOW(o)
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 m = tex2D(_MainTex, i.uv);
                clip(m.a - 0.42);
                float3 n = normalize(i.n);
                float ndl = dot(n, _WsSunDir.xyz);
                float atten = lerp(0.55, 1.0, SHADOW_ATTENUATION(i));
                float band = (smoothstep(-0.25, 0.25, ndl) * 0.55 + smoothstep(0.25, 0.7, ndl) * 0.45) * atten;
                float3 a = i.col.rgb * lerp(0.86, 1.12, m.r);
                float3 col = a * WsAmbient(n) * 0.58 * lerp(0.6, 1.0, i.col.a)
                           + a * WS_SUN_COLOR * band * 0.85;
                float3 v = normalize(i.wp - _WorldSpaceCameraPos);
                col += a * WsLin(float3(1, 0.9, 0.4)) * pow(saturate(dot(v, _WsSunDir.xyz)), 4.0) * 0.6 * i.col.a;
                return float4(WsHaze(col, i.wp), 1);
            }
            ENDCG
        }
        Pass
        {
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #pragma target 3.0
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityApplyLinearShadowBias(mul(UNITY_MATRIX_VP, float4(Open(v), 1)));
                o.uv = v.uv;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                clip(tex2D(_MainTex, i.uv).a - 0.42);
                return 0;
            }
            ENDCG
        }
    }
}
