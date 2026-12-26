using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>A raycast target that contributes no geometry to the canvas.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class GuiNonDrawingGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vertices)
        {
            vertices.Clear();
        }
    }
}
