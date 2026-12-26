using UnityEngine;
using UnityEngine.EventSystems;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Place on a raycastable graphic inside a snackbar, outside any Selectable.</summary>
    public sealed class GuiSnackbarAction : MonoBehaviour, IPointerClickHandler
    {
        void IPointerClickHandler.OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left &&
                GetComponentInParent<GuiInterface>() is ISnackbar snackbar)
            {
                snackbar.OnAction();
            }
        }
    }
}
