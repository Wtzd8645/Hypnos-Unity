using System;

namespace Blanketmen.Hypnos
{
    public interface IDeviceTimeSource
    {
        DateTime UtcNow { get; }
    }
}
