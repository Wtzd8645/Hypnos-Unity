using System;
using System.Collections.Generic;
using System.Text;

namespace Blanketmen.Hypnos
{
    public sealed class LogEntry
    {
        private static string Describe(Exception exception)
        {
            if (exception == null)
            {
                return "The exception was null.";
            }

            try
            {
                string text = exception.ToString();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    return text;
                }
            }
            catch (Exception) { }
            return "The exception could not be converted to text.";
        }

        public LogKind Kind { get; }
        public LogLevel Level { get; }
        public uint Category { get; }
        public string Subject { get; }
        public string Content { get; }
        public IReadOnlyList<(string Key, string Value)> Fields { get; }

        public LogEntry(LogKind kind, LogLevel level, uint category, string subject, string content,
            params (string Key, string Value)[] fields)
        {
            Kind = kind;
            Level = level >= LogLevel.Trace && level <= LogLevel.Error ? level : LogLevel.Error;
            Category = Logging.IsValidCategory(category) ? category : Logging.HypnosCategory;
            Subject = subject ?? string.Empty;
            Content = content ?? string.Empty;
            Fields = fields == null || fields.Length == 0
                ? Array.Empty<(string, string)>()
                : Array.AsReadOnly(Array.ConvertAll(fields,
                    field => (field.Key ?? string.Empty, field.Value ?? string.Empty)));
        }

        public LogEntry(uint category, string subject, Exception exception)
            : this(LogKind.Record, LogLevel.Error, category, subject, Describe(exception)) { }

        public override string ToString()
        {
            StringBuilder message = new StringBuilder($"[{Level}] {Subject}: {Content}");
            foreach ((string key, string value) in Fields)
            {
                message.Append("; ").Append(key).Append('=').Append(value);
            }
            return message.ToString();
        }
    }
}
