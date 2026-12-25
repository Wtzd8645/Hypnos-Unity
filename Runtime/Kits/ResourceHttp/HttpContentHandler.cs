using System;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine.Networking;

namespace Blanketmen.Hypnos.Resource.Http
{
    internal sealed class HttpContentHandler : DownloadHandlerScript
    {
        private readonly UnityWebRequest request;
        private readonly long offset;
        private readonly IContentReceiver receiver;
        private readonly CancellationToken cancellationToken;

        private bool hasStarted;
        private bool isClosed;
        private ContentSourceResult? rejection;
        private ExceptionDispatchInfo failure;

        private bool ShouldStop => isClosed || failure != null || rejection.HasValue || cancellationToken.IsCancellationRequested;

        public HttpContentHandler(UnityWebRequest request, long offset, IContentReceiver receiver,
            CancellationToken cancellationToken) : base(new byte[65536])
        {
            this.request = request;
            this.offset = offset;
            this.receiver = receiver;
            this.cancellationToken = cancellationToken;
        }

        public async UniTask<ContentSourceResult> TransferAsync(TimeSpan timeout)
        {
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            try
            {
                // Only inactivity is bounded. Large files can take longer than the timeout.
                Stopwatch idle = Stopwatch.StartNew();
                ulong received = 0;
                while (!operation.isDone && !ShouldStop)
                {
                    ulong downloaded = request.downloadedBytes;
                    if (downloaded != received)
                    {
                        received = downloaded;
                        idle.Restart();
                    }
                    else if (idle.Elapsed >= timeout)
                    {
                        break;
                    }
                    await UniTask.Yield();
                }

                failure?.Throw();
                cancellationToken.ThrowIfCancellationRequested();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    if (hasStarted)
                    {
                        return ContentSourceResult.TemporaryFailure;
                    }
                    return rejection ?? GetRejection() ?? ContentSourceResult.TemporaryFailure;
                }

                // Unity can complete an empty response without calling ReceiveData.
                if (!hasStarted && !rejection.HasValue)
                {
                    Begin();
                    cancellationToken.ThrowIfCancellationRequested();
                }
                return rejection ?? ContentSourceResult.Completed;
            }
            finally
            {
                isClosed = true;
                if (!operation.isDone)
                {
                    request.Abort();
                }
            }
        }

        protected override bool ReceiveData(byte[] data, int dataLength)
        {
            if (ShouldStop)
            {
                return false;
            }
            if (dataLength == 0)
            {
                return true;
            }
            try
            {
                if (!hasStarted)
                {
                    Begin();
                }
                if (ShouldStop)
                {
                    return false;
                }
                receiver.Write(data, 0, dataLength);
                return !ShouldStop;
            }
            catch (Exception error)
            {
                // Exceptions cannot propagate through Unity's native callback.
                failure = ExceptionDispatchInfo.Capture(error);
                return false;
            }
        }

        private void Begin()
        {
            rejection = GetRejection();
            if (rejection.HasValue || cancellationToken.IsCancellationRequested)
            {
                return;
            }
            receiver.Begin(request.responseCode == 206 ? offset : 0);
            hasStarted = true;
        }

        private ContentSourceResult? GetRejection()
        {
            switch (request.responseCode)
            {
                case 206 when !HasRequestedRange():
                    return ContentSourceResult.OffsetUnavailable;
                case 200:
                case 206:
                    return null;
                case 404:
                    return ContentSourceResult.FileNotFound;
                case 416:
                    return ContentSourceResult.OffsetUnavailable;
                default:
                    return ContentSourceResult.TemporaryFailure;
            }
        }

        private bool HasRequestedRange()
        {
            return ContentRangeHeaderValue.TryParse(request.GetResponseHeader("Content-Range"), out ContentRangeHeaderValue range)
                && string.Equals(range.Unit, "bytes", StringComparison.OrdinalIgnoreCase)
                && range.From == offset;
        }
    }
}
