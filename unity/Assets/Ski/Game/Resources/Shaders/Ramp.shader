// The kicker decks and their packed in-runs. Departs from ramps.mjs paint() (playtest 2): no painted art on the face.
// A kicker is snow shaped by the cats, so it is lit and shaded exactly as the ground draws a groomed run (the same
// sky and sun ramp, the same terrain and contact shadows worked out at the deck's own height, the same tiller
// corduroy and fleck), and only its shape tells it from the snow round it. The mesh is in mountain units under a
// mirrored transform; GroundCommon's vertex stage hands the fragment the mountain's frame. Vertex data: uv0 = (u, v)
// down the deck, uv1 = (weight, across) from Ramps.Geometry.
Shader "Ski/Ramp"
{
    Properties { }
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
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "GroundCommon.hlsl"

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.p;
                float tie = i.piste.x, across = i.piste.y, along = i.attr.y;
                float3 Ld = normalize(float3(.90, .81, -.44));
                float contact, terrainShade;
                staticShade(p, contact, terrainShade);
                float3 N = normalize(i.n);
                float key = dot(N, Ld);
                float bright = smoothstep(-.36, .83, key) * (1. - .86 * terrainShade);
                float3 shade = lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * N.y);
                // Packed snow, as the ground draws a groomed run, with the tiller's ribs running down the deck.
                float lat = .6 * sign(dot(N.xz, Ld.xz) + 1e-6);
                float marks = corduroy(across, along, .162, 7., fwidth(across), lat, 1.);
                float3 base = lerp(lerp(shade, float3(.80, .86, .94), .4), float3(.965, .978, .99), bright) + marks;
                float fleck = (frac(52.982 * frac(dot(i.screen.xy / i.screen.w * _ScreenParams.xy, float2(.06711, .00584)))) - .5) * (1. - _FleckOff);
                fleck *= .3;
                float3 col = lerp(base, float3(.235, .38, .605), contact * .82 * (.55 + .38 * bright) * (1. + .44 * fleck)) + fleck * .031;
                float deckA = smoothstep(0., .67, tie + .07 * fleck);
                return half4(SRGBToLinear(max(col, 0.)), saturate(deckA));
            }
            ENDHLSL
        }
    }
}
