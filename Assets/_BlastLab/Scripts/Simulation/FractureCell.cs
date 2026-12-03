using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>One convex piece of a fractured box: its faces, volume and centre of mass.</summary>
    public sealed class FractureCell
    {
        public FractureCell(List<FracturePolygon> faces)
        {
            Faces = faces;
            Volume = 0f;
            var weighted = Vector3.zero;

            // Signed tetrahedra from an inner reference point (works because the cell is convex).
            var reference = Vector3.zero;
            var count = 0;
            foreach (var face in faces)
            foreach (var point in face.Points)
            {
                reference += point;
                count++;
            }
            if (count > 0) reference /= count;

            foreach (var face in faces)
            {
                var p0 = face.Points[0];
                for (var i = 1; i < face.Points.Count - 1; i++)
                {
                    var p1 = face.Points[i];
                    var p2 = face.Points[i + 1];
                    var volume = Vector3.Dot(p0 - reference, Vector3.Cross(p1 - reference, p2 - reference)) / 6f;
                    Volume += volume;
                    weighted += volume * (reference + p0 + p1 + p2) / 4f;
                }
            }

            Centroid = Volume > 1e-9f ? weighted / Volume : reference;
        }

        public List<FracturePolygon> Faces { get; }
        public float Volume { get; }
        public Vector3 Centroid { get; }
    }
}
