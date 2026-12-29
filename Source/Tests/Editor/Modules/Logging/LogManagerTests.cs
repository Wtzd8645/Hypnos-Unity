using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Blanketmen.Hypnos.LogManagement;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.LogManagement
{
    [Category("Behavior")]
    public class LogManagerTests
    {
        private const string Subject = nameof(LogManagerTests);
        private const long FileLimit = 160 * 1024;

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

        private readonly List<(LogType Type, string Message)> console = new List<(LogType, string)>();
        private string directory;
        private LogConfig config;
        private LogManager manager;

        [SetUp]
        public void SetUp()
        {
            console.Clear();
            directory = Directory.CreateDirectory(Path.Combine("Temp", Guid.NewGuid().ToString("N"))).FullName;
            config = new LogConfig
            {
                DirectoryPath = directory,
                MaxFileBytes = FileLimit,
                MaxTotalBytes = 4 * FileLimit,
                MinimumLevel = LogLevel.Trace,
                CategoryFilter = 2,
                IsDiagnosticMode = false
            };
            Application.logMessageReceived += OnLog;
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
                Application.logMessageReceived -= OnLog;
                Directory.Delete(directory, true);
            }
        }

        [TestCase(nameof(LogConfig.DirectoryPath))]
        [TestCase(nameof(LogConfig.MaxFileBytes))]
        [TestCase(nameof(LogConfig.MaxTotalBytes))]
        [TestCase(nameof(LogConfig.MinimumLevel))]
        [TestCase(nameof(LogConfig.UnityCategory))]
        public void InvalidSettingsLeaveNoReceiverOrFileBehind(string setting)
        {
            LogConfig invalid = new LogConfig { DirectoryPath = directory };
            switch (setting)
            {
                case nameof(LogConfig.DirectoryPath): invalid.DirectoryPath = ""; break;
                case nameof(LogConfig.MaxFileBytes): invalid.MaxFileBytes = 1; break;
                case nameof(LogConfig.MaxTotalBytes): invalid.MaxTotalBytes = invalid.MaxFileBytes - 1; break;
                case nameof(LogConfig.MinimumLevel): invalid.MinimumLevel = (LogLevel)99; break;
                case nameof(LogConfig.UnityCategory): invalid.UnityCategory = 3; break;
            }

            Assert.Catch<ArgumentException>(() => manager = new LogManager(invalid));
            Assert.IsEmpty(Directory.GetFiles(directory));
            manager = new LogManager(config);
            Logging.Record(LogLevel.Info, 2, Subject, "accepted");
            manager.Dispose();
            string file = Directory.GetFiles(directory).Single();
            using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            CollectionAssert.Contains(ReadContents(file), "accepted");
        }

        [Test]
        public void ASecondManagerCannotDisruptTheCurrentRun()
        {
            manager = new LogManager(config);
            Assert.Throws<InvalidOperationException>(() =>
            {
                using (new LogManager(config)) { }
            });
            Logging.Record(LogLevel.Trace, 2, Subject, "still active");
            manager.Dispose();
            CollectionAssert.AreEqual(new[] { "still active" },
                ReadContents(Directory.GetFiles(directory).Single()));
        }

        [Test]
        public void DetachingTheActiveManagerDoesNotAllowASecondManager()
        {
            manager = new LogManager(config);
            string file = Directory.GetFiles(directory).Single();
            Logging.DetachReceiver(manager);

            Assert.Throws<InvalidOperationException>(() =>
            {
                using (new LogManager(config)) { }
            });
            CollectionAssert.AreEqual(new[] { file }, Directory.GetFiles(directory));

            Logging.AttachReceiver(manager);
            Logging.Record(LogLevel.Warning, 2, Subject, "after reattachment");
            CollectionAssert.Contains(ReadContents(file), "after reattachment");
        }

        [Test]
        public void RepeatedDisposalAndImmediateRestartPreserveEachRunInItsOwnFile()
        {
            for (int i = 0; i < 3; i++)
            {
                manager = new LogManager(config);
                Logging.Record(LogLevel.Info, 2, Subject, i.ToString());
                manager.Dispose();
                manager.Dispose();
                Logging.Record(LogLevel.Info, 2, Subject, "after disposal");
            }

            string[] files = Directory.GetFiles(directory).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            Assert.AreEqual(3, files.Length);
            for (int i = 0; i < files.Length; i++)
            {
                CollectionAssert.AreEqual(new[] { i.ToString() }, ReadContents(files[i]));
            }
        }

        private void OnLog(string message, string stackTrace, LogType type) => console.Add((type, message));

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyMatchingEntriesAndErrorsPassQueriesAndAreDisplayedAndDebugRequiresDiagnosticModeForSaving(bool isDiagnostic)
        {
            config.MinimumLevel = LogLevel.Info;
            config.IsDiagnosticMode = isDiagnostic;
            manager = new LogManager(config);
            ILogReceiver receiver = manager;
            List<string> saved = new List<string>();
            foreach (LogLevel level in Enum.GetValues(typeof(LogLevel)))
            {
                foreach (uint category in new uint[] { 2, 4 })
                {
                    bool isVisible = level == LogLevel.Error || (level >= LogLevel.Info && category == 2);
                    if (level == LogLevel.Error)
                    {
                        LogAssert.Expect(LogType.Error, new Regex(Subject));
                        LogAssert.Expect(LogType.Error, new Regex(Subject));
                    }

                    console.Clear();
                    string id = $"{level}-{category}";
                    Assert.AreEqual(isVisible, receiver.IsEnabled(level, category), id);
                    Assert.AreEqual(isVisible, Logging.When(level, category).HasValue, id);
                    Logging.Record(level, category, Subject, "record-" + id);
                    Logging.Debug(level, category, Subject, "debug-" + id);

                    Assert.AreEqual(isVisible ? 2 : 0, console.Count, id);
                    if (isVisible)
                    {
                        LogType type = level == LogLevel.Error ? LogType.Error :
                            level == LogLevel.Warning ? LogType.Warning : LogType.Log;
                        CollectionAssert.AreEqual(new[] { type, type }, console.Select(entry => entry.Type));
                        StringAssert.Contains("record-" + id, console[0].Message);
                        StringAssert.Contains("debug-" + id, console[1].Message);
                        saved.Add("record-" + id);
                        if (isDiagnostic)
                        {
                            saved.Add("debug-" + id);
                        }
                    }
                }
            }
            manager.Dispose();
            CollectionAssert.AreEqual(saved, ReadContents(Directory.GetFiles(directory).Single()));
        }

        [Test]
        public void SettingsTakeEffectImmediatelyAndDiagnosticModeDoesNotChangeEitherFilter()
        {
            manager = new LogManager(config);
            config.CategoryFilter = 0;
            config.MinimumLevel = LogLevel.Error;
            config.IsDiagnosticMode = true;
            Logging.Record(LogLevel.Trace, 2, Subject, "first");
            Logging.Debug(LogLevel.Trace, 2, Subject, "debug off");
            manager.MinimumLevel = LogLevel.Warning;
            Assert.Throws<ArgumentOutOfRangeException>(() => manager.MinimumLevel = (LogLevel)99);
            Assert.AreEqual(LogLevel.Warning, manager.MinimumLevel);
            Logging.Record(LogLevel.Info, 2, Subject, "low");
            Logging.Record(LogLevel.Warning, 2, Subject, "second");
            manager.CategoryFilter = 4;
            Logging.Record(LogLevel.Warning, 2, Subject, "excluded");
            manager.IsDiagnosticMode = true;
            Logging.Debug(LogLevel.Info, 4, Subject, "still low");
            Logging.Debug(LogLevel.Warning, 2, Subject, "still excluded");
            Logging.Debug(LogLevel.Warning, 4, Subject, "third");
            manager.IsDiagnosticMode = false;
            Logging.Debug(LogLevel.Warning, 4, Subject, "off again");
            Logging.Record(LogLevel.Warning, 4, Subject, "fourth");

            string[] visible = { "first", "debug off", "second", "third", "off again", "fourth" };
            Assert.AreEqual(visible.Length, console.Count);
            for (int i = 0; i < visible.Length; i++)
            {
                StringAssert.Contains(visible[i], console[i].Message);
            }
            string[][] entries = ReadEntries(Directory.GetFiles(directory).Single());
            CollectionAssert.AreEqual(new[] { "first", "second", "third", "fourth" },
                entries.Where(entry => entry[2] == Subject).Select(entry => entry[3]));
        }

        [Test]
        public void TheStrictestFiltersAcceptOnlyErrorQueries()
        {
            config.MinimumLevel = LogLevel.Error;
            config.CategoryFilter = 0;
            manager = new LogManager(config);
            ILogReceiver receiver = manager;

            // Logging accepts Error without asking the receiver, so the manager is also asked directly.
            Assert.IsTrue(receiver.IsEnabled(LogLevel.Error, 2));
            Assert.IsNotNull(Logging.When(LogLevel.Error, 2));
            Assert.IsNull(Logging.When(LogLevel.Warning, 2));
        }

        [Test]
        public void QueriesFollowFilterChangesImmediately()
        {
            manager = new LogManager(config);
            Assert.IsNotNull(Logging.When(LogLevel.Trace, 2));

            manager.MinimumLevel = LogLevel.Warning;
            Assert.IsNull(Logging.When(LogLevel.Info, 2));
            Assert.IsNotNull(Logging.When(LogLevel.Warning, 2));

            manager.CategoryFilter = 4;
            Assert.IsNull(Logging.When(LogLevel.Warning, 2));
            Assert.IsNotNull(Logging.When(LogLevel.Warning, 4));

            manager.MinimumLevel = LogLevel.Trace;
            Assert.IsNotNull(Logging.When(LogLevel.Trace, 4));
        }

        [Test]
        public void ARetainedQueryResultIsFilteredByTheMinimumLevelAtTheTimeOfWriting()
        {
            manager = new LogManager(config);
            LogGate? gate = Logging.When(LogLevel.Trace, 2);
            Assert.IsNotNull(gate);
            manager.MinimumLevel = LogLevel.Warning;
            console.Clear();

            gate?.Record(Subject, "record");

            Assert.IsEmpty(console);
            manager.Dispose();
            Assert.IsEmpty(ReadContents(Directory.GetFiles(directory).Single()));
        }

        [Test]
        public void WarningsAndErrorsAreReadableBeforeTheNextWriteAndEveryLevelIsIdentifiable()
        {
            manager = new LogManager(config);
            string path = Directory.GetFiles(directory).Single();
            foreach (LogLevel level in Enum.GetValues(typeof(LogLevel)))
            {
                if (level == LogLevel.Error)
                {
                    LogAssert.Expect(LogType.Error, new Regex(Subject));
                }
                Logging.Record(level, 2, Subject, level.ToString());
                if (level >= LogLevel.Warning)
                {
                    CollectionAssert.AreEqual(new[] { level.ToString(), Subject, level.ToString() },
                        ReadEntries(path).Last().Skip(1));
                }
            }
            manager.Dispose();
            CollectionAssert.AreEqual(Enum.GetNames(typeof(LogLevel)),
                ReadEntries(path).Where(entry => entry[2] == Subject).Select(entry => entry[1]));
        }

        [Test]
        public void DelimitersForgedLinesAndInvalidSurrogatesCannotChangeTheEntryOrItsFields()
        {
            const string Text = "文🌱\t\\n\r\n2025-01-01T00:00:00Z\tError\tfake\tdata\tkey\tvalue\\!\ud800!";
            string expected = Text.Replace('\ud800', '\ufffd');
            manager = new LogManager(config);
            Logging.Record(LogLevel.Warning, 2, Text, Text, (Text, "first"), (Text, Text), ("", ""));

            CollectionAssert.AreEqual(new[] { "Warning", expected, expected, expected, "first", expected, expected, "", "" },
                ReadWrittenEntries(Directory.GetFiles(directory).Single()).Single().Skip(1));
        }

        [Test]
        public void ConcurrentWritesKeepAllFieldsTogetherAndPreserveEachThreadsOrder()
        {
            manager = new LogManager(config);
            using ManualResetEventSlim start = new ManualResetEventSlim();
            Task[] tasks = Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
            {
                start.Wait();
                for (int i = 0; i < 48; i++)
                {
                    Logging.Record(LogLevel.Trace, 2, worker.ToString(), i.ToString(), ("id", $"{worker}-{i}"));
                }
            })).ToArray();
            start.Set();
            Task.WaitAll(tasks);
            manager.Dispose();

            string[][] rows = ReadWrittenEntries(Directory.GetFiles(directory).Single());
            Assert.AreEqual(4 * 48, rows.Length);
            for (int worker = 0; worker < 4; worker++)
            {
                string[][] entries = rows.Where(row => row[2] == worker.ToString()).ToArray();
                Assert.AreEqual(48, entries.Length);
                for (int i = 0; i < entries.Length; i++)
                {
                    CollectionAssert.AreEqual(new[] { "Trace", worker.ToString(), i.ToString(), "id", $"{worker}-{i}" },
                        entries[i].Skip(1));
                }
            }
        }

        [Test]
        public void DisposalDuringAWriteReleasesTheFileAndFurtherWritesOnlyReachTheConsole()
        {
            manager = new LogManager(config);
            ILogReceiver receiver = manager;
            using ManualResetEventSlim entered = new ManualResetEventSlim();
            using ManualResetEventSlim resume = new ManualResetEventSlim();
            bool didTimeOut = false;
            void OnWriting(string message, string stack, LogType type)
            {
                if (message.Contains("in progress"))
                {
                    entered.Set();
                    if (!resume.Wait(TimeSpan.FromSeconds(10)))
                    {
                        didTimeOut = true;
                    }
                }
            }

            Application.logMessageReceivedThreaded += OnWriting;
            Task task = Task.Run(() => Logging.Record(LogLevel.Trace, 2, Subject, "in progress"));
            try
            {
                Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(5)));
                manager.Dispose();
                using (File.Open(Directory.GetFiles(directory).Single(), FileMode.Open, FileAccess.Read, FileShare.None)) { }
            }
            finally
            {
                resume.Set();
                Application.logMessageReceivedThreaded -= OnWriting;
                task.GetAwaiter().GetResult();
            }
            Assert.IsFalse(didTimeOut, "Disposal waited for a Console subscriber.");
            Logging.Record(LogLevel.Info, 2, Subject, "after");
            StringAssert.Contains("after", console.Last().Message);

            // A writer can have read the receiver before it was detached.
            string path = Directory.GetFiles(directory).Single();
            byte[] saved = File.ReadAllBytes(path);
            console.Clear();
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                receiver.Receive(new LogEntry(LogKind.Record, LogLevel.Trace, 2, Subject, "late delivery"));
            }
            CollectionAssert.AreEqual(new[] { LogType.Log }, console.Select(entry => entry.Type));
            StringAssert.Contains("late delivery", console[0].Message);
            Assert.AreEqual(path, Directory.GetFiles(directory).Single());
            CollectionAssert.AreEqual(saved, File.ReadAllBytes(path));
            CollectionAssert.AreEqual(new[] { "in progress" },
                ReadContents(Directory.GetFiles(directory).Single()));
        }

        [Test]
        public void AnUnhandledBackgroundThreadExceptionIsSavedAsAnErrorWithItsMessage()
        {
            const string Message = "Unhandled background failure";
            manager = new LogManager(config);
            Thread thread = new Thread(() => throw new InvalidOperationException(Message)) { IsBackground = true };
            bool wasIgnoring = LogAssert.ignoreFailingMessages;
            try
            {
                LogAssert.ignoreFailingMessages = true;
                thread.Start();
                Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(5)));
            }
            finally
            {
                LogAssert.ignoreFailingMessages = wasIgnoring;
            }

            string[][] entries = ReadEntries(Directory.GetFiles(directory).Single());
            Assert.IsTrue(entries.Any(entry => entry[1] == "Error" && entry[3].Contains(Message)));
        }

        [Test]
        public void ErrorsOutputByUnityAreSavedOutsideDiagnosticMode()
        {
            const string Error = "Unity error";
            const string Assertion = "Unity assertion";
            const string Failure = "Unity exception";
            LogAssert.Expect(LogType.Error, Error);
            LogAssert.Expect(LogType.Assert, Assertion);
            LogAssert.Expect(LogType.Exception, new Regex(Failure));
            manager = new LogManager(config);
            Debug.LogError(Error);
            Debug.LogAssertion(Assertion);
            Debug.LogException(new InvalidOperationException(Failure));

            string[][] entries = ReadEntries(Directory.GetFiles(directory).Single());
            foreach (string message in new[] { Error, Assertion, Failure })
            {
                Assert.AreEqual(1, entries.Count(entry => entry[1] == "Error" && entry[3].Contains(message)), message);
            }
        }

        [Test]
        public void RotationAndDisposalKeepPreviouslySavedEntriesAndRepeatTheRunHeader()
        {
            manager = new LogManager(config);
            string payload = new string('x', 48000);
            string[] expected = Enumerable.Range(0, 8).Select(i => i + payload).ToArray();
            foreach (string content in expected)
            {
                Logging.Record(LogLevel.Info, 2, Subject, content);
            }
            manager.Dispose();

            string[] files = Directory.GetFiles(directory).OrderBy(path => path, StringComparer.Ordinal).ToArray();
            Assert.Greater(files.Length, 1);
            Assert.AreEqual(1, files.Select(path => File.ReadLines(path).First()).Distinct().Count());
            CollectionAssert.AreEqual(expected, files.SelectMany(ReadContents));
        }

        [Test]
        public void CapacityRemovesOldestFilesFirstAndLeavesSimilarNamesUntouched()
        {
            string[] others = { "log_20010229_040506_0000000000.log", "log_20010101_250000_0000000000.log",
                "log_20010101_000000_0000000000.log.bak", "log_20010101_000000_01.log",
                "Log_20010101_000000_0000000000.log", "log_20010101_000000_000000000x.log" };
            foreach (string name in others)
            {
                File.WriteAllText(Path.Combine(directory, name), new string('a', 50000));
            }
            config.MaxTotalBytes = 2 * FileLimit;
            manager = new LogManager(config);
            string payload = new string('z', 48000);
            for (int i = 0; i < 15; i++)
            {
                Logging.Record(LogLevel.Warning, 2, Subject, i + payload);
                string[] files = Directory.GetFiles(directory).Where(path => !others.Contains(Path.GetFileName(path)))
                    .OrderBy(path => path, StringComparer.Ordinal).ToArray();
                Assert.LessOrEqual(files.Sum(path => new FileInfo(path).Length), config.MaxTotalBytes);
                Assert.AreEqual(Math.Min(2, 1 + i / 3), files.Length);
                int first = Math.Max(0, (i / 3 - 1) * 3);
                CollectionAssert.AreEqual(Enumerable.Range(first, i - first + 1).Select(n => n + payload),
                    files.SelectMany(ReadEntries).Where(row => row[2] == Subject).Select(row => row[3]));
            }
            foreach (string name in others)
            {
                Assert.AreEqual(new string('a', 50000), File.ReadAllText(Path.Combine(directory, name)));
            }
        }

        [Test]
        public void SpaceIsReservedUsingActualLengthsAndTheOldestDeletableFile()
        {
            string[] files = new[] { 0, 1, 2 }.Select(i => Path.Combine(directory, $"log_20010101_000000_{i:D10}.log")).ToArray();
            foreach (string path in files.Reverse())
            {
                File.WriteAllBytes(path, new byte[1024]);
            }
            config.MaxTotalBytes = FileLimit + 2048;
            using FileStream other = File.Open(files[0], FileMode.Open, FileAccess.Write, FileShare.Read);
            manager = new LogManager(config);
            Logging.Record(LogLevel.Warning, 2, Subject, "saved");
#if UNITY_EDITOR_WIN
            Assert.IsTrue(File.Exists(files[0]));
            Assert.IsFalse(File.Exists(files[1]));
            Assert.IsTrue(File.Exists(files[2]));
            Assert.Throws<IOException>(() => File.Delete(Directory.GetFiles(directory).Except(files).Single()));
#endif
            CollectionAssert.Contains(ReadContents(Directory.GetFiles(directory).Except(files).Single()), "saved");
        }

        [Test]
        public void UnusableDirectoryIsReportedOnceAndLogsStillReachTheConsole()
        {
            config.DirectoryPath = Path.Combine(directory, "blocked");
            File.WriteAllText(config.DirectoryPath, "original");
            LogAssert.Expect(LogType.Error, new Regex(".+"));
            manager = new LogManager(config);
            Logging.Record(LogLevel.Info, 2, Subject, "one");
            Logging.Record(LogLevel.Warning, 2, Subject, "two");
            manager.Dispose();

            CollectionAssert.AreEqual(new[] { LogType.Error, LogType.Log, LogType.Warning }, console.Select(log => log.Type));
            StringAssert.Contains("blocked", console[0].Message);
            StringAssert.Contains("one", console[1].Message);
            StringAssert.Contains("two", console[2].Message);
            Assert.AreEqual("original", File.ReadAllText(config.DirectoryPath));
        }

