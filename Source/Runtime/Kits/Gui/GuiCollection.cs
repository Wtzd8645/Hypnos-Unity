using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Attach to a clipped viewport. Configure before ResetCount and populate items during Binding.</summary>
    /// <remarks>During item updates, edits throw <see cref="InvalidOperationException"/> except in
    /// <see cref="StartReached"/>, <see cref="EndReached"/> and deselection of a released item.</remarks>
    [RequireComponent(typeof(RectTransform))]
    [DisallowMultipleComponent]
    public abstract partial class GuiCollection : MonoBehaviour
    {
        private enum UpdatePhase
        {
            Idle,
            Updating,
            Notifying,
            Destroyed
        }

        private sealed class Item
        {
            internal RectTransform Rect;
            internal int Index;
            internal int BoundIndex = -1;
            internal bool ShouldBind;
            internal bool ShouldLayout;
        }

        public event Action<int, RectTransform> Binding;
        /// <summary>Stop pending work for this assignment before the item is reused.</summary>
        public event Action<int, RectTransform> Unbinding;
        public event Action StartReached;
        public event Action EndReached;

        [SerializeField] private RectTransform itemTemplate;
        [SerializeField] private bool isHorizontal;
        [SerializeField, Min(0)] private float buffer;
        [SerializeField] private Scrollbar scrollbar;

        private readonly List<Item> items = new();
        private readonly List<GuiTooltipTrigger> hints = new();
        private readonly List<Item> recycled = new();
        private readonly Dictionary<int, Item> byIndex = new();
        private Vector2 viewSize;
        private UpdatePhase phase;
        private Item bindingItem;
        private bool shouldUpdate;
        private int startCount = -1;
        private int endCount = -1;
        private List<Exception> failures;

        public RectTransform ItemTemplate { get => itemTemplate; set => itemTemplate = value; }
        public bool IsHorizontal { get => isHorizontal; set => isHorizontal = value; }
        public float Buffer { get => buffer; set => buffer = Mathf.Max(0, value); }
        public int Count => Layout?.Count ?? 0;

        /// <summary>Visible bounds are inclusive. Both are -1 when no item intersects the viewport.</summary>
        public int FirstVisible
        {
            get
            {
                if (Count == 0 || ViewLength == 0 || Breadth == 0)
                {
                    return -1;
                }
                int first = Layout.FirstAfter(motion.Position);
                return first <= Layout.LastBefore(motion.Position + ViewLength) ? first : -1;
            }
        }
        public int LastVisible => FirstVisible < 0 ? -1 : Layout.LastBefore(motion.Position + ViewLength);
        public int AnchorIndex => FirstVisible;
        public bool IsAtStart => motion.Position <= 0;
        public bool IsAtEnd => motion.Position >= Limit;

        internal IItemArrangement Layout { get; set; }
        private RectTransform View => (RectTransform)transform;
        internal float Breadth => Mathf.Max(0, isHorizontal ? View.rect.height : View.rect.width);
        private float ViewLength => Mathf.Max(0, isHorizontal ? View.rect.width : View.rect.height);
        private double Limit => Count == 0 ? 0 : Math.Max(0, Layout.Extent - ViewLength);

        protected void OnEnable()
        {
            if (scrollbar != null)
            {
                scrollbar.onValueChanged.AddListener(OnScrollbarChanged);
            }
            if (Layout != null)
            {
                UpdateView();
            }
        }

        protected void OnDisable()
        {
            shouldUpdate = true;
            if (scrollbar != null)
            {
                scrollbar.onValueChanged.RemoveListener(OnScrollbarChanged);
            }
            StopScrolling();
        }

        protected void OnDestroy()
        {
            bool isUpdating = phase != UpdatePhase.Idle;
            phase = UpdatePhase.Destroyed;
            Binding = null;
            scrollbar = null;
            foreach (Item item in items)
            {
                if (item.BoundIndex >= 0)
                {
                    Notify(Unbinding, item.BoundIndex, item.Rect);
                }
            }
            // Empty the work list now, but let an in-flight Instantiate return before destroying its clone.
            recycled.AddRange(items);
            items.Clear();
            byIndex.Clear();
            Layout = null;
            if (!isUpdating)
            {
                DestroyItems();
                ReportFailures();
            }
        }

        protected void LateUpdate()
        {
            if (Layout == null)
            {
                return;
            }

            if (motion.IsDragging && dragPointer.HasReleased)
            {
                StopScrolling();
            }
            FollowNavigation();
            double previous = motion.Position;
            motion.Advance(Time.unscaledDeltaTime, TargetPosition());
            if (previous != motion.Position || IsArriving || View.rect.size != viewSize || HasResizedItems())
            {
                UpdateView();
            }
        }

        private void DestroyItems()
        {
            foreach (Item item in recycled)
            {
                if (item.Rect != null)
                {
                    Destroy(item.Rect.gameObject);
                }
            }
            recycled.Clear();
        }

        private bool HasResizedItems()
        {
            if (Layout is not IVariableLengthArrangement)
            {
                return false;
            }
            foreach (Item item in items)
            {
                if (TryGetChangedLength(item, out _))
                {
                    return true;
                }
            }
            return false;
        }

        private bool TryGetChangedLength(Item item, out float length)
        {
            length = isHorizontal ? item.Rect.rect.width : item.Rect.rect.height;
            return length > 0 && length != Layout.Length(item.Index);
        }

        internal abstract IItemArrangement CreateArrangement(int count);
        internal abstract void ChangeCount(int index, int removed, int inserted);
        internal abstract void SizeItem(RectTransform item);

        /// <summary>Replace all records and return to the beginning. Zero is a valid count.</summary>
        /// <remarks>An unchanged count does not repeat <see cref="StartReached"/> or <see cref="EndReached"/> at the same edge,
        /// so call <c>ResetCount(0)</c> first when replacing records with the same count and continuing to load.</remarks>
        public void ResetCount(int count)
        {
            CheckEdit(0, count, int.MaxValue);
            if (count > 0 && itemTemplate == null)
            {
                throw new InvalidOperationException("Assign an item template before adding records.");
            }

            Layout = CreateArrangement(count);
            viewSize = View.rect.size;
            foreach (Item item in items)
            {
                item.Index = -1;
            }
            motion.Position = 0;
            StopScrolling();
            UpdateView();
        }

        public void Insert(int index, int count)
        {
            CheckEdit(index, count, int.MaxValue - Count);
            if (count == 0)
            {
                return;
            }
            if (Layout == null || itemTemplate == null)
            {
                ResetCount(Count + count);
                return;
            }
            Edit(index, 0, count);
        }

        public void Remove(int index, int count)
        {
            CheckEdit(index, count, Count - index);
            if (count > 0)
            {
                Edit(index, count, 0);
            }
        }

        /// <summary>Rebind the displayed part of a changed range and invalidate old length estimates.</summary>
        public void Refresh(int index, int count)
        {
            CheckEdit(index, count, Count - index);
            if (count == 0)
            {
                return;
            }

            int anchor = AnchorIndex;
            double offset = Offset(anchor);
            if (Layout is IVariableLengthArrangement arrangement)
            {
                for (int i = index; i < index + count; ++i)
                {
                    // Keep the last measurement until the rebound rect is ready. Clamping to a
                    // short estimate here would move the anchor away from the end prematurely.
                    if (!byIndex.ContainsKey(i))
                    {
                        arrangement.ResetLength(i);
                    }
                }
            }
            foreach (Item item in items)
            {
                if (item.Index >= index && item.Index < index + count)
                {
                    item.ShouldBind = true;
                }
            }
            Restore(anchor, offset);
            UpdateView();
        }

        private void CheckEdit(int index, int count, int maximum)
        {
            if (phase == UpdatePhase.Updating || phase == UpdatePhase.Destroyed)
            {
                if (bindingItem != null)
                {
                    bindingItem.ShouldBind = true;
                }
                throw new InvalidOperationException("Cannot edit records during an item update.");
            }
            CheckRange(index, count, maximum);
        }

        private void CheckRange(int index, int count, int maximum)
        {
            if (index < 0 || index > Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            if (count < 0 || count > maximum)
            {
                throw new ArgumentOutOfRangeException(nameof(count));
            }
        }

        private void Edit(int index, int removed, int inserted)
        {
            int Remap(int old)
            {
                if (old < index)
                {
                    return old;
                }
                return old < index + removed ? -1 : old - removed + inserted;
            }

            int anchor = AnchorIndex;
            double offset = Offset(anchor);
            ChangeCount(index, removed, inserted);
            foreach (Item item in items)
            {
                item.Index = Remap(item.Index);
            }
            if (anchor >= 0)
            {
                int next = Remap(anchor);
                Restore(next < 0 ? Math.Min(index, Count - 1) : next, offset);
            }

            if (targetIndex >= 0)
            {
                targetIndex = Remap(targetIndex);
                if (targetIndex < 0)
                {
                    StopScrolling();
                }
            }
            UpdateView();
        }

        private double Offset(int index) => index < 0 ? 0 : Layout.Start(index) - motion.Position;

        private void Restore(int index, double offset)
        {
            if (index >= 0)
            {
                motion.Position = Layout.Start(index) - offset;
            }
        }

        private void UpdateView()
        {
            shouldUpdate = true;
            if (phase != UpdatePhase.Idle)
            {
                return;
            }

            phase = UpdatePhase.Updating;
            try
            {
                // Finish queued work (including a scroll requested by an item) before reporting an edge.
                while (phase != UpdatePhase.Destroyed && isActiveAndEnabled)
                {
                    if (shouldUpdate)
                    {
                        UpdateItems();
                        continue;
                    }
                    // Only the settled count matters. A handler may replace records in several edits.
                    if (!IsAtStart)
                    {
                        startCount = -1;
                    }
                    if (!IsAtEnd)
                    {
                        endCount = -1;
                    }
                    if (IsAtStart && startCount != Count)
                    {
                        startCount = Count;
                        NotifyAllowingEdits(StartReached);
                    }
                    else if (IsAtEnd && endCount != Count)
                    {
                        endCount = Count;
                        NotifyAllowingEdits(EndReached);
                    }
                    else
                    {
                        break;
                    }
                }
            }
            catch (Exception error) when (failures != null)
            {
                // A later layout failure must not strand earlier callback errors until the next update.
                failures.Add(error);
                ReportFailures();
            }
            finally
            {
                if (phase == UpdatePhase.Destroyed)
                {
                    DestroyItems();
                }
                else
                {
                    phase = UpdatePhase.Idle;
                }
            }
            if (IsArriving)
            {
                Complete(GuiStatus.Succeeded);
            }
            ReportFailures();
        }

        private void UpdateItems()
        {
            shouldUpdate = false;
            if (viewSize != View.rect.size)
            {
                int anchor = AnchorIndex;
                double offset = Offset(anchor);
                viewSize = View.rect.size;
                ChangeCount(0, 0, 0);
                Restore(anchor, offset);
                foreach (Item item in items)
                {
                    item.ShouldLayout = true;
                }
            }

            // Only removal or replacement invalidates the selected record. Scrolling keeps it bound.
            EventSystem events = EventSystem.current;
            if (events != null && !events.alreadySelecting && events.currentSelectedGameObject != null)
            {
                Transform selected = events.currentSelectedGameObject.transform;
                foreach (Item item in items)
                {
                    if (item.Index < 0 && selected.IsChildOf(item.Rect))
                    {
                        NotifyAllowingEdits(() => EventSystem.current.SetSelectedGameObject(null));
                        if (shouldUpdate)
                        {
                            return;
                        }
                        break;
                    }
                }
            }

            Arrange();
            UpdateScrollbar();
        }

        private void NotifyAllowingEdits(Action callback)
        {
            phase = UpdatePhase.Notifying;
            try
            {
                callback?.Invoke();
            }
            catch (Exception error)
            {
                (failures ??= new List<Exception>()).Add(error);
            }
            finally
            {
                if (phase != UpdatePhase.Destroyed)
                {
                    phase = UpdatePhase.Updating;
                }
            }
        }

        private void Arrange()
        {
            // Only a handle dragged to the very end follows a changing estimate.
            bool shouldAlignEnd = shouldAlignScrollbarEnd;
            shouldAlignScrollbarEnd = false;

            // Each correction discovers at least one changed length. Allow a final placement pass.
            for (int pass = 0; pass <= Count; ++pass)
            {
                motion.Position = IsArriving ? TargetPosition() : shouldAlignEnd ? Limit : Clamp(motion.Position);
                int anchor = AnchorIndex;
                double offset = Offset(anchor);
                int line = Layout.ItemsPerLine;
                int first = Math.Max(0, Math.Min(Layout.FirstAfter(motion.Position - buffer),
                    Layout.FirstAfter(motion.Position) - line));
                long last = Math.Max(Layout.LastBefore(motion.Position + ViewLength + buffer),
                    (long)Layout.LastBefore(motion.Position + ViewLength) + line);
                BindRange(first, last, pass == 0);

                for (int i = 0; i < items.Count; ++i)
                {
                    Item item = items[i];
                    SizeItem(item.Rect);
                    if (item.ShouldLayout)
                    {
                        AttachNavigation(item.Rect);
                        if (Layout is IVariableLengthArrangement)
                        {
                            LayoutRebuilder.ForceRebuildLayoutImmediate(item.Rect);
                        }
                        item.ShouldLayout = false;
                    }
                }
                if (!HasResizedItems())
                {
                    break;
                }
                IVariableLengthArrangement arrangement = (IVariableLengthArrangement)Layout;
                foreach (Item item in items)
                {
                    if (TryGetChangedLength(item, out float length))
                    {
                        arrangement.SetLength(item.Index, length);
                    }
                }
                Restore(anchor, offset);
            }

            for (int i = 0; i < items.Count; ++i)
            {
                Item item = items[i];
                float along = (float)Offset(item.Index);
                float across = (float)Layout.CrossStart(item.Index);
                item.Rect.anchoredPosition = isHorizontal ? new Vector2(along, -across) : new Vector2(across, -along);
            }

            for (int i = 0; i < recycled.Count; ++i)
            {
                RectTransform rect = recycled[i].Rect;
                if (rect != null && rect.gameObject.activeSelf)
                {
                    rect.gameObject.SetActive(false);
                }
            }
        }

        private void BindRange(int first, long last, bool shouldRebind)
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            // A covered interface retains its selection while another interface owns the EventSystem.
            GuiInterface owner = GetComponentInParent<GuiInterface>();
            GuiEntry entry = owner != null ? owner.entry : null;
            Selectable remembered = entry?.manager.Input.GetSelection(entry);
            bool hasLocalSelection = selected != null && selected.transform.IsChildOf(transform);
            byIndex.Clear();
            for (int i = 0; i < items.Count;)
            {
                Item item = items[i];
                bool isSelected = selected != null && selected.transform.IsChildOf(item.Rect);
                bool isRemembered = remembered != null && remembered.transform.IsChildOf(item.Rect);
                bool shouldKeepSelection = isSelected || (isRemembered && !hasLocalSelection);
                bool shouldRelease = item.Index < 0 || (!shouldKeepSelection && (item.Index < first || item.Index > last));
                if (shouldRelease)
                {
                    if (isRemembered)
                    {
                        entry.manager.Input.ForgetSelection(entry);
                    }
                    recycled.Add(item);
                    items.RemoveAt(i);
                }
                else
                {
                    byIndex.Add(item.Index, item);
                    ++i;
                }
                if (item.BoundIndex >= 0 &&
                    (shouldRelease || (shouldRebind && item.ShouldBind) || item.BoundIndex != item.Index))
                {
                    // A recycled item can stay active, and a disabled trigger can still hold the old parameter.
                    item.Rect.GetComponentsInChildren(true, hints);
                    foreach (GuiTooltipTrigger hint in hints)
                    {
                        hint.OnItemUnbound();
                    }
                    int previous = item.BoundIndex;
                    item.BoundIndex = -1;
                    Notify(Unbinding, previous, item.Rect);
                }
            }

            for (int index = first; index <= last && index < Count; ++index)
            {
                if (byIndex.ContainsKey(index))
                {
                    continue;
                }
                int spare = recycled.Count - 1;
                Item item = spare < 0 ? new Item() : recycled[spare];
                if (spare >= 0)
                {
                    recycled.RemoveAt(spare);
                }
                item.Index = index;
                items.Add(item);
                byIndex.Add(index, item);
            }

            // Register each slot before instantiation so destruction also owns the in-flight clone.
            for (int i = 0; i < items.Count; ++i)
            {
                Item item = items[i];
                if (item.Rect == null)
                {
                    item.Rect = Instantiate(itemTemplate, transform, false);
                    item.Rect.name = $"Item_{i + 1}";
                }
            }

            for (int i = 0; i < items.Count; ++i)
            {
                Item item = items[i];
                if (item.BoundIndex >= 0)
                {
                    continue;
                }

                item.Rect.anchorMin = item.Rect.anchorMax = item.Rect.pivot = Vector2.up;
                SizeItem(item.Rect);
                item.ShouldLayout = true;
                if (!item.Rect.gameObject.activeSelf)
                {
                    item.Rect.gameObject.SetActive(true);
                }
                item.BoundIndex = item.Index;
                item.ShouldBind = false;
                bindingItem = item;
                Notify(Binding, item.Index, item.Rect);
                bindingItem = null;
            }
        }

        private void Notify(Action<int, RectTransform> callback, int index, RectTransform item)
        {
            try
            {
                callback?.Invoke(index, item);
            }
            catch (Exception error)
            {
                (failures ??= new List<Exception>()).Add(error);
            }
        }

        private void ReportFailures()
        {
            List<Exception> errors = failures;
            failures = null;
            if (errors == null)
            {
                return;
            }
            if (errors.Count == 1)
            {
                ExceptionDispatchInfo.Capture(errors[0]).Throw();
            }
            throw new AggregateException(errors);
        }
    }
}
