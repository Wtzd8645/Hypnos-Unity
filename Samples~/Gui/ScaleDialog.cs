using Blanketmen.Hypnos.Gui;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Scale")]
    public sealed class ScaleDialog : DialogBase<bool>
    {
        [SerializeField] private GuiButton confirm;
        [SerializeField] private GuiButton decline;

        protected override void OnInitialize()
        {
            confirm.onClick.AddListener(() => Choose(true));
            decline.onClick.AddListener(() => Choose(false));
        }
    }
}
