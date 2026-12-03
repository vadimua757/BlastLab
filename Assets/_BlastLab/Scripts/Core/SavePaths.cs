using System.IO;

namespace BlastLab.Core
{
    /// <summary>Where saves and settings live on the device (the app's private persistent folder).</summary>
    public static class SavePaths
    {
        public const int LayoutSlots = 3;

        public static string LayoutFolder => Path.Combine(UnityEngine.Application.persistentDataPath, "saves");

        public static string PreferencesFile => Path.Combine(UnityEngine.Application.persistentDataPath, "settings.json");
    }
}
