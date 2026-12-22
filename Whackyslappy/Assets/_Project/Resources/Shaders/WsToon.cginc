// Cartoon surface: two soft light bands, tinted shadows, sky rim, round highlight.
#ifndef WS_TOON_INCLUDED
#define WS_TOON_INCLUDED
#include "WsCommon.cginc"
#include "AutoLight.cginc"

sampler2D _MainTex;
float4 _MainTex_ST;
float4 _Color;
float4 _TrimColor;
float _TrimHeight, _Glossiness, _Rim, _Jelly;

// The shadow macros only exist in the lit pass.
#ifndef UNITY_PASS_SHADOWCASTER
struct toon_v2f
{
    float4 pos : SV_POSITION;
    float2 uv : TEXCOORD0;
    float3 wp : TEXCOORD1;
    float3 n : TEXCOORD2;
    float4 tint : TEXCOORD3; // rgb = vertex colour, a = raw V
    SHADOW_COORDS(4)
};

struct toon_in
{
    float4 vertex : POSITION;
    float3 normal : NORMAL;
    float4 texcoord : TEXCOORD0;
    float4 color : COLOR;
};

toon_v2f ToonVert(toon_in v)
{
    toon_v2f o;
    UNITY_INITIALIZE_OUTPUT(toon_v2f, o);
    o.wp = WsJelly(mul(unity_ObjectToWorld, v.vertex).xyz, _Jelly);
    o.pos = mul(UNITY_MATRIX_VP, float4(o.wp, 1));
    o.n = UnityObjectToWorldNormal(v.normal);
    o.uv = TRANSFORM_TEX(v.texcoord, _MainTex);
    o.tint = float4(v.color.rgb, v.texcoord.y);
    TRANSFER_SHADOW(o)
    return o;
}

float3 ToonLight(float3 albedo, float3 n, float3 wp, float atten, float gloss, float rim)
{
    float3 l = _WsSunDir.xyz;
    float3 v = normalize(_WorldSpaceCameraPos - wp);
    float ndl = dot(n, l);
    float band = smoothstep(-0.05, 0.16, ndl) * 0.72 + smoothstep(0.30, 0.85, ndl) * 0.28;
    band *= atten;
    // Shadows keep their colour: a richer version of the surface, not grey.
    float3 shade = lerp(albedo, albedo * albedo, 0.30);
    float3 col = shade * WsAmbient(n) * 0.62 + albedo * WS_SUN_COLOR * band * 0.72;
    float fres = 1.0 - saturate(dot(n, v));
    float edge = smoothstep(0.58, 0.82, fres) * (0.35 + 0.65 * saturate(n.y + 0.4));
    col += edge * rim * (WsLin(float3(0.72, 0.88, 1.0)) * 0.28 + band * WS_SUN_COLOR * 0.25)
           * (0.35 + albedo);
    float3 h = normalize(l + v);
    float sp = pow(saturate(dot(n, h)), lerp(12.0, 160.0, gloss));
    col += smoothstep(0.42, 0.58, sp) * gloss * 0.65 * atten;
    return col;
}

float4 ToonFrag(toon_v2f i) : SV_Target
{
    float3 albedo = tex2D(_MainTex, i.uv).rgb * _Color.rgb * i.tint.rgb;
    float trim = 1.0 - smoothstep(_TrimHeight - 0.006, _TrimHeight + 0.006, i.tint.a);
    albedo = lerp(albedo, _TrimColor.rgb, trim * step(0.001, _TrimHeight));
    float atten = SHADOW_ATTENUATION(i);
    float3 col = ToonLight(albedo, normalize(i.n), i.wp, atten, _Glossiness, _Rim);
    return float4(WsHaze(col, i.wp), 1);
}

#endif // lit pass

struct shadow_v2f { V2F_SHADOW_CASTER; };

shadow_v2f ToonShadowVert(appdata_base v)
{
    shadow_v2f o;
    float3 wp = WsJelly(mul(unity_ObjectToWorld, v.vertex).xyz, _Jelly);
    v.vertex = mul(unity_WorldToObject, float4(wp, 1));
    TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)
    return o;
}
float4 ToonShadowFrag(shadow_v2f i) : SV_Target { SHADOW_CASTER_FRAGMENT(i) }
#endif
