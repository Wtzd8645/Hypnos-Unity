using System;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    public sealed partial class GuiManager
    {
        /// <summary>Blocking stops input behind the window independently of whether back closes it.</summary>
        public UniTask<GuiResult<T>> OpenWindowAsync<T>(IGuiOpener opener,
            bool isBlocking = false, bool canCloseOnBack = true, CancellationToken cancellationToken = default)
            where T : WindowBase =>
            OpenWindowAsync<T, ValueTuple>(opener, default, isBlocking, canCloseOnBack, cancellationToken);

        /// <summary>Reopening updates parameters, blocking and back. The owner changes unless it would create a cycle.</summary>
        public UniTask<GuiResult<T>> OpenWindowAsync<T, TParameter>(IGuiOpener opener, TParameter parameter,
            bool isBlocking = false, bool canCloseOnBack = true, CancellationToken cancellationToken = default)
            where T : WindowBase<TParameter> =>
            Open<T>(GuiKind.Window, opener, parameter, cancellationToken, canCloseOnBack, isBlocking);

        public UniTask<GuiResult<T>> OpenPopupAsync<T>(IGuiOpener opener, PopupPlacement placement,
            CancellationToken cancellationToken = default) where T : PopupBase =>
            OpenPopupAsync<T, ValueTuple>(opener, default, placement, cancellationToken);

        /// <summary>A popup owned by another popup joins its group. A new group replaces the old one on success.</summary>
        public UniTask<GuiResult<T>> OpenPopupAsync<T, TParameter>(IGuiOpener opener, TParameter parameter,
            PopupPlacement placement, CancellationToken cancellationToken = default) where T : PopupBase<TParameter> =>
            Open<T>(GuiKind.Popup, opener, parameter, cancellationToken,
                options: new GuiOpenOptions { placement = placement.Resolve(root) });

        public UniTask<GuiResult<T>> OpenToastAsync<T>(IGuiOpener opener, float? duration = null,
            CancellationToken cancellationToken = default) where T : ToastBase =>
            OpenToastAsync<T, ValueTuple>(opener, default, duration, cancellationToken);

        public UniTask<GuiResult<T>> OpenToastAsync<T, TParameter>(IGuiOpener opener, TParameter parameter,
            float? duration = null, CancellationToken cancellationToken = default) where T : ToastBase<TParameter> =>
            Open<T>(GuiKind.Toast, opener, parameter, cancellationToken, options: new GuiOpenOptions
            {
                queue = toasts, duration = duration ?? toasts.Duration
            });

        /// <summary>Use the returned snackbar's WaitAsync to find out whether its action was clicked.</summary>
        public UniTask<GuiResult<T>> OpenSnackbarAsync<T>(IGuiOpener opener, float? duration = null,
            CancellationToken cancellationToken = default) where T : SnackbarBase =>
            OpenSnackbarAsync<T, ValueTuple>(opener, default, duration, cancellationToken);

        public UniTask<GuiResult<T>> OpenSnackbarAsync<T, TParameter>(IGuiOpener opener, TParameter parameter,
            float? duration = null, CancellationToken cancellationToken = default) where T : SnackbarBase<TParameter> =>
            Open<T>(GuiKind.Snackbar, opener, parameter, cancellationToken, options: new GuiOpenOptions
            {
                queue = snackbars, duration = duration ?? snackbars.Duration
            });

        internal UniTask<GuiResult<GuiInterface>> OpenTooltipAsync(GuiInterface owner, Type type, object parameter,
            PopupPlacement placement, CancellationToken token) =>
            Request(type, GuiKind.Tooltip, owner, parameter, token, entry => entry.view,
                options: new GuiOpenOptions { placement = placement });

        /// <summary>Offset is in world units, relative to the target's world position.</summary>
        public UniTask<GuiResult<T>> OpenCalloutAsync<T>(IGuiOpener opener, Transform target, Vector3 offset = default,
            CancellationToken cancellationToken = default) where T : CalloutBase =>
            OpenCalloutAsync<T, ValueTuple>(opener, default, target, offset, cancellationToken);

        public UniTask<GuiResult<T>> OpenCalloutAsync<T, TParameter>(IGuiOpener opener, TParameter parameter,
            Transform target, Vector3 offset = default, CancellationToken cancellationToken = default)
            where T : CalloutBase<TParameter> =>
            Open<T>(GuiKind.Callout, opener, parameter, cancellationToken,
                options: new GuiOpenOptions { anchor = new GuiWorldAnchor(target, offset) });

        public UniTask<GuiResult<T>> OpenHudAsync<T>(IGuiOpener opener,
            CancellationToken cancellationToken = default) where T : HudBase =>
            OpenHudAsync<T, ValueTuple>(opener, default, cancellationToken);

        /// <summary>Reopening a singleton updates its parameters and resolves its owner again.</summary>
        public UniTask<GuiResult<T>> OpenHudAsync<T, TParameter>(IGuiOpener opener, TParameter parameter,
            CancellationToken cancellationToken = default) where T : HudBase<TParameter> =>
            Open<T>(GuiKind.Hud, opener, parameter, cancellationToken);

        /// <summary>Screens always belong to the GUI.</summary>
        public UniTask<GuiResult<T>> OpenScreenAsync<T>(CancellationToken cancellationToken = default)
            where T : ScreenBase => OpenScreenAsync<T, ValueTuple>(default, cancellationToken);

        /// <summary>Queued with other screen operations. Reopening a singleton closes the screens above it.</summary>
        public UniTask<GuiResult<T>> OpenScreenAsync<T, TParameter>(TParameter parameter,
            CancellationToken cancellationToken = default) where T : ScreenBase<TParameter> =>
            Open<T>(GuiKind.Screen, this, parameter, cancellationToken);

        /// <summary>Returns the zero-based button index after close. Canceling the request closes the box.</summary>
        public UniTask<GuiResult<int>> OpenMessageBoxAsync(IGuiOpener opener, MessageBoxParameters parameter,
            bool canCloseOnBack = false, CancellationToken cancellationToken = default) =>
            OpenAndWaitAsync<MessageBox, MessageBoxParameters, int>(opener, parameter, canCloseOnBack, cancellationToken);

        /// <summary>Creates a separate dialog for each request. Use WaitAsync on the result to await its choice.</summary>
        public UniTask<GuiResult<T>> OpenDialogAsync<T, TChoice>(IGuiOpener opener,
            bool canCloseOnBack = false, CancellationToken cancellationToken = default) where T : DialogBase<TChoice> =>
            OpenDialogAsync<T, ValueTuple, TChoice>(opener, default, canCloseOnBack, cancellationToken);

        public UniTask<GuiResult<T>> OpenDialogAsync<T, TParameter, TChoice>(IGuiOpener opener, TParameter parameter,
            bool canCloseOnBack = false, CancellationToken cancellationToken = default) where T : DialogBase<TParameter, TChoice> =>
            Open<T>(GuiKind.Dialog, opener, parameter, cancellationToken, canCloseOnBack);

        /// <summary>Waits for a choice. Closing without one cancels the wait.</summary>
        public UniTask<GuiResult<TChoice>> OpenAndWaitAsync<T, TChoice>(IGuiOpener opener,
            bool canCloseOnBack = false, CancellationToken cancellationToken = default) where T : DialogBase<TChoice> =>
            OpenAndWaitAsync<T, ValueTuple, TChoice>(opener, default, canCloseOnBack, cancellationToken);

        /// <summary>Canceling this combined request closes its dialog without overriding a committed choice.</summary>
        public UniTask<GuiResult<TChoice>> OpenAndWaitAsync<T, TParameter, TChoice>(IGuiOpener opener, TParameter parameter,
            bool canCloseOnBack = false, CancellationToken cancellationToken = default) where T : DialogBase<TParameter, TChoice>
        {
            UniTask<GuiResult<GuiEntry>> open = Request(typeof(T), GuiKind.Dialog, opener, parameter,
                cancellationToken, entry => entry, canCloseOnBack, shouldWaitForChoice: true);
            return AwaitDialogAsync<TChoice>(open, cancellationToken);
        }

        private async UniTask<GuiResult<TChoice>> AwaitDialogAsync<TChoice>(UniTask<GuiResult<GuiEntry>> open,
            CancellationToken token)
        {
            GuiResult<GuiEntry> result = await open;
            if (result.Status != GuiStatus.Succeeded)
            {
                return result.Failure == null ? default : new GuiResult<TChoice>(result.Failure);
            }

            GuiEntry entry = result.Value;
            using CancellationTokenRegistration registration = token.Register(() => Dispatch(() => Close(entry, isInterrupted: true)));
            await entry.closed.Task;
            return entry.GetChoice<TChoice>();
        }

        private UniTask<GuiResult<T>> Open<T>(GuiKind kind, IGuiOpener opener, object parameter,
            CancellationToken token, bool canCloseOnBack = false, bool isBlocking = false, GuiOpenOptions options = default)
            where T : GuiInterface =>
            Request(typeof(T), kind, opener, parameter, token, entry => (T)entry.view,
                canCloseOnBack, isBlocking, options: options);

        private UniTask<GuiResult<T>> Request<T>(Type type, GuiKind kind, IGuiOpener opener, object parameter,
            CancellationToken token, Func<GuiEntry, T> select, bool canCloseOnBack = false, bool isBlocking = false,
            bool shouldWaitForChoice = false, GuiOpenOptions options = default)
        {
            EnsureActive();
            if (options.queue != null)
            {
                GuiNotificationQueue.Validate(options.duration);
            }
            GuiContentAttribute declaration = type.GetCustomAttribute<GuiContentAttribute>();
            if (type == typeof(MessageBox))
            {
                if (((MessageBoxParameters)parameter).buttons is not { Length: > 0 })
                {
                    throw new ArgumentException("A message box needs at least one button.", nameof(parameter));
                }
                if (!string.IsNullOrWhiteSpace(messageBoxContentId))
                {
                    declaration = new GuiContentAttribute(messageBoxContentId);
                }
            }
            if (string.IsNullOrWhiteSpace(declaration?.Id))
            {
                throw new ArgumentException($"{type} needs a content identifier.");
            }
            if (ReferenceEquals(opener, null))
            {
                throw new ArgumentNullException(nameof(opener));
            }

            // The managed entry outlives its Unity object, even when the opener has already closed.
            GuiEntry owner = opener is GuiInterface openerView ? openerView.entry : null;
            if (options.HasLostAnchor || token.IsCancellationRequested || (opener != this && owner?.manager != this))
            {
                return UniTask.FromResult(default(GuiResult<T>));
            }
            while (owner != null && !owner.kind.CanOwn(kind))
            {
                owner = owner.owner;
            }

            UniTaskCompletionSource<GuiResult<T>> source = new();
            GuiOpenRequest request = new GuiOpenRequest
            {
                owner = owner,
                parameter = parameter,
                isBlocking = kind.AlwaysBlocks || isBlocking,
                canCloseOnBack = kind.AlwaysClosesOnBack || canCloseOnBack,
                shouldWaitForChoice = shouldWaitForChoice,
                token = token,
                complete = (entry, failure, fault) =>
                {
                    if (fault != null)
                    {
                        source.TrySetException(fault);
                    }
                    else
                    {
                        source.TrySetResult(failure != null ? new GuiResult<T>(failure)
                            : entry != null ? new GuiResult<T>(select(entry)) : default);
                    }
                }
            };
            Dispatch(() => Accept(new GuiOpening(kind, type, declaration, options), request));
            return source.Task;
        }

        private void Accept(GuiOpening candidate, GuiOpenRequest request)
        {
            CancellationToken token = request.token;
            if (isDisposed || request.owner?.IsClosing == true || token.IsCancellationRequested)
            {
                Complete(request);
                return;
            }

            GuiOpening opening = null;
            if (!candidate.AllowsMultiple)
            {
                GuiOpening pending = candidate.kind.UsesStack
                    ? screens.Count == 0 ? null : screens[screens.Count - 1].opening
                    : openings.Find(item => item.type == candidate.type && item.entry?.IsClosing != true);
                if (pending?.type == candidate.type && pending.entry?.IsClosing != true && pending.requests.Count > 0)
                {
                    opening = pending;
                }
            }
            bool isNew = opening == null;
            if (isNew)
            {
                opening = candidate;
                openings.Add(opening);
            }
            request.requestOrder = ++sequence;
            opening.requests.Add(request);
            if (token.CanBeCanceled)
            {
                request.registration = token.Register(() => Dispatch(() => Cancel(opening, request)));
            }
            if (!isNew)
            {
                if (opening.entry != null)
                {
                    Apply(opening);
                }
                return;
            }

            if (opening.options.queue != null)
            {
                opening.options.queue.Enqueue(opening);
                Pump(opening.options.queue);
            }
            else if (opening.kind.UsesStack)
            {
                screens.Add(new ScreenRequest { opening = opening });
                if (screens.Count == 1)
                {
                    StartScreen();
                }
            }
            else
            {
                StartOpening(opening);
            }
        }

        private void Pump(GuiNotificationQueue queue)
        {
            if (!isDisposed && queue.TakeNext() is GuiOpening next)
            {
                StartOpening(next);
            }
        }

        private void StartOpening(GuiOpening opening)
        {
            GuiEntry existing = opening.AllowsMultiple ? null :
                interfaces.Find(item => !item.IsClosing && item.view.GetType() == opening.type);
            if (existing != null)
            {
                opening.entry = existing;
                Apply(opening);
                return;
            }
            cache.Acquire(opening);
        }

        internal void OnLoaded(GuiOpening opening, GuiLoadResult result, Exception fault)
        {
            string id = opening.content.Id;
            foreach (GuiOpenRequest request in opening.requests.ToArray())
            {
                if (isDisposed || opening.options.HasLostAnchor ||
                    request.token.IsCancellationRequested || request.owner?.IsClosing == true)
                {
                    Cancel(opening, request);
                }
            }
            if (!openings.Contains(opening))
            {
                if (result.Status == GuiStatus.Succeeded)
                {
                    cache.Return(id, false);
                }
                return;
            }
            if (result.Status != GuiStatus.Succeeded)
            {
                GuiFailure failure = result.Status == GuiStatus.Failed
                    ? new GuiFailure(opening.type, id, GuiFailureReason.ContentUnavailable, result.Message, result.Reason)
                    : null;
                Finish(opening, failure, fault);
                return;
            }
            if (!result.Prefab || !result.Prefab.GetComponent(opening.type))
            {
                cache.Return(id, false);
                Finish(opening, new GuiFailure(opening.type, id, GuiFailureReason.ContentMismatch,
                    $"The prefab root lacks {opening.type}."));
                return;
            }

            GameObject instance = UnityEngine.Object.Instantiate(result.Prefab, root.Staging, false);
            GuiInterface view = (GuiInterface)instance.GetComponent(opening.type);
            opening.hasCreatedInstance = true;
            opening.entry = new GuiEntry(this, view, opening);
            if (opening.options.queue != null)
            {
                opening.options.queue.OnCreated(opening.entry);
                steps.Enqueue(() => Pump(opening.options.queue));
            }
            instance.transform.SetParent(root.transform, false);
            instance.SetActive(true);
            if (Notify(opening.entry, view.OnInitialize))
            {
                Apply(opening);
            }
        }

        private void Apply(GuiOpening opening)
        {
            GuiEntry entry = opening.entry;
            GuiOpenRequest latest = opening.Latest;
            bool isNew = !interfaces.Contains(entry);
            // A cancellation raised by a notification already has a step in the queue.
            // Leave the canvas disabled until that step selects another request or closes it.
            if (latest.token.IsCancellationRequested)
            {
                return;
            }
            if (!entry.IsSelfOrOwnerOf(latest.owner))
            {
                entry.owner = latest.owner;
            }
            entry.canCloseOnBack = latest.canCloseOnBack;
            if (!Notify(entry, () => entry.view.ApplyParameters(latest.parameter)))
            {
                return;
            }
            // Once delivery starts on an already open interface, cancellation affects only the request result.
            if (opening.hasCreatedInstance && latest.token.IsCancellationRequested)
            {
                return;
            }
            entry.view.ValidateContent(opening.type);
            entry.SetBlocking(latest.isBlocking, root.transform);
            if (isNew)
            {
                createdThisStep = entry;
            }
            else if (entry.kind.UsesStack)
            {
                while (TopScreen != entry)
                {
                    Close(TopScreen);
                }
            }
            if (entry.kind.ReplacesShown && interfaces.Find(item => item.kind == entry.kind) is GuiEntry previous)
            {
                Close(previous, isImmediate: true);
            }
            if (entry.kind.GroupsWithOwner)
            {
                PrepareGroup(entry);
            }
            if (entry.kind.RaisesOnPress)
            {
                Input.ResetFocusOrder(entry);
            }
            entry.options.anchor?.Project(CalloutCamera, entry);
            BringForward(entry, latest.requestOrder);
            entry.openedOrder = ++sequence;
            shouldRefreshDisplay = true;
        }

        private void Cancel(GuiOpening opening, GuiOpenRequest request)
        {
            if (opening.entry?.openingFault != null ||
                request.shouldWaitForChoice && opening.entry?.choice != null)
            {
                request.token = default;
                return;
            }
            bool wasLatest = opening.requests.Count > 0 && opening.Latest == request;
            if (!opening.requests.Remove(request))
            {
                return;
            }
            if (opening.requests.Count == 0)
            {
                if (opening.entry == null)
                {
                    cache.Cancel(opening);
                    Finish(opening);
                }
                else if (opening.hasCreatedInstance)
                {
                    Close(opening.entry, isInterrupted: true);
                }
            }
            else if (wasLatest && opening.entry != null && !opening.entry.IsClosing)
            {
                Apply(opening);
            }
            Complete(request);
        }

        private void Finish(GuiOpening opening, GuiFailure failure = null, Exception fault = null)
        {
            fault ??= opening.entry?.openingFault;
            openings.Remove(opening);
            if (opening.options.queue != null)
            {
                opening.options.queue.OnFinished(opening);
                if (!isDisposed)
                {
                    steps.Enqueue(() => Pump(opening.options.queue));
                }
            }
            while (opening.entry?.replaces != null && !opening.entry.IsClosing)
            {
                Close(opening.entry.replaces, isImmediate: true);
            }
            if (opening.kind.UsesStack && !isDisposed)
            {
                int index = screens.FindIndex(item => item.opening == opening);
                if (index == 0 && screens[0].hasStarted)
                {
                    screens[0].opening = null;
                }
                else if (index >= 0)
                {
                    screens.RemoveAt(index);
                }
            }
            foreach (GuiOpenRequest request in opening.requests)
            {
                GuiEntry entry = opening.entry;
                // A combined request still needs the committed result if the dialog closed during entrance.
                Complete(request, entry?.IsClosing == true && !request.shouldWaitForChoice ? null : entry, failure, fault);
            }
            opening.requests.Clear();
        }

        private void Complete(GuiOpenRequest request, GuiEntry entry = null, GuiFailure failure = null, Exception fault = null)
        {
            request.registration.Dispose();
            completions.Enqueue(() => request.complete(entry, failure, fault));
        }
    }
}
