using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Settings")]
    public sealed class SettingsScreen : ScreenBase
    {
        [SerializeField] private GuiTabBar tabs;
        [SerializeField] private RectTransform[] pages;
        [SerializeField] private GuiButton template;
        [SerializeField] private GuiButton back;

        protected override void OnInitialize()
        {
            back.onClick.AddListener(() => CloseAsync().Forget());
            tabs.TabChanged += OnTabChanged;
            OnTabChanged(tabs.CurrentIndex);
        }

        private void OnTabChanged(int index)
        {
            RectTransform page = pages[index];
            if (page.childCount != 0)
            {
                return;
            }
            string setting = index switch { 0 => "Show paths", 1 => "Trail alerts", _ => "Large labels" };
            GuiButton toggle = Instantiate(template, page, false);
            GuiText label = toggle.GetComponentInChildren<GuiText>(true);
            bool isEnabled = true;
            void Refresh() => label.text = $"{setting}     /     {(isEnabled ? "On" : "Off")}";
            toggle.onClick.AddListener(() =>
            {
                isEnabled = !isEnabled;
                Refresh();
            });
            Refresh();
            toggle.gameObject.SetActive(true);
        }
    }
}
