using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Blanketmen.Hypnos.LogManagement
{
    // UTF-8 TSV, LF terminated. Header: version, run UTC, app, OS, CPU, memory MiB, GPU.
    // Rows: UTC, level, subject, content, then key/value pairs. Escapes: \\, \t, \r, \n.
    // A partial row ends with \! and the original byte count (including LF).
    internal sealed class LogFileWriter : IDisposable
    {
        private const string TimestampFormat = "yyyyMMdd_HHmmss";

        private static string FileName(string timestamp, uint number) =>
            FormattableString.Invariant($"log_{timestamp}_{number:D10}.log");

        private static uint NextNumber(List<(FileInfo Info, string Timestamp, uint Number)> files, string timestamp)
        {
            uint next = 0;
            foreach ((FileInfo _, string fileTimestamp, uint number) in files)
            {
                if (fileTimestamp == timestamp)
                {
                    next = Math.Max(next, number + 1);
                }
            }
            return next;
        }

        private readonly string directory;
        private readonly long maxFileBytes;
        private readonly long maxTotalBytes;
        private readonly byte[] header;
        private FileStream stream;

        internal LogFileWriter(LogOptions options)
        {
            directory = options.DirectoryPath;
            maxFileBytes = options.MaxFileBytes;
            maxTotalBytes = options.MaxTotalBytes;
            header = LogFormat.Header();
        }

        internal void Open()
        {
            Directory.CreateDirectory(directory);
            OpenFile();
        }

        private List<(FileInfo Info, string Timestamp, uint Number)> FindLogFiles()
        {
            List<(FileInfo Info, string Timestamp, uint Number)> files = new();
            foreach (FileInfo file in new DirectoryInfo(directory).EnumerateFiles())
            {
                string[] parts = file.Name.Split('_', '.');
                if (parts.Length != 5)
                {
                    continue;
                }

                string timestamp = parts[1] + "_" + parts[2];
                if (!DateTime.TryParseExact(timestamp, TimestampFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _) ||
                    !uint.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out uint number))
                {
                    continue;
                }

                // Round-trip through the writer to require the exact spelling and digit widths.
                if (file.Name == FileName(timestamp, number))
                {
                    files.Add((file, timestamp, number));
                }
            }
            return files;
        }

        private void FreeSpace(List<(FileInfo Info, string Timestamp, uint Number)> files)
        {
            long total = files.Sum(file => file.Info.Length);
            files.Sort((left, right) => string.CompareOrdinal(left.Info.Name, right.Info.Name));
            foreach ((FileInfo file, string _, uint _) in files)
            {
                if (total <= maxTotalBytes - maxFileBytes)
                {
                    break;
                }
                long length = file.Length;
                try
                {
                    file.Delete();
                    total -= length;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private void OpenFile()
        {
            string timestamp = DateTime.UtcNow.ToString(TimestampFormat, CultureInfo.InvariantCulture);
            List<(FileInfo Info, string Timestamp, uint Number)> files = FindLogFiles();
            uint number = NextNumber(files, timestamp);
            FreeSpace(files);

            while (true)
            {
                string path = Path.Combine(directory, FileName(timestamp, number));
                try
                {
                    stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                    break;
                }
                catch (IOException) when (File.Exists(path))
                {
                    // Another writer can claim the same name between enumeration and creation.
                    number++;
                }
            }
            stream.Write(header, 0, header.Length);
        }

        internal void Write(LogEntry entry)
        {
            byte[] bytes = LogFormat.Entry(entry);
            if (stream.Position > maxFileBytes - bytes.Length)
            {
                stream.Dispose();
                OpenFile();
            }
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush();
        }

        public void Dispose() => stream?.Dispose();
    }
}
