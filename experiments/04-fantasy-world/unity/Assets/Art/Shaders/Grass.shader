// Трава й квіти (URP) — для пучків-мешів, які Terrain розставляє як «деталі» (тисячі копій пачками на відеокарті).
//
// Меш пучка (будує генератор): uv.y — висота точки на травинці (0 корінь … 1 кінчик);
// колір вершини: альфа 0 — травинка (колір — градієнт нижче), альфа 1 — пелюстка квітки (колір — з вершини).
//
// Що робить:
// 1. Вітер: точки гойдаються тим сильніше, що вище (корінь стоїть). Хвиля біжить полем, плюс дрібне тремтіння.
// 2. Колір: від темного кореня до світлого кінчика + великі плями відтінків (поле не однотонне, як на key art).
// 3. Світло: травинку освітлюємо так, ніби вона дивиться вгору (нормаль = вгору). Інакше тонкі травинки,
//    повернуті ребром до сонця, темніють поодинці — поле стає «брудним». Так роблять у Genshin і BotW.
// 4. Тіні від дерев і скель падають на траву (сама трава тіні не кидає — дорого й рябить).
Shader "Fantasy/Grass"
{
    Properties
    {
        _RootColor ("Корінь", Color) = (0.20, 0.40, 0.12, 1)
        _TipColor ("Кінчик", Color) = (0.80, 0.90, 0.38, 1)
        _TipColor2 ("Кінчик, другий відтінок (плями)", Color) = (0.52, 0.80, 0.34, 1)
        _PatchScale ("Розмір плям відтінку, м", Float) = 28
        _WindStrength ("Сила вітру", Float) = 0.25
        _WindSpeed ("Швидкість вітру", Float) = 1.2
        _WindWave ("Довжина хвилі вітру, м", Float) = 18
        _FadeEnd ("Де трава зникає зовсім, м (= відстань малювання деталей)", Float) = 88
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }

        Pass
        {
            Name "ForwardGrass"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off        // травинка — пласка стрічка, видно з обох боків

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing           // тисячі пучків одним викликом
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _RootColor, _TipColor, _TipColor2;
                float _PatchScale, _WindStrength, _WindSpeed, _WindWave, _FadeEnd;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float h : TEXCOORD1;
                half4 color : COLOR;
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
                UNITY_SETUP_INSTANCE_ID(v);
                // Біля межі видимості (Terrain малює траву до ~90 м) пучок плавно «втягується» в землю —
                // інакше видно різкий край, де трава обривається.
                float dist = distance(TransformObjectToWorld(float3(0, 0, 0)), _WorldSpaceCameraPos);
                v.positionOS.y *= saturate((_FadeEnd - dist) / 25.0);
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float h = v.uv.y;

                // 1. Вітер: велика хвиля біжить полем по діагоналі + дрібне тремтіння кожної травинки.
                float t = _Time.y * _WindSpeed;
                float wave = sin(dot(ws.xz, float2(0.7, 0.5)) / _WindWave * 6.283 - t * 2.0) * 0.5 + 0.5;
                float gust = Noise(ws.xz * 0.05 - t * 0.3);                       // пориви: де дме сильніше
                float jitter = sin(t * 7.0 + Hash(floor(ws.xz * 3.0)) * 6.283) * 0.15;
                float bend = (wave * (0.4 + gust) + jitter) * _WindStrength * h * h; // h² — корінь нерухомий
                ws.xz += float2(0.8, 0.6) * bend;
                ws.y -= bend * bend * 0.5;                                        // нахилена травинка нижча

                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.h = h;
                o.color = v.color;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                // 2. Колір: плями двох відтінків кінчика + градієнт корінь → кінчик.
                float patch = smoothstep(0.35, 0.65, Noise(i.positionWS.xz / _PatchScale));
                half3 tip = lerp(_TipColor.rgb, _TipColor2.rgb, patch);
                half3 col = lerp(_RootColor.rgb, tip, smoothstep(0.0, 1.0, i.h));
                col = lerp(col, i.color.rgb, i.color.a);                          // пелюстки — свій колір

                // 3–4. Світло «як від землі»: нормаль вгору, сонце з тінями + розсіяне світло неба.
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                Light sun = GetMainLight(shadowCoord);
                float3 up = float3(0, 1, 0);
                half3 light = sun.color * saturate(dot(up, sun.direction)) * lerp(0.45, 1.0, sun.shadowAttenuation)
                            + SampleSH(up) * 0.9;
                col *= light;

                col = MixFog(col, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
