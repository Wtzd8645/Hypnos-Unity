using System;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Blanketmen.Hypnos.LogManagement
{
    internal static class LogFormat
    {
        private const int MaxEntryBytes = 64 * 1024;

        private static string HeaderValue(string value)
        {
            const int MaxLength = 1024;
            if (value.Length > MaxLength)
            {
                int length = char.IsHighSurrogate(value[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
                value = value.Substring(0, length);
            }
            return Escape(value);
        }

        private static string Escape(string value) =>
            value.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

        internal static byte[] Header()
        {
            return System.Text.Encoding.UTF8.GetBytes(string.Join("\t", "1", DateTime.UtcNow.ToString("O"),
                HeaderValue(EnvironmentManager.GameVersion), HeaderValue(EnvironmentManager.OperatingSystem),
                HeaderValue(SystemInfo.processorType), EnvironmentManager.MemorySize.ToString(CultureInfo.InvariantCulture),
                HeaderValue(SystemInfo.graphicsDeviceName)) + "\n");
        }

        internal static byte[] Entry(LogEntry entry)
        {
            StringBuilder line = new StringBuilder(DateTime.UtcNow.ToString("O"));
            line.Append('\t').Append(entry.Level).Append('\t').Append(Escape(entry.Subject))
                .Append('\t').Append(Escape(entry.Content));
            foreach ((string key, string value) in entry.Fields)
            {
                line.Append('\t').Append(Escape(key)).Append('\t').Append(Escape(value));
            }
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(line.Append('\n').ToString());
            if (bytes.Length <= MaxEntryBytes)
            {
                return bytes;
            }

            byte[] suffix = System.Text.Encoding.ASCII.GetBytes("\\!" + bytes.Length.ToString(CultureInfo.InvariantCulture) + "\n");
            int end = MaxEntryBytes - suffix.Length;
            while ((bytes[end] & 0xc0) == 0x80)
            {
                end--;
            }
            int start = end;
            while (start > 0 && bytes[start - 1] == '\\')
            {
                start--;
            }
            end -= (end - start) % 2;
            Array.Resize(ref bytes, end + suffix.Length);
            suffix.CopyTo(bytes, end);
            return bytes;
        }
    }
}
