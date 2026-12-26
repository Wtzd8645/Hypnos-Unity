using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    // Drives the GUI and stages prefab instances under an inactive child until their entry is ready.
    internal sealed class GuiRoot : MonoBehaviour
    {
        internal static GuiRoot Create(GuiConfig config, GuiManager manager)
        {
            GameObject root = new GameObject("Canvas_Gui", typeof(Canvas), typeof(CanvasScaler));
            root.SetActive(false);
            DontDestroyOnLoad(root);
            root.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = config.ScaleMode;
            scaler.referenceResolution = config.ReferenceResolution;
            scaler.screenMatchMode = config.ScreenMatchMode;
            scaler.matchWidthOrHeight = config.MatchWidthOrHeight;
            GuiRoot driver = root.AddComponent<GuiRoot>();
            driver.manager = manager;
            GameObject staging = new GameObject("Group_Staging", typeof(RectTransform));
            staging.SetActive(false);
            staging.transform.SetParent(root.transform, false);
            driver.Staging = staging.transform;
            root.SetActive(true);
            return driver;
        }

        private GuiManager manager;

        internal Transform Staging { get; private set; }

        private void Update() => manager.Tick();

        private void LateUpdate() => manager.AfterCameraMotion();
    }
}
