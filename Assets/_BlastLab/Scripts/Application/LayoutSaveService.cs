using System;
using System.Collections.Generic;
using BlastLab.Domain;

namespace BlastLab.Application
{
    /// <summary>Saves the current sandbox into a slot and loads a slot back, through <see cref="SandboxBuilder"/>.</summary>
    public sealed class LayoutSaveService
    {
        private readonly SandboxBuilder builder;
        private readonly ILayoutRepository repository;
        private readonly Func<DateTime> clock;

        public LayoutSaveService(SandboxBuilder builder, ILayoutRepository repository, Func<DateTime> utcClock = null)
        {
            this.builder = builder ?? throw new ArgumentNullException(nameof(builder));
            this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
            clock = utcClock ?? (() => DateTime.UtcNow);
        }

        public ILayoutRepository Repository => repository;

        public bool Save(int slot, byte[] thumbnailPng, out string error)
        {
            var objects = new List<PlacedObject>(builder.Layout.Objects);
            return repository.TrySave(slot, new SavedLayout(clock(), objects), thumbnailPng, out error);
        }

        /// <summary>
        /// Replaces the sandbox with the slot's layout (build mode only). <paramref name="skipped"/> counts saved
        /// objects that no longer fit the current catalog or rules and were left out.
        /// </summary>
        public bool Load(int slot, out int skipped, out string error)
        {
            skipped = 0;
            if (builder.Mode != SandboxMode.Build)
            {
                error = "Switch to Build to load a layout.";
                return false;
            }
            if (builder.Restrictions.IsActive)
            {
                error = "Layouts cannot be loaded in a challenge.";
                return false;
            }
            if (!repository.TryLoad(slot, out var layout, out error)) return false;
            skipped = layout.UnreadableCount + builder.ReplaceLayout(layout.Objects);
            return true;
        }
    }
}
