Shader "PoolPatrol/GlowSprite"
{
    // Additive light for lamps, lanterns and sun patches. The sprite's alpha is the light's shape and
    // the SpriteRenderer colour is its colour and strength. Doesn't rely on bloom, so it looks the same
    // on every quality tier.
    Properties
    {
        [HideInInspector] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Flicker ("Flicker Amount", Range(0, 0.5)) = 0
        _FlickerSpeed ("Flicker Speed", Float) = 3
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float _Flicker, _FlickerSpeed;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                v.positionOS.xy *= unity_SpriteProps.xy;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                // Phase from the object's position, so neighbouring lamps don't pulse together.
                float2 centre = TransformObjectToWorld(float3(0, 0, 0)).xy;
                float t = _Time.y * _FlickerSpeed + dot(centre, float2(3.1, 5.7));
                half flicker = 1.0 - _Flicker * (0.5 + 0.3 * sin(t) + 0.2 * sin(t * 2.7));
                o.color = v.color * unity_SpriteColor;
                o.color.rgb *= flicker;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a * i.color.a;
                return half4(i.color.rgb * a, 0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
