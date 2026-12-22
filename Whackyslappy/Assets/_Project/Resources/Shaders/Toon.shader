// Base cartoon material of the game (Resources/DefaultLit uses it).
Shader "WhackySlappy/Toon"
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
    }
}
