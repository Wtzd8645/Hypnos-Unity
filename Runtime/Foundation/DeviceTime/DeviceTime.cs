using System;
using System.Threading;

namespace Blanketmen.Hypnos
{
    public static class DeviceTime
    {
        private static IDeviceTimeSource currentSource;

        public static DateTime UtcNow => Volatile.Read(ref currentSource)?.UtcNow ?? DateTime.UtcNow;

        public static void AttachSource(IDeviceTimeSource source)
        {
            if (source == null)
            {
                throw new ArgumentNullException(nameof(source));
            }
            if (Interlocked.CompareExchange(ref currentSource, source, null) != null)
            {
                throw new InvalidOperationException("A device time source is already attached.");
            }
        }

        public static void DetachSource(IDeviceTimeSource source)
        {
            Interlocked.CompareExchange(ref currentSource, null, source);
        }
    }
}
