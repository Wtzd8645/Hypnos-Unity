using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests
{
    // Both pool types make the same commitments, so each derived fixture runs these tests against one of them.
    public abstract class GameObjectPoolTests
    {
        private GameObject root;
        private GameObject prefab;
        private GameObject holder;

        protected abstract int Capacity { get; }
        protected abstract int Count { get; }

        [SetUp]
        public void SetUp()
        {
            root = new GameObject();
            prefab = new GameObject();
            holder = new GameObject();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(prefab);
            Object.DestroyImmediate(holder);
        }

        [Test]
        public void PopCreatesAnActiveInstanceUnderTheRootWhenThePoolIsEmpty()
        {
            CreatePool(prefab, root.transform, 2, false);

            GameObject instance = Pop();

            Assert.AreNotSame(prefab, instance);
            Assert.AreSame(root.transform, instance.transform.parent);
            Assert.IsTrue(instance.activeSelf);
            Assert.AreEqual(0, Count);
        }

        [Test]
        public void PopActivatesTheInstanceItCreatesFromAnInactivePrefab()
        {
            prefab.SetActive(false);
            CreatePool(prefab, root.transform, 2, false);

            Assert.IsTrue(Pop().activeSelf);
        }

        [Test]
        public void PopTakesAnIdleInstanceWithoutCreatingOne()
        {
            CreatePool(prefab, root.transform, 2, true);

            GameObject instance = Pop();

            Assert.AreEqual(2, root.transform.childCount);
            Assert.IsTrue(instance.activeSelf);
            Assert.AreEqual(1, Count);
        }

        [Test]
        public void PushDeactivatesTheInstanceUntilItIsTakenAgain()
        {
            CreatePool(prefab, root.transform, 2, false);
            GameObject instance = CreateInstance();

            Push(instance);

            Assert.IsFalse(instance.activeSelf);
            Assert.AreEqual(1, Count);
            Assert.AreSame(instance, Pop());
            Assert.IsTrue(instance.activeSelf);
        }

        [Test]
        public void PushKeepsEveryInstanceBeyondTheInitialCapacity()
        {
            CreatePool(prefab, root.transform, 1, false);
            GameObject[] pushed = { CreateInstance(), CreateInstance(), CreateInstance() };

            foreach (GameObject instance in pushed)
            {
                Push(instance);
            }

            Assert.AreEqual(3, Count);
            Assert.GreaterOrEqual(Capacity, 3);
            CollectionAssert.AreEquivalent(pushed, new[] { Pop(), Pop(), Pop() });
        }

        [Test]
        public void PushKeepsInstancesInAPoolCreatedWithZeroCapacity()
        {
            CreatePool(prefab, root.transform, 0, false);
            GameObject first = CreateInstance();
            GameObject second = CreateInstance();

            Push(first);
            Push(second);

            Assert.AreEqual(2, Count);
            CollectionAssert.AreEquivalent(new[] { first, second }, new[] { Pop(), Pop() });
        }

        [Test]
        public void TryPopTakesAnIdleInstanceAndActivatesIt()
        {
            CreatePool(prefab, root.transform, 2, false);
            GameObject idle = CreateInstance();
            Push(idle);

            Assert.IsTrue(TryPop(out GameObject instance));

            Assert.AreSame(idle, instance);
            Assert.IsTrue(instance.activeSelf);
            Assert.AreEqual(0, Count);
        }

        [Test]
        public void TryPopFailsWithoutCreatingAnInstanceWhenThePoolIsEmpty()
        {
            CreatePool(prefab, root.transform, 2, false);

            Assert.IsFalse(TryPop(out _));

            Assert.AreEqual(0, root.transform.childCount);
        }

        [Test]
        public void TryPushDeactivatesAndKeepsTheInstanceWhileThePoolHasRoom()
        {
            CreatePool(prefab, root.transform, 1, false);
            GameObject instance = CreateInstance();

            Assert.IsTrue(TryPush(instance));

            Assert.IsFalse(instance.activeSelf);
            Assert.AreEqual(1, Count);
            Assert.AreSame(instance, Pop());
        }

        [Test]
        public void TryPushLeavesTheInstanceAndAFullPoolUnchanged()
        {
            CreatePool(prefab, root.transform, 1, false);
            GameObject kept = CreateInstance();
            GameObject rejected = CreateInstance();
            Push(kept);

            Assert.IsFalse(TryPush(rejected));

            Assert.IsTrue(rejected.activeSelf);
            Assert.AreEqual(1, Count);
            Assert.AreEqual(1, Capacity);
            Assert.AreSame(kept, Pop());
        }

        [Test]
        public void FillCreatesInactiveInstancesUnderTheRootUntilThePoolIsFull()
        {
            CreatePool(prefab, root.transform, 3, false);

            Fill();

            Assert.AreEqual(3, Count);
            Assert.AreEqual(3, Capacity);
            Assert.AreEqual(3, root.transform.childCount);
            Assert.AreEqual(3, CountInactiveChildrenOfRoot());

            Pop();
            Fill();

            Assert.AreEqual(3, Count);
            Assert.AreEqual(4, root.transform.childCount);
            Assert.AreEqual(3, CountInactiveChildrenOfRoot());

            Fill();

            Assert.AreEqual(4, root.transform.childCount);
        }

        [Test]
        public void APoolConstructedToBeFilledStartsFullOfInactiveInstances()
        {
            CreatePool(prefab, root.transform, 2, true);

            Assert.AreEqual(2, Count);
            Assert.AreEqual(2, CountInactiveChildrenOfRoot());
        }

        [Test]
        public void InstancesThePoolCreatesStayUnderTheRoot()
        {
            CreatePool(prefab, root.transform, 2, true);

            GameObject first = Pop();
            Assert.AreSame(root.transform, first.transform.parent);

            Assert.IsTrue(TryPop(out GameObject second));
            Assert.AreSame(root.transform, second.transform.parent);

            Push(first);
            Assert.AreSame(root.transform, first.transform.parent);

            Assert.IsTrue(TryPush(second));
            Assert.AreSame(root.transform, second.transform.parent);
        }

        [UnityTest]
        public IEnumerator ClearDestroysAllObjectsAndLeavesThePoolReusable()
        {
            CreatePool(prefab, root.transform, 2, true);
            Assert.AreEqual(2, root.transform.childCount);
            Clear();
            yield return null;
            Assert.AreEqual(0, root.transform.childCount);
            Assert.AreEqual(0, Count);
            Clear();
            Push(prefab);
            Assert.AreSame(prefab, Pop());
        }

        [UnityTest]
        public IEnumerator ClearDestroysInstancesThatWerePutIntoThePool()
        {
            CreatePool(prefab, root.transform, 2, false);
            GameObject instance = CreateInstance();
            Push(instance);

            Clear();
            yield return null;

            Assert.IsTrue(instance == null);
            Assert.AreEqual(0, Count);
        }

        [UnityTest]
        public IEnumerator ClearDestroysTheRemainingInstancesWhenOneWasAlreadyDestroyed()
        {
            // Whichever order the pool goes through its instances, the destroyed one is not the last every time.
            for (int destroyedIndex = 0; destroyedIndex < 3; ++destroyedIndex)
            {
                CreatePool(prefab, root.transform, 3, true);
                Object.DestroyImmediate(root.transform.GetChild(destroyedIndex).gameObject);

                Clear();
                yield return null;

                Assert.AreEqual(0, root.transform.childCount);
                Assert.AreEqual(0, Count);
            }
        }

        protected abstract void CreatePool(GameObject prefab, Transform root, int cap, bool shouldFill);
        protected abstract void Clear();
        protected abstract void Fill();
        protected abstract void Push(GameObject instance);
        protected abstract GameObject Pop();
        protected abstract bool TryPush(GameObject instance);
        protected abstract bool TryPop(out GameObject instance);

        // Kept out of the root, whose children are counted as the instances the pool created.
        private GameObject CreateInstance()
        {
            GameObject instance = new GameObject();
            instance.transform.SetParent(holder.transform, false);
            return instance;
        }

        private int CountInactiveChildrenOfRoot()
        {
            int inactiveCount = 0;
            for (int i = 0; i < root.transform.childCount; ++i)
            {
                if (!root.transform.GetChild(i).gameObject.activeSelf)
                {
                    ++inactiveCount;
                }
            }

            return inactiveCount;
        }
    }

    [Category("Behavior")]
    public sealed class GameObjectPoolOfGameObjectsTests : GameObjectPoolTests
    {
        private GameObjectPool pool;

        protected override int Capacity => pool.Capacity;
        protected override int Count => pool.Count;

        protected override void CreatePool(GameObject prefab, Transform root, int cap, bool shouldFill)
        {
            pool = new GameObjectPool(prefab, root, cap, shouldFill);
        }

        protected override void Clear()
        {
            pool.Clear();
        }

        protected override void Fill()
        {
            pool.Fill();
        }

        protected override void Push(GameObject instance)
        {
            pool.Push(instance);
        }

        protected override GameObject Pop()
        {
            return pool.Pop();
        }

        protected override bool TryPush(GameObject instance)
        {
            return pool.TryPush(instance);
        }

        protected override bool TryPop(out GameObject instance)
        {
            return pool.TryPop(out instance);
        }
    }

    [Category("Behavior")]
    public sealed class GameObjectPoolOfComponentsTests : GameObjectPoolTests
    {
        private GameObjectPool<Transform> pool;

        protected override int Capacity => pool.Capacity;
        protected override int Count => pool.Count;

        protected override void CreatePool(GameObject prefab, Transform root, int cap, bool shouldFill)
        {
            pool = new GameObjectPool<Transform>(prefab.transform, root, cap, shouldFill);
        }

        protected override void Clear()
        {
            pool.Clear();
        }

        protected override void Fill()
        {
            pool.Fill();
        }

        protected override void Push(GameObject instance)
        {
            pool.Push(instance.transform);
        }

        protected override GameObject Pop()
        {
            return pool.Pop().gameObject;
        }

        protected override bool TryPush(GameObject instance)
        {
            return pool.TryPush(instance.transform);
        }

        protected override bool TryPop(out GameObject instance)
        {
            bool isTaken = pool.TryPop(out Transform component);
            instance = isTaken ? component.gameObject : null;
            return isTaken;
        }
    }
}
