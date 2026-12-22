// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>Tests of <see cref="ColorMapMapper"/> and of the color maps of extra color schemes (T08.02.02, SR-THM-030 to SR-THM-033, FR-THM-125).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-THM-030")]
[Requirement("SR-THM-031")]
[Requirement("SR-THM-032")]
[Requirement("SR-THM-033")]
[Requirement("FR-THM-125")]
public sealed class ColorMapMapperTests
{
    private const string A = ThemePartReaderTests.A;
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    // Every name leads to a different slot than in the default map, and together the values use every token of ST_ColorSchemeIndex.
    private const string Shuffled = "bg1=\"dk1\" tx1=\"lt1\" bg2=\"dk2\" tx2=\"lt2\" accent1=\"accent2\" accent2=\"accent3\" accent3=\"accent4\" "
        + "accent4=\"accent5\" accent5=\"accent6\" accent6=\"accent1\" hlink=\"folHlink\" folHlink=\"hlink\"";

    private static readonly ThemeColorSlot[] s_shuffled =
    [
        ThemeColorSlot.Dark1, ThemeColorSlot.Light1, ThemeColorSlot.Dark2, ThemeColorSlot.Light2, ThemeColorSlot.Accent2, ThemeColorSlot.Accent3,
        ThemeColorSlot.Accent4, ThemeColorSlot.Accent5, ThemeColorSlot.Accent6, ThemeColorSlot.Accent1, ThemeColorSlot.FollowedHyperlink, ThemeColorSlot.Hyperlink,
    ];

    [TestMethod]
    public void ReadAttributes_EveryToken()
    {
        var sink = new RecordingDiagnosticsSink();
        using XmlReader reader = Open($"<p:clrMap xmlns:p=\"{P}\" {Shuffled}/>");
        var map = new ColorMap();

        ColorMapMapper.ReadAttributes(reader, map, new DiagnosticsReporter(sink));

        CollectionAssert.AreEqual(s_shuffled, Slots(map));
        sink.AssertNone();
    }

    [TestMethod]
    public void ReadAttributes_MissingAndInvalid_KeepDefaultsAndReportOnce()
    {
        var sink = new RecordingDiagnosticsSink();
        using XmlReader reader = Open($"<p:clrMap xmlns:p=\"{P}\" bg1=\"dk1\" tx1=\"bg1\" accent1=\"nothing\"/>");
        var map = new ColorMap();

        ColorMapMapper.ReadAttributes(reader, map, new DiagnosticsReporter(sink));

        Assert.AreEqual(ThemeColorSlot.Dark1, map.Background1);
        Assert.AreEqual(ThemeColorSlot.Dark1, map.Text1);
        Assert.AreEqual(ThemeColorSlot.Light2, map.Background2);
        Assert.AreEqual(ThemeColorSlot.Accent1, map.Accent1);
        sink.AssertCodes("PS0803");
    }

    [TestMethod]
    public void ReadOverride_BothChoicesAndNeither()
    {
        var sink = new RecordingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        using XmlReader master = Open($"<p:clrMapOvr xmlns:p=\"{P}\" xmlns:a=\"{A}\"><a:masterClrMapping/></p:clrMapOvr>");
        Assert.IsNull(ColorMapMapper.ReadOverride(master, reporter));
        using XmlReader own = Open($"<p:clrMapOvr xmlns:p=\"{P}\" xmlns:a=\"{A}\">\n <a:overrideClrMapping {Shuffled}/>\n</p:clrMapOvr>");
        ColorMap? map = ColorMapMapper.ReadOverride(own, reporter);
        Assert.IsNotNull(map);
        CollectionAssert.AreEqual(s_shuffled, Slots(map));
        Assert.AreEqual(XmlNodeType.EndElement, own.NodeType);
        sink.AssertNone();

        using XmlReader empty = Open($"<p:clrMapOvr xmlns:p=\"{P}\"/>");
        Assert.IsNull(ColorMapMapper.ReadOverride(empty, reporter));
        sink.AssertCodes("PS0803");
    }

