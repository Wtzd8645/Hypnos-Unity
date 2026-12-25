using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Blanketmen.Hypnos.Serialization;
using UnityEngine.Scripting;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Serializable, Preserve]
    internal sealed class TestSerializer : ISerializer
    {
        internal readonly List<int> threads = new List<int>();
        internal byte[] received;
        internal bool shouldWriteNull;
        internal bool shouldReadNull;
        internal Exception writeError;
        internal Exception readError;

        public byte[] Serialize<T>(T obj)
        {
            threads.Add(Thread.CurrentThread.ManagedThreadId);
            if (writeError != null)
                throw writeError;
            if (shouldWriteNull)
                return null;

            // Returning the original buffer exposes writes that fail to capture it immediately.
            return obj is byte[] bytes ? bytes : System.Text.Encoding.UTF8.GetBytes(Convert.ToString(obj, CultureInfo.InvariantCulture));
        }

        public T Deserialize<T>(byte[] data)
        {
            threads.Add(Thread.CurrentThread.ManagedThreadId);
            received = data;
            if (readError != null)
                throw readError;
            if (shouldReadNull)
                return default;
            if (typeof(T) == typeof(byte[]))
                return (T)(object)data;
            return (T)Convert.ChangeType(System.Text.Encoding.UTF8.GetString(data), typeof(T), CultureInfo.InvariantCulture);
        }
    }
}