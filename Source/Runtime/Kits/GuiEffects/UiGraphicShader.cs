using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blanketmen.Hypnos.Gui.Effects
{
    public static class UiGraphicShader
    {
        /// <summary>Configures a caller-owned Hypnos/UI/Graphic material. Premultiplied requires premultiplied RGB.</summary>
        public static void SetBlendMode(Material material, UiBlendMode mode)
        {
            (BlendMode source, BlendMode destination) = mode switch
            {
                UiBlendMode.Normal or UiBlendMode.Premultiplied => (BlendMode.One, BlendMode.OneMinusSrcAlpha),
                UiBlendMode.Additive => (BlendMode.One, BlendMode.One),
                UiBlendMode.Screen => (BlendMode.One, BlendMode.OneMinusSrcColor),
                UiBlendMode.Multiply => (BlendMode.DstColor, BlendMode.Zero),
                UiBlendMode.MultiplyDouble => (BlendMode.DstColor, BlendMode.SrcColor),
                UiBlendMode.Overlay => (BlendMode.DstColor, BlendMode.One),
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
            material.SetFloat("_Mode", (float)mode);
            material.SetFloat("_Source", (float)source);
            material.SetFloat("_Destination", (float)destination);
        }
    }
}
