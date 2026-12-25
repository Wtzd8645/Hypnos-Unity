#if UNITY_EDITOR_WIN || ((UNITY_STANDALONE_WIN || UNITY_ANDROID) && !UNITY_EDITOR)
using System;
using System.IO;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("Behavior")]
    public sealed class ProtectedDataTests : StorageTestBase
    {
        private const string Key = "current";
        private const string Secret = "A recognizable protected value that must never appear in the file. 0123456789";

        private IProtectedDataStore store;
        private string path;

        [SetUp]
        public void WriteProtectedValue()
        {
            store = new LocalStorageManager(InstanceName).Protected;
            Assert.That(store.Write(Key, Secret), Is.EqualTo(StoredDataWriteStatus.Done));
            path = ProtectedPath(Key);
        }

        [Test]
        public void ProtectedFilesDoNotContainTheOriginalText()
        {
            byte[] bytes = File.ReadAllBytes(path);
            Assert.That(bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(Secret)), Is.Negative);
            Assert.That(bytes.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes(Secret)), Is.Negative);
            Assert.That(bytes.AsSpan().IndexOf(System.Text.Encoding.BigEndianUnicode.GetBytes(Secret)), Is.Negative);
            Assert.That(store.Read(Key, out string value), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(value, Is.EqualTo(Secret));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DamagedProtectedFilesAreUnreadableAndCanBeReplaced(bool isTruncated)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (isTruncated)
            {
                Array.Resize(ref bytes, bytes.Length - 1);
                File.WriteAllBytes(path, bytes);
                AssertUnreadable(bytes);
            }
            else
            {
                for (int offset = 0; offset < bytes.Length; offset++)
                {
                    bytes[offset] ^= 1;
                    File.WriteAllBytes(path, bytes);
                    AssertUnreadable(bytes, offset);
                    bytes[offset] ^= 1;
                }
            }

            AssertCanReplace();
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        [Test]
        public void LosingTheKeystoreKeyLeavesTheRecordUnreadableUntilReplaced()
        {
            byte[] original = File.ReadAllBytes(path);
            DeleteKeystoreKey(InstanceName);
            AssertUnreadable(original);
            AssertCanReplace();
        }
#endif

        private void AssertUnreadable(byte[] original, int? offset = null)
        {
            string message = offset.HasValue ? $"Changed byte at offset {offset}." : null;
            Assert.That(store.Read(Key, out string missing), Is.EqualTo(StoredDataStatus.Unreadable), message);
            Assert.That(missing, Is.Null, message);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original), message);
        }

        private void AssertCanReplace()
        {
            Assert.That(store.Write(Key, "replacement"), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(store.Read(Key, out string value), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(value, Is.EqualTo("replacement"));
        }
    }
}
#endif