using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Notices")]
    public sealed class NoticeScreen : ScreenBase
    {
        [SerializeField] private GuiButton download;
        [SerializeField] private GuiButton archive;
        [SerializeField] private GuiButton undo;
        [SerializeField] private GuiButton back;
        [SerializeField] private GuiText feedback;
        [SerializeField] private RectTransform track;

        private Transform hiker;
        private TrailSnackbar snackbar;
        private float elapsed;

        protected override void OnInitialize()
        {
            download.onClick.AddListener(() =>
            {
                for (int i = 1; i <= 5; ++i)
                {
                    Gui.OpenToastAsync<TrailToast, int>(this, i).Forget();
                }
            });
            undo.interactable = false;
            archive.onClick.AddListener(() => ArchiveAsync().Forget());
            undo.onClick.AddListener(() =>
            {
                feedback.text = "Route restored.";
                undo.interactable = false;
                if (snackbar)
                {
                    snackbar.CloseAsync().Forget();
                }
            });
            back.onClick.AddListener(() => CloseAsync().Forget());
            hiker = new GameObject("Hiker").transform;
            Gui.OpenCalloutAsync<TrailCallout>(this, hiker).Forget();
        }

        private void Update()
        {
            elapsed += Time.unscaledDeltaTime;
            float x = Screen.width * (.5f + .7f * Mathf.Sin(elapsed * .8f));
            hiker.position = Gui.CalloutCamera.ScreenToWorldPoint(new Vector3(x, track.position.y, 10));
        }

        protected override void OnClose()
        {
            if (hiker)
            {
                Destroy(hiker.gameObject);
            }
        }

        private async UniTask ArchiveAsync()
        {
            if (snackbar)
            {
                return;
            }
            GuiResult<TrailSnackbar> result = await Gui.OpenSnackbarAsync<TrailSnackbar>(this);
            if (result.Status != GuiStatus.Succeeded)
            {
                return;
            }
            snackbar = result.Value;
            feedback.text = "Route archived.";
            undo.interactable = true;
            GuiResult action = await snackbar.WaitAsync();
            if (feedback && undo.interactable)
            {
                bool isRestored = action.Status == GuiStatus.Succeeded;
                undo.interactable = !isRestored;
                feedback.text = isRestored ? "Undo selected. Route restored." : "Snackbar closed. You can still undo.";
            }
        }
    }
}
