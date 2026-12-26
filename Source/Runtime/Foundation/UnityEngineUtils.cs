using UnityEngine;

namespace Blanketmen.Hypnos
{
    public static class UnityEngineUtils
    {
        public static void SetAllRendererEnabled(GameObject go, bool enabled)
        {
            Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
            foreach (Renderer renderer in renderers)
            {
                renderer.enabled = enabled;
            }
        }
    }
}