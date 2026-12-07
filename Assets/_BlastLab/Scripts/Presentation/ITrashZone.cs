using UnityEngine;

namespace BlastLab.Presentation
{
    /// <summary>Screen area where a dragged object is deleted when released. Shown only while dragging a placed object.</summary>
    public interface ITrashZone
    {
        /// <summary>Whether the zone is visible and contains the screen point.</summary>
        bool Contains(Vector2 screenPosition);

        void SetVisible(bool visible);

        /// <summary>Highlights the zone while the finger is over it.</summary>
        void SetHighlighted(bool highlighted);
    }
}
