// lights.mjs: the glows at night (lamp heads, the haze over each pool, cabin windows), as three's PointsMaterial with
// size attenuation draws them: a square of `size` * half the drawing height / depth pixels, which is size /
// projection[1][1] in the world. Sizes are mountain units, as the web's. The canvas gradient (sRGB, used as is by three) is worked out here.
// Instanced from a buffer of float4: position (scene metres), size (mountain units). _Opacity is lamps x strength.
Shader "Ski/Glow"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+102" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #define METRE 0.075
            StructuredBuffer<float4> _Glows;
            float _Opacity;
            struct Varyings { float4 positionCS : SV_POSITION; float2 c : TEXCOORD0; };
            static const float2 Corners[6] = { float2(-.5, -.5), float2(.5, -.5), float2(.5, .5), float2(-.5, -.5), float2(.5, .5), float2(-.5, .5) };
            Varyings vert(uint vid : SV_VertexID, uint id : SV_InstanceID)
            {
                Varyings o;
                float4 g = _Glows[id];
                float4 cs = TransformWorldToHClip(g.xyz);
                float2 corner = Corners[vid];
                // three: gl_PointSize = size * (drawing height / 2) / depth, in pixels.
                float px = g.w * _ScreenParams.y * .5 / max(cs.w * METRE, 1e-6); // size and depth both in mountain units
                cs.xy += corner * px * 2. / _ScreenParams.xy * cs.w;
                o.positionCS = g.y < -900 ? float4(0, 0, -2, 1) : cs;
                o.c = corner;
                return o;
            }
            float4 Gradient(float t)
            {
                // glowTexture: stops 0, .18, .5, 1.
                float4 a = float4(1., 250. / 255., 232. / 255., 1.), b = float4(1., 226. / 255., 160. / 255., .75);
                float4 c = float4(1., 190. / 255., 110. / 255., .2), d = float4(1., 170. / 255., 90. / 255., 0.);
                return t < .18 ? lerp(a, b, t / .18) : t < .5 ? lerp(b, c, (t - .18) / .32) : lerp(c, d, saturate((t - .5) / .5));
            }
            half4 frag(Varyings i) : SV_Target
            {
                float4 g = Gradient(length(i.c) * 2.);
                return half4(g.rgb, g.a * _Opacity);
            }
            ENDHLSL
        }
    }
}
