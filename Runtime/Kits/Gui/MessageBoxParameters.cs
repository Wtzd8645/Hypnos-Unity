namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Supply at least one button, in choice order. The title may be omitted.</summary>
    public readonly struct MessageBoxParameters
    {
        internal readonly MessageBoxText? title;
        internal readonly MessageBoxText message;
        internal readonly MessageBoxText[] buttons;

        public MessageBoxParameters(MessageBoxText message, MessageBoxText[] buttons, MessageBoxText? title = null)
        {
            this.title = title;
            this.message = message;
            this.buttons = (MessageBoxText[])buttons?.Clone();
        }
    }
}
