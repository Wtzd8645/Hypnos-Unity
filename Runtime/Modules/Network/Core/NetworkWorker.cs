using System;
using System.Diagnostics;
using System.Threading;

namespace Blanketmen.Hypnos.Network
{
    internal sealed class NetworkWorker
    {
        private readonly INetworkPump[] pumps;
        private readonly Thread thread;

        private readonly object gate = new object();
        private bool hasSignal;
        private volatile bool isStopping;
        private volatile Exception failure;

        internal Exception Failure => failure;

        internal NetworkWorker(INetworkPump[] pumps)
        {
            this.pumps = pumps;
            thread = new Thread(Run) { IsBackground = true, Name = "Hypnos Network" };
            thread.Start();
        }

        internal void Wake()
        {
            lock (gate)
            {
                // Remember completions signaled during a pass, including synchronous completions.
                hasSignal = true;
                Monitor.Pulse(gate);
            }
        }

        internal void RequestStop()
        {
            isStopping = true;
            Wake();
        }

        internal void Join(CleanupFailures failures)
        {
            while (true)
            {
                try
                {
                    thread.Join();
                    break;
                }
                catch (ThreadInterruptedException error)
                {
                    // Never release resources while an interrupted join leaves the worker alive.
                    failures.Record(error);
                }
            }
            if (failure != null)
            {
                failures.Record(failure);
            }
        }

        private void Run()
        {
            try
            {
                ProcessPumps();
            }
            catch (Exception error)
            {
                // Endpoint and codec errors belong to their pumps. An escaped defect disables
                // the manager and reaches the caller through Update or Dispose.
                failure = error;
            }
        }

        private void ProcessPumps()
        {
            Stopwatch clock = Stopwatch.StartNew();
            int delay = Timeout.Infinite;
            while (!isStopping)
            {
                lock (gate)
                {
                    if (!hasSignal && delay != 0)
                    {
                        Monitor.Wait(gate, delay);
                    }
                    hasSignal = false;
                }

                long due = long.MaxValue;
                foreach (INetworkPump pump in pumps)
                {
                    if (isStopping)
                    {
                        return;
                    }

                    int next = pump.Pump();
                    if (next != Timeout.Infinite)
                    {
                        due = Math.Min(due, clock.ElapsedMilliseconds + next);
                    }
                }

                // Time spent processing later participants also counts against earlier deadlines.
                delay = due == long.MaxValue ? Timeout.Infinite : (int)Math.Max(0, due - clock.ElapsedMilliseconds);
            }
        }
    }
}
