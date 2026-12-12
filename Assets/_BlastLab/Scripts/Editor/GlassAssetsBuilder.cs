using System;
using System.IO;
using BlastLab.Presentation;
using BlastLab.Simulation;
using UnityEditor;
using UnityEngine;

namespace BlastLab.Editor
{
    /// <summary>
    /// BlastLab ▸ Build Glass Assets: everything the Glass material kind needs, made in the Editor without third-party
    /// assets — the Glass physics material, procedurally synthesised break sounds (Audio/Break_Glass_*.wav: a bright
    /// crack plus a shower of small tinkles), the see-through shard material (URP Lit, Transparent, no shadows) and the
    /// Glass entry of MaterialKindSettings. Repeatable: assets are updated in place and keep their GUIDs.
    /// </summary>
    public static class GlassAssetsBuilder
    {
        public const string PhysicsPath = "Assets/_BlastLab/Art/Physics/Glass.physicMaterial";
        public const string ShardMaterialPath = "Assets/_BlastLab/Art/Materials/Items/Glass_Shard.mat";
        public const string AudioDir = "Assets/_BlastLab/Audio";
        public const int SoundVariants = 3;

        private const int SampleRate = 44100;

        [MenuItem("BlastLab/Build Glass Assets")]
        public static void BuildAll()
        {
            var physics = BuildPhysicsMaterial();
            var clips = BuildSounds();
            BuildShardMaterial();
            UpdateMaterialKind(physics, clips);
            AssetDatabase.SaveAssets();
            Debug.Log("BlastLab: glass assets built.");
        }

        // ---------- Physics ----------

