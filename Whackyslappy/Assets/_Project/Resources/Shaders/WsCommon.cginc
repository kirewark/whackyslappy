// Shared look of the WhackySlappy world: one sky, one haze, one sun, one wind.
// Every WhackySlappy shader includes this file so all surfaces agree.
#ifndef WS_COMMON_INCLUDED
#define WS_COMMON_INCLUDED

#include "UnityCG.cginc"

float4 _WsSunDir;      // xyz = direction TO the sun
float _WsClock;        // unscaled seconds: keeps moving while the game is paused
float4 _WsHit;         // xyz = slap point (follows the NPC), w = radius
float4 _WsHitDir;      // xyz = slap direction * current jelly amplitude
float4 _WsBenders[8];  // xyz = something standing in the grass, w = radius

// Colours below are written as the sRGB values an artist would pick.
float3 WsLin(float3 c) { return c * (c * (c * 0.305306011 + 0.682171111) + 0.012522878); }

float WsHash(float2 p)
{
    float3 p3 = frac(p.xyx * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float WsNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    f = f * f * (3.0 - 2.0 * f);
    float a = WsHash(i);
    float b = WsHash(i + float2(1, 0));
    float c = WsHash(i + float2(0, 1));
    float d = WsHash(i + float2(1, 1));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Sky without clouds. Haze uses it too, so far ground melts into the sky.
float3 WsSky(float3 dir)
{
    float y = max(dir.y, 0.0);
    float3 col = WsLin(float3(1.00, 0.90, 0.76));
    col = lerp(col, WsLin(float3(0.60, 0.85, 0.97)), smoothstep(0.0, 0.20, y));
    col = lerp(col, WsLin(float3(0.18, 0.50, 0.90)), smoothstep(0.10, 0.75, y));
    float s = saturate(dot(dir, _WsSunDir.xyz));
    col += WsLin(float3(1.00, 0.72, 0.40)) * (pow(s, 6.0) * 0.16 + pow(s, 40.0) * 0.25);
    return col;
}

float3 WsHaze(float3 col, float3 worldPos)
{
    float3 v = worldPos - _WorldSpaceCameraPos;
    float d = length(v);
    float3 dir = v / max(d, 0.001);
    dir.y = max(dir.y, 0.03);
    float f = 1.0 - exp(-pow(max(d - 8.0, 0.0) * 0.0062, 1.35));
    return lerp(col, WsSky(normalize(dir)), f);
}

// Cool light from above, warm green bounce from the lawn.
float3 WsAmbient(float3 n)
{
    float3 up = WsLin(float3(0.66, 0.78, 0.98));
    float3 side = WsLin(float3(0.66, 0.66, 0.74));
    float3 down = WsLin(float3(0.52, 0.58, 0.40));
    return n.y > 0 ? lerp(side, up, n.y) : lerp(side, down, -n.y);
}

#define WS_SUN_COLOR WsLin(float3(1.0, 0.93, 0.76))

// x = packed dirt mask, colour in yzw. Ground and grass blades both read
// this, so blades grow out of a lawn of the same colour.
float4 WsLawn(float2 p)
{
    float big = WsNoise(p * 0.13);
    float mid = WsNoise(p * 0.55 + 17.0);
    float3 col = lerp(WsLin(float3(0.33, 0.58, 0.17)),
                      WsLin(float3(0.60, 0.79, 0.26)), big * 0.65 + mid * 0.35);
    float q = max(abs(p.x), abs(p.y));
    float inArena = 1.0 - smoothstep(19.6, 20.0, q);
    float stripe = smoothstep(-0.15, 0.15, sin(p.x * 1.2566));
    col *= lerp(1.0, lerp(0.88, 1.10, stripe), inArena);

    float wob = (WsNoise(p * 0.9) - 0.5) * 0.9 + (WsNoise(p * 3.1) - 0.5) * 0.3;
    float path = 1.0 - smoothstep(0.55, 0.80, abs(q - 21.4 + wob * 0.6));
    float door = 1.0 - smoothstep(1.9, 2.5, length((p - float2(0, 20.3)) * float2(1, 0.8)) + wob);
    return float4(max(path, door), col);
}

// Slapped flesh ripples like jelly around the impact point.
float3 WsJelly(float3 wp, float amount)
{
    float3 d = wp - _WsHit.xyz;
    float fall = saturate(1.0 - dot(d, d) / max(_WsHit.w * _WsHit.w, 0.0001));
    return wp + _WsHitDir.xyz * (fall * fall * amount);
}

// Slow gusts that roll across the meadow, plus a small flutter.
float2 WsWind(float2 p, float phase)
{
    float gust = WsNoise(p * 0.10 - float2(_WsClock * 0.55, _WsClock * 0.20));
    float flutter = sin(_WsClock * 2.6 + phase * 6.283 + p.x * 0.7 + p.y * 0.5);
    return float2(0.9, 0.42) * (gust * gust * 0.9 + flutter * (0.05 + gust * 0.10));
}
#endif
