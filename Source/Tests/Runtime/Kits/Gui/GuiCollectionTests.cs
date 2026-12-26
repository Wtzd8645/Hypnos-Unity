using System;
using System.Collections;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiCollectionTests : CollectionFixture
    {
        private static readonly float[] ReleaseOffsets = { 0, 2 };

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyVisibleAndBufferedRecordsAreBoundRegardlessOfCount(bool isGrid)
        {
            GuiCollection view = isGrid ? Collection<GuiGrid>(false, 2) : Collection<GuiList>();
            int columns = isGrid ? 2 : 1;
            int instances = 0;
            foreach (int count in new[] { 100, 100000 })
            {
                view.ResetCount(count);
                Assert.IsTrue(view.IsAtStart);
                Assert.AreEqual(0, view.AnchorIndex);
                view.ScrollTo(40, GuiAlignment.Start, false).GetAwaiter().GetResult();
                Assert.AreEqual(40, view.FirstVisible);
                Assert.AreEqual(40 + 5 * columns - 1, view.LastVisible);
                for (int i = view.FirstVisible; i <= view.LastVisible; ++i)
                {
                    Assert.IsTrue(Items[i].gameObject.activeInHierarchy);
                    Assert.AreEqual((i - 40) / columns * 40, Start(i), .01);
                }

                Assert.AreEqual(7 * columns, Items.Count);
                if (instances != 0)
                {
                    Assert.AreEqual(instances, view.transform.childCount);
                }
                instances = view.transform.childCount;
                Assert.AreEqual(Items.Count, instances);
            }
            view.ResetCount(0);
            Assert.IsEmpty(Items);
            Assert.AreEqual(-1, view.AnchorIndex);
            Assert.AreEqual(-1, view.LastVisible);
            Assert.IsTrue(view.IsAtStart && view.IsAtEnd);
        }

        [UnityTest]
        public IEnumerator ReleasingAfterHoldingStillDoesNotFlingTheList([ValueSource(nameof(ReleaseOffsets))] float sideways)
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(500);
            yield return BeginDrag(Vector2.up * 55);
            Assert.AreEqual(1, list.AnchorIndex);
            float start = Start(1);
            float releaseAt = Time.unscaledTime + .15f;
            yield return Until(() =>
            {
                Assert.AreEqual(1, list.AnchorIndex);
                Assert.AreEqual(start, Start(1), .01);
                return Time.unscaledTime >= releaseAt;
            });
            yield return Point(new Vector2(sideways, 55));
            yield return null;
            Assert.AreEqual(1, list.AnchorIndex);
            Assert.AreEqual(start, Start(1), .01);
        }

        [UnityTest]
        public IEnumerator DefaultWheelNotchMovesAboutOneHundredReferencePixels()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(1000);
            yield return Point(Vector2.zero);
            const float Notch = 1;
            yield return Point(Vector2.zero, false, -Notch);
            float distance = list.AnchorIndex * 40 - Start(list.AnchorIndex);
            TestContext.WriteLine($"Wheel notch {Notch} moved {distance} reference pixels.");
            Assert.AreEqual(100, distance, 1);
        }

        [UnityTest]
        public IEnumerator BindingSeesAwakeContentAndUnbindingPrecedesItsDestruction()
        {
            GuiList list = Collection<GuiList>();
            Child<RectTransform>(list.ItemTemplate, "Label_Name");
            list.ItemTemplate.gameObject.AddComponent<ItemLifetime>();
            int bound = 0;
            int released = 0;
            list.Binding += (index, item) =>
            {
                Assert.IsTrue(item.GetComponent<ItemLifetime>().Content != null);
                ++bound;
            };
            list.Unbinding += (index, item) =>
            {
                Assert.IsTrue(item != null && item.GetComponent<ItemLifetime>().Content != null);
                ++released;
            };
            list.ResetCount(40);
            list.ScrollTo(15, GuiAlignment.Start, false).Forget();
            int active = Items.Count;
            Assert.Greater(active, 0);
            Assert.AreEqual(bound - active, released);
            Object.Destroy(list.gameObject);
            yield return null;
            Assert.AreEqual(bound, released);
        }

        [Test]
        public void ReassigningActiveItemsDoesNotToggleTheirComponents()
        {
            GuiList list = Collection<GuiList>();
            Child<RectTransform>(list.ItemTemplate, "Label_Name");
            list.ItemTemplate.gameObject.AddComponent<ItemLifetime>();
            list.ResetCount(60);
            list.ScrollTo(30, GuiAlignment.Start, false).Forget();
            list.ScrollTo(15, GuiAlignment.Start, false).Forget();
            foreach (RectTransform item in Items.Values)
            {
                Assert.AreEqual(1, item.GetComponent<ItemLifetime>().Enables);
            }
        }

        [UnityTest]
        public IEnumerator ListAndGridKeepOnlyThePeakSetAndReuseInactiveRowsAcrossFrames()
        {
            foreach (int columns in new[] { 1, 3 })
            {
                GuiCollection view = columns == 1 ? Collection<GuiList>() : Collection<GuiGrid>(false, columns);
                ((RectTransform)view.transform).sizeDelta = new Vector2(200, 155);
                view.ResetCount(100);
                view.ScrollTo(30, GuiAlignment.Center, false).Forget();
                RectTransform[] peak = new RectTransform[7 * columns];
                Assert.AreEqual(peak.Length, Items.Count);
                Items.Values.CopyTo(peak, 0);
                foreach (int count in new[] { 100, 100000 })
                {
                    view.ResetCount(count);
                    view.ScrollTo(30, GuiAlignment.Start, false).Forget();
                    yield return null;
                    Assert.AreEqual(6 * columns, Items.Count);
                    Assert.AreEqual(peak.Length, view.transform.childCount);
                    foreach (RectTransform item in peak)
                    {
                        Assert.IsTrue(item != null);
                        Assert.AreEqual(Items.ContainsValue(item), item.gameObject.activeSelf);
                    }
                    view.ScrollTo(30 + columns, GuiAlignment.Center, false).Forget();
                    yield return null;
                    CollectionAssert.AreEquivalent(peak, Items.Values);
                }
                Object.Destroy(view.gameObject);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator DisablePreservesPositionAndDestroyReleasesAllBindings()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(50);
            list.ScrollTo(20, GuiAlignment.Start, false).Forget();
            list.gameObject.SetActive(false);
            yield return null;
            list.gameObject.SetActive(true);
            Assert.AreEqual(50, list.Count);
            Assert.AreEqual(20, list.AnchorIndex);
            Assert.AreEqual(0, Start(20), .01);
            Object.Destroy(list.gameObject);
            yield return null;
            Assert.IsEmpty(Items);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LayoutAfterBindingDeterminesLengthAndLaterResizingPreservesAnchor(bool isHorizontal)
        {
            GuiList list = Collection<GuiList>(isHorizontal);
            list.EstimatedLength = 500;
            LayoutElement element = list.ItemTemplate.gameObject.AddComponent<LayoutElement>();
            ContentSizeFitter fitter = element.gameObject.AddComponent<ContentSizeFitter>();
            if (isHorizontal)
            {
                fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            else
            {
                fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            }
            float extra = 0;
            list.Binding += (index, item) =>
            {
                LayoutElement size = item.GetComponent<LayoutElement>();
                size.preferredWidth = size.preferredHeight = 8 + index % 3 + extra;
            };
            list.ResetCount(1000);
            list.ScrollTo(300, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(300, list.FirstVisible);
            float position = 0;
            for (int i = 300; position < 200; ++i)
            {
                Assert.AreEqual(position, Start(i, isHorizontal), .01);
                position += 8 + i % 3;
            }
            extra = 60;
            list.Refresh(299, 1);
            Assert.AreEqual(0, Start(300, isHorizontal), .01);
        }

        [UnityTest]
        public IEnumerator AutomaticLinesReflowAroundSameRecordInBothDirections()
        {
            foreach (bool isHorizontal in new[] { false, true })
            {
                GuiGrid grid = Collection<GuiGrid>(isHorizontal, 0);
                grid.ResetCount(500);
                grid.ScrollTo(50, GuiAlignment.Start, false).Forget();
                Assert.AreEqual(50, grid.AnchorIndex);
                Assert.AreEqual(74, grid.LastVisible);
                grid.Insert(0, 1);
                Assert.AreEqual(0, Start(51, isHorizontal), .01);
                grid.Remove(0, 1);
                Assert.AreEqual(0, Start(49, isHorizontal), .01);
                grid.ScrollTo(50, GuiAlignment.Start, false).Forget();
                RectTransform rect = (RectTransform)grid.transform;
                rect.sizeDelta = isHorizontal ? new Vector2(200, 120) : new Vector2(120, 200);
                yield return Until(() => grid.FirstVisible == 48);
                Assert.AreEqual(62, grid.LastVisible);
                Assert.AreEqual(0, Start(50, isHorizontal), .01);
                Assert.AreEqual(new Vector2(40, 40), Items[50].rect.size);
                Object.Destroy(grid.gameObject);
                yield return null;
            }
        }

        [Test]
        public void EditsPreserveRecordsAndReplaceRemovedAnchorWithinBounds()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(60);
            list.ScrollTo(20, GuiAlignment.Start, false).Forget();
            EditAroundAnchor(list);
            list.Remove(20, 3);
            Assert.AreEqual(0, Start(20), .01);
            list.ScrollTo(56, GuiAlignment.Start, false).Forget();
            Assert.IsTrue(list.IsAtEnd);
            list.Remove(55, 2);
            Assert.AreEqual(50, list.AnchorIndex);
            Assert.AreEqual(160, Start(54), .01);
            list.Remove(0, list.Count);
            Assert.IsTrue(list.IsAtStart && list.IsAtEnd);
        }

        [Test]
        public void RefreshAtTheEndKeepsTheAnchorWhenTheEstimateIsTooShort()
        {
            GuiList list = Collection<GuiList>();
            list.EstimatedLength = 10;
            list.ResetCount(100);
            list.ScrollTo(99, GuiAlignment.End, false).Forget();
            Assert.AreEqual(95, list.AnchorIndex);
            list.Refresh(97, 2);
            Assert.AreEqual(95, list.AnchorIndex);
            Assert.AreEqual(0, Start(95), .01);
            Assert.IsTrue(list.IsAtEnd);
        }

        [Test]
        public void RemovingLastAnchorShowsPreviousRecordAtItsOffsetWhenItFits()
        {
            GuiList list = Collection<GuiList>();
            list.Binding += (index, item) => item.sizeDelta = new Vector2(200, 300);
            list.ResetCount(10);
            list.ScrollTo(9, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(9, list.AnchorIndex);
            list.Remove(9, 1);
            Assert.AreEqual(8, list.AnchorIndex);
            Assert.AreEqual(0, Start(8), .01);
        }

        [Test]
        public void InsertionFromStartHandlerRunsAfterNotificationAndCanReachStartAgain()
        {
            GuiList list = Collection<GuiList>();
            int calls = 0;
            bool isLoading = false;
            list.StartReached += () =>
            {
                Assert.IsFalse(isLoading);
                if (++calls == 1)
                {
                    isLoading = true;
                    list.Insert(0, 3);
                    Assert.AreEqual(0, Start(0), .01);
                    isLoading = false;
                }
            };
            list.ResetCount(40);
            Assert.AreEqual(0, Start(3), .01);
            list.ScrollTo(0, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(2, calls);
        }

        private void EditAroundAnchor(GuiCollection view)
        {
            int anchor = view.AnchorIndex;
            float position = Start(anchor);
            foreach (int index in new[] { 0, anchor + 1, view.Count - 1 })
            {
                view.Insert(index, 2);
                Assert.AreEqual(position, Start(index <= anchor ? anchor + 2 : anchor), .01);
                view.Remove(index, 2);
                Assert.AreEqual(position, Start(anchor), .01);
                view.Refresh(index, 1);
                Assert.AreEqual(position, Start(anchor), .01);
            }
        }

        [UnityTest]
        public IEnumerator GridEditsDuringDragInertiaAndProgrammaticScrollPreserveTheScrollingAxis()
        {
            GuiGrid grid = Collection<GuiGrid>(false, 2);
            yield return CheckMovingEdits(grid);
        }

        [UnityTest]
        public IEnumerator EditsDuringDragInertiaAndAnimationPreserveOffsetAndMotion()
        {
            yield return CheckMovingEdits(Collection<GuiList>());
        }

        private IEnumerator CheckMovingEdits(GuiCollection list)
        {
            list.ResetCount(5000);
            list.ScrollTo(100, GuiAlignment.Start, false).Forget();
            yield return BeginDrag(Vector2.up * 20);
            EditAroundAnchor(list);
            float position = Start(100);
            PointNow(Vector2.up * 35, true);
            Assert.AreEqual(position - 15, Start(100), .1);
            PointNow(Vector2.up * 35);
            EditAroundAnchor(list);
            int anchor = list.AnchorIndex;
            float start = Start(anchor);
            yield return null;
            Assert.IsTrue(list.AnchorIndex > anchor || Start(anchor) < start);
            UniTask<GuiStatus> task = list.ScrollTo(2000, GuiAlignment.Center, true);
            Assert.IsFalse(task.Status.IsCompleted());
            EditAroundAnchor(list);
            list.Insert(1, 3);
            Assert.IsFalse(task.Status.IsCompleted());
            yield return null;
            yield return Until(() =>
            {
                if (task.Status.IsCompleted())
                {
                    return true;
                }
                EditAroundAnchor(list);
                return false;
            });
            Assert.AreEqual(GuiStatus.Succeeded, task.GetAwaiter().GetResult());
            Assert.AreEqual(80, Start(2003), .01);
        }

        [UnityTest]
        public IEnumerator AllAlignmentsUseMeasuredTargetsWithoutBlankFrames()
        {
            GuiList list = Collection<GuiList>();
            list.EstimatedLength = 180;
            list.Binding += (i, item) => item.sizeDelta = new Vector2(200, i % 2 == 0 ? 12 : 32);
            list.ResetCount(5000);
            foreach (bool shouldAnimate in new[] { false, true })
            {
                foreach (GuiAlignment alignment in Enum.GetValues(typeof(GuiAlignment)))
                {
                    int index = (shouldAnimate ? 2200 : 1000) + 200 * (int)alignment;
                    UniTask<GuiStatus> task = list.ScrollTo(index, alignment, shouldAnimate);
                    float deadline = Time.realtimeSinceStartup + 4;
                    while (!task.Status.IsCompleted())
                    {
                        Assert.Less(Time.realtimeSinceStartup, deadline);
                        float edge = Start(list.FirstVisible);
                        Assert.LessOrEqual(edge, .01f);
                        for (int i = list.FirstVisible; i <= list.LastVisible; ++i)
                        {
                            Assert.AreEqual(edge, Start(i), .01);
                            edge += Items[i].rect.height;
                        }
                        Assert.GreaterOrEqual(edge, 199.99f);
                        yield return null;
                    }
                    Assert.AreEqual(GuiStatus.Succeeded, task.GetAwaiter().GetResult());
                    Assert.AreEqual((int)alignment * 94, Start(index), .01);
                }
            }
            list.ScrollTo(0, GuiAlignment.End, false).Forget();
            Assert.IsTrue(list.IsAtStart);
            list.ScrollTo(4999, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(168, Start(4999), .01);
            Assert.IsTrue(list.IsAtEnd);
        }

        [UnityTest]
        public IEnumerator EachInterruptionCancelsTheOutstandingScroll()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(200);
            UniTask<GuiStatus> first = list.ScrollTo(50, GuiAlignment.Start, true);
            UniTask<GuiStatus> second = list.ScrollTo(80, GuiAlignment.Start, true);
            Assert.AreEqual(GuiStatus.Canceled, first.GetAwaiter().GetResult());
            list.Remove(79, 3);
            Assert.AreEqual(GuiStatus.Canceled, second.GetAwaiter().GetResult());
            UniTask<GuiStatus> third = list.ScrollTo(100, GuiAlignment.Start, true);
            list.enabled = false;
            Assert.AreEqual(GuiStatus.Canceled, third.GetAwaiter().GetResult());
            list.enabled = true;
            yield return Point(Vector2.zero);
            yield return Point(Vector2.zero, true);
            UniTask<GuiStatus> fourth = list.ScrollTo(100, GuiAlignment.Start, true);
            PointNow(Vector2.up * 30, true);
            Assert.AreEqual(GuiStatus.Canceled, fourth.GetAwaiter().GetResult());
        }

        [Test]
        public void EdgeNotificationsCanLoadMoreWithoutRecursing()
        {
            GuiList list = Collection<GuiList>();
            int starts = 0;
            int ends = 0;
            bool isNotifying = false;
            list.StartReached += () =>
            {
                Assert.IsFalse(isNotifying);
                ++starts;
            };
            list.EndReached += () =>
            {
                Assert.IsFalse(isNotifying);
                isNotifying = true;
                ++ends;
                if (list.Count < 6)
                {
                    list.Insert(list.Count, 2);
                }
                isNotifying = false;
            };
            list.ResetCount(0);
            Assert.AreEqual(3, ends);
            Assert.AreEqual(4, starts);
            Assert.AreEqual(0, Start(0), .01);
            list.ScrollTo(5, GuiAlignment.End, false).Forget();
            list.Refresh(5, 1);
            Assert.AreEqual(4, ends);
            list.ScrollTo(0, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(5, starts);
        }

        [Test]
        public void InvalidArgumentsAndReentrantEditsLeaveStateIntact()
        {
            GuiList list = Collection<GuiList>();
            int calls = 0;
            void OnItem(int index, RectTransform item)
            {
                ++calls;
                Assert.Throws<InvalidOperationException>(() => list.ResetCount(0));
                Assert.Throws<InvalidOperationException>(() => list.Insert(0, 1));
                Assert.Throws<InvalidOperationException>(() => list.Remove(0, 1));
                Assert.Throws<InvalidOperationException>(() => list.Refresh(0, 1));
            }
            list.Binding += OnItem;
            list.Unbinding += OnItem;
            list.ResetCount(20);
            list.ScrollTo(10, GuiAlignment.Start, false).Forget();
            list.Binding -= OnItem;
            list.Unbinding -= OnItem;
            Assert.Greater(calls, Items.Count);
            Assert.Throws<ArgumentOutOfRangeException>(() => list.ResetCount(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Insert(21, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Insert(0, int.MaxValue));
            foreach (Action<int, int> edit in new Action<int, int>[] { list.Insert, list.Remove, list.Refresh })
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => edit(-1, 1));
                Assert.Throws<ArgumentOutOfRangeException>(() => edit(0, -1));
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Remove(19, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.Refresh(19, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => list.ScrollTo(20, GuiAlignment.Start, false));
            Assert.AreEqual(20, list.Count);
            Assert.AreEqual(10, list.AnchorIndex);
            Assert.AreEqual(0, Start(10), .01);
        }

        [Test]
        public void CallbackFailuresAreReportedAfterAllRebindingsAndViewRemainsUsable()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(20);
            InvalidOperationException error = new InvalidOperationException("Consumer failure");
            void OnFailure(int index, RectTransform item) => throw error;
            list.Binding += OnFailure;
            Assert.AreSame(error, Assert.Throws<InvalidOperationException>(() => list.Refresh(0, 1)));
            Assert.AreEqual(GuiStatus.Succeeded, list.ScrollTo(0, GuiAlignment.Start, false).GetAwaiter().GetResult());
            list.Unbinding += OnFailure;
            AggregateException errors = Assert.Throws<AggregateException>(() => list.Refresh(1, 3));
            Assert.AreEqual(6, errors.InnerExceptions.Count);
            list.Binding -= OnFailure;
            list.Unbinding -= OnFailure;
            Assert.AreEqual(6, Items.Count);
            list.ScrollTo(15, GuiAlignment.Start, false).Forget();
            Assert.AreEqual(15, list.AnchorIndex);
        }
    }
}
