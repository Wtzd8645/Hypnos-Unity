using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    // The parent layout caps the panel at the safe area's height. Short prompts need no empty space.
    internal sealed class MessageBoxScrollRect : ScrollRect
    {
        public override int layoutPriority => 1;
        public override float preferredHeight => content ? LayoutUtility.GetPreferredHeight(content) : 0f;
    }
}
