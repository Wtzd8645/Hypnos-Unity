using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Guide")]
    public sealed class GuideScreen : ScreenBase
    {
        [SerializeField] private UiPagedScrollView pager;
        [SerializeField] private UiButton previous;
        [SerializeField] private UiButton next;
        [SerializeField] private UiButton back;
        [SerializeField] private UiText dots;

        protected override void OnInitialize()
        {
            previous.onClick.AddListener(() => pager.Previous());
            next.onClick.AddListener(() => pager.Next());
            back.onClick.AddListener(() => CloseAsync().Forget());
            pager.PageChanged += OnPageChanged;
            OnPageChanged(pager.CurrentPage);
        }

        private void OnPageChanged(RectTransform page)
        {
            dots.text = pager.CurrentIndex switch
            {
                0 => "<color=#5CE4C9>•</color>  •  •",
                1 => "•  <color=#5CE4C9>•</color>  •",
                _ => "•  •  <color=#5CE4C9>•</color>"
            };
        }
    }
}
