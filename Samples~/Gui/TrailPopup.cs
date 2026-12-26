using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("TrailPopup")]
    public sealed class TrailPopup : PopupBase<System.Action<string>>
    {
        [SerializeField] private GuiButton routes;
        [SerializeField] private GuiButton close;

        private System.Action<string> onClosed;
        private string selection;

        protected override void OnParameters(System.Action<string> callback)
        {
            onClosed = callback;
            routes.onClick.AddListener(() =>
                Gui.OpenPopupAsync<RoutePopup, System.Action<string>>(this, route =>
                {
                    selection = route;
                    CloseAsync().Forget();
                }, new PopupPlacement((RectTransform)transform, GuiSide.Right)).Forget());
            close.onClick.AddListener(() => CloseAsync().Forget());
        }

        protected override void OnClose() => onClosed(selection);
    }
}
