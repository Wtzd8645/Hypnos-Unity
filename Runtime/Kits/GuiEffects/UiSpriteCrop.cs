using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui.Effects
{
    /// <summary>Add to an Image to measure Graphic shader crop fractions in the image rectangle within an atlas.</summary>
    [RequireComponent(typeof(Image))]
    [DisallowMultipleComponent]
    public sealed class UiSpriteCrop : BaseMeshEffect
    {
        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive())
            {
                return;
            }
            Rect rect = graphic.GetPixelAdjustedRect();
            UIVertex vertex = default;
            for (int i = 0; i < vertices.currentVertCount; ++i)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                Vector2 offset = Rect.PointToNormalized(rect, vertex.position);
                // Reserve zero for graphics using the full texture.
                vertex.uv0.z = 1 + offset.x;
                vertex.uv0.w = 1 + offset.y;
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
