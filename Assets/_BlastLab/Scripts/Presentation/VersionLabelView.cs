using UnityEngine;
using UnityEngine.UI;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Main menu caption with the app version ("v" + Player Settings version). Written once when the label wakes up;
    /// no per-frame work.
    /// </summary>
    [RequireComponent(typeof(Text))]
    public sealed class VersionLabelView : MonoBehaviour
    {
        private const string Prefix = "v";

        /// <summary>Label text for a version string, e.g. "0.13.0" → "v0.13.0".</summary>
        public static string Format(string version) => Prefix + version;

        private void Awake() => GetComponent<Text>().text = Format(UnityEngine.Application.version);
    }
}
