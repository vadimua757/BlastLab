using System;
using System.Collections.Generic;
using BlastLab.Application;
using BlastLab.Domain;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class SandboxBuilderRestrictionTests
    {
        private static readonly ObjectId Cube = new ObjectId("block_cube");
        private static readonly ObjectId Orb = new ObjectId("charge_orb");
        private static readonly ObjectId BigOrb = new ObjectId("charge_big");

        private SandboxBuilder builder;
        private ChallengeSpec spec;
        private List<string> events;

        [SetUp]
        public void SetUp()
        {
            var catalog = new ObjectCatalog(new[]
            {
                new ObjectSpec(Cube, ObjectCategory.Block, DurabilityTier.Light, new GridVector(2, 2, 2)),
                new ObjectSpec(Orb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
                new ObjectSpec(BigOrb, ObjectCategory.Charge, DurabilityTier.Light, new GridVector(1, 1, 1)),
            });
            var rules = new PlacementRules(catalog, new GridBounds(-10, 10, -10, 10, 10), new PlacementLimits(50, 5));
            builder = new SandboxBuilder(rules, new SandboxLayout());

            spec = new ChallengeSpec("tower", new[]
            {
                new PlacedObject(1, Cube, new GridVector(0, 0, 0), GridRotation.Deg0, isTarget: true),
                new PlacedObject(2, Cube, new GridVector(0, 2, 0), GridRotation.Deg0),
            }, maxCharges: 2, requiredTargetShare: 1f, twoStarCharges: 2, threeStarCharges: 1, allowedCharges: new[] { Orb });

            Assert.AreEqual(0, builder.ReplaceLayout(spec.StartObjects));
            builder.SetRestrictions(BuildRestrictions.ForChallenge(spec));

            events = new List<string>();
            builder.ObjectAdded += p => events.Add($"add {p.InstanceId}");
            builder.ObjectRemoved += id => events.Add($"remove {id}");
        }

        private int PlaceOrb(int x)
        {
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Orb, new GridVector(x, 0, 4), GridRotation.Deg0));
            return builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
        }

        [Test]
        public void ForChallenge_LocksStartObjects_AndAllowsOnlyListedCharges()
        {
            var r = builder.Restrictions;
            Assert.IsTrue(r.IsActive);
            Assert.IsTrue(r.ChargesOnly);
            Assert.IsTrue(r.RequireChargeToLaunch);
            Assert.AreEqual(2, r.MaxCharges);
            CollectionAssert.AreEquivalent(new[] { 1, 2 }, r.LockedInstances);
            Assert.IsTrue(builder.IsLocked(1));
            Assert.IsFalse(builder.IsLocked(3));
            Assert.IsTrue(builder.IsAllowed(Orb));
            Assert.IsFalse(builder.IsAllowed(BigOrb));
            Assert.IsFalse(builder.IsAllowed(Cube));
            Assert.IsFalse(builder.IsAllowed(new ObjectId("ghost")));
        }

        [Test]
        public void None_AllowsEverything()
        {
            var none = BuildRestrictions.None;
            Assert.IsFalse(none.IsActive);
            Assert.IsTrue(none.Allows(Cube, ObjectCategory.Block));
            Assert.IsTrue(none.Allows(BigOrb, ObjectCategory.Charge));
            Assert.IsFalse(none.IsLocked(1));
            Assert.IsFalse(none.RequireChargeToLaunch);
        }

        [Test]
        public void EmptyAllowedList_AllowsAnyCharge_ButNoBlocks()
        {
            var anyCharge = new ChallengeSpec("t", spec.StartObjects, 2, 1f);
            var r = BuildRestrictions.ForChallenge(anyCharge);
            Assert.IsTrue(r.Allows(BigOrb, ObjectCategory.Charge));
            Assert.IsFalse(r.Allows(Cube, ObjectCategory.Block));
        }

        [Test]
        public void Place_RefusesNotAllowedItems()
        {
            Assert.AreEqual(PlacementResult.NotAllowed, builder.Place(Cube, new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.NotAllowed, builder.Place(BigOrb, new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.NotAllowed, builder.CanPlace(Cube, new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.UnknownObject, builder.Place(new ObjectId("ghost"), new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(2, builder.Layout.Count);
        }

        [Test]
        public void Place_ChallengeChargeLimit_IsBelowGlobalLimit()
        {
            PlaceOrb(4);
            PlaceOrb(6);
            Assert.AreEqual(2, builder.CountCharges());
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.CanPlace(Orb, new GridVector(8, 0, 4), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.Place(Orb, new GridVector(8, 0, 4), GridRotation.Deg0));
        }

        [Test]
        public void Locked_CannotBeMovedRotatedDeletedOrCopied()
        {
            Assert.AreEqual(PlacementResult.ObjectLocked, builder.Move(1, new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.ObjectLocked, builder.Move(1, GridVector.Zero, GridRotation.Deg0), "even a no-op move");
            Assert.AreEqual(PlacementResult.ObjectLocked, builder.CanMove(1, new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.ObjectLocked, builder.Rotate(2));
            Assert.AreEqual(PlacementResult.ObjectLocked, builder.Delete(1));
            Assert.AreEqual(PlacementResult.ObjectLocked, builder.Duplicate(2, out var copy));
            Assert.AreEqual(0, copy);
            Assert.AreEqual(2, builder.Layout.Count);
            Assert.IsFalse(builder.CanUndo);
            CollectionAssert.IsEmpty(events);
        }

        [Test]
        public void PlacedCharges_CanBeEdited()
        {
            var id = PlaceOrb(4);
            Assert.AreEqual(PlacementResult.Ok, builder.Move(id, new GridVector(5, 0, 4), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.Ok, builder.Duplicate(id, out var copy));
            Assert.AreNotEqual(0, copy);
            Assert.AreEqual(PlacementResult.Ok, builder.Delete(copy));
            Assert.IsTrue(builder.Undo());
            Assert.IsTrue(builder.Layout.TryGet(copy, out _));
        }

        [Test]
        public void Duplicate_StopsAtChallengeChargeLimit()
        {
            var id = PlaceOrb(4);
            PlaceOrb(6);
            Assert.AreEqual(PlacementResult.TooManyCharges, builder.Duplicate(id, out var copy));
            Assert.AreEqual(0, copy);
        }

        [Test]
        public void Duplicate_OfNotAllowedItem_IsRefused()
        {
            // An unlocked block (e.g. from before the rules) may not be copied in a challenge.
            builder.SetRestrictions(BuildRestrictions.None);
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Cube, new GridVector(6, 0, 6), GridRotation.Deg0));
            var block = builder.Layout.Objects[builder.Layout.Count - 1].InstanceId;
            builder.SetRestrictions(BuildRestrictions.ForChallenge(spec));

            Assert.AreEqual(PlacementResult.NotAllowed, builder.Duplicate(block, out _));
        }

        [Test]
        public void CanLaunch_NeedsACharge_AndSetModeIgnoresLaunchWithout()
        {
            var modes = new List<SandboxMode>();
            builder.ModeChanged += modes.Add;

            Assert.IsFalse(builder.CanLaunch);
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Build, builder.Mode);
            CollectionAssert.IsEmpty(modes);

            PlaceOrb(4);
            Assert.IsTrue(builder.CanLaunch);
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode);
        }

        [Test]
        public void ClearUnlocked_RemovesOnlyPlacedCharges_AndHistory()
        {
            var a = PlaceOrb(4);
            var b = PlaceOrb(6);
            events.Clear();

            Assert.AreEqual(2, builder.ClearUnlocked());
            CollectionAssert.AreEquivalent(new[] { $"remove {a}", $"remove {b}" }, events);
            Assert.AreEqual(2, builder.Layout.Count);
            Assert.IsTrue(builder.Layout.TryGet(1, out _));
            Assert.IsFalse(builder.CanUndo);
            Assert.IsFalse(builder.CanRedo);
        }

        [Test]
        public void ClearUnlocked_InLaunch_Throws()
        {
            PlaceOrb(4);
            builder.SetMode(SandboxMode.Launch);
            Assert.Throws<InvalidOperationException>(() => builder.ClearUnlocked());
            Assert.Throws<InvalidOperationException>(() => builder.SetRestrictions(BuildRestrictions.None));
        }

        [Test]
        public void SetRestrictions_ClearsHistory_AndRaisesEvent()
        {
            PlaceOrb(4);
            Assert.IsTrue(builder.CanUndo);
            var raised = 0;
            builder.RestrictionsChanged += () => raised++;

            builder.SetRestrictions(BuildRestrictions.None);
            Assert.IsFalse(builder.CanUndo);
            Assert.AreEqual(1, raised);
            Assert.AreSame(BuildRestrictions.None, builder.Restrictions);
        }

        [Test]
        public void ReplaceLayout_ResetsRestrictions()
        {
            var raised = 0;
            builder.RestrictionsChanged += () => raised++;
            builder.ReplaceLayout(new PlacedObject[0]);
            Assert.IsFalse(builder.Restrictions.IsActive);
            Assert.AreEqual(1, raised);
            Assert.AreEqual(PlacementResult.Ok, builder.Place(Cube, new GridVector(0, 0, 0), GridRotation.Deg0));
        }

        [Test]
        public void FreeMode_Unchanged_NoChargeNeededToLaunch()
        {
            builder.SetRestrictions(BuildRestrictions.None);
            Assert.IsTrue(builder.CanLaunch);
            Assert.AreEqual(PlacementResult.Ok, builder.Move(1, new GridVector(5, 0, 5), GridRotation.Deg0));
            Assert.AreEqual(PlacementResult.Ok, builder.Place(BigOrb, new GridVector(-5, 0, 5), GridRotation.Deg0));
            builder.SetMode(SandboxMode.Launch);
            Assert.AreEqual(SandboxMode.Launch, builder.Mode);
        }

        [Test]
        public void SaveService_Load_RefusedInChallenge()
        {
            var saves = new LayoutSaveService(builder, new OneSlotRepository());
            Assert.IsFalse(saves.Load(0, out _, out var error));
            StringAssert.Contains("challenge", error);
            Assert.AreEqual(2, builder.Layout.Count, "the level is untouched");

            builder.SetRestrictions(BuildRestrictions.None);
            Assert.IsTrue(saves.Load(0, out _, out error), error);
            Assert.AreEqual(0, builder.Layout.Count);
        }

        /// <summary>Slot 0 holds an empty layout.</summary>
        private sealed class OneSlotRepository : ILayoutRepository
        {
            public int SlotCount => 1;
            public IReadOnlyList<SaveSlotInfo> ListSlots() => new SaveSlotInfo[0];

            public bool TrySave(int slot, SavedLayout layout, byte[] thumbnailPng, out string error)
            {
                error = null;
                return true;
            }

            public bool TryLoad(int slot, out SavedLayout layout, out string error)
            {
                layout = new SavedLayout(DateTime.UtcNow, new PlacedObject[0]);
                error = null;
                return true;
            }

            public byte[] LoadThumbnail(int slot) => null;
            public void Delete(int slot) { }
        }
    }
}
