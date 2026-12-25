using System.Collections.Generic;

namespace Blanketmen.Hypnos.Editor.Audio
{
    public sealed class AudioCueCheckResult
    {
        private readonly List<(string path, AudioCueCheck.Issue reason, string detail)> issues = new();
        private readonly List<(string path, string reason)> incomplete = new();

        public IReadOnlyList<(string path, AudioCueCheck.Issue reason, string detail)> Issues => issues;
        public IReadOnlyList<(string path, string reason)> Incomplete => incomplete;
        public bool HasPassed => issues.Count == 0 && incomplete.Count == 0;

        internal AudioCueCheckResult() { }

        internal void AddIssue(string path, AudioCueCheck.Issue reason, string detail) => issues.Add((path, reason, detail));

        internal void AddIncomplete(string path, string reason) => incomplete.Add((path, reason));
    }
}
