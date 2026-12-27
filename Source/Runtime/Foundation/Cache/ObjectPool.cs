using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;

namespace Blanketmen.Hypnos.Cache
{
    /// <summary>
    /// Keeps idle objects for reuse.
    /// <para>
    /// The pool does not check what it is given: passing <c>null</c> or an object that is already in the pool
    /// is the caller's error.
    /// </para>
    /// </summary>
    public class ObjectPool<T> where T : class
    {
        private const BindingFlags ConstructorFlags = BindingFlags.Public | BindingFlags.Instance;

        // Doubling cannot grow a pool that was created with no capacity.
        private const int MinGrownCapacity = 4;

        private readonly Func<T> constructor;
        private T[] buffer;
        private int count;

        public int Capacity => buffer.Length;
        public int Count => count;

        /// <param name="ctor">
        /// Creates an object when the pool needs one. When omitted, <typeparamref name="T"/> must have a public
        /// parameterless constructor, which is then used.
        /// </param>
        /// <param name="cap">How many objects the pool holds before it has to grow.</param>
        /// <param name="shouldFill">Whether to <see cref="Fill"/> the pool right away.</param>
        public ObjectPool(Func<T> ctor = null, int cap = 8, bool shouldFill = false)
        {
            if (ctor == null)
            {
                ConstructorInfo ctorInfo = typeof(T).GetConstructor(ConstructorFlags, null, Type.EmptyTypes, null);
                NewExpression newExpr = Expression.New(ctorInfo, (IEnumerable<Expression>)null);
                constructor = Expression.Lambda<Func<T>>(newExpr).Compile();
            }
            else
            {
                constructor = ctor;
            }

            buffer = new T[cap];
            if (shouldFill)
            {
                Fill();
            }
        }

        /// <summary>Lets go of every idle object without doing anything to it.</summary>
        public void Clear()
        {
            Array.Clear(buffer, 0, count);
            count = 0;
        }

        /// <summary>Creates objects until the pool holds as many as its capacity.</summary>
        public void Fill()
        {
            while (count < buffer.Length)
            {
                buffer[count++] = constructor();
            }
        }

        /// <summary>Puts an object into the pool, which grows when it is full.</summary>
        public void Push(T obj)
        {
            if (count >= buffer.Length)
            {
                T[] newBuf = new T[Math.Max(count * 2, MinGrownCapacity)];
                Array.Copy(buffer, newBuf, count);
                buffer = newBuf;
            }

            buffer[count++] = obj;
        }

        /// <summary>Takes an idle object, or creates one when the pool is empty.</summary>
        public T Pop()
        {
            return count > 0 ? buffer[--count] : constructor();
        }

        /// <summary>
        /// Puts an object into the pool only while it has room, so the pool never grows. An object that is not
        /// taken stays the caller's.
        /// </summary>
        public bool TryPush(T obj)
        {
            if (count >= buffer.Length)
            {
                return false;
            }

            buffer[count++] = obj;
            return true;
        }

        /// <summary>Takes an idle object only when the pool has one, so nothing is ever created.</summary>
        public bool TryPop(out T obj)
        {
            if (count == 0)
            {
                obj = null;
                return false;
            }

            obj = buffer[--count];
            return true;
        }
    }
}
