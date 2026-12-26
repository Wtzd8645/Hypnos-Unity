using System;
using System.Threading;
using UnityEngine;

namespace Blanketmen.Hypnos
{
    public static class Logging
    {
        public const uint HypnosCategory = 1u;

        private static ILogReceiver currentReceiver;

        internal static bool IsValidCategory(uint category) => category != 0 && (category & (category - 1)) == 0;

        public static void ValidateCategory(uint category)
        {
            if (!IsValidCategory(category))
            {
                throw new ArgumentOutOfRangeException(nameof(category), category, "A category must have exactly one bit set.");
            }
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

            if (entry.Level >= LogLevel.Info)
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