#if UNITY_EDITOR_WIN
        [Test]
        public void FailedWritePreservesSavedBytesReportsOnceAndKeepsTheConsoleAfterUnlock()
        {
            manager = new LogManager(config);
            Logging.Record(LogLevel.Warning, 2, Subject, "before");
            string path = Directory.GetFiles(directory).Single();
            string[] before = ReadContents(path);
            CollectionAssert.Contains(before, "before");
            console.Clear();
            LogAssert.Expect(LogType.Error, new Regex(".+"));
            using (FileStream blocker = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                long offset = blocker.Length;
                blocker.Lock(offset, FileLimit);
                try
                {
                    Logging.Record(LogLevel.Warning, 2, Subject, "failed");
                    Logging.Record(LogLevel.Info, 2, Subject, "still blocked");
                }
                finally
                {
                    blocker.Unlock(offset, FileLimit);
                }
            }
            Logging.Record(LogLevel.Warning, 2, Subject, "after unlock");
            manager.Dispose();

            CollectionAssert.AreEqual(new[] { LogType.Warning, LogType.Error, LogType.Log, LogType.Warning },
                console.Select(log => log.Type));
            StringAssert.Contains("failed", console[0].Message);
            StringAssert.Contains("after unlock", console[3].Message);
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None)) { }
            CollectionAssert.AreEqual(before, ReadContents(path).Take(before.Length));
        }
