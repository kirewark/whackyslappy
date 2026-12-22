// Meadow blades. Vertex colour: r = height along blade, g = random, b = flower mask.
// uv = blade root offset, uv2 = flower tint.
Shader "WhackySlappy/Grass"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Off
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase nolightmap nodirlightmap nodynlightmap novertexlight
            #pragma target 3.0
            #include "WsCommon.cginc"
            #include "AutoLight.cginc"
            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 root : TEXCOORD0;
                float3 tint : TEXCOORD1;
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 col : TEXCOORD0;
                float3 wp : TEXCOORD1;
                float2 k : TEXCOORD2;
                SHADOW_COORDS(3)
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                float t = v.color.r;
                float2 root = v.root;
                float3 wp = v.vertex.xyz;
                float4 lawn = WsLawn(root);
                float keep = 1.0 - smoothstep(0.15, 0.55, lawn.x);
                wp.y *= keep;
                wp.xz = lerp(root, wp.xz, keep);
                float t2 = t * t;
                float2 push = WsWind(root, v.color.g) * 0.22;
                float bent = 0;
                for (int b = 0; b < 8; b++)
                {
                    float2 d = root - _WsBenders[b].xz;
                    float r = max(_WsBenders[b].w, 0.001);
                    float f = saturate(1.0 - length(d) / r);
                    f *= saturate(1.5 - _WsBenders[b].y);
                    push += d / max(length(d), 0.05) * f * 0.42;
                    bent = max(bent, f);
                }
                wp.xz += push * t2;
                wp.y *= 1.0 - (bent * 0.55 + dot(push, push) * 0.8) * t;
                o.wp = wp;
                o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1));
                float3 tip = lerp(lawn.yzw * 1.55, WsLin(float3(0.86, 0.92, 0.42)), 0.22 + v.color.g * 0.22);
                float3 c = lerp(lawn.yzw * 0.62, tip, t);
                o.col = lerp(c, v.tint, v.color.b);
                float cloud = smoothstep(0.52, 0.72, WsNoise(root * 0.028 - _WsClock * float2(0.030, 0.012)));
                o.k = float2(t, lerp(1.0, 0.45, cloud));
                TRANSFER_SHADOW(o)
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float atten = SHADOW_ATTENUATION(i) * i.k.y;
                float3 v = normalize(i.wp - _WorldSpaceCameraPos);
                float back = pow(saturate(dot(v, _WsSunDir.xyz)), 3.0);
                float3 col = i.col * (WsAmbient(float3(0, 1, 0)) * 0.60 + WS_SUN_COLOR * atten * 0.66);
                col += i.col * WsLin(float3(1.0, 0.95, 0.5)) * back * i.k.x * atten * 0.7;
                return float4(WsHaze(col, i.wp), 1);
            }
            ENDCG
        }
    }
}
