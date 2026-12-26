using System;
using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiPagedScrollViewTests : CollectionFixture
    {
        private readonly List<RectTransform> changes = new();
        private readonly List<RectTransform> pages = new();
        private GuiPagedScrollView view;

        private void Create(GuiPageDirection direction, float size = 100)
        {
            changes.Clear();
            pages.Clear();
            RectTransform root = Viewport("ScrollView_Pages", size, size);
            for (int i = 0; i < 5; ++i)
            {
                pages.Add(Child<RectTransform>(root, $"Page_{i}"));
            }
            view = root.gameObject.AddComponent<GuiPagedScrollView>();
            view.Direction = direction;
            view.PageChanged += changes.Add;
        }

        private IEnumerator Aligned(int index)
        {
            yield return Until(() => Vector2.Distance(pages[index].position, Center) < .01f);
            Assert.AreEqual(index, view.CurrentIndex);
            Assert.AreSame(pages[index], view.CurrentPage);
        }

        [UnityTest]
        public IEnumerator ShortLongFastAndMultiPageDragsSettleAtMostOnePageInAllDirections()
        {
            Vector2[] directions = { Vector2.right, Vector2.left, Vector2.down, Vector2.up };
            foreach (GuiPageDirection direction in Enum.GetValues(typeof(GuiPageDirection)))
            {
                Create(direction, 60);
                yield return null;
                Vector2 forward = directions[(int)direction];
                Assert.AreEqual(new Vector2(60, 60), pages[1].rect.size);
                Assert.Greater(Vector2.Dot(pages[1].anchoredPosition, forward), 0);
                view.ShowPage(2, false);
                Assert.AreEqual(1, changes.Count);
                foreach (int distance in new[] { 12, 32, -45, 155, -155 })
                {
                    int before = changes.Count;
                    int expected = view.CurrentIndex + (distance == 12 ? 0 : Math.Sign(distance));
                    Vector2 offset = -forward * distance;
                    yield return BeginDrag(offset);
                    Assert.Greater(Vector2.Distance(pages[view.CurrentIndex].position, Center), 1, $"{direction} {distance}");
                    Assert.AreEqual(before, changes.Count);
                    yield return Point(offset);
                    Assert.AreEqual(expected, view.CurrentIndex);
                    Assert.AreEqual(before + (distance == 12 ? 0 : 1), changes.Count);
                    yield return Aligned(expected);
                    Assert.AreEqual(before + (distance == 12 ? 0 : 1), changes.Count);
                }
                Object.Destroy(view.gameObject);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator CommandsAndDragReplaceAnimationWithoutDuplicateDecisions()
        {
            Create(GuiPageDirection.LeftToRight);
            yield return null;
            view.Previous(false);
            Assert.IsEmpty(changes);
            Assert.Throws<ArgumentOutOfRangeException>(() => view.ShowPage(-1, false));
            Assert.Throws<ArgumentOutOfRangeException>(() => view.ShowPage(5, true));
            view.ShowPage(4, true);
            Assert.AreEqual(4, view.CurrentIndex);
            Assert.AreNotEqual(Vector2.zero, pages[4].anchoredPosition);
            view.Next(false);
            Assert.AreEqual(1, changes.Count);
            view.Previous(true);
            yield return Aligned(3);
            yield return Point(Vector2.zero);
            yield return Point(Vector2.zero, true);
            view.ShowPage(2, true);
            PointNow(Vector2.right * 60, true);
            yield return null;
            yield return Point(Vector2.right * 60);
            yield return Aligned(1);
            view.Next(false);
            Assert.AreEqual(Vector2.zero, pages[2].anchoredPosition);
            CollectionAssert.AreEqual(new[] { pages[4], pages[3], pages[2], pages[1], pages[2] }, changes);
        }

        [UnityTest]
        public IEnumerator PageChangeMayRemoveThePreviousPageDuringNavigation()
        {
            Create(GuiPageDirection.LeftToRight);
            Button first = Button(pages[0]);
            Button second = Button(pages[1]);
            Events.SetSelectedGameObject(first.gameObject);
            yield return null;
            view.PageChanged += page => Object.DestroyImmediate(pages[0].gameObject);
            yield return Press(GamepadButton.DpadRight);
            yield return Until(() => second.transform.parent.localPosition.x == 0);
            Assert.AreSame(pages[1], view.CurrentPage);
            Assert.AreEqual(0, view.CurrentIndex);
            CollectionAssert.AreEqual(new[] { pages[1] }, changes);
        }

        [UnityTest]
        public IEnumerator NavigationBringsAnotherPageIntoView()
        {
            Create(GuiPageDirection.TopToBottom);
            Button first = Button(pages[0]);
            Button second = Button(pages[1]);
            Events.SetSelectedGameObject(first.gameObject);
            yield return null;
            yield return Press(GamepadButton.DpadDown);
            Assert.AreSame(second.gameObject, Events.currentSelectedGameObject);
            yield return Aligned(1);
            CollectionAssert.AreEqual(new[] { pages[1] }, changes);
        }

        [UnityTest]
        public IEnumerator NearestSurvivorUsesPreviousOrderWhenSeveralPagesDisappearTogether()
        {
            Create(GuiPageDirection.LeftToRight);
            view.ShowPage(2, false);
            pages[0].gameObject.SetActive(false);
            pages[1].gameObject.SetActive(false);
            pages[2].gameObject.SetActive(false);
            yield return null;
            Assert.AreSame(pages[3], view.CurrentPage);
            Assert.AreEqual(0, view.CurrentIndex);
            CollectionAssert.AreEqual(new[] { pages[2], pages[3] }, changes);
        }

        [UnityTest]
        public IEnumerator ChangesFollowPageIdentityThenNearestRemainingPage()
        {
            Create(GuiPageDirection.BottomToTop);
            yield return null;
            view.ShowPage(3, false);
            RectTransform added = Child<RectTransform>(view, "Page_Extra");
            added.SetAsFirstSibling();
            yield return null;
            Assert.AreEqual(4, view.CurrentIndex);
            Assert.AreEqual(Vector2.zero, pages[3].anchoredPosition);
            Object.Destroy(added.gameObject);
            yield return Until(() => view.CurrentIndex == 3);
            Assert.AreEqual(1, changes.Count);
            pages[3].gameObject.SetActive(false);
            yield return null;
            Assert.That(view.CurrentPage, Is.EqualTo(pages[4]).Or.EqualTo(pages[2]));
            Assert.AreEqual(2, changes.Count);
            Object.Destroy(view.CurrentPage.gameObject);
            yield return Until(() => changes.Count == 3);
            Assert.AreEqual(Vector2.zero, view.CurrentPage.anchoredPosition);
            foreach (RectTransform page in pages)
            {
                if (page != null)
                {
                    page.gameObject.SetActive(false);
                }
            }
            yield return null;
            Assert.IsNull(view.CurrentPage);
            Assert.AreEqual(-1, view.CurrentIndex);
            Assert.AreEqual(4, changes.Count);
            pages[0].gameObject.SetActive(true);
            yield return null;
            Assert.AreSame(pages[0], view.CurrentPage);
            Assert.AreEqual(5, changes.Count);
        }
    }
}
