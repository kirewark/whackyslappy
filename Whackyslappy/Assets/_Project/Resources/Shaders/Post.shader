// Bloom and colour grade. 0 = bright pass, 1 = shrink, 2 = grow, 3 = final mix.
Shader "Hidden/WhackySlappy/Post"
{
    Properties { _MainTex ("", 2D) = "white" {} }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex, _BloomTex;
    float4 _MainTex_TexelSize;
    float _Bloom;
    float3 Box(float2 uv, float o)
    {
        float4 d = _MainTex_TexelSize.xyxy * float4(-o, -o, o, o);
        return (tex2D(_MainTex, uv + d.xy).rgb + tex2D(_MainTex, uv + d.zy).rgb
              + tex2D(_MainTex, uv + d.xw).rgb + tex2D(_MainTex, uv + d.zw).rgb) * 0.25;
    }
    ENDCG
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = Box(i.uv, 1);
                float b = max(c.r, max(c.g, c.b));
                return float4(c * smoothstep(0.62, 1.0, b), 1);
            }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return float4(Box(i.uv, 1), 1); }
            ENDCG
        }
        Pass
        {
            Blend One One
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target { return float4(Box(i.uv, 0.5) * 0.75, 1); }
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            float4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float3 b = tex2D(_BloomTex, i.uv).rgb * _Bloom;
                c = c + b * (1 - c * 0.6);
                // Grade in display space: gentle S-curve, warm lights, cool shadows.
                c = LinearToGammaSpace(saturate(c));
                c = lerp(c, c * c * (3 - 2 * c), 0.32);
                float l = dot(c, float3(0.3, 0.59, 0.11));
                c = lerp(l.xxx, c, 1.14);
                c += lerp(float3(-0.005, 0.0, 0.022), float3(0.018, 0.006, -0.018), l);
                float2 q = i.uv - 0.5;
                c *= 1 - dot(q, q) * 0.42;
                return float4(GammaToLinearSpace(saturate(c)), 1);
            }
            ENDCG
        }
    }
}
