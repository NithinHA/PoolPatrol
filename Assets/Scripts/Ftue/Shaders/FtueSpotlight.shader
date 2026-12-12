// Full-screen dim for the Training Ground (FTUE) overlay, with one soft-edged hole cut out over
// whatever is being taught and a glowing band hugging the hole's edge. The hole is a rounded
// rectangle (a circle when the corner radius reaches half its size). Everything is in the dim
// Image's UV space, with Y as the unit for radius/feather/ring and _Aspect correcting X, so the
// hole stays round on any screen shape. Driven per frame by Ftue.FtueOverlay.
Shader "PoolPatrol/UI/FtueSpotlight"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Dim Colour", Color) = (0.02, 0.05, 0.12, 0.75)

        _Hole ("Hole (centre xy, half-size zw) in UV", Vector) = (0.5, 0.5, -1, -1)
        _HoleRadius ("Corner Radius (UV y)", Float) = 0.03
        _Feather ("Edge Softness (UV y)", Float) = 0.012
        _Aspect ("Width / Height", Float) = 1.7778

        _RingColor ("Ring Colour", Color) = (0.45, 0.93, 1, 1)
        _RingOffset ("Ring Distance From Edge (UV y)", Float) = 0.008
        _RingWidth ("Ring Width (UV y)", Float) = 0.006
        _RingIntensity ("Ring Intensity", Range(0, 1)) = 0

        // uGUI plumbing so the Image behaves inside masks like any other.
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "CanUseSpriteAtlas" = "True"
        }

        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        ColorMask [_ColorMask]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color  : COLOR;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos   : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv    : TEXCOORD0;
            };

            fixed4 _Color;
            float4 _Hole;
            float  _HoleRadius;
            float  _Feather;
            float  _Aspect;
            fixed4 _RingColor;
            float  _RingOffset;
            float  _RingWidth;
            float  _RingIntensity;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color * _Color;
                return o;
            }

            // Signed distance to a rounded box of half-size b and corner radius r.
            float RoundedBox (float2 p, float2 b, float r)
            {
                float2 q = abs(p) - b + r;
                return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float2 scale = float2(_Aspect, 1.0);
                float2 p = (i.uv - _Hole.xy) * scale;
                float2 b = _Hole.zw * scale;
                float r = clamp(_HoleRadius, 0.0, max(0.0, min(b.x, b.y)));
                float d = RoundedBox(p, b, r);

                float f = max(_Feather, 1e-4);
                float dimA = i.color.a * smoothstep(-0.5 * f, 0.5 * f, d);

                float band = (d - _RingOffset) / max(_RingWidth, 1e-4);
                float ringA = exp(-band * band) * _RingIntensity * _RingColor.a;

                // Ring composited over the dim.
                float a = ringA + dimA * (1.0 - ringA);
                float3 rgb = (_RingColor.rgb * ringA + i.color.rgb * dimA * (1.0 - ringA)) / max(a, 1e-4);
                return fixed4(rgb, a);
            }
            ENDCG
        }
    }
}
