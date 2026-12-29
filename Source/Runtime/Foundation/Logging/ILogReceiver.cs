namespace Blanketmen.Hypnos
{
    public interface ILogReceiver
    {
        /// <summary>
        /// Answers whether an entry of this level and category would be shown or saved if it were received now.
        /// Called from any thread. Implementations must not wait for other threads or allocate memory.
        /// </summary>
        bool IsEnabled(LogLevel level, uint category);

        void Receive(LogEntry entry);
    }
}
