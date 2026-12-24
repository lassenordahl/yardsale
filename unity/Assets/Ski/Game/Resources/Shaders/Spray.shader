// spray.mjs: snow in the air. One instanced draw of camera-facing squares, one per slot of the pool, read from three
// float buffers the Sim's Spray fills (mountain units): position, info (size in units, life left, seed, opacity) and
// tint (1 snow, below 1 a rock grey, 2 a shade on the snow; soft). A dead slot collapses to nothing.
// The web's points are gl_PointSize = size * scale / depth with scale = half the drawing height * projection[1][1]:
// a square `size` units across, never under 1.5 pixels. Its colours are written straight to an sRGB canvas, so they
// are decoded to linear here.
Shader "Ski/Spray"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float _FleckOff; // the web's per-pixel fleck: off on a phone, where upscaling turns it into diagonal lines (MobileTier)
            #define METRE 0.075
            StructuredBuffer<float> _SprayPos, _SprayInfo, _SprayTint;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 c : TEXCOORD0;     // gl_PointCoord - .5 (y down, as the web's)
                float3 look : TEXCOORD1;  // life left, seed, opacity
                float2 tint : TEXCOORD2;  // grey, soft
            };

            static const float2 Corners[6] = { float2(-.5, -.5), float2(.5, -.5), float2(.5, .5), float2(-.5, -.5), float2(.5, .5), float2(-.5, .5) };

            Varyings vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
            {
                Varyings o;
                float3 m = float3(_SprayPos[id * 3], _SprayPos[id * 3 + 1], _SprayPos[id * 3 + 2]);
                float4 info = float4(_SprayInfo[id * 4], _SprayInfo[id * 4 + 1], _SprayInfo[id * 4 + 2], _SprayInfo[id * 4 + 3]);
                float4 cs = TransformWorldToHClip(float3(m.x, m.y, -m.z) / METRE);
                float2 corner = Corners[vid];
                // Pixels across: the web's point size, at least 1.5. The projection is flipped (negative [1][1]) when
                // drawing into a texture, which the game always does (MSAA, render scale): hence abs.
                float px = max(1.5, info.x / METRE * _ScreenParams.y * .5 * abs(UNITY_MATRIX_P[1][1]) / max(cs.w, 1e-4));
                cs.xy += corner * px * 2. / _ScreenParams.xy * cs.w;
                o.positionCS = info.y > 0. ? cs : float4(0, 0, -2, 1);
                // Down the screen is +y, as gl_PointCoord's; a flipped projection (_ProjectionParams.x = -1) turns it over.
                o.c = float2(corner.x, -corner.y * _ProjectionParams.x);
                o.look = info.yzw;
                o.tint = float2(_SprayTint[id * 2], _SprayTint[id * 2 + 1]);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 c = i.c;
                float grey = i.tint.x, soft = i.tint.y;
                float a = atan2(c.y, c.x), seed = i.look.y * 40.;
                float mist = saturate(soft), grain = saturate(-soft);
                // An uneven, brushed edge: each dab has its own outline. Mist has lobes and no edge at all.
                float r = length(c) * 2. * (1. + (.13 + .1 * mist) * sin(a * 3. + seed) + .07 * sin(a * 7. - seed * 1.7));
                float body = lerp(1. - smoothstep(.62, .9, r), exp(-r * r * 3.2) * (1. - smoothstep(.8, 1., r)), mist);
                clip(body - .02);
                // Lit from the upper right, as the mountain is; two flat tones and a thin rim.
                float lit = smoothstep(-.08 - .3 * mist, .16 + .3 * mist, -c.y * .8 + c.x * .45 + .1 * sin(a * 2. + seed) + .16 * mist);
                // Painted snow on snow (playtest 3): the shaded half is a clear blue, as the map paints a drift, or it is
                // white on white and nobody sees it. (The web's: .62 .75 .92 to .79 .87 .97, rim .80 .87 .96 at half.)
                float3 snow = lerp(lerp(float3(.45, .60, .87), float3(.60, .73, .93), mist), float3(1., .992, .965), lit);
                snow = lerp(snow, float3(.50, .64, .88), smoothstep(.45, .66, r) * .65 * (1. - mist) * (1. - .6 * lit));
                // A crystal: white, and now and then it turns its face to the sun.
                float glint = pow(.5 + .5 * sin(i.look.x * (30. + seed) + seed * 9.), 6.);
                snow = lerp(snow, lerp(float3(.66, .76, .93), float3(.97, .98, 1.), step(.45, frac(seed * .37))) + .35 * glint, grain);
                float3 rock = lerp(float3(.2, .24, .31), float3(.6, .57, .53), lit) * (.6 + grey);
                float fleck = (frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5) * (1. - _FleckOff);
                // Fades in at once, thins out over the last half of its life.
                float fade = smoothstep(0., .5, i.look.x) * (1. - smoothstep(.93, 1., i.look.x));
                // grey 2: not snow at all but the shade a cloud of it lays on the snow below.
                float3 col = grey > 1.5 ? float3(.36, .47, .72) : lerp(rock, snow, step(.99, grey));
                return half4(SRGBToLinear(saturate(col + .03 * fleck)), saturate(body * fade * i.look.z * (1. + .25 * fleck)));
            }
            ENDHLSL
        }
    }
}
