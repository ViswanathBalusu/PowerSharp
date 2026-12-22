// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Formats.Pptx.Themes;

/// <summary>The mapping of p:style (T08.03.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-THM-040")]
[Requirement("SR-THM-041")]
[Requirement("SR-THM-042")]
public sealed class ShapeStyleMapperTests
{
    private const string Head = "<p:cNvPr id=\"2\" name=\"s\"/>";
    private const string Properties = "<p:spPr><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>";

    private const string Full =
        "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"><a:shade val=\"15000\"/></a:schemeClr></a:lnRef><a:fillRef idx=\"1001\"><a:srgbClr val=\"102030\"/></a:fillRef>"
        + "<a:effectRef idx=\"0\"><a:sysClr val=\"windowText\"/></a:effectRef><a:fontRef idx=\"major\"><a:prstClr val=\"red\"/></a:fontRef></p:style>";

    private static readonly XNamespace s_p = RepairDeck.P;
    private static readonly XNamespace s_a = RepairDeck.A;

    public static IEnumerable<object[]> Styles =>
    [
        [Full],
        ["<p:style><a:lnRef idx=\"0\"/><a:fillRef idx=\"0\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"none\"/></p:style>"],
        ["<p:style><a:lnRef idx=\"1000\"/><a:fillRef idx=\"999\"/><a:effectRef idx=\"2147483647\"/><a:fontRef idx=\"minor\"/></p:style>"],
        ["<p:style><a:fillRef idx=\"1\"/><a:fontRef idx=\"minor\"/></p:style>"],
        ["<p:style><a:lnRef idx=\"1\"/><a:fillRef idx=\"1\"/><a:effectRef idx=\"1\"/><a:fontRef idx=\"other\"/></p:style>"],
        ["<p:style><a:lnRef idx=\"1\"/><x:more v=\"1\"/><a:fillRef idx=\"1\"/><a:effectRef idx=\"1\"/><a:fontRef idx=\"minor\"/></p:style>"],
        ["<p:style x:flag=\"1\"><a:lnRef idx=\"1\"/><a:fillRef idx=\"1\"/><a:effectRef idx=\"1\"/><a:fontRef idx=\"minor\"/></p:style>"],
        [Alternate(Full, "<p:style><a:lnRef idx=\"3\"/><a:fillRef idx=\"3\"/><a:effectRef idx=\"3\"/><a:fontRef idx=\"none\"/></p:style>")],
        [
            "<p:style>" + Alternate("<a:lnRef idx=\"2\"/>", "<a:lnRef idx=\"1\"/>") + "<a:fillRef idx=\"1\">"
            + Alternate("<a:schemeClr val=\"accent1\"/>", "<a:schemeClr val=\"accent2\"/>") + "</a:fillRef><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"/></p:style>",
        ],
    ];

    [TestMethod]
    [DynamicData(nameof(Styles))]
    public void EveryShapeKindWithAStyle_IsWrittenBackUnchanged(string style)
    {
        using Presentation presentation = PageRoundTrip.Load(Deck(style));

        Assert.AreEqual(string.Empty, string.Join("\n", PageRoundTrip.FindDifferences(presentation)));
    }

    [TestMethod]
    public void TheReferences_AreInTheModel()
    {
        using Presentation presentation = PageRoundTrip.Load(Deck(Full));
        Shape[] shapes = [.. presentation.Slides[0].Shapes.Shapes];

        foreach (ShapeStyleReference style in new[] { ((AutoShape)shapes[0]).Style!, ((Connector)shapes[1]).Style!, ((PictureFrame)shapes[2]).Style! })
        {
            Assert.AreEqual(2, style.Line.Index);
            Assert.AreEqual(SchemeColor.Accent1, style.Line.Color!.Scheme);
            Assert.AreEqual(1001, style.Fill.Index);
            Assert.AreEqual(ColorSpec.FromSrgb(0x10, 0x20, 0x30), style.Fill.Color);
            Assert.AreEqual(0, style.Effect.Index);
            Assert.AreEqual(ThemeFontCollectionIndex.Major, style.Font.Collection);
            Assert.AreEqual(ColorKind.Preset, style.Font.Color!.Kind);
        }
    }

    [TestMethod]
    public void AnEditedStyle_IsWritten_AndARemovedOneIsGone()
    {
        using Presentation presentation = PageRoundTrip.Load(Deck("<p:style><a:fillRef idx=\"1\"/><a:fontRef idx=\"other\"/></p:style>"));
        Slide slide = presentation.Slides[0];
        var shape = (AutoShape)slide.Shapes.Shapes[0];
        shape.Style!.Effect = new StyleMatrixReference(3, ColorSpec.FromScheme(SchemeColor.Accent2));
        shape.Style.Font = new FontReference(ThemeFontCollectionIndex.Minor, null);
        ((Connector)slide.Shapes.Shapes[1]).Style = null;

        var written = XElement.Load(new MemoryStream(PageRoundTrip.Write(slide, out _)));

        XElement style = written.Descendants(s_p + "sp").Single().Element(s_p + "style")!;
        CollectionAssert.AreEqual(new[] { s_a + "fillRef", s_a + "effectRef", s_a + "fontRef" }, style.Elements().Select(static e => e.Name).ToArray());
        Assert.AreEqual("accent2", style.Element(s_a + "effectRef")!.Element(s_a + "schemeClr")!.Attribute("val")!.Value);
        Assert.AreEqual("minor", style.Element(s_a + "fontRef")!.Attribute("idx")!.Value);
        Assert.IsNull(written.Descendants(s_p + "cxnSp").Single().Element(s_p + "style"));
    }

    private static string Alternate(string choice, string fallback)
    {
        return "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" Requires=\"a14\">"
            + choice + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>";
    }

    // A shape, a connector and a picture with the style.
    private static byte[] Deck(string style)
    {
        return AreaDecks.BuildSlide(
            "<p:sp><p:nvSpPr>" + Head + "<p:cNvSpPr/><p:nvPr/></p:nvSpPr>" + Properties + style + "</p:sp>"
            + "<p:cxnSp><p:nvCxnSpPr>" + Head.Replace("id=\"2\"", "id=\"3\"", StringComparison.Ordinal) + "<p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr>" + Properties + style + "</p:cxnSp>"
            + "<p:pic><p:nvPicPr>" + Head.Replace("id=\"2\"", "id=\"4\"", StringComparison.Ordinal) + "<p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId10\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + Properties + style + "</p:pic>");
    }
}
