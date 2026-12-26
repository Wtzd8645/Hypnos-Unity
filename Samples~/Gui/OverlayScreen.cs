using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Overlays")]
    public sealed class OverlayScreen : ScreenBase
    {
        [SerializeField] private GameObject commands;
        [SerializeField] private GameObject positions;
        [SerializeField] private GuiButton windows;
        [SerializeField] private GuiButton menu;
        [SerializeField] private GuiButton[] corners;
        [SerializeField] private GuiButton back;
        [SerializeField] private GuiText feedback;

        protected override void OnInitialize()
        {
            windows.onClick.AddListener(() => OpenWindowsAsync().Forget());
            menu.onClick.AddListener(() => OpenMenu(new PopupPlacement((RectTransform)menu.transform)));
            for (int i = 0; i < corners.Length; ++i)
            {
                Vector2 corner = new Vector2(i % 2, 1 - i / 2);
                corners[i].onClick.AddListener(() => OpenMenu(new PopupPlacement(Rect.NormalizedToPoint(Screen.safeArea, corner))));
            }
            back.onClick.AddListener(() => CloseAsync().Forget());
        }

        private async UniTask OpenWindowsAsync()
        {
            commands.SetActive(false);
            await UniTask.WhenAll(OpenWindowAsync(1), OpenWindowAsync(2));
            if (commands)
            {
                commands.SetActive(true);
            }
        }

        private async UniTask OpenWindowAsync(int number)
        {
            GuiResult<TrailWindow> result = await Gui.OpenWindowAsync<TrailWindow, int>(this, number);
            if (result.Status == GuiStatus.Succeeded)
            {
                await result.Value.WaitForCloseAsync();
            }
        }

        private void OpenMenu(PopupPlacement placement)
        {
            positions.SetActive(false);
            Gui.OpenPopupAsync<TrailPopup, System.Action<string>>(this, route =>
            {
                positions.SetActive(true);
                if (route != null)
                {
                    feedback.text = $"Route selected   /   {route}";
                }
            }, placement).Forget();
        }
    }
}
