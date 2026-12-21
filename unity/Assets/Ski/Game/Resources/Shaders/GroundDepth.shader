// world.mjs bake(): a scene drawn from the orthographic sun camera with only its depth kept, for the ground's contact
// (structures, `occ`) and relief (ramps and outcrops) shadows. GroundShading draws each caster once with this shader
// into an RFloat target; the colour is the web's depth texture value, (light · p).z · .5 + .5, in the mountain frame,
// so the ground compares against exactly what three's depth map would hold. Double-sided, as the web's override.
Shader "Hidden/Ski/GroundDepth"
{
    SubShader
    {
        Pass
        {
            ZTest LEqual ZWrite On Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #define METRE 0.075
            float4x4 _GroundBakeClip; // scene → this platform's clip space (GL.GetGPUProjectionMatrix of the sun camera)
            float4x4 _GroundBakeView; // mountain → GL clip, three's projectionMatrix · matrixWorldInverse

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float depth : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = mul(_GroundBakeClip, float4(ws, 1));
                float3 p = float3(ws.x, ws.y, -ws.z) * METRE;
                o.depth = mul(_GroundBakeView, float4(p, 1)).z * .5 + .5;
                return o;
            }

            float4 frag(Varyings i) : SV_Target { return float4(i.depth, 0, 0, 1); }
            ENDHLSL
        }
    }
}
