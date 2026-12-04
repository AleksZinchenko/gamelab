// Небо-градієнт для 04-fantasy-world: як на key art — насичена блакить угорі, світла димка біля горизонту.
//
// Чому своє, а не вбудоване «процедурне» небо Unity: те імітує фізику розсіювання світла
// і дає біля горизонту жовто-зелений відтінок, якого в нашому мальованому стилі нема.
// Тут кольори задаємо напряму: горизонт = колір туману (тоді далекі гори «тонуть» у небі без краю).
Shader "Fantasy/SkyGradient"
{
    Properties
    {
        _Zenith ("Колір у зеніті", Color) = (0.20, 0.42, 0.92, 1)
        _Horizon ("Колір біля горизонту (= туман)", Color) = (0.80, 0.88, 0.96, 1)
        _Ground ("Колір під горизонтом", Color) = (0.80, 0.88, 0.96, 1)
        _Falloff ("Як швидко блакить густішає вгору", Range(0.1, 2)) = 0.45
        _SunDir ("Напрямок НА сонце (ставить генератор)", Vector) = (0.3, 0.6, -0.7, 0)
        _SunColor ("Колір сонця", Color) = (1, 0.95, 0.82, 1)
        _SunSize ("Радіус диска сонця, радіани", Range(0.005, 0.1)) = 0.03
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Zenith, _Horizon, _Ground, _SunColor;
            float4 _SunDir;
            float _Falloff, _SunSize;

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;   // напрямок погляду: вершини «кулі неба» і є напрямками
            };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                // Над горизонтом: від кольору димки до зеніту; pow < 1 — блакить густішає швидко, як на key art.
                float up = pow(saturate(d.y), _Falloff);
                fixed3 col = lerp(_Horizon.rgb, _Zenith.rgb, up);
                // Під горизонтом (його видно за краєм моря): колір «землі» неба.
                col = lerp(col, _Ground.rgb, saturate(-d.y * 8.0));

                // Сонце: чіткий диск + м'яке сяйво довкола.
                float s = dot(d, normalize(_SunDir.xyz));
                float disc = smoothstep(cos(_SunSize), cos(_SunSize * 0.85), s);
                float glow = pow(saturate(s), 48.0) * 0.35;
                col += _SunColor.rgb * (disc + glow);
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
