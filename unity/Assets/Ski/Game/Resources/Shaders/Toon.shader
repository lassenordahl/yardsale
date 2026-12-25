// The skier and the skis: three's MeshToonMaterial with paint.mjs's map and four-tone gradient. The key light's
// irradiance is looked up in the gradient (N.L * 0.5 + 0.5, nearest of 4 tones: 120, 178, 228, 255), the hemisphere
// light is added smooth, and both go through three's Lambert (albedo / pi). The key and the hemisphere come from the
// stage as globals (_SkiKey, _SkiSky, _SkiGround, linear and times their intensities), so the time of day moves them.
Shader "Ski/Toon"
{
    Properties
    {
        _MainTex ("Paint", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Toon"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float3 _SkiKey, _SkiSky, _SkiGround;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                // Where it is, but as near the eye as if it stood closer: the snow is drawn in triangles that stand a little over
                // the snow the skis run on, and hid a ski laid over on its edge. All of the figure moves alike, so it still hides itself.
                float3 eye = GetCameraPositionWS() - o.positionWS;
                float4 near = TransformWorldToHClip(o.positionWS + eye * min(.5, .6 / max(.01, length(eye))));
                o.positionCS.z = near.z / near.w * o.positionCS.w;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float coord = dot(n, sun.direction) * 0.5 + 0.5;
                float tone = coord < 0.25 ? 120.0 / 255.0 : coord < 0.5 ? 178.0 / 255.0 : coord < 0.75 ? 228.0 / 255.0 : 1.0;
                // Shadowed, the key falls to the darkest tone rather than to nothing: the paint keeps its flat tones.
                tone = lerp(min(tone, 120.0 / 255.0), tone, sun.shadowAttenuation);
                float3 hemi = lerp(_SkiGround, _SkiSky, n.y * 0.5 + 0.5);
                float3 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb; // imported as sRGB: sampled linear
                return half4(albedo * INV_PI * (tone * _SkiKey + hemi), 1);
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            float3 _LightDirection;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 p = TransformObjectToWorld(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                float4 c = TransformWorldToHClip(ApplyShadowBias(p, n, _LightDirection));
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
    }
}
