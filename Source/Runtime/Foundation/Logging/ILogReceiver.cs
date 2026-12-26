namespace Blanketmen.Hypnos
{
    public interface ILogReceiver
    {
        void Receive(LogEntry entry);
    }
}
