using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Foundation
{
    [Category("Behavior")]
    public class GameObjectPoolEditModeTests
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

        [Test]
        public void ClearDestroysAllObjectsOutsidePlayMode()
        {
            GameObjectPool pool = new GameObjectPool(prefab, root.transform, 2, true);
            Assert.AreEqual(2, root.transform.childCount);

            pool.Clear();

            Assert.AreEqual(0, root.transform.childCount);
            Assert.AreEqual(0, pool.Count);
        }

        [Test]
        public void ClearDestroysAllComponentOwnersOutsidePlayMode()
        {
            GameObjectPool<Transform> pool = new GameObjectPool<Transform>(prefab.transform, root.transform, 2, true);
            Assert.AreEqual(2, root.transform.childCount);

            pool.Clear();

            Assert.AreEqual(0, root.transform.childCount);
            Assert.AreEqual(0, pool.Count);
        }
    }
}
