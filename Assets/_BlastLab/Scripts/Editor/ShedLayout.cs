using System.Globalization;
using System.Text;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// The wooden shed's break layout (TASK 015.2) as <see cref="YardPropsBuilder.DescribeShed"/> makes it, without assets:
    /// the parts (boards, rail sets, posts, door…), the fragments built from them and the side variants that pick fragments.
    /// </summary>
    public sealed class ShedLayout
    {
        /// <summary>One break piece: which wall it belongs to and which parts (and boards) it is made of.</summary>
        public sealed class Fragment
        {
            public Fragment(string name, string wall, string[] parts, string[] boards, float volume, Vector3 size, Vector3 position, int triangles,
                Quaternion rotation, Vector3 colliderCenter, Vector3 colliderSize)
            {
                Rotation = rotation;
                ColliderCenter = colliderCenter;
                ColliderSize = colliderSize;
                Name = name;
                Wall = wall;
                Parts = parts;
                Boards = boards;
                Volume = volume;
                Size = size;
                Position = position;
                Triangles = triangles;
            }

            public string Name { get; }
            public string Wall { get; }
            public string[] Parts { get; }
            public string[] Boards { get; }

            /// <summary>Volume in cubic metres (for the piece's mass).</summary>
            public float Volume { get; }

            /// <summary>Size of the piece's mesh in its own frame, metres.</summary>
            public Vector3 Size { get; }

            /// <summary>Pose of the piece's centre in prefab space.</summary>
            public Vector3 Position { get; }

            public int Triangles { get; }

            /// <summary>Rotation of the piece's frame in prefab space (identity for walls, the slope for roof pieces).</summary>
            public Quaternion Rotation { get; }

            /// <summary>Box collider of the piece in its own frame (centre relative to <see cref="Position"/>).</summary>
            public Vector3 ColliderCenter { get; }

            public Vector3 ColliderSize { get; }
        }

        /// <summary>One side variant: the facing (object space) and the fragment indices it spawns.</summary>
        public sealed class Variant
        {
            public Variant(string name, Vector3 facing, int[] fragments)
            {
                Name = name;
                Facing = facing;
                Fragments = fragments;
            }

            /// <summary>Name of the near wall ("front", "back", "left", "right").</summary>
            public string Name { get; }
            public Vector3 Facing { get; }
            public int[] Fragments { get; }
        }

        public ShedLayout(string[] parts, string[] boards, Fragment[] fragments, Variant[] variants, int doorFragment, int intactTriangles, int pieceTarget)
        {
            Parts = parts;
            Boards = boards;
            Fragments = fragments;
            Variants = variants;
            DoorFragment = doorFragment;
            IntactTriangles = intactTriangles;
            PieceTarget = pieceTarget;
        }

        /// <summary>Every part of the shed once, in build order.</summary>
        public string[] Parts { get; }

        /// <summary>The full-height wall boards (a subset of <see cref="Parts"/>).</summary>
        public string[] Boards { get; }

        public Fragment[] Fragments { get; }
        public Variant[] Variants { get; }

        /// <summary>Index of the door fragment (the same piece in every variant).</summary>
        public int DoorFragment { get; }

        /// <summary>Triangles of the intact model.</summary>
        public int IntactTriangles { get; }

        /// <summary>Most pieces a variant may have: the piece limit minus the chip reserve.</summary>
        public int PieceTarget { get; }

        /// <summary>Text of everything above with exact floats: equal text = identical layout.</summary>
        public string Describe()
        {
            var text = new StringBuilder();
            var c = CultureInfo.InvariantCulture;
            text.Append("intact ").Append(IntactTriangles).Append(" target ").Append(PieceTarget).Append(" door ").Append(DoorFragment).Append('\n');
            text.Append("parts ").Append(string.Join(",", Parts)).Append('\n');
            text.Append("boards ").Append(string.Join(",", Boards)).Append('\n');
            for (var i = 0; i < Fragments.Length; i++)
            {
                var f = Fragments[i];
                text.Append(i).Append(' ').Append(f.Name).Append(' ').Append(f.Wall).Append(" [").Append(string.Join(",", f.Parts)).Append("] ")
                    .Append(f.Volume.ToString("R", c)).Append(' ')
                    .Append(f.Size.x.ToString("R", c)).Append(',').Append(f.Size.y.ToString("R", c)).Append(',').Append(f.Size.z.ToString("R", c)).Append(' ')
                    .Append(f.Position.x.ToString("R", c)).Append(',').Append(f.Position.y.ToString("R", c)).Append(',').Append(f.Position.z.ToString("R", c)).Append(' ')
                    .Append(f.Triangles).Append(" collider ")
                    .Append(f.ColliderCenter.x.ToString("R", c)).Append(',').Append(f.ColliderCenter.y.ToString("R", c)).Append(',').Append(f.ColliderCenter.z.ToString("R", c)).Append(' ')
                    .Append(f.ColliderSize.x.ToString("R", c)).Append(',').Append(f.ColliderSize.y.ToString("R", c)).Append(',').Append(f.ColliderSize.z.ToString("R", c)).Append('\n');
            }
            foreach (var v in Variants)
                text.Append("variant ").Append(v.Name).Append(' ').Append(v.Facing.x.ToString("R", c)).Append(',').Append(v.Facing.z.ToString("R", c))
                    .Append(" [").Append(string.Join(",", v.Fragments)).Append("]\n");
            return text.ToString();
        }
    }
}
