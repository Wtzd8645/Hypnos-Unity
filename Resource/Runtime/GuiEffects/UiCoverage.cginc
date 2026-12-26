#include "UnityCG.cginc"
#if UNITY_VERSION >= 600030
    #include "UnityUI.cginc"
    int _UIVertexColorAlwaysGammaSpace;
#endif

sampler2D _MainTex;
float4 _ClipRect;
float _MaskCount;

#define DECLARE_SHAPE(n) \
    sampler2D _Shape##n; \
    float4x4 _WorldToShape##n; \
    float4 _ShapeUV##n; \
    float4 _ShapeInfo##n;

DECLARE_SHAPE(0)
DECLARE_SHAPE(1)
DECLARE_SHAPE(2)
DECLARE_SHAPE(3)
DECLARE_SHAPE(4)
DECLARE_SHAPE(5)
DECLARE_SHAPE(6)
DECLARE_SHAPE(7)
float _UIMaskSoftnessX, _UIMaskSoftnessY;

struct Varyings
{
    float4 position : SV_POSITION;
    float4 uv : TEXCOORD0;
    float4 color : COLOR;
    float4 world : TEXCOORD1;
    float2 localPos : TEXCOORD2;
};

Varyings Vertex(float4 position : POSITION, float4 uv : TEXCOORD0, float4 color : COLOR)
{
    Varyings output;
    output.position = UnityObjectToClipPos(position);
    output.uv = uv;
    output.color = color;
    #if UNITY_VERSION >= 600030 && !defined(UNITY_COLORSPACE_GAMMA)
        if (_UIVertexColorAlwaysGammaSpace)
            output.color.rgb = UIGammaToLinear(color.rgb);
    #endif
    output.localPos = position.xy;
    output.world = mul(unity_ObjectToWorld, position);
    return output;
}

float ShapeAlpha(sampler2D shape, float2 uv, float4 atlas, float4 info)
{
    float2 sampleUV = lerp(atlas.xy, atlas.zw, uv);
    // Keep the bilinear footprint inside the sprite, including at its outermost pixel.
    sampleUV = clamp(sampleUV, atlas.xy + info.xy, atlas.zw - info.xy);
    float amount = tex2Dlod(shape, float4(sampleUV, 0, 0)).a;
    if (any(uv < 0) || any(uv > 1)) amount = 0;
    return info.z > 0 ? amount : 1 - amount;
}

#define APPLY_SHAPE(n) \
    if (_MaskCount > n) alpha *= ShapeAlpha(_Shape##n, mul(_WorldToShape##n, input.world).xy, _ShapeUV##n, _ShapeInfo##n);

float Coverage(Varyings input)
{
    float alpha = 1;
    #ifdef UNITY_UI_CLIP_RECT
        float2 margin = min(input.localPos - _ClipRect.xy, _ClipRect.zw - input.localPos);
        float2 fade = float2(_UIMaskSoftnessX, _UIMaskSoftnessY) * 0.5 + 1;
        float2 clipAmount = saturate(margin / (fade * max(0.00001, fwidth(input.localPos))));
        alpha *= clipAmount.x * clipAmount.y;
    #endif
    APPLY_SHAPE(0)
    APPLY_SHAPE(1)
    APPLY_SHAPE(2)
    APPLY_SHAPE(3)
    APPLY_SHAPE(4)
    APPLY_SHAPE(5)
    APPLY_SHAPE(6)
    APPLY_SHAPE(7)
    return alpha;
}

void AlphaClip(float alpha)
{
    #ifdef UNITY_UI_ALPHACLIP
        clip(alpha - 0.001);
    #endif
}
