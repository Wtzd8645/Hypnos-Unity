using Blanketmen.Hypnos.Gui;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Routes")]
    public sealed class RoutePopup : PopupBase<System.Action<string>>
    {
        [SerializeField] private UiButton coast;
        [SerializeField] private UiButton forest;

        protected override void OnParameters(System.Action<string> select)
        {
            coast.onClick.AddListener(() => select("Coast"));
            forest.onClick.AddListener(() => select("Forest"));
        }
    }
}
