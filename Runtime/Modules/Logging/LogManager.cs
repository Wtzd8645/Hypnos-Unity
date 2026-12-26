using System;
using System.Threading;
using UnityEngine;

namespace Blanketmen.Hypnos.LogManagement
{
    public sealed class LogManager : ILogReceiver, IDisposable
    {
        [ThreadStatic] private static bool isOwnOutputPending;

        internal static LogManager Active { get; private set; }

        private static void ValidateLevel(LogLevel level)
        {
            if (level < LogLevel.Trace || level > LogLevel.Error)
            {
                throw new ArgumentOutOfRangeException(nameof(MinimumLevel));
            }
        }

        private static void Print(LogEntry entry)
        {
            // Unity may alter the text. Its synchronous callback identifies this output even then.
            bool wasPending = isOwnOutputPending;
            isOwnOutputPending = true;
            Logging.Print(entry);
            isOwnOutputPending = wasPending;
        }

        private readonly object gate = new object();
        private readonly uint unityCategory;
        private LogFileWriter writer;
        private Exception pendingSavingFailure;
        private bool isDisposed;
        private LogLevel minimumLevel;
        private uint categoryFilter;
        private bool isDiagnosticMode;

        public LogLevel MinimumLevel
        {
            get => minimumLevel;
            set
            {
                lock (gate)
                {
                    if (isDisposed)
                    {
                        return;
                    }
                    ValidateLevel(value);
                    minimumLevel = value;
                }
            }
        }

        public uint CategoryFilter
        {
            get => categoryFilter;
            set
            {
                lock (gate)
                {
                    if (!isDisposed)
                    {
                        categoryFilter = value;
                    }
                }
            }
        }

        public bool IsDiagnosticMode
        {
            get => isDiagnosticMode;
            set
            {
                LogEntry entry;
                lock (gate)
                {
                    if (isDisposed || isDiagnosticMode == value)
                    {
                        return;
                    }
                    isDiagnosticMode = value;
                    entry = SaveEvent(value ? "Diagnostic mode enabled" : "Diagnostic mode disabled");
                }
                PrintEvent(entry);
            }
        }

        public LogManager(LogOptions options = null)
        {
            options ??= new LogOptions();
            if (string.IsNullOrWhiteSpace(options.DirectoryPath))
            {
                throw new ArgumentException("A log directory is required.", nameof(options.DirectoryPath));
            }
            if (options.MaxFileBytes < 128 * 1024)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxFileBytes));
            }
            if (options.MaxTotalBytes < options.MaxFileBytes)
            {
                throw new ArgumentOutOfRangeException(nameof(options.MaxTotalBytes));
            }
            ValidateLevel(options.MinimumLevel);
            try
            {
                Logging.ValidateCategory(options.UnityCategory);
            }
            catch (ArgumentOutOfRangeException)
            {
                throw new ArgumentOutOfRangeException(nameof(options.UnityCategory), options.UnityCategory,
                    "A category must have exactly one bit set.");
            }

            unityCategory = options.UnityCategory;
            minimumLevel = options.MinimumLevel;
            categoryFilter = options.CategoryFilter;
            isDiagnosticMode = options.IsDiagnosticMode;

            LogEntry started;
            lock (gate)
            {
                // Other code can detach a manager without disposing it.
                if (Active != null)
                {
                    throw new InvalidOperationException("A log manager is already active.");
                }
                Logging.AttachReceiver(this);
                Active = this;
                try
                {
                    writer = new LogFileWriter(options);
                    writer.Open();
                }
                catch (Exception error)
                {
                    CloseFile(error);
                }
                Application.logMessageReceivedThreaded += OnUnityLog;
                AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
                started = SaveEvent("Run started");
            }
            PrintEvent(started);
        }

        private bool IsVisible(LogEntry entry) =>
            entry.Level == LogLevel.Error || (entry.Level >= minimumLevel && (categoryFilter & entry.Category) != 0);

        private void Save(LogEntry entry)
        {
            try
            {
                writer?.Write(entry);
            }
            catch (Exception error)
            {
                CloseFile(error);
            }
        }

        private void CloseFile(Exception failure = null)
        {
            try
            {
                writer?.Dispose();
            }
            catch (Exception error)
            {
                failure ??= error;
            }
            writer = null;
            if (failure != null)
            {
                pendingSavingFailure = failure;
            }
        }

        private void ReportSavingFailure()
        {
            Exception error = Interlocked.Exchange(ref pendingSavingFailure, null);
            if (error != null)
            {
                Print(new LogEntry(LogKind.Record, LogLevel.Error, Logging.HypnosCategory, nameof(LogManager),
                    $"Log saving has stopped. {error.Message}"));
            }
        }

        private LogEntry SaveEvent(string content)
        {
            LogEntry entry = new LogEntry(LogKind.Record, LogLevel.Info, Logging.HypnosCategory, nameof(LogManager), content);
            Save(entry);
            return entry;
        }

        private void PrintEvent(LogEntry entry)
        {
            if (IsVisible(entry))
            {
                Print(entry);
            }
            ReportSavingFailure();
        }

        void ILogReceiver.Receive(LogEntry entry) => Write(entry, true);

        private void OnUnityLog(string message, string stackTrace, LogType type)
        {
            if (isOwnOutputPending)
            {
                isOwnOutputPending = false;
                return;
            }

            LogLevel level = type == LogType.Log ? LogLevel.Verbose :
                type == LogType.Warning ? LogLevel.Warning : LogLevel.Error;
            LogKind kind = level == LogLevel.Error ? LogKind.Record : LogKind.Debug;
            Write(new LogEntry(kind, level, unityCategory, "Unity", message, ("StackTrace", stackTrace)), false);
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs args)
        {
            Write(new LogEntry(unityCategory, "UnhandledException", args.ExceptionObject as Exception), false);
        }

        private void Write(LogEntry entry, bool shouldPrint)
        {
            lock (gate)
            {
                if (!IsVisible(entry))
                {
                    return;
                }
                if (entry.Kind == LogKind.Record || isDiagnosticMode)
                {
                    Save(entry);
                }
            }
            if (shouldPrint)
            {
                Print(entry);
            }
            ReportSavingFailure();
        }

        public void Dispose()
        {
            LogEntry ended;
            lock (gate)
            {
                if (isDisposed)
                {
                    return;
                }
                isDisposed = true;
                ended = SaveEvent("Run ended");
                AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
                Application.logMessageReceivedThreaded -= OnUnityLog;
                Logging.DetachReceiver(this);
                CloseFile();
                Active = null;
            }
            PrintEvent(ended);
        }
    }
}
