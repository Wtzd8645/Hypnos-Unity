using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Blanketmen.Hypnos.Resource
{
    internal static class InstallerLayout
    {
        public const string DirectoryName = "Hypnos";
        public const string ManifestName = "manifest";
        public const string FileListName = "files";

        public static string FileName(string hash) => hash + ".bundle";

        public static byte[] WriteFileList(IEnumerable<string> hashes)
        {
            return Encoding.UTF8.GetBytes(string.Join("\n", hashes.Distinct().OrderBy(hash => hash, StringComparer.Ordinal)));
        }

        public static string[] ReadFileList(byte[] list) =>
            Encoding.UTF8.GetString(list).Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
    }
}
