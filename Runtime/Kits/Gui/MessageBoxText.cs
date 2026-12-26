namespace Blanketmen.Hypnos.Gui
{
    /// <summary>A literal string or a text identifier that follows language changes.</summary>
    public readonly struct MessageBoxText
    {
        public static implicit operator MessageBoxText(string text) => new MessageBoxText(text);

        private readonly string text;
        private readonly uint? id;
        private readonly string[] arguments;

        private MessageBoxText(string text) : this() => this.text = text;

        public MessageBoxText(uint id, params string[] arguments) : this()
        {
            this.id = id;
            this.arguments = (string[])arguments?.Clone();
        }

        internal void Apply(UiText label)
        {
            if (id.HasValue)
            {
                label.SetI18nText(id.Value, arguments);
            }
            else
            {
                label.text = text;
            }
        }
    }
}
