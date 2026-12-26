using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Samples.Gui
{
    [GuiContent("Chat")]
    public sealed class ChatScreen : ScreenBase
    {
        private static readonly string[] Messages =
        {
            "Mia     /     Meet at the trailhead?",
            "Leo     /     I packed the maps.\nThe upper bridge is closed.",
            "Kai      /     Let's take the river path.",
            "Mia     /     See you at nine."
        };

        [SerializeField] private GuiList list;
        [SerializeField] private GuiButton jump;
        [SerializeField] private GuiButton add;
        [SerializeField] private GuiButton remove;
        [SerializeField] private GuiButton back;
        [SerializeField] private GuiText status;

        private readonly List<int> messages = new();
        private int nextId;

        protected override void OnInitialize()
        {
            for (int i = 0; i < 5000; ++i)
            {
                messages.Add(++nextId);
            }
            list.Binding += Bind;
            list.Unbinding += (index, item) =>
            {
                if (item)
                {
                    item.GetComponentInChildren<GuiButton>(true).onClick.RemoveAllListeners();
                }
            };
            list.ResetCount(messages.Count);
            jump.onClick.AddListener(() =>
            {
                if (list.Count == 0)
                {
                    return;
                }
                int index = list.AnchorIndex + 1000;
                list.ScrollTo(index < list.Count ? index : 0, GuiAlignment.Start).Forget();
            });
            add.onClick.AddListener(() =>
            {
                int index = list.AnchorIndex + 1;
                messages.Insert(index, ++nextId);
                list.Insert(index, 1);
            });
            remove.onClick.AddListener(() =>
            {
                int index = list.AnchorIndex;
                if (index >= 0)
                {
                    messages.RemoveAt(index);
                    list.Remove(index, 1);
                }
            });
            back.onClick.AddListener(() => CloseAsync().Forget());
        }

        private void LateUpdate()
        {
            status.SetText("Showing {0} - {1}    /    {2} messages", list.FirstVisible + 1, list.LastVisible + 1, list.Count);
        }

        private void Bind(int index, RectTransform item)
        {
            item.GetComponentInChildren<GuiButton>().onClick.AddListener(() => list.ScrollTo(index, GuiAlignment.Center).Forget());
            int id = messages[index];
            string text = Messages[(id - 1) % Messages.Length];
            item.sizeDelta = new Vector2(item.sizeDelta.x, text.Contains("\n") ? 106 : 74);
            item.GetComponentInChildren<GuiText>().text = $"<b>{id:0000}</b><indent=16%>{text}</indent>";
        }
    }
}
