using System;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>GuiText calls it only on Unity's main thread, where Changed must also be raised.</summary>
    public interface ITextSource
    {
        /// <summary>Raise once GetText returns the new text, such as after a language switch.</summary>
        event Action Changed;

        /// <summary>
        /// Never returns null. An ID without a translation returns the ID itself as text.
        /// ID 0 means that no translation is set, so do not assign it to one.
        /// </summary>
        string GetText(uint id);
    }
}
