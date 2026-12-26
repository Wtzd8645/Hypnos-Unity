using System;
using System.Collections.Generic;
using System.Linq;

namespace Blanketmen.Hypnos.Network
{
    /// <summary>
    /// Owns the registered communicators. Use the manager and its communicators on one calling thread.
    /// Callbacks may perform communication operations. Do not reenter Update or dispose during Update.
    /// </summary>
    public sealed class NetworkManager : IDisposable
    {
        private enum Lifecycle
        {
            Registering,
            Initializing,
            Running,
            Disposed
        }

        private readonly List<Communicator> communicators = new List<Communicator>();
        private volatile Lifecycle state;
        private NetworkWorker worker;

        internal object EventGate { get; } = new object();
        internal bool IsRunning => state == Lifecycle.Running && worker?.Failure == null;

        /// <summary>Transfers lifetime ownership on success, even if initialization never runs.</summary>
        public bool Add(Communicator instance)
        {
            if (state != Lifecycle.Registering || instance == null || !instance.TryAttach(this))
            {
                return false;
            }

            communicators.Add(instance);
            return true;
        }

        /// <summary>
        /// Freeze registration and prepare all instances. A failed first attempt permanently
        /// releases every registration, even instances whose initialization never started.
        /// </summary>
        public bool Initialize()
        {
            if (state != Lifecycle.Registering)
            {
                return false;
            }

            state = Lifecycle.Initializing;
            try
            {
                foreach (Communicator communicator in communicators)
                {
                    if (!communicator.Initialize() || state != Lifecycle.Initializing)
                    {
                        Dispose(new InvalidOperationException($"Initialization failed for {communicator.GetType().Name}."));
                        return false;
                    }
                }

                INetworkPump[] pumps = communicators.OfType<INetworkPump>().ToArray();
                if (pumps.Length > 0)
                {
                    worker = new NetworkWorker(pumps);
                }

                state = Lifecycle.Running;
                WakeWorker();
                return true;
            }
            catch (Exception initial)
            {
                Dispose(initial);
                throw;
            }
        }

        /// <summary>Delivers only events committed before this round's shared boundary.</summary>
        public void Update()
        {
            if (worker?.Failure != null)
            {
                Dispose();
            }
            if (!IsRunning)
            {
                return;
            }

            lock (EventGate)
            {
                foreach (Communicator communicator in communicators)
                {
                    communicator.CapturePrefix();
                }
            }

            foreach (Communicator communicator in communicators)
            {
                communicator.Deliver();
            }
        }

        internal void WakeWorker() => worker?.Wake();

        /// <summary>Abort outstanding communication and discard queued events without delivering them.</summary>
        public void Dispose() => Dispose(null);

        private void Dispose(Exception initial)
        {
            if (state == Lifecycle.Disposed)
            {
                return;
            }

            lock (EventGate)
            {
                state = Lifecycle.Disposed;
            }

            worker?.RequestStop();
            CleanupFailures failures = new CleanupFailures();
            foreach (Communicator communicator in communicators)
            {
                failures.Attempt(communicator.Stop);
            }

            worker?.Join(failures);
            worker = null;
            foreach (Communicator communicator in communicators)
            {
                communicator.Dispose(failures);
            }
            communicators.Clear();
            failures.ThrowIfAny(initial);
        }
    }
}
