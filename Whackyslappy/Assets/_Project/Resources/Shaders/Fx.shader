// One batch of camera-facing effect sprites. uv = sprite space, uv2.x = shape.
// Shapes: 0 soft dot, 1 ring, 2 star, 3 cartoon smoke, 4 streak, 5 solid chip.
Shader "WhackySlappy/Fx"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = mul(UNITY_MATRIX_VP, float4(v.vertex.xyz, 1));
                o.col = v.color;
                o.uv = v.uv * 2 - 1;
                o.k = v.k;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv;
                float r = length(p);
                float a = 0;
                float3 c = i.col.rgb;
                float s = i.k.x;
                if (s < 0.5) { a = saturate(1 - r); a = a * a * (3 - 2 * a); }
                else if (s < 1.5) { a = smoothstep(0.98, 0.93, r) * smoothstep(lerp(0.45, 0.88, i.k.y), lerp(0.62, 0.94, i.k.y), r); }
                else if (s < 2.5)
                {
                    float ang = atan2(p.y, p.x) / 6.2831853 * 5;
                    float e = lerp(0.92, 0.40, abs(frac(ang) - 0.5) * 2);
                    a = smoothstep(e, e - 0.05, r);
                    float3 ink = float3(0.10, 0.04, 0.06);
                    c = lerp(ink, c, smoothstep(e - 0.10, e - 0.16, r));
                }
                else if (s < 3.5)
                {
                    float d = min(length(p - float2(0, 0.18)) - 0.62,
                              min(length(p - float2(-0.42, -0.18)) - 0.46, length(p - float2(0.42, -0.14)) - 0.48));
                    // k.y runs 0..1 over the life: the puff is eaten from inside.
                    float hole = length(p - float2(0.15, 0.25)) - i.k.y * i.k.y * 1.15;
                    a = smoothstep(0.02, -0.02, max(d, -hole));
                    c *= lerp(0.74, 1.06, smoothstep(-0.35, 0.25, p.y + p.x * 0.3));
                }
                else if (s < 4.5) { a = saturate(1 - abs(p.y) / max(0.001, 1 - abs(p.x))); a *= a > 0 ? 1 : 0; a = smoothstep(0, 0.4, a); }
                else { a = 1; c *= 0.85 + 0.15 * p.y; }
                a *= i.col.a;
                clip(a - 0.004);
                return float4(c, a);
            }
            ENDCG
        }
    }
}
