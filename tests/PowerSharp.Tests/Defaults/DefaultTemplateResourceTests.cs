// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Defaults;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Defaults;

/// <summary>
/// Tests of the embedded parts of the default template (T07.12.01, FR-DOM-320, FR-DOM-321), read with LINQ to XML apart from the reader under test. The names and types
/// are those of spec 07 section 6.12; the grid is that of docs/design/default-template.md.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-320")]
[Requirement("FR-DOM-321")]
public sealed class DefaultTemplateResourceTests
{
    private const long SlideWidth = 12_192_000;
    private const long SlideHeight = 6_858_000;
    private const long Margin = 609_600;

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    // The layouts in order: the placeholders are type and index, with the schema defaults obj and 0; dt, ftr and sldNum are on every layout.
    [TestMethod]
    [DataRow(1, "title", "Title Slide", "ctrTitle subTitle:1")]
    [DataRow(2, "obj", "Title and Content", "title obj:1")]
    [DataRow(3, "secHead", "Section Header", "title body:1")]
    [DataRow(4, "twoObj", "Two Content", "title obj:1 obj:2")]
    [DataRow(5, "twoTxTwoObj", "Comparison", "title body:1 obj:2 body:3 obj:4")]
    [DataRow(6, "titleOnly", "Title Only", "title")]
    [DataRow(7, "blank", "Blank", "")]
    [DataRow(8, "objTx", "Content with Caption", "title obj:1 body:2")]
    [DataRow(9, "picTx", "Picture with Caption", "title pic:1 body:2")]
    [DataRow(10, "vertTx", "Title and Vertical Text", "title body:1")]
    [DataRow(11, "vertTitleAndTx", "Vertical Title and Text", "title body:1")]
    public void Layout_HasItsTypeNameAndPlaceholders(int number, string type, string name, string placeholders)
    {
        XElement layout = Load(string.Create(CultureInfo.InvariantCulture, $"slideLayout{number}.xml"));

        Assert.AreEqual(s_p + "sldLayout", layout.Name);
        Assert.AreEqual(type, layout.Attribute("type")!.Value);
        Assert.AreEqual(name, layout.Element(s_p + "cSld")!.Attribute("name")!.Value);
        Assert.AreEqual((placeholders + " dt:10 ftr:11 sldNum:12").Trim(), Placeholders(layout));
        Assert.AreEqual(type.StartsWith("vert", StringComparison.Ordinal), layout.Descendants(s_a + "bodyPr").Any(static b => (string?)b.Attribute("vert") == "eaVert"));
        AssertShapes(layout);
    }

    [TestMethod]
    public void Master_HasFivePlaceholdersElevenLayoutsAndThePlainColorMap()
    {
        XElement master = Load("slideMaster1.xml");

        Assert.AreEqual("PowerSharp", master.Element(s_p + "cSld")!.Attribute("name")!.Value);
        Assert.AreEqual("title body:1 dt:2 ftr:3 sldNum:4", Placeholders(master));
        Assert.HasCount(11, master.Element(s_p + "sldLayoutIdLst")!.Elements().ToArray());
        Assert.AreEqual("lt1 dk1 lt2 dk2", string.Join(' ', master.Element(s_p + "clrMap")!.Attributes().Take(4).Select(static a => a.Value)));
        AssertShapes(master);
    }

    [TestMethod]
    public void Presentation_HasTheSizes_AndNoPartRepeatsTheTextStyles()
    {
        XElement presentation = Load("presentation.xml");
        XElement slides = presentation.Element(s_p + "sldSz")!;
        XElement notes = presentation.Element(s_p + "notesSz")!;

        Assert.AreEqual("12192000 6858000", slides.Attribute("cx")!.Value + " " + slides.Attribute("cy")!.Value);
        Assert.AreEqual("6858000 9144000", notes.Attribute("cx")!.Value + " " + notes.Attribute("cy")!.Value);
        Assert.IsNull(presentation.Element(s_p + "defaultTextStyle"), "Resources/Defaults/TextStyles.xml is the only source.");
        Assert.IsNull(Load("slideMaster1.xml").Element(s_p + "txStyles"));
    }

    // Colors and typefaces come from the theme only, so that a change of the theme changes the whole design. The bullet character needs a font that has it.
    [TestMethod]
    public void EveryPart_TakesItsColorsAndFontsFromTheTheme()
    {
        foreach (string part in (string[])["presentation.xml", "slideMaster1.xml", .. Enumerable.Range(1, 11).Select(static n => string.Create(CultureInfo.InvariantCulture, $"slideLayout{n}.xml"))])
        {
            XElement root = Load(part);
            Assert.IsFalse(root.Descendants().Any(static e => e.Name.LocalName is "srgbClr" or "sysClr" or "prstClr" or "scrgbClr" or "hslClr"), part);
            foreach (XElement font in root.Descendants().Where(static e => e.Name.LocalName is "latin" or "ea" or "cs" or "sym"))
            {
                Assert.StartsWith("+m", font.Attribute("typeface")!.Value, part);
            }
        }
    }

    // Shape IDs are unique in a part, every shape lies on the slide, and what holds content starts at or inside the margins.
    private static void AssertShapes(XElement page)
    {
        string[] ids = [.. page.Descendants(s_p + "cNvPr").Select(static e => e.Attribute("id")!.Value)];
        Assert.HasCount(ids.Length, ids.Distinct().ToArray());
        foreach (XElement shape in page.Descendants(s_p + "sp"))
        {
            if (shape.Element(s_p + "spPr")!.Element(s_a + "xfrm") is not { } frame)
            {
                continue;
            }

            long x = Value(frame, "off", "x");
            long y = Value(frame, "off", "y");
            string name = shape.Descendants(s_p + "cNvPr").Single().Attribute("name")!.Value;
            Assert.IsGreaterThanOrEqualTo(Margin, x, name);
            Assert.IsGreaterThanOrEqualTo(0L, y, name);
            Assert.IsLessThanOrEqualTo(SlideWidth - Margin, x + Value(frame, "ext", "cx"), name);
            Assert.IsLessThanOrEqualTo(SlideHeight, y + Value(frame, "ext", "cy"), name);
        }
    }

    private static long Value(XElement frame, string element, string attribute)
    {
        return long.Parse(frame.Element(s_a + element)!.Attribute(attribute)!.Value, CultureInfo.InvariantCulture);
    }

    private static string Placeholders(XElement page)
    {
        return string.Join(' ', page.Descendants(s_p + "ph").Select(static ph => ((string?)ph.Attribute("type") ?? "obj") + (ph.Attribute("idx") is { } index ? ":" + index.Value : string.Empty)));
    }

    private static XElement Load(string part)
    {
        using Stream stream = DefaultTemplate.OpenResource(part);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader);
    }
}
