using System;
using System.Buffers;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    public abstract partial class GuiCollection
    {
        private readonly List<Selectable> controls = new();
        private GameObject lastSelected;

        private void AttachNavigation(RectTransform item)
        {
            item.GetComponentsInChildren(true, controls);
            foreach (Selectable control in controls)
            {
                if (!control.TryGetComponent(out ItemNavigation navigation))
                {
                    navigation = control.gameObject.AddComponent<ItemNavigation>();
                }
                navigation.Owner = this;
                navigation.Item = item;
                navigation.Control = control;
            }
        }

        private void FollowNavigation()
        {
            EventSystem events = EventSystem.current;
            GameObject selected = events != null ? events.currentSelectedGameObject : null;
            bool hasChanged = selected != lastSelected;
            bool shouldReveal = GuiNavigation.ShouldReveal(events, selected, lastSelected);
            lastSelected = selected;
            if (shouldReveal &&
                selected.TryGetComponent(out ItemNavigation navigation) && navigation.Owner == this)
            {
                Reveal(navigation.Item, selected.transform);
            }
            else if (hasChanged && items.Exists(IsOutsideBuffer))
            {
                UpdateView();
            }
        }

        private bool IsOutsideBuffer(Item item)
        {
            return item.Index < Layout.FirstAfter(motion.Position - buffer) - Layout.ItemsPerLine ||
                item.Index > (long)Layout.LastBefore(motion.Position + ViewLength + buffer) + Layout.ItemsPerLine;
        }

        private Item FindItem(RectTransform rect)
        {
            foreach (Item item in items)
            {
                if (item.Rect == rect)
                {
                    return item;
                }
            }
            return null;
        }

        internal bool IsOffscreen(RectTransform source)
        {
            Item item = FindItem(source);
            return item != null && (item.Index < FirstVisible || item.Index > LastVisible);
        }

        internal void RevealLine(RectTransform source)
        {
            Item item = FindItem(source);
            if (item != null)
            {
                ScrollTo(item.Index, GuiAlignment.Center, false).Forget();
            }
        }

        internal Selectable Neighbor(ItemNavigation source, int step, bool isAcross, Selectable native)
        {
            Item origin = FindItem(source.Item);
            bool hasLink = native != null && source.Control.navigation.mode == Navigation.Mode.Explicit;
            if (origin == null || (hasLink && (isAcross || native.transform.IsChildOf(transform))))
            {
                return native;
            }

            if (!isAcross)
            {
                return NextLine(origin.Index, step, native);
            }

            int width = Layout.ItemsPerLine;
            for (int index = origin.Index + step; index >= 0 && index < Count &&
                index / width == origin.Index / width; index += step)
            {
                Selectable neighbor = FindControl(byIndex[index].Rect, native);
                if (neighbor != null)
                {
                    return neighbor;
                }
            }
            if (native != null && native.transform.IsChildOf(transform))
            {
                return FindOutside((RectTransform)source.transform, step);
            }
            return IsVisibleOutside(native) ? native : null;
        }

        private Selectable NextLine(int origin, int step, Selectable fallback)
        {
            int width = Layout.ItemsPerLine;
            int column = origin % width;
            int lineStart = origin - column;
            for (long next = (long)lineStart + step * (long)width; next >= 0 && next < Count; next += step * (long)width)
            {
                int cells = Math.Min(width, Count - (int)next);
                for (int i = 0; i < cells; ++i)
                {
                    int index = (int)next + (Math.Min(column, cells - 1) + i) % cells;
                    // The buffer can end before the data does. Only allow the fallback
                    // after checking every remaining record in this direction.
                    if (!byIndex.TryGetValue(index, out Item item))
                    {
                        return null;
                    }
                    Selectable neighbor = FindControl(item.Rect, null);
                    if (neighbor != null)
                    {
                        return neighbor;
                    }
                }
            }
            return fallback;
        }

        private Selectable FindControl(RectTransform item, Selectable preferred)
        {
            if (preferred != null && preferred.isActiveAndEnabled && preferred.IsInteractable() && preferred.transform.IsChildOf(item))
            {
                return preferred;
            }
            item.GetComponentsInChildren(false, controls);
            foreach (Selectable control in controls)
            {
                if (control.isActiveAndEnabled && control.IsInteractable() && control.navigation.mode != Navigation.Mode.None)
                {
                    return control;
                }
            }
            return null;
        }

        private Selectable FindOutside(RectTransform source, int step)
        {
            // On a short last line uGUI can prefer a cell on another line. Apply
            // its directional score to the remaining candidates without changing their links.
            Vector2 axis = (isHorizontal ? Vector2.down : Vector2.right) * step;
            Vector3 direction = source.rotation * axis;
            Vector3 edge = source.TransformPoint(source.rect.center + Vector2.Scale(source.rect.size, axis) * .5f);
            Selectable best = null;
            float bestScore = 0;
            Selectable[] candidates = ArrayPool<Selectable>.Shared.Rent(Selectable.allSelectableCount);
            try
            {
                int count = Selectable.AllSelectablesNoAlloc(candidates);
                for (int i = 0; i < count; ++i)
                {
                    Selectable candidate = candidates[i];
                    if (!IsVisibleOutside(candidate))
                    {
                        continue;
                    }
                    RectTransform rect = (RectTransform)candidate.transform;
                    Vector3 delta = rect.TransformPoint(rect.rect.center) - edge;
                    float score = Vector3.Dot(direction, delta) / delta.sqrMagnitude;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = candidate;
                    }
                }
            }
            finally
            {
                ArrayPool<Selectable>.Shared.Return(candidates, true);
            }
            return best;
        }

        private bool IsVisibleOutside(Selectable target)
        {
            if (target == null || target.transform.IsChildOf(transform) || !target.isActiveAndEnabled ||
                !target.IsInteractable() || target.navigation.mode == Navigation.Mode.None ||
                (target.targetGraphic != null && target.targetGraphic.canvasRenderer.cull) ||
                !(target.transform is RectTransform rect))
            {
                return false;
            }
            Canvas canvas = target.GetComponentInParent<Canvas>();
            Canvas root = canvas != null ? canvas.rootCanvas : null;
            Vector3 center = rect.TransformPoint(rect.rect.center);
            if (root != null && root.renderMode == RenderMode.WorldSpace)
            {
                Camera camera = root.worldCamera != null ? root.worldCamera : Camera.main;
                if (camera == null)
                {
                    return true;
                }
                Vector3 screen = camera.WorldToScreenPoint(center);
                return screen.z > 0 && camera.pixelRect.Contains(screen);
            }
            Camera eventCamera = root != null && root.renderMode == RenderMode.ScreenSpaceCamera ? root.worldCamera : null;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(eventCamera, center);
            return new Rect(Vector2.zero, EnvironmentManager.ScreenResolution).Contains(point);
        }

        private void Reveal(RectTransform item, Transform control)
        {
            Item selected = FindItem(item);
            if (selected == null)
            {
                return;
            }
            int index = selected.Index;
            double start = Offset(index);
            double length = Layout.Length(index);
            if (length > ViewLength && control is RectTransform rect)
            {
                Vector3[] corners = new Vector3[4];
                rect.GetWorldCorners(corners);
                Vector3 top = View.InverseTransformPoint(corners[1]);
                Vector3 bottom = View.InverseTransformPoint(corners[3]);
                start = isHorizontal ? top.x - View.rect.xMin : View.rect.yMax - top.y;
                length = isHorizontal ? bottom.x - top.x : top.y - bottom.y;
            }

            double shift = start < 0 ? start : Math.Max(0, start + length - ViewLength);
            if (shift != 0)
            {
                StopScrolling();
                motion.Position += shift;
                UpdateView();
            }
        }
    }
}
