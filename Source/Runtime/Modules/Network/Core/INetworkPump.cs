namespace Blanketmen.Hypnos.Network
{
    internal interface INetworkPump
    {
        // Return the delay in milliseconds until more work is due, or Timeout.Infinite to wait for a signal.
        int Pump();
    }
}
