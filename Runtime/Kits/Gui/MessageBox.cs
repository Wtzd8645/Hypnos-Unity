using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>
    /// Returns the zero-based index of the chosen button. In a custom prefab, assign the title,
    /// message and a button with one UiText child. Its siblings receive the additional choices.
    /// </summary>
    [GuiContent(DefaultContentId)]
    public sealed class MessageBox : DialogBase<MessageBoxParameters, int>
    {
        internal const string DefaultContentId = "Hypnos/Gui/Dialog_MessageBox";

        [SerializeField] private UiText title;
        [SerializeField] private UiText message;
        [SerializeField] private UiButton buttonTemplate;

        protected override void OnParameters(MessageBoxParameters parameter)
        {
            title.gameObject.SetActive(parameter.title.HasValue);
            parameter.title?.Apply(title);
            parameter.message.Apply(message);

            for (int i = 0; i < parameter.buttons.Length; ++i)
            {
                UiButton button = i == 0 ? buttonTemplate : Instantiate(buttonTemplate, buttonTemplate.transform.parent);
                button.name = $"Button_{i + 1}";
                parameter.buttons[i].Apply(button.GetComponentInChildren<UiText>(true));
                int index = i;
                button.onClick.AddListener(() => Choose(index));
                button.gameObject.SetActive(true);
            }
        }
    }
}
