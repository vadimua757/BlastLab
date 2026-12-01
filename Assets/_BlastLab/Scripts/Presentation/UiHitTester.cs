using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace BlastLab.Presentation
{
    /// <summary>
    /// Answers "is this screen point over UI?" without allocating per call. Each controller owns one instance.
    /// Uses <see cref="EventSystem.current"/> because the EventSystem lives in the MainMenu scene and cannot be a
    /// serialized reference from Sandbox.
    /// </summary>
    public sealed class UiHitTester
    {
        private readonly List<RaycastResult> hits = new List<RaycastResult>(8);
        private PointerEventData pointerData;
        private EventSystem pointerOwner;

        public bool IsOverUi(Vector2 screenPosition)
        {
            var eventSystem = EventSystem.current;
            if (eventSystem == null) return false;

            if (pointerData == null || pointerOwner != eventSystem)
            {
                pointerData = new PointerEventData(eventSystem);
                pointerOwner = eventSystem;
            }

            pointerData.position = screenPosition;
            hits.Clear();
            eventSystem.RaycastAll(pointerData, hits);
            return hits.Count > 0;
        }
    }
}
