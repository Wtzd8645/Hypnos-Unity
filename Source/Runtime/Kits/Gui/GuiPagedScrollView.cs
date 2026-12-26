using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Direction from the first page toward later siblings.</summary>
    public enum GuiPageDirection
    {
        LeftToRight,
        RightToLeft,
        TopToBottom,
        BottomToTop
    }

    /// <summary>Active direct RectTransform children are pages, in sibling order. Attach to the clipped viewport.</summary>
    [RequireComponent(typeof(RectTransform))]
    [DisallowMultipleComponent]
    public sealed class GuiPagedScrollView : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        /// <summary>Raised on the decision, including null when the last page disappears.</summary>
        public event Action<RectTransform> PageChanged;

        [SerializeField] private GuiPageDirection direction;
        [SerializeField, Range(0, 1)] private float distanceThreshold = .25f;
        [SerializeField, Min(.01f)] private float pagesPerSecond = 6;
        [SerializeField, Min(0)] private float spacing;

        private readonly List<RectTransform> pages = new();
        private bool hasInitialized;
        private bool isDragging;
        private DragPointer dragPointer;
        private float dragDistance;
        private double dragStart;
        private double position;
        private GameObject lastSelected;

        public GuiPageDirection Direction { get => direction; set => direction = value; }
        public RectTransform CurrentPage { get; private set; }
        public int CurrentIndex { get; private set; } = -1;

        private RectTransform View => (RectTransform)transform;
        private Vector2 Forward => direction switch
        {
            GuiPageDirection.LeftToRight => Vector2.right,
            GuiPageDirection.RightToLeft => Vector2.left,
            GuiPageDirection.TopToBottom => Vector2.down,
            _ => Vector2.up
        };
        private float Length => Mathf.Max(.01f, Forward.x == 0 ? View.rect.height : View.rect.width);

        private void OnEnable()
        {
            Synchronize();
            Place();
        }

        private void OnDisable()
        {
            isDragging = false;
            dragPointer = default;
            position = CurrentIndex;
        }

        private void LateUpdate()
        {
            Synchronize();
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            if (GuiNavigation.ShouldReveal(events, selected, lastSelected))
            {
                for (int i = 0; i < pages.Count; ++i)
                {
                    if (i != CurrentIndex && IsPage(pages[i]) && selected.transform.IsChildOf(pages[i]))
                    {
                        Decide(i, true);
                        break;
                    }
                }
            }
            lastSelected = selected;

            if (isDragging && dragPointer.HasReleased)
            {
                FinishDrag(dragDistance);
            }
            if (isDragging)
            {
                PositionDrag();
            }
            else if (!dragPointer.IsPressed)
            {
                dragPointer = default;
                double distance = CurrentIndex - position;
                double step = pagesPerSecond * Time.unscaledDeltaTime;
                position = Math.Abs(distance) <= step ? CurrentIndex : position + Math.Sign(distance) * step;
            }
            Place();
        }

        public void ShowPage(int index, bool shouldAnimate = true)
        {
            Synchronize();
            if (index < 0 || index >= pages.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            Decide(index, shouldAnimate);
        }

        public void Previous(bool shouldAnimate = true)
        {
            Synchronize();
            if (CurrentIndex > 0)
            {
                Decide(CurrentIndex - 1, shouldAnimate);
            }
        }

        public void Next(bool shouldAnimate = true)
        {
            Synchronize();
            if (CurrentIndex + 1 < pages.Count)
            {
                Decide(CurrentIndex + 1, shouldAnimate);
            }
        }

        private void Synchronize()
        {
            RectTransform nearest = CurrentPage;
            if (CurrentIndex >= 0 && !IsPage(nearest))
            {
                // Several siblings may disappear in one frame. Search in the previous order.
                for (int distance = 1; distance < pages.Count; ++distance)
                {
                    int after = CurrentIndex + distance;
                    int before = CurrentIndex - distance;
                    if (after < pages.Count && IsPage(pages[after]))
                    {
                        nearest = pages[after];
                        break;
                    }
                    if (before >= 0 && IsPage(pages[before]))
                    {
                        nearest = pages[before];
                        break;
                    }
                }
            }

            int retained = -1;
            pages.Clear();
            for (int i = 0; i < transform.childCount; ++i)
            {
                if (transform.GetChild(i) is RectTransform page && page.gameObject.activeSelf)
                {
                    if (page == nearest)
                    {
                        retained = pages.Count;
                    }
                    pages.Add(page);
                }
            }

            if (retained >= 0 && nearest == CurrentPage)
            {
                int shift = retained - CurrentIndex;
                position += shift;
                dragStart += shift;
                CurrentIndex = retained;
                return;
            }
            if (CurrentIndex < 0 && pages.Count == 0)
            {
                hasInitialized = true;
                return;
            }

            int next = retained >= 0 ? retained : pages.Count == 0 ? -1 : Mathf.Clamp(CurrentIndex, 0, pages.Count - 1);
            bool shouldNotify = hasInitialized;
            hasInitialized = true;
            Decide(next, false, shouldNotify);
        }

        private bool IsPage(RectTransform page) => page != null && page.parent == transform && page.gameObject.activeSelf;

        private void Decide(int index, bool shouldAnimate, bool shouldNotify = true)
        {
            isDragging = false;
            dragPointer = default;
            RectTransform page = index < 0 ? null : pages[index];
            bool hasChanged = page != CurrentPage || index != CurrentIndex;
            CurrentPage = page;
            CurrentIndex = index;
            if (!shouldAnimate)
            {
                position = index;
                Place();
            }
            if (hasChanged && shouldNotify)
            {
                PageChanged?.Invoke(page);
            }
        }

        private void Place()
        {
            if (this == null)
            {
                return;
            }
            Vector2 step = Forward * (Length + spacing);
            for (int i = 0; i < pages.Count; ++i)
            {
                RectTransform page = pages[i];
                // PageChanged may have removed a sibling since the last synchronization.
                if (!IsPage(page))
                {
                    continue;
                }
                page.anchorMin = page.anchorMax = page.pivot = Vector2.one * .5f;
                page.sizeDelta = View.rect.size;
                page.anchoredPosition = step * (float)(i - position);
            }
        }

        private float Along(Vector2 screen, Camera camera)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(View, screen, camera, out Vector2 local);
            return Vector2.Dot(local, Forward);
        }

        void IInitializePotentialDragHandler.OnInitializePotentialDrag(PointerEventData data)
        {
            if (!isDragging && position != CurrentIndex && data.button == PointerEventData.InputButton.Left)
            {
                // A tap below the drag threshold must also release the paused animation.
                dragPointer = new DragPointer(data);
            }
        }

        void IBeginDragHandler.OnBeginDrag(PointerEventData data)
        {
            if ((!isDragging || dragPointer.HasReleased) && data.button == PointerEventData.InputButton.Left && CurrentPage != null)
            {
                dragPointer = new DragPointer(data);
                dragDistance = 0;
                dragStart = position;
                isDragging = true;
            }
        }

        private float Distance(PointerEventData data) =>
            Along(data.pressPosition, data.pressEventCamera) - Along(data.position, data.pressEventCamera);

        private void PositionDrag()
        {
            double shift = dragDistance / (Length + spacing);
            position = Math.Max(0, Math.Min(pages.Count - 1, dragStart + shift));
        }

        void IDragHandler.OnDrag(PointerEventData data)
        {
            if (isDragging && dragPointer.Matches(data))
            {
                dragDistance = Distance(data);
                PositionDrag();
                Place();
            }
        }

        void IEndDragHandler.OnEndDrag(PointerEventData data)
        {
            if (!isDragging || !dragPointer.Matches(data))
            {
                return;
            }
            Synchronize();
            if (isDragging)
            {
                FinishDrag(Distance(data));
            }
        }

        private void FinishDrag(float distance)
        {
            int delta = Mathf.Abs(distance) >= Length * distanceThreshold ? Math.Sign(distance) : 0;
            Decide(Mathf.Clamp(CurrentIndex + delta, 0, pages.Count - 1), true);
        }
    }
}
