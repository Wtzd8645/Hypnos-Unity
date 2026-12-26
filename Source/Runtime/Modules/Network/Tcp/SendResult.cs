namespace Blanketmen.Hypnos.Network
{
    /// <summary>Success means the module owns a copy for transmission. It does not confirm delivery.</summary>
    public enum SendResult
    {
        Success,
        NotConnected,
        TooLarge,
        Busy,
        EncodeFailed,
        InvalidFrame
    }
}
