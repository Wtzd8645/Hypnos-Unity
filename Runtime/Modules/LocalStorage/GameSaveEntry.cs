using System;

namespace Blanketmen.Hypnos.LocalStorage
{
    public readonly struct GameSaveEntry<TSummary>
    {
        public string Name { get; }

        /// <summary>Found means the file is intact. Restoring its contents may still fail.</summary>
        public StoredDataStatus Status => WrittenAtUtc.HasValue ? StoredDataStatus.Found : StoredDataStatus.Unreadable;

        /// <summary>Device time when the write was requested, or null for an unreadable file.</summary>
        public DateTime? WrittenAtUtc { get; }

        /// <summary>NotFound means no summary was written. An unreadable file also has an unreadable summary.</summary>
        public StoredDataStatus SummaryStatus { get; }

        /// <summary>The default value of TSummary unless SummaryStatus is Found.</summary>
        public TSummary Summary { get; }

        internal GameSaveEntry(string name, DateTime? writtenAtUtc, StoredDataStatus summaryStatus, TSummary summary)
        {
            Name = name;
            WrittenAtUtc = writtenAtUtc;
            SummaryStatus = summaryStatus;
            Summary = summary;
        }
    }
}