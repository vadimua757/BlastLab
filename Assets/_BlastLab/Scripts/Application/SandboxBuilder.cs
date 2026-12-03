using System;
using System.Collections.Generic;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>
    /// Everything the player can do to the layout in build mode: place, move/rotate, delete, undo and redo.
    /// New actions are validated by <see cref="PlacementRules"/>. Undo and redo replay recorded changes exactly,
    /// so instance ids stay stable (a later move of an object still finds it after its placement was redone).
    /// Views listen to the events and never change the layout themselves.
    /// </summary>
    public sealed class SandboxBuilder
    {
        private readonly PlacementRules rules;
        private readonly List<EditRecord> undoStack = new List<EditRecord>();
        private readonly List<EditRecord> redoStack = new List<EditRecord>();
        private readonly int historyLimit;

        public SandboxBuilder(PlacementRules rules, SandboxLayout layout, int historyLimit = 100)
        {
            this.rules = rules ?? throw new ArgumentNullException(nameof(rules));
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
            if (historyLimit < 1) throw new ArgumentOutOfRangeException(nameof(historyLimit));
            this.historyLimit = historyLimit;
        }

        public event Action<PlacedObject> ObjectAdded;
        public event Action<PlacedObject> ObjectMoved;
        public event Action<int> ObjectRemoved;

        /// <summary>Raised when undo/redo availability may have changed.</summary>
        public event Action HistoryChanged;

        public event Action<SandboxMode> ModeChanged;

        /// <summary>
        /// Raised by <see cref="RestartLaunch"/>: views put everything back as placed and arm it again,
        /// staying in launch mode. The layout itself never changes during launch, so it is the snapshot.
        /// </summary>
        public event Action LaunchRestarted;

        public SandboxLayout Layout { get; }
        public ObjectCatalog Catalog => rules.Catalog;
        public SandboxMode Mode { get; private set; } = SandboxMode.Build;

        public bool CanUndo => Mode == SandboxMode.Build && undoStack.Count > 0;
        public bool CanRedo => Mode == SandboxMode.Build && redoStack.Count > 0;

        public void SetMode(SandboxMode mode)
        {
            if (Mode == mode) return;
            Mode = mode;
            ModeChanged?.Invoke(mode);
            HistoryChanged?.Invoke();
        }

        /// <summary>
        /// Replaces everything with the given objects (loading a save). Each object is checked against the current
        /// rules: unknown ids, overlaps, out-of-bounds or duplicate instance ids are left out. Instance ids and
        /// challenge targets are kept. Clears undo/redo. Build mode only. Returns how many objects were left out.
        /// </summary>
        public int ReplaceLayout(IEnumerable<PlacedObject> objects)
        {
            if (objects == null) throw new ArgumentNullException(nameof(objects));
            if (Mode != SandboxMode.Build) throw new InvalidOperationException("Layouts can only be replaced in build mode.");

            for (var i = Layout.Count - 1; i >= 0; i--)
            {
                var id = Layout.Objects[i].InstanceId;
                Layout.Remove(id, out _);
                ObjectRemoved?.Invoke(id);
            }
            Layout.Clear();
            undoStack.Clear();
            redoStack.Clear();

            var skipped = 0;
            foreach (var placed in objects)
            {
                if (placed.InstanceId < 1 || Layout.TryGet(placed.InstanceId, out _) ||
                    rules.CanPlace(Layout, placed.ObjectId, placed.Position, placed.Rotation) != PlacementResult.Ok)
                {
                    skipped++;
                    continue;
                }
                Layout.Add(placed);
                ObjectAdded?.Invoke(placed);
            }

            HistoryChanged?.Invoke();
            return skipped;
        }

        /// <summary>Starts the launch over from the placed layout. Only in launch mode; returns false otherwise.</summary>
        public bool RestartLaunch()
        {
            if (Mode != SandboxMode.Launch) return false;
            LaunchRestarted?.Invoke();
            return true;
        }

        /// <summary>Checks a placement without changing anything (used for the preview colour).</summary>
        public PlacementResult CanPlace(ObjectId id, GridVector position, GridRotation rotation) =>
            Mode != SandboxMode.Build ? PlacementResult.EditingLocked : rules.CanPlace(Layout, id, position, rotation);

        /// <summary>Checks a move without changing anything (used for the preview colour).</summary>
        public PlacementResult CanMove(int instanceId, GridVector position, GridRotation rotation) =>
            Mode != SandboxMode.Build ? PlacementResult.EditingLocked : rules.CanMove(Layout, instanceId, position, rotation);

        public PlacementResult Place(ObjectId id, GridVector position, GridRotation rotation)
        {
            if (Mode != SandboxMode.Build) return PlacementResult.EditingLocked;

            var result = rules.TryPlace(Layout, id, position, rotation, out var placed);
            if (result == PlacementResult.Ok)
            {
                Record(new EditRecord(EditKind.Add, default, placed));
                ObjectAdded?.Invoke(placed);
            }
            return result;
        }

        /// <summary>Moves and/or rotates an object. Doing nothing (same spot, same rotation) is not recorded.</summary>
        public PlacementResult Move(int instanceId, GridVector position, GridRotation rotation)
        {
            if (Mode != SandboxMode.Build) return PlacementResult.EditingLocked;
            if (!Layout.TryGet(instanceId, out var before)) return PlacementResult.UnknownInstance;
            if (before.Position == position && before.Rotation == rotation) return PlacementResult.Ok;

            var result = rules.TryMove(Layout, instanceId, position, rotation);
            if (result == PlacementResult.Ok)
            {
                Layout.TryGet(instanceId, out var after);
                Record(new EditRecord(EditKind.Move, before, after));
                ObjectMoved?.Invoke(after);
            }
            return result;
        }

        /// <summary>Turns an object 90° clockwise in place, if the turned footprint fits.</summary>
        public PlacementResult Rotate(int instanceId)
        {
            if (!Layout.TryGet(instanceId, out var current)) return PlacementResult.UnknownInstance;
            return Move(instanceId, current.Position, Next(current.Rotation));
        }

        public PlacementResult Delete(int instanceId)
        {
            if (Mode != SandboxMode.Build) return PlacementResult.EditingLocked;
            if (!Layout.Remove(instanceId, out var removed)) return PlacementResult.UnknownInstance;

            Record(new EditRecord(EditKind.Remove, removed, default));
            ObjectRemoved?.Invoke(instanceId);
            return PlacementResult.Ok;
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            var record = Pop(undoStack);
            Apply(record, forward: false);
            redoStack.Add(record);
            HistoryChanged?.Invoke();
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;
            var record = Pop(redoStack);
            Apply(record, forward: true);
            undoStack.Add(record);
            HistoryChanged?.Invoke();
            return true;
        }

        /// <summary>Next rotation clockwise: 0 → 90 → 180 → 270 → 0.</summary>
        public static GridRotation Next(GridRotation rotation) => (GridRotation)(((int)rotation + 1) % 4);

        private void Record(EditRecord record)
        {
            undoStack.Add(record);
            if (undoStack.Count > historyLimit) undoStack.RemoveAt(0);
            redoStack.Clear();
            HistoryChanged?.Invoke();
        }

        // Replays a recorded change. History is linear, so the target state is exactly the one recorded and needs no re-validation.
        private void Apply(EditRecord record, bool forward)
        {
            switch (record.Kind)
            {
                case EditKind.Add:
                    if (forward) AddRaw(record.After);
                    else RemoveRaw(record.After.InstanceId);
                    break;
                case EditKind.Remove:
                    if (forward) RemoveRaw(record.Before.InstanceId);
                    else AddRaw(record.Before);
                    break;
                case EditKind.Move:
                    var target = forward ? record.After : record.Before;
                    Layout.Replace(target);
                    ObjectMoved?.Invoke(target);
                    break;
            }
        }

        private void AddRaw(PlacedObject placed)
        {
            Layout.Add(placed);
            ObjectAdded?.Invoke(placed);
        }

        private void RemoveRaw(int instanceId)
        {
            if (Layout.Remove(instanceId, out _)) ObjectRemoved?.Invoke(instanceId);
        }

        private static EditRecord Pop(List<EditRecord> stack)
        {
            var last = stack.Count - 1;
            var record = stack[last];
            stack.RemoveAt(last);
            return record;
        }
    }
}
