// The forest (trees.mjs canopy over glade/sculpted.mjs spruceMaterial), drawn instanced from a structured buffer: one
// draw per form and detail level. Each instance is (x, y, z, h) and (yaw, width, light, blend) in mountain units; the
// near level morphs toward the far one by blend (low_* attributes in TEXCOORD1..3) before they switch, as the web does.
// A tree between the camera and the skier (TreeFade) carries how much of its foliage is left on top of its blend: it is
// drawn twice, its bark here as ever and its foliage by a second material (_Fading), see-through: first into depth alone,
// so only the strokes nearest the eye show, then blended once.
// Lighting is the web shader's, in the mountain's own frame. three writes a ShaderMaterial's colour straight to the
// sRGB canvas, so it is converted to linear here for URP's sRGB target to turn back.
Shader "Ski/Canopy"
{
    Properties { _Larch ("Larch", Float) = 0 _Painted ("Painted strokes", Float) = 0 _CullMode ("Cull", Float) = 2
        _Sway ("Each leans its own way", Float) = 0 _Fading ("See-through foliage", Float) = 0 _Src ("Source blend", Float) = 1 _Dst ("Target blend", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull [_CullMode] // strokes are drawn both sides, as Painted.shader draws the cabins
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float _FleckOff; // the web's per-pixel fleck: off on a phone, where upscaling turns it into diagonal lines (MobileTier)
        static const float Metre = 0.075;
        struct Tree { float4 a; float4 b; };
        StructuredBuffer<Tree> _Trees;
        CBUFFER_START(UnityPerMaterial)
            float _Larch, _Painted, _CullMode, _Sway, _Fading, _Src, _Dst;
        CBUFFER_END

        struct Attributes
        {
            float3 position : POSITION; float3 normal : NORMAL;
            float3 paint : TEXCOORD0; float3 lowPosition : TEXCOORD1; float3 lowNormal : TEXCOORD2; float3 lowPaint : TEXCOORD3;
            float4 extra : TEXCOORD4; // TreeKit's: u across, v along, what it is painted with + a seed, snow
            uint id : SV_InstanceID;
        };

        #include "TreePaint.hlsl"
        // b.w: the blend toward the far level, plus two for every 255th of its foliage left (none: all of it).
        float Blend(Tree t) { return t.b.w - 2. * floor(t.b.w * .5); }
        float Left(Tree t) { float k = floor(t.b.w * .5); return k > 0. ? k / 255. : 1.; }
        // Is this vertex another material's to draw? A see-through tree's foliage is the fading one's.
        bool Elsewhere(Tree t, float4 extra) { return t.b.w >= 2. && extra.z < 6. && _Fading < .5; }
        // Its trunk is both's: the stump stays solid, to steer by, and all above it goes with the leaves, or a bare pole is left
        // standing across the skier. Below zero is not this material's.
        float Stump(Tree t, float4 extra, float3 local) { return t.b.w < 2. || extra.z < 6. ? 1. : (_Fading > .5 ? local.y - .15 : .15 - local.y); }
        // Every tree leans a little and is fuller on one side, by where it stands: nothing at the trunk's foot.
        float3 TreeSway(Tree t, float3 p)
        {
            float2 at = t.a.xz * 97.;
            float2 fuller = float2(TreeHash(at), TreeHash(at + 17.3)) * 2. - 1., lean = float2(TreeHash(at + 41.9), TreeHash(at + 73.1)) * 2. - 1.;
            float up = max(p.y, 0.);
            p.xz *= 1. + _Sway * clamp(1.2 * dot(fuller, p.xz), -.24, .28);
            p.xz += _Sway * .10 * lean * up * up;
            return p;
        }

        // Mountain point of a local tree vertex, and the rotation it went through.
        float3 Place(Tree t, float3 local, out float c, out float s)
        {
            c = cos(t.b.x); s = sin(t.b.x);
            float3 q = local * float3(t.a.w * t.b.y, t.a.w, t.a.w * t.b.y);
            // three makeRotationY: x' = x c + z s, z' = -x s + z c
            float3 r = float3(q.x * c + q.z * s, q.y, -q.x * s + q.z * c);
            return float3(t.a.x, t.a.y, t.a.z) + r;
        }
        float3 ToScene(float3 m) { return float3(m.x, m.y, -m.z) / Metre; }
        float3 Local(Tree t, Attributes v) { return TreeSway(t, lerp(v.position, v.lowPosition, Blend(t))); }
        ENDHLSL

        Pass
        {
            // Only the fading material draws this one (Forest turns it off on the others).
            Name "Fading depth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On ColorMask 0 Offset 1, 1
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            struct Cut { float4 positionCS : SV_POSITION; float4 extra : TEXCOORD0; float stump : TEXCOORD1; };
            Cut vert(Attributes v)
            {
                Tree t = _Trees[v.id];
                float c, s;
                float3 local = Local(t, v);
                Cut o; o.positionCS = TransformWorldToHClip(ToScene(Place(t, local, c, s))); o.extra = v.extra; o.stump = Stump(t, v.extra, local);
                if (Elsewhere(t, v.extra)) o.positionCS = float4(0, 0, 0, 1);
                return o;
            }
            half4 frag(Cut i) : SV_Target { clip(i.stump); TreeCut(i.extra); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "Canopy"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            struct Varyings { float4 positionCS : SV_POSITION; float3 wash : TEXCOORD0; float3 n : TEXCOORD1; float3 p : TEXCOORD2; float lit : TEXCOORD3; float3 world : TEXCOORD4; float4 extra : TEXCOORD5; nointerpolation float left : TEXCOORD6; float stump : TEXCOORD7; };

            float3 Paint(Varyings i)
            {
                float3 sun = normalize(float3(.90, .81, -.44));
                float3 wash = i.wash;
                float3 p = i.p;
                [branch] if (_Painted > .5 && i.extra.z >= 1.)
                    return TreeStroke(i.extra, wash, p, normalize(i.n), sun, i.lit);
                [branch] if (_Painted > .5)
                {
                    // Playtest 3's trees (PaintedTrees): strokes of colour, lit as the cabins are (Painted.shader's map
                    // grade), each facet by its own lie. The side of the tree away from the sun, and a tree standing in
                    // the hill's shade, go the map's blue-violet.
                    float3 eye = float3(_WorldSpaceCameraPos.xy, -_WorldSpaceCameraPos.z) * Metre;
                    float3 facet = normalize(cross(ddy(i.world), ddx(i.world)));
                    facet *= dot(facet, eye - i.world) < 0. ? -1. : 1.;
                    float side = dot(normalize(float3(p.x, .10, p.z)), sun);
                    float sunlit = smoothstep(-.25, .45, .62 * dot(facet, sun) + .5 * side) * lerp(.22, 1., i.lit);
                    float3 c = wash;
                    c = lerp(dot(c, float3(.2126, .7152, .0722)).xxx * float3(1.08, 1., .88), c, .86);
                    c *= lerp(float3(.42, .53, .80), float3(1.05, 1.01, .94), sunlit);
                    // Snow light comes up under the skirts.
                    c = lerp(c, lerp(float3(.16, .27, .50), float3(.55, .66, .80), sunlit), .22 * (1. - smoothstep(.02, .26, p.y)));
                    return saturate(c);
                }
                float diffuse = dot(normalize(i.n), sun);
                float key = dot(normalize(float3(p.x, .032, p.z)), sun);
                float stroke = sin(540. * p.x + 128. * p.y + 630. * p.z + 2. * sin(160. * p.y + 200. * p.z)) * sin(336. * p.x - 420. * p.z - 41. * p.y);
                float fleck = (frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5) * (1. - _FleckOff);
                float light = smoothstep(-.30, .91, .59 * diffuse + .41 * key + stroke * .054 + fleck * .11);
                // Beyond the web game (the owner's ask: trail-map paint): the firs' lit green moved from the web's cyan
                // (.055 .54 .54) toward the deep blue-green of Niehues's forests, and their shade a little deeper.
                float3 dark = _Larch > .5 ? float3(.062, .079, .145) : float3(.03, .085, .15);
                float3 bright = _Larch > .5 ? float3(.59, .32, .17) : float3(.15, .48, .4);
                float3 fir = lerp(dark, bright, light);
                float3 snow = lerp(float3(.125, .31, .56), float3(1.03, 1.02, .97), light);
                float3 color = lerp(fir, snow, wash.x) * (wash.y + .021 * stroke) + fleck * .045;
                float up = smoothstep(-.45, .82, normalize(i.n).y);
                float foot = 1. - smoothstep(.07, .33, p.y);
                float3 sky = lerp(float3(.30, .45, .66), float3(.61, .74, .89), up);
                float3 cool = lerp(float3(.065, .15, .225) + .36 * fir, sky, wash.x);
                float3 day = lerp(color, sky, .17 + .18 * foot);
                color = lerp(cool, day, i.lit) * (.93 + .07 * wash.y);
                color = lerp(color, lerp(float3(.42, .56, .74), float3(.8, .86, .92), i.lit), .18 * foot);
                color += fleck * .025;
                return SRGBToLinear(saturate(color));
            }

            Varyings vert(Attributes v)
            {
                Tree t = _Trees[v.id];
                float blend = Blend(t);
                float3 local = Local(t, v);
                float3 axis = lerp(v.normal, v.lowNormal, blend);
                float c, s;
                float3 world = Place(t, local, c, s);
                world.y -= 0; // the sink is already in a.y
                Varyings o;
                o.positionCS = TransformWorldToHClip(ToScene(world));
                o.wash = lerp(v.paint, v.lowPaint, blend);
                // p = mat3(instanceMatrix) * position / scale: rotated, widened, normalized by h*width.
                float3 q = local * float3(t.b.y, 1, t.b.y) / t.b.y;
                o.p = float3(q.x * c + q.z * s, q.y, -q.x * s + q.z * c);
                float3 nq = axis * float3(t.b.y, 1, t.b.y);
                o.n = float3(nq.x * c + nq.z * s, nq.y, -nq.x * s + nq.z * c);
                o.lit = t.b.z;
                o.world = world;
                o.extra = v.extra;
                o.left = Left(t);
                o.stump = Stump(t, v.extra, local);
                if (Elsewhere(t, v.extra)) o.positionCS = float4(0, 0, 0, 1);
                return o;
            }

            half4 frag(Varyings i) : SV_Target { clip(i.stump); return half4(Paint(i), i.left); }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Cut { float4 positionCS : SV_POSITION; float4 extra : TEXCOORD0; };
            Cut vert(Attributes v)
            {
                Tree t = _Trees[v.id];
                float c, s;
                float3 world = ToScene(Place(t, Local(t, v), c, s));
                float4 h = TransformWorldToHClip(ApplyShadowBias(world, float3(0, 1, 0), _LightDirection));
                #if UNITY_REVERSED_Z
                h.z = min(h.z, UNITY_NEAR_CLIP_VALUE);
                #else
                h.z = max(h.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                Cut o; o.positionCS = h; o.extra = v.extra; return o;
            }
            half4 frag(Cut i) : SV_Target { TreeCut(i.extra); return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            struct Cut { float4 positionCS : SV_POSITION; float4 extra : TEXCOORD0; float stump : TEXCOORD1; };
            Cut vert(Attributes v)
            {
                Tree t = _Trees[v.id];
                float c, s;
                float3 local = Local(t, v);
                Cut o; o.positionCS = TransformWorldToHClip(ToScene(Place(t, local, c, s))); o.extra = v.extra; o.stump = Stump(t, v.extra, local);
                if (Elsewhere(t, v.extra)) o.positionCS = float4(0, 0, 0, 1);
                return o;
            }
            half frag(Cut i) : SV_Target { clip(i.stump); TreeCut(i.extra); return 0; }
            ENDHLSL
        }
    }
}
