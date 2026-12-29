using System;
using System.Threading;
using UnityEngine;

namespace Blanketmen.Hypnos
{
    public static class Logging
    {
        public const uint HypnosCategory = 1u;

        private static ILogReceiver currentReceiver;

        private static bool IsValidCategory(uint category) => category != 0 && (category & (category - 1)) == 0;

        internal static uint GetEffectiveCategory(uint category) =>
            IsValidCategory(category) ? category : HypnosCategory;

        public static void ValidateCategory(uint category)
        {
            if (!IsValidCategory(category))
            {
                throw new ArgumentOutOfRangeException(nameof(category), category, "A category must have exactly one bit set.");
            }
        }

        internal static LogLevel GetEffectiveLevel(LogLevel level) =>
            level >= LogLevel.Trace && level <= LogLevel.Error ? level : LogLevel.Error;

        /// <summary>
        /// Returns null when an entry of this level and category would be neither shown nor saved.
        /// Write with <c>?.</c> directly on the result, so that the arguments are then not evaluated.
        /// After null, query again to notice loosened filters. Entries written through a retained result
        /// still go to the receiver, which filters them by its conditions at that time.
        /// </summary>
        public static LogGate? When(LogLevel level, uint category)
        {
            level = GetEffectiveLevel(level);
            category = GetEffectiveCategory(category);
            return IsEnabled(level, category) ? new LogGate(level, category) : null;
        }

        private static bool IsEnabled(LogLevel level, uint category)
        {
            if (level == LogLevel.Error)
            {
                return true;
            }

            ILogReceiver receiver = Volatile.Read(ref currentReceiver);
            if (receiver != null)
            {
                try
                {
                    return receiver.IsEnabled(level, category);
                }
                catch (Exception)
                {
                    // Answer as if no receiver were attached.
                }
            }
            return IsPrintedWithoutReceiver(level);
        }

        public static void Record(LogLevel level, uint category, string subject, string content,
            params (string Key, string Value)[] fields)
        {
            Write(new LogEntry(LogKind.Record, level, category, subject, content, fields));
        }

        public static void Debug(LogLevel level, uint category, string subject, string content,
            params (string Key, string Value)[] fields)
        {
            Write(new LogEntry(LogKind.Debug, level, category, subject, content, fields));
        }

        public static void ReportException(uint category, Exception exception)
        {
            Write(new LogEntry(category, nameof(Exception), exception));
        }

        public static void AttachReceiver(ILogReceiver receiver)
        {
            if (receiver == null)
            {
                throw new ArgumentNullException(nameof(receiver));
            }
            if (Interlocked.CompareExchange(ref currentReceiver, receiver, null) != null)
            {
                throw new InvalidOperationException("A log receiver is already attached.");
            }
        }

        public static void DetachReceiver(ILogReceiver receiver)
        {
            Interlocked.CompareExchange(ref currentReceiver, null, receiver);
        }

        private static bool IsPrintedWithoutReceiver(LogLevel level) => level >= LogLevel.Info;

        private static void Write(LogEntry entry)
        {
            ILogReceiver receiver = Volatile.Read(ref currentReceiver);
            if (receiver != null)
            {
                try
                {
                    receiver.Receive(entry);
                    return;
                }
                catch (Exception)
                {
                    // Use the same Console path as a write without a receiver.
                }
            }

            if (IsPrintedWithoutReceiver(entry.Level))
            {
                Print(entry);
            }
        }

        /// <summary>
        /// Shows the entry in the Unity Console without passing it to the receiver.
        /// Intended for receivers. Other code should use <see cref="Record"/>, <see cref="Debug"/>
        /// or <see cref="ReportException"/>.
        /// </summary>
        public static void Print(LogEntry entry)
        {
            try
            {
                LogType type = entry.Level == LogLevel.Error ? LogType.Error :
                    entry.Level == LogLevel.Warning ? LogType.Warning : LogType.Log;
                UnityEngine.Debug.unityLogger.Log(type, entry.ToString());
            }
            catch (Exception)
            {
                // Reporting a Console failure here would call the failing handler again.
            }
        }
    }
}
