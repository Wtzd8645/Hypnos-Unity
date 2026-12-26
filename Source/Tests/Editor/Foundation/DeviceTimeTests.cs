using System;
using System.Collections.Concurrent;
using System.Threading;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("Behavior")]
    public sealed class DeviceTimeTests
    {
        private sealed class TimeSource : IDeviceTimeSource
        {
            public DateTime UtcNow { get; set; }
        }

        private static void AssertSystemUtcTime()
        {
            DateTime before = DateTime.UtcNow;
            DateTime value = DeviceTime.UtcNow;
            DateTime after = DateTime.UtcNow;

            Assert.That(value, Is.InRange(before, after));
            Assert.That(value.Kind, Is.EqualTo(DateTimeKind.Utc));
        }

        private TimeSource source;
        private TimeSource other;

        [SetUp]
        public void SetUp()
        {
            source = new TimeSource { UtcNow = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc) };
            other = new TimeSource { UtcNow = source.UtcNow.AddDays(1) };
        }

        [TearDown]
        public void TearDown()
        {
            DeviceTime.DetachSource(source);
            DeviceTime.DetachSource(other);
        }

        [Test]
        public void WithoutASourceReadsSystemUtcTime()
        {
            AssertSystemUtcTime();
        }

        [Test]
        public void EachReadUsesTheCurrentValueOfTheAttachedSource()
        {
            DeviceTime.AttachSource(source);
            Assert.AreEqual(source.UtcNow, DeviceTime.UtcNow);

            source.UtcNow = source.UtcNow.AddMinutes(1);
            Assert.AreEqual(source.UtcNow, DeviceTime.UtcNow);
        }

        [Test]
        public void AttachingAnotherSourceThrowsAndKeepsTheFirstSource()
        {
            DeviceTime.AttachSource(source);
            Assert.Catch(() => DeviceTime.AttachSource(other));
            Assert.AreEqual(source.UtcNow, DeviceTime.UtcNow);
        }

        [Test]
        public void OnlyDetachingTheCurrentSourceRestoresSystemTimeAndAllowsReattachment()
        {
            DeviceTime.AttachSource(source);
            DeviceTime.DetachSource(other);
            Assert.AreEqual(source.UtcNow, DeviceTime.UtcNow);

            DeviceTime.DetachSource(source);
            AssertSystemUtcTime();
            DeviceTime.AttachSource(other);
            Assert.AreEqual(other.UtcNow, DeviceTime.UtcNow);
        }

        [Test]
        public void ConcurrentReadsDuringSourceChangesReturnOnlySourceOrSystemUtcTime()
        {
            const int Iterations = 1024;
            Thread[] readers = new Thread[3];
            using Barrier start = new Barrier(readers.Length + 1);
            ConcurrentQueue<Exception> failures = new ConcurrentQueue<Exception>();

            void ReadTime()
            {
                start.SignalAndWait();
                try
                {
                    for (int i = 0; i < Iterations; i++)
                    {
                        DateTime before = DateTime.UtcNow;
                        DateTime value = DeviceTime.UtcNow;
                        DateTime after = DateTime.UtcNow;
                        if (value.Kind != DateTimeKind.Utc ||
                            (value != source.UtcNow && (value < before || value > after)))
                        {
                            failures.Enqueue(new InvalidOperationException($"Unexpected device time: {value:O}"));
                            return;
                        }
                    }
                }
                catch (Exception error)
                {
                    failures.Enqueue(error);
                }
            }

            for (int i = 0; i < readers.Length; i++)
            {
                readers[i] = new Thread(ReadTime);
                readers[i].Start();
            }
            start.SignalAndWait();
            try
            {
                for (int i = 0; i < Iterations; i++)
                {
                    DeviceTime.AttachSource(source);
                    DeviceTime.DetachSource(source);
                }
            }
            finally
            {
                foreach (Thread reader in readers)
                {
                    reader.Join();
                }
            }
            Assert.That(failures, Is.Empty);
        }
    }
}
