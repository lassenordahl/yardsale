// The forest (trees.mjs canopy over glade/sculpted.mjs spruceMaterial), drawn instanced from a structured buffer: one
// draw per form and detail level. Each instance is (x, y, z, h) and (yaw, width, light, blend) in mountain units; the
// near level morphs toward the far one by blend (low_* attributes in TEXCOORD1..3) before they switch, as the web does.
// Lighting is the web shader's, in the mountain's own frame. three writes a ShaderMaterial's colour straight to the
// sRGB canvas, so it is converted to linear here for URP's sRGB target to turn back.
Shader "Ski/Canopy"
{
    Properties { _Larch ("Larch", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
        static const float Metre = 0.075;
        struct Tree { float4 a; float4 b; };
        StructuredBuffer<Tree> _Trees;
        CBUFFER_START(UnityPerMaterial)
            float _Larch;
        CBUFFER_END

        struct Attributes
        {
            float3 position : POSITION; float3 normal : NORMAL;
            float3 paint : TEXCOORD0; float3 lowPosition : TEXCOORD1; float3 lowNormal : TEXCOORD2; float3 lowPaint : TEXCOORD3;
            uint id : SV_InstanceID;
        };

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
        ENDHLSL

        Pass
        {
            Name "Canopy"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            struct Varyings { float4 positionCS : SV_POSITION; float3 wash : TEXCOORD0; float3 n : TEXCOORD1; float3 p : TEXCOORD2; float lit : TEXCOORD3; };

            Varyings vert(Attributes v)
            {
                Tree t = _Trees[v.id];
                float blend = t.b.w;
                float3 local = lerp(v.position, v.lowPosition, blend);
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
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 sun = normalize(float3(.90, .81, -.44));
                float3 wash = i.wash;
                float3 p = i.p;
                float diffuse = dot(normalize(i.n), sun);
                float key = dot(normalize(float3(p.x, .032, p.z)), sun);
                float stroke = sin(540. * p.x + 128. * p.y + 630. * p.z + 2. * sin(160. * p.y + 200. * p.z)) * sin(336. * p.x - 420. * p.z - 41. * p.y);
                float fleck = frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5;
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
                return half4(SRGBToLinear(saturate(color)), 1);
            }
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
            float4 vert(Attributes v) : SV_POSITION
            {
                Tree t = _Trees[v.id];
                float c, s;
                float3 world = ToScene(Place(t, lerp(v.position, v.lowPosition, t.b.w), c, s));
                float4 h = TransformWorldToHClip(ApplyShadowBias(world, float3(0, 1, 0), _LightDirection));
                #if UNITY_REVERSED_Z
                h.z = min(h.z, UNITY_NEAR_CLIP_VALUE);
                #else
                h.z = max(h.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return h;
            }
            half4 frag() : SV_Target { return 0; }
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
            float4 vert(Attributes v) : SV_POSITION
            {
                Tree t = _Trees[v.id];
                float c, s;
                return TransformWorldToHClip(ToScene(Place(t, lerp(v.position, v.lowPosition, t.b.w), c, s)));
            }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
