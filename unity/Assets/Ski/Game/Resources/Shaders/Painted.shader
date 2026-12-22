// The painted structures (pigment.mjs brushes: cabins, lifts, guards, the snowcat, gates, fences, masts): vertex
// colours drawn both sides, as three's MeshBasicMaterial({vertexColors, toneMapped:false}). The colours are already
// linear (three's ColorManagement), so the sRGB target converts them on output as three does. They cast into the main
// light's shadow map.
//
// Beyond the web game, the owner's ask to paint the models like the trail maps: a light "map grade" over the
// strokes, as Niehues paints a lodge or a lift hut. The face turned from the sun, and anything in a shadow, goes a
// cool blue-violet; the sunlit face warms a touch; the strongest pigments are muted a little toward the warm earth
// tones of the painting. The strokes' own lit and shaded colours stay; the grade only tilts them.
Shader "Ski/Painted"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off
        Pass
        {
            Name "Unlit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; half3 color : COLOR; float3 positionWS : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.color = v.color.rgb;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // The face's own normal (the strokes carry none), turned to the eye: both sides are drawn.
                float3 n = normalize(cross(ddy(i.positionWS), ddx(i.positionWS)));
                n *= dot(n, GetWorldSpaceViewDir(i.positionWS)) < 0. ? -1. : 1.;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float sunlit = smoothstep(-.2, .3, dot(n, sun.direction)) * lerp(.25, 1., sun.shadowAttenuation);
                float3 c = i.color;
                float luma = dot(c, float3(.2126, .7152, .0722));
                c = lerp(luma.xxx * float3(1.08, 1., .88), c, .74);
                c *= lerp(float3(.7, .76, .96), float3(1.04, 1.01, .95), sunlit);
                return half4(c, 1);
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, _LightDirection, _LightDirection));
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
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(v); return TransformObjectToHClip(v.positionOS.xyz); }
            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
