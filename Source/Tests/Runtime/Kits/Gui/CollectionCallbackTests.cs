using System;
using System.Text.RegularExpressions;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class CollectionCallbackTests : CollectionFixture
    {
        private GuiList SelectedRow(Action<GuiList> onDeselect)
        {
            GuiList list = Collection<GuiList>();
            list.ItemTemplate.gameObject.AddComponent<Button>();
            list.ResetCount(20);
            EventTrigger.Entry deselect = new() { eventID = EventTriggerType.Deselect };
            deselect.callback.AddListener(_ => onDeselect(list));
            Items[2].gameObject.AddComponent<EventTrigger>().triggers.Add(deselect);
            Events.SetSelectedGameObject(Items[2].gameObject);
            return list;
        }

        [TestCase("insert", 21)]
        [TestCase("remove", 17)]
        [TestCase("refresh", 19)]
        [TestCase("reset", 1)]
        [TestCase("scroll", 19)]
        public void DeselectMayChangeRecordsWhileTheSelectedRowIsRemoved(string operation, int count)
        {
            int calls = 0;
            int refreshes = 0;
            UniTask<GuiStatus> scroll = default;
            GuiList list = SelectedRow(view =>
            {
                ++calls;
                switch (operation)
                {
                    case "insert": view.Insert(0, 2); break;
                    case "remove": view.Remove(0, 2); break;
                    case "refresh": view.Refresh(0, 1); break;
                    case "reset": view.ResetCount(1); break;
                    case "scroll": scroll = view.ScrollTo(10, GuiAlignment.Start, false); break;
                }
            });
            list.Binding += (index, item) =>
            {
                Assert.That(index, Is.InRange(0, list.Count - 1));
                if (index == 0)
                {
                    ++refreshes;
                }
            };
            list.Remove(2, 1);
            Assert.AreEqual(1, calls);
            Assert.AreEqual(count, list.Count);
            if (operation == "refresh")
            {
                Assert.AreEqual(1, refreshes);
            }
            if (operation == "scroll")
            {
                Assert.AreEqual(GuiStatus.Succeeded, scroll.GetAwaiter().GetResult());
                Assert.AreEqual(10, list.AnchorIndex);
            }
            for (int i = list.FirstVisible; i <= list.LastVisible; ++i)
            {
                Assert.IsTrue(Items[i].gameObject.activeSelf);
            }
            list.Insert(0, 1);
            list.ResetCount(0);
            Assert.IsEmpty(Items);
        }

        [Test]
        public void DestroyingCollectionOnDeselectReleasesExactlyTheBoundItems()
        {
            GuiList list = SelectedRow(view => Object.DestroyImmediate(view.gameObject));
            list.Remove(2, 1);
            Assert.IsTrue(list == null);
            Assert.IsEmpty(Items);
        }

        [TestCase("create", "reset")]
        [TestCase("enable", "reset")]
        [TestCase("disable", "reset")]
        [TestCase("layout", "reset")]
        [TestCase("bind", "reset")]
        [TestCase("unbind", "reset")]
        [TestCase("enable", "insert", true)]
        [TestCase("layout", "remove")]
        [TestCase("disable", "refresh")]
        public void ItemUpdatesRejectDataChangesAndKeepAllVisibleRows(string phase, string operation, bool isGrid = false)
        {
            GuiCollection list = isGrid ? Collection<GuiGrid>() : Collection<GuiList>();
            list.ItemTemplate.gameObject.AddComponent<CollectionItemCallbacks>();
            bool hasAttempted = false;
            void Edit()
            {
                if (hasAttempted)
                {
                    return;
                }
                hasAttempted = true;
                switch (operation)
                {
                    case "insert": list.Insert(0, 1); break;
                    case "remove": list.Remove(0, 1); break;
                    case "refresh": list.Refresh(0, 1); break;
                    default: list.ResetCount(1); break;
                }
            }

            if (phase == "create")
            {
                list.gameObject.AddComponent<CollectionItemCallbacks>().ChildrenChanged = Edit;
            }
            else
            {
                list.ResetCount(phase == "layout" ? 5 : 6);
                foreach (RectTransform item in Items.Values)
                {
                    CollectionItemCallbacks callbacks = item.GetComponent<CollectionItemCallbacks>();
                    switch (phase)
                    {
                        case "enable": callbacks.Enabled = Edit; break;
                        case "disable": callbacks.Disabled = Edit; break;
                        case "layout": callbacks.Layout = Edit; break;
                    }
                }
                if (phase == "enable")
                {
                    list.ResetCount(0);
                }
            }

            list.Binding += (index, item) =>
            {
                if (phase == "bind")
                {
                    Edit();
                }
                item.name = $"Item_Record{index}";
            };
            if (phase == "unbind")
            {
                list.Unbinding += (_, _) => Edit();
            }

            if (phase == "layout")
            {
                Assert.Throws<InvalidOperationException>(() => list.Refresh(0, 5));
            }
            else if (phase == "bind" || phase == "unbind")
            {
                Assert.Throws<InvalidOperationException>(() => list.ResetCount(5));
            }
            else
            {
                LogAssert.Expect(LogType.Exception, new Regex(nameof(InvalidOperationException)));
                list.ResetCount(5);
            }
            Assert.IsTrue(hasAttempted);
            AssertVisibleRows(list);
            list.Refresh(4, 1);
            AssertVisibleRows(list);
            for (int index = 0; index < 5; ++index)
            {
                Assert.AreEqual($"Item_Record{index}", Items[index].name);
            }
        }

        private void AssertVisibleRows(GuiCollection list)
        {
            Assert.AreEqual(5, list.Count);
            Assert.AreEqual(0, list.FirstVisible);
            Assert.AreEqual(4, list.LastVisible);
            Assert.AreEqual(5, Items.Count);
            foreach (Transform child in list.transform)
            {
                Assert.AreEqual(Items.ContainsValue((RectTransform)child), child.gameObject.activeSelf);
            }
            for (int index = 0; index < 5; ++index)
            {
                Assert.IsTrue(Items[index].gameObject.activeInHierarchy);
                Assert.AreEqual(index * 40, Start(index), .01);
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ReplacingWithFewerRecordsAtAnEdgeBindsOnlyRemainingIndices(bool isStart)
        {
            GuiList list = Collection<GuiList>();
            void OnReached()
            {
                if (list.Count > 2)
                {
                    list.ResetCount(2);
                }
            }
            if (isStart)
            {
                list.StartReached += OnReached;
            }
            else
            {
                list.EndReached += OnReached;
            }
            list.Binding += (index, _) => Assert.That(index, Is.InRange(0, list.Count - 1));
            list.ResetCount(5);
            Assert.AreEqual(2, list.Count);
            CollectionAssert.AreEquivalent(new[] { 0, 1 }, Items.Keys);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DestroyingCollectionAtAnEdgeReleasesAllBindings(bool isStart)
        {
            GuiList list = Collection<GuiList>();
            if (isStart)
            {
                list.StartReached += () => Object.DestroyImmediate(list.gameObject);
                list.EndReached += () => Assert.Fail("Already destroyed.");
            }
            else
            {
                list.EndReached += () => Object.DestroyImmediate(list.gameObject);
            }
            list.ResetCount(5);
            Assert.IsTrue(list == null);
            Assert.IsEmpty(Items);
        }

        [TestCase("bind")]
        [TestCase("unbind")]
        [TestCase("enable")]
        [TestCase("disable")]
        [TestCase("create")]
        public void DestroyingTheViewDuringAnItemUpdateReleasesEveryAssignment(string phase)
        {
            GuiList list = Collection<GuiList>();
            list.ItemTemplate.gameObject.AddComponent<CollectionItemCallbacks>();
            bool hasStarted = false;
            void DestroyView()
            {
                if (!hasStarted)
                {
                    hasStarted = true;
                    Object.DestroyImmediate(list);
                }
            }

            if (phase == "create")
            {
                list.gameObject.AddComponent<CollectionItemCallbacks>().ChildrenChanged = DestroyView;
            }
            else
            {
                list.ResetCount(6);
                CollectionItemCallbacks row = Items[0].GetComponent<CollectionItemCallbacks>();
                switch (phase)
                {
                    case "bind": list.Binding += (_, _) => DestroyView(); break;
                    case "unbind": list.Unbinding += (_, _) => DestroyView(); break;
                    case "disable": row.Disabled = DestroyView; break;
                    case "enable":
                        list.ResetCount(0);
                        row.Enabled = DestroyView;
                        break;
                }
            }
            list.ResetCount(phase == "disable" ? 0 : 6);
            Assert.IsTrue(list == null);
            Assert.IsEmpty(Items);
        }

        [Test]
        public void DisablingDuringBindingCancelsScrollingAndRestoresTheViewport()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(10);
            list.Binding += (index, _) =>
            {
                if (index == 8)
                {
                    list.enabled = false;
                }
            };
            Assert.AreEqual(GuiStatus.Canceled, list.ScrollTo(5, GuiAlignment.Start, false).GetAwaiter().GetResult());
            Assert.IsFalse(list.enabled);
            list.enabled = true;
            Assert.AreEqual(10, list.Count);
            Assert.AreEqual(5, list.AnchorIndex);
            for (int index = 5; index < 10; ++index)
            {
                Assert.IsTrue(Items[index].gameObject.activeInHierarchy);
                Assert.AreEqual((index - 5) * 40, Start(index), .01);
            }
        }

        [Test]
        public void ScrollRequestedDuringActivationReachesTheNewTarget()
        {
            GuiList list = Collection<GuiList>();
            list.ItemTemplate.gameObject.AddComponent<CollectionItemCallbacks>();
            list.ResetCount(1);
            CollectionItemCallbacks row = Items[0].GetComponent<CollectionItemCallbacks>();
            list.ResetCount(0);
            UniTask<GuiStatus> request = default;
            int starts = 0;
            list.StartReached += () => ++starts;
            row.Enabled = () => request = list.ScrollTo(10, GuiAlignment.Start, false);
            list.ResetCount(20);
            Assert.AreEqual(GuiStatus.Succeeded, request.GetAwaiter().GetResult());
            Assert.AreEqual(0, starts);
            Assert.AreEqual(10, list.AnchorIndex);
            Assert.AreEqual(0, Start(10), .01);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LayoutInterruptedByAnEditIsMeasuredOnTheNextUpdate(bool hasBindingFailure)
        {
            GuiList list = Collection<GuiList>();
            list.ItemTemplate.gameObject.AddComponent<CollectionItemCallbacks>();
            list.ResetCount(5);
            CollectionItemCallbacks row = Items[0].GetComponent<CollectionItemCallbacks>();
            row.Layout = () =>
            {
                row.Layout = () => Items[0].sizeDelta = new Vector2(200, 60);
                list.ResetCount(1);
            };
            if (hasBindingFailure)
            {
                Exception failure = new Exception("Binding");
                void OnBinding(int index, RectTransform item) => throw failure;
                list.Binding += OnBinding;
                AggregateException errors = Assert.Throws<AggregateException>(() => list.Refresh(0, 1));
                list.Binding -= OnBinding;
                Assert.That(errors.InnerExceptions, Has.Count.EqualTo(2));
                Assert.That(errors.InnerExceptions, Does.Contain(failure));
                Assert.That(errors.InnerExceptions, Has.Some.InstanceOf<InvalidOperationException>());
            }
            else
            {
                Assert.Throws<InvalidOperationException>(() => list.Refresh(0, 1));
            }
            list.Refresh(4, 1);
            Assert.AreEqual(5, list.Count);
            Assert.AreEqual(4, list.LastVisible);
            for (int index = 1; index < 5; ++index)
            {
                Assert.AreEqual(index * 40 + 20, Start(index), .01);
            }
        }

        [Test]
        public void CountNeutralReplacementAtStartIsOneArrival()
        {
            GuiList list = Collection<GuiList>();
            int calls = 0;
            list.StartReached += () =>
            {
                if (++calls <= 3)
                {
                    list.Remove(1, 1);
                    list.Insert(1, 1);
                }
            };
            list.ResetCount(2);
            Assert.AreEqual(1, calls);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(20)]
        public void ResettingUnchangedCountAtEitherEdgeDoesNotRepeatArrival(int count)
        {
            GuiList list = Collection<GuiList>();
            int starts = 0;
            int ends = 0;
            list.StartReached += () =>
            {
                if (++starts <= 3)
                {
                    list.ResetCount(list.Count);
                }
            };
            list.EndReached += () =>
            {
                if (++ends <= 3)
                {
                    list.ResetCount(list.Count);
                }
            };
            list.ResetCount(count);
            Assert.AreEqual(1, starts);
            if (count > 5)
            {
                list.ScrollTo(count - 1, GuiAlignment.End, false).Forget();
                Assert.AreEqual(2, starts);
            }
            Assert.AreEqual(1, ends);
        }

        [Test]
        public void ZeroHeightViewportHasNoVisibleRecordEvenInsideAnItem()
        {
            GuiList list = Collection<GuiList>();
            list.ResetCount(10);
            ((RectTransform)list.transform).sizeDelta = new Vector2(200, 0);
            list.ScrollTo(3, GuiAlignment.Center, false).Forget();
            Assert.AreEqual(-1, list.AnchorIndex);
            Assert.AreEqual(-1, list.LastVisible);
            ((RectTransform)list.transform).sizeDelta = new Vector2(200, 5);
            list.ScrollTo(3, GuiAlignment.Center, false).Forget();
            Assert.AreEqual(3, list.AnchorIndex);
            Assert.AreEqual(3, list.LastVisible);
        }

        [Test]
        public void BindingFailureIsReportedAfterAnEdgeHandlerFinishesEditing()
        {
            GuiList list = Collection<GuiList>();
            Exception binding = new Exception("Binding");
            list.Binding += (index, item) =>
            {
                if (index == 0)
                {
                    throw binding;
                }
            };
            list.StartReached += () =>
            {
                if (list.Count == 2)
                {
                    list.Insert(2, 1);
                }
            };
            Assert.AreSame(binding, Assert.Throws<Exception>(() => list.ResetCount(2)));
            Assert.IsTrue(Items.ContainsKey(2));
            list.Refresh(2, 1);
        }
    }
}
