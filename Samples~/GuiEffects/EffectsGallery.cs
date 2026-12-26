using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Blanketmen.Hypnos.Gui.Effects;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Samples.GuiEffects
{
    [RequireComponent(typeof(Camera))]
    public sealed class EffectsGallery : MonoBehaviour
    {
        private static readonly Color Ink = new Color32(241, 246, 254, 255);
        private static readonly Color Muted = new Color32(166, 185, 213, 255);
        private static readonly Color Mint = new Color32(100, 237, 204, 255);
        private static readonly Color Panel = new Color32(24, 36, 58, 255);
        private static readonly Color Source = new Color(0.91f, 0.28f, 0.09f);
        private static readonly Color Destination = new Color(0.09f, 0.22f, 0.52f);

        private static RectTransform Box(Transform parent, string name, float x, float y, float width, float height)
        {
            RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, -y);
            return rect;
        }

        private static Image Patch(Transform parent, string name, float x, float y, float width, float height, Color color)
        {
            Image image = Box(parent, name, x, y, width, height).gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static UiText Label(Transform parent, string name, string text, float x, float y, float width,
            float size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Left)
        {
            UiText label = Box(parent, name, x, y, width, size * 1.4f).gameObject.AddComponent<UiText>();
            label.fontSize = size;
            label.alignment = alignment;
            label.raycastTarget = false;
            label.color = color;
            label.text = text;
            return label;
        }

        private static Color Reference(UiBlendMode mode, float alpha)
        {
            Color foreground = Source * alpha;
            Color result = mode switch
            {
                UiBlendMode.Additive => foreground + Destination,
                UiBlendMode.Screen => foreground + Destination * (Color.white - foreground),
                UiBlendMode.Multiply => Color.Lerp(Destination, Destination * Source, alpha),
                UiBlendMode.MultiplyDouble => Color.Lerp(Destination, 2 * Destination * Source, alpha),
                UiBlendMode.Overlay => Destination * foreground + Destination,
                _ => foreground + Destination * (1 - alpha)
            };
            result.a = 1;
            return result;
        }

        [SerializeField] private RenderPipelineAsset pipeline;
        [SerializeField] private Material graphicMaterial;
        [SerializeField] private UiSoftMask softMaskPrefab;
        [SerializeField] private UiInverseMask inverseMaskPrefab;
        [SerializeField] private UiParticle particlePrefab;
        [SerializeField] private UiSpriteCrop cropPrefab;

        private readonly List<Object> owned = new();
        private readonly List<RectTransform> movingContents = new();
        private readonly List<UiShapeMask> animatedMasks = new();
        private readonly List<CanvasGroup> blends = new();
        private readonly List<Image> references = new();
        private RenderPipelineAsset previousPipeline;
        private RectTransform page;
        private TMP_FontAsset primary;
        private Sprite aperture;
        private Sprite artwork;
        private Material sparks;
        private Canvas particleCanvas;
        private UiText visibility;
        private float elapsed;

        private void Awake()
        {
            previousPipeline = QualitySettings.renderPipeline;
            if (GraphicsSettings.currentRenderPipeline == null)
            {
                QualitySettings.renderPipeline = pipeline;
            }

            Canvas canvas = Box(transform, "Canvas_Gallery", 0, 0, 1440, 900).gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = GetComponent<Camera>();
            canvas.planeDistance = 100;
            CanvasScaler scaler = canvas.gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440, 900);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            page = Box(canvas.transform, "Panel_Gallery", 0, 0, 1440, 900);

            CreateAssets();
            Label(page, "Title_Gallery", "<b>Hypnos</b>   /   UI effects", -354, -395, 640, 36, Ink);
            Label(page, "Label_Pipeline", "URP     /     LINEAR     /     01", 464, -392, 414, 17, Mint, TextAlignmentOptions.Right);
            Patch(page, "Separator_Header", 0, -350, 1340, 2, Panel);
            DrawBlends();
            DrawMasks();
            DrawCrop();
            DrawParticles();
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float phase = elapsed * 1.4f;
            for (int i = 0; i < animatedMasks.Count; ++i)
            {
                RectTransform mask = (RectTransform)animatedMasks[i].transform;
                mask.anchoredPosition = new Vector2(50 * Mathf.Sin(phase), 0);
                mask.localRotation = Quaternion.Euler(0, 0, 18 * Mathf.Cos(phase));
                mask.localScale = Vector3.one * (1 + 0.14f * Mathf.Sin(phase * 2));
                mask.sizeDelta = new Vector2(195 + 45 * Mathf.Cos(phase), 140);
                movingContents[i].position = mask.parent.position;
                movingContents[i].rotation = mask.parent.rotation;
            }

            // Briefly release the two moving masks, then fade the blends alongside their references.
            float cycle = elapsed % 12;
            foreach (UiShapeMask mask in animatedMasks)
            {
                mask.enabled = cycle < 5 || cycle >= 7;
            }
            float opacity = 1 - Mathf.Clamp01(2 - Mathf.Abs(cycle - 10));
            if (!Mathf.Approximately(blends[0].alpha, opacity))
            {
                for (int i = 0; i < blends.Count; ++i)
                {
                    blends[i].alpha = opacity;
                    for (int step = 0; step < 3; ++step)
                    {
                        references[i * 3 + step].color = Reference((UiBlendMode)i, step * 0.5f * opacity).gamma;
                    }
                }
            }

            bool isVisible = elapsed % 6 < 4.5f;
            if (particleCanvas.enabled != isVisible)
            {
                particleCanvas.enabled = isVisible;
                visibility.text = isVisible ? "CANVAS ON" : "CANVAS OFF";
            }
        }

        private void OnDestroy()
        {
            if (QualitySettings.renderPipeline == pipeline)
            {
                QualitySettings.renderPipeline = previousPipeline;
            }
            // TMP destroys the font's material and any attached atlases. Only the material belongs to the copy.
            if (primary != null)
            {
                primary.atlasTextures = null;
            }
            foreach (Object resource in owned)
            {
                Destroy(resource);
            }
        }

        private T Own<T>(T resource) where T : Object
        {
            owned.Add(resource);
            return resource;
        }

        private void CreateAssets()
        {
            // Force the second glyph through TMP's fallback path without modifying the installed font.
            TMP_FontAsset fallback = TMP_Settings.defaultFontAsset;
            primary = Own(Instantiate(fallback));
            Material lettering = new Material(fallback.material);
            primary.material = lettering;
            primary.name = "Gallery primary";
            primary.characterTable.RemoveAll(character => character.unicode == 'B');
            primary.ReadFontAssetDefinition();
            primary.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            lettering.EnableKeyword("OUTLINE_ON");
            lettering.EnableKeyword("UNDERLAY_ON");
            lettering.SetFloat("_OutlineWidth", 0.16f);
            lettering.SetColor("_OutlineColor", new Color32(13, 27, 57, 255));
            lettering.SetFloat("_UnderlayOffsetX", 0.65f);
            lettering.SetFloat("_UnderlayOffsetY", -0.8f);
            lettering.SetColor("_UnderlayColor", new Color32(245, 95, 67, 255));

            Texture2D atlas = Own(new Texture2D(512, 128, TextureFormat.RGBA32, false));
            for (int y = 0; y < 128; ++y)
            {
                for (int x = 0; x < 256; ++x)
                {
                    float u = (x + 0.5f) / 256;
                    float v = (y + 0.5f) / 128;
                    float radius = new Vector2(u - 0.5f, v - 0.5f).magnitude * 2;
                    atlas.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(0, 1, (1 - radius) * 3)));
                    float wave = Mathf.Sin(11 * u + v * 3);
                    Color sky = Color.Lerp(new Color32(41, 96, 217, 255), Mint, u);
                    Color coral = new Color32(255, 121, 82, 255);
                    Color pixel = v < 0.4f + 0.2f * wave ? coral : sky;
                    if (v < 0.25f + 0.15f * Mathf.Sin(8 * u + 3 * v))
                    {
                        pixel = new Color32(85, 60, 175, 255);
                    }
                    if (new Vector2(u * 2 - 1.5f, v - 0.69f).magnitude < 0.16f)
                    {
                        pixel = new Color32(255, 226, 126, 255);
                    }
                    atlas.SetPixel(x + 256, y, pixel);
                }
            }
            atlas.Apply();
            aperture = Own(Sprite.Create(atlas, new Rect(0, 0, 256, 128), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect));
            artwork = Own(Sprite.Create(atlas, new Rect(256, 0, 256, 128), Vector2.one * 0.5f, 100, 0, SpriteMeshType.FullRect));
            Texture2D sheet = Own(new Texture2D(64, 32, TextureFormat.RGBA32, false));
            for (int y = 0; y < 32; ++y)
            {
                for (int x = 0; x < 64; ++x)
                {
                    Vector2 point = new Vector2(x % 32 - 15.5f, y - 15.5f);
                    float distance = x < 32 ? point.magnitude : Mathf.Abs(point.x) + Mathf.Abs(point.y);
                    sheet.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(14 - distance)));
                }
            }
            sheet.Apply();
            sparks = Own(new Material(graphicMaterial) { mainTexture = sheet });
        }

        private void DrawBlends()
        {
            Transform panel = Patch(page, "Panel_Blends", -355, -55, 630, 530, Panel).transform;
            Label(panel, "Heading_Blends", "01    BLEND MODES", -119, -225, 340, 19, Mint);
            Label(panel, "Caption_Alpha", "Alpha   0   /   0.5   /   1", 169, -225, 230, 17, Muted, TextAlignmentOptions.Right);
            Label(panel, "Label_Shader", "SHADER", 12, -168, 180, 15, Muted, TextAlignmentOptions.Center);
            Label(panel, "Label_Reference", "FORMULA", 200, -168, 180, 15, Muted, TextAlignmentOptions.Center);
            string[] names = { "Normal", "Premultiplied", "Additive", "Screen", "Multiply", "Double multiply", "Overlay" };
            for (int row = 0; row < names.Length; ++row)
            {
                UiBlendMode mode = (UiBlendMode)row;
                RectTransform line = Box(panel, "Group_" + mode, 0, -126 + row * 56, 600, 48);
                Label(line, "Label_Mode", names[row], -189, 0, 202, 20, Ink);
                Patch(line, "Background_Blend", 12, 0, 168, 40, Destination.gamma);
                Texture2D pixels = Own(new Texture2D(3, 1, TextureFormat.RGBA32, false, true) { filterMode = FilterMode.Point });
                for (int step = 0; step < 3; ++step)
                {
                    float alpha = step * 0.5f;
                    Color source = mode == UiBlendMode.Premultiplied ? Source * alpha : Source;
                    source.a = alpha;
                    pixels.SetPixel(step, 0, source);
                    references.Add(Patch(line, "Image_Reference" + step, 144 + step * 56, 0, 56, 40,
                        Reference(mode, alpha).gamma));
                }
                pixels.Apply();
                Material material = Own(new Material(graphicMaterial));
                UiGraphicShader.SetBlendMode(material, mode);
                RawImage strip = Box(line, "Image_Blend", 12, 0, 168, 40).gameObject.AddComponent<RawImage>();
                blends.Add(strip.gameObject.AddComponent<CanvasGroup>());
                strip.texture = pixels;
                strip.material = material;
            }
        }

        private void DrawMasks()
        {
            Label(page, "Heading_Masks", "02    ATLAS MASKS", 179, -293, 330, 19, Mint);
            Label(page, "Caption_Masks", "B uses the fallback font", 494, -293, 340, 17, Muted, TextAlignmentOptions.Right);
            for (int i = 0; i < 4; ++i)
            {
                bool isInverse = i >= 2;
                bool isMoving = i % 2 == 1;
                Transform panel = Patch(page, "Panel_Mask" + i, isMoving ? 513 : 167,
                    isInverse ? 93 : -146, 315, 219, Panel).transform;
                string title = (isInverse ? "Inverse" : "Soft") + (isMoving ? "   /   moving" : "   /   still");
                Label(panel, "Heading_Mask", title, 0, -80, 274, 20, Ink);
                Image stencil = Patch(panel, "Container_Stencil", 0, 21, 280, 143, Color.white);
                stencil.gameObject.AddComponent<Mask>().showMaskGraphic = false;
                RectTransform clip = Box(stencil.transform, "Container_Clip", 0, 0, 300, 132);
                clip.gameObject.AddComponent<RectMask2D>();
                clip.gameObject.AddComponent<CanvasGroup>().alpha = 0.94f;
                UiShapeMask prefab = isInverse ? inverseMaskPrefab : softMaskPrefab;
                UiShapeMask effect = Instantiate(prefab, clip, false);
                effect.name = prefab.name;
                effect.Shape = aperture;
                UiText font = effect.GetComponentInChildren<UiText>();
                if (isMoving)
                {
                    animatedMasks.Add(effect);
                    movingContents.Add((RectTransform)font.transform.parent);
                }
                effect.GetComponentInChildren<Image>().sprite = artwork;
                font.font = primary;
                font.fontSharedMaterial = primary.material;
                Emit(effect.GetComponentInChildren<UiParticle>(), isMoving, 19);
            }
        }

        private void DrawCrop()
        {
            Transform panel = Patch(page, "Panel_Crop", -355, 321, 630, 172, Panel).transform;
            Label(panel, "Heading_Crop", "03    GRAYSCALE  +  CROP", -85, -52, 410, 19, Mint);
            Label(panel, "Caption_Crop", "0   /   50   /   100%", 184, -52, 202, 17, Muted, TextAlignmentOptions.Right);
            for (int i = 0; i < 3; ++i)
            {
                Transform frame = Patch(panel, "Background_Frame" + i, -196 + i * 196, 20, 184, 90, Color.black).transform;
                Image image = Instantiate(cropPrefab, frame, false).GetComponent<Image>();
                image.name = cropPrefab.name;
                image.sprite = artwork;
                Material material = Own(new Material(graphicMaterial));
                material.SetFloat("_Grayscale", i * 0.5f);
                material.SetFloat("_Width", 1 - 0.1f * i);
                material.SetFloat("_Height", 1 - 0.15f * i);
                image.material = material;
            }
        }

        private void DrawParticles()
        {
            Transform panel = Patch(page, "Panel_Particles", 340, 321, 660, 172, Panel).transform;
            Label(panel, "Heading_Particles", "04    PARENT  +  CHILD PARTICLES", -81, -52, 450, 19, Mint);
            visibility = Label(panel, "Indicator_Canvas", "CANVAS ON", 206, -52, 190, 17, Muted, TextAlignmentOptions.Right);
            Patch(panel, "Background_Track", 0, 20, 610, 82, new Color32(44, 63, 94, 255));
            particleCanvas = Box(panel, "Canvas_Particles", 0, 20, 610, 82).gameObject.AddComponent<Canvas>();
            Transform parent = Particles(particleCanvas.transform, "Decoration_Circles", -141, true, 25);
            Particles(parent, "Decoration_Diamonds", 282, true, 25);
            Patch(panel, "Separator_Foreground", 0, 20, 610, 3, Ink);
        }

        private Transform Particles(Transform parent, string name, float x, bool isMoving, int count)
        {
            UiParticle graphic = Instantiate(particlePrefab, parent, false);
            graphic.name = name;
            graphic.rectTransform.anchoredPosition = new Vector2(x, 0);
            Emit(graphic, isMoving, count);
            return graphic.transform;
        }

        private void Emit(UiParticle graphic, bool isMoving, int count)
        {
            ParticleSystem system = graphic.GetComponent<ParticleSystem>();
            ParticleSystem.TextureSheetAnimationModule sheet = system.textureSheetAnimation;
            sheet.frameOverTime = isMoving ? new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0, 1, 1))
                : new ParticleSystem.MinMaxCurve(0.75f);
            graphic.material = sparks;
            for (int i = 0; i < count; ++i)
            {
                system.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(i * 270f / count - 129, Mathf.Sin(i * 17) * 32, 0),
                    velocity = Vector3.zero,
                    startLifetime = 18000,
                    startSize = 6 + i % 5 * 3,
                    rotation = i * 15,
                    angularVelocity = isMoving ? 35 : 0,
                    startColor = i % 2 == 0 ? new Color32(255, 188, 65, 255) : Ink
                }, 1);
            }
            if (isMoving)
            {
                system.Play(false);
            }
        }
    }
}
