using System;
using System.IO;
using System.Runtime.InteropServices;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    [Category("ConstraintCheck")]
    public sealed class StoredDataIntegrityConstraintTests : StorageTestBase
    {
        private const string Key = "current";

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkW(string newPath, string existingPath, IntPtr securityAttributes);
#elif UNITY_EDITOR || (!UNITY_ANDROID && !UNITY_IOS)
        [DllImport("libc", EntryPoint = "link", SetLastError = true)]
        private static extern int Link(string existingPath, string newPath);
#endif

#if UNITY_EDITOR || (!UNITY_ANDROID && !UNITY_IOS)
        [Test]
        public void OverwritingReplacesTheFileWithoutChangingItsPreviousHardLink()
        {
            IPlainDataStore store = new LocalStorageManager(InstanceName).Plain;
            Assert.That(store.Write(Key, 10), Is.EqualTo(StoredDataWriteStatus.Done));
            string path = PlainPath(Key);
            string link = path + ".link";
            byte[] original = File.ReadAllBytes(path);
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            bool isLinked = CreateHardLinkW(link, path, IntPtr.Zero);
#else
            bool isLinked = Link(path, link) == 0;
#endif
            Assert.That(isLinked, Is.True, $"Hard link failed with error {Marshal.GetLastWin32Error()}.");

            Assert.That(store.Write(Key, 20), Is.EqualTo(StoredDataWriteStatus.Done));
            Assert.That(store.Read(Key, out int value), Is.EqualTo(StoredDataStatus.Found));
            Assert.That(value, Is.EqualTo(20));
            Assert.That(File.ReadAllBytes(link), Is.EqualTo(original));
        }
#endif

        [TestCase(39, true)]
        [TestCase(112, true)]
        [TestCase(5, false)]
        public void OnlyDiskFullErrorsIndicateInsufficientSpace(int errorCode, bool isInsufficientSpace)
        {
            IOException error = new IOException("Write failed", unchecked((int)0x80070000) | errorCode);
            Assert.That(StorageFileSystem.IsInsufficientSpace(error), Is.EqualTo(isInsufficientSpace));
        }
    }
}