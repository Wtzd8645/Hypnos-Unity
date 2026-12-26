using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui.Effects
{
    [AddComponentMenu("")]
    internal sealed class MaskModifier : MonoBehaviour, IMaterialModifier
    {
        internal MaskBinding Binding { get; set; }
        internal Mask Stencil { get; private set; }

        private void Awake() => Stencil = GetComponent<Mask>();

        private void OnDisable() => Binding?.Release();

        public Material GetModifiedMaterial(Material baseMaterial)
        {
            return Binding != null && isActiveAndEnabled ? Binding.GetModifiedMaterial(baseMaterial) : baseMaterial;
        }
    }
}
