using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui.Effects
{
    [ExecuteAlways]
    [RequireComponent(typeof(RectTransform))]
    public abstract class UiShapeMask : MonoBehaviour, ICanvasRaycastFilter
    {
        internal static UiShapeMask FindParent(Transform child)
        {
            for (Transform parent = child.parent; parent != null; parent = parent.parent)
            {
                if (parent.TryGetComponent(out UiSoftMask soft) && soft.materials != null)
                {
                    return soft;
                }
                if (parent.TryGetComponent(out UiInverseMask inverse) && inverse.materials != null)
                {
                    return inverse;
                }
            }
            return null;
        }

        private static void Detach(Graphic graphic, MaskBinding binding)
        {
            if (graphic != null)
            {
                if (binding.Modifier != null && binding.Modifier.Binding == binding)
                {
                    binding.Modifier.Binding = null;
                }
                graphic.SetMaterialDirty();
            }
            binding.Release();
        }

        [SerializeField] private Sprite shape;

        [SerializeField, HideInInspector] private Shader graphicShader;
        [SerializeField, HideInInspector] private Shader textShader;

        private readonly List<Graphic> graphics = new();
        private readonly Dictionary<Graphic, MaskBinding> bindings = new();
        private MaskMaterials materials;
        private bool hasReportedMissingShaders;

        /// <summary>Stretched to the rectangle. A missing sprite fills the rectangle.</summary>
        public Sprite Shape
        {
            get => shape;
            set => shape = value;
        }

        internal abstract bool IsInverse { get; }

        protected void OnEnable()
        {
            // The editor applies script defaults after OnEnable when a component is first added.
            if (Application.IsPlaying(gameObject) && !InitializeMaterials())
            {
                if (!hasReportedMissingShaders)
                {
                    hasReportedMissingShaders = true;
                    Logging.Record(LogLevel.Error, Logging.HypnosCategory, GetType().Name,
                        "Missing shader references. Add it in the editor and instantiate the saved prefab.", ("Object", name));
                }
                return;
            }

            // Subscribe after the registry so layout and TMP fallback meshes are final.
            _ = CanvasUpdateRegistry.instance;
            Canvas.preWillRenderCanvases += OnBeforeLayout;
            Canvas.willRenderCanvases += OnAfterLayout;
        }

        protected void OnDisable()
        {
            Canvas.preWillRenderCanvases -= OnBeforeLayout;
            Canvas.willRenderCanvases -= OnAfterLayout;
            materials = null;
            foreach (KeyValuePair<Graphic, MaskBinding> pair in bindings)
            {
                Detach(pair.Key, pair.Value);
            }
            bindings.Clear();
        }

        public bool IsRaycastLocationValid(Vector2 screenPoint, Camera eventCamera)
        {
            return materials == null || RectTransformUtility.RectangleContainsScreenPoint(
                (RectTransform)transform, screenPoint, eventCamera) != IsInverse;
        }

        private bool InitializeMaterials()
        {
            if (graphicShader == null || textShader == null)
            {
                return false;
            }
            materials ??= new MaskMaterials(graphicShader, textShader);
            return true;
        }

        private void OnBeforeLayout()
        {
            if (InitializeMaterials())
            {
                Refresh(false);
            }
        }

        private void OnAfterLayout()
        {
            if (materials == null)
            {
                return;
            }
            Refresh(true);
            materials.UpdateShapes(this);
        }

        private void Refresh(bool isAfterLayout)
        {
            foreach (Graphic graphic in bindings.Keys)
            {
                if (graphic == null || !graphic.isActiveAndEnabled || FindParent(graphic.transform) != this)
                {
                    graphics.Add(graphic);
                }
            }
            foreach (Graphic graphic in graphics)
            {
                Detach(graphic, bindings[graphic]);
                bindings.Remove(graphic);
            }

            bool isPlaying = Application.IsPlaying(gameObject);
            GetComponentsInChildren(false, graphics);
            foreach (Graphic graphic in graphics)
            {
                if (!graphic.isActiveAndEnabled || graphic.transform == transform ||
                    (graphic is not Image && graphic is not RawImage && graphic is not UiParticle &&
                     graphic is not TMPro.TextMeshProUGUI && graphic is not TMPro.TMP_SubMeshUI))
                {
                    continue;
                }
                if (!bindings.TryGetValue(graphic, out MaskBinding binding))
                {
                    if (FindParent(graphic.transform) != this)
                    {
                        continue;
                    }
                    binding = new MaskBinding(graphic, materials);
                    bindings.Add(graphic, binding);
                }
                if (isPlaying && binding.EnsureAttached() && isAfterLayout)
                {
                    graphic.Rebuild(CanvasUpdate.PreRender);
                }
                // Even a DontSave component can leave an empty override on nested prefab instances.
                // Preview the last modifier after uGUI has applied its stencil, without editing the hierarchy.
                if (!isPlaying && isAfterLayout && graphic.canvasRenderer.materialCount > 0)
                {
                    Material preview = binding.GetModifiedMaterial(graphic.materialForRendering);
                    graphic.canvasRenderer.SetMaterial(preview, 0);
                }
            }
            graphics.Clear();
        }
    }
}
