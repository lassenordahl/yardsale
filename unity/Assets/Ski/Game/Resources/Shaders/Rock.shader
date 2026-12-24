// The crags (beyond the web game): chiselled blocks (Crags.BuildPiece) painted plane by plane with a brush
// (RockPaint.hlsl), warm where a plane faces the sun and a cool slate where it does not, with snow on what is flat enough
// to hold it and banked round the foot, in the ground's own colours. Kept in mountain units under a mirroring transform
// (MountainMesh), so the object-space position and normal are the web's frame and the sun is the ground's (Ld). Colours
// are worked in sRGB like the ground and decoded to linear at the end.
//
// uv0 = (rock type: 0 breccia, 1 andesite, 2 rusty, 3 granite; the piece's seed; height over the snow in units; the
// facet's seed). uv1.x = metres to the facet's nearest edge.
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

            #include "RockPaint.hlsl"
            #define METRE .075

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 attr : TEXCOORD0; float2 edge : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 p : TEXCOORD0;
                nointerpolation float3 n : TEXCOORD1;
                nointerpolation float3 id : TEXCOORD2; // type, piece, facet
                float3 positionWS : TEXCOORD3;
                float2 rim : TEXCOORD4;                // metres over the snow, metres to the facet's edge
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.p = v.positionOS.xyz;
                o.n = v.normalOS;
                o.id = v.attr.xyw;
                o.rim = float2(v.attr.z / METRE, v.edge.x);
                return o;
            }

            float3 srgb(float3 c) { return c * (c * (c * .305306011 + .682171111) + .012522878); }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.n);
                float seed = i.id.y, facet = i.id.z;
                float3 Ld = normalize(float3(.90, .81, -.44));
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                // Scene z is mirrored from the mountain's: the shadow map is in the scene, so it is read at the scene position.
                float shadow = lerp(.25, 1., sun.shadowAttenuation);
                // The plane's own metres: across it, and down it.
                float3 across = abs(n.y) > .98 ? float3(1, 0, 0) : normalize(float3(n.z, 0, -n.x)), down = cross(n, across);
                float3 m = i.p / METRE;
                float2 q = float2(dot(m, across), dot(m, down));
                float2 qx = ddx(q), qy = ddy(q);
                // The brush runs down the plane, each plane at its own slant.
                float slant = 1.5708 + (facet - .5) * 1.7;
                float3 rock = paintRock(q, qx, qy, float2(cos(slant), sin(slant)), n, Ld, shadow, i.rim.y, facet + seed, rockColors(i.id.x));
                rock *= .93 + .14 * facet;
                // It sinks into shade toward the snow it stands in on the side away from the sun.
                rock *= 1. - .22 * (1. - smoothstep(0., 2.2, i.rim.x)) * (1. - smoothstep(0., .4, dot(n, Ld)));

                float bright = smoothstep(-.36, .83, dot(n, Ld)) * shadow;
                float3 snowC = lerp(lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * n.y), float3(1.022, .993, .931), bright);
                float ragged = .20 * (rockNoise(q * 1.1 + seed * 9.) - .5) + .10 * (rockNoise(q * 4.3) - .5);
                float ledge = smoothstep(0., .05, n.y + ragged - (.70 + .16 * facet) + .22 * (1. - smoothstep(0., .5, i.rim.y)) * step(.62, n.y));
                float bank = 1. - smoothstep(.0, .10, i.rim.x - .05 - 1.2 * ragged - .5 * max(0., n.y));
                float snow = saturate(max(ledge, bank));
                return half4(srgb(saturate(lerp(rock, snowC, snow))), 1);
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
