using System;
using System.IO;
using System.Security.Cryptography;

namespace Blanketmen.Hypnos.Resource
{
    internal static class ContentHash
    {
        public static bool IsValid(string hash)
        {
            if (hash == null || hash.Length != 64)
            {
                return false;
            }
            foreach (char digit in hash)
            {
                if (!(digit >= '0' && digit <= '9' || digit >= 'a' && digit <= 'f'))
                {
                    return false;
                }
            }
            return true;
        }

        public static string Compute(byte[] bytes)
        {
            using MemoryStream stream = new MemoryStream(bytes, false);
            return Compute(stream);
        }

        public static string Compute(Stream stream)
        {
            using SHA256 algorithm = SHA256.Create();
            return Format(algorithm.ComputeHash(stream));
        }

        public static string Format(byte[] digest)
        {
            return BitConverter.ToString(digest).Replace("-", "").ToLowerInvariant();
        }
    }
}
