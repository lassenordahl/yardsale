// world.mjs horizonShadow: terrain shadows cast by the snow surface itself, marched on the GPU over a smooth height
// field. A depth map of the mesh traces its triangles into every shadow edge; here each ray instead widens a penumbra
// with distance, so shadow edges are soft and follow the ground, not the triangulation. Drawn once by GroundShading
// into a 1024² target over the core (horizonFrame). GroundBake.HorizonAt is the engine-free reference.
Shader "Hidden/Ski/GroundHorizon"
{
    Properties { _Heights ("Heights", 2D) = "black" {} }
    SubShader
    {
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Heights);
            float _HeightsSize;       // w = axis length + 2
            float4 _GroundAxis[8];    // core.mjs axisIndex pieces: (vertex index, x, spacing)
            float _GroundAxisCount;
            float4 _GroundHorizonFrame; // axis[0], axis[n-1]

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 st : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.st = v.uv;
                return o;
            }

            float coreIndex(float x)
            {
                int count = (int)_GroundAxisCount;
                for (int k = 1; k < count; k++)
                    if (x < _GroundAxis[k].y) return _GroundAxis[k - 1].x + (x - _GroundAxis[k - 1].y) / _GroundAxis[k - 1].z;
                float4 last = _GroundAxis[max(count - 1, 0)];
                return last.x + (x - last.y) / last.z;
            }

            float heightAt(int2 c) { return LOAD_TEXTURE2D(_Heights, c).r; }

            float height(float2 q)
            {
                float2 f = float2(coreIndex(q.x), coreIndex(q.y)) + 1., i = floor(f), t = f - i;
                int2 c = (int2)clamp(i, 0., _HeightsSize - 2.);
                float a = heightAt(c), b = heightAt(c + int2(1, 0));
                float d = heightAt(c + int2(0, 1)), e = heightAt(c + int2(1, 1));
                return lerp(lerp(a, b, t.x), lerp(d, e, t.x), t.y);
            }

            float4 frag(Varyings i) : SV_Target
            {
                float2 q = lerp(_GroundHorizonFrame.xx, _GroundHorizonFrame.yy, i.st);
                float3 L = normalize(float3(.9, .81, -.44));
                float2 dir = normalize(L.xz);
                float rise = L.y / length(L.xz), y0 = height(q), shade = 0.;
                // Leave the first stretch to the smooth N.L term; march out to 25 units.
                for (int k = 0; k < 150; k++)
                {
                    float d = .16 + .05 * float(k) * (1. + .012 * float(k));
                    float above = height(q + dir * d) - (y0 + d * rise);
                    shade = max(shade, smoothstep(-.015 - .02 * d, .015 + .03 * d, above));
                }
                return float4(shade, 0., 0., 1.);
            }
            ENDHLSL
        }
    }
}
