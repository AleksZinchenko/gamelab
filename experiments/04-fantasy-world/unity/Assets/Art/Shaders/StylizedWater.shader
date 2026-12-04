// Стилізована вода (URP) для моря, озера й протоки — як у Genshin / BotW.
//
// Що робить, по шарах:
// 1. Глибина: шейдер дивиться в «карту глибини сцени» (що лежить за поверхнею води) і рахує,
//    скільки метрів води під цим пікселем. Мілко → світла бірюза й прозоро, глибоко → темна синява.
// 2. Брижі: два шари шуму пливуть у різні боки; з їхнього нахилу рахуємо нормаль поверхні.
// 3. Відблиски: де нормаль «ловить» сонце — чисто білі іскри (поріг, а не плавний блиск — мальований стиль).
// 4. Небо у воді (Fresnel): під гострим кутом вода дзеркальніша і світлішає.
// 5. Піна: там, де під водою мілко (біля берега, біля скель) — білі плями, що повільно рухаються.
// 6. Туман: як і все інше, далека вода тоне в димці.
Shader "Fantasy/StylizedWater"
{
    Properties
    {
        _ShallowColor ("Колір мілини (A = прозорість)", Color) = (0.25, 0.85, 0.80, 0.45)
        _DeepColor ("Колір глибини", Color) = (0.03, 0.30, 0.50, 0.95)
        _DepthScale ("Глибина переходу мілина→глибина, м", Float) = 4
        _SkyColor ("Відбите небо", Color) = (0.80, 0.88, 0.96, 1)
        _FresnelStrength ("Сила відбиття неба", Range(0, 1)) = 0.4
        _WaveScale ("Розмір брижів (менше = ширші)", Float) = 0.25
        _WaveSpeed ("Швидкість брижів", Float) = 0.5
        _WaveStrength ("Сила брижів", Range(0, 3)) = 1
        _GlintThreshold ("Поріг відблисків (більше = рідше)", Range(0.5, 1)) = 0.985
        _FoamColor ("Піна", Color) = (1, 1, 1, 1)
        _FoamDistance ("Ширина піни від берега, м", Float) = 1.5
        _FoamScale ("Дрібність візерунка піни", Float) = 0.6
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }

        Pass
        {
            Name "ForwardWater"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off      // прозоре не пише глибину — інакше «закриє» дно від самої себе
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _ShallowColor, _DeepColor, _SkyColor, _FoamColor;
                float _DepthScale, _FresnelStrength, _WaveScale, _WaveSpeed, _WaveStrength;
                float _GlintThreshold, _FoamDistance, _FoamScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            // Шум «значень»: випадкове число в кожній клітинці сітки, плавно змішане між сусідами.
            float Hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), u.x),
                            lerp(Hash(i + float2(0, 1)), Hash(i + float2(1, 1)), u.x), u.y);
            }
            // «Висота» брижів у точці: два шари шуму пливуть назустріч один одному.
            float Ripples(float2 p, float t)
            {
                return Noise(p * _WaveScale + t * float2(0.6, 0.35)) * 0.6
                     + Noise(p * _WaveScale * 2.3 - t * float2(0.4, 0.7)) * 0.4;
            }

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y * _WaveSpeed;
                float2 wp = i.positionWS.xz;

                // 1. Скільки метрів води під пікселем: глибина сцени за водою мінус глибина самої поверхні.
                float2 suv = GetNormalizedScreenSpaceUV(i.positionCS);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float surfEye = LinearEyeDepth(i.positionCS.z, _ZBufferParams);
                float depth = max(0.0, sceneEye - surfEye);
                float deep = 1.0 - exp(-depth / _DepthScale);          // 0 біля берега → 1 на глибині
                half4 col = lerp(_ShallowColor, _DeepColor, deep);

                // 2. Нормаль із нахилу брижів (різниця «висот» у двох сусідніх точках).
                const float e = 0.15;
                float h0 = Ripples(wp, t);
                float hx = Ripples(wp + float2(e, 0), t);
                float hz = Ripples(wp + float2(0, e), t);
                // нахил ~0.15 на метр × сила → нормаль відхиляється на ~5–10°: досить для іскор і «живого» неба
                // Далі ~250 м брижі дрібніші за піксель і мерехтять сірим шумом (аліасинг) — гасимо їх з відстанню.
                float strength = _WaveStrength * saturate(1.0 - surfEye / 250.0);
                float3 n = normalize(float3((h0 - hx) / e * strength, 1.0, (h0 - hz) / e * strength));

                Light sun = GetMainLight();
                float3 v = normalize(GetWorldSpaceViewDir(i.positionWS));

                // Світло: м'яко, без різких тіней — мальований стиль.
                col.rgb *= sun.color * 0.75 + 0.3;

                // 4. Небо у воді: що гостріший кут, то більше відбиття.
                float fresnel = pow(1.0 - saturate(dot(n, v)), 4.0) * _FresnelStrength;
                col.rgb = lerp(col.rgb, _SkyColor.rgb, fresnel);
                col.a = saturate(col.a + fresnel);

                // 3. Відблиски сонця: поріг замість плавного блиску — чіткі білі іскри.
                float3 hv = normalize(sun.direction + v);
                float glint = step(_GlintThreshold, saturate(dot(n, hv)));
                col.rgb += sun.color * glint;
                col.a = saturate(col.a + glint);

                // 5. Піна: що мілкіше, то нижчий поріг — біля самого берега суцільна, далі — плямами.
                float shore = saturate(1.0 - depth / _FoamDistance);
                float pattern = Noise(wp * _FoamScale + t * 0.2) * 0.7 + Noise(wp * _FoamScale * 2.7 - t * 0.3) * 0.3;
                float foam = step(1.0 - shore, pattern * shore + shore * 0.35);
                col.rgb = lerp(col.rgb, _FoamColor.rgb, foam);
                col.a = max(col.a, foam * _FoamColor.a);

                // 6. Туман — рахуємо тут, для кожного пікселя. У вершинах не можна: море — квадрат 12 км
                // з 4 вершинами за 6 км, там туман 100 %, і він «розмазувався» б на все море.
                col.rgb = MixFog(col.rgb, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return col;
            }
            ENDHLSL
        }
    }
}
