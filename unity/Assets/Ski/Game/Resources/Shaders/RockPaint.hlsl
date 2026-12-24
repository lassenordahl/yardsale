#ifndef SKI_ROCK_PAINT
#define SKI_ROCK_PAINT
// How rock is painted (playtest 3: "they're like these repeating textures"). As a painter works a boulder: a flat colour
// for each plane, wide strokes over it, shorter ones in the gaps, dabs, then pale flecks. Every stroke is one pull of a
// real brush (Textures/RockStrokes, tools/assets/rock_strokes.py) laid on a jittered grid with its own place, turn,
// length, colour and facing: it is lit by the way it faces, so a stroke turned to the sun is bright beside one that is
// not. Nothing tiles. Four samples a pass; a pass finer than the pixel is left out.
TEXTURE2D(_RockStrokes); SAMPLER(sampler_RockStrokes);

float _RockPlain; // 1 leaves the strokes out (-ski-rock-plain), to time what they cost

struct RockColors { float3 lit, shade, cool, warm; };

float4 rockHash(float2 p)
{
    float4 q = frac(float4(p.xyxy) * float4(.1031, .1030, .0973, .1099));
    q += dot(q, q.wzxy + 33.33);
    return frac((q.xxyz + q.yzzw) * q.zywx);
}

float rockNoise(float2 v)
{
    float2 i = floor(v), f = frac(v);
    f = f * f * (3. - 2. * f);
    return lerp(lerp(rockHash(i).x, rockHash(i + float2(1, 0)).x, f.x), lerp(rockHash(i + float2(0, 1)).x, rockHash(i + float2(1, 1)).x, f.x), f.y);
}

RockColors rockColors(float type)
{
    RockColors c;
    // Shade is a slate a painter can still see into, never black: rock on snow is lit from all round.
    if (type < .5) { c.lit = float3(.84, .75, .64); c.shade = float3(.41, .42, .53); c.cool = float3(.50, .60, .74); c.warm = float3(.70, .51, .39); }       // breccia: warm
    else if (type < 1.5) { c.lit = float3(.84, .82, .78); c.shade = float3(.39, .46, .59); c.cool = float3(.50, .64, .78); c.warm = float3(.70, .63, .54); } // andesite: blue-grey
    else if (type < 2.5) { c.lit = float3(.91, .75, .55); c.shade = float3(.52, .41, .49); c.cool = float3(.57, .53, .69); c.warm = float3(.80, .48, .33); } // rusty beds
    else { c.lit = float3(.95, .92, .85); c.shade = float3(.51, .58, .71); c.cool = float3(.63, .74, .85); c.warm = float3(.83, .74, .61); }                // granite: pale
    return c;
}

// One pass of strokes over col. q: metres on the surface; dir: the way they run; cell: how far apart (metres); size:
// half a stroke's length and width, in cells (length at most .8); turn: how far one strays from dir (radians);
// tilt: how differently each faces; tint: how strongly it takes the cool or the warm.
void rockPass(inout float3 col, float2 q, float2 qx, float2 qy, float2 dir, float cell, float2 size, float density, float turn, float tilt,
    float tint, float seed, float3 n, float3 L, float shadow, RockColors c)
{
    float fade = 1. - smoothstep(.12, .45, max(length(qx), length(qy)) / cell);
    [branch] if (fade > .01)
    {
        float2 g = q / cell, first = floor(g - .5);
        [unroll] for (int k = 0; k < 4; k++)
        {
            float2 id = first + float2(k & 1, k >> 1);
            float4 r = rockHash(id * 1.37 + 19.1 + seed * 23.3);
            [branch] if (r.w > density) continue;
            float4 h = rockHash(id + seed * 61.7);
            float a = (h.x - .5) * 2. * turn, ca = cos(a), sa = sin(a);
            float2 d = float2(dir.x * ca - dir.y * sa, dir.x * sa + dir.y * ca), e = float2(-d.y, d.x);
            float2 at = g - (id + .5 + (h.yz - .5) * .4), half_ = size * (.72 + .28 * r.x);
            float2 l = float2(dot(at, d), dot(at, e)) / half_;
            // Two thirds of these are strokes that do not reach this pixel: nothing is read or mixed for them.
            [branch] if (max(abs(l.x), abs(l.y)) >= 1.) continue;
            float2 scale = .5 / half_ / float2(4., 2.) / cell;
            float pick = floor(h.w * 8.);
            float2 uv = (saturate(l * .5 + .5) + float2(pick - 4. * floor(pick / 4.), floor(pick / 4.))) / float2(4., 2.);
            float2 paint = SAMPLE_TEXTURE2D_GRAD(_RockStrokes, sampler_RockStrokes, uv, float2(dot(qx, d), dot(qx, e)) * scale, float2(dot(qy, d), dot(qy, e)) * scale).rg;
            float key = dot(normalize(n + (r.yzw - .5) * tilt), L);
            float light = saturate(smoothstep(-.15, .62, key) * shadow + (r.z - .42) * .34);
            float3 ink = lerp(c.shade, c.lit, light);
            float hue = frac(h.w * 7.31 + r.x);
            ink = lerp(ink, c.cool * (.78 + .36 * light), tint * step(hue, .26));
            ink = lerp(ink, c.warm * (.72 + .42 * light), tint * step(.26, hue) * step(hue, .46));
            ink = lerp(ink, min(c.lit * 1.14 + .03, 1.), step(.9, hue) * light);
            ink *= .84 + .32 * paint.y;
            col = lerp(col, ink, paint.x * fade);
        }
    }
}

