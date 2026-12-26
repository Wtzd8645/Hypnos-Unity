using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiDropdownTests : OverlayFixture
    {
        private static readonly bool[] DropdownTypes = { false, true };
        private static readonly bool[] Dismissals = { false, true };

        private static void AddDropdown(Component parent, bool shouldUseTmp)
        {
            Image image = Child<Image>(parent, "Dropdown_Language");
            RectTransform template = Child<RectTransform>(image, "Panel_Options");
            template.anchorMin = template.anchorMax = new Vector2(.5f, 0);
            template.pivot = new Vector2(.5f, 1);
            template.sizeDelta = new Vector2(100, 60);
            template.gameObject.SetActive(false);
            RectTransform content = Child<RectTransform>(template, "Container_Options");
            content.sizeDelta = new Vector2(100, 30);
            Image item = Child<Image>(content, "Option_Language");
            item.rectTransform.sizeDelta = content.sizeDelta;
            item.gameObject.AddComponent<Toggle>().targetGraphic = item;
            List<string> languages = new() { "English", "French" };
            if (shouldUseTmp)
            {
                TMP_Dropdown dropdown = image.gameObject.AddComponent<TMP_Dropdown>();
                dropdown.targetGraphic = image;
                dropdown.template = template;
                dropdown.alphaFadeSpeed = .15f;
                dropdown.AddOptions(languages);
            }
            else
            {
                Dropdown dropdown = image.gameObject.AddComponent<Dropdown>();
                dropdown.targetGraphic = image;
                dropdown.template = template;
                dropdown.alphaFadeSpeed = .15f;
                dropdown.AddOptions(languages);
            }
        }

        // Keep the real dropdown in its fade until its owner closes it.
        private static void HoldFade(Component owner)
        {
            if (owner.GetComponentInChildren<TMP_Dropdown>() is TMP_Dropdown tmp)
            {
                tmp.alphaFadeSpeed = float.PositiveInfinity;
            }
            else
            {
                owner.GetComponentInChildren<Dropdown>().alphaFadeSpeed = float.PositiveInfinity;
            }
        }

        private static bool HasList(Component owner) => owner.GetComponentInChildren<Toggle>() != null;

        private void AssertCollapsed(Component owner, Component front = null)
        {
            Assert.IsFalse(HasList(owner));
            foreach (Canvas canvas in owner.transform.root.GetComponentsInChildren<Canvas>())
            {
                Assert.IsFalse(canvas.enabled && canvas.overrideSorting && canvas.sortingOrder >= 29999);
            }
            List<RaycastResult> hits = new();
            Events.RaycastAll(new PointerEventData(Events) { position = new Vector2(Screen.width, Screen.height) * 0.5f }, hits);
            Assert.IsFalse(hits.Exists(hit => hit.sortingOrder >= 29999));
            if (front)
            {
                Assert.IsNotEmpty(hits);
                Assert.AreSame(front.GetComponentInChildren<Button>().gameObject, hits[0].gameObject);
            }
        }

        [UnityTest]
        public IEnumerator ClickBesideExpandedListOnlyCollapsesDropdownInPopup(
            [ValueSource(nameof(DropdownTypes))] bool shouldUseTmp)
        {
            Mouse mouse = AddDevice<Mouse>();
            PopupMenu template = Prefab<PopupMenu>("popup");
            ((RectTransform)template.transform).sizeDelta = new Vector2(500, 500);
            AddDropdown(template, shouldUseTmp);
            StartGui();
            PopupMenu popup = Success(Gui.OpenPopupAsync<PopupMenu>(Gui,
                new PopupPlacement(new Vector2(Screen.width * .1f, Screen.height * .9f))));
            Vector2 center = popup.transform.position;
            foreach (Vector2 point in new[] { (Vector2)popup.transform.TransformPoint(Vector2.right * 205), Vector2.one })
            {
                yield return ClickAt(mouse, center);
                Assert.IsTrue(HasList(popup));
                yield return ClickAt(mouse, point);
                yield return Until(() => !popup || !HasList(popup));
                Assert.IsTrue(popup);
                Assert.AreSame(popup, Gui.FocusedInterface);
            }
            yield return ClickAt(mouse, Vector2.one);
            Assert.IsTrue(!popup);
        }

        [UnityTest]
        public IEnumerator ClosingListDoesNotInterceptTheNextClick(
            [ValueSource(nameof(DropdownTypes))] bool shouldUseTmp, [ValueSource(nameof(Dismissals))] bool shouldChooseOption)
        {
            Mouse mouse = AddDevice<Mouse>();
            DialogConfirm template = Prefab<DialogConfirm>("confirm");
            AddDropdown(template, shouldUseTmp);
            Button(template, "Button_Apply", shouldChooseOption ? Vector2.down * 80 : Vector2.right * 160);
            StartGui();
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true));
            Button apply = dialog.GetComponentInChildren<Button>();
            int clicks = 0;
            apply.onClick.AddListener(() => ++clicks);
            yield return Click(mouse);
            Toggle[] options = dialog.GetComponentsInChildren<Toggle>();
            Assert.IsNotEmpty(options);
            HoldFade(dialog);
            Vector2 dismiss = shouldChooseOption ? options[options.Length - 1].transform.position : dialog.transform.position;
            yield return ClickAt(mouse, dismiss);
            if (shouldChooseOption)
            {
                int value = shouldUseTmp ? dialog.GetComponentInChildren<TMP_Dropdown>().value :
                    dialog.GetComponentInChildren<Dropdown>().value;
                Assert.AreEqual(1, value);
            }
            yield return ClickAt(mouse, apply.transform.position);
            Assert.IsTrue(HasList(dialog));
            Assert.AreEqual(1, clicks);
        }

        [UnityTest]
        public IEnumerator LosingOperabilityOrHidingRemovesListAndBlockerImmediately(
            [ValueSource(nameof(DropdownTypes))] bool shouldUseTmp)
        {
            Mouse mouse = AddDevice<Mouse>();
            AddDropdown(Prefab<ScreenMenu>("menu"), shouldUseTmp);
            Button(Prefab<DialogConfirm>("confirm"));
            Button(Prefab<ScreenHome>("home"));
            StartGui();
            ScreenMenu menu = Success(Gui.OpenScreenAsync<ScreenMenu>());
            yield return Click(mouse);
            Assert.IsTrue(HasList(menu));
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui));
            Canvas.ForceUpdateCanvases();
            AssertCollapsed(menu);
            yield return null;
            AssertCollapsed(menu, dialog);
            UniTask close = dialog.CloseAsync();
            yield return Until(() => close.Status.IsCompleted());
            yield return Click(mouse);
            Assert.IsTrue(HasList(menu));
            ScreenHome home = Success(Gui.OpenScreenAsync<ScreenHome, int>(1));
            Assert.IsFalse(menu.GetComponent<Canvas>().enabled);
            Canvas.ForceUpdateCanvases();
            AssertCollapsed(menu);
            yield return null;
            AssertCollapsed(menu, home);
        }

        [UnityTest]
        public IEnumerator BackCollapsesAnOpenListAndReachesTheDialogDuringFade(
            [ValueSource(nameof(DropdownTypes))] bool shouldUseTmp)
        {
            Mouse mouse = AddDevice<Mouse>();
            Gamepad pad = AddDevice<Gamepad>();
            Keyboard keyboard = AddDevice<Keyboard>();
            AddDropdown(Prefab<DialogConfirm>("confirm"), shouldUseTmp);
            StartGui();
            DialogConfirm dialog = Success(Gui.OpenDialogAsync<DialogConfirm, bool>(Gui, true));
            UniTask<GuiResult<bool>> choice = dialog.WaitAsync();
            yield return Click(mouse);
            Assert.IsTrue(HasList(dialog));
            yield return Press(keyboard, Key.Escape);
            GameObject selected = Events.currentSelectedGameObject;
            yield return Press(pad, GamepadButton.DpadDown);
            Assert.AreSame(selected, Events.currentSelectedGameObject);
            yield return Until(() => !dialog || !HasList(dialog));
            Assert.IsTrue(dialog && dialog.GetComponent<Canvas>().enabled);
            Gui.IsNavigationEnabled = false;
            Gui.IsBackEnabled = false;
            yield return Click(mouse);
            Assert.IsTrue(HasList(dialog));
            yield return Press(pad, GamepadButton.East);
            Assert.IsTrue(HasList(dialog));
            Gui.IsBackEnabled = true;
            HoldFade(dialog);
            yield return Press(pad, GamepadButton.East);
            Assert.IsTrue(HasList(dialog));
            Assert.IsTrue(dialog && dialog.GetComponent<Canvas>().enabled);
            Assert.IsFalse(choice.Status.IsCompleted());
            yield return Press(pad, GamepadButton.East);
            yield return Until(() => choice.Status.IsCompleted());
            Assert.AreEqual(GuiStatus.Canceled, choice.GetAwaiter().GetResult().Status);
        }
    }
}
