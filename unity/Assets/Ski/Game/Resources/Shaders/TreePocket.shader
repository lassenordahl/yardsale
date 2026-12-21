// trees.mjs pocket: the scalloped hollow of snow round each trunk, following the slope, see-through at its rim.
// Instances are (x, y, z, h) and (yaw, dx, dz, light) in mountain units.
Shader "Ski/TreePocket"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 4.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            struct Tree { float4 a; float4 b; };
            StructuredBuffer<Tree> _Trees;
            struct Attributes { float3 position : POSITION; uint id : SV_InstanceID; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 tint : COLOR; };

            Varyings vert(Attributes v)
            {
                Tree t = _Trees[v.id];
                float c = cos(t.b.x), s = sin(t.b.x);
                float3 q = v.position * t.a.w;
                float3 offset = float3(q.x * c + q.z * s, q.y, -q.x * s + q.z * c);
                offset.y += dot(t.b.yz, offset.xz);
                float d = length(v.position.xz);
                float rim = smoothstep(.06, .16, d);
                float sun = saturate(t.b.w + .06 * v.position.x / .2);
                float side = dot(normalize(offset.xz + float2(.00001, .00001)), float2(.898, -.439));
                float3 edge = lerp(float3(.47, .62, .82), float3(.99, .97, .92), sun);
                float3 tint = lerp(float3(.12, .22, .40), edge, rim * (.65 + .35 * side));
                float3 m = t.a.xyz + offset;
                Varyings o;
                o.positionCS = TransformWorldToHClip(float3(m.x, m.y, -m.z) / 0.075);
                o.tint = half4(SRGBToLinear(tint), .74 * (1. - smoothstep(.07, .208, d)));
                return o;
            }
            half4 frag(Varyings i) : SV_Target { return i.tint; }
            ENDHLSL
        }
    }
}
