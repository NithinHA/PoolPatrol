Shader "PoolPatrol/PoolSprite"
{
    // A sprite that crosses the waterline, such as a ladder. Draw it twice with the same transform:
    //   Submerged = 1, sorted under PoolSurface : only the part inside the pool, seen through the water
    //                                             (refracted, tinted deeper with distance from the edge).
    //   Submerged = 0, sorted above PoolDeck    : only the part outside the pool, unchanged.
    // Both halves are cut by the pool outline in PoolCommon.hlsl, so they always meet at the edge.
    // Use the submerged material alone for things that are fully in the water, such as steps.
    Properties
    {
        [HideInInspector] _MainTex ("Sprite Texture", 2D) = "white" {}
        [Toggle] _Submerged ("Submerged (0 = above water)", Float) = 0

        [Header(Submerged Look)]
        _WaterColor ("Water Color", Color) = (0.08, 0.62, 0.86, 1)
        _TintNear ("Tint At The Edge", Range(0, 1)) = 0.3
        _TintFar ("Tint At Full Depth", Range(0, 1)) = 0.6
        _DepthFade ("Distance To Full Depth", Float) = 1.6
        _Wobble ("Idle Wobble (world units)", Range(0, 0.2)) = 0.045
        _WobbleSpeed ("Idle Wobble Speed", Float) = 0.8
        _RippleRefraction ("Ripple Refraction", Float) = 3
        [NoScaleOffset] _CausticsTex ("Caustics", 2D) = "black" {}
        _CausticsStrength ("Caustics Strength", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" "CanUseSpriteAtlas"="True" }
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _POOL_LOW   // global, set by PoolEnvironment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "PoolCommon.hlsl"

            TEXTURE2D(_MainTex);     SAMPLER(sampler_MainTex);
            TEXTURE2D(_CausticsTex); SAMPLER(sampler_CausticsTex);

            CBUFFER_START(UnityPerMaterial)
                float _Submerged;
                half4 _WaterColor;
                float _TintNear, _TintFar, _DepthFade;
                float _Wobble, _WobbleSpeed, _RippleRefraction;
                float _CausticsStrength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; float2 worldXY : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                v.positionOS.xy *= unity_SpriteProps.xy;   // SpriteRenderer flip X / Y
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(ws);
                o.uv = v.uv;
                o.color = v.color * unity_SpriteColor;
                o.worldXY = ws.xy;
                return o;
            }

            // How far the uv moves for a given move in world space, whatever the sprite's rotation or scale.
            float2 WorldToUV(float2 world, float2 p, float2 uv)
            {
                float2 px = ddx(p), py = ddy(p);
                float det = px.x * py.y - px.y * py.x;
                float2 s = float2(world.x * py.y - world.y * py.x, world.y * px.x - world.x * px.y) / (abs(det) < 1e-9 ? 1e-9 : det);
                return ddx(uv) * s.x + ddy(uv) * s.y;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 p = i.worldXY;
                float sdf = PoolSDF(p);
                float aa = max(fwidth(sdf), 1e-4);

                if (_Submerged < 0.5)
                {
                    half4 above = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.color;
                    above.a *= smoothstep(-aa, aa, sdf);
                    return above;
                }

                float di = -sdf;
                float t = _Time.y;
                // Fades out at the rim so the two halves of the sprite still line up there.
                float2 refr = PoolWobble(p * 1.6, t * _WobbleSpeed) * _Wobble + clamp(SampleRipple(p).xy * _RippleRefraction, -0.12, 0.12);
                refr *= saturate(di * 2.5);

                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv + WorldToUV(refr, p, i.uv)) * i.color;
                c.rgb = lerp(c.rgb, _WaterColor.rgb, lerp(_TintNear, _TintFar, saturate(di / max(_DepthFade, 1e-3))));
                #if !defined(_POOL_LOW)
                    half a = SAMPLE_TEXTURE2D(_CausticsTex, sampler_CausticsTex, (p + refr) / 5.0 + t * float2(0.03, 0.02)).r;
                    c.rgb += a * _CausticsStrength * saturate(di);
                #endif
                c.a *= smoothstep(-aa, aa, di);
                return c;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
