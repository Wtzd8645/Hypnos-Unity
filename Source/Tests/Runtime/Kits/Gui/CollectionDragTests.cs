using System.Collections;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.TestTools;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class CollectionDragTests : CollectionFixture
    {
        private static readonly bool[] GridModes = { false, true };

        private Touchscreen screen;

        private GuiPagedScrollView Pages()
        {
            RectTransform root = Viewport("ScrollView_Test");
            for (int i = 0; i < 4; ++i)
            {
                Button(Child<RectTransform>(root, $"Page_{i}"));
            }
            GuiPagedScrollView pages = root.gameObject.AddComponent<GuiPagedScrollView>();
            pages.Direction = GuiPageDirection.TopToBottom;
            return pages;
        }

        private void QueueTouch(int id, float y, TouchPhase phase)
        {
            InputSystem.QueueStateEvent(screen, new TouchState
            {
                touchId = id,
                phase = phase,
                position = Center + new Vector2(id == 1 ? -20 : 20, y)
            });
        }

        private IEnumerator Touch(int id, float y, TouchPhase phase)
        {
            QueueTouch(id, y, phase);
            yield return null;
        }

        private IEnumerator ReleaseWithoutInputModule()
        {
            InputSystemUIInputModule module = Events.GetComponent<InputSystemUIInputModule>();
            module.enabled = false;
            yield return Touch(1, 30, TouchPhase.Ended);
            module.enabled = true;
            yield return null;
        }

        [UnityTest]
        public IEnumerator TouchDragCancelsScrollAndCanResumeAfterALostRelease([ValueSource(nameof(GridModes))] bool isGrid)
        {
            screen = AddDevice<Touchscreen>();
            GuiCollection view = isGrid ? Collection<GuiGrid>() : Collection<GuiList>();
            view.ResetCount(100);
            yield return null;
            yield return Touch(1, 0, TouchPhase.Began);
            UniTask<GuiStatus> request = view.ScrollTo(12);
            QueueTouch(1, 30, TouchPhase.Moved);
            ProcessPointerNow();
            Assert.AreEqual(GuiStatus.Canceled, request.GetAwaiter().GetResult());
            yield return ReleaseWithoutInputModule();

            int before = view.FirstVisible;
            yield return Touch(2, 0, TouchPhase.Began);
            yield return Touch(2, 60, TouchPhase.Moved);
            Assert.Greater(view.FirstVisible, before);
            int anchor = view.AnchorIndex;
            float offset = Start(anchor);
            view.Insert(0, 1);
            Assert.AreEqual(offset, Start(anchor + 1), .01);
            yield return Touch(2, 90, TouchPhase.Moved);
            Assert.AreEqual(offset - 30, Start(anchor + 1), .01);
            yield return Touch(2, 90, TouchPhase.Ended);
        }

        [UnityTest]
        public IEnumerator PageSettlesAfterALostReleaseAndTheNextDragCanTurnOnePage()
        {
            screen = AddDevice<Touchscreen>();
            GuiPagedScrollView pages = Pages();
            yield return null;
            yield return Touch(1, 0, TouchPhase.Began);
            yield return Touch(1, 30, TouchPhase.Moved);
            Assert.AreNotEqual(Vector2.zero, pages.CurrentPage.anchoredPosition);
            yield return ReleaseWithoutInputModule();
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
            Assert.AreEqual(0, pages.CurrentIndex);

            yield return Touch(2, 0, TouchPhase.Began);
            yield return Touch(2, 80, TouchPhase.Moved);
            yield return Touch(2, 80, TouchPhase.Ended);
            Assert.AreEqual(1, pages.CurrentIndex);
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
        }

        [UnityTest]
        public IEnumerator TapDuringPageChangeStillSettlesOnTheRequestedPageWithOneNotification()
        {
            GuiPagedScrollView pages = Pages();
            int changes = 0;
            pages.PageChanged += _ => ++changes;
            yield return Point(Vector2.zero);
            pages.ShowPage(3);
            PointNow(Vector2.zero, true);
            yield return null;
            Assert.AreNotEqual(Vector2.zero, pages.CurrentPage.anchoredPosition);
            yield return Point(Vector2.zero);
            yield return Until(() => pages.CurrentPage.anchoredPosition == Vector2.zero);
            Assert.AreEqual(3, pages.CurrentIndex);
            Assert.AreEqual(1, changes);
        }
    }
}
