using Blanketmen.Hypnos.Cache;
using UnityEngine;

namespace Blanketmen.Hypnos
{
    /// <summary>
    /// Keeps idle instances of a prefab for reuse. An instance is inactive while it is in the pool and active
    /// once it is taken.
    /// <para>
    /// Idle instances belong to the pool. If something else destroys any of them, call <see cref="Clear"/>
    /// before the pool is used again. The pool does not check what it is given: passing <c>null</c>, a
    /// destroyed object or an object that is already in the pool is the caller's error.
    /// </para>
    /// </summary>
    public class GameObjectPool
    {
        internal static void DestroyInstance(GameObject instance)
        {
            // Unity rejects Destroy outside play mode, where only DestroyImmediate works.
            if (Application.isPlaying)
            {
                Object.Destroy(instance);
            }
            else
            {
                Object.DestroyImmediate(instance);
            }
        }

        private readonly GameObject prefab;
        private readonly Transform root;
        private readonly ObjectPool<GameObject> pool;

        public int Capacity => pool.Capacity;
        public int Count => pool.Count;

        /// <param name="prefab">The object the pool instantiates when it needs an instance.</param>
        /// <param name="root">
        /// The parent of the instances the pool creates. The pool never moves them out of it.
        /// </param>
        /// <param name="cap">How many instances the pool holds before it has to grow.</param>
        /// <param name="shouldFill">Whether to <see cref="Fill"/> the pool right away.</param>
        public GameObjectPool(GameObject prefab, Transform root = null, int cap = 8, bool shouldFill = false)
        {
            this.prefab = prefab;
            this.root = root;

            pool = new ObjectPool<GameObject>(Create, cap);
            if (shouldFill)
            {
                Fill();
            }
        }

        /// <summary>Destroys every idle instance. In play mode they are gone by the end of the frame.</summary>
        public void Clear()
        {
            while (pool.TryPop(out GameObject obj))
            {
                // An instance that something else already destroyed has nothing left to destroy.
                if (obj)
                {
                    DestroyInstance(obj);
                }
            }
        }

        /// <summary>
        /// Creates instances until the pool holds as many as its capacity. A new instance starts in the prefab's
        /// own active state before the pool deactivates it, so the components of an active prefab can be enabled
        /// and disabled once here.
        /// </summary>
        public void Fill()
        {
            while (pool.Count < pool.Capacity)
            {
                Push(Create());
            }
        }

        /// <summary>Deactivates an instance and puts it into the pool, which grows when it is full.</summary>
        public void Push(GameObject obj)
        {
            obj.SetActive(false);
            pool.Push(obj);
        }

        /// <summary>
        /// Takes an idle instance, or creates one when the pool is empty. Either way the instance is active.
        /// </summary>
        public GameObject Pop()
        {
            GameObject obj = pool.Pop();
            obj.SetActive(true);
            return obj;
        }

        /// <summary>
        /// Deactivates an instance and puts it into the pool only while the pool has room, so the pool never
        /// grows. An instance that is not taken is left as it is and stays the caller's.
        /// </summary>
        public bool TryPush(GameObject obj)
        {
            if (pool.Count >= pool.Capacity)
            {
                return false;
            }

            Push(obj);
            return true;
        }

        /// <summary>
        /// Takes an idle instance and activates it only when the pool has one, so nothing is ever created.
        /// </summary>
        public bool TryPop(out GameObject obj)
        {
            if (!pool.TryPop(out obj))
            {
                return false;
            }

            obj.SetActive(true);
            return true;
        }

        private GameObject Create()
        {
            return Object.Instantiate(prefab, root, false);
        }
    }

    /// <summary>
    /// A <see cref="GameObjectPool"/> for instances that are used through one of their components. It follows
    /// the same rules; activating, deactivating and destroying apply to the GameObject the component belongs to.
    /// </summary>
    public class GameObjectPool<T> where T : Component
    {
        private readonly T prefab;
        private readonly Transform root;
        private readonly ObjectPool<T> pool;

        public int Capacity => pool.Capacity;
        public int Count => pool.Count;

        /// <inheritdoc cref="GameObjectPool(GameObject, Transform, int, bool)"/>
        public GameObjectPool(T prefab, Transform root = null, int cap = 8, bool shouldFill = false)
        {
            this.prefab = prefab;
            this.root = root;

            pool = new ObjectPool<T>(Create, cap);
            if (shouldFill)
            {
                Fill();
            }
        }

        /// <inheritdoc cref="GameObjectPool.Clear"/>
        public void Clear()
        {
            while (pool.TryPop(out T obj))
            {
                // A component that something else already destroyed no longer leads to its GameObject.
                if (obj)
                {
                    GameObjectPool.DestroyInstance(obj.gameObject);
                }
            }
        }

        /// <inheritdoc cref="GameObjectPool.Fill"/>
        public void Fill()
        {
            while (pool.Count < pool.Capacity)
            {
                Push(Create());
            }
        }

        /// <inheritdoc cref="GameObjectPool.Push"/>
        public void Push(T obj)
        {
            obj.gameObject.SetActive(false);
            pool.Push(obj);
        }

        /// <inheritdoc cref="GameObjectPool.Pop"/>
        public T Pop()
        {
            T obj = pool.Pop();
            obj.gameObject.SetActive(true);
            return obj;
        }

        /// <inheritdoc cref="GameObjectPool.TryPush"/>
        public bool TryPush(T obj)
        {
            if (pool.Count >= pool.Capacity)
            {
                return false;
            }

            Push(obj);
            return true;
        }

        /// <inheritdoc cref="GameObjectPool.TryPop"/>
        public bool TryPop(out T obj)
        {
            if (!pool.TryPop(out obj))
            {
                return false;
            }

            obj.gameObject.SetActive(true);
            return true;
        }

        private T Create()
        {
            return Object.Instantiate(prefab, root, false);
        }
    }
}
