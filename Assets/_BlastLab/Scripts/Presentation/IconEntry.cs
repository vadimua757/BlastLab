using System;
using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>One icon of the UI kit: which <see cref="UiIcon"/> it is and its sprite in the sheet.</summary>
    [Serializable]
    public struct IconEntry
    {
        public UiIcon Icon;
        public Sprite Sprite;

        public IconEntry(UiIcon icon, Sprite sprite)
        {
            Icon = icon;
            Sprite = sprite;
        }
    }
}
