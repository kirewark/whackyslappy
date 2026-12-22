// Painted sky: gradient, sun, drifting high clouds, puffy cumulus banks and
// two pastel mountain ranges. All of it is maths; there is no texture.
Shader "WhackySlappy/Sky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "WsCommon.cginc"
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            // Periodic 1D noise so the ranges close seamlessly behind the player.
            float Ring(float x, float period, float seed)
            {
                float i = floor(x);
                float f = x - i;
                f = f * f * (3 - 2 * f);
                return lerp(WsHash(float2(fmod(i + period, period), seed)),
                            WsHash(float2(fmod(i + 1 + period, period), seed)), f);
            }

            // Bank of round puffs. Returns coverage (x), top light (y).
            float2 Puffs(float az, float el, float cells, float seed, float baseEl, float size)
            {
                float x = az * cells;
                float cell = floor(x);
                float cover = 0, light = 0;
                for (int c = -1; c <= 1; c++)
                {
                    float id = fmod(cell + c + cells, cells);
                    float h = WsHash(float2(id, seed));
                    if (h < 0.42) continue;
                    float cx = cell + c + 0.5 + (WsHash(float2(id, seed + 3)) - 0.5) * 0.5;
                    float scale = size * (0.55 + h * 0.75);
                    for (int k = 0; k < 6; k++)
                    {
                        float h2 = WsHash(float2(id * 7 + k, seed + 9));
                        float t = (k - 2.5) / 2.5;
                        float r = scale * (0.62 - 0.36 * t * t) * (0.75 + 0.5 * h2);
                        float2 p = float2((x - cx) * 6.283 / cells - t * scale * 1.55,
                                          el - baseEl - r * 0.55 - scale * 0.32 * (1 - t * t) * h2);
                        float d = length(p) / r;
                        float a = 1 - smoothstep(0.93, 1.0, d);
                        float l = saturate(0.55 + p.y / r * 0.55);
                        light = lerp(light, l, a);
                        cover = max(cover, a);
                    }
                }
                cover *= smoothstep(baseEl - 0.004, baseEl + 0.012, el);
                return float2(cover, light);
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                float3 col = WsSky(dir);
                float s = dot(dir, _WsSunDir.xyz);

                // High wispy layer.
                if (dir.y > 0.04)
                {
                    float2 uv = dir.xz / (dir.y + 0.18) * 1.5 + _WsClock * float2(0.010, 0.004);
                    float w = WsNoise(uv * float2(1.0, 2.6)) * 0.55 + WsNoise(uv * float2(2.7, 6.0) + 5) * 0.30
                            + WsNoise(uv * float2(7, 13)) * 0.15;
                    col = lerp(col, 1, smoothstep(0.55, 0.85, w) * 0.45 * smoothstep(0.04, 0.35, dir.y));
                }
                col += WsLin(float3(1, 0.93, 0.72)) * smoothstep(0.9972, 0.9980, s) * 1.2;

                float az = atan2(dir.x, dir.z) / 6.2831853 + 0.5;
                float el = asin(clamp(dir.y, -1, 1));
                float3 shade = lerp(WsLin(float3(0.70, 0.78, 0.94)), WsSky(dir), 0.25);
                float2 p1 = Puffs(frac(az + _WsClock * 0.00035), el, 11, 21, 0.17, 0.135);
                col = lerp(col, lerp(shade, WsLin(float3(1, 0.985, 0.95)), smoothstep(0.25, 0.75, p1.y)), p1.x * 0.97);
                float2 p2 = Puffs(frac(az + 0.37 + _WsClock * 0.0002), el, 16, 57, 0.045, 0.10);
                col = lerp(col, lerp(lerp(shade, WsSky(dir), 0.3), WsLin(float3(1, 0.96, 0.90)),
                           smoothstep(0.25, 0.75, p2.y)), p2.x * 0.90);

                float m1 = 0.045 + Ring(az * 14, 14, 3) * 0.085 + Ring(az * 42, 42, 4) * 0.028 + Ring(az * 130, 130, 5) * 0.007;
                float m2 = 0.020 + Ring(az * 19, 19, 8) * 0.060 + Ring(az * 60, 60, 9) * 0.016;
                float3 rangeA = lerp(WsLin(float3(0.60, 0.72, 0.92)), WsSky(dir), 0.35);
                float snow = smoothstep(0.085, 0.10, el + (Ring(az * 130, 130, 6) - 0.5) * 0.02);
                rangeA = lerp(rangeA, WsLin(float3(0.95, 0.96, 1)), snow * 0.8);
                float3 rangeB = lerp(WsLin(float3(0.46, 0.68, 0.72)), WsSky(dir), 0.30);
                col = lerp(col, rangeA, 1 - smoothstep(m1 - 0.0015, m1 + 0.0015, el));
                col = lerp(col, rangeB, 1 - smoothstep(m2 - 0.0015, m2 + 0.0015, el));
                col = lerp(col, WsSky(float3(dir.x, 0.02, dir.z)), 0.75 * (1 - smoothstep(-0.02, 0.05, el)));
                return float4(col, 1);
            }
            ENDCG
        }
    }
}
