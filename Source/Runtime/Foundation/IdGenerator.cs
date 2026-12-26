namespace Blanketmen.Hypnos
{
    public sealed class IdGenerator
    {
        private readonly object locker = new object();
        private ulong lastId;

        public ulong Get()
        {
            lock (locker)
            {
                return checked(++lastId);
            }
        }
    }
}