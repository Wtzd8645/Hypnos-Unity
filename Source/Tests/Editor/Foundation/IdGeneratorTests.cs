using System.Threading.Tasks;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("Behavior")]
    public class IdGeneratorTests
    {
        [Test]
        public void EachGeneratorAdvancesItsOwnSequenceFromOne()
        {
            IdGenerator first = new IdGenerator();
            IdGenerator second = new IdGenerator();

            Assert.AreEqual(1UL, first.Get());
            Assert.AreEqual(1UL, second.Get());
            Assert.AreEqual(2UL, first.Get());
        }

        [Test]
        public void ConcurrentCallsToOneGeneratorNeverRepeatAnId()
        {
            IdGenerator generator = new IdGenerator();
            ulong[] ids = new ulong[4096];
            Parallel.For(0, ids.Length, i => ids[i] = generator.Get());

            CollectionAssert.AllItemsAreUnique(ids);
        }
    }
}
