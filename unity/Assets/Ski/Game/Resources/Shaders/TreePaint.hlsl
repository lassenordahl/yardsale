// The brushwork of the tree options (Sim/Trees/TreeKit.cs). extra: u across the stroke (-1..1), v along it (0..1), what it
// is painted with (Stuff) plus a seed, and how much snow it holds. Everything is drawn in the stroke's or the tree's own
// space, never the screen's, and fades to its mean where it would be finer than a pixel.
#ifndef SKI_TREE_PAINT
#define SKI_TREE_PAINT

float TreeHash(float2 p) { p = frac(p * float2(.1031, .1030)); p += dot(p, p.yx + 33.33); return frac((p.x + p.y) * p.x); }
float TreeNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3. - 2. * f);
    return lerp(lerp(TreeHash(i), TreeHash(i + float2(1, 0)), f.x), lerp(TreeHash(i + float2(0, 1)), TreeHash(i + 1.), f.x), f.y);
}

// x: how far inside the stroke (cut below zero); y: its own light and dark, -1..1.
float2 TreeMask(float4 e)
{
    float kind = floor(e.z), seed = frac(e.z) * 91., u = e.x, v = e.y;
    float fine = saturate(1.6 - 14. * fwidth(v)); // gone when a needle is thinner than a pixel
    if (kind < 2. || kind >= 6.) return float2(1, 0);
    if (kind < 3.) // needles: a feather, its barbs swept to the tip, each with its own length
    {
        float along = (v - .42 * abs(u)) * 13. + seed;
        float barb = 1. - abs(2. * frac(along) - 1.);
        float wide = smoothstep(-.02, .22, v) * (1. - pow(saturate(v), 3.2));
        float reach = .62 + .38 * TreeHash(float2(floor(along), u > 0. ? 3. : 7.));
        float inside = wide * reach - abs(u);
        inside = lerp(inside + .08, min(inside, barb - .28 - .45 * abs(u) + .28 * (1. - abs(u))), fine);
        return float2(inside, lerp(0., barb * 1.3 - .75, fine) - .5 * smoothstep(.12, .0, abs(u)) * fine);
    }
    float bristle = TreeNoise(float2(u * 7. + seed, v * 1.3 + seed));
    float hair = TreeNoise(float2(u * 19. + seed, v * 2.1));
    if (kind < 4.) // a dab: full where it lands, its bristles leaving one by one
    {
        float side = 1. - abs(u) - .20 * TreeNoise(float2(v * 5. + seed, sign(u) * 9.));
        float ends = min(v - .10 * bristle + .02 + .12 * (1. - u * u), 1. - v - .42 * bristle * (.5 + u * u) + .04);
        return float2(min(side, ends * 2.), (bristle + .6 * hair - .8) * 1.5);
    }
    if (kind < 5.) // a pool: ragged round edge, pigment gathered at the rim
    {
        float2 q = float2(u, 2. * v - 1.);
        float a = atan2(q.y, q.x);
        float edge = .95 - .24 * TreeNoise(float2(a * 1.6 + 5., seed)) - .13 * TreeNoise(float2(a * 5. + 20., seed)) - length(q);
        return float2(edge, 1.5 * (TreeNoise(q * 1.7 + seed) - .5) + .5 * (TreeNoise(q * 6. + seed) - .5) - 1.5 * smoothstep(.12, .02, edge));
    }
    // dry: streaks that break up as the brush runs out
    float streak = TreeNoise(float2(u * 11. + seed, v * 1.7 + seed));
    float left = streak * .72 + .28 * TreeNoise(float2(u * 24. + seed, v * 7.)) - lerp(.10, .52, v * v);
    float shape = min(1. - abs(u) - .12 * hair, min(v + .05, 1.02 - v));
    return float2(min(left + (1. - fine) * .1, shape), (streak - .5) * 1.8);
}

void TreeCut(float4 e) { if (floor(e.z) >= 2.) clip(TreeMask(e).x); }

float3 TreeStroke(float4 e, float3 wash, float3 p, float3 n, float3 sun, float lit)
{
    float2 mask = TreeMask(e);
    float kind = floor(e.z), seed = frac(e.z);
    if (kind >= 6.) kind = 1.; // bark: painted as any solid is
    if (kind >= 2.) clip(mask.x);
    // Brush marks that follow the crown: long down its slope, short around it.
    float around = atan2(p.z, p.x) * 5., r = length(p.xz);
    float mark = TreeNoise(float2(around * 1.7 + seed * 40., (p.y + r * .5) * 15.));
    float small = TreeNoise(float2(around * 5. + seed * 70., (p.y + r * .5) * 38.));
    float brush = (mark * .65 + small * .35 - .5) * (kind < 2. ? 1. : .5) + .22 * mask.y;
    brush *= smoothstep(0., .045, r); // the marks would all meet at the trunk
    // On a spray the snow lies along the bough and leaves the needles' tips green.
    float bough = kind == 2. ? .16 - .52 * abs(e.x) - .16 * e.y : 0.;

    float side = dot(normalize(float3(p.x, .10, p.z)), sun);
    float l = .68 * dot(n, sun) + .34 * side + .42 * brush;
    // Three mixed tones with soft, broken edges between them, not a smooth ramp.
    float tone = .52 * smoothstep(-.10, .12, l) + .48 * smoothstep(.40, .62, l);
    tone *= lerp(.22, 1., lit);

    // Snow lies where the piece faces up, its edge broken by the brush.
    float white = smoothstep(-.05, .05, n.y * .5 + .5 + .17 * brush + bough - (1.12 - .62 * e.w)) * step(.02, e.w);
    white = e.w > .95 ? 1. : white;
    float3 snow = lerp(float3(.93, .92, .88), wash, step(.95, e.w));
    float3 c = wash * (1. + .55 * brush);
    c = lerp(c, c * float3(1.22, 1.14, .92) + float3(.014, .014, .004), .8 * tone);       // sun-warmed greens
    c = lerp(dot(c, float3(.2126, .7152, .0722)).xxx * float3(1.06, 1., .92), c, .80);          // a winter's worth of grey
    c = lerp(c * float3(.42, .54, .88), c * 1.05, tone);                              // violet-blue in the shade
    float3 s = snow * lerp(float3(.36, .49, .80), float3(1.04, 1.01, .95), smoothstep(.05, .6, tone + .15 * brush));
    c = lerp(c, s, white);
    // Snow light under the skirts, as the other painted trees have it.
    c = lerp(c, lerp(float3(.16, .27, .50), float3(.55, .66, .80), tone), .16 * (1. - smoothstep(.02, .24, p.y)));
    return saturate(c);
}
#endif
