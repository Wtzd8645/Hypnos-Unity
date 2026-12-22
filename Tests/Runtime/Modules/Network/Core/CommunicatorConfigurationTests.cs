using System;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Network
{
    [Category("ContentValidation")]
    public sealed class CommunicatorConfigurationTests
    {
        [TestCase(0, 1)]
        [TestCase(-1, 1)]
        [TestCase(1, 0)]
        [TestCase(1, -1)]
        public void EventCapacityAndDeliveryLimitMustBePositive(int capacity, int limit)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new TestCommunicator(capacity, limit));
        }
    }
}
