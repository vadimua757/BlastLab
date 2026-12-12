using System.Xml;
using BlastLab.Editor;
using NUnit.Framework;

namespace BlastLab.Tests
{
    public class AndroidMonochromeIconTests
    {
        private const string Xml =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<adaptive-icon xmlns:android=\"http://schemas.android.com/apk/res/android\">\n" +
            "    <background android:drawable=\"@mipmap/app_icon_background\"/>\n" +
            "    <foreground android:drawable=\"@mipmap/app_icon_foreground\"/>\n" +
            "</adaptive-icon>\n";

        [Test]
        public void AddsMonochromeBeforeClosingTag()
        {
            var result = AndroidMonochromeIconPostprocessor.AddMonochrome(Xml, "app_icon_monochrome");
            StringAssert.Contains("<monochrome android:drawable=\"@drawable/app_icon_monochrome\"/>", result);
            Assert.Less(result.IndexOf("<foreground"), result.IndexOf("<monochrome"));
            Assert.Less(result.IndexOf("<monochrome"), result.IndexOf("</adaptive-icon>"));
        }

        [Test]
        public void IsIdempotent()
        {
            var once = AndroidMonochromeIconPostprocessor.AddMonochrome(Xml, "app_icon_monochrome");
            var twice = AndroidMonochromeIconPostprocessor.AddMonochrome(once, "app_icon_monochrome");
            Assert.AreEqual(once, twice);
        }

        [Test]
        public void ReplacesExistingMonochromeLayer()
        {
            var once = AndroidMonochromeIconPostprocessor.AddMonochrome(Xml, "old");
            var result = AndroidMonochromeIconPostprocessor.AddMonochrome(once, "new");
            StringAssert.Contains("@drawable/new", result);
            StringAssert.DoesNotContain("@drawable/old", result);
        }

        [Test]
        public void InvalidXmlReturnsNull()
        {
            Assert.IsNull(AndroidMonochromeIconPostprocessor.AddMonochrome("<foo/>", "x"));
            Assert.IsNull(AndroidMonochromeIconPostprocessor.AddMonochrome("", "x"));
        }

        [Test]
        public void KeepsCrlfLineEndings()
        {
            var crlf = Xml.Replace("\n", "\r\n");
            var result = AndroidMonochromeIconPostprocessor.AddMonochrome(crlf, "app_icon_monochrome");
            StringAssert.Contains("<monochrome", result);
            Assert.AreEqual(-1, result.Replace("\r\n", string.Empty).IndexOf('\n'), "no bare LF added");
            Assert.AreEqual(result, AndroidMonochromeIconPostprocessor.AddMonochrome(result, "app_icon_monochrome"));
            Parse(result);
        }

        [Test]
        public void ReplacesTheLongFormOfTheMonochromeElement()
        {
            var xml = Xml.Replace("</adaptive-icon>",
                "    <monochrome android:drawable=\"@drawable/old\"></monochrome>\n</adaptive-icon>");
            var result = AndroidMonochromeIconPostprocessor.AddMonochrome(xml, "new");
            StringAssert.Contains("<monochrome android:drawable=\"@drawable/new\"/>", result);
            StringAssert.DoesNotContain("@drawable/old", result);
            StringAssert.DoesNotContain("</monochrome>", result);
            Parse(result);
        }

        [Test]
        public void IgnoresMonochromeInsideComments()
        {
            const string comment = "<!-- <monochrome android:drawable=\"@drawable/x\"/> </adaptive-icon> -->";
            var xml = Xml.Replace("    <background", "    " + comment + "\n    <background");
            var result = AndroidMonochromeIconPostprocessor.AddMonochrome(xml, "app_icon_monochrome");
            StringAssert.Contains(comment, result, "the comment stays as it is");
            StringAssert.Contains("<monochrome android:drawable=\"@drawable/app_icon_monochrome\"/>", result);
            Assert.Less(result.IndexOf("<foreground"), result.LastIndexOf("<monochrome"));
            Parse(result);
        }

        [Test]
        public void HandlesSingleLineXml()
        {
            const string xml = "<adaptive-icon xmlns:android=\"http://schemas.android.com/apk/res/android\">" +
                               "<background android:drawable=\"@mipmap/b\"/><foreground android:drawable=\"@mipmap/f\"/></adaptive-icon>";
            var result = AndroidMonochromeIconPostprocessor.AddMonochrome(xml, "app_icon_monochrome");
            Assert.Less(result.IndexOf("<foreground"), result.IndexOf("<monochrome"));
            Assert.Less(result.IndexOf("<monochrome"), result.IndexOf("</adaptive-icon>"));
            Assert.AreEqual(result, AndroidMonochromeIconPostprocessor.AddMonochrome(result, "app_icon_monochrome"));
            Parse(result);
        }

        [Test]
        public void UnclosedMonochromeElementReturnsNull()
        {
            var xml = Xml.Replace("</adaptive-icon>", "<monochrome android:drawable=\"@drawable/x\"></adaptive-icon>");
            Assert.IsNull(AndroidMonochromeIconPostprocessor.AddMonochrome(xml, "y"));
        }

        private static void Parse(string xml) => new XmlDocument().LoadXml(xml);
    }
}
