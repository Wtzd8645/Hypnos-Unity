using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Interaction")]
    public sealed class InteractionScreen : ScreenBase
    {
        [SerializeField] private GuiButton zone;
        [SerializeField] private GuiText counter;
        [SerializeField] private GuiButton back;

        private int hits;

        protected override void OnInitialize()
        {
            zone.onClick.AddListener(() => counter.text = $"Hits   {++hits}");
            back.onClick.AddListener(() => CloseAsync().Forget());
        }
    }
}
