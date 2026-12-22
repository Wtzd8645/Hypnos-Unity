using System;
using System.Collections.Generic;
using System.Text;
using Blanketmen.Hypnos.Network;

namespace Blanketmen.Hypnos.Tests.Network
{
    internal sealed class TestMessage
    {
        internal byte kind;
        internal string text;

        internal TestMessage(byte kind, string text)
        {
            this.kind = kind;
            this.text = text;
        }
    }

    internal class TestMessageCodec : IMessageCodec<TestMessage, byte>
    {
        internal readonly List<int> threads = new List<int>();
        internal readonly List<TestMessage> allocated = new List<TestMessage>();
        internal readonly List<TestMessage> released = new List<TestMessage>();

        public virtual MessageEncodeResult Encode(TestMessage message, Span<byte> destination, out int written, out byte metadata)
        {
            threads.Add(Environment.CurrentManagedThreadId);
            metadata = message.kind;
            written = 0;
            if (message.text == null)
            {
                return MessageEncodeResult.EncodeFailed;
            }
            if (message.text.Length > destination.Length)
            {
                return MessageEncodeResult.TooLarge;
            }
            written = Encoding.ASCII.GetBytes(message.text.AsSpan(), destination);
            return MessageEncodeResult.Success;
        }

        public virtual bool TryDecode(ReadOnlySpan<byte> payload, byte metadata, out TestMessage message)
        {
            threads.Add(Environment.CurrentManagedThreadId);
            message = new TestMessage(metadata, Encoding.ASCII.GetString(payload));
            allocated.Add(message);
            return true;
        }

        public virtual void Release(TestMessage message)
        {
            threads.Add(Environment.CurrentManagedThreadId);
            released.Add(message);
        }
    }
}
