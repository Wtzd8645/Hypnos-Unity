using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    internal enum GuiMotion
    {
        None,
        Enter,
        Hide,
        Close
    }

    internal sealed class GuiEntry
    {
        internal readonly GuiManager manager;
        internal readonly GuiInterface view;
        internal readonly Canvas canvas;

        internal Canvas blocker;
        private readonly GuiTransition[] transitions;
        private readonly bool[] isTransitionPlaying;
        private int order;
        internal GuiMotion motion;
        internal readonly GuiKind kind;
        internal readonly GuiContentAttribute content;
        internal readonly UniTaskCompletionSource closed = new();
        internal GuiEntry owner;
        internal GuiResult? closeResult;
        internal Exception openingFault;
        internal bool isOperable;
        internal long openedOrder;
        internal bool canCloseOnBack;
        internal object choice;

        internal readonly GuiOpenOptions options;
        internal GuiEntry replaces;
        internal GuiEntry replacement;

        internal bool IsBlocking => blocker && !kind.GroupsWithOwner;
        internal bool IsClosing => closeResult.HasValue;

        internal Vector2 MoveOffset
        {
            get
            {
                if (motion == GuiMotion.None)
                {
                    return Vector2.zero;
                }

                Vector2 offset = Vector2.zero;
                foreach (GuiTransition transition in transitions)
                {
                    if (!transition)
                    {
                        continue;
                    }
                    try
                    {
                        offset += transition.RootOffset;
                    }
                    catch (Exception exception)
                    {
                        Logging.ReportException(manager.LogCategory, exception);
                    }
                }
                return offset;
            }
        }

        internal GuiEntry PopupParent => owner?.kind.GroupsWithOwner == true ? owner : null;
        internal bool IsShown => canvas && canvas.enabled;

        internal GuiEntry(GuiManager manager, GuiInterface instance, GuiOpening opening)
        {
            this.manager = manager;
            kind = opening.kind;
            options = opening.options;
            content = opening.content;
            // OnInitialize can already open another interface through this one.
            owner = opening.Latest.owner;
            transitions = instance.GetComponents<GuiTransition>();
            isTransitionPlaying = new bool[transitions.Length];
            view = instance;
            instance.entry = this;
            canvas = instance.GetComponent<Canvas>();
            if (!canvas)
            {
                canvas = instance.gameObject.AddComponent<Canvas>();
            }
            canvas.enabled = false;
            if (kind.NeedsHitArea)
            {
                if (!instance.TryGetComponent(out Graphic graphic))
                {
                    graphic = instance.gameObject.AddComponent<GuiNonDrawingGraphic>();
                }
                graphic.raycastTarget = true;
            }
            if (kind.IgnoresPointers)
            {
                foreach (GraphicRaycaster raycaster in instance.GetComponentsInChildren<GraphicRaycaster>(true))
                {
                    raycaster.enabled = false;
                }
            }
            else if (!instance.TryGetComponent(out GraphicRaycaster _))
            {
                instance.gameObject.AddComponent<GraphicRaycaster>();
            }
        }

        internal GuiResult<TChoice> GetChoice<TChoice>() => choice is GuiResult<TChoice> selected ? selected : default;

        internal async UniTask<GuiResult> WaitForCloseAsync(CancellationToken token)
        {
            if (await closed.Task.AttachExternalCancellation(token).SuppressCancellationThrow())
            {
                return default;
            }
            return closeResult.Value;
        }

        internal async UniTask<GuiResult<TChoice>> WaitForChoiceAsync<TChoice>(CancellationToken token)
        {
            if (await closed.Task.AttachExternalCancellation(token).SuppressCancellationThrow())
            {
                return default;
            }
            return GetChoice<TChoice>();
        }

        internal bool IsSelfOrOwnerOf(GuiEntry item)
        {
            for (GuiEntry current = item; current != null; current = current.owner)
            {
                if (current == this)
                {
                    return true;
                }
            }
            return false;
        }

        internal bool ShouldShow(GuiEntry top, bool hasScreen)
        {
            for (GuiEntry current = this; current != null; current = current.owner)
            {
                if (current.options.anchor?.IsHidden == true || current.replacement != null || current.kind.UsesStack && current != top ||
                    current.kind.HidesWithScreen && hasScreen && !current.content.IsVisibleWithScreen)
                {
                    return false;
                }
            }
            return true;
        }

        internal bool Begin(GuiMotion next)
        {
            if (motion == GuiMotion.None && transitions.Length != 0)
            {
                GuiSafeArea[] areas = view.GetComponentsInChildren<GuiSafeArea>();
                if (areas.Length != 0)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)view.transform);
                    foreach (GuiSafeArea area in areas)
                    {
                        area.Fit();
                    }
                }
            }

            // A transition can enable more safe areas in its very first sample.
            motion = next;
            bool isPlaying = false;
            for (int i = 0; i < transitions.Length; ++i)
            {
                isTransitionPlaying[i] = Play(transitions[i], next);
                isPlaying |= isTransitionPlaying[i];
            }
            if (!isPlaying)
            {
                motion = GuiMotion.None;
            }
            return isPlaying;
        }

        internal bool Advance()
        {
            bool isComplete = true;
            for (int i = 0; i < transitions.Length; ++i)
            {
                if (isTransitionPlaying[i])
                {
                    isTransitionPlaying[i] = Play(transitions[i], GuiMotion.None);
                    isComplete &= !isTransitionPlaying[i];
                }
            }
            return isComplete;
        }

        private bool Play(GuiTransition transition, GuiMotion start)
        {
            try
            {
                if (!transition || !transition.isActiveAndEnabled)
                {
                    Logging.Record(LogLevel.Error, manager.LogCategory, nameof(GuiEntry),
                        "Missing or disabled transition.", ("ContentId", content.Id));
                }
                else if (start == GuiMotion.None)
                {
                    return !transition.Advance(Time.unscaledDeltaTime);
                }
                else
                {
                    if (start == GuiMotion.Enter)
                    {
                        transition.BeginEnter();
                    }
                    else
                    {
                        transition.BeginExit();
                    }
                    return true;
                }
            }
            catch (Exception exception)
            {
                Logging.ReportException(manager.LogCategory, exception);
            }
            Restore(transition);
            return false;
        }

        internal void ResetAppearance()
        {
            motion = GuiMotion.None;
            foreach (GuiTransition transition in transitions)
            {
                Restore(transition);
            }
        }

        private void Restore(GuiTransition transition)
        {
            try
            {
                if (transition)
                {
                    transition.ResetToShown();
                }
            }
            catch (Exception exception)
            {
                Logging.ReportException(manager.LogCategory, exception);
            }
        }

        internal void SetBlocking(bool isBlocking, Transform root)
        {
            bool shouldBlockPointers = isBlocking || kind.GroupsWithOwner && PopupParent == null;
            if (shouldBlockPointers && !blocker)
            {
                blocker = GuiBlocker.Create(root);
                blocker.enabled = IsShown;
            }
            else if (!shouldBlockPointers && blocker)
            {
                // Destruction is deferred, but input must pass through immediately.
                blocker.enabled = false;
                UnityEngine.Object.Destroy(blocker.gameObject);
                blocker = null;
            }
        }

        internal void SetOrder(int value)
        {
            order = value;
            if (IsShown)
            {
                canvas.overrideSorting = true;
                canvas.sortingOrder = value;
                if (blocker)
                {
                    blocker.overrideSorting = true;
                    blocker.sortingOrder = value - 1;
                }
            }
        }

        internal void SetVisible(bool isVisible)
        {
            canvas.enabled = isVisible;
            if (blocker)
            {
                blocker.enabled = isVisible;
            }
            SetOrder(order);
        }
    }
}
