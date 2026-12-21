// ramps.mjs paint(): the kicker decks and their packed in-runs, lit as the ground is, with the face art, tiller ribs
// and a fleck. The mesh is in mountain units under a mirrored transform; light is worked out in the mountain's frame.
Shader "Ski/Ramp"
{
    Properties { _Paint ("Paint", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Offset -2, -2
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_Paint); SAMPLER(sampler_Paint);
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 weight : TEXCOORD1; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 st : TEXCOORD0; float tie : TEXCOORD1; float across : TEXCOORD2; float3 n : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.st = v.uv;
                o.tie = v.weight.x;
                o.across = v.weight.y;
                o.n = v.normalOS; // the mountain's own frame
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 N = normalize(i.n);
                float key = dot(N, normalize(float3(.9, .81, -.44)));
                float3 snow = lerp(lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * N.y), float3(1.0, .985, .94), smoothstep(-.36, .83, key));
                float fleck = frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5;
                // The art is an sRGB texture sampled to linear; the web mixes it in display values.
                float3 pigment = LinearToSRGB(SAMPLE_TEXTURE2D(_Paint, sampler_Paint, i.st).rgb);
                const float P = .016;
                float rib = -.04 * cos(6.2831853 * i.across / P) * (1. - smoothstep(P * .18, P * .5, fwidth(i.across)));
                float deckA = smoothstep(0., .67, i.tie + .07 * fleck);
                float3 color = snow * lerp(pigment, float3(1, 1, 1), .06 + .11 * fleck) * float3(.985, .992, 1.) + rib + .035 * fleck;
                return half4(SRGBToLinear(saturate(color)), saturate(deckA));
            }
            ENDHLSL
        }
    }
}
