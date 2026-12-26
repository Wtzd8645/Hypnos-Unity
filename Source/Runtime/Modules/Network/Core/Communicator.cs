using System;
using System.Collections.Generic;
using System.Threading;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>
    /// Derive a concrete communicator for one data level. Check IsRunning before starting
    /// operations, arrange any background work, and deliver notifications only in DispatchEvent.
    /// </summary>
    public abstract class Communicator
    {
        private NetworkManager owner;

        private readonly Queue<ICommunicatorEvent> events = new Queue<ICommunicatorEvent>();
        private readonly int maxEventsPerUpdate;
        private int deliveryCount;

        protected bool IsRunning => owner?.IsRunning == true;

        protected int PendingEvents
        {
            get
            {
                if (owner == null)
                {
                    return 0;
                }

                lock (owner.EventGate)
                {
                    return events.Count;
                }
            }
        }

        protected int MaxPendingEvents { get; }

        /// <param name="maxPendingEvents">Positive capacity shared by all events of this instance.</param>
        /// <param name="maxEventsPerUpdate">Positive delivery limit, or null for an unlimited round.</param>
        protected Communicator(int maxPendingEvents, int? maxEventsPerUpdate = null)
        {
            if (maxPendingEvents <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPendingEvents));
            }
            if (maxEventsPerUpdate <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxEventsPerUpdate));
            }

            MaxPendingEvents = maxPendingEvents;
            this.maxEventsPerUpdate = maxEventsPerUpdate ?? int.MaxValue;
        }

        internal bool TryAttach(NetworkManager manager)
        {
            return Interlocked.CompareExchange(ref owner, manager, null) == null;
        }

        internal bool Initialize() => OnInitialize();

        internal void Stop() => OnStopping();

        internal void Dispose(CleanupFailures failures)
        {
            failures.Attempt(OnDispose);
            while (events.Count > 0)
            {
                ICommunicatorEvent evt = Dequeue();
                failures.Attempt(() => OnDequeued(evt));
                failures.Attempt(() => ReleaseEvent(evt));
            }
        }

        /// <summary>Prepare resources. Operations open only after every registered instance succeeds.</summary>
        protected virtual bool OnInitialize() => true;

        /// <summary>
        /// Cancel work after submissions are disabled. May run while background work is in progress
        /// and also applies to uninitialized or partially initialized instances.
        /// </summary>
        protected virtual void OnStopping() { }

        /// <summary>
        /// Finish or isolate outstanding work before returning. Queued events are discarded next,
        /// so retain any resources required by OnDequeued and ReleaseEvent.
        /// </summary>
        protected virtual void OnDispose() { }

        /// <summary>
        /// May run on a producer thread. A successful enqueue transfers ownership to this queue.
        /// On failure the producer remains responsible for the event.
        /// </summary>
        protected bool TryEnqueue(ICommunicatorEvent evt)
        {
            if (owner == null || evt == null)
            {
                return false;
            }

            lock (owner.EventGate)
            {
                if (!IsRunning || events.Count >= MaxPendingEvents)
                {
                    return false;
                }

                events.Enqueue(evt);
                return true;
            }
        }

        // The manager holds EventGate across every queue while fixing the delivery boundary.
        internal void CapturePrefix() => deliveryCount = Math.Min(events.Count, maxEventsPerUpdate);

        internal void Deliver()
        {
            for (int i = 0; i < deliveryCount; ++i)
            {
                ICommunicatorEvent evt = Dequeue();
                Exception original = null;
                try
                {
                    OnDequeued(evt);
                    WakeWorker();
                    DispatchEvent(evt);
                }
                catch (Exception error)
                {
                    original = error;
                    throw;
                }
                finally
                {
                    FinishDelivery(evt, original);
                }
            }
        }

        private void FinishDelivery(ICommunicatorEvent evt, Exception original)
        {
            try
            {
                ReleaseEvent(evt);
            }
            catch (Exception cleanup) when (original != null)
            {
                CleanupFailures.Attach(original, cleanup);
            }
            finally
            {
                WakeWorker();
            }
        }

        private ICommunicatorEvent Dequeue()
        {
            lock (owner.EventGate)
            {
                return events.Dequeue();
            }
        }

        /// <summary>Return slot credits on removal, including discards. The event still owns its buffers.</summary>
        protected virtual void OnDequeued(ICommunicatorEvent evt) { }

        protected abstract void DispatchEvent(ICommunicatorEvent evt);

        /// <summary>Return each accepted event once, including failed deliveries and discards.</summary>
        protected abstract void ReleaseEvent(ICommunicatorEvent evt);

        /// <summary>Signal the manager's TCP worker if present. Custom transports schedule their own work.</summary>
        protected void WakeWorker() => owner?.WakeWorker();
    }
}
