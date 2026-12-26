#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class AndroidRecordStore : IRecordStore
    {
        private const string Provider = "AndroidKeyStore";
        private const int EncryptMode = 1;
        private const int DecryptMode = 2;
        private const byte Version = 1;
        private const int IvLength = 12;
        private const int TagLength = 16;
        private const int HeaderLength = 1 + IvLength;

        private static string GetNoBackupPath()
        {
            using AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            using AndroidJavaObject directory = activity.Call<AndroidJavaObject>("getNoBackupFilesDir");
            return directory.Call<string>("getAbsolutePath");
        }

        private static string KeyAlias(string name)
        {
            return "Blanketmen.Hypnos.LocalStorage:" + name;
        }

        private static AndroidJavaObject OpenKeyStore()
        {
            using AndroidJavaClass type = new AndroidJavaClass("java.security.KeyStore");
            AndroidJavaObject store = type.CallStatic<AndroidJavaObject>("getInstance", Provider);
            try
            {
                store.Call("load", null, null);
                return store;
            }
            catch
            {
                store.Dispose();
                throw;
            }
        }

        private static sbyte[] ToJavaBytes(byte[] bytes, int offset, int length)
        {
            sbyte[] result = new sbyte[length];
            Buffer.BlockCopy(bytes, offset, result, 0, length);
            return result;
        }

        private static byte[] FromJavaBytes(sbyte[] bytes, int offset = 0)
        {
            byte[] result = new byte[offset + bytes.Length];
            Buffer.BlockCopy(bytes, 0, result, offset, bytes.Length);
            return result;
        }

        private static AndroidJavaObject CreateCipher()
        {
            using AndroidJavaClass type = new AndroidJavaClass("javax.crypto.Cipher");
            return type.CallStatic<AndroidJavaObject>("getInstance", "AES/GCM/NoPadding");
        }

        private static bool IsJavaException(AndroidJavaException error, string type)
        {
            return error.Message == type || error.Message.StartsWith(type + ":", StringComparison.Ordinal);
        }

        private static bool IsInvalidKey(AndroidJavaException error)
        {
            return IsJavaException(error, "android.security.keystore.KeyPermanentlyInvalidatedException")
                || IsJavaException(error, "java.security.UnrecoverableKeyException");
        }

        private static byte[] Encrypt(AndroidJavaObject secret, byte[] bytes)
        {
            using AndroidJavaObject cipher = CreateCipher();
            cipher.Call("init", EncryptMode, secret);
            sbyte[] iv = cipher.Call<sbyte[]>("getIV");
            if (iv.Length != IvLength)
                throw new InvalidOperationException("Unexpected Android Keystore IV length.");

            sbyte[] ciphertext = cipher.Call<sbyte[]>("doFinal", ToJavaBytes(bytes, 0, bytes.Length));
            byte[] file = FromJavaBytes(ciphertext, HeaderLength);
            file[0] = Version;
            Buffer.BlockCopy(iv, 0, file, 1, iv.Length);
            return file;
        }

        private readonly string alias;
        private readonly FileRecordStore files;

        internal AndroidRecordStore(string name)
        {
            alias = KeyAlias(name);
            string directory = StorageNames.InstanceDirectory(GetNoBackupPath(), name);
            files = new FileRecordStore(Path.Combine(directory, "Protected"));
        }

        public StoredDataStatus Read(string key, out byte[] bytes)
        {
            bytes = null;
            StoredDataStatus status = files.Read(key, out byte[] file);
            if (status != StoredDataStatus.Found)
                return status;
            if (file.Length < HeaderLength + TagLength || file[0] != Version)
                return StoredDataStatus.Unreadable;

            using AndroidJavaObject store = OpenKeyStore();
            try
            {
                using AndroidJavaObject secret = store.Call<AndroidJavaObject>("getKey", alias, null);
                if (secret == null)
                    return StoredDataStatus.Unreadable;

                sbyte[] iv = ToJavaBytes(file, 1, IvLength);
                using AndroidJavaObject parameters = new AndroidJavaObject("javax.crypto.spec.GCMParameterSpec", TagLength * 8, iv);
                using AndroidJavaObject cipher = CreateCipher();
                cipher.Call("init", DecryptMode, secret, parameters);
                sbyte[] ciphertext = ToJavaBytes(file, HeaderLength, file.Length - HeaderLength);
                bytes = FromJavaBytes(cipher.Call<sbyte[]>("doFinal", ciphertext));
                return StoredDataStatus.Found;
            }
            catch (AndroidJavaException error) when (IsInvalidKey(error) || IsJavaException(error, "javax.crypto.AEADBadTagException"))
            {
                return StoredDataStatus.Unreadable;
            }
        }

        public StoredDataWriteStatus Write(string key, byte[] bytes)
        {
            using AndroidJavaObject store = OpenKeyStore();
            byte[] file;
            try
            {
                using AndroidJavaObject secret = store.Call<AndroidJavaObject>("getKey", alias, null) ?? GenerateKey();
                file = Encrypt(secret, bytes);
            }
            catch (AndroidJavaException error) when (IsInvalidKey(error))
            {
                store.Call("deleteEntry", alias);
                using AndroidJavaObject secret = GenerateKey();
                file = Encrypt(secret, bytes);
            }

            return files.Write(key, file);
        }

        public StoredDataWriteStatus Delete(string key)
        {
            return files.Delete(key);
        }

        private AndroidJavaObject GenerateKey()
        {
            using AndroidJavaClass properties = new AndroidJavaClass("android.security.keystore.KeyProperties");
            int purposes = properties.GetStatic<int>("PURPOSE_ENCRYPT") | properties.GetStatic<int>("PURPOSE_DECRYPT");
            using AndroidJavaObject builder = new AndroidJavaObject("android.security.keystore.KeyGenParameterSpec$Builder", alias, purposes);
            builder.Call<AndroidJavaObject>("setKeySize", 256).Dispose();
            builder.Call<AndroidJavaObject>("setBlockModes", (object)new[] { "GCM" }).Dispose();
            builder.Call<AndroidJavaObject>("setEncryptionPaddings", (object)new[] { "NoPadding" }).Dispose();
            using AndroidJavaObject parameters = builder.Call<AndroidJavaObject>("build");
            using AndroidJavaClass type = new AndroidJavaClass("javax.crypto.KeyGenerator");
            using AndroidJavaObject generator = type.CallStatic<AndroidJavaObject>("getInstance", "AES", Provider);
            generator.Call("init", parameters);
            return generator.Call<AndroidJavaObject>("generateKey");
        }
    }
}
#endif