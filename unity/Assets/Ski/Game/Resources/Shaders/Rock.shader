// The crags (beyond the web game): faceted rock outcrops, painted per rock type from 3D noise in the mountain frame, in
// the trail-map manner: each facet a flat lit or shaded tone, brush streaks down the fall of the face, cool blue-grey
// shadows, snow caught on every ledge and banked round the foot. Kept in mountain units under a mirroring transform
// (MountainMesh), so the object-space position and normal are the web's frame and the sun is the ground's
// (Ld = normalize(.90, .81, -.44)). Colours are worked in sRGB like the ground and decoded to linear at the end.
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

            // Angular clasts of a breccia, in a skewed, warped frame so they never line up: (distance to the nearest
            // stone's edge measure, its id). About one cell in three holds no stone, so the matrix shows between.
            float2 clasts(float3 q)
            {
                q = float3(q.x + .37 * q.y + .21 * q.z, q.y - .29 * q.x + .17 * q.z, q.z + .33 * q.x - .24 * q.y);
                q += .45 * float3(noise3(q * .7), noise3(q * .7 + 5.2), noise3(q * .7 + 9.1));
                float3 i = floor(q);
                float best = 9., id = 0.;
                [unroll] for (int z = -1; z <= 1; z++)
                [unroll] for (int y = -1; y <= 1; y++)
                [unroll] for (int x = -1; x <= 1; x++)
                {
                    float3 c = i + float3(x, y, z);
                    float h = hash3(c);
                    if (frac(h * 53.7) < .3) continue;
                    float3 d = abs(c + float3(h, frac(h * 7.13), frac(h * 13.7)) - q);
                    float size = .25 + .55 * frac(h * 31.1) * frac(h * 17.3);
                    // A chunky, many-sided stone: the mean of a box and a diamond, scaled by its own size.
                    float dist = (.6 * max(max(d.x, d.y), d.z) + .4 * (d.x + d.y + d.z) * .5) / size;
                    if (dist < best) { best = dist; id = h; }
                }
                return float2(best, id);
            }

            float3 srgb(float3 c) { return c * (c * (c * .305306011 + .682171111) + .012522878); }

            half4 frag(Varyings i) : SV_Target
            {
                float3 p = i.p;
                float3 n = normalize(i.n);
                float type = i.attr.x, seed = i.attr.y, height = i.attr.z, facet = i.attr.w;
                float3 Ld = normalize(float3(.90, .81, -.44));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // Scene z is mirrored from the mountain's: the shadow map is in the scene, so it is read at the scene position.
                float shadow = lerp(.35, 1., sun.shadowAttenuation);
                float key = dot(n, Ld);
                // Trail-map lighting: a lit tone and a shade tone, the turn between them narrow, each facet its own value.
                float lit = smoothstep(-.05, .35, key) * shadow;
                float facetTone = (facet - .5) * .14;
                // Brush streaks down the face (along the fall of the facet), broad and fine.
                float3 q = p * 13.3; // about a metre a unit of q
                float3 down = normalize(float3(n.x, 0., n.z) + 1e-4);
                float across = dot(p.xz, float2(-down.z, down.x)) * 13.3;
                float streak = noise3(float3(across * .55, q.y * .12, seed * 9.)) - .5;
                float fine = noise3(float3(across * 3., q.y * .6, seed * 3.)) - .5;
                float blotch = noise3(q * .35 + seed * 5.) - .5;

                float3 litC, shadeC, ink;
                if (type < .5)
                {
                    // Breccia (Kirkwood's lahar rock): a warm grey-brown matrix packed with angular clasts of other rock.
                    float2 c = clasts(q * 1.3 + seed * 11.);
                    float clast = 1. - smoothstep(.62, .7, c.x + .08 * fine);
                    float3 stone = c.y < .3 ? float3(.55, .53, .50) : c.y < .55 ? float3(.50, .31, .25) : c.y < .8 ? float3(.68, .60, .48) : float3(.27, .25, .27);
                    litC = lerp(float3(.45, .38, .32), stone * 1.15, clast);
                    shadeC = lerp(float3(.19, .18, .23), stone * .45 + float3(.02, .04, .1), clast);
                    ink = float3(.20, .19, .24);
                }
                else if (type < 1.5)
                {
                    // Andesite: dark, fine-grained faces cut by near-vertical joints, with platy sheeting across them.
                    float joint = abs(frac(across * .55 + .6 * noise3(float3(across * .2, q.y * .15, seed))) - .5);
                    float crack = 1. - smoothstep(.0, .045, joint);
                    float sheet = 1. - smoothstep(.0, .06, abs(frac(q.y * .4 + .5 * blotch) - .5));
                    litC = float3(.48, .46, .46) - .1 * crack - .04 * sheet;
                    shadeC = float3(.20, .22, .30) - .06 * crack;
                    ink = float3(.13, .14, .19);
                }
                else if (type < 2.5)
                {
                    // Rusty bands: altered volcanic layers, ochre and rust and maroon, tilted and wavy.
                    float layer = q.y * .55 + .18 * p.x * 13.3 * .1 + 1.2 * noise3(q * .12 + seed) + .15 * streak;
                    float b = frac(layer);
                    float idx = floor(layer);
                    float pick = frac(sin(idx * 12.9898 + seed * 78.233) * 43758.5453);
                    float3 band = pick < .3 ? float3(.69, .36, .22) : pick < .55 ? float3(.78, .56, .32) : pick < .78 ? float3(.48, .27, .24) : float3(.55, .50, .48);
                    float edge = 1. - smoothstep(.0, .05, min(b, 1. - b));
                    litC = band - .08 * edge;
                    shadeC = band * float3(.45, .45, .55) + float3(.03, .05, .12);
                    ink = float3(.24, .14, .14);
                }
                else
                {
                    // Granite: pale, rounded, speckled with dark mica and spotted with lichen.
                    float speck = step(.82, hash3(floor(q * 6.))) * .22 - step(.9, hash3(floor(q * 5.) + 3.)) * .08;
                    float lichen = smoothstep(.62, .7, noise3(q * .7 + seed * 4.));
                    litC = float3(.80, .77, .71) - speck + lichen * float3(.1, .02, -.12);
                    shadeC = float3(.40, .44, .53) - .5 * speck;
                    ink = float3(.22, .24, .30);
                }
                // Kirkwood's rock is laid in lahar beds: ledges every couple of metres, as the trail maps paint them, the
                // top of each caught in warm light (or snow), a dark undercut beneath.
                float bed = q.y * .38 + 1.3 * noise3(q * .07 + seed * 7.) + .25 * noise3(q * .3) + .08 * streak;
                float f = frac(bed);
                float undercut = smoothstep(.72, .84, f) * (1. - smoothstep(.84, .87, f));
                float tread = smoothstep(.87, .91, f) * (1. - smoothstep(.97, 1., f));
                litC = lerp(litC, float3(.72, .62, .47), .22 * (1. - step(2.5, type)));
                float3 rock = lerp(shadeC, litC, lit);
                rock = lerp(rock, ink, .55 * undercut * (1. - step(2.5, type)));
                rock *= 1. + facetTone + .14 * streak + .03 * fine + .08 * blotch;
                // Facets that face down or into the hill read as the darkest ink.
                rock = lerp(rock, ink, .5 * smoothstep(.0, -.6, n.y) * (1. - lit));

                // Snow: on every ledge (upward facets, ragged at the edge), banked at the foot, lit warm or shaded blue.
                float3 snowLit = float3(1.0, .98, .94), snowShade = float3(.62, .74, .9);
                float3 snowC = lerp(snowShade, snowLit, smoothstep(-.2, .5, key) * shadow);
                float ledge = smoothstep(.62, .78, n.y + .22 * (noise3(q * 1.3 + seed) - .5) + .1 * streak);
                float foot = 1. - smoothstep(.02, .05 + .03 * noise3(q * .9), height);
                // Snow lies along the beds' treads across the faces, broken where the wind took it.
                float lined = tread * step(-.25, n.y) * smoothstep(.35, .55, noise3(float3(across * .4, bed * 3., seed))) * (1. - step(2.5, type));
                float snow = max(max(ledge, foot), lined);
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
