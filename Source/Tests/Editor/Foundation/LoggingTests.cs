using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;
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

        private static readonly object[] WriteArguments =
        {
            new object[] { Subject, "content", new[] { ("name", "one"), ("name", "two") } },
            new object[] { null, null, new (string, string)[] { (null, "value"), ("key", null) } },
            new object[] { Subject, "content", null }
        };

        private sealed class Receiver : ILogReceiver
        {
            public readonly List<(LogLevel Level, uint Category)> queries = new();
            public Func<LogLevel, uint, bool> answer = (level, category) => true;
            public readonly List<LogEntry> entries = new();
            public bool shouldFail;

            public bool IsEnabled(LogLevel level, uint category)
            {
                queries.Add((level, category));
                return answer(level, category);
            }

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

        [TestCase(LogLevel.Trace)]
        [TestCase(LogLevel.Verbose)]
        [TestCase(LogLevel.Info, LogType.Log)]
        [TestCase(LogLevel.Warning, LogType.Warning)]
        [TestCase(LogLevel.Error, LogType.Error)]
        public void WithoutAReceiverOnlyInfoAndAboveAreWrittenThroughAQuery(LogLevel level, LogType? expected = null)
        {
            LogType[] expectedTypes = expected.HasValue ? new[] { expected.Value } : Array.Empty<LogType>();
            if (expected == LogType.Error)
            {
                LogAssert.Expect(LogType.Error, new Regex(Subject));
                LogAssert.Expect(LogType.Error, new Regex(Subject));
            }
            int composedCount = 0;
            string Compose(string content)
            {
                composedCount++;
                return content;
            }

            Logging.When(level, 2u)?.Record(Subject, Compose("record"));
            CollectionAssert.AreEqual(expectedTypes, console);

            console.Clear();
            Logging.When(level, 4u)?.Debug(Subject, Compose("debug"));
            CollectionAssert.AreEqual(expectedTypes, console);
            Assert.AreEqual(expected.HasValue ? 2 : 0, composedCount);
        }

        [Test]
        public void TheAttachedReceiverDecidesWhichQueriesAreAcceptedWithoutGettingAnEntry()
        {
            receiver.answer = (level, category) => level == LogLevel.Trace && category == 4u;
            Logging.AttachReceiver(receiver);

            Assert.IsNotNull(Logging.When(LogLevel.Trace, 4u));
            Assert.IsNull(Logging.When(LogLevel.Trace, 2u));
            Assert.IsNull(Logging.When(LogLevel.Warning, 4u));

            CollectionAssert.AreEqual(new[] { (LogLevel.Trace, 4u), (LogLevel.Trace, 2u), (LogLevel.Warning, 4u) },
                receiver.queries);
            Assert.IsEmpty(receiver.entries);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void QueriesFromAnotherThreadGetTheReceiversAnswer()
        {
            // Without a receiver, both answers would be the opposite.
            receiver.answer = (level, category) => level == LogLevel.Trace;
            Logging.AttachReceiver(receiver);
            LogGate? trace = null;
            LogGate? info = null;

            Thread thread = new Thread(() =>
            {
                trace = Logging.When(LogLevel.Trace, 2u);
                info = Logging.When(LogLevel.Info, 2u);
            });
            thread.Start();
            thread.Join();

            Assert.IsNotNull(trace);
            Assert.IsNull(info);
        }

        [Test]
        public void ErrorQueriesAreAlwaysAcceptedWithoutAskingTheReceiver()
        {
            receiver.answer = (level, category) => false;
            Logging.AttachReceiver(receiver);

            Assert.IsNotNull(Logging.When(LogLevel.Error, 2u));
            Assert.IsEmpty(receiver.queries);
        }

        [TestCase(LogLevel.Trace - 1)]
        [TestCase(LogLevel.Error + 1)]
        public void QueriesWithAnUndefinedLevelAreHandledAsError(LogLevel level)
        {
            Logging.AttachReceiver(receiver);
            Logging.When(level, 2u)?.Record(Subject, "record");

            Assert.IsEmpty(receiver.queries);
            Assert.AreEqual(1, receiver.entries.Count);
            Assert.AreEqual(LogLevel.Error, receiver.entries[0].Level);
        }

        [TestCase(0u)]
        [TestCase(3u)]
        public void QueriesWithAnInvalidCategoryAreHandledAsHypnos(uint category)
        {
            Logging.AttachReceiver(receiver);
            Logging.When(LogLevel.Trace, category)?.Record(Subject, "record");

            CollectionAssert.AreEqual(new[] { (LogLevel.Trace, Logging.HypnosCategory) }, receiver.queries);
            Assert.AreEqual(1, receiver.entries.Count);
            Assert.AreEqual(Logging.HypnosCategory, receiver.entries[0].Category);
        }

        [Test]
        public void ReceiverFailureDuringAQueryIsSilentAndHandledAsIfNoReceiverWereAttached()
        {
            receiver.answer = (level, category) => throw new InvalidOperationException();
            Logging.AttachReceiver(receiver);

            Assert.IsNull(Logging.When(LogLevel.Trace, 2u));
            Assert.IsNotNull(Logging.When(LogLevel.Info, 2u));
            Assert.AreEqual(2, receiver.queries.Count);
            LogAssert.NoUnexpectedReceived();
        }

        [TestCaseSource(nameof(WriteArguments))]
        public void WritingThroughAQueryDeliversTheSameEntryAsWritingDirectly(string subject, string content,
            (string, string)[] fields)
        {
            Logging.AttachReceiver(receiver);
            Logging.Record(LogLevel.Verbose, 4u, subject, content, fields);
            Logging.Debug(LogLevel.Verbose, 4u, subject, content, fields);
            Logging.When(LogLevel.Verbose, 4u)?.Record(subject, content, fields);
            Logging.When(LogLevel.Verbose, 4u)?.Debug(subject, content, fields);

            Assert.AreEqual(4, receiver.entries.Count);
            for (int i = 0; i < 2; i++)
            {
                LogEntry direct = receiver.entries[i];
                LogEntry queried = receiver.entries[i + 2];
                Assert.AreEqual(direct.Kind, queried.Kind);
                Assert.AreEqual(direct.Level, queried.Level);
                Assert.AreEqual(direct.Category, queried.Category);
                Assert.AreEqual(direct.Subject, queried.Subject);
                Assert.AreEqual(direct.Content, queried.Content);
                CollectionAssert.AreEqual(direct.Fields, queried.Fields);
            }
        }

        [Test]
        public void ReceiverFailureDuringAWriteThroughAQueryFallsBackToTheConsole()
        {
            receiver.shouldFail = true;
            Logging.AttachReceiver(receiver);
            LogAssert.Expect(LogType.Log, new Regex($"{Subject}: record"));

            Logging.When(LogLevel.Info, 2u)?.Record(Subject, "record");
            Logging.When(LogLevel.Trace, 2u)?.Debug(Subject, "debug");

            Assert.AreEqual(2, receiver.entries.Count);
            CollectionAssert.AreEqual(new[] { LogType.Log }, console);
        }

        [Test]
        public void ARetainedQueryResultKeepsWritingWithoutAskingTheReceiverAgain()
        {
            Logging.AttachReceiver(receiver);
            LogGate? gate = Logging.When(LogLevel.Trace, 2u);
            receiver.answer = (level, category) => false;
            receiver.queries.Clear();

            gate?.Record(Subject, "first");
            gate?.Debug(Subject, "second");

            Assert.AreEqual(2, receiver.entries.Count);
            Assert.IsEmpty(receiver.queries);
        }

        [Test]
        public void ANewQueryFollowsTheReceiversCurrentAnswer()
        {
            receiver.answer = (level, category) => false;
            Logging.AttachReceiver(receiver);
            Assert.IsNull(Logging.When(LogLevel.Trace, 2u));

            receiver.answer = (level, category) => true;
            Assert.IsNotNull(Logging.When(LogLevel.Trace, 2u));
        }

        [Test]
        public void DirectWritesReachTheReceiverWithoutAskingIt()
        {
            receiver.answer = (level, category) => false;
            Logging.AttachReceiver(receiver);

            Logging.Record(LogLevel.Trace, 2u, Subject, "record");
            Logging.Debug(LogLevel.Trace, 2u, Subject, "debug");
            Logging.ReportException(2u, new InvalidOperationException());

            Assert.AreEqual(3, receiver.entries.Count);
            Assert.IsEmpty(receiver.queries);
        }
    }
}
