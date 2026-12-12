using BlastLab.Presentation;
using BlastLab.Simulation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>Per-piece debris lifetime (TASK 014: glass shards vanish sooner) and shadow switch of the pool.</summary>
    public class DebrisPoolTests
    {
        private const int Capacity = 8;
        private const float GlassLifetime = 6f;

        private GameObject root;
        private DestructionSettings settings;
        private DebrisPool pool;
        private FractureSet.Fragment fragment;

        [SetUp]
        public void SetUp()
        {
            settings = ScriptableObject.CreateInstance<DestructionSettings>();
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("debrisCapacity").intValue = Capacity;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            root = new GameObject("DebrisPoolTest");
            pool = root.AddComponent<DebrisPool>();
            pool.Initialize(settings);
            fragment = new FractureSet.Fragment
            {
                materials = new Material[0],
                localRotation = Quaternion.identity,
                localScale = Vector3.one,
                colliderSize = Vector3.one * 0.2f,
                volume = 0.008f,
            };
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(settings);
        }

        private void Spawn(float lifetime, bool castShadows = true) =>
            pool.SpawnFragment(fragment, root.transform, Vector3.zero, Vector3.zero, null, 1f, lifetime, castShadows);

        private void SpawnDefault() => pool.SpawnFragment(fragment, root.transform, Vector3.zero, Vector3.zero, null, 1f);

        [Test]
        public void ShortLifetimePiece_VanishesBeforeDefaultPieces()
        {
            var start = Time.time;
            SpawnDefault();          // slot 0
            Spawn(GlassLifetime);    // slot 1
            Assert.AreEqual(2, pool.ActiveCount);

            pool.Tick(start + GlassLifetime - 0.01f);
            Assert.AreEqual(2, pool.ActiveCount, "nothing is gone before the glass lifetime");

            pool.Tick(start + GlassLifetime + settings.DebrisFadeTime + 0.01f);
            Assert.AreEqual(1, pool.ActiveCount, "the glass piece has shrunk away");

            pool.Tick(start + settings.DebrisLifetime + settings.DebrisFadeTime + 0.01f);
            Assert.AreEqual(0, pool.ActiveCount, "the default piece lives for DestructionSettings.DebrisLifetime");
        }

        [Test]
        public void ZeroLifetime_MeansTheDefault_AndOldOverloadToo()
        {
            Spawn(0f);
            SpawnDefault();
            Spawn(-1f);
            Spawn(GlassLifetime);
            Assert.AreEqual(settings.DebrisLifetime, pool.LifetimeOf(0));
            Assert.AreEqual(settings.DebrisLifetime, pool.LifetimeOf(1));
            Assert.AreEqual(settings.DebrisLifetime, pool.LifetimeOf(2));
            Assert.AreEqual(GlassLifetime, pool.LifetimeOf(3));
        }

        [Test]
        public void ReusedSlot_GetsTheNewPiecesLifetime()
        {
            for (var i = 0; i < Capacity; i++) Spawn(GlassLifetime);
            SpawnDefault(); // the ring wraps: slot 0 is reused
            Assert.AreEqual(settings.DebrisLifetime, pool.LifetimeOf(0));
            Assert.AreEqual(Capacity, pool.ActiveCount, "capacity is never exceeded");
        }

        [Test]
        public void ShadowlessPiece_RestoresShadowWhenTheSlotIsReused()
        {
            Spawn(GlassLifetime, castShadows: false);
            Assert.IsFalse(pool.CastsShadow(0));
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.Off,
                root.transform.GetChild(0).GetComponent<MeshRenderer>().shadowCastingMode);

            for (var i = 1; i < Capacity; i++) SpawnDefault();
            SpawnDefault(); // slot 0 again
            Assert.IsTrue(pool.CastsShadow(0));
            Assert.AreEqual(UnityEngine.Rendering.ShadowCastingMode.On,
                root.transform.GetChild(0).GetComponent<MeshRenderer>().shadowCastingMode);
        }

        [Test]
        public void MaterialLifetime_ZeroFallsBackToTheDefault()
        {
            var plain = new MaterialKindSettings.Kind { debrisLifetime = 0f };
            var glass = new MaterialKindSettings.Kind { debrisLifetime = GlassLifetime };
            Assert.AreEqual(20f, plain.LifetimeOr(20f));
            Assert.AreEqual(GlassLifetime, glass.LifetimeOr(20f));
        }

        [Test]
        public void MaterialKindSettingsAsset_CoversEveryKind_AndOldKindsKeepTheDefaultLifetime()
        {
            var kinds = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>("Assets/_BlastLab/ScriptableObjects/MaterialKindSettings.asset");
            Assert.IsNotNull(kinds);
            foreach (MaterialKind kind in System.Enum.GetValues(typeof(MaterialKind)))
                Assert.IsTrue(kinds.Has(kind), $"no entry for {kind}");

            foreach (var kind in new[] { MaterialKind.Wood, MaterialKind.Concrete, MaterialKind.Metal, MaterialKind.Cardboard, MaterialKind.Powder })
                Assert.AreEqual(0f, kinds.Get(kind).debrisLifetime, $"{kind} keeps DestructionSettings.DebrisLifetime");
            Assert.Greater(kinds.Get(MaterialKind.Glass).LifetimeOr(20f), 0f);
            Assert.Less(kinds.Get(MaterialKind.Glass).LifetimeOr(20f), 20f, "glass vanishes sooner than other debris");
        }
    }
}
