using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Pack")]
    public sealed class PackScreen : ScreenBase
    {
        private static readonly string[] Categories = { "Gear", "Food", "Maps", "Tools", "Books", "First aid", "Clothes", "Gifts" };

        private static void Unbind(int index, RectTransform item)
        {
            if (item)
            {
                item.GetComponentInChildren<GuiButton>(true).onClick.RemoveAllListeners();
            }
        }

        [SerializeField] private GuiList categories;
        [SerializeField] private GuiGrid items;
        [SerializeField] private GuiButton back;
        [SerializeField] private GuiText feedback;

        private string category;

        protected override void OnInitialize()
        {
            categories.Binding += (index, item) =>
            {
                item.GetComponentInChildren<GuiText>().text = Categories[index];
                item.GetComponentInChildren<GuiButton>().onClick.AddListener(() => Show(index));
            };
            items.Binding += (index, item) =>
            {
                item.GetComponentInChildren<GuiText>().text = $"{category}\n<b>{index + 1:000}</b>";
                item.GetComponentInChildren<GuiButton>().onClick.AddListener(() =>
                    feedback.text = $"Packed   /   {category}   {index + 1:000}");
            };
            categories.Unbinding += Unbind;
            items.Unbinding += Unbind;
            categories.ResetCount(Categories.Length);
            Show(0);
            back.onClick.AddListener(() => CloseAsync().Forget());
        }

        private void Show(int index)
        {
            category = Categories[index];
            items.ResetCount(120);
            feedback.text = $"{category}   /   Select an item to pack it.";
        }
    }
}
