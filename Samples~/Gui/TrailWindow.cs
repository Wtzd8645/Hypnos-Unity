using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("TrailWindow", AllowsMultiple = true)]
    public sealed class TrailWindow : WindowBase<int>
    {
        [SerializeField] private GuiText title;
        [SerializeField] private GuiButton move;
        [SerializeField] private GuiButton close;

        protected override void OnInitialize()
        {
            move.onClick.AddListener(() =>
            {
                RectTransform rect = (RectTransform)transform;
                rect.anchoredPosition = new Vector2(rect.anchoredPosition.x < 0 ? 100 : -100, rect.anchoredPosition.y);
            });
            close.onClick.AddListener(() => CloseAsync().Forget());
        }

        protected override void OnParameters(int number)
        {
            title.text = $"Window {number}     /     Drag here";
            ((RectTransform)transform).anchoredPosition = new Vector2(106, -90) * (number == 1 ? -1 : 1);
        }
    }
}
