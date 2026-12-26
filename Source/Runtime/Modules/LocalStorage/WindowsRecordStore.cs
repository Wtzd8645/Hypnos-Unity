#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal sealed class WindowsRecordStore : IRecordStore
    {
        private const byte Version = 1;
        private const int HashLength = 32;
        private const int HeaderLength = 1 + HashLength;
        private const int CryptProtectUiForbidden = 1;
        private const int InvalidData = 13;
        private const int InvalidParameter = 87;
        private const int BadKeyState = unchecked((int)0x8009000B);

        [StructLayout(LayoutKind.Sequential)]
        private struct DataBlob
        {
            public int length;
            public IntPtr data;
        }

        private readonly struct PinnedBlob : IDisposable
        {
            private readonly GCHandle handle;
            internal readonly DataBlob blob;

            internal PinnedBlob(byte[] bytes, int offset = 0)
            {
                handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                blob = new DataBlob { length = bytes.Length - offset, data = handle.AddrOfPinnedObject() + offset };
            }

            public void Dispose() => handle.Free();
        }

        [DllImport("crypt32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptProtectData(in DataBlob input, IntPtr description, in DataBlob entropy,
            IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

        [DllImport("crypt32.dll", ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CryptUnprotectData(in DataBlob input, IntPtr description, in DataBlob entropy,
            IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern IntPtr LocalFree(IntPtr memory);

        // DPAPI can accept some damaged blobs or report errors unrelated to corruption.
        private static byte[] ComputeCiphertextHash(byte[] file)
        {
            using SHA256 hash = SHA256.Create();
            return hash.ComputeHash(file, HeaderLength, file.Length - HeaderLength);
        }

        private static byte[] CopyAndFree(DataBlob output, int offset)
        {
            try
            {
                byte[] bytes = new byte[offset + output.length];
                Marshal.Copy(output.data, bytes, offset, output.length);
                return bytes;
            }
            finally
            {
                LocalFree(output.data);
            }
        }

        private readonly string name;
        private readonly FileRecordStore files;

        internal WindowsRecordStore(string name, string directory)
        {
            this.name = name;
            files = new FileRecordStore(directory);
        }

        public StoredDataStatus Read(string key, out byte[] bytes)
        {
            bytes = null;
            StoredDataStatus status = files.Read(key, out byte[] file);
            if (status != StoredDataStatus.Found)
                return status;
            if (file.Length <= HeaderLength || file[0] != Version ||
                !file.AsSpan(1, HashLength).SequenceEqual(ComputeCiphertextHash(file)))
                return StoredDataStatus.Unreadable;

            bytes = Decrypt(key, file, HeaderLength);
            return bytes == null ? StoredDataStatus.Unreadable : StoredDataStatus.Found;
        }

        public StoredDataWriteStatus Write(string key, byte[] bytes)
        {
            byte[] file = Encrypt(key, bytes, HeaderLength);
            file[0] = Version;
            ComputeCiphertextHash(file).CopyTo(file, 1);
            return files.Write(key, file);
        }

        public StoredDataWriteStatus Delete(string key)
        {
            return files.Delete(key);
        }

        private byte[] Encrypt(string key, byte[] bytes, int prefixLength)
        {
            using PinnedBlob input = new PinnedBlob(bytes);
            using PinnedBlob entropy = PinEntropy(key);
            if (!CryptProtectData(in input.blob, IntPtr.Zero, in entropy.blob,
                IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out DataBlob output))
                throw new Win32Exception(Marshal.GetLastWin32Error());
            return CopyAndFree(output, prefixLength);
        }

        private byte[] Decrypt(string key, byte[] bytes, int offset)
        {
            using PinnedBlob input = new PinnedBlob(bytes, offset);
            using PinnedBlob entropy = PinEntropy(key);
            if (CryptUnprotectData(in input.blob, IntPtr.Zero, in entropy.blob,
                IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out DataBlob output))
                return CopyAndFree(output, 0);

            int code = Marshal.GetLastWin32Error();
            if (code == InvalidData || code == InvalidParameter || code == BadKeyState)
                return null;
            throw new Win32Exception(code);
        }

        private PinnedBlob PinEntropy(string key)
        {
            return new PinnedBlob(System.Text.Encoding.ASCII.GetBytes(name + ":" + key));
        }
    }
}
#endif