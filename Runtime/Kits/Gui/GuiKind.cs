namespace Blanketmen.Hypnos.Gui
{
    internal enum GuiLayer
    {
        Callout,
        Hud,
        Screen,
        Floating,
        Notification,
        Tooltip
    }

    internal sealed class GuiKind
    {
        internal static readonly GuiKind Callout = new(GuiLayer.Callout) { AllowsMultiple = true, FocusesWhileEditing = true };
        internal static readonly GuiKind Hud = new(GuiLayer.Hud) { HidesWithScreen = true, FocusesWhileEditing = true };
        internal static readonly GuiKind Screen = new(GuiLayer.Screen)
        {
            AlwaysBlocks = true, TakesFocus = true, UsesStack = true
        };
        internal static readonly GuiKind Window = new(GuiLayer.Floating) { TakesFocus = true, RaisesOnPress = true };
        internal static readonly GuiKind Popup = new(GuiLayer.Floating)
        {
            TakesFocus = true, AllowsMultiple = true, GroupsWithOwner = true, AlwaysClosesOnBack = true
        };
        internal static readonly GuiKind Dialog = new(GuiLayer.Floating)
        {
            AlwaysBlocks = true, TakesFocus = true, AllowsMultiple = true
        };

        internal static readonly GuiKind Toast = new(GuiLayer.Notification) { AllowsMultiple = true, IgnoresPointers = true };
        internal static readonly GuiKind Snackbar = new(GuiLayer.Notification) { AllowsMultiple = true, IsPointerOnly = true };

        internal static readonly GuiKind Tooltip = new(GuiLayer.Tooltip)
        {
            AllowsMultiple = true, IgnoresPointers = true, ReplacesShown = true
        };

        internal readonly GuiLayer layer;

        internal bool AlwaysBlocks { get; private set; }
        internal bool GroupsWithOwner { get; private set; }
        internal bool ReplacesShown { get; private set; }
        internal bool IgnoresPointers { get; private set; }
        internal bool IsPointerOnly { get; private set; }
        internal bool NeedsHitArea => RaisesOnPress || GroupsWithOwner || IsPointerOnly;
        internal bool AlwaysClosesOnBack { get; private set; }
        internal bool RaisesOnPress { get; private set; }
        internal bool TakesFocus { get; private set; }
        internal bool FocusesWhileEditing { get; private set; }
        internal bool UsesStack { get; private set; }
        internal bool AllowsMultiple { get; private set; }
        internal bool HidesWithScreen { get; private set; }

        private GuiKind(GuiLayer layer)
        {
            this.layer = layer;
        }

        internal bool CanOwn(GuiKind child)
        {
            // A tooltip always belongs to the interface containing its control.
            if (child == Tooltip)
            {
                return true;
            }
            if (this == Hud || this == Screen || this == Window)
            {
                return child != Screen;
            }
            return child == Popup && (this == Dialog || this == Popup || this == Callout);
        }
    }
}
