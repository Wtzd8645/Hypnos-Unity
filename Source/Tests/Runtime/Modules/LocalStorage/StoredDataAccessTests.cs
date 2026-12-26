using System;
using System.IO;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("Behavior")]
    public sealed class StoredDataAccessTests : StorageTestBase
    {
        private static StoredDataStatus Read<T>(LocalStorageManager manager, bool isProtected, string key, out T value)
        {
            return isProtected ? manager.Protected.Read(key, out value) : manager.Plain.Read(key, out value);
        }

        private static StoredDataWriteStatus Write(LocalStorageManager manager, bool isProtected, string key, string value)
        {
            return isProtected ? manager.Protected.Write(key, value) : manager.Plain.Write(key, value);
        }

        private static StoredDataWriteStatus Delete(LocalStorageManager manager, bool isProtected, string key)
        {
            return isProtected ? manager.Protected.Delete(key) : manager.Plain.Delete(key);
        }

        private static void AssertValue(LocalStorageManager manager, bool isProtected, string key, string expected)
        {
            Assert.That(Read(manager, isProtected, key, out string value), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(value, Is.EqualTo(expected));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void WritesReplacementsAndDeletionsSurviveReopening(bool isProtected)
        {
            LocalStorageManager manager = new LocalStorageManager(InstanceName);
            Assert.That(Write(manager, isProtected, "key", "original"), Is.EqualTo(StoredDataWriteStatus.Done));
            AssertValue(manager, isProtected, "key", "original");
            manager = new LocalStorageManager(InstanceName);
            AssertValue(manager, isProtected, "key", "original");
            Assert.That(Write(manager, isProtected, "key", "new"), Is.EqualTo(StoredDataWriteStatus.Done));
            manager = new LocalStorageManager(InstanceName);
            AssertValue(manager, isProtected, "key", "new");
            Assert.That(Delete(manager, isProtected, "key"), Is.EqualTo(StoredDataWriteStatus.Done));
            manager = new LocalStorageManager(InstanceName);
            Assert.That(Read(manager, isProtected, "key", out string missing), Is.EqualTo(StoredDataStatus.NotFound));
            Assert.That(missing, Is.Null);
            Assert.That(Delete(manager, isProtected, "key"), Is.EqualTo(StoredDataWriteStatus.Done));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void FailedReadsAndNullWritesPreserveTheRecord(bool isProtected)
        {
            LocalStorageManager manager = new LocalStorageManager(InstanceName);
            Write(manager, isProtected, "key", "original");
            Assert.That(Read(manager, isProtected, "key", out int number), Is.EqualTo(StoredDataStatus.Unreadable));
            Assert.That(number, Is.Zero);
            AssertValue(manager, isProtected, "key", "original");
            Assert.Throws<ArgumentNullException>(() => Write(manager, isProtected, "key", null));
            AssertValue(manager, isProtected, "key", "original");
        }

#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        [TestCase(false)]
        [TestCase(true)]
        public void InsufficientSpacePreservesTheRecordAndAllowsRetry(bool isProtected)
        {
            LocalStorageManager manager = new LocalStorageManager(InstanceName);
            Assert.That(Write(manager, isProtected, "key", "original"), Is.EqualTo(StoredDataWriteStatus.Done));
            string path = isProtected ? ProtectedPath("key") : PlainPath("key");
            byte[] original = File.ReadAllBytes(path);
            LinkTemporaryFile(path, "/dev/full");

            Assert.That(Write(manager, isProtected, "key", "failed"), Is.EqualTo(StoredDataWriteStatus.InsufficientSpace));
            Assert.That(Directory.GetFileSystemEntries(Path.GetDirectoryName(path)), Does.Not.Contain(path + ".tmp"));
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(original));
            AssertValue(manager, isProtected, "key", "original");
            Assert.That(Write(manager, isProtected, "key", "retry"), Is.EqualTo(StoredDataWriteStatus.Done));
            AssertValue(manager, isProtected, "key", "retry");
        }
#endif

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        [TestCase("a/b")]
        [TestCase("a\\b")]
        [TestCase("漢")]
        [TestCase("a\n")]
        [TestCase("a:")]
        public void InvalidNamesAndKeysAreRejectedWithoutChangingRecords(string invalid)
        {
            Assert.Throws<ArgumentException>(() => new LocalStorageManager(invalid));
            AssertInvalidKey(invalid);
        }

        [Test]
        public void OverlongNamesAndKeysAreRejectedWithoutChangingRecords()
        {
            Assert.Throws<ArgumentException>(() => new LocalStorageManager(new string('x', 65)));
            AssertInvalidKey(new string('x', 129));
        }

        private void AssertInvalidKey(string invalid)
        {
            LocalStorageManager manager = new LocalStorageManager(InstanceName);
            foreach (bool isProtected in new[] { false, true })
            {
                Write(manager, isProtected, "key", "original");
                Assert.Throws<ArgumentException>(() => Read(manager, isProtected, invalid, out string _));
                Assert.Throws<ArgumentException>(() => Write(manager, isProtected, invalid, "error"));
                Assert.Throws<ArgumentException>(() => Delete(manager, isProtected, invalid));
                AssertValue(manager, isProtected, "key", "original");
            }
        }

        [Test]
        public void InstancesStoresAndCaseSensitiveKeysStayInsideSeparateDirectories()
        {
            string suffix = InstanceName.PadRight(63, 'Z');
            string[] names = { "a" + suffix, "A" + suffix, "CON", ".", ".." };
            string[] keys = { "k", "K", "CON", ".", "..", "a-_.09".PadRight(128, 'Y') };
            string root = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "LocalStorage"));
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (!root.StartsWith(@"\\", StringComparison.Ordinal))
                root = @"\\?\" + root;
#endif
            foreach (string name in names)
            {
                string directory = TrackDirectory(name, keys);
                Assert.That(Directory.GetParent(directory).FullName, Is.EqualTo(root));
                LocalStorageManager manager = new LocalStorageManager(name);
                foreach (string key in keys)
                {
                    Assert.That(manager.Plain.Read(key, out string _), Is.EqualTo(StoredDataStatus.NotFound));
                    Assert.That(manager.Protected.Read(key, out string _), Is.EqualTo(StoredDataStatus.NotFound));
                    manager.Plain.Write(key, name + "/plain/" + key);
                    manager.Protected.Write(key, name + "/protected/" + key);
                }
                string[] files = Directory.GetFiles(directory, "*", SearchOption.AllDirectories);
#if UNITY_ANDROID && !UNITY_EDITOR
                Assert.That(files.Length, Is.EqualTo(keys.Length));
                string protectedDirectory = ProtectedDirectory(name);
                Assert.That(Directory.GetParent(protectedDirectory).FullName,
                    Is.EqualTo(Path.Combine(GetNoBackupPath(), "LocalStorage")));
                Assert.That(Directory.GetFiles(protectedDirectory, "*", SearchOption.AllDirectories).Length, Is.EqualTo(keys.Length));
#elif UNITY_IOS && !UNITY_EDITOR
                Assert.That(files.Length, Is.EqualTo(keys.Length));
#else
                Assert.That(files.Length, Is.EqualTo(2 * keys.Length));
#endif
            }
            foreach (string name in names)
            {
                LocalStorageManager manager = new LocalStorageManager(name);
                foreach (string key in keys)
                {
                    AssertValue(manager, false, key, name + "/plain/" + key);
                    AssertValue(manager, true, key, name + "/protected/" + key);
                }
            }
        }
    }
}