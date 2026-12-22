global using Stopwatch = Blanketmen.Hypnos.Tests.Network.ManualStopwatch;

using System;

namespace Blanketmen.Hypnos.Tests.Network
{
    internal sealed class ManualStopwatch
    {
        internal static volatile int NowMilliseconds;
        private int? started;

        internal long ElapsedMilliseconds => started.HasValue ? NowMilliseconds - started.Value : 0;
        internal TimeSpan Elapsed => TimeSpan.FromMilliseconds(ElapsedMilliseconds);

        internal static ManualStopwatch StartNew()
        {
            ManualStopwatch timer = new ManualStopwatch();
            timer.Restart();
            return timer;
        }

        internal void Start() => started ??= NowMilliseconds;
        internal void Restart() => started = NowMilliseconds;
    }
}
