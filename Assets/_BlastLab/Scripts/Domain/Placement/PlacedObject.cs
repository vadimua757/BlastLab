namespace BlastLab.Domain
{
    /// <summary>
    /// One object placed in a layout. <see cref="Position"/> is the minimum corner cell of its footprint;
    /// the footprint extends towards +X, +Y and +Z. Immutable: moving creates a new value with the same InstanceId.
    /// </summary>
    public readonly struct PlacedObject
    {
        public PlacedObject(int instanceId, ObjectId objectId, GridVector position, GridRotation rotation, bool isTarget = false)
        {
            InstanceId = instanceId;
            ObjectId = objectId;
            Position = position;
            Rotation = rotation;
            IsTarget = isTarget;
        }

        /// <summary>Unique within one layout. Used by undo and by scene objects to find their data.</summary>
        public int InstanceId { get; }

        public ObjectId ObjectId { get; }
        public GridVector Position { get; }
        public GridRotation Rotation { get; }

        /// <summary>Challenge target: destroying enough targets completes the challenge.</summary>
        public bool IsTarget { get; }

        public PlacedObject WithTransform(GridVector position, GridRotation rotation) =>
            new PlacedObject(InstanceId, ObjectId, position, rotation, IsTarget);
    }
}
