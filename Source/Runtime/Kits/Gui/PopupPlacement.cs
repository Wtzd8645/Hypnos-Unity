using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Preferred side of the anchor control.</summary>
    public enum GuiSide
    {
        Below,
        Above,
        Left,
        Right
    }

    /// <summary>Positions a popup or tooltip inside the safe area, at a screen point or beside a control.</summary>
    public readonly struct PopupPlacement
    {
        internal readonly RectTransform control;
        internal readonly Rect? controlBounds;
        internal readonly GuiSide side;
        internal readonly Vector2 position;

        /// <summary>Place the top left corner at a screen point in pixels.</summary>
        public PopupPlacement(Vector2 position) : this() => this.position = position;

        /// <summary>The control must belong to a visible interface. The opposite side is tried if necessary.</summary>
        public PopupPlacement(RectTransform control, GuiSide side = GuiSide.Below) : this()
        {
            this.control = control ? control : throw new System.ArgumentNullException(nameof(control));
            this.side = side;
        }

        private PopupPlacement(Rect bounds, GuiSide side) : this()
        {
            controlBounds = bounds;
            this.side = side;
        }

        // A popup keeps the location of the action even if the control is recycled during loading.
        internal PopupPlacement Resolve(GuiRoot root) => root && control
            ? new PopupPlacement(GuiPlacement.Bounds((RectTransform)root.transform, control), side)
            : this;
    }
}
