using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;

namespace Blanketmen.Hypnos.Editor.Build
{
    [Serializable]
    public class EditionConfig
    {
        internal const string ReleaseDirectoryName = "Releases";

        public int id;
        public string name = "New Edition";
        public string version = "0.0.0";
        public int buildVersion;
        public BuildTarget platform = BuildTarget.Android;
        public List<string> groupGuids = new List<string>();

        internal string GetDirectoryPath(string releases) => Path.Combine(releases, $"{id}_{name}");
    }

    [Serializable]
    public class BuildConfig
    {
        public List<EditionConfig> editionConfigs = new List<EditionConfig>(2);
    }
}
