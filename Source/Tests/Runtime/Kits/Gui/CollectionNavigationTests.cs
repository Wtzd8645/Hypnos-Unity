using System.Collections;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class CollectionNavigationTests : CollectionFixture
    {
        private GuiList Buttons()
        {
            GuiList list = Collection<GuiList>();
            list.ItemTemplate.gameObject.AddComponent<Button>().targetGraphic = list.ItemTemplate.gameObject.AddComponent<Image>();
            list.ResetCount(25);
            Events.SetSelectedGameObject(Items[0].gameObject);
            return list;
        }

        [UnityTest]
        public IEnumerator NavigationVisitsEveryRecordInOrderDespiteNearbyOutsideButton()
        {
            Buttons();
            RectTransform outside = (RectTransform)Button(Canvas).transform;
            outside.sizeDelta = new Vector2(40, 20);
            outside.anchoredPosition = new Vector2(0, -108);
            int selections = 0;
            EventTrigger.Entry entry = new() { eventID = EventTriggerType.Select };
            entry.callback.AddListener(_ => ++selections);
            outside.gameObject.AddComponent<EventTrigger>().triggers.Add(entry);
            yield return null;
            for (int step = 1; step <= 48; ++step)
            {
                yield return Press(step <= 24 ? GamepadButton.DpadDown : GamepadButton.DpadUp);
                int index = step <= 24 ? step : 48 - step;
                Assert.AreSame(Items[index].gameObject, Events.currentSelectedGameObject, $"Record {index}");
                Assert.That(Start(index), Is.InRange(-.01f, 160.01f));
                Assert.AreEqual(0, selections, "An outside control received selection.");
            }
        }

        [UnityTest]
        public IEnumerator WheelKeepsSelectionAndNextMoveContinuesAtSameRecord()
        {
            GuiList list = Buttons();
            GameObject first = Items[0].gameObject;
            yield return Point(Vector2.zero);
            yield return Point(Vector2.zero, false, -1440);
            Assert.Greater(list.FirstVisible, 2);
            Assert.AreSame(first, Items[0].gameObject);
            Assert.AreSame(first, Events.currentSelectedGameObject);
            list.Insert(0, 2);
            Assert.AreSame(first, Items[2].gameObject);
            yield return Press(GamepadButton.DpadDown);
            Assert.AreSame(Items[3].gameObject, Events.currentSelectedGameObject);
            Assert.That(Start(3), Is.InRange(0f, 160f));
        }

        [UnityTest]
        public IEnumerator MovingBackFromJustOutsideTheViewportContinuesToEarlierRecord()
        {
            GuiList list = Buttons();
            yield return null;
            Events.SetSelectedGameObject(Items[3].gameObject);
            list.ScrollTo(4, GuiAlignment.Start, false).Forget();
            Assert.AreSame(Items[3].gameObject, Events.currentSelectedGameObject);
            yield return Press(GamepadButton.DpadUp);
            Assert.AreSame(Items[2].gameObject, Events.currentSelectedGameObject);
            Assert.That(Start(2), Is.InRange(0f, 160f));
        }

        [UnityTest]
        public IEnumerator GridMovesAlongColumnThenAcrossLastPartialRow()
        {
            GuiGrid grid = Collection<GuiGrid>(false, 3);
            grid.ItemTemplate.gameObject.AddComponent<Button>();
            grid.ResetCount(20);
            Events.SetSelectedGameObject(Items[2].gameObject);
            yield return null;
            foreach (int index in new[] { 5, 8, 11, 14, 17, 19 })
            {
                yield return Press(GamepadButton.DpadDown);
                Assert.AreSame(Items[index].gameObject, Events.currentSelectedGameObject);
                Assert.That(Start(index), Is.InRange(0f, 160f));
            }
            yield return Press(GamepadButton.DpadLeft);
            Assert.AreSame(Items[18].gameObject, Events.currentSelectedGameObject);
        }

        [UnityTest]
        public IEnumerator PointerPressDoesNotMovePartialItemEvenWithADirectionHeld()
        {
            GuiList list = Buttons();
            list.ItemTemplate.sizeDelta = new Vector2(40, 44);
            list.Binding += (index, item) => item.sizeDelta = new Vector2(200, 44);
            list.ResetCount(20);
            yield return Point(Vector2.down * 90);
            Events.SetSelectedGameObject(Items[0].gameObject);
            Events.GetComponent<InputSystemUIInputModule>().moveRepeatDelay = 10;
            InputSystem.QueueStateEvent(Pad, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.AreSame(Items[1].gameObject, Events.currentSelectedGameObject);
            yield return Point(Vector2.down * 90, true);
            yield return null;
            Assert.AreSame(Items[4].gameObject, Events.currentSelectedGameObject);
            Assert.AreEqual(176, Start(4), .01);
        }

        [UnityTest]
        public IEnumerator TallItemRevealsSelectedControl()
        {
            GuiList list = Collection<GuiList>();
            list.ItemTemplate.sizeDelta = new Vector2(200, 400);
            RectTransform control = (RectTransform)Button(list.ItemTemplate).transform;
            control.sizeDelta = new Vector2(60, 30);
            control.anchoredPosition = Vector2.down * 100;
            list.ResetCount(5);
            Events.SetSelectedGameObject(Items[0].GetComponentInChildren<Button>().gameObject);
            yield return null;
            yield return Press(GamepadButton.DpadDown);
            Assert.AreSame(Items[1].GetComponentInChildren<Button>().gameObject, Events.currentSelectedGameObject);
            Assert.That(Start(1) + 300, Is.InRange(15f, 185f));
        }

        [UnityTest]
        public IEnumerator EditingTextStaysOnItsRecordWhenScrolledAway()
        {
            GuiList list = Collection<GuiList>();
            TMP_InputField template = InputField(list.ItemTemplate);
            ((RectTransform)template.transform).sizeDelta = new Vector2(120, 35);
            Keyboard keyboard = AddDevice<Keyboard>();
            list.ResetCount(100);
            TMP_InputField input = Items[2].GetComponentInChildren<TMP_InputField>();
            yield return Point(Vector2.zero);
            yield return Point(Vector2.zero, true);
            yield return Point(Vector2.zero);
            yield return Until(() => input.isFocused);
            // TMP consumes IMGUI events. Virtual keyboards only publish Input System text events in batch mode.
            keyboard.onTextInput += character =>
            {
                if (input.isFocused && input.text.Length == 0)
                {
                    input.ProcessEvent(new Event { type = EventType.KeyDown, character = character });
                }
            };
            InputSystem.QueueTextEvent(keyboard, 'A');
            yield return Until(() => input.text == "A");
            list.ScrollTo(80, GuiAlignment.Start, false).Forget();
            yield return null;
            Assert.AreSame(input, Items[2].GetComponentInChildren<TMP_InputField>());
            Assert.IsTrue(input.isFocused);
            Assert.AreEqual("A", input.text);
            foreach (int index in Items.Keys)
            {
                if (index != 2)
                {
                    TMP_InputField other = Items[index].GetComponentInChildren<TMP_InputField>();
                    Assert.IsFalse(other.isFocused);
                    Assert.IsEmpty(other.text);
                }
            }
        }
    }
}
