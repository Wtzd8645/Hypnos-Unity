#if UNITY_IOS && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class KeychainRecordStore : IRecordStore
    {
        private const int DiskFull = -34;
        private const int ItemNotFound = -25300;
        private const int InteractionNotAllowed = -25308;

        [DllImport("__Internal")]
        private static extern int HypnosKeychainRead(string service, string key, out IntPtr record, out IntPtr data, out int length);

        [DllImport("__Internal")]
        private static extern int HypnosKeychainWrite(string service, string key, byte[] bytes, int length);

        [DllImport("__Internal")]
        private static extern int HypnosKeychainDelete(string service, string key);

        [DllImport("__Internal")]
        private static extern void CFRelease(IntPtr value);

        private static StoredDataWriteStatus WriteStatus(int status)
        {
            return status switch
            {
                0 => StoredDataWriteStatus.Done,
                InteractionNotAllowed => StoredDataWriteStatus.Unavailable,
                _ => throw new InvalidOperationException($"Keychain operation failed (OSStatus {status}).")
            };
        }

        private readonly string service;

        internal KeychainRecordStore(string appIdentifier, string name)
        {
            service = appIdentifier + ":Hypnos.LocalStorage:" + name;
        }

        public StoredDataStatus Read(string key, out byte[] bytes)
        {
            bytes = null;
            int status = HypnosKeychainRead(service, key, out IntPtr record, out IntPtr data, out int length);
            try
            {
                switch (status)
                {
                    case 0:
                        if (length == 0)
                            return StoredDataStatus.Unreadable;

                        bytes = new byte[length];
                        Marshal.Copy(data, bytes, 0, length);
                        return StoredDataStatus.Found;
                    case ItemNotFound:
                        return StoredDataStatus.NotFound;
                    case InteractionNotAllowed:
                        return StoredDataStatus.Unavailable;
                    default:
                        throw new InvalidOperationException($"Keychain operation failed (OSStatus {status}).");
                }
            }
            finally
            {
                if (record != IntPtr.Zero)
                    CFRelease(record);
            }
        }

        public StoredDataWriteStatus Write(string key, byte[] bytes)
        {
            int status = HypnosKeychainWrite(service, key, bytes, bytes.Length);
            return status == DiskFull ? StoredDataWriteStatus.InsufficientSpace : WriteStatus(status);
        }

        public StoredDataWriteStatus Delete(string key)
        {
            int status = HypnosKeychainDelete(service, key);
            return status == ItemNotFound ? StoredDataWriteStatus.Done : WriteStatus(status);
        }
    }
}
#endif