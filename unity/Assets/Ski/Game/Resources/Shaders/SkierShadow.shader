// skier-shadow.mjs: the skier's silhouette, seen from the sun, laid on a patch of the snow. Each point of the patch
// looks up its own place in the silhouette (_SunView: the sun camera's view-projection, scene metres), so the shadow
// is the true projection of the pose onto the real shape of the snow. A disc of taps softens the edge evenly.
Shader "Ski/SkierShadow"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-560" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -2, -2
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_Silhouette); SAMPLER(sampler_Silhouette);
            float4x4 _SunView;
            float _Blur, _Strength;
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 at : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 w = TransformObjectToWorld(v.positionOS.xyz);
                float4 s = mul(_SunView, float4(w, 1));
                o.at = s.xy / s.w * .5 + .5;
                o.positionCS = TransformWorldToHClip(w);
                // Where it is, but as near the eye as if it lay 0.4 m closer: the snow is drawn in triangles that stand a
                // little over or under the snow this patch follows, and hid parts of it.
                float4 near = TransformWorldToHClip(w + normalize(GetCameraPositionWS() - w) * .4);
                o.positionCS.z = near.z / near.w * o.positionCS.w;
                return o;
            }
            float Tap(float2 at, float2 d) { return SAMPLE_TEXTURE2D_LOD(_Silhouette, sampler_Silhouette, at + d * _Blur, 0).r; }
            half4 frag(Varyings i) : SV_Target
            {
                float2 at = i.at;
                if (at.x < 0. || at.x > 1. || at.y < 0. || at.y > 1.) discard;
                float a = .2 * Tap(at, 0);
                a += .075 * (Tap(at, float2(1, 0)) + Tap(at, float2(-1, 0)) + Tap(at, float2(0, 1)) + Tap(at, float2(0, -1)));
                a += .065 * (Tap(at, float2(.7, .7)) + Tap(at, float2(-.7, .7)) + Tap(at, float2(.7, -.7)) + Tap(at, float2(-.7, -.7)));
                a += .03 * (Tap(at, float2(2, 0)) + Tap(at, float2(-2, 0)) + Tap(at, float2(0, 2)) + Tap(at, float2(0, -2)));
                a += .03 * (Tap(at, float2(1.4, 1.4)) + Tap(at, float2(-1.4, 1.4)) + Tap(at, float2(1.4, -1.4)) + Tap(at, float2(-1.4, -1.4)));
                float2 e = min(at, 1. - at);
                a *= smoothstep(0., .04, min(e.x, e.y));
                if (a < .004) discard;
                // The blue of every other shadow on this snow (a three colour: decoded by its colorspace_fragment, so linear here).
                return half4(.16, .27, .5, a * _Strength);
            }
            ENDHLSL
        }
    }
}
