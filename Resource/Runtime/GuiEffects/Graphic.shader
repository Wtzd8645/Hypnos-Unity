Shader "Hypnos/UI/Graphic"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _Mode ("Blend", Float) = 0
        [HideInInspector] _Source ("Source", Float) = 1
        [HideInInspector] _Destination ("Destination", Float) = 10
        _Grayscale ("Grayscale", Range(0,1)) = 0
        _Width ("Width from left", Range(0,1)) = 1
        _Height ("Height from top", Range(0,1)) = 1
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
        Blend [_Source] [_Destination], One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex Vertex
            #pragma fragment Fragment
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UiCoverage.cginc"
            float4 _Color, _TextureSampleAdd;
            float _Mode, _Grayscale, _Width, _Height, _Source;

            float4 Fragment(Varyings input) : SV_Target
            {
                float2 uv = input.uv.xy;
                float2 fraction = input.uv.z >= 1 ? input.uv.zw - 1 : uv;
                float4 sampleColor = tex2D(_MainTex, uv) + _TextureSampleAdd;
                float4 tint = input.color * _Color;
                float opacity = tint.a * Coverage(input);
                if ((_Width < 1 && fraction.x >= _Width) || (_Height < 1 && 1 - fraction.y >= _Height))
                    opacity = 0;
                float alpha = sampleColor.a * opacity;
                AlphaClip(alpha);
                float3 rgb = sampleColor.rgb * tint.rgb;
                // TMP sprites use SrcAlpha. Preserve their blend precision at translucent edges.
                const float SrcAlpha = 5;
                if (_Source == SrcAlpha) return float4(rgb, alpha);
                rgb = lerp(rgb, dot(rgb, float3(0.2126, 0.7152, 0.0722)), _Grayscale);

                // Multiply interpolates from white. Symmetric DstColor/SrcColor blending doubles
                // both terms, so half gray is the neutral source for double multiply.
                if (_Mode == 4) rgb = lerp(1.0, rgb, alpha);
                else if (_Mode == 5) rgb = lerp(0.5, rgb, alpha);
                else rgb *= (_Mode == 1 && sampleColor.a > 0) ? opacity : alpha;
                return float4(rgb, alpha);
            }
            ENDCG
        }
    }
    CustomEditor "Blanketmen.Hypnos.Gui.Effects.Editor.UiGraphicShaderInspector"
}
