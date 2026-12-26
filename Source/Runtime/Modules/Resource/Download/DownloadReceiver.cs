using System;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Blanketmen.Hypnos.Resource
{
    internal sealed class DownloadReceiver : IContentReceiver
    {
        internal const int MaxBufferedBytes = 1024 * 1024;

        private readonly string hash;
        private readonly long requested;
        private readonly Func<long, Stream> open;

        private readonly object sync = new object();
        private readonly bool leaveOpen;
        private byte[] ring = Array.Empty<byte>();
        private int readOffset;
        private int bufferedBytes;

        private readonly UniTaskCompletionSource completion = new UniTaskCompletionSource();
        private Stream stream;
        private ExceptionDispatchInfo failure;
        private bool isWriting;
        private bool hasEnded;

        public long? Start { get; private set; }

        public DownloadReceiver(string hash, long requested, Func<long, Stream> open, bool leaveOpen = false)
        {
            this.hash = hash;
            this.requested = requested;
            this.open = open;
            this.leaveOpen = leaveOpen;
        }

        public void Begin(long offset)
        {
            lock (sync)
            {
                if (Start.HasValue || hasEnded || (offset != requested && offset != 0))
                {
                    throw new InvalidOperationException($"Unexpected start {offset} for '{hash}' at {requested}.");
                }
                Start = offset;
                ScheduleWriter();
            }
        }

        public void Write(byte[] buffer, int offset, int count)
        {
            if (buffer == null || offset < 0 || count < 0 || offset > buffer.Length - count)
            {
                throw new ArgumentException($"Invalid byte range for '{hash}'.");
            }
            lock (sync)
            {
                failure?.Throw();
                if (!Start.HasValue || hasEnded)
                {
                    throw new InvalidOperationException($"Unexpected data for '{hash}'.");
                }
                while (count > 0)
                {
                    while (bufferedBytes == MaxBufferedBytes)
                    {
                        Monitor.Wait(sync);
                        failure?.Throw();
                    }
                    EnsureCapacity(bufferedBytes + Math.Min(count, MaxBufferedBytes - bufferedBytes));
                    int writeOffset = (readOffset + bufferedBytes) % ring.Length;
                    int available = Math.Min(ring.Length - bufferedBytes, ring.Length - writeOffset);
                    int length = Math.Min(count, available);
                    Buffer.BlockCopy(buffer, offset, ring, writeOffset, length);
                    bufferedBytes += length;
                    offset += length;
                    count -= length;
                    ScheduleWriter();
                }
            }
        }

        private void EnsureCapacity(int required)
        {
            if (required <= ring.Length)
            {
                return;
            }
            int capacity = Math.Min(MaxBufferedBytes, Math.Max(required, ring.Length * 2));
            byte[] expanded = new byte[capacity];
            int first = Math.Min(bufferedBytes, ring.Length - readOffset);
            Buffer.BlockCopy(ring, readOffset, expanded, 0, first);
            Buffer.BlockCopy(ring, 0, expanded, first, bufferedBytes - first);
            readOffset = 0;
            ring = expanded;
        }

        public UniTask FinishAsync()
        {
            lock (sync)
            {
                hasEnded = true;
                ScheduleWriter();
            }
            return completion.Task;
        }

        // A slow source must not occupy a worker while waiting for its next chunk.
        private void ScheduleWriter()
        {
            if (!isWriting)
            {
                isWriting = true;
                DrainAsync().Forget();
            }
        }

        private async UniTask DrainAsync()
        {
            await UniTask.SwitchToThreadPool();
            try
            {
                if (Start.HasValue)
                {
                    stream ??= open(Start.Value);
                }
                while (true)
                {
                    byte[] buffer;
                    int offset;
                    int length;
                    lock (sync)
                    {
                        if (bufferedBytes == 0)
                        {
                            if (hasEnded)
                            {
                                break;
                            }
                            isWriting = false;
                            return;
                        }
                        buffer = ring;
                        offset = readOffset;
                        length = Math.Min(bufferedBytes, buffer.Length - offset);
                    }
                    // The in-flight range remains occupied until storage has consumed it.
                    stream.Write(buffer, offset, length);
                    stream.Flush();
                    lock (sync)
                    {
                        readOffset = (readOffset + length) % ring.Length;
                        bufferedBytes -= length;
                        Monitor.PulseAll(sync);
                    }
                }
            }
            catch (Exception error)
            {
                lock (sync)
                {
                    failure = ExceptionDispatchInfo.Capture(error);
                    Monitor.PulseAll(sync);
                }
            }
            try
            {
                if (!leaveOpen)
                {
                    stream?.Dispose();
                }
            }
            catch (Exception error)
            {
                lock (sync)
                {
                    failure = ExceptionDispatchInfo.Capture(failure == null ? error
                        : new AggregateException(failure.SourceException, error));
                }
            }
            if (failure == null)
            {
                completion.TrySetResult();
            }
            else
            {
                completion.TrySetException(failure.SourceException);
            }
        }
    }
}
