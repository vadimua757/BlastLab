using System;
using BlastLab.Application;
using BlastLab.Presentation;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class BoundedPoolTests
    {
        private sealed class Item
        {
            public bool InUse;
            public int Uses;
        }

        private static BoundedPool<Item> Create(int capacity, bool prewarm = true) =>
            new BoundedPool<Item>(() => new Item(), item => { item.InUse = true; item.Uses++; }, item => item.InUse = false, capacity, prewarm);

        [Test]
        public void Prewarm_CreatesEverythingUpFront()
        {
            var pool = Create(4);
            Assert.AreEqual(4, pool.CreatedCount);
            Assert.AreEqual(0, pool.ActiveCount);
        }

        [Test]
        public void ReleasedItem_IsReused()
        {
            var pool = Create(2);
            var first = pool.Get();
            pool.Release(first);
            Assert.AreSame(first, pool.Get());
            Assert.AreEqual(2, pool.CreatedCount);
        }

        [Test]
        public void WithoutPrewarm_CreatesOnDemand_UpToCapacity()
        {
            var pool = Create(3, prewarm: false);
            Assert.AreEqual(0, pool.CreatedCount);
            pool.Get();
            pool.Get();
            Assert.AreEqual(2, pool.CreatedCount);
        }

        [Test]
        public void Overflow_ReusesOldest_NeverGrows()
        {
            var pool = Create(2);
            var a = pool.Get();
            var b = pool.Get();
            var c = pool.Get(); // pool full: the oldest (a) is taken over

            Assert.AreSame(a, c);
            Assert.AreEqual(2, pool.CreatedCount);
            Assert.AreEqual(2, pool.ActiveCount);
            Assert.AreSame(b, pool.Active[0], "b is now the oldest.");
            Assert.AreEqual(2, a.Uses);
            Assert.IsTrue(a.InUse);
        }

        [Test]
        public void Release_IgnoresUnknownAndDoubleRelease()
        {
            var pool = Create(2);
            var item = pool.Get();
            pool.Release(item);
            pool.Release(item);
            pool.Release(new Item());
            Assert.AreEqual(0, pool.ActiveCount);
            Assert.AreEqual(2, pool.CreatedCount);
        }

        [Test]
        public void ReleaseAll_FreesEverything()
        {
            var pool = Create(3);
            pool.Get();
            pool.Get();
            pool.ReleaseAll();
            Assert.AreEqual(0, pool.ActiveCount);
        }

        [Test]
        public void InvalidArguments_Throw()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Create(0));
            Assert.Throws<ArgumentNullException>(() => new BoundedPool<Item>(null, null, null, 1));
        }

        [Test]
        public void EffectAssets_AreSetUp()
        {
            var vfx = UnityEditor.AssetDatabase.LoadAssetAtPath<VfxSettings>("Assets/_BlastLab/ScriptableObjects/VfxSettings.asset");
            var sound = UnityEditor.AssetDatabase.LoadAssetAtPath<SoundSettings>("Assets/_BlastLab/ScriptableObjects/SoundSettings.asset");
            Assert.IsNotNull(vfx, "VfxSettings asset is missing.");
            Assert.IsNotNull(sound, "SoundSettings asset is missing.");
            Assert.IsNotNull(sound.BlastClips);
            Assert.Greater(sound.BlastClips.Length, 0, "No blast sounds assigned.");
            foreach (var clip in sound.BlastClips) Assert.IsNotNull(clip, "Empty sound slot.");
            Assert.LessOrEqual(sound.VolumeFor(1), sound.VolumeFor(5));
        }
    }
}
