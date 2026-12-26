using System.IO;

namespace Blanketmen.Hypnos.LogManagement
{
    public sealed class LogOptions
    {
        public string DirectoryPath { get; set; } = Path.Combine(EnvironmentManager.PersistentDataPath, "Logs");
        public long MaxFileBytes { get; set; } = 8 * 1024 * 1024;
        public long MaxTotalBytes { get; set; } = 64 * 1024 * 1024;

        public uint UnityCategory { get; set; } = Logging.HypnosCategory;
        public LogLevel MinimumLevel { get; set; } = LogLevel.Info;
        public uint CategoryFilter { get; set; } = uint.MaxValue;
        public bool IsDiagnosticMode { get; set; }
    }
}
