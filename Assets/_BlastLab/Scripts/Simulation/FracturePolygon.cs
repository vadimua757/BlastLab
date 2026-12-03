using System.Collections.Generic;
using UnityEngine;

namespace BlastLab.Simulation
{
    /// <summary>
    /// One flat face of a fracture piece. Points are counter-clockwise when seen from outside (right-hand rule
    /// around <see cref="Normal"/>). <see cref="IsCut"/> marks faces created by breaking (the "inside" of the material).
    /// </summary>
    public sealed class FracturePolygon
    {
        public FracturePolygon(List<Vector3> points, Vector3 normal, bool isCut)
        {
            Points = points;
            Normal = normal;
            IsCut = isCut;
        }

        public List<Vector3> Points { get; }
        public Vector3 Normal { get; }
        public bool IsCut { get; }
    }
}
