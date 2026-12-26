using System.IO;
using Blanketmen.Hypnos.Serialization;
using UnityEngine;

namespace Blanketmen.Hypnos.LocalStorage
{
    /// <summary>
    /// Create and use on Unity's main thread. Use one instance per case-sensitive name at a time.
    /// Reuse the name across launches to access previously stored data.
    /// </summary>
    /// <remarks>
    /// The default format accepts bool, char, float, double, signed and unsigned 8/16/32/64-bit
    /// integers, enums, valid UTF-16 strings, one-dimensional arrays, lists and custom classes
    /// or structs. Mark custom types with [Serializable] and [Preserve]. On a type, [Preserve]
    /// keeps the type and its default constructor but does not preserve its fields. Mark each
    /// stored field with [Preserve] or preserve the fields in link.xml to prevent IL2CPP stripping.
    /// Classes must be concrete with a parameterless constructor. The default format throws
    /// <see cref="System.NotSupportedException"/> for classes derived directly or indirectly
    /// from any .NET library class other than object, including List&lt;T&gt;.
    /// Only public or [SerializeField] instance fields are stored, excluding readonly and
    /// [NonSerialized] fields. Use exact declared types and at most ten nested objects or
    /// collections, including the root. Use a custom serializer for other types.
    /// </remarks>
    public sealed class LocalStorageManager
    {
        private static IRecordStore CreateProtectedStore(string name, string directory)
        {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            return new WindowsRecordStore(name, Path.Combine(directory, "Protected"));
#elif UNITY_ANDROID && !UNITY_EDITOR
            return new AndroidRecordStore(name);
#elif UNITY_IOS && !UNITY_EDITOR
            return new KeychainRecordStore(Application.identifier, name);
#else
            return new FileRecordStore(Path.Combine(directory, "Protected"));
#endif
        }

        public IPlainDataStore Plain { get; }

        /// <summary>
        /// Uses DPAPI for the current Windows user, Android Keystore (API 23+) or iOS Keychain.
        /// Other platforms, including macOS and Linux Editors, store unencrypted files.
        /// </summary>
        public IProtectedDataStore Protected { get; }

        /// <summary>Finish all save operations before reusing the instance name.</summary>
        public IGameSaveStore Saves { get; }

        /// <summary>
        /// Omitted serializers use the default format. Existing default records remain readable
        /// after switching to a custom serializer. Serializers run on the main thread, one call at a time.
        /// Serialize must return non-null bytes or the store throws <see cref="System.InvalidOperationException"/>.
        /// Deserialize receives those bytes and can signal unreadable input by throwing
        /// <see cref="InvalidDataException"/> or returning null. Other exceptions propagate to the caller.
        /// </summary>
        /// <param name="name">One to 64 ASCII letters, digits, periods, underscores or hyphens.</param>
        /// <param name="plainSerializer">Serializer for plain data.</param>
        /// <param name="protectedSerializer">Serializer for protected data.</param>
        /// <param name="saveSerializer">Serializer for both game save contents and summaries.</param>
        public LocalStorageManager(string name, ISerializer plainSerializer = null,
            ISerializer protectedSerializer = null, ISerializer saveSerializer = null)
        {
            string directory = StorageNames.InstanceDirectory(EnvironmentManager.PersistentDataPath, name);
            Plain = new StoredDataStore(new FileRecordStore(Path.Combine(directory, "Plain")), new ContentFormat(plainSerializer));
            Protected = new StoredDataStore(CreateProtectedStore(name, directory), new ContentFormat(protectedSerializer));
            Saves = new GameSaveStore(Path.Combine(directory, "Saves"), new ContentFormat(saveSerializer));
        }
    }
}