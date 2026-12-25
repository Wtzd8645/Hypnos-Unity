using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    public enum ContentSourceResult
    {
        Completed,
        OffsetUnavailable,
        FileNotFound,
        TemporaryFailure
    }

    /// <summary>Supplies manifest and content file bytes, one attempt per call.</summary>
    /// <remarks>
    /// The module calls on the Unity main thread and may have multiple calls in flight.
    /// Each call uses its own receiver. Delivery and completion may occur on any thread.
    /// Never retry, mutate local files, or decide whether to retain a partial file.
    /// Propagate receiver exceptions unchanged, including write errors. On cancellation,
    /// stop delivery and end the call with OperationCanceledException. No receiver calls
    /// may outlive this operation.
    /// </remarks>
    public interface IContentSource
    {
        /// <summary>
        /// Request the immutable file named by its lowercase hash. Offset is the saved byte
        /// count (zero for manifests). Before delivering any bytes call Begin exactly once
        /// with offset or zero. Zero restarts the file. Any other start violates the contract.
        /// Deliver consecutive bytes in order, without overlapping callbacks. Call Begin
        /// even for an empty successful response. Completed indicates end of input only,
        /// the module verifies integrity. Return OffsetUnavailable when the requested offset
        /// is rejected without delivering a replacement from zero, FileNotFound for absence, or TemporaryFailure for an
        /// interrupted or unavailable transfer. Do not start delivery for a rejected offset
        /// or a missing file. Only a temporary failure may follow partial delivery.
        /// The module restarts on OffsetUnavailable, retains partial data on TemporaryFailure
        /// and does not retry FileNotFound or unexpected exceptions.
        /// </summary>
        UniTask<ContentSourceResult> FetchAsync(string fileName, long offset, IContentReceiver receiver,
            CancellationToken cancellationToken);
    }

    /// <summary>Receives a single attempt synchronously on the source's calling thread.</summary>
    public interface IContentReceiver
    {
        /// <summary>Announces the actual start before writing. The module alone selects append or restart.</summary>
        void Begin(long offset);

        /// <summary>
        /// Pass a valid byte range. This call may wait for storage to make room.
        /// The source may reuse the buffer as soon as this returns.
        /// </summary>
        void Write(byte[] buffer, int offset, int count);
    }
}
