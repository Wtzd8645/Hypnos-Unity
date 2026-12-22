using System;
using System.Buffers;

namespace Blanketmen.Hypnos.Network
{
    internal sealed class MessagePipeline<TMessage, TFrameMetadata> where TFrameMetadata : unmanaged
    {
        private readonly TcpCommunicator owner;
        private readonly IFrameCodec<TFrameMetadata> frameCodec;
        private readonly IMessageCodec<TMessage, TFrameMetadata> messageCodec;
        private readonly Action<ConnectionHandle, TMessage> onReceived;

        private readonly int maxHeaderSize;
        private readonly int maxTrailerSize;
        private readonly int bufferSize;
        private bool isSending;

        internal MessagePipeline(TcpCommunicator owner, IFrameCodec<TFrameMetadata> frameCodec,
            IMessageCodec<TMessage, TFrameMetadata> messageCodec, Action<ConnectionHandle, TMessage> onReceived)
        {
            this.owner = owner;
            this.frameCodec = frameCodec ?? throw new ArgumentNullException(nameof(frameCodec));
            this.messageCodec = messageCodec ?? throw new ArgumentNullException(nameof(messageCodec));
            this.onReceived = onReceived;

            maxHeaderSize = frameCodec.MaxHeaderSize;
            maxTrailerSize = frameCodec.MaxTrailerSize;
            if (maxHeaderSize < 0 || maxTrailerSize < 0 || (long)maxHeaderSize + owner.MaxFrameSize + maxTrailerSize > TcpOptions.MaxBufferSize)
            {
                throw new ArgumentOutOfRangeException(nameof(frameCodec),
                    "Header and trailer limits must be nonnegative and fit alongside the maximum payload.");
            }
            bufferSize = maxHeaderSize + owner.MaxFrameSize + maxTrailerSize;
        }

        internal SendResult Send(ConnectionHandle handle, TMessage message)
        {
            // A codec can dispose the manager or reconnect the client. Recheck the original
            // connection before each subsequent codec call and when committing the frame.
            SendResult state = owner.CheckSend(handle, out TcpSession target);
            if (state != SendResult.Success)
            {
                return state;
            }

            // The single caller thread can reenter Send through any of the codecs.
            if (isSending)
            {
                return SendResult.Busy;
            }

            byte[] buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
            isSending = true;
            try
            {
                Span<byte> destination = buffer.AsSpan(maxHeaderSize, owner.MaxFrameSize);
                MessageEncodeResult result = messageCodec.Encode(message, destination, out int written, out TFrameMetadata metadata);
                if (result == MessageEncodeResult.TooLarge || (result == MessageEncodeResult.Success && written > destination.Length))
                {
                    return SendResult.TooLarge;
                }
                if (result != MessageEncodeResult.Success || written < 0)
                {
                    return SendResult.EncodeFailed;
                }

                if (!CanContinueSend(handle, target))
                {
                    return SendResult.NotConnected;
                }

                Span<byte> header = buffer.AsSpan(0, maxHeaderSize);
                Span<byte> trailer = buffer.AsSpan(maxHeaderSize + written, maxTrailerSize);
                if (!frameCodec.TryWrite(destination.Slice(0, written), metadata, header, trailer,
                    out int headerSize, out int trailerSize) ||
                    headerSize < 0 || headerSize > maxHeaderSize || trailerSize < 0 || trailerSize > maxTrailerSize)
                {
                    return SendResult.InvalidFrame;
                }

                int frameSize = headerSize + written + trailerSize;
                if (frameSize == 0)
                {
                    return SendResult.InvalidFrame;
                }
                if (frameSize > owner.MaxFrameSize)
                {
                    return SendResult.TooLarge;
                }

                if (!CanContinueSend(handle, target))
                {
                    return SendResult.NotConnected;
                }

                // Keep the payload in place and slide the used header bytes up against it.
                int offset = maxHeaderSize - headerSize;
                header.Slice(0, headerSize).CopyTo(header.Slice(offset));
                ReadOnlySpan<byte> frame = buffer.AsSpan(offset, frameSize);
                FrameReadResult validation = frameCodec.Read(frame, true, owner.MaxFrameSize,
                    out int consumed, out int payloadOffset, out int payloadSize, out _);
                if (validation == FrameReadResult.TooLarge)
                {
                    return SendResult.TooLarge;
                }
                if (validation != FrameReadResult.Complete || consumed != frameSize ||
                    payloadOffset != headerSize || payloadSize != written)
                {
                    return SendResult.InvalidFrame;
                }
                return owner.SendCore(handle, frame, target);
            }
            finally
            {
                isSending = false;
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private bool CanContinueSend(ConnectionHandle handle, TcpSession target)
        {
            return owner.CheckSend(handle, out TcpSession current) == SendResult.Success && current == target;
        }

        internal IncomingFrame Inspect(ReadOnlySpan<byte> input, bool endOfInput)
        {
            FrameReadResult result = frameCodec.Read(input, endOfInput, owner.MaxFrameSize,
                out int frameSize, out int offset, out int length, out TFrameMetadata metadata);
            switch (result)
            {
                case FrameReadResult.Complete:
                    if (frameSize <= 0 || frameSize > input.Length || offset < 0 || offset > maxHeaderSize ||
                        length < 0 || length > frameSize - offset || frameSize - offset - length > maxTrailerSize)
                    {
                        throw new InvalidOperationException("Frame codec returned an invalid frame or payload range.");
                    }
                    return new IncomingFrame(FrameStatus.Complete, frameSize, offset, length, metadata);
                case FrameReadResult.InvalidFrame:
                    return new IncomingFrame(FrameStatus.Invalid);
                case FrameReadResult.TooLarge:
                    return new IncomingFrame(FrameStatus.TooLarge);
                case FrameReadResult.NeedMore:
                    if (frameSize < 0)
                    {
                        throw new InvalidOperationException("Frame codec returned a negative minimum size.");
                    }
                    if (frameSize > owner.MaxFrameSize || input.Length == owner.MaxFrameSize)
                    {
                        return new IncomingFrame(FrameStatus.TooLarge);
                    }
                    return new IncomingFrame(FrameStatus.NeedMore);
                case FrameReadResult.NeedEndOfInput:
                    return new IncomingFrame(FrameStatus.NeedMore);
                default:
                    throw new InvalidOperationException("Frame codec returned an unknown read result.");
            }
        }

        internal void Deliver(object origin, ConnectionHandle handle, ReadOnlySpan<byte> payload, object metadata)
        {
            TMessage message;
            bool isDecoded;
            try
            {
                isDecoded = messageCodec.TryDecode(payload, (TFrameMetadata)metadata, out message);
            }
            catch (Exception error)
            {
                owner.FailDecode(origin, error);
                throw;
            }
            if (!isDecoded)
            {
                owner.FailDecode(origin, null);
                return;
            }

            Exception original = null;
            try
            {
                onReceived(handle, message);
            }
            catch (Exception error)
            {
                original = error;
                throw;
            }
            finally
            {
                try
                {
                    messageCodec.Release(message);
                }
                catch (Exception releaseError) when (original != null)
                {
                    CleanupFailures.Attach(original, releaseError);
                }
            }
        }
    }
}
