using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Owns one GUI. Call operations and signal cancellation on Unity's main thread.</summary>
    public sealed partial class GuiManager : IGuiOpener, IDisposable
    {
        /// <summary>Raised when back reaches the game, including at the first screen.</summary>
        public event Action BackRequested
        {
            add => Input.BackRequested += value;
            remove => Input.BackRequested -= value;
        }

        private readonly GuiNotificationQueue toasts;
        private readonly GuiNotificationQueue snackbars;
        private readonly GuiRoot root;
        private readonly GuiContentCache cache;
        private readonly string messageBoxContentId;
        private readonly List<GuiEntry> interfaces = new();
        private readonly List<GuiEntry> destroying = new();
        private readonly List<GuiOpening> openings = new();

        private readonly Action update;
        private readonly Action project;
        private readonly Action updateOverlays;
        private readonly Queue<Action> steps = new();
        private readonly Queue<Action> completions = new();
        private bool isProcessing;
        private bool isNotifying;
        private bool isDisposed;

        /// <summary>Used for all world projections. Set to null to hide callouts until a camera is available.</summary>
        public Camera CalloutCamera { get; set; }

        internal GuiInput Input { get; }
        internal bool IsDisposed => isDisposed;
        internal uint LogCategory { get; }
        internal float TooltipDelay { get; }

        /// <summary>True while a screen, dialog or blocking window is shown, including during both transitions.</summary>
        public bool IsBlocking => interfaces.Exists(item => item.IsBlocking && item.IsShown);

        /// <summary>Changes apply at the start of the next input pass.</summary>
        public bool IsNavigationEnabled
        {
            get => Input.IsNavigationEnabled;
            set => Input.IsNavigationEnabled = value;
        }

        /// <summary>Independent of navigation. Does not suppress a control's own cancel behavior.</summary>
        public bool IsBackEnabled
        {
            get => Input.IsBackEnabled;
            set => Input.IsBackEnabled = value;
        }

        /// <summary>The interface that owns navigation, or null when none has focus.</summary>
        public GuiInterface FocusedInterface => Input.FocusedInterface;

        /// <summary>Whether a GUI field was editing at the end of the last input pass.</summary>
        public bool IsEnteringText => Input.IsEnteringText;

        /// <summary>Whether the current mouse was over the GUI at the last input pass.</summary>
        public bool IsMouseOverGui => Input.IsMouseOverGui;

        /// <summary>The caller owns the event system and loader. Direct references take precedence.</summary>
        public GuiManager(GuiConfig config, GuiEventSystem eventSystem, IGuiContentLoader loader = null,
            uint logCategory = Logging.HypnosCategory)
        {
            if (!config)
            {
                throw new ArgumentNullException(nameof(config));
            }
            if (!eventSystem)
            {
                throw new ArgumentNullException(nameof(eventSystem));
            }

            Logging.ValidateCategory(logCategory);
            LogCategory = logCategory;
            DirectGuiContentLoader direct = new DirectGuiContentLoader(config.DirectReferences, loader);
            if (!(config.TooltipDelay >= 0) || float.IsInfinity(config.TooltipDelay))
            {
                throw new ArgumentOutOfRangeException(nameof(config.TooltipDelay));
            }
            TooltipDelay = config.TooltipDelay;
            toasts = new GuiNotificationQueue(config.ToastLimit, config.ToastDuration, CloseNotification);
            snackbars = new GuiNotificationQueue(config.SnackbarLimit, config.SnackbarDuration, CloseNotification);
            messageBoxContentId = config.MessageBoxContentId;
            update = Update;
            project = Project;
            updateOverlays = UpdateOverlays;
            cache = new GuiContentCache(this, direct, config.RetentionSeconds);
            root = GuiRoot.Create(config, this);
            Input = new GuiInput(this, config, eventSystem, root, interfaces);
        }

        /// <summary>Use the active touch's touchId, not its index. Reflects the last input pass.</summary>
        public bool IsTouchOverGui(int touchId) => Input.IsTouchOverGui(touchId);

        internal UniTask CloseAsync(GuiEntry entry)
        {
            EnsureActive();
            Dispatch(() =>
            {
                if (entry.IsClosing)
                {
                    return;
                }
                if (!entry.kind.UsesStack)
                {
                    Close(entry);
                }
                else if (!screens.Exists(request => request.closing == entry))
                {
                    screens.Add(new ScreenRequest { closing = entry });
                    if (screens.Count == 1)
                    {
                        StartScreen();
                    }
                }
            });
            return entry.closed.Task;
        }

        internal void Choose(GuiEntry entry, object choice)
        {
            EnsureActive();
            Dispatch(() =>
            {
                if (!entry.IsClosing)
                {
                    entry.choice = choice;
                    Close(entry);
                }
            });
        }

        private void Close(GuiEntry entry, bool isImmediate = false, bool isInterrupted = false)
        {
            if (entry.IsClosing)
            {
                if ((isImmediate || isDisposed) && interfaces.Contains(entry))
                {
                    DestroyEntry(entry);
                }
                return;
            }
            // Commit before closing descendants or running callbacks that may request another close.
            entry.closeResult = isInterrupted ? default(GuiResult) : GuiResult.Success;
            if (!isDisposed)
            {
                CancelOwnedRequests(entry);
            }
            foreach (GuiEntry child in interfaces.ToArray())
            {
                if (child.owner == entry)
                {
                    Close(child, isImmediate: true, isInterrupted: true);
                }
            }

            if (isDisposed || isImmediate || !entry.IsShown || !entry.Begin(GuiMotion.Close) && entry != deferredPopupClose)
            {
                DestroyEntry(entry);
            }
            shouldRefreshDisplay = true;
        }

        private void CancelOwnedRequests(GuiEntry entry)
        {
            foreach (GuiOpening opening in openings.ToArray())
            {
                // Before the first parameter delivery finishes, the child may still be outside the close traversal.
                if (opening.entry?.owner == entry && (opening.entry.IsClosing || interfaces.Contains(opening.entry)))
                {
                    continue;
                }
                foreach (GuiOpenRequest request in opening.requests.ToArray())
                {
                    if (request.owner == entry)
                    {
                        Cancel(opening, request);
                    }
                }
            }
        }

        private void DestroyEntry(GuiEntry entry)
        {
            Input.OnDestroyed(entry);
            entry.isOperable = false;
            entry.motion = GuiMotion.None;
            interfaces.Remove(entry);
            shouldRefreshDisplay = true;
            // Removing an intermediate replacement must not reveal its predecessor.
            if (entry.replacement != null)
            {
                entry.replacement.replaces = entry.replaces;
            }
            if (entry.replaces != null)
            {
                entry.replaces.replacement = entry.replacement;
            }
            entry.replacement = entry.replaces = null;
            AssignOrders();
            Notify(entry, entry.view.OnClose);
            if (entry.canvas)
            {
                entry.SetVisible(false);
                if (entry.blocker)
                {
                    UnityEngine.Object.Destroy(entry.blocker.gameObject);
                }
                UnityEngine.Object.Destroy(entry.view.gameObject);
            }
            destroying.Add(entry);
        }

        private void FinishDestruction(GuiEntry entry)
        {
            destroying.Remove(entry);
            if (entry.options.queue != null)
            {
                entry.options.queue.OnDestroyed(entry);
                if (!isDisposed)
                {
                    steps.Enqueue(() => Pump(entry.options.queue));
                }
            }
            cache.Return(entry.content.Id, !isDisposed && entry.openingFault == null);
            completions.Enqueue(() => entry.closed.TrySetResult());
        }

        /// <summary>Releases retained content immediately, leaving active instances and loads alone.</summary>
        public void ReleaseUnusedContent()
        {
            EnsureActive();
            Dispatch(() => cache.ReleaseUnused(double.PositiveInfinity));
        }

        internal void Tick() => Dispatch(update);

        // Schedule from LateUpdate so a GUI created during Update also follows its first frame.
        internal void AfterCameraMotion() => PlayerLoopHelper.AddContinuation(PlayerLoopTiming.LastPreLateUpdate, project);

        private void Project()
        {
            if (!isDisposed && root)
            {
                Dispatch(updateOverlays);
            }
        }

        private void Update()
        {
            for (int i = 0; i < destroying.Count;)
            {
                GuiEntry entry = destroying[i];
                if (!entry.view)
                {
                    FinishDestruction(entry);
                }
                else
                {
                    ++i;
                }
            }
            toasts.Expire();
            snackbars.Expire();
            CheckResolution();
            AdvanceTransitions();
            cache.ReleaseUnused(Time.unscaledTimeAsDouble);
        }

        private void CloseNotification(GuiEntry entry) => Close(entry);

        private bool Notify(GuiEntry entry, Action callback)
        {
            try
            {
                isNotifying = true;
                callback();
                return true;
            }
            catch (Exception exception)
            {
                if (openings.Exists(opening => opening.entry == entry && opening.hasCreatedInstance && opening.requests.Count > 0))
                {
                    entry.openingFault = entry.openingFault == null ? exception
                        : new AggregateException(entry.openingFault, exception);
                }
                else
                {
                    Logging.ReportException(LogCategory, exception);
                }
            }
            finally
            {
                isNotifying = false;
            }
            if (!entry.IsClosing)
            {
                Close(entry, isImmediate: true, isInterrupted: true);
            }
            return false;
        }

        /// <summary>
        /// Destroys the GUI and releases its content synchronously. Cannot be called inside a lifecycle notification.
        /// When called from a submit callback, uGUI's Button.OnSubmit may log a MissingReferenceException
        /// because it checks the button again after the callback returns.
        /// </summary>
        public void Dispose()
        {
            if (isNotifying)
            {
                throw new InvalidOperationException("Cannot dispose the GUI during a lifecycle notification.");
            }
            if (isDisposed)
            {
                return;
            }
            isDisposed = true;
            Dispatch(Shutdown);
        }

        private void Shutdown()
        {
            Input.Dispose();
            screens.Clear();
            foreach (GuiEntry entry in interfaces.ToArray())
            {
                Close(entry, isInterrupted: true);
            }
            foreach (GuiOpening opening in openings.ToArray())
            {
                cache.Cancel(opening);
                Finish(opening);
            }
            // The consumer may dispose the loader as soon as Dispose returns.
            if (root)
            {
                UnityEngine.Object.DestroyImmediate(root.gameObject);
            }
            foreach (GuiEntry entry in destroying.ToArray())
            {
                FinishDestruction(entry);
            }
            cache.ReleaseUnused(double.PositiveInfinity);
        }

        // Notifications and synchronous continuations can enqueue work. Publish results only
        // between complete steps so observers never see a partially updated hierarchy.
        internal void Dispatch(Action step)
        {
            steps.Enqueue(step);
            if (isProcessing)
            {
                return;
            }
            while (steps.Count > 0 || completions.Count > 0)
            {
                if (completions.Count > 0)
                {
                    completions.Dequeue()();
                    continue;
                }

                isProcessing = true;
                try
                {
                    ProcessStep(steps.Dequeue());
                    if (!isDisposed && (openings.Count > 0 || screens.Count > 0))
                    {
                        CompleteReadyRequests();
                    }
                }
                finally
                {
                    isProcessing = false;
                }
            }
        }

        internal void ProcessStep(Action step)
        {
            shouldRefreshDisplay = false;
            step();
            while (shouldRefreshDisplay && !isDisposed)
            {
                shouldRefreshDisplay = false;
                RefreshDisplay();
            }
        }

        internal void EnsureActive()
        {
            if (isDisposed)
            {
                throw new ObjectDisposedException(nameof(GuiManager));
            }
        }
    }
}
