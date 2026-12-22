// Lawn, dirt path and hills, painted from world position. No textures.
Shader "WhackySlappy/Ground"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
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
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 wp : TEXCOORD0;
                float3 n : TEXCOORD1;
                SHADOW_COORDS(2)
            };
            v2f vert(appdata_base v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = mul(UNITY_MATRIX_VP, float4(o.wp, 1));
                o.n = UnityObjectToWorldNormal(v.normal);
                TRANSFER_SHADOW(o)
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float2 p = i.wp.xz;
                float4 lawn = WsLawn(p);
                float3 n = normalize(i.n);
                float speck = WsNoise(p * 9.0) * 0.6 + WsNoise(p * 23.0) * 0.4;
                float3 grass = lawn.yzw * lerp(0.74, 1.02, speck);
                float3 dirt = lerp(WsLin(float3(0.70, 0.53, 0.34)), WsLin(float3(0.88, 0.73, 0.50)),
                                   WsNoise(p * 1.7) * 0.5 + speck * 0.5);
                float edge = smoothstep(0.25, 0.75, lawn.x + (speck - 0.5) * 0.45);
                float3 albedo = lerp(grass, dirt, edge);
                // Far hills turn a cooler, softer green.
                float up = smoothstep(1.0, 16.0, i.wp.y);
                albedo = lerp(albedo, WsLin(float3(0.36, 0.64, 0.38)), up * 0.55);
                // Cloud shadows drift over the meadow.
                float cloud = smoothstep(0.52, 0.72, WsNoise(p * 0.028 - _WsClock * float2(0.030, 0.012)));
                float atten = SHADOW_ATTENUATION(i) * lerp(1.0, 0.45, cloud);
                float band = smoothstep(0.0, 0.45, dot(n, _WsSunDir.xyz)) * atten;
                float3 col = lerp(albedo, albedo * albedo, 0.25) * WsAmbient(n) * 0.62
                           + albedo * WS_SUN_COLOR * band * 0.74;
                return float4(WsHaze(col, i.wp), 1);
            }
            ENDCG
        }
        UsePass "WhackySlappy/Toon/SHADOWCASTER"
    }
}
