using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Use interactable to disable a tab without changing the current page.</summary>
    public sealed class GuiTab : Selectable, IPointerClickHandler, ISubmitHandler
    {
        internal event Action<GuiTab> Triggered;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                Trigger();
            }
        }

        public void OnSubmit(BaseEventData eventData) => Trigger();

        private void Trigger()
        {
            if (IsActive() && IsInteractable())
            {
                Triggered?.Invoke(this);
            }
        }
    }
}
