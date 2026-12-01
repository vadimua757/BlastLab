using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// One undoable change: the object before and after it. Undo applies the change backwards, redo forwards.
    /// A small value type, so the history does not allocate per edit.
    /// </summary>
    public readonly struct EditRecord
    {
        public EditRecord(EditKind kind, PlacedObject before, PlacedObject after)
        {
            Kind = kind;
            Before = before;
            After = after;
        }

        public EditKind Kind { get; }

        /// <summary>Object before the change (unused for <see cref="EditKind.Add"/>).</summary>
        public PlacedObject Before { get; }

        /// <summary>Object after the change (unused for <see cref="EditKind.Remove"/>).</summary>
        public PlacedObject After { get; }
    }
}
