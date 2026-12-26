using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui.Effects
{
    internal sealed class MaskBinding : IMaterialModifier
    {
        private readonly Graphic graphic;
        private readonly MaskMaterials materials;
        private Material source;
        private Shader warnedShader;

        internal MaskModifier Modifier { get; private set; }

        internal MaskBinding(Graphic graphic, MaskMaterials materials)
        {
            this.graphic = graphic;
            this.materials = materials;
        }

        internal bool EnsureAttached()
        {
            if (Modifier != null && !HasLaterStencil())
            {
                return false;
            }
            if (Modifier == null)
            {
                Modifier = graphic.GetComponent<MaskModifier>();
            }
            // A later Mask would cache a stencil copy of our animated material. Keep our
            // modifier after it so the cache key includes uGUI's final stencil state.
            if (Modifier != null && HasLaterStencil())
            {
                Modifier.Binding = null;
                Object.Destroy(Modifier);
                Modifier = null;
            }
            if (Modifier == null)
            {
                Modifier = graphic.gameObject.AddComponent<MaskModifier>();
                Modifier.hideFlags = HideFlags.HideInInspector | HideFlags.DontSave;
            }
            Modifier.Binding = this;
            graphic.SetMaterialDirty();
            return true;
        }

        private bool HasLaterStencil() =>
            Modifier.Stencil == null && graphic is MaskableGraphic { isMaskingGraphic: true };

        public Material GetModifiedMaterial(Material baseMaterial)
        {
            if (baseMaterial == null)
            {
                return baseMaterial;
            }
            if (!materials.Supports(baseMaterial, graphic))
            {
                Release();
                if (warnedShader != baseMaterial.shader)
                {
                    warnedShader = baseMaterial.shader;
                    Logging.Record(LogLevel.Warning, Logging.HypnosCategory, nameof(MaskBinding),
                        "Cannot mask graphic using this shader.", ("Graphic", graphic.name), ("Shader", warnedShader.name));
                }
                return baseMaterial;
            }
            if (source != baseMaterial)
            {
                Release();
                source = baseMaterial;
                materials.Acquire(source);
            }
            return materials.Get(source);
        }

        internal void Release()
        {
            // A stencil material can have lost its native object before the modifier is notified.
            if (ReferenceEquals(source, null))
            {
                return;
            }
            materials.Release(source);
            source = null;
        }
    }
}
