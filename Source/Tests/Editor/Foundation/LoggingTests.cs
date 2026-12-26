using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("Behavior")]
    public class LoggingTests
    {
        private const string Subject = nameof(LoggingTests);

        private sealed class Receiver : ILogReceiver
        {
            public readonly List<LogEntry> entries = new();
            public bool shouldFail;

            public void Receive(LogEntry entry)
            {
                entries.Add(entry);
                if (shouldFail)
                {
                    throw new InvalidOperationException();
                }
            }
        }

        private sealed class FailingHandler : ILogHandler
        {
            public int attempts;

            public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
            {
                attempts++;
                throw new InvalidOperationException();
            }

            public void LogException(Exception exception, UnityEngine.Object context) => throw new InvalidOperationException();
        }

        private sealed class UnprintableException : Exception
        {
            public override string ToString() => throw new InvalidOperationException();
        }

        private Receiver receiver;
        private Receiver other;
        private readonly List<LogType> console = new List<LogType>();

        [SetUp]
        public void SetUp()
        {
            receiver = new Receiver();
            other = new Receiver();
            console.Clear();
            Application.logMessageReceived += OnLog;
        }

        [TearDown]
        public void TearDown()
        {
            Logging.DetachReceiver(receiver);
            Logging.DetachReceiver(other);
            Application.logMessageReceived -= OnLog;
        }

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (message.Contains(Subject))
            {
                console.Add(type);
            }
        }

        [TestCase(LogLevel.Trace)]
        [TestCase(LogLevel.Verbose)]
        [TestCase(LogLevel.Info, LogType.Log)]
        [TestCase(LogLevel.Warning, LogType.Warning)]
        [TestCase(LogLevel.Error, LogType.Error)]
        public void WithoutAReceiverOnlyInfoAndAboveReachTheConsoleOncePerWrite(LogLevel level, LogType? expected = null)
        {
            LogType[] expectedTypes = expected.HasValue ? new[] { expected.Value } : Array.Empty<LogType>();
            if (expected == LogType.Error)
            {
                LogAssert.Expect(LogType.Error, new Regex(Subject));
                LogAssert.Expect(LogType.Error, new Regex(Subject));
            }

            Logging.Record(level, 2u, Subject, "record");
            CollectionAssert.AreEqual(expectedTypes, console);

            console.Clear();
            Logging.Debug(level, 4u, Subject, "debug");
            CollectionAssert.AreEqual(expectedTypes, console);
        }

        [Test]
        public void TheAttachedReceiverAloneGetsEachEntryUnchangedUntilDetached()
        {
            Logging.AttachReceiver(receiver);
            (string, string)[] fields = { ("name", "one"), ("name", "two") };
            Task.Run(() => Logging.Record(LogLevel.Trace, 1u << 31, Subject, "record", fields)).GetAwaiter().GetResult();
            Logging.Debug(LogLevel.Warning, 2u, Subject, "debug", ("key", "value"));

            Assert.IsEmpty(console);
            Assert.AreEqual(2, receiver.entries.Count);
            Assert.AreEqual(LogKind.Record, receiver.entries[0].Kind);
            Assert.AreEqual(LogLevel.Trace, receiver.entries[0].Level);
            Assert.AreEqual(1u << 31, receiver.entries[0].Category);
            Assert.AreEqual(Subject, receiver.entries[0].Subject);
            Assert.AreEqual("record", receiver.entries[0].Content);
            CollectionAssert.AreEqual(new[] { ("name", "one"), ("name", "two") }, receiver.entries[0].Fields);
            Assert.AreEqual(LogKind.Debug, receiver.entries[1].Kind);
            Assert.AreEqual(LogLevel.Warning, receiver.entries[1].Level);
            Assert.AreEqual(2u, receiver.entries[1].Category);
            Assert.AreEqual(Subject, receiver.entries[1].Subject);
            Assert.AreEqual("debug", receiver.entries[1].Content);
            CollectionAssert.AreEqual(new[] { ("key", "value") }, receiver.entries[1].Fields);

            Logging.DetachReceiver(receiver);
            Logging.Record(LogLevel.Info, 2u, Subject, "after detach");
            Assert.AreEqual(2, receiver.entries.Count);
            CollectionAssert.AreEqual(new[] { LogType.Log }, console);
        }

        [TestCase(null, "content", "key", "value")]
        [TestCase(Subject, null, "key", "value")]
        [TestCase(Subject, "content", null, "value")]
        [TestCase(Subject, "content", "key", null)]
        public void NullTextIsDeliveredAsEmptyWithoutChangingOtherText(string subject, string content, string key, string value)
        {
            Logging.AttachReceiver(receiver);
            Logging.Record(LogLevel.Info, 2u, subject, content, (key, value));

            Assert.AreEqual(1, receiver.entries.Count);
            Assert.AreEqual(subject ?? "", receiver.entries[0].Subject);
            Assert.AreEqual(content ?? "", receiver.entries[0].Content);
            CollectionAssert.AreEqual(new[] { (key ?? "", value ?? "") }, receiver.entries[0].Fields);
        }

        [Test]
        public void ANullFieldListIsDeliveredAsAnEmptyList()
        {
            Logging.AttachReceiver(receiver);
            Logging.Debug(LogLevel.Info, 2u, Subject, "no fields", null);

            Assert.AreEqual(1, receiver.entries.Count);
            Assert.IsEmpty(receiver.entries[0].Fields);
        }

        [TestCase(0u, LogLevel.Info, 1u, LogLevel.Info)]
        [TestCase(3u, LogLevel.Info, 1u, LogLevel.Info)]
        [TestCase(2u, (LogLevel)(-1), 2u, LogLevel.Error)]
        [TestCase(2u, (LogLevel)99, 2u, LogLevel.Error)]
        public void InvalidCategoriesUseHypnosAndUndefinedLevelsUseError(uint category, LogLevel level,
            uint expectedCategory, LogLevel expectedLevel)
        {
            Logging.AttachReceiver(receiver);
            Logging.Record(level, category, Subject, "record");

            Assert.AreEqual(1, receiver.entries.Count);
            Assert.AreEqual(expectedCategory, receiver.entries[0].Category);
            Assert.AreEqual(expectedLevel, receiver.entries[0].Level);
        }

        [Test]
        public void ASecondAttachmentAndUnrelatedDetachLeaveTheFirstReceiverInPlace()
        {
            Logging.AttachReceiver(receiver);
            Assert.Throws<InvalidOperationException>(() => Logging.AttachReceiver(other));
            Logging.DetachReceiver(other);
            Logging.Debug(LogLevel.Verbose, 8u, Subject, "still attached");

            Assert.AreEqual(1, receiver.entries.Count);
            Assert.IsEmpty(other.entries);
        }

        [Test]
        public void ConsoleFailureDoesNotInterruptTheCaller()
        {
            FailingHandler handler = new FailingHandler();
            ILogHandler original = Debug.unityLogger.logHandler;
            try
            {
                Debug.unityLogger.logHandler = handler;
                Logging.Debug(LogLevel.Warning, 4u, Subject, "warning");
            }
            finally
            {
                Debug.unityLogger.logHandler = original;
            }
            Assert.AreEqual(1, handler.attempts);
        }

        [Test]
        public void ReceiverFailurePreservesCallerFieldsAndFallsBackToTheConsole()
        {
            receiver.shouldFail = true;
            Logging.AttachReceiver(receiver);
            (string, string)[] fields = { ("stage", "loading") };

            Logging.Record(LogLevel.Info, 2u, Subject, "record", fields);
            Task.Run(() => Logging.Debug(LogLevel.Trace, 2u, Subject, "debug")).GetAwaiter().GetResult();

            Assert.AreEqual(2, receiver.entries.Count);
            CollectionAssert.AreEqual(new[] { ("stage", "loading") }, fields);
            CollectionAssert.AreEqual(new[] { LogType.Log }, console);
        }

        [Test]
        public void ReportingAnExceptionRecordsItsTypeMessageStackAndInnerException()
        {
            Logging.AttachReceiver(receiver);
            try
            {
                throw new InvalidOperationException("outer failure", new ArgumentException("inner failure"));
            }
            catch (InvalidOperationException error)
            {
                Logging.ReportException(4u, error);
            }

            Assert.AreEqual(1, receiver.entries.Count);
            Assert.AreEqual(LogKind.Record, receiver.entries[0].Kind);
            Assert.AreEqual(LogLevel.Error, receiver.entries[0].Level);
            Assert.AreEqual(4u, receiver.entries[0].Category);
            string content = receiver.entries[0].Content;
            StringAssert.Contains(nameof(InvalidOperationException), content);
            StringAssert.Contains("outer failure", content);
            StringAssert.Contains(nameof(ReportingAnExceptionRecordsItsTypeMessageStackAndInnerException), content);
            StringAssert.Contains(nameof(ArgumentException), content);
            StringAssert.Contains("inner failure", content);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MissingOrUnprintableExceptionsStillProduceOneExplanatoryErrorRecord(bool isMissing)
        {
            Logging.AttachReceiver(receiver);
            Logging.ReportException(2u, isMissing ? null : new UnprintableException());

            Assert.AreEqual(1, receiver.entries.Count);
            Assert.AreEqual(LogKind.Record, receiver.entries[0].Kind);
            Assert.AreEqual(LogLevel.Error, receiver.entries[0].Level);
            Assert.IsFalse(string.IsNullOrWhiteSpace(receiver.entries[0].Content));
        }
    }
}
