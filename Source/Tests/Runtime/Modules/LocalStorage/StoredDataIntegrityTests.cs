using System;
using System.IO;
using System.Security.Cryptography;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("Behavior")]
    public sealed class StoredDataIntegrityTests : StorageTestBase
    {
        private const string Key = "current";
        private const string OtherKey = "other";

        private static void AssertValue(IPlainDataStore store, string key, int expected)
        {
            Assert.That(store.Read(key, out int value), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(value, Is.EqualTo(expected));
        }

#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        [Test]
        public void SyncFailurePreservesTheRecordAndAllowsRetry()
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            Assert.That(store.Write(Key, 10), Is.EqualTo(StoredDataWriteStatus.Done));
            string path = PlainPath(Key);
            byte[] original = File.ReadAllBytes(path);
            // /dev/null accepts writes but fsync fails with EINVAL.
            LinkTemporaryFile(path, "/dev/null");

            Assert.Throws<IOException>(() => store.Write(Key, 20));
            Assert.That(Directory.GetFileSystemEntries(Path.GetDirectoryName(path)), Does.Not.Contain(path + ".tmp"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            AssertValue(store, Key, 10);
            Assert.That(store.Write(Key, 30), Is.EqualTo(StoredDataWriteStatus.Done));
            AssertValue(store, Key, 30);
        }
#endif

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void InterruptedWritesLeaveOnlyCommittedDataVisible(bool hasOriginal, bool isComplete)
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            if (hasOriginal)
                store.Write(Key, 10);

            store.Write(OtherKey, 20);
            byte[] pending = File.ReadAllBytes(PlainPath(OtherKey));
            if (!isComplete)
                Array.Resize(ref pending, pending.Length / 2);
            string temporary = PlainPath(Key) + ".tmp";
            File.WriteAllBytes(temporary, pending);

            store = new LocalStorageManager(InstanceName).Plain;
            if (hasOriginal)
                AssertValue(store, Key, 10);
            else
                Assert.That(store.Read(Key, out int _), Is.EqualTo(StoredDataStatus.NotFound));

            Assert.That(store.Write(Key, 30), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(File.Exists(temporary), Is.False);
            store = new LocalStorageManager(InstanceName).Plain;
            AssertValue(store, Key, 30);

            File.WriteAllBytes(temporary, pending);
            Assert.That(store.Delete(Key), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(File.Exists(temporary), Is.False);
            store = new LocalStorageManager(InstanceName).Plain;
            Assert.That(store.Read(Key, out int _), Is.EqualTo(StoredDataStatus.NotFound));
            AssertValue(store, OtherKey, 20);
        }

        [Test]
        public void BlockedTemporaryPathCausesWriteAndDeleteToFailWithoutChangingRecords()
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            store.Write(Key, 10);
            store.Write(OtherKey, 20);
            Directory.CreateDirectory(PlainPath(Key) + ".tmp");

            Assert.That(() => store.Write(Key, 30), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            AssertValue(store, Key, 10);
            Assert.That(() => store.Delete(Key), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            AssertValue(store, Key, 10);
            AssertValue(store, OtherKey, 20);
        }

        [Test]
        public void BlockedRecordPathPropagatesFileErrorsAndRemovesFailedWrite()
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            store.Write(OtherKey, 20);
            string path = PlainPath(Key);
            Directory.CreateDirectory(path);

            Assert.That(() => store.Read(Key, out int _), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(() => store.Write(Key, 30), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            Assert.That(File.Exists(path + ".tmp"), Is.False);
            Assert.That(() => store.Delete(Key), Throws.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
            AssertValue(store, OtherKey, 20);
        }

        [TestCase(0, TestName = "NewerRecordVersionIsUnreadableWithValidHash")]
        [TestCase(1, TestName = "NewerDefaultFormatVersionIsUnreadableWithValidHash")]
        public void UnsupportedVersionsAreUnreadableWithValidHash(int versionOffset)
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            store.Write(Key, 10);
            string path = PlainPath(Key);
            byte[] bytes = File.ReadAllBytes(path);
            using SHA256 hash = SHA256.Create();
            int end = bytes.Length - hash.HashSize / 8;
            byte[] originalDigest = hash.ComputeHash(bytes, 0, end);
            Assert.That(new ArraySegment<byte>(bytes, end, originalDigest.Length), Is.EqualTo(originalDigest));

            bytes[versionOffset]++;
            hash.ComputeHash(bytes, 0, end).CopyTo(bytes, end);
            File.WriteAllBytes(path, bytes);

            Assert.That(store.Read(Key, out int value), Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(value, Is.Zero);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
        }

        [TestCase("record version")]
        [TestCase("hash")]
        [TestCase("content")]
        [TestCase("truncated")]
        [TestCase("empty")]
        public void DamagedRecordsRemainUnreadableUntilReplacedOrDeleted(string damage)
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            store.Write(Key, 10);
            store.Write(OtherKey, 20);
            string path = PlainPath(Key);
            byte[] bytes = File.ReadAllBytes(path);
            switch (damage)
            {
                case "record version":
                    bytes[0] ^= 1;
                    break;
                case "hash":
                    bytes[bytes.Length - 1] ^= 1;
                    break;
                case "content":
                    bytes[4] ^= 1;
                    break;
                case "truncated":
                    Array.Resize(ref bytes, bytes.Length - 1);
                    break;
                case "empty":
                    bytes = Array.Empty<byte>();
                    break;
            }

            File.WriteAllBytes(path, bytes);
            Assert.That(store.Read(Key, out int value), Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(value, Is.Zero);
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
            AssertValue(store, OtherKey, 20);

            Assert.That(store.Write(Key, 30), Is.EqualTo(StoredDataWriteStatus.Done));
            AssertValue(store, Key, 30);
            File.WriteAllBytes(path, bytes);
            Assert.That(store.Delete(Key), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(store.Read(Key, out int _), Is.EqualTo(StoredDataStatus.NotFound));
            AssertValue(store, OtherKey, 20);
        }
    }
}