using System;
using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiTabBarTests : CollectionFixture
    {
        private readonly GuiTabPage[] pages = new GuiTabPage[3];
        private readonly List<int> changes = new();
        private GuiTabBar bar;

        [SetUp]
        public void CreateTabs()
        {
            changes.Clear();
            RectTransform root = Child<RectTransform>(Canvas, "TabBar_Test");
            root.gameObject.SetActive(false);
            bar = root.gameObject.AddComponent<GuiTabBar>();
            for (int i = 0; i < pages.Length; ++i)
            {
                GuiTab tab = Child<GuiTab>(bar, $"Tab_{i}");
                tab.targetGraphic = tab.gameObject.AddComponent<Image>();
                RectTransform rect = (RectTransform)tab.transform;
                rect.sizeDelta = new Vector2(70, 40);
                rect.anchoredPosition = new Vector2((i - 1) * 80, 80);
                pages[i] = new GuiTabPage { tab = tab, page = Child<RectTransform>(bar, $"Page_{i}").gameObject };
            }
            bar.TabChanged += changes.Add;
        }

        private void Open(int initial = -1)
        {
            bar.Configure(pages, initial);
            bar.gameObject.SetActive(true);
            Assert.IsEmpty(changes);
        }

        private void Check(int expected)
        {
            Assert.AreEqual(expected, bar.CurrentIndex);
            for (int i = 0; i < pages.Length; ++i)
            {
                Assert.AreEqual(expected == i, pages[i].page.activeInHierarchy);
            }
        }

        [Test]
        public void TabChangeFromPageDisableLeavesOnlyTheRequestedPageVisible()
        {
            Open();
            CollectionItemCallbacks callbacks = pages[0].page.AddComponent<CollectionItemCallbacks>();
            callbacks.Disabled = () => bar.SelectTab(2);
            bar.SelectTab(1);
            Check(2);
            CollectionAssert.AreEqual(new[] { 1, 2 }, changes);
        }

        [TestCase(2, 0, 2)]
        [TestCase(-1, 1, 1)]
        [TestCase(-1, 3, 0)]
        public void InitialChoiceIsSilentAndFallsBackToFirstAvailable(int initial, int disabled, int expected)
        {
            for (int i = 0; i < disabled; ++i)
            {
                pages[i].tab.interactable = false;
            }
            Open(initial);
            Check(expected);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void InitialTabDisabledBeforeShowingLogsAndFallsBackSilently(bool areAllDisabled)
        {
            bar.Configure(pages, 1);
            pages[0].tab.interactable = false;
            pages[1].tab.interactable = false;
            pages[2].tab.interactable = !areAllDisabled;
            Assert.Throws<InvalidOperationException>(() => bar.Configure(pages, 1));
            Assert.Throws<InvalidOperationException>(() => bar.SetInitialTab(1));
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex(".+"));
            bar.gameObject.SetActive(true);
            Check(areAllDisabled ? 0 : 2);
            Assert.IsEmpty(changes);
            Assert.Throws<InvalidOperationException>(() => bar.SelectTab(1));
        }

        [UnityTest]
        public IEnumerator PointerSubmitKeyboardAndProgrammaticSelectionNotifyOncePerSwitch()
        {
            Keyboard keyboard = AddDevice<Keyboard>();
            Open();
            Vector2 point = Vector2.up * 80;
            yield return Point(point);
            yield return Point(point, true);
            yield return Point(point);
            Check(1);
            yield return Press(GamepadButton.DpadRight);
            Check(1);
            yield return Press(GamepadButton.South);
            Check(2);
            yield return Press(GamepadButton.South);
            bar.SelectTab(0);
            bar.SelectTab(0);
            Check(0);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Check(2);
            CollectionAssert.AreEqual(new[] { 1, 2, 0, 2 }, changes);
        }

        [Test]
        public void ReopeningPreservesTheDisabledInitialSelection()
        {
            Open(1);
            pages[1].tab.interactable = false;
            bar.gameObject.SetActive(false);
            bar.gameObject.SetActive(true);
            Check(1);
            pages[1].tab.interactable = true;
            bar.SelectTab(0);
            Check(0);
            CollectionAssert.AreEqual(new[] { 0 }, changes);
        }

        [UnityTest]
        public IEnumerator DisabledCurrentStaysSelectedButCannotBeRequested()
        {
            Open();
            pages[0].tab.interactable = false;
            pages[1].tab.enabled = false;
            yield return Point(Vector2.up * 80);
            yield return Point(Vector2.up * 80, true);
            yield return Point(Vector2.up * 80);
            Check(0);
            Assert.Throws<InvalidOperationException>(() => bar.SelectTab(0));
            Assert.Throws<InvalidOperationException>(() => bar.SelectTab(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => bar.SelectTab(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => bar.SelectTab(3));
            Assert.IsEmpty(changes);
            bar.SelectTab(2);
            Check(2);
        }

        [UnityTest]
        public IEnumerator HiddenPagesEndEditingRejectInputAndKeepTextAndScroll()
        {
            TMP_InputField input = InputField(pages[0].page.transform);
            GuiList list = Collection<GuiList>();
            list.transform.SetParent(pages[0].page.transform, false);
            ((RectTransform)list.transform).anchoredPosition = Vector2.right * 240;
            Button visible = Button(pages[1].page.transform);
            Button hidden = Button(pages[2].page.transform);
            int clicks = 0;
            visible.onClick.AddListener(() => ++clicks);
            hidden.onClick.AddListener(() => Assert.Fail("Hidden button clicked."));
            Open();
            list.ResetCount(100);
            list.ScrollTo(50, GuiAlignment.Start, false).Forget();
            yield return Point(Vector2.zero);
            yield return Point(Vector2.zero, true);
            yield return Point(Vector2.zero);
            yield return Until(() => input.isFocused);
            input.text = "kept";
            bar.SelectTab(1);
            Assert.IsFalse(input.isFocused);
            Assert.AreNotSame(input.gameObject, Events.currentSelectedGameObject);
            yield return Point(Vector2.zero, true);
            yield return Point(Vector2.zero);
            Assert.AreEqual(1, clicks);
            foreach (Selectable start in new Selectable[] { visible, pages[0].tab, pages[1].tab, pages[2].tab })
            {
                foreach (GamepadButton direction in new[] { GamepadButton.DpadDown, GamepadButton.DpadUp,
                    GamepadButton.DpadLeft, GamepadButton.DpadRight })
                {
                    Events.SetSelectedGameObject(start.gameObject);
                    yield return Press(direction);
                    Assert.AreNotSame(hidden.gameObject, Events.currentSelectedGameObject);
                    Assert.AreNotSame(input.gameObject, Events.currentSelectedGameObject);
                }
            }
            bar.SelectTab(0);
            Check(0);
            Assert.AreEqual("kept", input.text);
            Assert.AreEqual(50, list.AnchorIndex);
            Assert.AreEqual(0, Start(50), .01);
        }
    }
}
