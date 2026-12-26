using Blanketmen.Hypnos.Gui;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Status", IsVisibleWithScreen = true)]
    public sealed class StatusHud : HudBase
    {
        [SerializeField] private GuiText status;

        private Rect safeArea;
        private float timeScale = -1f;

        private void Update()
        {
            if (safeArea == Screen.safeArea && timeScale == Time.timeScale)
            {
                return;
            }
            safeArea = Screen.safeArea;
            timeScale = Time.timeScale;
            status.text = $"HUD     /     Safe area   {safeArea.width:0} x {safeArea.height:0}     /     Time scale   {timeScale:0.##}";
        }
    }
}
