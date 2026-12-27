using Blanketmen.Hypnos.Cache;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("Behavior")]
    public class ObjectPoolTests
    {
        private int createdCount;

        [SetUp]
        public void SetUp()
        {
            createdCount = 0;
        }

        [Test]
        public void PopTakesIdleObjectsWithoutCreatingAny()
        {
            ObjectPool<object> pool = CreatePool(4);
            object first = new object();
            object second = new object();
            pool.Push(first);
            pool.Push(second);

            object[] taken = { pool.Pop(), pool.Pop() };

            CollectionAssert.AreEquivalent(new[] { first, second }, taken);
            Assert.AreEqual(0, pool.Count);
            Assert.AreEqual(0, createdCount);
        }

        [Test]
        public void PopCreatesAnObjectWhenThePoolIsEmpty()
        {
            ObjectPool<object> pool = CreatePool(4);

            object taken = pool.Pop();

            Assert.IsNotNull(taken);
            Assert.AreEqual(1, createdCount);
            Assert.AreEqual(0, pool.Count);
        }

        [Test]
        public void TryPopTakesAnIdleObject()
        {
            ObjectPool<object> pool = CreatePool(4);
            object idle = new object();
            pool.Push(idle);

            Assert.IsTrue(pool.TryPop(out object taken));

            Assert.AreSame(idle, taken);
            Assert.AreEqual(0, pool.Count);
        }

        [Test]
        public void TryPopFailsWithoutCreatingAnObjectWhenThePoolIsEmpty()
        {
            ObjectPool<object> pool = CreatePool(4);

            Assert.IsFalse(pool.TryPop(out _));

            Assert.AreEqual(0, createdCount);
        }

        [Test]
        public void PushKeepsEveryObjectBeyondTheInitialCapacity()
        {
            ObjectPool<object> pool = CreatePool(1);
            object[] pushed = { new object(), new object(), new object() };

            foreach (object obj in pushed)
            {
                pool.Push(obj);
            }

            Assert.AreEqual(3, pool.Count);
            Assert.GreaterOrEqual(pool.Capacity, 3);
            CollectionAssert.AreEquivalent(pushed, new[] { pool.Pop(), pool.Pop(), pool.Pop() });
            Assert.AreEqual(0, createdCount);
        }

        [Test]
        public void PushKeepsObjectsInAPoolCreatedWithZeroCapacity()
        {
            ObjectPool<object> pool = CreatePool(0);
            object first = new object();
            object second = new object();

            pool.Push(first);
            pool.Push(second);

            Assert.AreEqual(2, pool.Count);
            CollectionAssert.AreEquivalent(new[] { first, second }, new[] { pool.Pop(), pool.Pop() });
            Assert.AreEqual(0, createdCount);
        }

        [Test]
        public void TryPushKeepsTheObjectWhileThePoolHasRoom()
        {
            ObjectPool<object> pool = CreatePool(1);
            object obj = new object();

            Assert.IsTrue(pool.TryPush(obj));

            Assert.AreEqual(1, pool.Count);
            Assert.AreSame(obj, pool.Pop());
        }

        [Test]
        public void TryPushLeavesAFullPoolUnchanged()
        {
            ObjectPool<object> pool = CreatePool(1);
            object kept = new object();
            pool.Push(kept);

            Assert.IsFalse(pool.TryPush(new object()));

            Assert.AreEqual(1, pool.Count);
            Assert.AreEqual(1, pool.Capacity);
            Assert.AreSame(kept, pool.Pop());
        }

        [Test]
        public void FillCreatesObjectsUntilThePoolIsFull()
        {
            ObjectPool<object> pool = CreatePool(3);
            pool.Push(new object());

            pool.Fill();

            Assert.AreEqual(3, pool.Count);
            Assert.AreEqual(3, pool.Capacity);
            Assert.AreEqual(2, createdCount);

            pool.Fill();

            Assert.AreEqual(3, pool.Count);
            Assert.AreEqual(2, createdCount);
        }

        [Test]
        public void APoolConstructedToBeFilledStartsFull()
        {
            ObjectPool<object> pool = new ObjectPool<object>(CreateObject, 3, true);

            Assert.AreEqual(3, pool.Count);
            Assert.AreEqual(3, createdCount);
        }

        [Test]
        public void ClearEmptiesThePoolAndLeavesItReusable()
        {
            ObjectPool<object> pool = new ObjectPool<object>(CreateObject, 2, true);

            pool.Clear();

            Assert.AreEqual(0, pool.Count);
            Assert.IsFalse(pool.TryPop(out _));

            pool.Clear();
            object obj = new object();
            pool.Push(obj);

            Assert.AreSame(obj, pool.Pop());
        }

        private ObjectPool<object> CreatePool(int cap)
        {
            return new ObjectPool<object>(CreateObject, cap);
        }

        private object CreateObject()
        {
            ++createdCount;
            return new object();
        }
    }
}
