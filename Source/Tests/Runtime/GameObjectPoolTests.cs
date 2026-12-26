using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests
{
    [Category("Behavior")]
    public class GameObjectPoolTests
    {
        private GameObject root;
        private GameObject prefab;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject();
            prefab = new GameObject();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(prefab);
        }

        [UnityTest]
        public IEnumerator ClearDestroysAllObjectsAndLeavesThePoolReusable()
        {
            GameObjectPool pool = new GameObjectPool(prefab, root.transform, 2, true);
            Assert.AreEqual(2, root.transform.childCount);
            pool.Clear();
            yield return null;
            Assert.AreEqual(0, root.transform.childCount);
            Assert.AreEqual(0, pool.Count);
            pool.Clear();
            pool.Push(prefab);
            Assert.AreSame(prefab, pool.Pop());
        }

        [UnityTest]
        public IEnumerator ClearDestroysAllComponentOwnersAndLeavesThePoolReusable()
        {
            GameObjectPool<Transform> pool = new GameObjectPool<Transform>(prefab.transform, root.transform, 2, true);
            Assert.AreEqual(2, root.transform.childCount);
            pool.Clear();
            yield return null;
            Assert.AreEqual(0, root.transform.childCount);
            Assert.AreEqual(0, pool.Count);
            pool.Clear();
            pool.Push(prefab.transform);
            Assert.AreSame(prefab.transform, pool.Pop());
        }
    }
}
