// The ground: snow and rock with flat (Lambert) lighting from the main light and a flat ambient, nothing else (the
// web game has no fog). uv0.x carries the snow depth (mountain units); cover = depth / 0.08 as core.mjs coverTexture.
// Milestone 8 grows this into the full port of world.mjs's ground shader. Already here from it: the snow the skier has
// moved (snowfield.mjs, _TrackMap): its shading, and the trench lowering the surface's depth so a ski sits in its track.
Shader "Ski/Ground"
{
    Properties
    {
        _Snow ("Snow", Color) = (0.93, 0.95, 0.98, 1)
        _Rock ("Rock", Color) = (0.42, 0.42, 0.45, 1)
        _Ambient ("Ambient", Color) = (0.55, 0.6, 0.68, 1)
    }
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
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Chevrons.hlsl" // M8-lights: the uphill chevrons

            #define METRE 0.075
            TEXTURE2D(_TrackMap); SAMPLER(sampler_TrackMap);
            float4 _TrackFrame; // window centre x, z (mountain units), half-width, units per texel
            float4 _TrackInfo;  // texels across, metres per unit

            CBUFFER_START(UnityPerMaterial)
                half4 _Snow, _Rock, _Ambient;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float snow : TEXCOORD2; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.snow = v.uv.x;
                return o;
            }

            // A trench only ever moves the surface away from the camera, so the depth written is conservative: the
            // early depth test still runs (reversed Z: farther is smaller).
            #if UNITY_REVERSED_Z
            #define TRENCH_DEPTH SV_DepthLessEqual
            #else
            #define TRENCH_DEPTH SV_DepthGreaterEqual
            #endif

            half4 frag(Varyings i, out float depth : TRENCH_DEPTH) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float cover = saturate(i.snow / 0.08);
                half3 albedo = lerp(_Rock.rgb, _Snow.rgb, smoothstep(0.35, 0.65, cover));
                Light light = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                half lambert = saturate(dot(n, light.direction)) * light.shadowAttenuation;
                half3 color = albedo * (_Ambient.rgb + light.color * lambert);

                // world.mjs: the snow the skier has moved. Mountain frame: units, z mirrored back.
                float3 p = float3(i.positionWS.x, i.positionWS.y, -i.positionWS.z) * METRE;
                float3 N = float3(n.x, n.y, -n.z);
                float3 Ld = float3(light.direction.x, light.direction.y, -light.direction.z);
                float th = 0, tPack = 0, tRough = 0;
                float2 tSlope = 0;
                float tw = 1 - smoothstep(_TrackFrame.z - .6, _TrackFrame.z - .1, max(abs(p.x - _TrackFrame.x), abs(p.z - _TrackFrame.y)));
                if (tw > 0)
                {
                    float2 tq = p.xz / (_TrackFrame.w * _TrackInfo.x);
                    float te = 1 / _TrackInfo.x, tk = .6 * 255. / 127.;
                    float4 tc = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq);
                    float hE = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq + float2(te, 0)).r, hW = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq - float2(te, 0)).r;
                    float hS = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq + float2(0, te)).r, hN = SAMPLE_TEXTURE2D(_TrackMap, sampler_TrackMap, tq - float2(0, te)).r;
                    float fine = 1 - smoothstep(1.5, 6., length(fwidth(p.xz)) / _TrackFrame.w);
                    th = (tc.r - 128. / 255.) * tk * tw;
                    tSlope = float2(hE - hW, hS - hN) * tk / (2. * _TrackFrame.w * _TrackInfo.y) * tw * fine;
                    tPack = tc.g * tw; tRough = tc.b * tw;
                }
                float bare = 1 - smoothstep(0.35, 0.65, cover);
                float touched = saturate(max(max(tRough, tPack), abs(th) * 14.)) * (1. - bare);
                if (touched > .004)
                {
                    float tl = length(tSlope);
                    if (tl > 3.) tSlope *= 3. / tl;
                    float3 Nt = normalize(float3(N.x - tSlope.x, N.y, N.z - tSlope.y));
                    float lit = smoothstep(-.36, .83, dot(Nt, Ld));
                    float3 snowT = lerp(lerp(float3(.24, .36, .56), float3(.61, .73, .88), .31 + .69 * Nt.y), float3(1.022, .993, .931), lit);
                    float sunk = smoothstep(0., .3, -th);
                    snowT = lerp(snowT, snowT * float3(.79, .865, .97), min(1., .42 * tPack + .45 * sunk));
                    snowT += .035 * smoothstep(0., .1, th);
                    // The web writes these straight to an sRGB target: decode them to the linear colour here.
                    color = lerp(color, SRGBToLinear(saturate(snowT)), touched);
                }
                color = lerp(color, SKI_CHEVRON_COLOR, SkiChevrons(p, N, bare)); // M8-lights: the uphill chevrons
                // A trench lowers the surface, so what sits in it is seen in it. A pile is only shaded.
                float4 cs = TransformWorldToHClip(i.positionWS + float3(0, min(th, 0) * (th < -.003), 0));
                depth = cs.z / cs.w;
                return half4(color, 1);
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
