using System;
using BlastLab.Editor;
using NUnit.Framework;
using UnityEngine;

namespace BlastLab.Tests
{
    /// <summary>TASK 016a: sidecar <c>&lt;id&gt;.parts.json</c> format 1 parsed by <see cref="YardPartsManifest.Parse"/>.</summary>
    public class YardPartsManifestTests
    {
        private const string Shed = @"{
  ""format"": 1,
  ""id"": ""block_shed_wood"",
  ""blender"": ""5.3.1"",
  ""slots"": [""Main"", ""Trim""],
  ""dims"": { ""wallHalf"": 1.25, ""boardThickness"": 0.025, ""wallHeight"": 2.1 },
  ""parts"": [
    { ""name"": ""front_b00"", ""group"": """", ""wall"": ""front"", ""board"": 0,
      ""frame"": { ""x"": 0, ""y"": 0, ""z"": 0, ""w"": 1 }, ""stageOf"": """", ""stage"": 0, ""triangles"": 44, ""hash"": ""ab12"" },
    { ""name"": ""roof_front_left"", ""group"": """", ""wall"": ""roof"", ""board"": -1,
      ""frame"": { ""x"": 0.2588, ""y"": 0, ""z"": 0, ""w"": 0.9659 }, ""stageOf"": """", ""stage"": 0, ""triangles"": 12, ""hash"": ""cd34"" }
  ]
}";

        private const string Sedan = @"{
  ""format"": 1, ""id"": ""prop_car_sedan"", ""blender"": ""5.3.1"", ""slots"": [""Paint"", ""Rubber"", ""Accent""],
  ""parts"": [
    { ""name"": ""body_front"", ""group"": ""body"", ""wall"": """", ""board"": -1, ""frame"": { ""x"": 0, ""y"": 0, ""z"": 0, ""w"": 1 },
      ""stageOf"": """", ""stage"": 0, ""triangles"": 120, ""hash"": ""h1"" },
    { ""name"": ""body_front__dent1"", ""group"": ""body"", ""wall"": """", ""board"": -1, ""frame"": { ""x"": 0, ""y"": 0, ""z"": 0, ""w"": 1 },
      ""stageOf"": ""body_front"", ""stage"": 1, ""triangles"": 120, ""hash"": ""h2"" }
  ]
}";

        [Test]
        public void ParsesAllFields()
        {
            var manifest = YardPartsManifest.Parse(Shed);

            Assert.AreEqual(1, manifest.format);
            Assert.AreEqual("block_shed_wood", manifest.id);
            Assert.AreEqual("5.3.1", manifest.blender);
            CollectionAssert.AreEqual(new[] { "Main", "Trim" }, manifest.slots);
            Assert.IsTrue(manifest.dims.IsSet);
            Assert.AreEqual(1.25f, manifest.dims.wallHalf, 1e-6f);
            Assert.AreEqual(0.025f, manifest.dims.boardThickness, 1e-6f);
            Assert.AreEqual(2.1f, manifest.dims.wallHeight, 1e-6f);

            Assert.AreEqual(2, manifest.parts.Length);
            var board = manifest.parts[0];
            Assert.AreEqual("front_b00", board.name);
            Assert.AreEqual("front", board.wall);
            Assert.AreEqual(0, board.board);
            Assert.AreEqual(44, board.triangles);
            Assert.AreEqual("ab12", board.hash);
            Assert.IsFalse(board.IsStage);
            var roof = manifest.parts[1];
            Assert.AreEqual(-1, roof.board);
            Assert.AreEqual(0.2588f, roof.frame.x, 1e-6f);
            Assert.AreEqual(0.9659f, roof.frame.w, 1e-6f);
        }

        [Test]
        public void MissingDims_IsTolerated()
        {
            var manifest = YardPartsManifest.Parse(Sedan);

            Assert.IsNotNull(manifest.dims);
            Assert.IsFalse(manifest.dims.IsSet);
            Assert.AreEqual("body", manifest.parts[0].group);
            Assert.IsTrue(manifest.parts[1].IsStage);
            Assert.AreEqual("body_front", manifest.parts[1].stageOf);
            Assert.AreEqual(1, manifest.parts[1].stage);
        }

        [Test]
        public void WrongFormat_Throws()
        {
            var exception = Assert.Throws<InvalidOperationException>(() => YardPartsManifest.Parse(Sedan.Replace("\"format\": 1", "\"format\": 2"), "x.parts.json"));
            StringAssert.Contains("format 2", exception.Message);
            StringAssert.Contains("x.parts.json", exception.Message);
        }

        [Test]
        public void DuplicateName_Throws()
        {
            var json = Sedan.Replace("\"body_front__dent1\"", "\"body_front\"");
            var exception = Assert.Throws<InvalidOperationException>(() => YardPartsManifest.Parse(json));
            StringAssert.Contains("'body_front' is duplicated", exception.Message);
        }

        [TestCase("")]
        [TestCase("not json")]
        [TestCase("{\"format\": 1, \"id\": \"a\", \"parts\": []}")]
        [TestCase("{\"format\": 1, \"parts\": [{\"name\": \"a\"}]}")]
        [TestCase("{\"format\": 1, \"id\": \"a\", \"parts\": [{\"name\": \"\"}]}")]
        public void InvalidSidecar_Throws(string json)
        {
            Assert.Throws<InvalidOperationException>(() => YardPartsManifest.Parse(json));
        }

        [Test]
        public void RoundTripsThroughJsonUtility()
        {
            var manifest = YardPartsManifest.Parse(Shed);
            var again = YardPartsManifest.Parse(JsonUtility.ToJson(manifest));
            Assert.AreEqual(manifest.parts[1].frame, again.parts[1].frame);
            Assert.AreEqual(manifest.dims.wallHeight, again.dims.wallHeight);
        }
    }
}
