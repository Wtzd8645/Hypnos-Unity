using System;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [TestFixture]
    [Category("ContentValidation")]
    public sealed class TcpOptionsTest
    {
        [Test]
        public void StreamRequiresUsableBudgetsForItsRole()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpOptions { MaxPendingReceiveBytes = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpOptions { MaxPendingSendBytes = -1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpOptions { StreamBufferSize = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpOptions { ConnectAttemptTimeout = TimeSpan.Zero }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpOptions { MaxConnections = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpOptions { DisconnectTimeout = TimeSpan.Zero }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpOptions { PerConnection = { MaxPendingSends = 0 } }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpOptions { PerConnection = { MaxPendingEvents = 0 } }));
            Assert.DoesNotThrow(() => new TcpStreamClient(new TcpOptions { MaxPendingReceiveBytes = 1, MaxFrameSize = 0 }));
        }
    }
}
