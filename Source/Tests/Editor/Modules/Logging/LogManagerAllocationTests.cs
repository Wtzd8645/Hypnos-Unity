using System;
using System.IO;
using Blanketmen.Hypnos.LogManagement;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Blanketmen.Hypnos.Tests.LogManagement
{
    [Category("QualityVerification")]
    public class LogManagerAllocationTests
    {
        private const string Subject = nameof(LogManagerAllocationTests);

        private static readonly int Id = 1024;

        private static void AssertDoesNotAllocate(TestDelegate action)
        {
            // The first run may allocate for one-time initialization.
            action();
            Assert.That(action, Is.Not.AllocatingGCMemory());
        }

        private string directory;
        private LogManager manager;

        [SetUp]
        public void SetUp()
        {
            directory = Directory.CreateDirectory(Path.Combine("Temp", Guid.NewGuid().ToString("N"))).FullName;
            manager = new LogManager(new LogConfig
            {
                DirectoryPath = directory,
                MinimumLevel = LogLevel.Info,
                CategoryFilter = 2
            });
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                manager?.Dispose();
                manager = null;
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Test]
        public void WritesSkippedByTheMinimumLevelDoNotAllocate()
        {
            AssertDoesNotAllocate(static () =>
                Logging.When(LogLevel.Verbose, 2u)?.Record(Subject, $"id={Id}", ("Id", Id.ToString())));
        }

        [Test]
        public void WritesSkippedByTheCategoryFilterDoNotAllocate()
        {
            AssertDoesNotAllocate(static () =>
                Logging.When(LogLevel.Info, 4u)?.Record(Subject, $"id={Id}", ("Id", Id.ToString())));
        }

        [Test]
        public void AcceptedQueriesDoNotAllocate()
        {
            Assert.IsNotNull(Logging.When(LogLevel.Info, 2u));
            AssertDoesNotAllocate(static () => Logging.When(LogLevel.Info, 2u));
        }
    }
}
