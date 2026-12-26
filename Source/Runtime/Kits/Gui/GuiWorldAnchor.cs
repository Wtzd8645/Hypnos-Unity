using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    // Projects a callout after camera movement and reports changes in visibility.
    internal sealed class GuiWorldAnchor
    {
        internal readonly Transform target;
        private readonly Vector3 offset;

        internal bool IsHidden { get; private set; }

        internal GuiWorldAnchor(Transform target, Vector3 offset)
        {
            this.target = target;
            this.offset = offset;
        }

        internal bool Project(Camera camera, GuiEntry entry)
        {
            bool wasHidden = IsHidden;
            IsHidden = true;
            if (camera && camera.isActiveAndEnabled && target && target.gameObject.activeInHierarchy)
            {
                Vector3 point = camera.WorldToScreenPoint(target.position + offset);
                Vector2 resolution = EnvironmentManager.ScreenResolution;
                if (point.z > 0 && camera.pixelRect.Contains(point) &&
                    point.x >= 0 && point.y >= 0 && point.x < resolution.x && point.y < resolution.y)
                {
                    IsHidden = false;
                    RectTransform rect = (RectTransform)entry.view.transform;
                    RectTransform root = (RectTransform)rect.parent;
                    Vector2 local = GuiPlacement.Local(root, point);
                    rect.position = root.TransformPoint(local + entry.MoveOffset);
                }
            }
            return wasHidden != IsHidden;
        }
    }
}
