// ponds.mjs: a lake's sheet of ice, snow and open water. Mesh in mountain units under the mirrored transform; the
// shading is the web shader's, in the mountain's frame. three writes it straight to the sRGB canvas, so the colour
// is converted to linear for URP's sRGB target.
Shader "Ski/Tarn"
{
    Properties
    {
        _Kind ("Kind", Float) = 0
        _Site ("Site (x, z, R, phase)", Vector) = (0, 0, 1, 0)
        _Hole ("Hole", Vector) = (0, 0, 0, 0)
        _Time2 ("Time", Float) = 0
        _HorizonFrame ("Horizon frame", Vector) = (0, 1, 0, 0)
        _Horizon ("Horizon shade", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-30" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float _FleckOff; // the web's per-pixel fleck: off on a phone, where upscaling turns it into diagonal lines (MobileTier)
            CBUFFER_START(UnityPerMaterial)
                float _Kind, _Time2;
                float4 _Site, _Hole, _HorizonFrame;
            CBUFFER_END
            TEXTURE2D(_Horizon); SAMPLER(sampler_Horizon);
            struct Attributes { float4 positionOS : POSITION; float2 shore : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 edge : TEXCOORD0; float3 p : TEXCOORD1; };

            float hash(float2 a) { return frac(sin(dot(a, float2(37.51, 71.17))) * 4567.89); }
            float noise2(float2 v)
            {
                float2 i = floor(v), u = smoothstep(0., 1., frac(v));
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), u.x), lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), u.x), u.y);
            }
            float fbm(float2 q) { return .5 * noise2(q) + .3 * noise2(q * 2.1 + 7.) + .2 * noise2(q * 4.3 - 3.); }

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.edge = v.shore;
                o.p = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float depth = i.edge.x, d = i.edge.y;
                float3 p = i.p;
                float2 q = p.xz;
                float ragged = .012 * (noise2(q * 37.) - .5) + .006 * (noise2(q * 90.) - .5);
                float alpha = (1. - smoothstep(.975, 1., d + 1.5 * ragged)) * smoothstep(-.03, -.015, depth);
                clip(alpha - .01);
                float3 Ld = normalize(float3(.9, .81, -.44));
                float3 cam = float3(_WorldSpaceCameraPos.x, _WorldSpaceCameraPos.y, -_WorldSpaceCameraPos.z) * 0.075;
                float3 V = normalize(cam - p);
                float shade = 0.;
                if (_HorizonFrame.z > 0.)
                {
                    float2 hq = (q - _HorizonFrame.x) / (_HorizonFrame.y - _HorizonFrame.x);
                    shade = SAMPLE_TEXTURE2D(_Horizon, sampler_Horizon, hq).r;
                }
                float bright = .97 * (1. - .86 * shade);
                float3 snow = lerp(float3(.61, .73, .88), float3(1.02, 1.003, .968), bright);
                float water = 0.;
                if (_Kind > 1.5) water = 1. - smoothstep(.84, .9, d + 2.5 * ragged);
                else if (_Kind > .5)
                {
                    float2 o = q - _Hole.xy;
                    float a = atan2(o.y, o.x);
                    float hd = length(o) / (_Site.z * .5 * (1. + .2 * sin(3. * a + _Site.w) + .1 * sin(5. * a - 2. * _Site.w))) + 5. * ragged + .07 * (noise2(q * 9.) - .5);
                    water = 1. - smoothstep(.97, 1., hd);
                    float wetBand = (1. - smoothstep(1., 1.22, hd)) * (1. - water);
                    snow = lerp(snow, float3(.63, .76, .83) * (.75 + .25 * bright), .75 * wetBand);
                    snow = lerp(snow, float3(1.03, 1.02, 1.), (1. - smoothstep(1., 1.025, hd)) * (1. - water) * .6);
                }
                float2 wind = float2(dot(q, float2(.8, .6)), dot(q, float2(-.6, .8)));
                float patches = fbm(q * 2.1 / _Site.z + _Site.w) + .1 * (noise2(float2(wind.x * 2.5, wind.y * 11.)) - .5);
                float scoured = smoothstep(.5, .66, patches) * smoothstep(.02, .5, 1. - d) * (_Kind > 1.5 ? 0. : _Kind > .5 ? .55 : 1.);
                float3 bareIce = lerp(float3(.64, .75, .84), float3(.44, .58, .71), fbm(q * 8.)) * (.72 + .28 * bright);
                float streak = smoothstep(.3, .7, noise2(float2(wind.x * 4., wind.y * 17.)));
                float3 ice = lerp(snow, bareIce, scoured * (.72 + .28 * streak));
                float c = abs(noise2(q * 4.6 + .5 * noise2(q * 12.)) - .5);
                float crack = 1. - smoothstep(.0, .008 + .5 * fwidth(c), c);
                ice += crack * lerp(-.035, .13, scoured) * (1. - smoothstep(.75, 1., d));
                ice = lerp(ice, snow, smoothstep(.8, 1., d + .12 * (noise2(q * 14.) - .5)));
                float2 rq = float2(wind.x * 11. + _Time2 * .22, wind.y * 64. - _Time2 * .06);
                float ripple = noise2(rq) - .5, ripple2 = noise2(rq * float2(2.3, 1.7) + 9.) - .5;
                float3 deep = lerp(float3(.15, .38, .44), float3(.055, .15, .26), smoothstep(.0, .1, depth));
                float glance = pow(1. - max(V.y, 0.), 3.);
                float3 sky = lerp(float3(.5, .65, .84), float3(.8, .87, .95), glance);
                float3 wet = lerp(deep, sky, .1 + .62 * glance) + .05 * ripple * (1. - shade);
                float3 N = normalize(float3(ripple * .5, 1., ripple2 * .5));
                wet += (1. - shade) * .55 * pow(max(dot(reflect(-Ld, N), V), 0.), 70.) * float3(1., .97, .9);
                float3 color = lerp(ice, wet, water);
                float fleck = (frac(52.982 * frac(dot(i.positionCS.xy, float2(.06711, .00584)))) - .5) * (1. - _FleckOff);
                return half4(SRGBToLinear(saturate(color + fleck * .02 * (1. - water))), alpha);
            }
            ENDHLSL
        }
    }
}
