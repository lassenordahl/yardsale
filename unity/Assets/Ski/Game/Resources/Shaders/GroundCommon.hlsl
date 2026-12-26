// Ski/Ground's shared code: its globals, vertex stage and helpers, for the lit pass and the shade bake.
#ifndef SKI_GROUND_COMMON
#define SKI_GROUND_COMMON
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

#define METRE 0.075
#define COVER_SCALE 0.08
#define BAKE_SIZE 2048.

// snowfield.mjs window (SnowfieldView)
float _FleckOff; // the web's per-pixel fleck: off on a phone, where upscaling turns it into diagonal lines (MobileTier)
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
// GroundShading.BakeShade: what never moves, worked out once over the core from above (contact, terrain
// shade, cover / COVER_SCALE), so the core reads one texel where it would take 33 taps and the cover spline.
// Frame = (x0, z0, 1 / size, on); clip = mountain -> bake clip.
TEXTURE2D(_GroundShadeBake); SAMPLER(sampler_GroundShadeBake);
float4 _GroundShadeFrame;
float4x4 _GroundShadeClip;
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
#include "RockPaint.hlsl"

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
    return lerp(snowColor, snowColor * float3(.3, .64, .98), dye * .36);
}

// ---- catwalks.mjs turnArcs ----
float4 catTurn(float2 q)
{
    float4 best = 0.;
    for (int k = 0; k < (int)_GroundArcCount; k++)
    {
        float4 A = _GroundArcA[k], B = _GroundArcB[k];
        float2 d = q - A.xy;
        float u = length(d) - A.z;
        // Only a band .15 either side of the arc can weigh in: skip the angle everywhere else.
        if (abs(u) >= .15) continue;
        float ang = atan2(A.w * (B.x * d.y - B.y * d.x), B.x * d.x + B.y * d.y);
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
// Painted with the crags' brush (RockPaint.hlsl; the web's was strata of noise, which repeated). The strokes are laid in
// plan and run down the fall of the ground, which draws them out on the steep. rockDx and rockDy are the plan's change
// a pixel in metres: set them before calling, outside any branch.
static float2 rockDx, rockDy;

// Playtest 15 ("I love your rock spires and I wish the rock underneath the mountain looked more like that: fragmented, low
// poly almost, but painted"): the ground's rock is broken into the same flat planes the crags are cut in. Blocks some 9 m
// across, each a lump of planes of about 3 m that fall away from its middle, so one side of a block takes the sun and the
// other does not. All of a plane shares its facing, its slant of brush and its own patch of strokes: nothing bends.
struct RockPlane { float2 at, tilt; float edge, seam; float4 hash; float zone; };

float2 rockSite(float2 id, float salt) { float4 h = rockHash(id + salt); return id + .5 + (h.xy - .5) * .82; }

// The middle of the block that q (in blocks) lies in, and its id.
float2 rockBlock(float2 q, out float2 id)
{
    float2 g = floor(q), best = g; float near = 9.; id = g;
    [unroll] for (int k = 0; k < 9; k++)
    {
        float2 c = g + float2(k % 3 - 1, k / 3 - 1), s = rockSite(c, 71.3);
        float d = dot(q - s, q - s);
        if (d < near) { near = d; best = s; id = c; }
    }
    return best;
}

RockPlane rockPlane(float2 m)
{
    const float plane = 3.1, block = 9.;
    RockPlane r;
    float2 q = m / plane, g = floor(q), first = 0., second = 0., firstId = 0.;
    float d1 = 99., d2 = 99.;
    [unroll] for (int k = 0; k < 9; k++)
    {
        float2 c = g + float2(k % 3 - 1, k / 3 - 1), s = rockSite(c, 0.);
        float d = dot(q - s, q - s);
        if (d < d1) { d2 = d1; second = first; d1 = d; first = s; firstId = c; }
        else if (d < d2) { d2 = d; second = s; }
    }
    r.at = first * plane;
    r.edge = plane * (d2 - d1) / (2. * max(.05, length(second - first))); // metres to the plane it meets
    float2 id, other, mid = rockBlock(first * plane / block, id);
    rockBlock(second * plane / block, other);
    r.seam = any(abs(id - other) > .5) ? 1. : 0.;
    r.hash = rockHash(firstId + 13.7);
    float4 b = rockHash(id + 5.1);
    // Out from the block's middle, with a lean of the block's own and a chip of the plane's.
    r.tilt = (first * plane / block - mid) * 1.35 + (b.xy - .5) * .7 + (r.hash.xy - .5) * .55;
    r.zone = b.z;
    return r;
}

float3 rockFace(float3 q, float3 face, float recess, float3 L, out float ledge)
{
    float2 m = q.xz / .075;
    float pixel = max(length(rockDx), length(rockDy));
    RockPlane r = rockPlane(m);
    // Far off a plane is less than a pixel or two: its tilt goes before it can shimmer.
    float near = 1. - smoothstep(.5, 1.6, pixel);
    float3 n = normalize(face + float3(r.tilt.x, 0., r.tilt.y) * near * (.55 + .45 * smoothstep(.95, .75, face.y)));
    // The crags' rocks, each block one of them, in the zones they come in.
    float zone = .5 + .3 * sin(.23 * q.x + .9 + cos(.19 * q.z)) + .2 * sin(.31 * q.z - .4 * q.x);
    RockColors c = rockColors(zone > .72 && r.zone < .7 ? 2. : r.zone < .55 ? 1. : 0.);
    // The brush runs down the plane, each at its own slant.
    float a = atan2(r.tilt.y, r.tilt.x) + (r.hash.z - .5) * 1.7;
    float seed = r.hash.w;
    float shadow = 1. - .55 * recess;
    float3 rock = paintRock(m - r.at + 40. * r.hash.zw, rockDx, rockDy, float2(cos(a), sin(a)), n, L, shadow, lerp(9., r.edge, near), seed, c);
    rock *= .93 + .14 * r.hash.w;
    // Between blocks, a dark open joint; between planes only an arris.
    // It opens and closes along its length, or the rock looks laid, like cobbles.
    float joint = r.seam * smoothstep(.38, .62, rockNoise(m * .21 + 9.)) * (1. - smoothstep(.02 + pixel * .4, .12 + pixel * .8, r.edge + .10 * (rockNoise(m * 1.3) - .5)));
    rock = lerp(rock, c.shade * float3(.62, .58, .64), .7 * joint * near);
    // Snow lies on a plane flat enough to hold it, to its ragged edge, as on the crags.
    float ragged = .20 * (rockNoise(m * 1.1) - .5) + .10 * (rockNoise(m * 4.3) - .5);
    ledge = near * smoothstep(0., .05, n.y + ragged - (.80 + .14 * r.hash.z) - .3 * joint);
    return rock;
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

// The shading that only depends on where the ground is: structure contact and terrain shadows.
void staticShade(float3 p, out float contact, out float terrainShade)
{
    float az, bz;
    float2 a = sunUv(_GroundLight, p, az);
    float2 b = sunUv(_GroundSun, p, bz);
    contact = 0.; terrainShade = 0.;
    bool inOcc = max(abs(a.x - .5), abs(a.y - .5)) <= .5;
    float reach = 1. - smoothstep(22., 29., max(abs(p.x), abs(p.z)));
    // A wider, overlapping kernel keeps terrain shadows from tracing the triangle edges of the mesh that cast them.
    [branch] if (inOcc || reach > 0.)
    [unroll] for (int ii = 0; ii < 4; ii++)
        [unroll] for (int jj = 0; jj < 4; jj++)
        {
            float2 d = (float2(ii, jj) - 1.5) / BAKE_SIZE;
            float dy = 150. * (az - SAMPLE_TEXTURE2D_LOD(_GroundOcc, sampler_GroundOcc, a + .7 * d, 0).r);
            contact += smoothstep(.001, .012, dy) * (1. - smoothstep(.49, .68, dy)) / 16.;
            terrainShade += smoothstep(.02, .1, 150. * (bz - SAMPLE_TEXTURE2D_LOD(_GroundRelief, sampler_GroundRelief, b + 1.6 * d, 0).r)) / 16.;
        }
    if (!inOcc) contact = 0.;
    terrainShade *= reach;
    float2 hq = (p.xz - _GroundHorizonFrame.x) / (_GroundHorizonFrame.y - _GroundHorizonFrame.x);
    float edgeFade = 1. - smoothstep(.45, .5, max(abs(hq.x - .5), abs(hq.y - .5)));
    terrainShade = max(terrainShade, SAMPLE_TEXTURE2D_LOD(_GroundHorizon, sampler_GroundHorizon, hq, 0).r * edgeFade);
}
#endif
