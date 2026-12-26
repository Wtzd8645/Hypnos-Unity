using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blanketmen.Hypnos.Gui
{
    public static class GuiGraphicShader
    {
        /// <summary>Configures a caller-owned Hypnos/Gui/Graphic material. Premultiplied requires premultiplied RGB.</summary>
        public static void SetBlendMode(Material material, GuiBlendMode mode)
        {
            (BlendMode source, BlendMode destination) = mode switch
            {
                GuiBlendMode.Normal or GuiBlendMode.Premultiplied => (BlendMode.One, BlendMode.OneMinusSrcAlpha),
                GuiBlendMode.Additive => (BlendMode.One, BlendMode.One),
                GuiBlendMode.Screen => (BlendMode.One, BlendMode.OneMinusSrcColor),
                GuiBlendMode.Multiply => (BlendMode.DstColor, BlendMode.Zero),
                GuiBlendMode.MultiplyDouble => (BlendMode.DstColor, BlendMode.SrcColor),
                GuiBlendMode.Overlay => (BlendMode.DstColor, BlendMode.One),
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
            material.SetFloat("_Mode", (float)mode);
            material.SetFloat("_Source", (float)source);
            material.SetFloat("_Destination", (float)destination);
        }
    }
}
