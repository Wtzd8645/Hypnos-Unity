using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui.Effects
{
    /// <summary>
    /// Renders this object's particle system in Canvas order. Add one per child system.
    /// Add in the editor and save the scene or prefab. AddComponent in a player lacks
    /// the serialized defaults and reports an error once instead of rendering the effect.
    /// </summary>
    /// <remarks>
    /// Set scaling mode and gravity before enabling. Play mode uses Hierarchy, so Local and
    /// Shape no longer exclude parent or emitter scale. Edit mode previews the authored mode.
    /// World-space Force over Lifetime uses canvas units in all simulation spaces.
    /// In World simulation, Limit Velocity over Lifetime and Noise use world units.
    /// When the canvas scale changes, live Custom particles keep their pixel positions and sizes.
    /// Live World particles keep their world positions and their rendered sizes scale with the canvas.
    /// </remarks>
    [RequireComponent(typeof(RectTransform), typeof(CanvasRenderer), typeof(ParticleSystem))]
    [DisallowMultipleComponent]
    public sealed class UiParticle : MaskableGraphic
    {
        private const float ScaleTolerance = 0.00001f;

        [SerializeField, HideInInspector] private Material particleMaterial;

        private readonly List<Vector3> positions = new();
        private readonly List<Canvas> canvases = new();
        private ParticleSystem particles;
        private ParticleSystemRenderer particleRenderer;
        private ParticleSystemScalingMode authoredScaling;
        private ParticleSystem.MinMaxCurve authoredGravity;
        private float gravityScale;
        private bool hasSimulationSettings;
        private bool hasCheckedPrewarm;
        private Mesh mesh;
        private Camera overlayCamera;
        private Rect? clip;
        private bool wasRendererEnabled;
        private bool hasReportedMissingMaterial;

        public override bool raycastTarget
        {
            get => false;
            set { }
        }

        public override Material defaultMaterial => particleMaterial != null ? particleMaterial : base.defaultMaterial;

        public override Texture mainTexture
        {
            get
            {
                Material source = m_Material;
                if (source == null && particleRenderer != null)
                {
                    source = particleRenderer.sharedMaterial;
                }
                return source != null && source.mainTexture != null ? source.mainTexture : Texture2D.whiteTexture;
            }
        }

#if UNITY_EDITOR
        protected override void Reset()
        {
            base.Reset();
            ParticleSystem.MainModule main = GetComponent<ParticleSystem>().main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        }
#endif

        protected override void Awake()
        {
            base.Awake();
            particles = GetComponent<ParticleSystem>();
            particleRenderer = GetComponent<ParticleSystemRenderer>();
            wasRendererEnabled = particleRenderer != null && particleRenderer.enabled;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (particleRenderer != null)
            {
                particleRenderer.enabled = false;
            }
            if (Application.IsPlaying(gameObject) && particleMaterial == null && m_Material == null)
            {
                if (!hasReportedMissingMaterial)
                {
                    hasReportedMissingMaterial = true;
                    Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(UiParticle),
                        "Missing material. Add it in the editor and instantiate the saved prefab.", ("Object", name));
                }
                return;
            }
            if (Application.IsPlaying(gameObject) && particles != null)
            {
                ConfigureSimulation();
            }
            Canvas.willRenderCanvases += OnRender;
        }

        protected override void OnDisable()
        {
            Canvas.willRenderCanvases -= OnRender;
            if (hasSimulationSettings && particles != null)
            {
                ParticleSystem.MainModule main = particles.main;
                main.scalingMode = authoredScaling;
                main.gravityModifier = authoredGravity;
            }
            hasSimulationSettings = false;
            if (!gameObject.activeInHierarchy)
            {
                hasCheckedPrewarm = false;
            }
            base.OnDisable();
            if (mesh != null)
            {
                MaskMaterials.Destroy(mesh);
            }
            mesh = null;
            if (overlayCamera != null)
            {
                MaskMaterials.Destroy(overlayCamera.gameObject);
            }
            overlayCamera = null;
        }

        // Update before Unity advances particles. Canvas layout can also change before drawing.
        private void Update() => UpdateGravity();

        protected override void OnDestroy()
        {
            if (particleRenderer != null)
            {
                particleRenderer.enabled = wasRendererEnabled;
            }
            base.OnDestroy();
        }

        // Rendering after the Canvas rebuild avoids creating Graphic's default quad.
        protected override void UpdateGeometry() { }

        public override void SetClipRect(Rect clipRect, bool isRectValid)
        {
            base.SetClipRect(clipRect, isRectValid);
            if (!isRectValid)
            {
                clip = null;
            }
        }

        // RectMask2D runs before the current particles have been baked.
        public override void Cull(Rect clipRect, bool isRectValid) => clip = isRectValid ? clipRect : Rect.zero;

        private void CullParticles(Canvas root)
        {
            if (!clip.HasValue)
            {
                return;
            }
            Matrix4x4 toCanvas = root.transform.worldToLocalMatrix * transform.localToWorldMatrix;
            Vector2 min = Vector2.positiveInfinity;
            Vector2 max = Vector2.negativeInfinity;
            foreach (Vector3 position in positions)
            {
                Vector2 point = toCanvas.MultiplyPoint3x4(position);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            bool isCulled = clip.Value == Rect.zero || !clip.Value.Overlaps(new Rect(min, max - min));
            if (canvasRenderer.cull == isCulled)
            {
                return;
            }
            canvasRenderer.cull = isCulled;
            onCullStateChanged.Invoke(isCulled);
            OnCullingChanged();
            if (!isCulled)
            {
                Rebuild(CanvasUpdate.PreRender);
            }
        }

        private bool IsCanvasVisible()
        {
            // Graphic.canvas skips a disabled nested canvas and can return its active parent.
            GetComponentsInParent(true, canvases);
            foreach (Canvas ancestor in canvases)
            {
                if (!ancestor.isActiveAndEnabled)
                {
                    return false;
                }
            }
            return canvas != null && canvas.rootCanvas.transform.lossyScale.x != 0;
        }

        private Camera GetBakeCamera(Canvas root)
        {
            if (root.renderMode != RenderMode.ScreenSpaceOverlay && root.worldCamera != null)
            {
                return root.worldCamera;
            }
            if (root.renderMode == RenderMode.WorldSpace && Camera.main != null)
            {
                return Camera.main;
            }

            // Overlay has no camera. Its world coordinates are screen pixels.
            if (overlayCamera == null)
            {
                GameObject view = new GameObject("Camera_UiParticle") { hideFlags = HideFlags.HideAndDontSave };
                overlayCamera = view.AddComponent<Camera>();
                overlayCamera.enabled = false;
                overlayCamera.orthographic = true;
            }
            Rect screen = root.pixelRect;
            overlayCamera.orthographicSize = screen.height * 0.5f;
            overlayCamera.aspect = screen.width / screen.height;
            overlayCamera.transform.position = (Vector3)screen.center + Vector3.back * screen.height;
            return overlayCamera;
        }

        private void ConfigureSimulation()
        {
            ParticleSystem.MainModule main = particles.main;
            authoredScaling = main.scalingMode;
            authoredGravity = main.gravityModifier;
            hasSimulationSettings = true;
            gravityScale = 0;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            bool hasGravityChanged = UpdateGravity();

            // Play On Awake can complete prewarm before this component's OnEnable.
            // Toggling just the graphic must not restart an already corrected system.
            if (!hasCheckedPrewarm && main.playOnAwake && main.prewarm && main.loop &&
                particles.isPlaying && particles.particleCount > 0 &&
                (authoredScaling != ParticleSystemScalingMode.Hierarchy || hasGravityChanged))
            {
                particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                particles.Play(false);
            }
            hasCheckedPrewarm = true;
        }

        private bool UpdateGravity()
        {
            if (!hasSimulationSettings || particles == null || canvas == null)
            {
                return false;
            }
            float scale = Mathf.Abs(canvas.rootCanvas.transform.lossyScale.x);
            if (scale == 0 || Mathf.Abs(scale - gravityScale) <= ScaleTolerance * gravityScale)
            {
                return false;
            }
            gravityScale = scale;

            ParticleSystem.MinMaxCurve gravity = authoredGravity;
            switch (gravity.mode)
            {
                case ParticleSystemCurveMode.Constant:
                    gravity.constant *= scale;
                    break;
                case ParticleSystemCurveMode.TwoConstants:
                    gravity.constantMin *= scale;
                    gravity.constantMax *= scale;
                    break;
                default:
                    gravity.curveMultiplier *= scale;
                    break;
            }
            ParticleSystem.MainModule main = particles.main;
            main.gravityModifier = gravity;
            return !gravity.Equals(authoredGravity);
        }

        private void OnRender()
        {
            UpdateGravity();
            if (particleRenderer == null || particles == null || particles.particleCount == 0 ||
                particleRenderer.renderMode == ParticleSystemRenderMode.None || !IsCanvasVisible())
            {
                if (mesh != null && mesh.vertexCount != 0)
                {
                    mesh.Clear();
                    canvasRenderer.SetMesh(mesh);
                }
                return;
            }

            if (mesh == null)
            {
                mesh = new Mesh { hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
            }
            Canvas root = canvas.rootCanvas;

            Bake(GetBakeCamera(root));
            mesh.GetVertices(positions);
            Matrix4x4 toLocal = transform.worldToLocalMatrix;
            for (int i = 0; i < positions.Count; ++i)
            {
                positions[i] = toLocal.MultiplyPoint3x4(positions[i]);
            }
            CullParticles(root);
            mesh.SetVertices(positions);
            // BakeMesh stores world bounds on the submesh. SetVertices alone does not refresh them.
            for (int i = 0; i < mesh.subMeshCount; ++i)
            {
                mesh.SetSubMesh(i, mesh.GetSubMesh(i));
            }
            mesh.RecalculateBounds();
            canvasRenderer.SetMesh(mesh);
        }

        private void Bake(Camera camera)
        {
            // CanvasRenderer handles vertex color conversion.
            bool shouldConvert = particleRenderer.applyActiveColorSpace;
            try
            {
                particleRenderer.applyActiveColorSpace = false;
                particleRenderer.BakeMesh(mesh, camera, ParticleSystemBakeMeshOptions.BakeRotationAndScale |
                    ParticleSystemBakeMeshOptions.BakePosition);
            }
            finally
            {
                particleRenderer.applyActiveColorSpace = shouldConvert;
            }
        }
    }
}
