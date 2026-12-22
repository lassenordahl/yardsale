// The crags (beyond the web game): faceted rock outcrops painted the way the trail maps paint cliffs (Niehues's
// Kirkwood): each facet one flat stroke, sunlit planes warm and shaded ones a cool blue-violet, brush streaks down the
// fall of a face, dark wandering joints breaking it into blocks, warm light on the tops, and snow in the ground's
// own colours on ledges in uneven amounts and banked round the foot. The palette starts from the ground's bare rock
// (GroundCommon rockFace) so both read as one mountain; each rock type shifts it: dark mottled breccia, blue-grey
// sheeted andesite, rusty beds, pale granite. Kept in mountain units under a mirroring transform (MountainMesh), so
// the object-space position and normal are the web's frame and the sun is the ground's (Ld = normalize(.90, .81,
// -.44)). Colours are worked in sRGB like the ground and decoded to linear at the end. Cheap enough for the phone
// tier: a dozen value-noise lookups, no loops.
//
// uv0 = (rock type: 0 breccia, 1 andesite, 2 rusty, 3 granite; the piece's seed; height over the snow in units; the
// facet's seed).
Shader "Ski/Rock"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 attr : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 p : TEXCOORD0;
                nointerpolation float3 n : TEXCOORD1;
                float4 attr : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.p = v.positionOS.xyz;
                o.n = v.normalOS;
                o.attr = v.attr;
                return o;
            }

            float hash3(float3 q) { return frac(sin(dot(q, float3(37.51, 71.17, 19.93))) * 4567.89); }

            float noise3(float3 q)
            {
                float3 i = floor(q), f = frac(q);
                f = f * f * (3. - 2. * f);
                float a = lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }

            float3 srgb(float3 c) { return c * (c * (c * .305306011 + .682171111) + .012522878); }

            // A crack's ink: 1 on a wandering line where the noise crosses its middle, 0 away from it.
            float crackLine(float v, float width) { return 1. - smoothstep(0., width, abs(v - .5)); }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.p;
                float3 n = normalize(i.n);
                float type = i.attr.x, seed = i.attr.y, height = i.attr.z, facet = i.attr.w;
                float3 Ld = normalize(float3(.90, .81, -.44));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // Scene z is mirrored from the mountain's: the shadow map is in the scene, so it is read at the scene position.
                float shadow = lerp(.3, 1., sun.shadowAttenuation);
                float key = dot(n, Ld);
                // Trail-map light, as Niehues paints a cliff: three values, a cool blue-violet shade, a blue-grey half
                // light and a warm sunlit plane, the turns between them narrow, each facet its own value (the brush
                // laid once per plane).
                float half_ = smoothstep(-.12, .1, key) * shadow;
                float lit = smoothstep(.2, .55, key) * shadow;
                float facetTone = (facet - .5) * .16;
                // Brush strokes run down each face (along its fall), broad and fine; blotches a few metres across.
                float3 q = p * 13.3; // about a metre a unit of q
                float2 down = normalize(n.xz + 1e-4);
                float across = dot(q.xz, float2(-down.y, down.x));
                float streak = smoothstep(.25, .75, noise3(float3(across * .7, q.y * .12, seed * 9.))) - .5;
                float fine = smoothstep(.2, .8, noise3(float3(across * 3.4, q.y * .5, seed * 3.))) - .5;
                float blotch = noise3(q * .28 + seed * 5.) - .5;
                // Joints: dark wandering cracks down the steep faces, a couple of metres apart, unevenly; and a few
                // across them, so the faces break into blocks rather than stripes.
                float steepness = 1. - smoothstep(.35, .7, n.y);
                float joint = crackLine(noise3(float3(across * .42, q.y * .07, seed * 13.)), .035) * steepness;
                float bedCrack = crackLine(noise3(float3(across * .12, q.y * .5 + 2. * blotch, seed * 17.)), .03) * steepness
                    * step(.45, noise3(float3(across * .3, q.y * .2, seed)));

                // Each rock's paint: shade (cool), lit (warm), the ink of its cracks. Grounded on the ground's own bare
                // rock (rockFace: slate blue .17 .235 .335 to warm grey .62 .58 .53) so the two read as one mountain.
                float3 shadeC = float3(.17, .21, .32), litC = float3(.58, .54, .5), ink = float3(.1, .11, .17);
                float3 paint = 0.;
                if (type < .5)
                {
                    // Breccia (Kirkwood's lahar rock): dark and warm, lumpy, with paler fragments set in it. Painted as
                    // the map paints it: a broken, mottled plane, the fragments a soft dappling, never a pattern of dots.
                    float lumps = noise3(q * .9 + seed * 7.);
                    float frag_ = smoothstep(.66, .78, noise3(q * 1.7 + float3(0., 3.1 * lumps, seed * 11.)));
                    litC = float3(.5, .44, .38);
                    shadeC = float3(.22, .23, .29);
                    paint = .16 * (lumps - .5) + .1 * frag_ * float3(1., .97, .9);
                }
                else if (type < 1.5)
                {
                    // Andesite: the darkest, fine-grained and blue-grey, sheeted in plates and cut by tight joints.
                    float plates = noise3(float3(across * .9, q.y * 1.4, seed * 5.));
                    litC = float3(.46, .45, .45);
                    shadeC = float3(.19, .21, .28);
                    paint = .07 * (plates - .5);
                    joint = max(joint, .6 * crackLine(noise3(float3(across * .9, q.y * .05, seed * 19.)), .03) * steepness);
                }
                else if (type < 2.5)
                {
                    // Rusty: altered volcanic beds, ochre to rust to plum, in soft tilted bands of uneven width that
                    // wander across the face: the warm accent of the mountain, as on the Carson Spur.
                    float layer = q.y * .16 + .05 * q.x + 1.4 * noise3(q * .1 + seed);
                    float band = noise3(float3(layer, layer * .3, seed * 23.));
                    float3 ochre = float3(.64, .52, .39), rust = float3(.56, .39, .31), plum = float3(.41, .33, .34);
                    litC = band < .5 ? lerp(plum, rust, smoothstep(.25, .5, band)) : lerp(rust, ochre, smoothstep(.5, .75, band));
                    shadeC = litC * float3(.36, .36, .52) + float3(.05, .06, .14);
                    ink = float3(.2, .12, .14);
                }
                else
                {
                    // Granite: pale and rounded, a fine grain, warm in the sun and a clear blue in shade, lichen here and there.
                    float grain = noise3(q * 4.) - .5;
                    float lichen = smoothstep(.64, .72, noise3(q * .6 + seed * 4.));
                    litC = float3(.8, .77, .71) + lichen * float3(.04, .0, -.1);
                    shadeC = float3(.43, .48, .6);
                    ink = float3(.27, .3, .38);
                    paint = .06 * grain;
                    joint *= .5;
                    bedCrack *= .4;
                }
                float3 midC = lerp(shadeC, litC, .55) * float3(.98, .97, 1.);
                float3 rock = lerp(lerp(shadeC, midC, half_), litC, lit);
                rock += paint * (.5 + .5 * half_);
                rock *= 1. + facetTone + .36 * streak + .16 * fine + .16 * blotch;
                // The sun catches the tops of the blocks warm, as the map lights its crags.
                float crown = smoothstep(.25, .65, n.y) * lit;
                rock = lerp(rock, rock * float3(1.1, 1.04, .92) + float3(.04, .025, .0), crown * .4);
                rock = lerp(rock, ink, saturate(.85 * joint + .6 * bedCrack) * (.7 + .3 * (1. - lit)));
                // Faces turned down or into the hill sink into the darkest shade.
                rock = lerp(rock, ink, .45 * smoothstep(.0, -.6, n.y) * (1. - half_));

                // Snow, in the ground's own colours: on ledges and tops in uneven amounts (one ledge full, the next blown
                // nearly clean, its edge ragged), and banked round the foot.
                float bright = smoothstep(-.36, .83, key) * shadow;
                float3 snowShade = lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * n.y);
                float3 snowC = lerp(snowShade, float3(1.022, .993, .931), bright);
                float holds = .3 + .45 * facet + .12 * (noise3(q * .45 + seed * 2.) - .5); // how flat a facet has to be to hold snow
                float ledge = smoothstep(holds, holds + .1, n.y + .14 * (noise3(q * 1.6 + seed) - .5) + .06 * streak);
                float foot = 1. - smoothstep(.03, .045 + .05 * noise3(q * .7 + seed), height);
                // Snow sifted into the cracks of the shaded faces, a little.
                float sifted = joint * smoothstep(.0, .3, n.y) * .5;
                // Snow plastered in small ledges across the faces, the way the map dabs it: long and thin, laid across
                // the face, in clumps (a few metres of face holding many, the next bare), never in even rows.
                float clumps = noise3(q * .16 + seed * 31.);
                float dab = noise3(float3(across * .4 + 3. * clumps, q.y * 2.3 + across * .15, seed * 29.)) + .9 * (clumps - .5) + .25 * n.y;
                float plastered = smoothstep(.83, .87, dab) * (1. - smoothstep(.75, .95, 1. - n.y * n.y)) * (type > 2.5 ? .4 : 1.);
                plastered = max(plastered, smoothstep(.9, .93, dab) * (type > 2.5 ? .3 : .8));
                float snow = saturate(max(max(ledge, foot), max(sifted, plastered)));
                // A dab of snow on a face lies on a little ledge: lit as the ledge's top, not as the face it is on.
                float keyUp = dot(normalize(n + float3(0., 1.4, 0.)), Ld);
                float3 dabC = lerp(float3(.55, .68, .86), float3(1.022, .993, .931), smoothstep(-.2, .7, keyUp) * shadow);
                snowC = lerp(snowC, dabC, saturate(plastered - ledge));
                float3 color = lerp(rock, snowC, snow);
                return half4(srgb(saturate(color)), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            float4 vert(Attributes v) : SV_POSITION
            {
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, TransformObjectToWorldNormal(v.normalOS), _LightDirection));
                #if UNITY_REVERSED_Z
                c.z = min(c.z, UNITY_NEAR_CLIP_VALUE);
                #else
                c.z = max(c.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return c;
            }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            float4 vert(Attributes v) : SV_POSITION { return TransformObjectToHClip(v.positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