        // Smooth and a little springy: shards skid and hop instead of sticking where they land.
        private static PhysicsMaterial BuildPhysicsMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PhysicsPath);
            var created = material == null;
            if (created) material = new PhysicsMaterial("Glass");
            material.dynamicFriction = 0.2f;
            material.staticFriction = 0.25f;
            material.bounciness = 0.3f;
            material.frictionCombine = PhysicsMaterialCombine.Average;
            material.bounceCombine = PhysicsMaterialCombine.Average;
            if (created) AssetDatabase.CreateAsset(material, PhysicsPath);
            else EditorUtility.SetDirty(material);
            return material;
        }

        // ---------- Shard material ----------

        // URP Lit, Transparent (alpha blend), slight blue-green tint, glossy, no shadow casting. Shared by every shard.
        private static void BuildShardMaterial()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(ShardMaterialPath);
            var created = material == null;
            if (created) material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Glass_Shard" };

            var tint = new Color(0.78f, 0.9f, 0.9f, 0.38f);
            material.SetColor("_BaseColor", tint);
            material.SetColor("_Color", tint);
            material.SetFloat("_Smoothness", 0.93f);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_SpecularHighlights", 1f);
            material.SetFloat("_EnvironmentReflections", 1f);

            material.SetFloat("_Surface", 1f); // Transparent
            material.SetFloat("_Blend", 0f);   // Alpha
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_AlphaClip", 0f);
            material.SetFloat("_Cull", 2f); // closed shard meshes: back faces culled (half the overdraw)
            material.SetFloat("_CastShadows", 0f);
            material.SetFloat("_ReceiveShadows", 1f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            material.DisableKeyword("_ALPHATEST_ON");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            material.SetShaderPassEnabled("ShadowCaster", false);
            material.SetShaderPassEnabled("DepthOnly", false);

            if (created) AssetDatabase.CreateAsset(material, ShardMaterialPath);
            else EditorUtility.SetDirty(material);
        }

        // ---------- MaterialKindSettings ----------

        private static void UpdateMaterialKind(PhysicsMaterial physics, AudioClip[] clips)
        {
            var settings = AssetDatabase.LoadAssetAtPath<MaterialKindSettings>(CatalogValidator.MaterialKindSettingsPath);
            if (settings == null) throw new InvalidOperationException($"MaterialKindSettings not found at {CatalogValidator.MaterialKindSettingsPath}.");

            var so = new SerializedObject(settings);
            var kinds = so.FindProperty("kinds");
            SerializedProperty entry = null;
            for (var i = 0; i < kinds.arraySize; i++)
            {
                var element = kinds.GetArrayElementAtIndex(i);
                if (element.FindPropertyRelative("kind").intValue == (int)MaterialKind.Glass) { entry = element; break; }
            }
            if (entry == null)
            {
                kinds.InsertArrayElementAtIndex(kinds.arraySize);
                entry = kinds.GetArrayElementAtIndex(kinds.arraySize - 1);
                entry.FindPropertyRelative("kind").intValue = (int)MaterialKind.Glass;
            }

            entry.FindPropertyRelative("physics").objectReferenceValue = physics;
            entry.FindPropertyRelative("density").floatValue = 4f;     // light shards (wood 6, cardboard 1.5)
            entry.FindPropertyRelative("dustColor").colorValue = new Color(0.86f, 0.92f, 0.95f, 0.25f);
            entry.FindPropertyRelative("chipColor").colorValue = new Color(0.82f, 0.94f, 0.97f, 1f); // glinting slivers
            entry.FindPropertyRelative("dust").floatValue = 0f;
            entry.FindPropertyRelative("volume").floatValue = 0.75f;
            entry.FindPropertyRelative("debrisLifetime").floatValue = 6f;
            var clipList = entry.FindPropertyRelative("breakClips");
            clipList.arraySize = clips.Length;
            for (var i = 0; i < clips.Length; i++) clipList.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(settings);
        }

        // ---------- Sounds ----------

        private struct Recipe
        {
            public float Seconds;
            public float Crack;      // loudness of the opening crack
            public float CrackDecay; // seconds
            public int Tinkles;      // small shards ringing after it
            public float Spread;     // seconds over which the tinkles fall
            public int Seed;
        }

        private static readonly Recipe[] Recipes =
        {
            new Recipe { Seconds = 1.1f, Crack = 1f, CrackDecay = 0.03f, Tinkles = 16, Spread = 0.75f, Seed = 701 },  // crack + shower
            new Recipe { Seconds = 1.3f, Crack = 0.55f, CrackDecay = 0.02f, Tinkles = 24, Spread = 0.95f, Seed = 702 }, // mostly tinkle
            new Recipe { Seconds = 0.7f, Crack = 1f, CrackDecay = 0.045f, Tinkles = 7, Spread = 0.35f, Seed = 703 },  // short bright crack
        };

        private static AudioClip[] BuildSounds()
        {
            var clips = new AudioClip[SoundVariants];
            for (var v = 0; v < SoundVariants; v++)
            {
                var path = $"{AudioDir}/Break_Glass_{v}.wav";
                WriteWav(Path.GetFullPath(path), Synthesize(Recipes[v]));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var importer = (AudioImporter)AssetImporter.GetAtPath(path);
                importer.forceToMono = true;
                importer.loadInBackground = false;
                var sample = importer.defaultSampleSettings;
                sample.loadType = AudioClipLoadType.DecompressOnLoad;
                sample.compressionFormat = AudioCompressionFormat.Vorbis;
                sample.quality = 0.5f;
                sample.preloadAudioData = false;
                importer.defaultSampleSettings = sample;
                importer.SaveAndReimport();
                clips[v] = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            }
            return clips;
        }

        /// <summary>
        /// Glass break: a high-passed noise crack with a short low-mid body, then many tiny "shards" — each a few
        /// inharmonic high sine partials with a fast decay — landing over a short time, denser at the start.
        /// </summary>
        public static float[] Synthesize(int variant) => Synthesize(Recipes[Mathf.Clamp(variant, 0, Recipes.Length - 1)]);

        private static float[] Synthesize(Recipe recipe)
        {
            var random = new System.Random(recipe.Seed);
            var length = Mathf.CeilToInt(recipe.Seconds * SampleRate);
            var samples = new float[length];

            // Crack: white noise through a one-pole high-pass (~2.5 kHz), plus a low-passed thump for weight.
            var hpAlpha = 1f / (1f + 2f * Mathf.PI * 2500f / SampleRate);
            var lpAlpha = 2f * Mathf.PI * 700f / SampleRate;
            float prevIn = 0f, prevHp = 0f, lp = 0f;
            var crackLength = Mathf.Min(length, (int)(recipe.CrackDecay * 8f * SampleRate));
            for (var i = 0; i < crackLength; i++)
            {
                var t = i / (float)SampleRate;
                var noise = (float)random.NextDouble() * 2f - 1f;
                var hp = hpAlpha * (prevHp + noise - prevIn);
                prevIn = noise;
                prevHp = hp;
                lp += lpAlpha * (noise - lp);
                var attack = Mathf.Clamp01(t / 0.0015f);
                samples[i] += recipe.Crack * attack * (0.9f * hp * Mathf.Exp(-t / recipe.CrackDecay) + 0.6f * lp * Mathf.Exp(-t / 0.018f));
            }

            // Tinkles: shards hitting the ground, more of them early on.
            for (var k = 0; k < recipe.Tinkles; k++)
            {
                var u = (float)random.NextDouble();
                var start = 0.01f + recipe.Spread * u * u;
                var amplitude = Mathf.Lerp(0.55f, 0.12f, start / Mathf.Max(0.01f, recipe.Spread)) * (0.6f + 0.4f * (float)random.NextDouble());
                var baseFrequency = 2600f + 4800f * (float)random.NextDouble();
                var decay = 0.03f + 0.09f * (float)random.NextDouble();
                AddTinkle(samples, start, baseFrequency, decay, amplitude, random);
            }

            // Normalise to 0.9 peak and fade the last 30 ms.
            var peak = 1e-6f;
            foreach (var s in samples) peak = Mathf.Max(peak, Mathf.Abs(s));
            var gain = 0.9f / peak;
            var fade = (int)(0.03f * SampleRate);
            for (var i = 0; i < length; i++)
            {
                var tail = length - 1 - i;
                samples[i] *= gain * (tail < fade ? tail / (float)fade : 1f);
            }
            return samples;
        }

        private static void AddTinkle(float[] samples, float start, float frequency, float decay, float amplitude, System.Random random)
        {
            // Inharmonic partials of a small plate.
            var ratios = new[] { 1f, 2.32f, 4.25f };
            var gains = new[] { 1f, 0.55f, 0.3f };
            var first = (int)(start * SampleRate);
            var count = Mathf.Min(samples.Length - first, (int)(decay * 7f * SampleRate));
            var phases = new float[ratios.Length];
            for (var p = 0; p < phases.Length; p++) phases[p] = (float)random.NextDouble() * Mathf.PI * 2f;
            for (var i = 0; i < count; i++)
            {
                var t = i / (float)SampleRate;
                var envelope = Mathf.Clamp01(t / 0.0008f) * Mathf.Exp(-t / decay);
                var value = 0f;
                for (var p = 0; p < ratios.Length; p++)
                {
                    var f = frequency * ratios[p];
                    if (f > SampleRate * 0.45f) continue;
                    // Higher partials die away faster.
                    value += gains[p] * Mathf.Sin(2f * Mathf.PI * f * t + phases[p]) * Mathf.Exp(-t * p * 12f);
                }
                samples[first + i] += amplitude * envelope * value;
            }
        }

        // 16-bit PCM mono WAV.
        private static void WriteWav(string fullPath, float[] samples)
        {
            using (var stream = new FileStream(fullPath, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream))
            {
                var dataBytes = samples.Length * 2;
                writer.Write(new[] { 'R', 'I', 'F', 'F' });
                writer.Write(36 + dataBytes);
                writer.Write(new[] { 'W', 'A', 'V', 'E' });
                writer.Write(new[] { 'f', 'm', 't', ' ' });
                writer.Write(16);
                writer.Write((short)1); // PCM
                writer.Write((short)1); // mono
                writer.Write(SampleRate);
                writer.Write(SampleRate * 2);
                writer.Write((short)2);
                writer.Write((short)16);
                writer.Write(new[] { 'd', 'a', 't', 'a' });
                writer.Write(dataBytes);
                foreach (var s in samples) writer.Write((short)Mathf.RoundToInt(Mathf.Clamp(s, -1f, 1f) * 32767f));
            }
        }
    }
}
