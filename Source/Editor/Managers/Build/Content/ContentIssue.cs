namespace Blanketmen.Hypnos.Editor.Build
{
    public sealed class ContentIssue
    {
        public string Location { get; }
        public string Reason { get; }

        internal ContentIssue(string location, string reason)
        {
            Location = location;
            Reason = reason;
        }

        public override string ToString() => $"{Location}: {Reason}";
    }
}
