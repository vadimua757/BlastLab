using System;

namespace BlastLab.Editor
{
    /// <summary>
    /// Shed dimensions in metres from the sidecar (<c>dims</c>): half the wall span, board thickness, wall height.
    /// The sedan has no <c>dims</c>; JsonUtility then leaves all three at 0 (see <see cref="IsSet"/>).
    /// </summary>
    [Serializable]
    public class YardPartsManifestDims
    {
        public float wallHalf;
        public float boardThickness;
        public float wallHeight;

        /// <summary>True when the sidecar had the dimensions (all three positive).</summary>
        public bool IsSet => wallHalf > 0f && boardThickness > 0f && wallHeight > 0f;
    }
}
