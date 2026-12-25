using System.IO;
using Blanketmen.Hypnos.Serialization;

namespace Blanketmen.Hypnos.Editor.Build
{
    public static class BuildConfigFile
    {
        private static readonly DotNetXmlSerializer Serializer = new DotNetXmlSerializer();

        public static BuildConfig Load(string path) => Serializer.Deserialize<BuildConfig>(File.ReadAllBytes(path));

        public static void Save(BuildConfig config, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Serializer.Serialize(config));
        }
    }
}
