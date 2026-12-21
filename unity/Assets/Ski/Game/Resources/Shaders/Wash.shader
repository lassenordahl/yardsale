// lights.mjs: the wash. The finished frame is multiplied toward moonlight (one pass over the whole screen, sky
// included, after the world and its snow in the air, before the lamps). _SkiWash is the tint, already decoded to
// linear: the web multiplies sRGB values, which is near enough a multiply of linear ones by the tint's linear value.
Shader "Ski/Wash"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+100" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend DstColor Zero
            ZWrite Off
            ZTest Always
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _SkiWash;
            float4 vert(uint vid : SV_VertexID) : SV_POSITION
            {
                // One triangle over the whole screen.
                float2 uv = float2((vid << 1) & 2, vid & 2);
                return float4(uv * 2. - 1., UNITY_NEAR_CLIP_VALUE, 1.);
            }
            half4 frag() : SV_Target { return half4(_SkiWash.rgb, 1); }
            ENDHLSL
        }
    }
}
