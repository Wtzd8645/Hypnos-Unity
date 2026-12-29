using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("QualityVerification")]
    public class LoggingAllocationTests
    {
        private const string Subject = nameof(LoggingAllocationTests);

        private static readonly int Id = 1024;

        private sealed class RefusingReceiver : ILogReceiver
        {
            public bool IsEnabled(LogLevel level, uint category) => false;

            public void Receive(LogEntry entry) { }
        }

        private static void AssertDoesNotAllocate(TestDelegate action)
        {
            // The first run may allocate for one-time initialization.
            action();
            Assert.That(action, Is.Not.AllocatingGCMemory());
        }

        [Test]
        public void SkippedWritesWithoutAReceiverDoNotAllocate()
        {
            AssertDoesNotAllocate(static () =>
                Logging.When(LogLevel.Trace, 2u)?.Record(Subject, $"id={Id}", ("Id", Id.ToString())));
        }

        [Test]
        public void WritesSkippedByTheReceiverDoNotAllocate()
        {
            RefusingReceiver receiver = new RefusingReceiver();
            Logging.AttachReceiver(receiver);
            try
            {
                AssertDoesNotAllocate(static () =>
                    Logging.When(LogLevel.Trace, 2u)?.Record(Subject, $"id={Id}", ("Id", Id.ToString())));
            }
            finally
            {
                Logging.DetachReceiver(receiver);
            }
        }

        [Test]
        public void AcceptedQueriesDoNotAllocate()
        {
            Assert.IsNotNull(Logging.When(LogLevel.Info, 2u));
            AssertDoesNotAllocate(static () => Logging.When(LogLevel.Info, 2u));
        }
    }
}