// Rock at q (metres on the surface). n the way it faces, dir the way the brush runs, edge metres to the nearest arris
// (large where there is none), shadow 0..1.
float3 paintRock(float2 q, float2 qx, float2 qy, float2 dir, float3 n, float3 L, float shadow, float edge, float seed, RockColors c)
{
    float key = dot(n, L), light = smoothstep(-.15, .62, key) * shadow;
    float3 col = lerp(c.shade, c.lit, light);
    [branch] if (_RockPlain > .5) return col;
    rockPass(col, q, qx, qy, dir, 2.6, float2(.80, .40), 1., .30, .70, .45, seed, n, L, shadow, c);
    rockPass(col, q + 4.7, qx, qy, dir, 1.2, float2(.80, .28), .75, .40, .85, .50, seed + .31, n, L, shadow, c);
    // Cracks: a loaded liner wandering over the plane, lifting off and coming back; and along the arrises in shade.
    float wander = rockNoise(q * float2(.30, .19) + seed * 37.), lift = rockNoise(q * .22 + seed * 11.);
    float pixel = max(length(qx), length(qy));
    float line_ = 1. - smoothstep(.0, .024 * smoothstep(.40, .75, lift) + 1e-4, abs(wander - .5)); // it thins to nothing and comes back
    float worn = rockNoise(q * 1.7 + seed * 5.);
    float arris = 1. - smoothstep(.02, .05 + .16 * worn + pixel, edge);
    float3 dark = c.shade * float3(.52, .48, .54);
    col = lerp(col, dark, .8 * line_ * (1. - smoothstep(.04, .3, pixel)));
    col = lerp(col, light > .45 ? min(c.lit * 1.16 + .04, 1.) : dark, arris * (light > .45 ? .55 : .5) * step(.3, worn));
    rockPass(col, q + 9.1, qx, qy, dir, .42, float2(.78, .22), .20, .7, 1.0, .55, seed + .57, n, L, shadow, c);
    rockPass(col, q + 2.3, qx, qy, dir, .16, float2(.60, .20), .05, .6, .5, 0., seed + .83, normalize(n + L * .25), L, shadow, c);
    // Lichen where it faces up, thin.
    float moss = smoothstep(.62, .74, rockNoise(q * .55 + seed * 71.) + .16 * (worn - .5)) * smoothstep(.1, .5, n.y);
    return lerp(col, col * float3(.93, .98, .82), .55 * moss);
}

// Blue ice with the same brush: long wet pulls down the fall.
float3 paintIce(float2 q, float2 qx, float2 qy, float2 dir, float3 n, float3 L, float shadow)
{
    RockColors c;
    c.lit = float3(.90, .95, .98); c.shade = float3(.44, .60, .80); c.cool = float3(.52, .72, .90); c.warm = float3(.80, .88, .94);
    float3 col = lerp(c.shade, c.lit, smoothstep(-.15, .62, dot(n, L)) * shadow);
    rockPass(col, q, qx, qy, dir, 2.4, float2(.80, .26), 1., .16, .45, .7, 3., n, L, shadow, c);
    rockPass(col, q + 3.1, qx, qy, dir, 1.1, float2(.80, .18), .8, .2, .6, .7, 5., n, L, shadow, c);
    return col;
}
#endif
