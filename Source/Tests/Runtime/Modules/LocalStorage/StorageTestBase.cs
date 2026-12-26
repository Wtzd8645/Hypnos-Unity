using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using Blanketmen.Hypnos.LocalStorage;
using NUnit.Framework;
using UnityEngine;

namespace Blanketmen.Hypnos.Tests.LocalStorage
{
    public abstract class StorageTestBase
    {
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
        [DllImport("libc", EntryPoint = "symlink", SetLastError = true)]
        private static extern int CreateSymbolicLink(string target, string link);

        protected static void LinkTemporaryFile(string path, string target)
        {
            if (CreateSymbolicLink(target, path + ".tmp") != 0)
                Assert.Fail($"Could not create link to {target} (errno {Marshal.GetLastWin32Error()}).");
        }
#endif

        protected static string ProtectedDirectory(string name)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return StorageNames.InstanceDirectory(GetNoBackupPath(), name);
#else
            return StorageNames.InstanceDirectory(Application.persistentDataPath, name);
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        protected static string GetNoBackupPath()
        {
            using AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using AndroidJavaObject directory = activity.Call<AndroidJavaObject>("getNoBackupFilesDir");
            return directory.Call<string>("getAbsolutePath");
        }

        protected static void DeleteKeystoreKey(string name)
        {
            using AndroidJavaClass type = new AndroidJavaClass("java.security.KeyStore");
            using AndroidJavaObject store = type.CallStatic<AndroidJavaObject>("getInstance", "AndroidKeyStore");
            store.Call("load", null, null);
            store.Call("deleteEntry", "Blanketmen.Hypnos.LocalStorage:" + name);
        }
#endif

        private readonly List<Action> cleanup = new List<Action>();

        protected string InstanceName { get; private set; }

        [SetUp]
        public void SetUp()
        {
            InstanceName = Guid.NewGuid().ToString("N");
            TrackDirectory(InstanceName, "key");
        }

        protected string PlainPath(string key)
        {
            string directory = StorageNames.InstanceDirectory(Application.persistentDataPath, InstanceName);
            return Path.Combine(directory, "Plain", StorageNames.KeyFileName(key));
        }

        protected string ProtectedPath(string key)
        {
            return Path.Combine(ProtectedDirectory(InstanceName), "Protected", StorageNames.KeyFileName(key));
        }

        protected string SavePath(string name, string directory = null)
        {
            directory ??= StorageNames.InstanceDirectory(Application.persistentDataPath, InstanceName);
            return Path.Combine(directory, "Saves", StorageNames.EncodeName(name));
        }

        protected string TrackDirectory(string name, params string[] keys)
        {
            string directory = StorageNames.InstanceDirectory(Application.persistentDataPath, name);
            TrackFiles(directory);
#if UNITY_ANDROID && !UNITY_EDITOR
            TrackFiles(ProtectedDirectory(name));
            using AndroidJavaClass type = new AndroidJavaClass("java.security.KeyStore");
            using AndroidJavaObject store = type.CallStatic<AndroidJavaObject>("getInstance", "AndroidKeyStore");
            store.Call("load", null, null);
            Assert.That(store.Call<bool>("containsAlias", "Blanketmen.Hypnos.LocalStorage:" + name), Is.False);
            cleanup.Add(() => DeleteKeystoreKey(name));
#elif UNITY_IOS && !UNITY_EDITOR
            IProtectedDataStore store = new LocalStorageManager(name).Protected;
            foreach (string key in keys)
            {
                Assert.That(store.Read<string>(key, out _), Is.EqualTo(StoredDataStatus.NotFound));
                cleanup.Add(() => Assert.That(store.Delete(key), Is.EqualTo(StoredDataWriteStatus.Done)));
            }
#endif
            return directory;
        }

        private void TrackFiles(string directory)
        {
            Assert.That(Directory.Exists(directory), Is.False, "The instance is already in use.");
            cleanup.Add(() =>
            {
                if (Directory.Exists(directory))
                    Directory.Delete(directory, true);
            });
        }

        [TearDown]
        public void TearDown()
        {
            List<Exception> failures = new List<Exception>();
            foreach (Action action in cleanup)
            {
                try
                {
                    action();
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            }
            cleanup.Clear();
            if (failures.Count > 0)
                throw new AggregateException(failures);
        }
    }
}