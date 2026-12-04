// Дерева й кущі (URP) — для моделей з Meshy, які Terrain розставляє як «дерева» (теж пачками, GPU instancing).
//
// 1. Вітер: модель гойдається тим сильніше, що вище точка (у корені — нерухомо). Кожне дерево — у своїй фазі
//    (зсув від його позиції), тож ліс не хитається «строєм».
// 2. Світло м'яке, «огинає» крону (half-Lambert): тіньовий бік не чорніє, а лише темнішає й синіє —
//    мальований вигляд, як на key art. Текстура Meshy вже має намальовані світло й тінь, тож світимо обережно.
// 3. Тіні: дерево кидає тінь (окремий прохід ShadowCaster — з тим самим вітром, щоб тінь гойдалась разом)
//    і саме приймає тіні.
Shader "Fantasy/Foliage"
{
    Properties
    {
        _BaseMap ("Текстура (з Meshy)", 2D) = "white" {}
        _Tint ("Підфарбування", Color) = (1, 1, 1, 1)
        _Height ("Висота моделі, м (для вітру)", Float) = 8
        _WindStrength ("Сила вітру, м на верхівці", Float) = 0.25
        _WindSpeed ("Швидкість вітру", Float) = 1.0
        _ShadeColor ("Колір тіньового боку", Color) = (0.55, 0.62, 0.80, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float4 _BaseMap_ST;
        half4 _Tint, _ShadeColor;
        float _Height, _WindStrength, _WindSpeed;
    CBUFFER_END

    // Вітер у світових координатах: зсув верхівки по колу, повільно + швидке тремтіння листя.
    float3 Wind(float3 positionOS)
    {
        float3 ws = TransformObjectToWorld(positionOS);
        float3 origin = TransformObjectToWorld(float3(0, 0, 0));
        float h = saturate(positionOS.y / max(_Height, 0.01));         // 0 корінь … 1 верхівка (у масштабі моделі)
        float phase = dot(origin.xz, float2(0.13, 0.07));              // своя фаза для кожного дерева
        float t = _Time.y * _WindSpeed + phase;
        float sway = sin(t) * 0.7 + sin(t * 2.3 + 1.0) * 0.3;
        float flutter = sin(_Time.y * 6.0 + dot(ws, float3(1.7, 2.1, 1.3))) * 0.06;  // листя тремтить
        ws.xz += float2(0.8, 0.6) * (sway * h * h + flutter * h) * _WindStrength;
        return ws;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }

        Pass
        {
            Name "ForwardFoliage"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = Wind(v.positionOS.xyz);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.uv = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _Tint.rgb;
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 n = normalize(i.normalWS);
                // half-Lambert: світло «огинає» форму, тіньовий бік — не чорний, а синюватий (_ShadeColor)
                float lambert = saturate(dot(n, sun.direction) * 0.5 + 0.5);
                float lit = lambert * lerp(0.35, 1.0, sun.shadowAttenuation);
                half3 light = lerp(_ShadeColor.rgb * 0.75, sun.color, lit) + SampleSH(n) * 0.35;
                half3 col = albedo * light;
                col = MixFog(col, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(col, 1);
            }
            ENDHLSL
        }

        // Тінь від дерева: той самий вітер, щоб тінь на землі гойдалась разом із кроною.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0 Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;   // URP ставить сам перед малюванням тіней

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 vert (Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                float3 ws = Wind(v.positionOS.xyz);
                float3 n = TransformObjectToWorldNormal(v.normalOS);
                // ApplyShadowBias відсуває точку трохи вздовж світла — інакше «смуги» самозатінення (shadow acne)
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, n, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return cs;
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }

        // Глибина: щоб вода (піна, перехід мілина→глибина) «бачила» дерева, як і решту непрозорого.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 vert (Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return TransformWorldToHClip(Wind(v.positionOS.xyz));
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
