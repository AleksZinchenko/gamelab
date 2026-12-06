// Ліани (URP) — меші будує генератор кодом (IslandVines): стебло-стрічка з листками.
//
// Колір — у вершинах (RGB): так усі ліани ділянки йдуть одним мешем і одним матеріалом (дешево для відеокарти).
// Альфа вершини — «наскільки вільно висить» (0 — прив'язана до гілки, 1 — вільний кінець): вітер гойдає
// низ ліани, а місце кріплення стоїть. Обидва боки стрічки видимі (Cull Off).
Shader "Fantasy/Vine"
{
    Properties
    {
        _Sway ("Розгойдування, м на вільному кінці", Float) = 0.35
        _SwaySpeed ("Швидкість", Float) = 0.9
        _ShadeColor ("Колір тіньового боку", Color) = (0.55, 0.62, 0.80, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float _Sway, _SwaySpeed;
        half4 _ShadeColor;
    CBUFFER_END

    float3 Sway(float3 positionOS, float free)
    {
        float3 ws = TransformObjectToWorld(positionOS);
        // Фаза — від положення: сусідні ліани гойдаються не в такт, а одна ліана — цілою.
        float t = _Time.y * _SwaySpeed + dot(floor(ws.xz * 0.25), float2(1.7, 2.9));
        float s = sin(t) * 0.7 + sin(t * 2.1 + 1.3) * 0.3;
        ws.xz += float2(0.7, 0.5) * s * _Sway * free * free;
        return ws;
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }

        Pass
        {
            Name "ForwardVine"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half3 color : TEXCOORD2;
            };

            Varyings vert (Attributes v)
            {
                Varyings o;
                float3 ws = Sway(v.positionOS.xyz, v.color.a);
                o.positionWS = ws;
                o.positionCS = TransformWorldToHClip(ws);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color.rgb;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.positionWS));
                float3 n = normalize(i.normalWS);
                // Стрічку видно з обох боків — беремо модуль: освітлений той бік, що дивиться на сонце.
                float lambert = saturate(abs(dot(n, sun.direction)) * 0.5 + 0.5);
                float lit = lambert * lerp(0.35, 1.0, sun.shadowAttenuation);
                half3 light = lerp(_ShadeColor.rgb * 0.75, sun.color, lit) + SampleSH(float3(0, 1, 0)) * 0.35;
                half3 col = i.color * light;
                col = MixFog(col, ComputeFogFactor(TransformWorldToHClip(i.positionWS).z));
                return half4(col, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ColorMask 0 Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };

            float4 vert (Attributes v) : SV_POSITION
            {
                float3 ws = Sway(v.positionOS.xyz, v.color.a);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(ws, TransformObjectToWorldNormal(v.normalOS), _LightDirection));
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

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            float4 vert (Attributes v) : SV_POSITION { return TransformWorldToHClip(Sway(v.positionOS.xyz, v.color.a)); }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
