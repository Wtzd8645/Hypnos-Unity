namespace Blanketmen.Hypnos.Network
{
    public enum FrameReadResult
    {
        /// <summary>More bytes are required. Set frameSize to a known minimum or zero if unknown.</summary>
        NeedMore,

        /// <summary>The current input could form a complete frame if the stream ended here.</summary>
        NeedEndOfInput,

        /// <summary>The first frame is complete and valid.</summary>
        Complete,

        /// <summary>The required frame size exceeds the limit.</summary>
        TooLarge,

        /// <summary>The wire data violates the format.</summary>
        InvalidFrame
    }
}
