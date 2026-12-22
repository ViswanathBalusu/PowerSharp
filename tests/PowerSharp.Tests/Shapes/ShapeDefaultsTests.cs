// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the default names and the object defaults of new shapes (T09.08.04, spec 09 section 6.16, FR-THM-081): a theme with and without <c>a:objectDefaults</c>, which theme counts for which page, and other display names.
/// The results with a theme default are those that PowerPoint 2019 (16.0 build 20625) gave for the same defaults.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-250")]
[Requirement("FR-SHP-251")]
[Requirement("FR-SHP-252")]
[Requirement("FR-THM-080")]
[Requirement("FR-THM-081")]
public sealed class ShapeDefaultsTests
{
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string Blue = "<a:solidFill><a:srgbClr val=\"0000FF\"/></a:solidFill>";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // The default of the shape that PowerPoint wrote for SetShapesDefaultProperties, with a transform and a geometry added.
    private const string FullDefault =
        "<a:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm><a:prstGeom prst=\"heart\"><a:avLst/></a:prstGeom>" + Red + "<a:ln w=\"63500\"/></a:spPr>"
        + "<a:bodyPr rtlCol=\"0\" anchor=\"b\"/>"
        + "<a:lstStyle><a:defPPr algn=\"r\"><a:defRPr sz=\"3000\" dirty=\"0\" err=\"1\" smtClean=\"0\">" + Blue + "</a:defRPr></a:defPPr><a:lvl1pPr algn=\"just\"/></a:lstStyle>"
        + "<a:style><a:lnRef idx=\"3\"><a:schemeClr val=\"accent2\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent2\"/></a:fillRef><a:effectRef idx=\"1\"><a:schemeClr val=\"accent2\"/></a:effectRef>"
        + "<a:fontRef idx=\"major\"><a:schemeClr val=\"dk1\"/></a:fontRef></a:style>";

