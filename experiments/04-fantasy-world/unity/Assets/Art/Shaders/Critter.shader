// Живність (URP): птахи, риби, метелики. Рухи тіла — тут, у вершинах, без скелета й анімацій:
//  - помах крил: вершини далі _Body від осі тіла (|x|) повертаються навколо неї на кут, що коливається.
//    Птахи час від часу ширяють (крила завмирають), метелики махають безперервно;
//  - вигин риби: хвіст хитається з боку в бік хвилею від голови (+z) до хвоста (−z).
// Кожна істота — у своїй фазі (зсув від її позиції), тож зграя махає не в такт.
// Черга 2999 — як у героїні: риби під водою не потрапляють у «карту глибини» води (інакше на них біла піна).
Shader "Fantasy/Critter"
{
    Properties
    {
        _BaseMap ("Текстура (з Meshy; для метеликів — біла)", 2D) = "white" {}
        _UseVertexColor ("Брати колір з вершин (метелики)", Float) = 0
        _Body ("Півширина тіла, м (крила — далі)", Float) = 0.1
        _FlapAmp ("Розмах крил, радіан", Float) = 0
        _FlapBias ("Середній кут крил, радіан", Float) = 0
        _FlapSpeed ("Частота помаху", Float) = 8
        _Glide ("Ширяння: 0 — ніколи, 1 — часто", Float) = 0
        _WiggleAmp ("Вигин риби, м на хвості", Float) = 0
        _WiggleSpeed ("Частота вигину", Float) = 6
        _Length ("Довжина тіла, м", Float) = 0.4
        _ShadeColor ("Колір тіньового боку", Color) = (0.55, 0.62, 0.80, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-1" "RenderType" = "Opaque" }

        Pass
        {
            Name "ForwardCritter"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float _UseVertexColor, _Body, _FlapAmp, _FlapBias, _FlapSpeed, _Glide, _WiggleAmp, _WiggleSpeed, _Length;
                half4 _ShadeColor;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                half3 color : TEXCOORD3;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 p = v.positionOS.xyz;
                float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                float phase = dot(origin.xz, float2(0.37, 0.71)) + origin.y * 0.3;   // своя фаза в кожної істоти
                float t = _Time.y;

                // Крила: кут = середній + розмах·sin. Ширяння — повільна хвиля, що «гасить» помах.
                float glide = lerp(1.0, saturate(sin(t * 0.45 + phase) * 1.6 + 0.4), _Glide);
                float a = _FlapBias + _FlapAmp * glide * sin(t * _FlapSpeed + phase);
                float r = abs(p.x) - _Body;
                if (r > 0)
                {
                    p.x = sign(p.x) * (_Body + r * cos(a));
                    p.y += r * sin(a);
                }

                // Риба: хвилька від голови до хвоста, сильніша на хвості.
                float tail = saturate((_Length * 0.5 - p.z) / _Length);
                p.x += sin(t * _WiggleSpeed + phase - p.z * 6.0) * _WiggleAmp * tail * tail;

                float3 ws = TransformObjectToWorld(p);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                o.color = lerp(half3(1, 1, 1), v.color.rgb, _UseVertexColor);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * i.color;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 n = normalize(i.normalWS);
                float lambert = saturate(abs(dot(n, sun.direction)) * 0.5 + 0.5);   // крила видно з обох боків
                float lit = lambert * lerp(0.4, 1.0, sun.shadowAttenuation);
                half3 light = lerp(_ShadeColor.rgb * 0.75, sun.color, lit) + SampleSH(float3(0, 1, 0)) * 0.35;
                half3 col = albedo * light;
                col = MixFog(col, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
