// The ground: world.mjs build()'s ground ShaderMaterial, ported line for line (GLSL names kept: coverAt, rockFace,
// corduroy, catTurn, raceDye, groundGradient, ...). Everything is worked in the web's mountain frame (units, z as the
// web has it): p = (x, y, -z) · METRE of the scene position, n likewise. The web writes its colour straight to an sRGB
// canvas, so the finished colour is decoded to linear once, at the end.
//
// Vertex data (GroundMeshes): uv0 = (snow depth, glacier, shelter, own cover), uv1 = groom (across, along, pack, run id).
// "Own cover" is the web's coverOn = 0 (the outcrops): their per-vertex cover instead of the core's cover map.
// Bakes and windows are globals set by GroundShading (Game/World/GroundShading.cs) and SnowfieldView.
Shader "Ski/Ground"
{
    Properties { }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 4.5 // conservative depth (SV_DepthLessEqual): Metal and D3D11 have it
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            #define METRE 0.075
            #define COVER_SCALE 0.08
            #define BAKE_SIZE 2048.

            // snowfield.mjs window (SnowfieldView)
            TEXTURE2D(_TrackMap); SAMPLER(sampler_TrackMap);
            float4 _TrackFrame; // window centre x, z (mountain units), half-width, units per texel
            float4 _TrackInfo;  // texels across, metres per unit

            // world.mjs bake(): structures (occ, `light`) and ramps and outcrops (relief, `sun`), sun-camera depth maps
            TEXTURE2D(_GroundOcc); SAMPLER(sampler_GroundOcc);
            TEXTURE2D(_GroundRelief); SAMPLER(sampler_GroundRelief);
            float4x4 _GroundLight, _GroundSun;
            // horizonShadow over the core, horizonFrame = (axis[0], axis[n-1])
            TEXTURE2D(_GroundHorizon); SAMPLER(sampler_GroundHorizon);
            float4 _GroundHorizonFrame;
            // trees.mjs contacts (roots, rootFrame = centre x, z, size)
            TEXTURE2D(_GroundRoots); SAMPLER(sampler_GroundRoots);
            float4 _GroundRootFrame;
            // stream.mjs refreshContacts: the tiles' trees, here one window round the skier instead of one map a tile
            TEXTURE2D(_GroundTileRoots); SAMPLER(sampler_GroundTileRoots);
            float4 _GroundTileRootFrame;
            // race.mjs gateShadows (gateFrame = x0, z0, w, h)
            TEXTURE2D(_GroundGateShade); SAMPLER(sampler_GroundGateShade);
            float4 _GroundGateFrame;
            // berms.mjs bermTexture
            TEXTURE2D(_GroundBermMap); SAMPLER(sampler_GroundBermMap);
            float4 _GroundBermFrame, _GroundBermInfo;
            // powder.mjs bakePowder (powderFrame = min, min, 1 / span, one texel)
            TEXTURE2D(_GroundPowderMap); SAMPLER(sampler_GroundPowderMap);
            float4 _GroundPowderFrame;
            // core.mjs coverTexture over apronCover; coverSize; coverX/coverZ as axisMapping
            TEXTURE2D(_GroundCoverMap); SAMPLER(sampler_GroundCoverMap);
            float4 _GroundCoverSize, _GroundCoverX, _GroundCoverZ;
            float _GroundCoverOn;
            // core.mjs axisIndex: (vertex index, x, spacing) of each uniform stretch
            float4 _GroundAxis[8];
            float _GroundAxisCount;
            // catwalks.mjs turnArcs: (cx, cz, radius, turn), (ax, az, sweep)
            float4 _GroundArcA[16], _GroundArcB[16];
            float _GroundArcCount;
            // race.mjs racePaint: (end, first roll, second roll, run id), (swing, ladder, rhythm)
            float4 _GroundCourseA[2], _GroundCourseB[2];
            float _GroundCourseCount;
            // view.js: the skier (x, z, travel direction) for the uphill chevrons; riderTime (the names M8-lights also sets)
            float4 _SkiRider;
            float _SkiRiderTime;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 uv0 : TEXCOORD0; float4 uv1 : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 p : TEXCOORD0;
                float3 n : TEXCOORD1;
                float4 piste : TEXCOORD2;
                float4 attr : TEXCOORD3; // cover, frost, hollow, own cover
                float3 positionWS : TEXCOORD4;
                // gl_FragCoord for the fleck: SV_Position itself cannot be read alongside conservative depth on D3D.
                float4 screen : TEXCOORD5;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.screen = ComputeScreenPos(o.positionCS);
                float3 nW = TransformObjectToWorldNormal(v.normalOS, false);
                o.p = float3(o.positionWS.x, o.positionWS.y, -o.positionWS.z) * METRE;
                o.n = float3(nW.x, nW.y, -nW.z);
                o.piste = v.uv1;
                o.attr = float4(v.uv0.x, v.uv0.y, v.uv0.z, v.uv0.w);
                return o;
            }

            // A trench only ever moves the surface away from the camera, so the depth written is conservative: the
            // early depth test still runs (reversed Z: farther is smaller).
            #if UNITY_REVERSED_Z
            #define TRENCH_DEPTH SV_DepthLessEqual
            #else
            #define TRENCH_DEPTH SV_DepthGreaterEqual
            #endif

            // GLSL's mod (always toward -infinity), not HLSL's fmod.
            float glslMod(float x, float y) { return x - y * floor(x / y); }
            float hash(float2 a) { return frac(sin(dot(a, float2(37.51, 71.17))) * 4567.89); }
            float noise2(float2 v)
            {
                float2 i = floor(v), u = smoothstep(0., 1., frac(v));
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }

            // ---- race.mjs racePaint ----
            // One person with a hand sprayer: a stroke is a few tens of centimetres wide next to a .05 gate panel,
            // misted at its edges and speckled inside.
            float spray(float d, float width, float pixel, float2 grain)
            {
                float core = 1. - smoothstep(width * .35, width + pixel, d);
                float halo = .35 * (1. - smoothstep(width, width * 3. + pixel, d));
                float speck = .55 + .45 * noise2(grain * 900.) * noise2(grain * 260. + 3.);
                return max(core, halo) * speck;
            }
            float sprayLadder(float across, float along, float pixel, float seed, float W)
            {
                // Rungs are occasional: a few lazy sweeps between long rails.
                float P = 1.6 * W;
                float lod = smoothstep(.004, .012, pixel);
                float k0 = floor(along / P);
                float rungs = 0.;
                [unroll] for (int n = -1; n <= 1; n++)
                {
                    float k = k0 + float(n);
                    float a = hash(float2(k, seed)), b = hash(float2(seed, k + 3.1)), c = hash(float2(k + 7.7, seed * 1.3));
                    if (c < .35) continue;
                    float tilt = .35 * (a - .5);
                    float bow = .06 * W * (b - .5) * (across * across) / (W * W);
                    float centre = (k + .5 + .5 * (b - .5)) * P + tilt * across + bow;
                    // Each sweep starts and stops on the rails, often a touch past them.
                    float wobble = .006 * (noise2(float2(along * 5., (across < 0. ? -1. : 1.) + seed)) - .5);
                    float reach = W - wobble + .004 + .008 * a;
                    float ends = 1. - smoothstep(reach - .002, reach + .003, abs(across));
                    rungs = max(rungs, spray(abs(along - centre), .0045, pixel, float2(along, across + k)) * ends * (.5 + .4 * b));
                }
                float side = across < 0. ? -1. : 1.;
                float wobble = .006 * (noise2(float2(along * 5., side + seed)) - .5) + .002 * (noise2(float2(along * 31., side * 3.)) - .5);
                float rail = spray(abs(abs(across) - W + wobble), .0055, pixel, float2(along, across))
                    * (.55 + .45 * noise2(float2(along * 9., side * 5. + seed)));
                float near = max(rungs, rail);
                float far = (1. - smoothstep(.0, .02 + pixel, abs(abs(across) - W))) * .35;
                return lerp(near, far, lod);
            }
            float3 raceDye(float3 snowColor, float4 track)
            {
                float u = track.x, s = track.y;
                float pixel = max(fwidth(u), fwidth(s));
                float3 course = -1.;
                float swing = 0., ladder = 0., rhythm = 0.;
                for (int c = 0; c < (int)_GroundCourseCount; c++)
                    if (abs(track.w - _GroundCourseA[c].w) < .01)
                    {
                        course = _GroundCourseA[c].xyz; swing = _GroundCourseB[c].x; ladder = _GroundCourseB[c].y; rhythm = _GroundCourseB[c].z;
                    }
                if (course.x < 0. || track.z < .3 || abs(u) > swing + ladder + .08) return snowColor;
                float phase = (s - 1.24) * rhythm;
                float grain = noise2(track.xy * 480.);
                float drift = .003 * (noise2(track.xy * 36.) - .5) + .002 * (grain - .5);
                float du = u + swing * cos(phase) + drift;
                float slope = swing * rhythm * sin(phase);
                float norm = sqrt(1. + slope * slope);
                float line_ = sprayLadder(du / norm, s + slope * du / norm, pixel, track.w * 13. + 1., ladder);
                float edge = 1. - smoothstep(swing + ladder - .05, swing + ladder + .03, abs(u));
                float crest = 0.;
                [unroll] for (int i = 0; i < 2; i++)
                {
                    float cr = i == 0 ? course.y : course.z;
                    if (cr < 0.) continue;
                    crest = max(crest, sprayLadder(s - cr + .12 * u * u + drift, u, pixel, float(i) * 5. + track.w * 3. + 2., .3 * ladder) * edge);
                }
                float fade = smoothstep(.75, 1.12, s) * (1. - smoothstep(course.x + .08, course.x + .61, s));
                float dye = max(line_, crest) * fade * smoothstep(.3, .85, track.z) * (.72 + .28 * grain);
                return lerp(snowColor, snowColor * float3(.3, .64, .98), dye * .55);
            }

            // ---- catwalks.mjs turnArcs ----
            float4 catTurn(float2 q)
            {
                float4 best = 0.;
                for (int k = 0; k < (int)_GroundArcCount; k++)
                {
                    float4 A = _GroundArcA[k], B = _GroundArcB[k];
                    float2 d = q - A.xy;
                    float ang = atan2(A.w * (B.x * d.y - B.y * d.x), B.x * d.x + B.y * d.y);
                    float u = length(d) - A.z;
                    float w = (1. - smoothstep(.11, .15, abs(u))) * smoothstep(-.02, .3 * B.z, ang) * (1. - smoothstep(.7 * B.z, B.z + .02, ang));
                    if (w > best.z) best = float4(u, ang * A.z, w, 0.);
                }
                return best;
            }

            // ---- core.mjs axisIndex ----
            float coreIndex(float x)
            {
                int count = (int)_GroundAxisCount;
                for (int k = 1; k < count; k++)
                    if (x < _GroundAxis[k].y) return _GroundAxis[k - 1].x + (x - _GroundAxis[k - 1].y) / _GroundAxis[k - 1].z;
                float4 last = _GroundAxis[max(count - 1, 0)];
                return last.x + (x - last.y) / last.z;
            }

            float4 bspline(float t) { float u = 1. - t; return float4(u * u * u, 4. - 6. * t * t + 3. * t * t * t, 1. + 3. * t + 3. * t * t - 3. * t * t * t, t * t * t) / 6.; }
            // Snow cover resampled as a smooth B-spline surface over the grid vertices, its lookup warped by noise, so
            // the rock edge curves naturally instead of following triangles or grid rows.
            float coverAt(float2 q)
            {
                q += .07 * float2(noise2(q * 7.3) - .5, noise2(q * 7.3 + 17.) - .5) + .025 * float2(noise2(q * 23.) - .5, noise2(q * 23. + 5.) - .5);
                float ix = _GroundCoverX.x > .5 ? coreIndex(q.x) - _GroundCoverX.y : (q.x - _GroundCoverX.z) / _GroundCoverX.w;
                float iz = _GroundCoverZ.x > .5 ? coreIndex(q.y) - _GroundCoverZ.y : (q.y - _GroundCoverZ.z) / _GroundCoverZ.w;
                float2 i = floor(float2(ix, iz)), t = float2(ix, iz) - i;
                float4 wx = bspline(t.x), wz = bspline(t.y);
                float v = 0.;
                [unroll] for (int a = 0; a < 4; a++)
                    [unroll] for (int b = 0; b < 4; b++)
                    {
                        float2 c = clamp(i + float2(float(a) - 1., float(b) - 1.), 0., _GroundCoverSize.xy - 1.);
                        v += wx[a] * wz[b] * SAMPLE_TEXTURE2D_LOD(_GroundCoverMap, sampler_GroundCoverMap, (c + .5) / _GroundCoverSize.xy, 0).r;
                    }
                return max(v, 0.) * COVER_SCALE;
            }

            // Gradient of a varying across the ground plane, from screen derivatives.
            float2 groundGradient(float f, float3 p)
            {
                float2 a = ddx(p.xz), b = ddy(p.xz);
                float fx = ddx(f), fy = ddy(f), det = a.x * b.y - a.y * b.x;
                if (abs(det) < 1e-14) return 0.;
                return float2(b.y * fx - a.y * fy, a.x * fy - b.x * fx) / det;
            }

            // Bedding, joints and veins in world space, shared by every bare face.
            float3 rockFace(float3 q, float3 face, float recess, float3 L)
            {
                float along = q.x + .64 * q.z;
                float layer = q.y + .24 * q.x - .22 * q.z + .024 * sin(8. * along) + .009 * sin(21. * along);
                float joint = along + .27 * layer + .025 * sin(17. * layer + along);
                float grain = noise2(float2(along * 159., layer * 84.));
                float plates = noise2(float2(joint * 5., layer * 10. + .24 * grain));
                float sheets = noise2(float2(along * 9., layer * 61. + 1.3 * grain));
                float split = noise2(float2(joint * 12. + .19 * sheets, layer * 2.));
                float fault = smoothstep(.67, .88, split + .09 * (plates - .5));
                float vein = smoothstep(.74, .92, noise2(float2(4. * along, layer * 24. + .25 * grain)));
                float sunlit = clamp(.12 + .72 * dot(face, L) - .63 * recess + .34 * (plates - .5), 0., 1.);
                float3 cliff = lerp(float3(.17, .235, .335), float3(.62, .579, .528), sunlit);
                cliff += .12 * (plates - .5) + .09 * (sheets - .5) + .05 * (grain - .5) - .11 * fault - .075 * vein;
                // Strata smear across flatter slabs; there, read blocks and cracks in plan.
                float cell = noise2(q.xz * 26.), chip = noise2(q.xz * 64. + 3.), pits = noise2(q.xz * 230.);
                float crack = 1. - smoothstep(0., .07, abs(noise2(q.xz * 38. + 1.4 * cell) - .5));
                float hair = 1. - smoothstep(0., .05, abs(noise2(q.xz * 96. - chip) - .5));
                float lit = clamp(.15 + .72 * dot(face, L) - .63 * recess + .3 * (cell - .5), 0., 1.);
                float3 slab = lerp(float3(.19, .25, .35), float3(.61, .585, .55), lit)
                    + .1 * (cell - .5) + .07 * (chip - .5) + .06 * (pits - .5) - .13 * crack - .07 * hair;
                return lerp(slab, cliff, 1. - smoothstep(.5, .85, face.y));
            }

            // Tiller corduroy: lane tone and overlap seams carry at map scale, the ribs themselves resolve up close
            // with a lit and a shaded face.
            float corduroy(float u, float s, float laneW, float id, float footprint, float lat, float wobble)
            {
                float pass_ = u / laneW + .023 * wobble * sin(4. * s);
                float seam = 1. - smoothstep(.012, .048 + footprint * 4., abs(frac(pass_ + .5) - .5));
                float lane = (hash(float2(floor(pass_), floor(id + .5))) - .5) * .03;
                float far = 1. - smoothstep(.015, .078, footprint);
                float P = .016, r = frac(u / P);
                float resolve = 1. - smoothstep(P * .18, P * .5, footprint);
                float side = (lat < 0. ? -1. : 1.) * max(abs(lat), .45);
                float rib = -.052 * cos(6.2831853 * r) * side + .014 * sin(6.2831853 * r);
                return (lane - .045 * seam) * far + rib * resolve;
            }

            float2 sunUv(float4x4 m, float3 p, out float z)
            {
                float3 c = mul(m, float4(p, 1.)).xyz * .5 + .5;
                z = c.z;
                return c.xy;
            }

            half4 frag(Varyings i, out float depth : TRENCH_DEPTH) : SV_Target
            {
                float3 p = i.p, n = i.n;
                float4 piste = i.piste;
                float cover = i.attr.x, frost = i.attr.y, hollow = i.attr.z;
                float coverOn = _GroundCoverOn * (1. - step(.5, i.attr.w));

                float3 Ld = normalize(float3(.90, .81, -.44));
                float az, bz;
                float2 a = sunUv(_GroundLight, p, az);
                float2 b = sunUv(_GroundSun, p, bz);
                float contact = 0., terrainShade = 0.;
                // A wider, overlapping kernel keeps terrain shadows from tracing the triangle edges of the mesh that cast them.
                [unroll] for (int ii = 0; ii < 4; ii++)
                    [unroll] for (int jj = 0; jj < 4; jj++)
                    {
                        float2 d = (float2(ii, jj) - 1.5) / BAKE_SIZE;
                        float dy = 150. * (az - SAMPLE_TEXTURE2D_LOD(_GroundOcc, sampler_GroundOcc, a + .7 * d, 0).r);
                        contact += smoothstep(.001, .012, dy) * (1. - smoothstep(.49, .68, dy)) / 16.;
                        terrainShade += smoothstep(.02, .1, 150. * (bz - SAMPLE_TEXTURE2D_LOD(_GroundRelief, sampler_GroundRelief, b + 1.6 * d, 0).r)) / 16.;
                    }
                if (max(abs(a.x - .5), abs(a.y - .5)) > .5) contact = 0.;
                terrainShade *= 1. - smoothstep(22., 29., max(abs(p.x), abs(p.z)));
                float2 hq = (p.xz - _GroundHorizonFrame.x) / (_GroundHorizonFrame.y - _GroundHorizonFrame.x);
                float edgeFade = 1. - smoothstep(.45, .5, max(abs(hq.x - .5), abs(hq.y - .5)));
                terrainShade = max(terrainShade, SAMPLE_TEXTURE2D(_GroundHorizon, sampler_GroundHorizon, hq).r * edgeFade);
                // The core's trees on the core; past its edge, the streamed tiles' (stream.mjs gives each tile its own).
                bool onCore = all(p.xz >= _GroundHorizonFrame.x) && all(p.xz <= _GroundHorizonFrame.y);
                float2 rq = (p.xz - _GroundRootFrame.xy) / _GroundRootFrame.z + .5;
                float2 wq = (p.xz - _GroundTileRootFrame.xy) / _GroundTileRootFrame.z + .5;
                float root = onCore ? SAMPLE_TEXTURE2D(_GroundRoots, sampler_GroundRoots, rq).r
                    : _GroundTileRootFrame.z > 0. && all(abs(wq - .5) < .5) ? SAMPLE_TEXTURE2D(_GroundTileRoots, sampler_GroundTileRoots, wq).r : 0.;
                float3 faceN = normalize(cross(ddx(p), ddy(p)));
                // Screen y runs the other way here, and the scene is mirrored: the face normal is the one that faces up.
                faceN *= sign(dot(faceN, n) + 1e-9);
                float3 N = normalize(n);
                float key = dot(N, Ld);
                float bright = smoothstep(-.36, .83, key) * (1. - .86 * terrainShade);
                float3 shade = lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * N.y);
                float3 base = lerp(shade, float3(1.022, .993, .931), bright);
                float3 rockN = N;
                float3 rock = rockFace(p, rockN, hollow, Ld) * (1. - .3 * terrainShade);
                float amount = smoothstep(1.0819, 2.6819, length(p.xz));
                float snowCover = coverOn > .5 ? coverAt(p.xz) : cover;
                float rim = .012 * (noise2(p.xz * 23.) - .5) + .003 * (noise2(p.xz * 61.) - .5);
                // Snow clings to benches and slides off faces: steep ground sheds it first.
                float steep = 1. - smoothstep(.55, .9, N.y);
                // Ground a skier can stand on holds its snow: thin cover there is still snow, so bare rock is left to
                // faces, cliffs and outcrops and is not a flat patch to trip over.
                float c = snowCover + rim - .01 * steep + .03 * smoothstep(.6, .78, N.y);
                float bare = amount * (1. - smoothstep(.004, .014, c));
                // Powder caught on the flatter tops of the rock itself.
                float dusting = smoothstep(.8, .95, rockN.y + .15 * (noise2(p.xz * 21.) - .5)) * (1. - steep);
                // Snow has thickness. Its rounded lip, just outside the rock, is lit or shaded by the way it faces;
                // where the sun is behind it, it shades the band of rock just under it.
                float2 toSnow = groundGradient(c, p);
                float facing = dot(toSnow / max(1e-6, length(toSnow)), normalize(Ld.xz));
                float lip = amount * smoothstep(.01, .017, c) * (1. - smoothstep(.017, .034, c));
                float under = bare * smoothstep(.002, .011, c);
                float3 lipColor = lerp(min(base * 1.05, 1.03), base * float3(.78, .85, .97), .5 + .5 * facing);
                base = lerp(base, lipColor, lip * .85);
                float3 rocky = rock * (1. - .4 * under * clamp(facing + .25, 0., 1.));
                rocky = lerp(rocky, base, dusting * .8);
                base = lerp(base, rocky, bare * .96);
                if (p.z < -30.56 && frost == 0.)
                {
                    float patchWeight = smoothstep(30.58, 31.23, -p.z) * smoothstep(-37.8, -36.85, p.z) * (1. - smoothstep(2.50, 3.35, abs(p.x - 4.5)));
                    float exposed = 1. - smoothstep(.001, .036, cover);
                    float3 cliff = rockFace(p, normalize(lerp(N, faceN, .5)), hollow, Ld);
                    float snowLight = smoothstep(-.52, .94, dot(N, Ld));
                    float3 powder = lerp(float3(.38, .56, .79), float3(.994, .981, .945), snowLight * (1. - .38 * hollow));
                    base = lerp(base, lerp(powder, cliff, exposed), patchWeight);
                }
                if (frost > 0.)
                {
                    float layer = p.y - .36 * p.x + .016 * sin(9. * p.z) + .009 * sin(p.y * 24. + p.x * 6.);
                    float along = p.z * .42 - p.x * .91;
                    float grain = noise2(float2(along * 282., layer * 62.));
                    float sheets = noise2(float2(along * 7., layer * 115. + 1.6 * grain));
                    float strata = .058 * (sheets - .5) + .036 * (grain - .5) - .092 * smoothstep(.74, .98, noise2(float2(along * 4., layer * 29. + .22 * grain)));
                    float3 iceN = normalize(lerp(normalize(lerp(N, faceN, .44)), n, .83));
                    float3 ice = lerp(float3(.30, .43, .60), float3(.85, .91, .96), .47 + .20 * iceN.y + .33 * key + .16 * bright);
                    base = lerp(base, ice + strata, frost * (1. - smoothstep(.15, .67, iceN.y)));
                    base += frost * float3(.92, 1., 1.1) * (.187 - .435 * hollow);
                    root *= 1. - smoothstep(.01, .25, frost);
                }
                float fleck = frac(52.982 * frac(dot(i.screen.xy / i.screen.w * _ScreenParams.xy, float2(.06711, .00584)))) - .5;
                // Triangles that straddle two grooming frames interpolate nonsense coordinates; leave them plain packed
                // snow under the turning passes.
                float clean = (1. - smoothstep(.06, .2, fwidth(piste.y))) * (1. - smoothstep(.02, .12, abs(piste.w - floor(piste.w + .5))));
                float4 turn = catTurn(p.xz);
                float managed = max(smoothstep(.02, .96, piste.z + .18 * (noise2(p.xz * 31.) - .5) * (1. - piste.z) * piste.z * 4.), turn.z);
                root *= 1. - smoothstep(.0, .23, max(piste.z, turn.z));
                // How deep the loose snow lies (powder.mjs). Deep snow is smooth, bright and pillowed, lit on the sun
                // side of each drift; thin snow is duller and wind-rippled. Groomed runs, rock and ice are left alone.
                if (_GroundPowderFrame.z > 0.)
                {
                    float2 pq = (p.xz - _GroundPowderFrame.xy) * _GroundPowderFrame.z;
                    float pe = _GroundPowderFrame.w;
                    float deep = SAMPLE_TEXTURE2D(_GroundPowderMap, sampler_GroundPowderMap, pq).r;
                    float2 pg = float2(SAMPLE_TEXTURE2D(_GroundPowderMap, sampler_GroundPowderMap, pq + float2(pe, 0.)).r - SAMPLE_TEXTURE2D(_GroundPowderMap, sampler_GroundPowderMap, pq - float2(pe, 0.)).r,
                                       SAMPLE_TEXTURE2D(_GroundPowderMap, sampler_GroundPowderMap, pq + float2(0., pe)).r - SAMPLE_TEXTURE2D(_GroundPowderMap, sampler_GroundPowderMap, pq - float2(0., pe)).r);
                    float open = (1. - bare) * (1. - managed) * (1. - smoothstep(0., .3, frost)) * step(abs(pq.x - .5), .5) * step(abs(pq.y - .5), .5);
                    float soft = smoothstep(.28, .78, deep);
                    float pillow = clamp(-dot(pg, normalize(Ld.xz)) * 5., -1., 1.);
                    float2 wind = float2(dot(p.xz, float2(.8, .6)), dot(p.xz, float2(-.6, .8)));
                    float near = 1. - smoothstep(.25, 1., length(fwidth(p.xz)) * 30.);
                    float ripple = (noise2(float2(wind.x * 30. + 2. * noise2(wind * 3.), wind.y * 5.)) - .5) * near;
                    base = lerp(base, base * float3(.94, .96, .99) + .04 * ripple, open * (1. - soft) * .7);
                    base = lerp(base, min(base * 1.03 + .012, float3(1.045, 1.03, 1.01)), open * soft);
                    base += open * (.35 + .65 * soft) * pillow * float3(.075, .07, .055);
                    fleck *= 1. - .8 * open * soft;
                }
                // The snow the skier has moved (snowfield.mjs): the surface's offset in metres, how packed and how disturbed it is.
                float th = 0., tPack = 0., tRough = 0.;
                float2 tSlope = 0.;
                float tw = 1. - smoothstep(_TrackFrame.z - .6, _TrackFrame.z - .1, max(abs(p.x - _TrackFrame.x), abs(p.z - _TrackFrame.y)));
                if (tw > 0.)
                {
                    float2 tq = p.xz / (_TrackFrame.w * _TrackInfo.x);
                    float te = 1. / _TrackInfo.x, tk = .6 * 255. / 127.;
                    float4 tc = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq);
                    float hE = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq + float2(te, 0.)).r, hW = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq - float2(te, 0.)).r;
                    float hS = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq + float2(0., te)).r, hN = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq - float2(0., te)).r;
                    // Past a few texels to the pixel the walls of a track alias; let them fade to tone alone.
                    float fine = 1. - smoothstep(1.5, 6., length(fwidth(p.xz)) / _TrackFrame.w);
                    th = (tc.r - 128. / 255.) * tk * tw;
                    tSlope = float2(hE - hW, hS - hN) * tk / (2. * _TrackFrame.w * _TrackInfo.y) * tw * fine;
                    tPack = tc.g * tw; tRough = tc.b * tw;
                }
                // The snowcat's windrow along each run (berms.mjs) is snow that has been moved, like a ski's pile: its
                // slope joins the track's, so the one piece of code lights both and it stays part of the snow.
                float bermH = 0.;
                if (_GroundBermFrame.z > 0.)
                {
                    float2 bq = (p.xz - _GroundBermFrame.xy) * _GroundBermFrame.zw;
                    if (bq.x > 0. && bq.y > 0. && bq.x < 1. && bq.y < 1.)
                    {
                        float2 be = 1.5 * _GroundBermInfo.xy;
                        bermH = SAMPLE_TEXTURE2D(_GroundBermMap, sampler_GroundBermMap, bq).r * _GroundBermInfo.z;
                        tSlope += 1.7 * float2(SAMPLE_TEXTURE2D(_GroundBermMap, sampler_GroundBermMap, bq + float2(be.x, 0.)).r - SAMPLE_TEXTURE2D(_GroundBermMap, sampler_GroundBermMap, bq - float2(be.x, 0.)).r,
                            SAMPLE_TEXTURE2D(_GroundBermMap, sampler_GroundBermMap, bq + float2(0., be.y)).r - SAMPLE_TEXTURE2D(_GroundBermMap, sampler_GroundBermMap, bq - float2(0., be.y)).r) * _GroundBermInfo.z / (3. * _GroundBermInfo.w);
                    }
                }
                bool moguls = abs(piste.w - 2.) < .25 && turn.z == 0.;
                if (managed > 0. && !moguls)
                {
                    float walk = abs(piste.w - 3.) < .25 ? 1. : 0.;
                    float2 g = groundGradient(piste.x, p);
                    float lat = dot(g, Ld.xz) / max(1e-6, length(g));
                    float marks = clean * corduroy(piste.x, piste.y, lerp(.162, .13, walk), piste.w, fwidth(piste.x), lat, 1. - walk);
                    if (turn.z > 0.)
                    {
                        float2 gt = groundGradient(turn.x, p);
                        float latT = dot(gt, Ld.xz) / max(1e-6, length(gt));
                        marks = lerp(marks, corduroy(turn.x, turn.y, .13, 7., fwidth(turn.x), latT, 0.), turn.z);
                    }
                    float3 compact = lerp(lerp(shade, float3(.80, .86, .94), .4), float3(.965, .978, .99), bright) + marks;
                    base = lerp(base, compact, managed);
                    fleck *= 1. - .7 * managed;
                }
                float touched = clamp(max(max(max(tRough, tPack), abs(th) * 14.), smoothstep(0., .005, bermH)), 0., 1.) * (1. - bare);
                if (touched > .004)
                {
                    float tl = length(tSlope);
                    if (tl > 3.) tSlope *= 3. / tl;
                    float3 Nt = normalize(float3(N.x - tSlope.x, N.y, N.z - tSlope.y));
                    float lit = smoothstep(-.36, .83, dot(Nt, Ld)) * (1. - .86 * terrainShade);
                    float3 snowT = lerp(lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * Nt.y), float3(1.022, .993, .931), lit);
                    // Packed snow is a little bluer and duller; the floor of a deep trench sees less sky.
                    float sunk = smoothstep(0., .3, -th);
                    snowT = lerp(snowT, snowT * float3(.79, .865, .97), min(1., .42 * tPack + .45 * sunk));
                    // Thrown snow sits bright and loose on top.
                    snowT += .035 * smoothstep(0., .1, th) + .02 * smoothstep(.012, .03, bermH);
                    base = lerp(base, snowT, touched);
                    fleck *= 1. - .6 * tPack;
                }
                base = raceDye(base, piste);
                // Where the snow ahead of the skier climbs the way they are going, faint chevrons point up it: a
                // counter-slope, the face of a roller, a bank to jump off. They sit still on the snow and a slow pulse
                // runs up them. rider = (x, z, travel direction); all zero when nobody is skiing.
                float4 rider = _SkiRider;
                if (rider.z != 0. || rider.w != 0.)
                {
                    float2 rel = p.xz - rider.xy, up = -N.xz / max(.25, N.y);
                    float climb = dot(up, rider.zw), dist = length(rel);
                    float show = smoothstep(.1, .3, climb) * smoothstep(-.2, .25, dot(rel, rider.zw)) * smoothstep(.12, .3, dist) * (1. - smoothstep(2.8, 5., dist)) * (1. - bare);
                    if (show > .01)
                    {
                        float2 g = normalize(up + 1e-5), q = p.xz / .17, f = frac(q) - .5;
                        // Offset alternate rows so the marks do not line up into a grid.
                        f.x = frac(q.x + .5 * glslMod(floor(q.y), 2.)) - .5;
                        float along = dot(f, g), across = dot(f, float2(g.y, -g.x));
                        float arm = abs(along - (.17 - abs(across) * .95));
                        float mark = (1. - smoothstep(.05, .095, arm)) * (1. - smoothstep(.26, .32, abs(across)));
                        float pulse = .7 + .3 * sin(6.2831853 * (dot(p.xz, g) / .9 - _SkiRiderTime * .9));
                        base = lerp(base, float3(.16, .4, .95), .62 * show * mark * pulse);
                    }
                }
                float2 gq = (p.xz - _GroundGateFrame.xy) / max(_GroundGateFrame.zw, 1e-6);
                float gate = _GroundGateFrame.z > 0. && gq.x > 0. && gq.y > 0. && gq.x < 1. && gq.y < 1. ? SAMPLE_TEXTURE2D(_GroundGateShade, sampler_GroundGateShade, gq).r : 0.;
                float sh = max(max(root, contact * .82), gate * .9);
                // Departure: skier-shadow.mjs is not ported yet, so near the skier Unity's sun shadow map stands in for
                // it, read as a contact shadow (the baked maps above carry everything that stands still).
                if (rider.z != 0. || rider.w != 0.)
                {
                    float near = 1. - smoothstep(.6, 1., length(p.xz - rider.xy));
                    if (near > 0.)
                    {
                        float caster = 1. - MainLightRealtimeShadow(TransformWorldToShadowCoord(i.positionWS));
                        sh = max(sh, caster * near * .82);
                    }
                }
                float3 col = lerp(base, float3(.235, .38, .605), sh * (.55 + .38 * bright) * (1. + .44 * fleck)) + fleck * .031;

                // A trench lowers the surface, so what sits in it is seen in it. A pile is only shaded: letting it raise
                // the surface hid the skier's legs in turns.
                float4 cs = TransformWorldToHClip(i.positionWS + float3(0, min(th, 0) * (th < -.003), 0));
                depth = cs.z / cs.w;
                // The web writes these straight to an sRGB canvas: decode them to the linear colour here.
                return half4(SRGBToLinear(max(col, 0.)), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/UnlitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            ENDHLSL
        }
    }
}