    private static PowerSharp.Themes.ShapeDefaults Default(string name, string content, string prefix = "a")
    {
        string text = "<a:" + name + ">" + content + "</a:" + name + ">";
        var payload = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            NewShapeXml.A,
            name,
            text.Replace("<a:", "<" + prefix + ":", StringComparison.Ordinal).Replace("</a:", "</" + prefix + ":", StringComparison.Ordinal),
            prefix,
            [new PreservedNamespace(prefix, NewShapeXml.A), new PreservedNamespace("r", Relationships)]);
        return PowerSharp.Themes.ShapeDefaults.FromPayload(payload);
    }

    private static XElement Write(ShapeDeck deck)
    {
        return NewShapeXml.WriteShapes(deck.Slide.Shapes).Single();
    }

    // ---- theme defaults ----

    [TestMethod]
    [DataRow("a")]
    [DataRow("p", DisplayName = "the prefix of DrawingML is p")]
    public void AShape_TakesEverythingOfTheDefaultButItsTransformAndGeometry(string prefix)
    {
        var deck = new ShapeDeck();
        deck.Master.Theme.ObjectDefaults.Shape = Default("spDef", FullDefault, prefix);

        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(10, 20, 30, 40), "New");

        Assert.AreEqual("Rectangle 1", shape.Name);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), shape.Format.Fill);
        Assert.AreEqual(new Length(63_500), shape.Format.Line!.Width);
        XElement written = Write(deck);
        NewShapeXml.Child(written, "nvSpPr").Remove();
        NewShapeXml.AssertContent(
            "<p:spPr><a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + Red + "<a:ln w=\"63500\"/></p:spPr>"
            + "<p:style><a:lnRef idx=\"3\"><a:schemeClr val=\"accent2\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent2\"/></a:fillRef><a:effectRef idx=\"1\"><a:schemeClr val=\"accent2\"/></a:effectRef>"
            + "<a:fontRef idx=\"major\"><a:schemeClr val=\"dk1\"/></a:fontRef></p:style>"
            + "<p:txBody><a:bodyPr rtlCol=\"0\" anchor=\"b\"/><a:lstStyle/><a:p><a:pPr algn=\"r\"/><a:r><a:rPr sz=\"3000\">" + Blue + "</a:rPr><a:t>New</a:t></a:r><a:endParaRPr sz=\"3000\">" + Blue + "</a:endParaRPr></a:p></p:txBody>",
            written,
            "The shape");
    }

    [TestMethod]
    public void ASparseDefault_KeepsTheCentredText_AndGivesNoStyle()
    {
        var deck = new ShapeDeck();
        deck.Master.Theme.ObjectDefaults.Shape = Default(
            "spDef",
            "<a:spPr>" + Red + "</a:spPr><a:bodyPr/><a:lstStyle><a:lvl1pPr algn=\"r\"><a:defRPr sz=\"3000\"/></a:lvl1pPr></a:lstStyle>");
        _ = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));

        XElement written = Write(deck);

        NewShapeXml.Child(written, "nvSpPr").Remove();
        NewShapeXml.AssertContent(
            "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1\" cy=\"1\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + Red + "</p:spPr>"
            + "<p:txBody><a:bodyPr rtlCol=\"0\" anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr algn=\"ctr\"/></a:p></p:txBody>",
            written,
            "The shape");
    }

    [TestMethod]
    public void ATextBox_TakesTheTextDefault_AndALineTheLineDefault()
    {
        var deck = new ShapeDeck();
        deck.Master.Theme.ObjectDefaults.Text = Default("txDef", "<a:spPr/><a:bodyPr wrap=\"none\"/><a:lstStyle><a:defPPr algn=\"r\"/></a:lstStyle>");
        deck.Master.Theme.ObjectDefaults.Line = Default("lnDef", "<a:spPr><a:ln w=\"63500\"><a:tailEnd type=\"triangle\"/></a:ln></a:spPr><a:bodyPr/><a:lstStyle/>");

        AutoShape box = deck.Slide.Shapes.Shapes.AddTextBox(Box(0, 0, 1, 1));
        Connector line = deck.Slide.Shapes.Shapes.AddLine(At(0, 0), At(1, 1));
        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));

        Assert.IsNull(box.Format.Fill, "The shape properties come from the default alone.");
        Assert.AreEqual(TextWrapping.None, box.TextBody!.Properties.Wrap);
        Assert.IsInstanceOfType<Autofit.Shape>(box.TextBody.Properties.Autofit, "The body properties lie on top of the built-in ones.");
        Assert.AreEqual(TextAlignment.Right, box.TextBody.Paragraphs[0].Properties.Alignment);
        Assert.AreEqual(new Length(63_500), line.Format.Line!.Width);
        Assert.AreEqual(LineEndType.Triangle, line.Format.Line.Tail!.Type);
        Assert.IsFalse(line.HasPreserved);
        Assert.IsNotNull(shape.Style, "The theme has no default for shapes, so the shape has the built-in style.");
    }

    [TestMethod]
    public void WhatNamesARelationshipOfTheTheme_IsLeftOut()
    {
        var deck = new ShapeDeck();
        deck.Master.Theme.ObjectDefaults.Shape = Default(
            "spDef",
            "<a:spPr><a:blipFill><a:blip r:embed=\"rId1\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill><a:ln w=\"12700\"/></a:spPr><a:bodyPr/>"
            + "<a:lstStyle><a:defPPr><a:defRPr sz=\"1200\"><a:hlinkClick r:id=\"rId2\"/></a:defRPr></a:defPPr></a:lstStyle>");

        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1), "text");

        Assert.IsNull(shape.Format.Fill);
        Assert.AreEqual(new Length(12_700), shape.Format.Line!.Width);
        Assert.AreEqual(Length.FromCentipoints(1_200), shape.TextBody!.Paragraphs[0].Runs.Single().Properties.Size);
        Assert.DoesNotContain("rId", Write(deck).ToString());
    }

    [TestMethod]
    [DataRow("<a:spPr><a:ln></a:spPr>", DisplayName = "not well-formed")]
    [DataRow("<a:spPr>" + Red + "</a:spPr><a:bodyPr anchor=\"b\"/><a:oops>", DisplayName = "damaged behind content that was read")]
    public void ADamagedDefault_IsNoDefault(string content)
    {
        var deck = new ShapeDeck();
        deck.Master.Theme.ObjectDefaults.Shape = Default("spDef", content);

        AutoShape shape = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1));

        Assert.IsNull(shape.Format.Fill);
        Assert.AreEqual(TextAnchor.Center, shape.TextBody!.Properties.Anchor);
        Assert.IsNotNull(shape.Style);
    }

    // ---- which theme ----

    [TestMethod]
    public void TheThemeOfTheMasterOfThePage_Counts()
    {
        var deck = new ShapeDeck();
        var second = new SlideMaster(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(second);
        deck.Presentation.Masters.AttachLast(second);
        var layout = new SlideLayout(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(layout);
        second.Layouts.AttachLast(layout);
        deck.Master.Theme.ObjectDefaults.Shape = Default("spDef", "<a:spPr><a:ln w=\"1\"/></a:spPr><a:bodyPr/><a:lstStyle/>");
        second.Theme.ObjectDefaults.Shape = Default("spDef", "<a:spPr><a:ln w=\"2\"/></a:spPr><a:bodyPr/><a:lstStyle/>");

        Assert.AreEqual(1, LineWidth(deck.Master));
        Assert.AreEqual(1, LineWidth(deck.Layout));
        Assert.AreEqual(2, LineWidth(second));
        Assert.AreEqual(2, LineWidth(layout));
        Assert.IsNull(LineWidth(deck.Slide), "A slide without a layout in a presentation with two masters has no theme.");
        deck.Slide.Layout = layout;
        Assert.AreEqual(2, LineWidth(deck.Slide));
        deck.Slide.Layout = deck.Layout;
        Assert.AreEqual(1, LineWidth(deck.Slide));
    }

    private static long? LineWidth(SlideBase page)
    {
        return page.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)).Format.Line?.Width?.Emu;
    }

    // ---- names ----

    [TestMethod]
    public void NamingOptions_ReplaceTheDisplayNames()
    {
        var deck = new ShapeDeck();
        long version = deck.Presentation.Version;
        deck.Presentation.ShapeNaming = new ShapeNamingOptions
        {
            TextBox = "Textfeld",
            PresetNames = new Dictionary<PresetShape, string> { [PresetShape.Rectangle] = "Rechteck", [PresetShape.Line] = "Gerader Verbinder" },
        };
        Assert.AreEqual(version, deck.Presentation.Version, "The names are a setting and not content.");
        ShapeCollection shapes = deck.Slide.Shapes.Shapes;

        Assert.AreEqual("Rechteck 1", shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)).Name);
        Assert.AreEqual("Oval 2", shapes.AddAutoShape(PresetShape.Ellipse, Box(0, 0, 1, 1)).Name);
        Assert.AreEqual("Textfeld 3", shapes.AddTextBox(Box(0, 0, 1, 1)).Name);
        Assert.AreEqual("Gerader Verbinder 4", shapes.AddLine(At(0, 0), At(1, 1)).Name);

        deck.Presentation.ShapeNaming = ShapeNamingOptions.Default;
        Assert.AreEqual("Rectangle 5", shapes.AddAutoShape(PresetShape.Rectangle, Box(0, 0, 1, 1)).Name);
    }

    [TestMethod]
    public void NamingOptions_CopyTheDictionaryAndRefuseUnusableNames()
    {
        var names = new Dictionary<PresetShape, string> { [PresetShape.Rectangle] = "A" };
        var options = new ShapeNamingOptions { PresetNames = names };
        names[PresetShape.Rectangle] = "B";
        Assert.AreEqual("A", options.PresetNames[PresetShape.Rectangle]);
        Assert.AreEqual("TextBox", options.TextBox);
        Assert.AreEqual("Ink", options.Ink);
        Assert.AreEqual(options, new ShapeNamingOptions { PresetNames = new Dictionary<PresetShape, string> { [PresetShape.Rectangle] = "A" } });
        Assert.AreNotEqual(options, options with { PresetNames = names });
        Assert.AreNotEqual(options, options with { TextBox = "Text" });

        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ShapeNamingOptions { TextBox = " " });
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ShapeNamingOptions { Ink = "a\0" });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new ShapeNamingOptions { PresetNames = null! });
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new ShapeNamingOptions { PresetNames = new Dictionary<PresetShape, string> { [PresetShape.Sun] = string.Empty } });
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new ShapeDeck().Presentation.ShapeNaming = null!);
    }
}
