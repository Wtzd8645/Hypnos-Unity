namespace Blanketmen.Hypnos
{
    public class EntityManager
    {
        public static EntityManager Instance { get; private set; }

        private readonly IdGenerator idGenerator = new IdGenerator();

        public ulong GetNewEntity()
        {
            return idGenerator.Get();
        }
    }
}