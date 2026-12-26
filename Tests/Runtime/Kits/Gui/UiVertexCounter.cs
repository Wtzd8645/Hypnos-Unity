using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    // CanvasRenderer.GetMesh is unavailable in Unity 2021.3.
    internal sealed class UiVertexCounter : BaseMeshEffect
    {
        public int Count { get; private set; }

        public override void ModifyMesh(VertexHelper vertices)
        {
            Count += vertices.currentVertCount;
        }
    }
}
