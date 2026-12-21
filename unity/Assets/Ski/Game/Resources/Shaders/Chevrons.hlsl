// world.mjs's ground shader: where the snow ahead of the skier climbs the way they are going, faint chevrons point up
// it (a counter-slope, the face of a roller, a bank to jump off). They sit still on the snow and a slow pulse runs up
// them. _SkiRider = (x, z, travel direction) in mountain units, all zero when nobody is skiing; _SkiRiderTime seconds.
// For the ground shader: p, N in the mountain frame (units, z mirrored back), bare 0..1; returns how much of
// SKI_CHEVRON_COLOR (linear) to mix in.
#ifndef SKI_CHEVRONS_INCLUDED
#define SKI_CHEVRONS_INCLUDED
float4 _SkiRider;
float _SkiRiderTime;
#define SKI_CHEVRON_COLOR SRGBToLinear(float3(.16, .4, .95))

float SkiChevrons(float3 p, float3 N, float bare)
{
    if (_SkiRider.z == 0. && _SkiRider.w == 0.) return 0.;
    float2 rel = p.xz - _SkiRider.xy, up = -N.xz / max(.25, N.y);
    float climb = dot(up, _SkiRider.zw), dist = length(rel);
    float show = smoothstep(.1, .3, climb) * smoothstep(-.2, .25, dot(rel, _SkiRider.zw)) * smoothstep(.12, .3, dist) * (1. - smoothstep(2.8, 5., dist)) * (1. - bare);
    if (show <= .01) return 0.;
    float2 g = normalize(up + float2(1e-5, 1e-5)), q = p.xz / .17, f;
    // Offset alternate rows so the marks do not line up into a grid (GLSL mod: floor-based, as here).
    f.x = frac(q.x + .5 * (floor(q.y) - 2. * floor(floor(q.y) / 2.))) - .5;
    f.y = frac(q.y) - .5;
    float along = dot(f, g), across = dot(f, float2(g.y, -g.x));
    float arm = abs(along - (.17 - abs(across) * .95));
    float mark = (1. - smoothstep(.05, .095, arm)) * (1. - smoothstep(.26, .32, abs(across)));
    float pulse = .7 + .3 * sin(6.2831853 * (dot(p.xz, g) / .9 - _SkiRiderTime * .9));
    return .62 * show * mark * pulse;
}
#endif
