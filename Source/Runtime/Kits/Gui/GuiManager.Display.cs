using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    public sealed partial class GuiManager
    {
        private sealed class ScreenRequest
        {
            internal GuiOpening opening;
            internal GuiEntry closing;
            internal bool hasStarted;
        }

        private long sequence;
        private GuiEntry createdThisStep;
        private bool shouldRefreshDisplay;
        private readonly List<ScreenRequest> screens = new();
        private readonly List<GuiEntry> finishedTransitions = new();

        private GuiEntry TopScreen => interfaces.FindLast(item => item.kind.UsesStack && !item.IsClosing);
        private GuiEntry FrontBlocker => interfaces.FindLast(item => item.blocker && item.IsShown);

        internal bool HasPointerBlocker => FrontBlocker != null;
        internal bool HasPendingScreenRequest => screens.Count > 0;

        internal bool HasPreviousScreen(GuiEntry target) =>
            interfaces.Exists(item => item != target && item.kind.UsesStack && !item.IsClosing);

        private void StartScreen()
        {
            if (isDisposed || screens.Count == 0)
            {
                return;
            }
            ScreenRequest request = screens[0];
            if (request.hasStarted)
            {
                return;
            }
            request.hasStarted = true;
            if (request.opening != null)
            {
                StartOpening(request.opening);
            }
            else if (request.closing.closed.Task.Status.IsCompleted())
            {
                NextScreen();
            }
            else
            {
                Close(request.closing);
            }
        }

        private void NextScreen()
        {
            screens.RemoveAt(0);
            if (screens.Count != 0)
            {
                steps.Enqueue(StartScreen);
            }
        }

        internal void ActivateOnPress(GuiEntry entry)
        {
            Dispatch(() =>
            {
                if (entry.kind.RaisesOnPress)
                {
                    BringForward(entry);
                }
                Input.FocusOnPress(entry);
                RefreshInput();
            });
        }

        private void BringForward(GuiEntry entry, long? requestOrder = null)
        {
            bool isFloating = entry.kind.layer == GuiLayer.Floating;
            List<GuiEntry> branch = null;
            interfaces.Remove(entry);
            // An initialization callback can open a child before its owner joins the list.
            if (isFloating)
            {
                interfaces.RemoveAll(item =>
                {
                    if (item.kind.layer != GuiLayer.Floating || !entry.IsSelfOrOwnerOf(item))
                    {
                        return false;
                    }
                    branch ??= new List<GuiEntry>();
                    branch.Add(item);
                    return true;
                });
            }

            int position = interfaces.FindLastIndex(item => item.kind.layer <= entry.kind.layer) + 1;
            if (isFloating && requestOrder.HasValue)
            {
                // Include hidden blockers. Restoring their owner must not change this order.
                for (int i = position - 1; i >= 0 && interfaces[i].kind.layer == GuiLayer.Floating; --i)
                {
                    GuiEntry other = interfaces[i];
                    if (other.IsBlocking && other.openedOrder > requestOrder.Value && !other.IsSelfOrOwnerOf(entry))
                    {
                        position = i;
                    }
                }
                for (GuiEntry owner = entry.owner; owner != null; owner = owner.owner)
                {
                    if (owner.kind.layer == GuiLayer.Floating)
                    {
                        position = Mathf.Max(position, interfaces.IndexOf(owner) + 1);
                        break;
                    }
                }
            }
            interfaces.Insert(position, entry);
            if (branch != null)
            {
                interfaces.InsertRange(position + 1, branch);
            }
            AssignOrders();
        }

        private void AssignOrders()
        {
            int order = 0;
            foreach (GuiEntry item in interfaces)
            {
                order += item.blocker ? 2 : 1;
                item.SetOrder(Mathf.Min(order, GuiInput.MaxInterfaceOrder));
            }
        }

        // Start a new entrance only after all visible notifications have their final positions.
        private void RefreshDisplay()
        {
            GuiEntry top = TopScreen;
            bool hasScreen = top != null || interfaces.Exists(item => item.kind.UsesStack && item.IsShown && item.IsClosing);
            foreach (GuiEntry item in interfaces)
            {
                if (item.IsClosing)
                {
                    continue;
                }
                bool shouldShow = item.ShouldShow(top, hasScreen);
                if (shouldShow && item.motion == GuiMotion.Hide)
                {
                    item.ResetAppearance();
                }
                if (shouldShow == item.IsShown)
                {
                    continue;
                }
                if (shouldShow)
                {
                    if (item.options.placement.HasValue)
                    {
                        GuiPlacement.Place((RectTransform)root.transform, (RectTransform)item.view.transform, item.options.placement.Value);
                    }
                    if (item.options.queue != null)
                    {
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)item.view.transform);
                    }
                    Input.ResetFocusOrder(item);
                    item.SetVisible(true);
                    if (!Notify(item, item.view.OnShow))
                    {
                        return;
                    }
                    if (item.kind.UsesStack && item != createdThisStep)
                    {
                        item.Begin(GuiMotion.Enter);
                    }
                }
                else if (item.motion != GuiMotion.Hide && (!item.kind.UsesStack || !item.Begin(GuiMotion.Hide))
                    && !Hide(item))
                {
                    return;
                }
            }
            ArrangeNotifications();
            if (createdThisStep != null && createdThisStep.IsShown)
            {
                createdThisStep.Begin(GuiMotion.Enter);
            }
            createdThisStep = null;
            RefreshInput();
        }

        private void UpdateOverlays()
        {
            for (int i = interfaces.Count - 1; i >= 0; --i)
            {
                GuiEntry entry = interfaces[i];
                if (entry.options.HasLostAnchor && !entry.IsClosing)
                {
                    GuiEntry lost = entry;
                    steps.Enqueue(() => Close(lost));
                }
                else if (entry.options.anchor != null)
                {
                    shouldRefreshDisplay |= entry.options.anchor.Project(CalloutCamera, entry);
                }
            }
            foreach (GuiOpening opening in openings)
            {
                if (opening.entry == null && opening.requests.Count != 0 && opening.options.HasLostAnchor)
                {
                    GuiOpening lost = opening;
                    GuiOpenRequest request = lost.requests[0];
                    steps.Enqueue(() => Cancel(lost, request));
                }
            }
            if (!shouldRefreshDisplay)
            {
                ArrangeNotifications();
            }
        }

        private void ArrangeNotifications()
        {
            if (!root || !interfaces.Exists(item => item.options.queue != null))
            {
                return;
            }
            RectTransform canvas = (RectTransform)root.transform;
            Rect safe = GuiPlacement.SafeArea(canvas);
            const float Gap = 8;
            float y = safe.yMin + Gap;
            foreach (GuiEntry item in interfaces)
            {
                if (item.options.queue == null || !item.IsShown)
                {
                    continue;
                }
                RectTransform rect = (RectTransform)item.view.transform;
                Rect bounds = GuiPlacement.Bounds(canvas, rect);
                rect.anchoredPosition += new Vector2(safe.center.x - bounds.center.x, y - bounds.yMin) + item.MoveOffset;
                y += bounds.height + Gap;
                if (item.kind.IsPointerOnly)
                {
                    Input.DisableNavigation(item);
                }
            }
        }

        private bool Hide(GuiEntry item)
        {
            Input.CollapseDropdowns(item);
            item.SetVisible(false);
            item.ResetAppearance();
            return Notify(item, item.view.OnHide);
        }

        private void AdvanceTransitions()
        {
            foreach (GuiEntry item in interfaces)
            {
                if (item.motion != GuiMotion.None && item.Advance())
                {
                    finishedTransitions.Add(item);
                }
            }

            // Hiding or destroying a view may also remove its descendants.
            foreach (GuiEntry item in finishedTransitions)
            {
                shouldRefreshDisplay = true;
                GuiMotion motion = item.motion;
                item.motion = GuiMotion.None;
                if (motion == GuiMotion.Close)
                {
                    DestroyEntry(item);
                }
                else if (motion == GuiMotion.Hide)
                {
                    Hide(item);
                }
            }
            finishedTransitions.Clear();
        }

        private void CompleteReadyRequests()
        {
            for (int i = openings.Count - 1; i >= 0; --i)
            {
                GuiOpening opening = openings[i];
                GuiEntry entry = opening.entry;
                if (opening.requests.Exists(request => request.token.IsCancellationRequested))
                {
                    continue;
                }
                if (entry == null || entry.motion != GuiMotion.None || entry.replacement != null)
                {
                    continue;
                }
                if (!entry.IsClosing || !destroying.Contains(entry))
                {
                    Finish(opening);
                    // Committing a replacement can cancel earlier requests owned by the old branch.
                    i = Mathf.Min(i, openings.Count);
                }
            }

            // The caller only waits for its own entrance. Serialize the next switch until both sides settle.
            if (screens.Count > 0 && screens[0].hasStarted && screens[0].opening == null &&
                !interfaces.Exists(item => item.kind.UsesStack && (item.motion != GuiMotion.None || item.IsClosing)) &&
                !destroying.Exists(item => item.kind.UsesStack))
            {
                NextScreen();
            }
        }

        private void RefreshInput()
        {
            GuiEntry blocker = FrontBlocker;
            foreach (GuiEntry item in interfaces)
            {
                bool canOperate = item.IsShown && !item.IsClosing && item.motion == GuiMotion.None &&
                    (blocker == null || item.canvas.sortingOrder >= blocker.canvas.sortingOrder);
                if (!canOperate && item.isOperable)
                {
                    Input.OnBlocked(item);
                }
                item.isOperable = canOperate;
            }
            Input.RefreshFocus();
        }
    }
}
