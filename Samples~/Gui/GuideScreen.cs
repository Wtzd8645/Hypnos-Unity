using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Guide")]
    public sealed class GuideScreen : ScreenBase
    {
        [SerializeField] private GuiPagedScrollView pager;
        [SerializeField] private GuiButton previous;
        [SerializeField] private GuiButton next;
        [SerializeField] private GuiButton back;
        [SerializeField] private GuiText dots;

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
