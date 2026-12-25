// A picture dyed into what is under it (the sponsor's emblem on the take-offs and the boxes): it multiplies the snow as
// it is already lit, so it is in shade, at dusk and under the floodlights as the snow is. White is no dye at all.
// Drawn after the kickers' decks and before the skier's shadow.
Shader "Ski/SnowDye"
{
    Properties { _MainTex ("Picture", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+435" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            Offset -4, -4
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v) { Varyings o; o.positionCS = TransformObjectToHClip(v.positionOS.xyz); o.uv = v.uv; return o; }
            half4 frag(Varyings i) : SV_Target { return half4(lerp(half3(1, 1, 1), SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb, .88), 1); }
            ENDHLSL
        }
    }
}
