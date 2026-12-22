// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.Shapes.ShapeDeck;
using ShapeDefaults = PowerSharp.Themes.ShapeDefaults;

namespace PowerSharp.Tests.Themes;

/// <summary>Typed object defaults (T08.05.01, FR-THM-080, FR-THM-081).</summary>
[TestClass]
[Requirement("FR-THM-080")]
[Requirement("FR-THM-081")]
public sealed class ObjectDefaultsTests
{
    private const string A = FormatSchemeRoundTrip.A;

    private static readonly ColorSpec s_fill = ColorSpec.FromSrgb(0x11, 0x22, 0x33);

    private const string Transform = "<a:xfrm><a:off x=\"111\" y=\"222\"/><a:ext cx=\"333\" cy=\"444\"/></a:xfrm>";

    [TestMethod]
    [DataRow("spDef")]
    [DataRow("lnDef")]
    [DataRow("txDef")]
    public void EachDefault_KeepsItsTypedValues_ThroughWriteAndRead(string name)
    {
        var theme = new Theme();
        var defaults = new ShapeDefaults();
        defaults.Format.Fill = Fill.Solid(s_fill);
        defaults.BodyProperties.Anchor = TextAnchor.Bottom;
        defaults.ListStyle.GetOrCreateLevel(1).Alignment = TextAlignment.Center;
        defaults.Style = new ShapeStyleReference { Font = new FontReference(ThemeFontCollectionIndex.Minor, ColorSpec.FromSrgb(1, 2, 3)) };
        Set(theme.ObjectDefaults, name, defaults);

        Theme read = FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(theme));
        ShapeDefaults? actual = Get(read.ObjectDefaults, name);

        Assert.IsNotNull(actual);
        Assert.AreEqual(Fill.Solid(s_fill), actual.Format.Fill);
        Assert.AreEqual(TextAnchor.Bottom, actual.BodyProperties.Anchor);
        Assert.AreEqual(TextAlignment.Center, actual.ListStyle.GetLevel(1)!.Alignment);
        Assert.AreEqual(ThemeFontCollectionIndex.Minor, actual.Style!.Font.Collection);
    }

    [TestMethod]
    public void AnEditedDefault_KeepsItsTransform()
    {
        Theme theme = FormatSchemeRoundTrip.Read(FormatSchemeRoundTrip.Write(WithTransform()));
        theme.ObjectDefaults.Shape!.Format.Fill = Fill.Solid(s_fill);

        byte[] written = FormatSchemeRoundTrip.Write(theme);

        XElement properties = FormatSchemeRoundTrip.Entries(written, "spDef").Single(e => e.Name.LocalName == "spPr");
        Assert.AreEqual("111", properties.Element(XName.Get("xfrm", A))!.Element(XName.Get("off", A))!.Attribute("x")!.Value);
        Assert.AreEqual("112233", properties.Descendants(XName.Get("srgbClr", A)).Single().Attribute("val")!.Value);
    }

    [TestMethod]
    public void TheTransformOfADefault_IsIgnoredByANewShape()
    {
        var deck = new ShapeDeck();
        deck.Master.Theme.ObjectDefaults.Shape = WithTransform().ObjectDefaults.Shape!.Clone();

        _ = deck.Slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, Box(10, 20, 30, 40));
        XElement offset = NewShapeXml.WriteShapes(deck.Slide.Shapes).Single().Descendants(XName.Get("off", A)).Single();

        Assert.AreNotEqual("111", offset.Attribute("x")!.Value);
    }

    private static Theme WithTransform()
    {
        string xml = "<a:theme xmlns:a=\"" + A + "\" name=\"t\"><a:themeElements/><a:objectDefaults><a:spDef><a:spPr>" + Transform
            + "</a:spPr><a:bodyPr/><a:lstStyle/></a:spDef></a:objectDefaults></a:theme>";
        return FormatSchemeRoundTrip.Read(System.Text.Encoding.UTF8.GetBytes(xml));
    }

    private static void Set(ObjectDefaults defaults, string name, ShapeDefaults value)
    {
        switch (name)
        {
            case "spDef":
                defaults.Shape = value;
                break;
            case "lnDef":
                defaults.Line = value;
                break;
            default:
                defaults.Text = value;
                break;
        }
    }

    private static ShapeDefaults? Get(ObjectDefaults defaults, string name)
    {
        return name == "spDef" ? defaults.Shape : name == "lnDef" ? defaults.Line : defaults.Text;
    }
}
