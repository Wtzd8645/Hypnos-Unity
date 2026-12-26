Shader "Hypnos/Gui/Masked SDF"
{
    Properties
    {
        _MainTex ("Font Atlas", 2D) = "white" {}
        _FaceColor ("Face", Color) = (1,1,1,1)
        _FaceDilate ("Dilation", Float) = 0
        _GradientScale ("Distance range", Float) = 1
        _ScaleRatioA ("Face scale", Float) = 1
        _ScaleRatioC ("Shadow scale", Float) = 1
        _WeightNormal ("Normal weight", Float) = 0
        _WeightBold ("Bold weight", Float) = 0
        _OutlineWidth ("Outline", Float) = 0
        _OutlineColor ("Outline color", Color) = (0,0,0,1)
        _OutlineSoftness ("Softness", Float) = 0
        [HideInInspector] _ShadowMode ("Underlay mode", Float) = 0
        _UnderlayColor ("Shadow", Color) = (0,0,0,0)
        _UnderlayOffsetX ("Shadow X", Float) = 0
        _UnderlayOffsetY ("Shadow Y", Float) = 0
        _UnderlayDilate ("Shadow dilation", Float) = 0
        _UnderlaySoftness ("Shadow softness", Float) = 0
        [HideInInspector] _StencilComp ("Comparison", Float) = 8
        [HideInInspector] _Stencil ("Stencil", Float) = 0
        [HideInInspector] _StencilOp ("Operation", Float) = 0
        [HideInInspector] _StencilReadMask ("Read mask", Float) = 255
        [HideInInspector] _StencilWriteMask ("Write mask", Float) = 255
        [HideInInspector] _ColorMask ("Channels", Float) = 15
        [HideInInspector] _UseUIAlphaClip ("Alpha clip", Float) = 0
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        ColorMask [_ColorMask]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "GuiCoverage.cginc"

            float4 _FaceColor, _UnderlayColor, _OutlineColor, _MainTex_TexelSize;
            float _FaceDilate, _WeightNormal, _WeightBold, _GradientScale;
            float _ScaleRatioA, _ScaleRatioC, _OutlineWidth, _OutlineSoftness;
            float _UnderlayOffsetX, _UnderlayOffsetY, _UnderlayDilate, _UnderlaySoftness;
            float _ShadowMode;

            float4 Layer(float4 color, float coverage)
            {
                float alpha = color.a * coverage;
                return float4(color.rgb * alpha, alpha);
            }

            float4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                float weight = input.uv.w < 0 ? _WeightBold : _WeightNormal;
                float edge = 0.5 - (_FaceDilate + weight * 0.25) * _ScaleRatioA * 0.5;
                float distance = tex2D(_MainTex, uv).a - edge;
                // Measure half the screen pixel's diagonal in atlas texels, including rotated glyphs.
                float2 texel = uv * _MainTex_TexelSize.zw;
                float pixel = max(0.0001, 0.5 * length(float4(ddx(texel), ddy(texel))) / _GradientScale);
                float width = pixel + _OutlineSoftness * _ScaleRatioA;
                float border = _OutlineWidth * _ScaleRatioA * 0.5;
                float outside = saturate(0.5 + (distance + border) / width);
                float inside = saturate(0.5 + (distance - border) / width);
                float4 face = _FaceColor;
                face.rgb *= input.color.rgb;
                // Both layers share the outer edge. Subpixel strokes mix with the face before coverage.
                float stroke = outside * (1 - inside) * sqrt(saturate(2 * border / width));
                float4 result = Layer(face, outside - stroke) + Layer(_OutlineColor, stroke);

                float2 offset = float2(_UnderlayOffsetX, _UnderlayOffsetY) * _MainTex_TexelSize.xy;
                float shadow = tex2D(_MainTex, uv - offset * (_ScaleRatioC * _GradientScale)).a - edge;
                shadow += 0.5 * _UnderlayDilate * _ScaleRatioC;
                float coverage = saturate(0.5 + shadow / (pixel + _UnderlaySoftness * _ScaleRatioC));
                if (_ShadowMode > 0)
                    result += Layer(_UnderlayColor, (_ShadowMode > 1 ? (1 - coverage) * outside : coverage) * (1 - result.a));

                result *= input.color.a * Coverage(input);
                AlphaClip(result.a);
                return result;
            }
            ENDCG
        }
    }
}
