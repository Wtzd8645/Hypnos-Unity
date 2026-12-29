namespace Blanketmen.Hypnos
{
    public readonly struct LogGate
    {
        private readonly LogLevel level;
        private readonly uint category;

        internal LogGate(LogLevel level, uint category)
        {
            this.level = level;
            this.category = category;
        }

        public void Record(string subject, string content, params (string Key, string Value)[] fields)
        {
            Logging.Record(level, category, subject, content, fields);
        }

        public void Debug(string subject, string content, params (string Key, string Value)[] fields)
        {
            Logging.Debug(level, category, subject, content, fields);
        }
    }
}
