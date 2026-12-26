using System;
using Blanketmen.Hypnos.Network;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [TestFixture]
    [Category("ContentValidation")]
    public sealed class TcpConfigTests
    {
        [Test]
        public void StreamRequiresUsableBudgetsForItsRole()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpConfig { MaxPendingReceiveBytes = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpConfig { MaxPendingSendBytes = -1 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpConfig { StreamBufferSize = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamClient(new TcpConfig { ConnectAttemptTimeout = TimeSpan.Zero }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpConfig { MaxConnections = 0 }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpConfig { DisconnectTimeout = TimeSpan.Zero }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpConfig { PerConnection = { MaxPendingSends = 0 } }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new TcpStreamServer(new TcpConfig { PerConnection = { MaxPendingEvents = 0 } }));
            Assert.DoesNotThrow(() => new TcpStreamClient(new TcpConfig { MaxPendingReceiveBytes = 1, MaxFrameSize = 0 }));
        }
    }
}
