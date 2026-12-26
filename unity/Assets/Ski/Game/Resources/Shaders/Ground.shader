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
            #include "GroundCommon.hlsl"

            half4 frag(Varyings i, out float depth : TRENCH_DEPTH) : SV_Target
            {
                float3 p = i.p, n = i.n;
                float4 piste = i.piste;
                float cover = i.attr.x, frost = i.attr.y, hollow = i.attr.z;
                // How much of the cover is the vertex's own: all of it on the outcrops, none on the ground, between the two
                // over the superpipe's banks.
                float own = saturate(i.attr.w), coverOn = _GroundCoverOn * (1. - step(.99, own));

                float3 Ld = normalize(float3(.90, .81, -.44));
                float contact, terrainShade, coverBaked = -1.;
                float2 sq = (p.xz - _GroundShadeFrame.xy) * _GroundShadeFrame.z;
                [branch] if (_GroundShadeFrame.w > 0. && coverOn > .5 && own <= 0. && all(sq > 0.) && all(sq < 1.))
                {
                    float4 baked = SAMPLE_TEXTURE2D_LOD(_GroundShadeBake, sampler_GroundShadeBake, sq, 0);
                    contact = baked.r; terrainShade = baked.g; coverBaked = baked.b * COVER_SCALE;
                }
                else staticShade(p, contact, terrainShade);
                // The core's trees on the core; past its edge, the streamed tiles' (stream.mjs gives each tile its own).
                bool onCore = all(p.xz >= _GroundHorizonFrame.x) && all(p.xz <= _GroundHorizonFrame.y);
                float2 rq = (p.xz - _GroundRootFrame.xy) / _GroundRootFrame.z + .5;
                float2 wq = (p.xz - _GroundTileRootFrame.xy) / _GroundTileRootFrame.z + .5;
                float root = onCore ? SAMPLE_TEXTURE2D(_GroundRoots, sampler_GroundRoots, rq).r
                    : _GroundTileRootFrame.z > 0. && all(abs(wq - .5) < .5) ? SAMPLE_TEXTURE2D(_GroundTileRoots, sampler_GroundTileRoots, wq).r : 0.;
                float3 faceN = normalize(cross(ddx(p), ddy(p)));
                rockDx = ddx(p.xz) / .075; rockDy = ddy(p.xz) / .075;
                // Screen y runs the other way here, and the scene is mirrored: the face normal is the one that faces up.
                faceN *= sign(dot(faceN, n) + 1e-9);
                float3 N = normalize(n);
                float key = dot(N, Ld);
                float bright = smoothstep(-.36, .83, key) * (1. - .86 * terrainShade);
                float3 shade = lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * N.y);
                float3 base = lerp(shade, float3(1.022, .993, .931), bright);
                float3 rockN = N;
                float amount = 1.; // the web keeps its cone white at the top; the ridge there (SummitRidge) shows its rock
                float snowCover = coverOn > .5 ? (coverBaked >= 0. ? coverBaked : lerp(coverAt(p.xz), cover, own)) : cover;
                float rim = .012 * (noise2(p.xz * 23.) - .5) + .005 * (noise2(p.xz * 61.) - .5);
                // Snow clings to benches and slides off faces: steep ground sheds it first.
                float steep = 1. - smoothstep(.55, .9, N.y);
                // Ground a skier can stand on holds its snow: thin cover there is still snow, so bare rock is left to
                // faces, cliffs and outcrops and is not a flat patch to trip over.
                float c = snowCover + rim - .01 * steep + .03 * smoothstep(.6, .78, N.y);
                float bare = amount * (1. - smoothstep(.0075, .0105, c)); // a painted edge (the web's, .004 to .014, is a blur)
                // Snow has thickness. Its rounded lip, just outside the rock, is lit or shaded by the way it faces;
                // where the sun is behind it, it shades the band of rock just under it.
                float2 toSnow = groundGradient(c, p);
                float facing = dot(toSnow / max(1e-6, length(toSnow)), normalize(Ld.xz));
                float lip = amount * smoothstep(.01, .017, c) * (1. - smoothstep(.017, .034, c));
                float under = bare * smoothstep(.002, .011, c);
                float3 lipColor = lerp(min(base * 1.05, 1.03), base * float3(.78, .85, .97), .5 + .5 * facing);
                base = lerp(base, lipColor, lip * .85);
                [branch] if (bare > 0.)
                {
                    // Powder caught on the flatter tops of the rock itself.
                    float dusting = smoothstep(.8, .95, rockN.y + .15 * (noise2(p.xz * 21.) - .5)) * (1. - steep);
                    float ledge;
                    float3 rock = rockFace(p, rockN, hollow, Ld, ledge) * (1. - .3 * terrainShade);
                    float3 rocky = rock * (1. - .4 * under * clamp(facing + .25, 0., 1.));
                    rocky = lerp(rocky, base, max(dusting * .8, ledge));
                    base = lerp(base, rocky, bare * .96);
                }
                if (p.z < -30.56 && frost == 0.)
                {
                    float patchWeight = smoothstep(30.58, 31.23, -p.z) * smoothstep(-37.8, -36.85, p.z) * (1. - smoothstep(2.50, 3.35, abs(p.x - 4.5)));
                    float exposed = 1. - smoothstep(.001, .036, cover);
                    float ledges;
                    float3 cliff = rockFace(p, normalize(lerp(N, faceN, .5)), hollow, Ld, ledges);
                    float snowLight = smoothstep(-.52, .94, dot(N, Ld));
                    float3 powder = lerp(float3(.38, .56, .79), float3(.994, .981, .945), snowLight * (1. - .38 * hollow));
                    base = lerp(base, lerp(powder, cliff, exposed), patchWeight);
                }
                if (frost > 0.)
                {
                    float3 iceN = normalize(lerp(normalize(lerp(N, faceN, .44)), n, .83));
// Painted (RockPaint.hlsl); the web's strata of noise repeated all down the chute.
                    float3 ice = paintIce(p.xz / .075, rockDx, rockDy, normalize(N.xz + float2(.02, .012)), iceN, Ld, 1. - .6 * terrainShade);
                    base = lerp(base, ice, frost * (1. - smoothstep(.15, .67, iceN.y)));
                    base += frost * float3(.92, 1., 1.1) * (.06 - .30 * hollow);
                    root *= 1. - smoothstep(.01, .25, frost);
                }
                float fleck = (frac(52.982 * frac(dot(i.screen.xy / i.screen.w * _ScreenParams.xy, float2(.06711, .00584)))) - .5) * (1. - _FleckOff);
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
                    // Playtest 14: the marks are lighter than the web's: a line in the snow, not a dark one on it.
                    // But a carve's (packed and not churned) are two clean blue lines.
                    float carved = smoothstep(.45, .8, tPack) * (1. - smoothstep(.15, .5, tRough));
                    snowT = lerp(snowT, max(base, snowT), .45 * (1. - carved));
                    snowT = lerp(snowT, base * float3(.66, .79, .95), .7 * carved);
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
        // GroundShading.BakeShade: what only depends on where the ground is, drawn once from above into _GroundShadeBake.
        Pass
        {
            Name "ShadeBake"
            Tags { "LightMode" = "SkiShadeBake" }
            Cull Off
            ZTest Always
            ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex bakeVert
            #pragma fragment bakeFrag
            #include "GroundCommon.hlsl"
            Varyings bakeVert(Attributes v)
            {
                Varyings o = vert(v);
                o.positionCS = mul(_GroundShadeClip, float4(o.positionWS, 1.));
                return o;
            }
            half4 bakeFrag(Varyings i) : SV_Target
            {
                float contact, terrainShade;
                staticShade(i.p, contact, terrainShade);
                return half4(contact, terrainShade, coverAt(i.p.xz) / COVER_SCALE, 1.);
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
