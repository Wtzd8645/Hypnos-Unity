namespace Blanketmen.Hypnos.Network
{
    public enum MessageEncodeResult
    {
        Success,

        /// <summary>The encoded payload would exceed the supplied destination.</summary>
        TooLarge,

        EncodeFailed
    }
}
