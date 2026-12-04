// Водоспад (URP): стрічка води, по якій униз біжать струмені, з піною на краю зверху і внизу.
//
// UV стрічки (ставить генератор): x — поперек (0…1), y — метри вздовж течії від верху,
// z — те саме, але 0…1 (0 = верх, 1 = низ). Метри потрібні, щоб струмені мали однакову
// довжину на короткому й довгому водоспаді; 0…1 — щоб піна була саме на краях.
Shader "Fantasy/Waterfall"
{
    Properties
    {
        _Color ("Колір води (A = прозорість)", Color) = (0.35, 0.80, 0.88, 0.80)
        _FoamColor ("Піна і струмені", Color) = (1, 1, 1, 1)
        _Speed ("Швидкість течії, м/с", Float) = 4
        _StreakDensity ("Скільки струменів поперек", Float) = 6
        _StreakCut ("Поріг білих струменів (більше = менше)", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" }

        Pass
        {
            Name "ForwardWaterfall"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off        // стрічку видно з обох боків

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color, _FoamColor;
                float _Speed, _StreakDensity, _StreakCut;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uv : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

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

            Varyings vert (Attributes v)
            {
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.uv = v.uv;
                o.fogFactor = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float t = _Time.y * _Speed;
                // Струмені: шум, сильно витягнутий уздовж течії, що їде вниз зі швидкістю води.
                float s = Noise(float2(i.uv.x * _StreakDensity, (i.uv.y - t) * 0.25)) * 0.65
                        + Noise(float2(i.uv.x * _StreakDensity * 2.3 + 7.0, (i.uv.y - t * 1.4) * 0.5)) * 0.35;
                float streak = step(_StreakCut, s);

                // Піна: на зламі вгорі (вода «перевалюється») і внизу (б'ється об воду).
                float foamTop = 1.0 - smoothstep(0.0, 0.06, i.uv.z);
                float foamBottom = smoothstep(0.82, 1.0, i.uv.z) * (0.6 + 0.4 * Noise(float2(i.uv.x * 12.0, t * 0.5)));
                float white = saturate(streak + foamTop + foamBottom);

                half3 col = lerp(_Color.rgb, _FoamColor.rgb, white);
                Light sun = GetMainLight();
                col *= sun.color * 0.55 + 0.5;

                // Краї стрічки м'яко зникають — інакше видно прямі «ножиці» країв.
                float edge = smoothstep(0.0, 0.15, i.uv.x) * smoothstep(1.0, 0.85, i.uv.x);
                float a = lerp(_Color.a, _FoamColor.a, white) * edge;

                col = MixFog(col, i.fogFactor);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
