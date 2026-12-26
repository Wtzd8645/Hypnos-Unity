using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Blanketmen.Hypnos
{
    public class EnvironmentManager
    {
        public const string UnityEngineAssemblyName = "Assembly-CSharp";
        public const string FrameworkAssemblyName = "Blanketmen.Hypnos";

        public static string UniqueIdentifier => SystemInfo.deviceUniqueIdentifier;
        public static string OperatingSystem => SystemInfo.operatingSystem;

        public static int ProcessorCount => SystemInfo.processorCount;
        public static int MemorySize => SystemInfo.systemMemorySize;
        public static GraphicsDeviceType GraphicsApiType => SystemInfo.graphicsDeviceType;
        public static int GraphicsMemorySize => SystemInfo.graphicsMemorySize;

        public static string DataPath => Application.dataPath;
        public static string PersistentDataPath => Application.persistentDataPath;
        public static string StreamingAssetsPath => Application.streamingAssetsPath;

        public static string GameVersion => Application.version;
        public static int TargetFrameRate => Application.targetFrameRate;

        public static Vector2 ScreenResolution => new Vector2(Screen.width, Screen.height);
        public static void SetSleepTimeout(int timeout) => Screen.sleepTimeout = timeout;
        public static void SetTargetFrameRate(int frameRate) => Application.targetFrameRate = frameRate;

        /// <summary>Limit the short side on mobile devices, using the larger limit for square screens.</summary>
        [Conditional("UNITY_ANDROID"), Conditional("UNITY_IOS")]
        public static void SetScreenResolution(Vector2 maxRes)
        {
            Vector2Int size = CalculateResolution(Screen.width, Screen.height, maxRes);
            Screen.SetResolution(size.x, size.y, true);
        }

        private static Vector2Int CalculateResolution(float width, float height, Vector2 maxRes)
        {
            float limit = width == height ? Mathf.Max(maxRes.x, maxRes.y) : Mathf.Min(maxRes.x, maxRes.y);
            if (Mathf.Min(width, height) > limit)
            {
                return width > height
                    ? new Vector2Int((int)(width / height * limit), (int)limit)
                    : new Vector2Int((int)limit, (int)(height / width * limit));
            }
            return new Vector2Int((int)width, (int)height);
        }

        public static void Set(EnvironmentConfig config)
        {
            Application.runInBackground = config.runInBackground;
            // TODO: Verify on an Android device that changing scenes preserves the sleep timeout.
            Screen.sleepTimeout = config.neverSleepScreen ? SleepTimeout.NeverSleep : SleepTimeout.SystemSetting;
            Application.targetFrameRate = config.targetFrameRate;
            SetScreenResolution(config.maxScreenResolution);
        }
    }
}