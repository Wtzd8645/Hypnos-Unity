using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    public sealed class GuiSample : MonoBehaviour
    {
        [SerializeField] private GuiConfig config;
        [SerializeField] private GuiEventSystem events;
        [SerializeField] private Camera worldCamera;

        private GuiManager gui;
        private float previousTimeScale;

        private void Start()
        {
            previousTimeScale = Time.timeScale;
            gui = new GuiManager(config, events) { CalloutCamera = worldCamera };
            OpenAsync().Forget();
        }

        private void OnDestroy()
        {
            Time.timeScale = previousTimeScale;
            gui?.Dispose();
        }

        private async UniTask OpenAsync()
        {
            GuiResult<StatusHud> hud = await gui.OpenHudAsync<StatusHud>(gui);
            if (hud.Status != GuiStatus.Succeeded)
            {
                if (hud.Failure != null)
                {
                    Debug.LogError(hud.Failure.Message);
                }
                return;
            }
            GuiResult<DemoScreen> menu = await gui.OpenScreenAsync<DemoScreen>();
            if (menu.Failure != null)
            {
                Debug.LogError(menu.Failure.Message);
            }
        }
    }
}
