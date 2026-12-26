using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal partial class BuildConfigWindow
    {
        public const string WindowsExecutableExt = ".exe";
        public const string AndroidExecutableExt = ".apk";

        public const string BuildConfigDirectoryName = "Build";
        public const string BuildConfigFileName = "BuildConfig.xml";
        public const string ExecutableDirectoryName = "Executable";

        public static string GetBuildConfigPath()
        {
            return Path.Combine(Directory.GetCurrentDirectory(), BuildConfigDirectoryName, BuildConfigFileName);
        }

        public static string GetExecutablePath(EditionConfig config)
        {
            return Path.Combine(
                config.GetDirectoryPath(Path.Combine(Directory.GetCurrentDirectory(), EditionConfig.ReleaseDirectoryName)),
                ExecutableDirectoryName,
                $"{config.version}.{config.buildVersion}");
        }

        private static BuildConfig LoadConfig()
        {
            try
            {
                return BuildConfigFile.Load(GetBuildConfigPath())
                    ?? throw new InvalidDataException("The build configuration is null.");
            }
            catch (FileNotFoundException)
            {
                return new BuildConfig();
            }
            catch (DirectoryNotFoundException)
            {
                return new BuildConfig();
            }
        }

        private static int GetUniqueEditionId(List<EditionConfig> edtionConfigs)
        {
            if (edtionConfigs == null || edtionConfigs.Count == 0)
            {
                return 0;
            }

            int id = 0;
            while (true)
            {
                bool isDuplicate = false;
                foreach (EditionConfig config in edtionConfigs)
                {
                    if (config.id == id)
                    {
                        ++id;
                        isDuplicate = true;
                        break;
                    }
                }

                if (!isDuplicate)
                {
                    break;
                }
            }
            return id;
        }

        public static string[] FetchEnabledScenePaths()
        {
            return EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray();
        }

        public static bool BuildExecutable(EditionConfig config)
        {
            string outputPath = Path.Combine(GetExecutablePath(config), Application.productName);
            switch (config.platform)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                {
                    outputPath += WindowsExecutableExt;
                    break;
                }
                case BuildTarget.Android:
                {
                    outputPath += AndroidExecutableExt;
                    break;
                }
            }

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                target = config.platform,
                targetGroup = BuildPipeline.GetBuildTargetGroup(config.platform),
                options = BuildOptions.Development,
                scenes = FetchEnabledScenePaths(),
                locationPathName = outputPath
            };
            return ContentPlayerProcessor.Build(config, options);
        }
    }
}
