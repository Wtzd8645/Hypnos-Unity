using System;
using System.IO;
using System.Security.Cryptography;

namespace Blanketmen.Hypnos.LocalStorage
{
    internal static class StorageNames
    {
        private const string HexDigits = "0123456789ABCDEF";

        internal static void ValidateKey(string key)
        {
            if (!IsValid(key, 128))
                throw new ArgumentException("Invalid storage key.", nameof(key));
        }

        private static bool IsValid(string name, int limit)
        {
            if (string.IsNullOrEmpty(name) || name.Length > limit)
                return false;

            foreach (char c in name)
            {
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9'
                    || c == '.' || c == '_' || c == '-'))
                    return false;
            }

            return true;
        }

        internal static string InstanceDirectory(string root, string name)
        {
            string directory = Path.Combine(root, "LocalStorage", EncodeName(name));
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            directory = Path.GetFullPath(directory);
            if (!directory.StartsWith(@"\\", StringComparison.Ordinal))
                directory = @"\\?\" + directory;
#endif
            return directory;
        }

        internal static string EncodeName(string name)
        {
            if (!IsValid(name, 64))
                throw new ArgumentException("Invalid storage name.", nameof(name));

            return ToHex(System.Text.Encoding.ASCII.GetBytes(name));
        }

        internal static bool TryDecodeName(string encoded, out string name)
        {
            name = null;
            if (encoded == null || encoded.Length % 2 != 0)
                return false;

            char[] decoded = new char[encoded.Length / 2];
            for (int i = 0; i < decoded.Length; i++)
            {
                int high = HexDigits.IndexOf(encoded[i * 2]);
                int low = HexDigits.IndexOf(encoded[i * 2 + 1]);
                if (high < 0 || low < 0)
                    return false;
                decoded[i] = (char)(high * 16 + low);
            }

            string result = new string(decoded);
            if (!IsValid(result, 64))
                return false;

            name = result;
            return true;
        }

        internal static string KeyFileName(string key)
        {
            using SHA256 hash = SHA256.Create();
            return ToHex(hash.ComputeHash(System.Text.Encoding.ASCII.GetBytes(key)));
        }

        private static string ToHex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace("-", "");
        }
    }
}