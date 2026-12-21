// tracks.mjs: animal prints, each a dented quad: blue shadow in the hole and a thin bright lip on the sunny wall.
// uv0 = position in the print (-1..1), uv1 = (lit wall, depth).
Shader "Ski/Prints"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-25" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -3, -3
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 st : TEXCOORD0; float2 sh : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 st : TEXCOORD0; float2 sh : TEXCOORD1; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.st = v.st; o.sh = v.sh; return o; }
            half4 frag(Varyings i) : SV_Target
            {
                float r = length(i.st);
                float dent = 1. - smoothstep(.45, 1., r);
                float lip = smoothstep(.55, .8, r) * (1. - smoothstep(.8, 1., r)) * i.sh.x;
                float3 color = lerp(float3(.27, .4, .66), float3(1.02, 1., .95), lip);
                return half4(SRGBToLinear(saturate(color)), max(dent * .8 * i.sh.y, lip * .6 * i.sh.y));
            }
            ENDHLSL
        }
    }
}
