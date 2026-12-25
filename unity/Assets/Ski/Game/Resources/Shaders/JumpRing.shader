// The jump's rings on the snow: uv.x round the ring from its start, uv.y across the band. Filled as far as _Fill, the
// rest a faint blue track (_Back), the edges dabbed as if by a brush.
Shader "Ski/JumpRing"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-9" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -3, -3
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _Tint;
            float _Fill, _Back, _Disc;
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                float a = i.uv.x * 6.2831853;
                float wob = .06 * sin(a * 5. + 1.) + .04 * sin(a * 11. + 2.);
                float across = lerp(abs(i.uv.y - .5) * 2., i.uv.y, _Disc);
                float soft = fwidth(across) + .06;
                float body = 1. - smoothstep(.86 + wob - soft, .86 + wob, across);
                float filled = 1. - smoothstep(_Fill - .004, _Fill + .004, i.uv.x - .001);
                float4 track = float4(.03, .09, .25, _Back);
                float4 c = lerp(track, float4(_Tint.rgb, 1.), filled);
                return half4(c.rgb, c.a * body * _Tint.a);
            }
            ENDHLSL
        }
    }
}
