// lights.mjs: the pools of light on the snow under each bank of lamps, added on after the wash.
// uv.x is how much light falls there, every lamp's together (NightLights.Drape: the snow's own triangles). _SkiLamps: how far up the lamps are.
// The web adds this colour to an sRGB frame; added to a linear one it is left undecoded, which is near what that sum
// looks like over dark washed snow (decoded, the pools came out a dull yellow; see docs/port-status.md, M8-lights).
Shader "Ski/NightPools"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+101" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            Offset -2, -2
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _FleckOff; // the web's per-pixel fleck: off on a phone, where upscaling turns it into diagonal lines (MobileTier)
            float _SkiLamps;
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float light : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.light = v.uv.x;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float fleck = (frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5) * (1. - _FleckOff);
                
                float3 c = float3(1., .88, .63) * i.light * (1. + .03 * fleck) * _SkiLamps;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