#endif

        [Test]
        public void ThrowingConsoleHandlerCannotInterruptSaving()
        {
            manager = new LogManager(config);
            FailingHandler handler = new FailingHandler();
            ILogHandler original = Debug.unityLogger.logHandler;
            try
            {
                Debug.unityLogger.logHandler = handler;
                Logging.Record(LogLevel.Warning, 2, Subject, "first");
                Logging.Record(LogLevel.Warning, 2, Subject, "second");
            }
            finally
            {
                Debug.unityLogger.logHandler = original;
            }
            Assert.AreEqual(2, handler.attempts);
            CollectionAssert.AreEqual(new[] { "first", "second" },
                ReadContents(Directory.GetFiles(directory).Single()));
        }

        [Test]
        public void ErrorsPassEvenWithTheStrictestLevelAndNoCategories()
        {
            config.MinimumLevel = LogLevel.Error;
            config.CategoryFilter = 0;
            manager = new LogManager(config);
            LogAssert.Expect(LogType.Error, new Regex(Subject));
            Logging.Record(LogLevel.Error, 1u << 31, Subject, "urgent");
            Assert.AreEqual(LogType.Error, console.Single().Type);
            CollectionAssert.AreEqual(new[] { "urgent" },
                ReadContents(Directory.GetFiles(directory).Single()));
        }

        private static string[] ReadContents(string path) => ReadWrittenEntries(path).Select(entry => entry[3]).ToArray();

        // Leaves out the entries that the module writes about its own run.
        private static string[][] ReadWrittenEntries(string path) =>
            ReadEntries(path).Where(entry => entry[2] != nameof(LogManager)).ToArray();

        private static string[][] ReadEntries(string path)
        {
            using FileStream file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using MemoryStream bytes = new MemoryStream();
            file.CopyTo(bytes);
            string text = new UTF8Encoding(false, true).GetString(bytes.ToArray());
            StringAssert.EndsWith("\n", text);
            StringAssert.DoesNotContain("\r", text);
            string[][] rows = text.Substring(0, text.Length - 1).Split('\n')
                .Select(line => line.Split('\t').Select(Unescape).ToArray()).ToArray();
            string[] header = rows[0];
            Assert.AreEqual(7, header.Length);
            Assert.AreEqual("1", header[0]);
            CheckUtc(header[1]);
            Assert.AreEqual(Application.version, header[2]);
            Assert.AreEqual(SystemInfo.operatingSystem, header[3]);
            Assert.AreEqual(SystemInfo.processorType, header[4]);
            Assert.AreEqual(SystemInfo.systemMemorySize.ToString(CultureInfo.InvariantCulture), header[5]);
            Assert.AreEqual(SystemInfo.graphicsDeviceName, header[6]);
            foreach (string[] entry in rows.Skip(1))
            {
                Assert.GreaterOrEqual(entry.Length, 4);
                Assert.AreEqual(0, entry.Length % 2);
                CheckUtc(entry[0]);
                Assert.IsTrue(Enum.IsDefined(typeof(LogLevel), entry[1]));
            }
            return rows.Skip(1).ToArray();
        }

        private static void CheckUtc(string value)
        {
            DateTime time = DateTime.ParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            Assert.AreEqual(DateTimeKind.Utc, time.Kind);
        }

        private static string Unescape(string value)
        {
            StringBuilder result = new StringBuilder();
            for (int i = 0; i < value.Length; i++)
            {
                if (value[i] != '\\')
                {
                    result.Append(value[i]);
                    continue;
                }
                switch (value[++i])
                {
                    case '\\': result.Append('\\'); break;
                    case 'r': result.Append('\r'); break;
                    case 'n': result.Append('\n'); break;
                    case 't': result.Append('\t'); break;
                    default: Assert.Fail("Unknown escape in log"); break;
                }
            }
            return result.ToString();
        }
    }
}
