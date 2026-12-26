using System;
using System.Security.Cryptography;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal static class StorageRecord
    {
        internal const byte Uncompressed = 0;
        internal const byte Deflate = 1;
        private const byte RecordVersion = 1;
        private const int HeaderLength = 3;
        private const int HashLength = 32;

        internal static byte[] Encode(byte formatVersion, byte compression, ReadOnlySpan<byte> payload)
        {
            int end = HeaderLength + payload.Length;
            byte[] bytes = new byte[end + HashLength];
            bytes[0] = RecordVersion;
            bytes[1] = formatVersion;
            bytes[2] = compression;
            payload.CopyTo(bytes.AsSpan(HeaderLength));

            using SHA256 hash = SHA256.Create();
            hash.ComputeHash(bytes, 0, end).CopyTo(bytes, end);
            return bytes;
        }

        internal static bool TryRead(byte[] bytes, byte compression, out byte formatVersion, out ArraySegment<byte> payload)
        {
            formatVersion = default;
            payload = default;
            int end = bytes.Length - HashLength;
            if (end < HeaderLength || bytes[0] != RecordVersion)
                return false;

            using SHA256 hash = SHA256.Create();
            if (!bytes.AsSpan(end).SequenceEqual(hash.ComputeHash(bytes, 0, end)))
                return false;
            if (bytes[1] != ContentFormat.DefaultVersion && bytes[1] != ContentFormat.CustomVersion)
                return false;
            if (bytes[2] != compression)
                return false;

            formatVersion = bytes[1];
            payload = new ArraySegment<byte>(bytes, HeaderLength, end - HeaderLength);
            return true;
        }
    }
}