    [TestMethod]
    public void WriteOverride_NullIsTheMasterMapping_OtherwiseTheTwelveAttributes()
    {
        XElement inherited = Written(null);
        XElement own = Written(ColorMap.Inverted);

        Assert.AreEqual(XName.Get("masterClrMapping", A), inherited.Elements().Single().Name);
        XElement mapping = own.Elements().Single();
        Assert.AreEqual(XName.Get("overrideClrMapping", A), mapping.Name);
        Assert.AreEqual(
            "bg1=dk1 tx1=lt1 bg2=dk2 tx2=lt2 accent1=accent1 accent2=accent2 accent3=accent3 accent4=accent4 accent5=accent5 accent6=accent6 hlink=hlink folHlink=folHlink",
            string.Join(' ', mapping.Attributes().Select(a => a.Name.LocalName + "=" + a.Value)));
    }

    [TestMethod]
    [DataRow("", "", DisplayName = "only what the schema allows")]
    [DataRow(" krlHink=\"x\"", "", DisplayName = "an unknown attribute")]
    [DataRow(" krlHink=\"x\"", "<a:future/>", DisplayName = "an unknown attribute and child")]
    public void ThemePart_ExtraSchemeMap_IsReadAndWrittenBack(string unknown, string child)
    {
        const string Scheme = "<a:clrScheme name=\"v\"><a:dk1><a:srgbClr val=\"000000\"/></a:dk1><a:lt1><a:srgbClr val=\"FFFFFF\"/></a:lt1>"
            + "<a:dk2><a:srgbClr val=\"111111\"/></a:dk2><a:lt2><a:srgbClr val=\"EEEEEE\"/></a:lt2><a:accent1><a:srgbClr val=\"100000\"/></a:accent1>"
            + "<a:accent2><a:srgbClr val=\"200000\"/></a:accent2><a:accent3><a:srgbClr val=\"300000\"/></a:accent3><a:accent4><a:srgbClr val=\"400000\"/></a:accent4>"
            + "<a:accent5><a:srgbClr val=\"500000\"/></a:accent5><a:accent6><a:srgbClr val=\"600000\"/></a:accent6><a:hlink><a:srgbClr val=\"700000\"/></a:hlink>"
            + "<a:folHlink><a:srgbClr val=\"800000\"/></a:folHlink></a:clrScheme>";
        string xml = ThemePartReaderTests.MinimalTheme(after: $"<a:extraClrSchemeLst><a:extraClrScheme>{Scheme}<a:clrMap {Shuffled}{unknown}>{child}</a:clrMap></a:extraClrScheme></a:extraClrSchemeLst>");
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/theme/theme1.xml", ownsStream: true);

        Theme? theme = ThemePartReader.Read(context, reader);

        Assert.IsNotNull(theme);
        ColorMap? map = theme.ExtraColorSchemes[0].Map;
        Assert.IsNotNull(map);
        CollectionAssert.AreEqual(s_shuffled, Slots(map));
        CollectionAssert.AreEqual(s_shuffled, Slots(theme.Clone().ExtraColorSchemes[0].Map!), "A clone keeps the map.");
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, "/ppt/theme/theme1.xml"))
        {
            ThemePartWriter.Write(writer, new PreservedXmlEmitter(scope), theme, null);
        }

        XElement written = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF')).Root!.Descendants(XName.Get("clrMap", A)).Single();
        CollectionAssert.AreEquivalent((Shuffled + unknown).Split(' '), written.Attributes().Select(a => $"{a.Name.LocalName}=\"{a.Value}\"").ToArray());
        Assert.AreEqual(child.Length > 0 ? 1 : 0, written.Elements().Count(), "The child is kept too.");
    }

    private static XmlReader Open(string xml)
    {
        var reader = XmlReader.Create(new StringReader(xml));
        _ = reader.MoveToContent();
        return reader;
    }

    private static ThemeColorSlot[] Slots(ColorMap map)
    {
        return [map.Background1, map.Text1, map.Background2, map.Text2, map.Accent1, map.Accent2, map.Accent3, map.Accent4, map.Accent5, map.Accent6, map.Hyperlink, map.FollowedHyperlink];
    }

    // The p:clrMapOvr is written under a root that declares the two namespaces.
    private static XElement Written(ColorMap? map)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, "/ppt/slides/slide1.xml"))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.Use("a", A);
            writer.StartRoot("sld", namespaces);
            ColorMapMapper.WriteOverride(writer, map);
            writer.EndElement();
            writer.Complete();
        }

        return XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF')).Root!.Elements().Single();
    }
}
