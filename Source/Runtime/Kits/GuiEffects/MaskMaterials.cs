using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Sprites;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Gui.Effects
{
    // Each mask owns its cache. uGUI has already distinguished stencil states in the source material.
    internal sealed class MaskMaterials
    {
        private const string SpriteShader = "TextMeshPro/Sprite";

        // Match the eight stencil levels supported by uGUI.
        private static readonly Slot[] Slots = new Slot[8];

        private readonly struct Slot
        {
            internal readonly int Texture;
            internal readonly int Matrix;
            internal readonly int UV;
            internal readonly int Info;

            internal Slot(int index)
            {
                Texture = Shader.PropertyToID("_Shape" + index);
                Matrix = Shader.PropertyToID("_WorldToShape" + index);
                UV = Shader.PropertyToID("_ShapeUV" + index);
                Info = Shader.PropertyToID("_ShapeInfo" + index);
            }
        }

        private sealed class Entry
        {
            internal Material material;
            internal int uses;
        }

        static MaskMaterials()
        {
            for (int i = 0; i < Slots.Length; ++i)
            {
                Slots[i] = new Slot(i);
            }
        }

        internal static void Destroy(Object resource)
        {
            if (Application.isPlaying)
            {
                Object.Destroy(resource);
            }
            else
            {
                Object.DestroyImmediate(resource);
            }
        }

        private readonly Dictionary<Material, Entry> entries = new();
        private readonly Shader graphicShader;
        private readonly Shader textShader;

        internal MaskMaterials(Shader graphicShader, Shader textShader)
        {
            this.graphicShader = graphicShader;
            this.textShader = textShader;
        }

        internal bool Supports(Material source, Graphic graphic)
        {
            if (graphic is TMP_SubMeshUI && source.shader.name == SpriteShader)
            {
                return true;
            }
            if (graphic is TextMeshProUGUI or TMP_SubMeshUI)
            {
                return source.shader == textShader ||
                    source.shader.name.StartsWith("TextMeshPro/") && source.HasProperty("_GradientScale");
            }
            return source.shader == Graphic.defaultGraphicMaterial.shader || source.shader == graphicShader;
        }

        internal void Acquire(Material source)
        {
            if (!entries.TryGetValue(source, out Entry entry))
            {
                Shader shader = source.HasProperty("_GradientScale") ? textShader : graphicShader;
                entry = new Entry
                {
                    material = new Material(source) { shader = shader, hideFlags = HideFlags.HideAndDontSave }
                };
                if (source.shader.name == SpriteShader)
                {
                    entry.material.SetFloat("_Source", (float)BlendMode.SrcAlpha);
                }
                entries.Add(source, entry);
            }
            ++entry.uses;
        }

        internal Material Get(Material source) => entries[source].material;

        private void RefreshSource(Material source, Material result)
        {
            result.CopyMatchingPropertiesFromMaterial(source);
            if (source.shader != textShader && source.HasProperty("_GradientScale"))
            {
                result.SetFloat("_ShadowMode", source.IsKeywordEnabled("UNDERLAY_ON") ? 1 :
                    source.IsKeywordEnabled("UNDERLAY_INNER") ? 2 : 0);
            }
        }

        internal void Release(Material source)
        {
            Entry entry = entries[source];
            if (--entry.uses == 0)
            {
                entries.Remove(source);
                Destroy(entry.material);
            }
        }

        internal void UpdateShapes(UiShapeMask mask)
        {
            if (entries.Count == 0)
            {
                return;
            }
            int count = 0;
            while (mask != null && count < Slots.Length)
            {
                UpdateShape(Slots[count++], mask);
                mask = UiShapeMask.FindParent(mask.transform);
            }
            // Changing a shared material's properties does not invalidate the Graphics using it.
            foreach (KeyValuePair<Material, Entry> pair in entries)
            {
                if (pair.Key != null)
                {
                    RefreshSource(pair.Key, pair.Value.material);
                }
                pair.Value.material.SetFloat("_MaskCount", count);
            }
        }

        private void UpdateShape(Slot slot, UiShapeMask mask)
        {
            RectTransform transform = (RectTransform)mask.transform;
            Rect rect = transform.rect;
            Sprite sprite = mask.Shape;
            Texture texture = sprite != null ? sprite.texture : Texture2D.whiteTexture;
            Vector4 uv = sprite != null ? DataUtility.GetOuterUV(sprite) : new Vector4(0, 0, 1, 1);
            Vector4 info = new Vector4(0.5f / texture.width, 0.5f / texture.height, mask.IsInverse ? -1 : 1, 0);
            if (sprite != null)
            {
                Vector4 padding = DataUtility.GetPadding(sprite);
                Vector2 scale = rect.size / sprite.rect.size;
                rect.min += new Vector2(padding.x, padding.y) * scale;
                rect.max -= new Vector2(padding.z, padding.w) * scale;
            }

            Matrix4x4 matrix = Matrix4x4.Scale(new Vector3(1 / Mathf.Max(rect.width, 0.0001f),
                1 / Mathf.Max(rect.height, 0.0001f), 1)) *
                Matrix4x4.Translate(-rect.min) * transform.worldToLocalMatrix;
            if (sprite != null && sprite.packed)
            {
                SpritePackingRotation rotation = sprite.packingRotation;
                bool isFlippedX = rotation is SpritePackingRotation.FlipHorizontal or SpritePackingRotation.Rotate180;
                bool isFlippedY = rotation is SpritePackingRotation.FlipVertical or SpritePackingRotation.Rotate180;
                matrix = Matrix4x4.Translate(new Vector3(isFlippedX ? 1 : 0, isFlippedY ? 1 : 0, 0)) *
                    Matrix4x4.Scale(new Vector3(isFlippedX ? -1 : 1, isFlippedY ? -1 : 1, 1)) * matrix;
            }

            foreach (Entry entry in entries.Values)
            {
                Material material = entry.material;
                material.SetMatrix(slot.Matrix, matrix);
                material.SetVector(slot.UV, uv);
                material.SetVector(slot.Info, info);
                material.SetTexture(slot.Texture, texture);
            }
        }
    }
}
