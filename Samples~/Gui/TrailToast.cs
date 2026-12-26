using Blanketmen.Hypnos.Gui;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Download")]
    public sealed class TrailToast : ToastBase<int>
    {
        [SerializeField] private GuiText message;

        protected override void OnParameters(int number) => message.text = $"Map downloaded    /    {number} of 5";
    }
}
