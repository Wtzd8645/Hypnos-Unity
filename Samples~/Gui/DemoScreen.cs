using System;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Demos")]
    public sealed class DemoScreen : ScreenBase
    {
        [SerializeField] private DemoButton template;
        [SerializeField] private UiText feedback;

        private bool isOpening;

        protected override void OnInitialize()
        {
            AddDemo("Screen", "Move + fade / Animator", OpenScreenAsync<InteractionScreen>);
            AddDemo("Dialog", "Scale", OpenDialogAsync);
            AddDemo("Message Box", "Three choices", () => OpenBoxAsync(false));
            AddDemo("Long message", "Scroll to 12 choices", () => OpenBoxAsync(true));
            AddDemo("Windows & menus", "Drag / open / hover", OpenScreenAsync<OverlayScreen>);
            AddDemo("Notifications", "Queue / undo / follow", OpenScreenAsync<NoticeScreen>);
            AddDemo("Trail chat", "5,000 messages", OpenScreenAsync<ChatScreen>);
            AddDemo("Backpack", "Horizontal list + grid", OpenScreenAsync<PackScreen>);
            AddDemo("Field guide", "Snap between pages", OpenScreenAsync<GuideScreen>);
            AddDemo("Settings", "Tabs / load on demand", OpenScreenAsync<SettingsScreen>);
            AddDemo("Toggle time", "Pause / resume", ToggleTime);
        }

        private void AddDemo(string title, string hint, Func<UniTask> run)
        {
            DemoButton button = Instantiate(template, template.transform.parent);
            button.name = $"Button_{button.transform.GetSiblingIndex()}";
            button.SetLabels(title, hint);
            button.onClick.AddListener(() => RunAsync(run).Forget());
            button.gameObject.SetActive(true);
        }

        private async UniTask RunAsync(Func<UniTask> run)
        {
            if (isOpening)
            {
                return;
            }
            isOpening = true;
            try
            {
                await run();
            }
            finally
            {
                isOpening = false;
            }
        }

        private async UniTask OpenScreenAsync<T>() where T : ScreenBase
        {
            GuiResult<T> result = await Gui.OpenScreenAsync<T>();
            if (result.Failure != null)
            {
                feedback.text = result.Failure.Message;
            }
        }

        private async UniTask OpenDialogAsync()
        {
            GuiResult<bool> result = await Gui.OpenAndWaitAsync<ScaleDialog, bool>(this, true);
            if (!feedback)
            {
                return;
            }
            feedback.text = result.Status == GuiStatus.Succeeded ? (result.Value ? "Confirmed" : "Declined")
                : result.Failure?.Message ?? "Dialog canceled";
        }

        private async UniTask OpenBoxAsync(bool isLong)
        {
            MessageBoxParameters prompt = new("Which route would you take?",
                new MessageBoxText[] { "Coast", "Forest", "Mountains" }, "Choose a route");
            if (isLong)
            {
                MessageBoxText[] choices = new MessageBoxText[12];
                for (int i = 0; i < choices.Length; ++i)
                {
                    choices[i] = $"Stop {i + 1:00}";
                }
                prompt = new MessageBoxParameters(
                    "Drag, use the wheel or press Down to explore all twelve stops. " +
                    "Use Up to read this message again.\n\n" +
                    "The trail starts on the coast, winds through a cedar forest and ends at the lookout. " +
                    "Pick a starting point to see its number on the menu. Try rotating the screen before you choose.",
                    choices, "Trail stops");
            }
            GuiResult<int> result = await Gui.OpenAndWaitAsync<MessageBox, MessageBoxParameters, int>(this, prompt, true);
            if (!feedback)
            {
                return;
            }
            feedback.text = result.Status == GuiStatus.Succeeded ? $"Selected choice {result.Value + 1}"
                : result.Failure?.Message ?? "Message Box canceled";
        }

        private UniTask ToggleTime()
        {
            Time.timeScale = Time.timeScale == 0f ? 1f : 0f;
            feedback.text = Time.timeScale == 0f ? "Paused. Try a transition." : "Time resumed.";
            return UniTask.CompletedTask;
        }
    }
}
