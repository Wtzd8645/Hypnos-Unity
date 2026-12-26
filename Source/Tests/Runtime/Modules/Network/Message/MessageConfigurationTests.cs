using System;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("ContentValidation")]
    public sealed class MessageConfigurationTests
    {
        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(int.MaxValue, 1)]
        public void FrameReservationsMustBeNonnegativeAndRepresentable(int headerSize, int trailerSize)
        {
            VariableFrameCodec frames = new VariableFrameCodec { MaxHeaderSize = headerSize, MaxTrailerSize = trailerSize };
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new TcpMessageClient<TestMessage, byte>(frames, new TestMessageCodec()));
        }

        [Test]
        public void BothCodecsAreRequired()
        {
            Assert.Throws<ArgumentNullException>(() => new TcpMessageClient<TestMessage, byte>(null, new TestMessageCodec()));
            Assert.Throws<ArgumentNullException>(() => new TcpMessageServer<TestMessage, byte>(new VariableFrameCodec(), null));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AReceiveBudgetMustFitOneMaximumPayload(bool isIndividual)
        {
            TcpOptions options = new TcpOptions { MaxFrameSize = 8 };
            TcpLimits limits = isIndividual ? options.PerConnection : options;
            limits.MaxPendingReceiveBytes = 7;
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                new TcpMessageServer<TestMessage, byte>(new VariableFrameCodec(), new TestMessageCodec(), options));
        }
    }
}
