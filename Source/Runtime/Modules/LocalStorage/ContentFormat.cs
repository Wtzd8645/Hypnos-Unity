using System;
using System.IO;
using Blanketmen.Hypnos.Serialization;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class ContentFormat
    {
        internal const byte CustomVersion = 0;
        internal const byte DefaultVersion = 1;

        private readonly ISerializer serializer;

        internal byte Version => serializer == null ? DefaultVersion : CustomVersion;

        internal ContentFormat(ISerializer serializer)
        {
            this.serializer = serializer;
        }

        internal void Validate<T>()
        {
            if (serializer == null)
                DefaultFormat.Validate(typeof(T));
        }

        internal byte[] Serialize<T>(T value)
        {
            if (value == null)
                throw new ArgumentNullException(nameof(value));

            if (serializer != null)
                return serializer.Serialize(value) ?? throw new InvalidOperationException("A serializer returned null bytes.");

            Validate<T>();
            return DefaultFormat.Serialize(value);
        }

        internal bool TryDeserialize<T>(byte version, byte[] bytes, out T value)
        {
            if (version == DefaultVersion)
            {
                // A custom serializer may support types that older default records cannot represent.
                if (serializer != null)
                {
                    try
                    {
                        DefaultFormat.Validate(typeof(T));
                    }
                    catch (NotSupportedException)
                    {
                        value = default;
                        return false;
                    }
                }
                return DefaultFormat.TryDeserialize(bytes, out value);
            }

            value = default;
            if (version != CustomVersion || serializer == null)
                return false;

            try
            {
                value = serializer.Deserialize<T>(bytes);
                return value != null;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }
    }
}