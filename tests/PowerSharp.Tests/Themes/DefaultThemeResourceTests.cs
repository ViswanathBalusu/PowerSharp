// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Tests of the embedded default theme (T08.07.02). The XML is read with LINQ to XML, apart from the reader under test, and the structure is that of <c>CT_OfficeStyleSheet</c>
/// (ECMA-376 part 1 section 20.1.6.9 and annex A). No value of the design is repeated here, so that a change of the resource alone changes the design.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-182")]
[Requirement("FR-THM-183")]
[Requirement("FR-THM-184")]
[Requirement("FR-THM-185")]
public sealed class DefaultThemeResourceTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly string[] s_slots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    [TestMethod]
    public void Resource_HasTheChildrenOfAThemeInSchemaOrder()
    {
        XElement theme = Load();

        Assert.AreEqual(s_a + "theme", theme.Name);
        Assert.AreEqual("PowerSharp", theme.Attribute("name")!.Value);
        AssertNames(theme, "themeElements", "objectDefaults", "extraClrSchemeLst");
        AssertNames(theme.Element(s_a + "themeElements")!, "clrScheme", "fontScheme", "fmtScheme");
        Assert.IsFalse(theme.Element(s_a + "objectDefaults")!.HasElements);
        XElement variant = theme.Element(s_a + "extraClrSchemeLst")!.Elements().Single();
        AssertNames(variant, "clrScheme", "clrMap");
    }

    [TestMethod]
    public void EveryColorScheme_HasTwelveSrgbSlots()
    {
        XElement[] schemes = [.. Load().Descendants(s_a + "clrScheme")];

        Assert.HasCount(2, schemes);
        foreach (XElement scheme in schemes)
        {
            AssertNames(scheme, s_slots);
            foreach (XElement slot in scheme.Elements())
            {
                XElement color = slot.Elements().Single();
                Assert.AreEqual("srgbClr", color.Name.LocalName);
                Assert.MatchesRegex("^[0-9A-F]{6}$", color.Attribute("val")!.Value);
            }
        }
    }

    [TestMethod]
    public void DarkVariant_SwapsDarkAndLightInItsMap()
    {
        XElement map = Load().Descendants(s_a + "clrMap").Single();

        Assert.AreEqual("bg1=dk1 tx1=lt1 bg2=dk2 tx2=lt2", string.Join(' ', map.Attributes().Take(4).Select(static a => a.Name.LocalName + "=" + a.Value)));
        Assert.IsTrue(map.Attributes().Skip(4).All(static a => a.Name.LocalName == a.Value));
        Assert.HasCount(12, map.Attributes().ToArray());
    }

    [TestMethod]
    [DataRow("majorFont")]
    [DataRow("minorFont")]
    public void FontCollection_NamesALatinFontAndTheRequiredScripts(string collection)
    {
        XElement fonts = Load().Descendants(s_a + collection).Single();

        Assert.AreNotEqual(string.Empty, fonts.Element(s_a + "latin")!.Attribute("typeface")!.Value);
        var scripts = fonts.Elements(s_a + "font").ToDictionary(static f => f.Attribute("script")!.Value, static f => f.Attribute("typeface")!.Value);
        foreach (string script in (string[])["Jpan", "Hang", "Hans", "Hant", "Arab", "Hebr", "Thai", "Deva"])
        {
            Assert.IsTrue(scripts.TryGetValue(script, out string? typeface) && typeface.Length > 0, script);
        }
    }

    [TestMethod]
    [DataRow("fillStyleLst")]
    [DataRow("lnStyleLst")]
    [DataRow("effectStyleLst")]
    [DataRow("bgFillStyleLst")]
    public void StyleList_HasThreeDifferentEntriesThatUseThePlaceholderColorOnly(string list)
    {
        XElement styles = Load().Descendants(s_a + list).Single();

        Assert.HasCount(3, styles.Elements().ToArray());
        Assert.HasCount(3, styles.Elements().Select(static e => e.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)).Distinct().ToArray());
        Assert.IsTrue(styles.Descendants(s_a + "schemeClr").All(static c => c.Attribute("val")!.Value == "phClr"));
        Assert.IsFalse(styles.Descendants().Any(static e => e.Name.LocalName is "srgbClr" or "sysClr" or "prstClr" or "blip"));

        // The subtle effect style has no effect; every other entry shows the color of the shape.
        int withColor = styles.Elements().Count(static e => e.Descendants(s_a + "schemeClr").Any());
        Assert.AreEqual(list == "effectStyleLst" ? 2 : 3, withColor);
    }

    [TestMethod]
    public void Reader_ReadsTheResourceWithoutAReportAndKeepsNothingUnread()
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(BuiltInThemes.OpenResource("PowerSharp"), "/ppt/theme/theme1.xml", ownsStream: true);

        Theme? theme = ThemePartReader.Read(context, reader);

        Assert.IsNotNull(theme);
        sink.AssertNone();
        foreach (ModelNode node in ThemeNodes.Of(theme))
        {
            Assert.AreEqual(0, node.PreservedOrNull?.Count ?? 0, node.DiagnosticName);
        }
    }

    private static XElement Load()
    {
        using Stream stream = BuiltInThemes.OpenResource("PowerSharp");
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader);
    }

    private static void AssertNames(XElement parent, params string[] names)
    {
        Assert.AreEqual(string.Join(' ', names), string.Join(' ', parent.Elements().Select(static e => e.Name.LocalName)));
    }
}
