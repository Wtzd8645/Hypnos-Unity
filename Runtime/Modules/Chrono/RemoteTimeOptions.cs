using System;

namespace Blanketmen.Hypnos.Chrono
{
    public sealed class RemoteTimeOptions
    {
        public int SampleWindow { get; }
        public double SlewRateLimit { get; }
        public double JumpThresholdSeconds { get; }

        public RemoteTimeOptions(int sampleWindow = 8, double slewRateLimit = 0.02,
            double jumpThresholdSeconds = 0.2)
        {
            if (sampleWindow < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(sampleWindow));
            }
            if (!(slewRateLimit > 0d && slewRateLimit < 1d))
            {
                throw new ArgumentOutOfRangeException(nameof(slewRateLimit));
            }
            if (!(jumpThresholdSeconds > 0d) || double.IsInfinity(jumpThresholdSeconds))
            {
                throw new ArgumentOutOfRangeException(nameof(jumpThresholdSeconds));
            }

            SampleWindow = sampleWindow;
            SlewRateLimit = slewRateLimit;
            JumpThresholdSeconds = jumpThresholdSeconds;
        }
    }
}
