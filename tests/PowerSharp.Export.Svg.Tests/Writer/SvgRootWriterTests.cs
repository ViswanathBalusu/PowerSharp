// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the root element (T29.01.02, FR-SVG-010, FR-SVG-011, FR-SVG-012): the namespaces and version of each profile, the size in each of
/// the nine units, the point-based <c>viewBox</c>, the language and the responsive form.
/// </summary>
/// <remarks>
/// The expected sizes are worked out by hand from the conversion table of FR-SVG-011 for a page of 960 by 540 points (13 1/3 by 7.5 inches):
/// 960/72 = 13.3333 in, 960 x 2.54/72 = 33.8667 cm, 960 x 25.4/72 = 338.6667 mm, 960/12 = 80 pc, 960 x 96/72 = 1280 px, 960/12 = 80 em and
/// 960/6 = 160 ex; 540 gives 7.5, 19.05, 190.5, 45, 720, 45 and 90.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgRootWriterTests
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    private const string Svg11Prefix = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" version=\"1.1\" ";

    private const string Svg2Prefix = "<svg xmlns=\"http://www.w3.org/2000/svg\" ";

    private static string Root(
        SvgProfile profile,
        SvgSizing sizing,
        double width = 960d,
        double height = 540d,
        bool responsive = false,
        string? language = null,
        int decimals = 3)
    {
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false, decimals))
        {
            _ = SvgRootWriter.Start(writer, profile, sizing, width, height, responsive, language);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    public static IEnumerable<object[]> UnitCases()
    {
        // Unit, width, height as written, for 960 x 540 points at 96 pixels per inch and 12 points per em.
        yield return [SvgUnit.Inch, "13.333in", "7.5in"];
        yield return [SvgUnit.Centimeter, "33.867cm", "19.05cm"];
        yield return [SvgUnit.Millimeter, "338.667mm", "190.5mm"];
        yield return [SvgUnit.Point, "960pt", "540pt"];
        yield return [SvgUnit.Pica, "80pc", "45pc"];
        yield return [SvgUnit.Em, "80em", "45em"];
        yield return [SvgUnit.Ex, "160ex", "90ex"];
        yield return [SvgUnit.Pixel, "1280px", "720px"];
        yield return [SvgUnit.Percent, "100%", "100%"];
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    [Requirement("FR-SVG-011")]
    [DynamicData(nameof(UnitCases))]
    public void Svg11Root_WritesNamespacesVersionSizeAndPointViewBox_ForEveryUnit(SvgUnit unit, string width, string height)
    {
        string svg = Root(SvgProfile.Svg11, new SvgSizing(unit));

        Assert.AreEqual($"{Svg11Prefix}width=\"{width}\" height=\"{height}\" viewBox=\"0 0 960 540\" />", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    [Requirement("FR-SVG-011")]
    [DynamicData(nameof(UnitCases))]
    public void Svg2Root_WritesNoXlinkNamespaceAndNoVersion_ForEveryUnit(SvgUnit unit, string width, string height)
    {
        string svg = Root(SvgProfile.Svg2, new SvgSizing(unit));

        Assert.AreEqual($"{Svg2Prefix}width=\"{width}\" height=\"{height}\" viewBox=\"0 0 960 540\" />", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    public void NineUnits_AreCovered()
    {
        Assert.HasCount(9, Enum.GetValues<SvgUnit>());
        CollectionAssert.AreEquivalent(Enum.GetValues<SvgUnit>(), UnitCases().Select(static c => (SvgUnit)c[0]).ToArray());
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    public void Pixels_UseThePixelsPerInch_AndEmsAndExesUseTheEmSize()
    {
        // 960 pt x 144/72 = 1920 px, 540 pt x 144/72 = 1080 px; 960/16 = 60 em, 540/16 = 33.75 em; 960/8 = 120 ex, 540/8 = 67.5 ex.
        Assert.Contains("width=\"1920px\" height=\"1080px\"", Root(SvgProfile.Svg11, new SvgSizing(SvgUnit.Pixel, PixelsPerInch: 144f)));
        Assert.Contains("width=\"60em\" height=\"33.75em\"", Root(SvgProfile.Svg11, new SvgSizing(SvgUnit.Em, EmSizePoints: 16f)));
        Assert.Contains("width=\"120ex\" height=\"67.5ex\"", Root(SvgProfile.Svg11, new SvgSizing(SvgUnit.Ex, EmSizePoints: 16f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    public void TheViewBox_IsInPoints_WhateverTheUnit()
    {
        foreach (SvgUnit unit in Enum.GetValues<SvgUnit>())
        {
            Assert.Contains("viewBox=\"0 0 960 540\"", Root(SvgProfile.Svg11, new SvgSizing(unit)), unit.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    [Requirement("FR-SVG-018")]
    public void Sizes_UseTheCoordinateDecimalsOfTheWriter()
    {
        // 720.125 pt = 10.0017361 in, 405.5 pt = 5.6319444 in.
        var inches = new SvgSizing(SvgUnit.Inch);
        Assert.Contains("width=\"10.002in\" height=\"5.632in\" viewBox=\"0 0 720.125 405.5\"", Root(SvgProfile.Svg11, inches, 720.125, 405.5, decimals: 3));
        Assert.Contains("width=\"10.0017in\" height=\"5.6319in\" viewBox=\"0 0 720.125 405.5\"", Root(SvgProfile.Svg11, inches, 720.125, 405.5, decimals: 4));
        Assert.Contains("width=\"10in\" height=\"6in\" viewBox=\"0 0 720 406\"", Root(SvgProfile.Svg11, inches, 720.125, 405.5, decimals: 0), "A tie rounds away from zero: 405.5 is 406.");
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    public void FromPoints_ConvertsEveryUnitByTheTable()
    {
        // 72 pt is one inch: 1 in, 2.54 cm, 25.4 mm, 72 pt, 6 pc, 96 px, 6 em, 12 ex.
        Assert.AreEqual(1d, new SvgSizing(SvgUnit.Inch).FromPoints(72d), 1e-12);
        Assert.AreEqual(2.54d, new SvgSizing(SvgUnit.Centimeter).FromPoints(72d), 1e-12);
        Assert.AreEqual(25.4d, new SvgSizing(SvgUnit.Millimeter).FromPoints(72d), 1e-12);
        Assert.AreEqual(72d, new SvgSizing(SvgUnit.Point).FromPoints(72d), 1e-12);
        Assert.AreEqual(6d, new SvgSizing(SvgUnit.Pica).FromPoints(72d), 1e-12);
        Assert.AreEqual(96d, new SvgSizing(SvgUnit.Pixel).FromPoints(72d), 1e-12);
        Assert.AreEqual(6d, new SvgSizing(SvgUnit.Em).FromPoints(72d), 1e-12);
        Assert.AreEqual(12d, new SvgSizing(SvgUnit.Ex).FromPoints(72d), 1e-12);
        Assert.AreEqual(100d, new SvgSizing(SvgUnit.Percent).FromPoints(72d), 1e-12);
        Assert.AreEqual(100d, new SvgSizing(SvgUnit.Percent).FromPoints(1234d), 1e-12);
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    public void TheSizingDefaults_ArePixelsAtNinetySixPerInchAndTwelvePointsPerEm()
    {
        var sizing = new SvgSizing();

        Assert.AreEqual(SvgUnit.Pixel, sizing.Unit);
        Assert.AreEqual(12f, sizing.EmSizePoints);
        Assert.AreEqual(96f, sizing.PixelsPerInch);
        Assert.AreEqual(sizing, new SvgSizing(SvgUnit.Pixel, 12f, 96f));
    }

    // ------------------------------------------------------------------ language

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void Language_IsXmlLangForSvg11_AndLangForSvg2_AfterTheOtherAttributes()
    {
        Assert.AreEqual(
            $"{Svg11Prefix}width=\"1280px\" height=\"720px\" viewBox=\"0 0 960 540\" xml:lang=\"de-DE\" />",
            Root(SvgProfile.Svg11, new SvgSizing(), language: "de-DE"));
        Assert.AreEqual(
            $"{Svg2Prefix}width=\"1280px\" height=\"720px\" viewBox=\"0 0 960 540\" lang=\"de-DE\" />",
            Root(SvgProfile.Svg2, new SvgSizing(), language: "de-DE"));
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void NoLanguage_WritesNoLanguageAttribute()
    {
        Assert.DoesNotContain("lang", Root(SvgProfile.Svg11, new SvgSizing(), language: null));
        Assert.DoesNotContain("lang", Root(SvgProfile.Svg2, new SvgSizing(), language: string.Empty));
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void Language_IsEscapedLikeAnyAttribute()
    {
        string svg = Root(SvgProfile.Svg11, new SvgSizing(), language: "a\"b<c");

        Assert.AreEqual("a\"b<c", (string?)XDocument.Parse(svg).Root!.Attribute(XNamespace.Xml + "lang"));
    }

    // ------------------------------------------------------------------ responsive

    [TestMethod]
    [Requirement("FR-SVG-012")]
    public void Responsive_WritesFullSizeAndTheAspectRatio_WhateverTheUnit()
    {
        foreach (SvgUnit unit in Enum.GetValues<SvgUnit>())
        {
            Assert.AreEqual(
                $"{Svg11Prefix}width=\"100%\" height=\"100%\" viewBox=\"0 0 960 540\" preserveAspectRatio=\"xMidYMid meet\" />",
                Root(SvgProfile.Svg11, new SvgSizing(unit), responsive: true),
                unit.ToString());
        }

        Assert.AreEqual(
            $"{Svg2Prefix}width=\"100%\" height=\"100%\" viewBox=\"0 0 960 540\" preserveAspectRatio=\"xMidYMid meet\" lang=\"en\" />",
            Root(SvgProfile.Svg2, new SvgSizing(SvgUnit.Inch), responsive: true, language: "en"));
    }

    [TestMethod]
    [Requirement("FR-SVG-012")]
    public void NotResponsive_WritesNoAspectRatio()
    {
        Assert.DoesNotContain("preserveAspectRatio", Root(SvgProfile.Svg11, new SvgSizing()));
    }

    // ------------------------------------------------------------------ well-formedness, determinism, misuse

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void Output_IsWellFormed_WithTheSvgNamespace_AndTheXlinkPrefixOnlyForSvg11()
    {
        XElement svg11 = XDocument.Parse(Root(SvgProfile.Svg11, new SvgSizing(), language: "en")).Root!;
        XElement svg2 = XDocument.Parse(Root(SvgProfile.Svg2, new SvgSizing(), language: "en")).Root!;

        Assert.AreEqual(XName.Get("svg", SvgNamespace), svg11.Name);
        Assert.AreEqual(XName.Get("svg", SvgNamespace), svg2.Name);
        Assert.AreEqual("1.1", (string?)svg11.Attribute("version"));
        Assert.IsNull(svg2.Attribute("version"));
        Assert.AreEqual(XlinkNamespace, svg11.GetNamespaceOfPrefix("xlink")?.NamespaceName);
        Assert.IsNull(svg2.GetNamespaceOfPrefix("xlink"));
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoWrites_AreIdentical()
    {
        var sizing = new SvgSizing(SvgUnit.Centimeter);

        Assert.AreEqual(Root(SvgProfile.Svg11, sizing, language: "fr"), Root(SvgProfile.Svg11, sizing, language: "fr"));
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void RootStart_LeavesTheRootOpenForContent()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);

        SvgXmlWriter returned = SvgRootWriter.Start(writer, SvgProfile.Svg2, new SvgSizing(SvgUnit.Point), 100d, 50d);
        _ = returned.Attribute("class", "page").StartElement("rect").EndElement().EndElement();
        writer.Finish();

        Assert.AreSame(writer, returned);
        Assert.AreEqual($"{Svg2Prefix}width=\"100pt\" height=\"50pt\" viewBox=\"0 0 100 50\" class=\"page\"><rect /></svg>", text.ToString());
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void BadSizes_AreRefused_AndWriteNothing()
    {
        foreach (double bad in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
        {
            using var text = new StringWriter();
            using var writer = new SvgXmlWriter(text, writeDeclaration: false);

            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing(), bad, 540d));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing(), 960d, bad));
            Assert.AreEqual(0, writer.Depth);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-011")]
    public void SizingWithoutAUsableParameter_IsRefusedBeforeAnythingIsWritten()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing(SvgUnit.Pixel, PixelsPerInch: 0f), 960d, 540d));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing(SvgUnit.Em, EmSizePoints: float.NaN), 960d, 540d));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing(SvgUnit.Ex, EmSizePoints: -1f), 960d, 540d));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing((SvgUnit)99), 960d, 540d));
        Assert.AreEqual(0, writer.Depth);
        Assert.AreEqual(string.Empty, text.ToString());

        // The parameter of a unit that is not used does not matter.
        Assert.IsNotEmpty(Root(SvgProfile.Svg11, new SvgSizing(SvgUnit.Point, EmSizePoints: 0f, PixelsPerInch: 0f)));
    }

    [TestMethod]
    [Requirement("FR-SVG-010")]
    public void Misuse_IsRefused()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgRootWriter.Start(null!, SvgProfile.Svg11, new SvgSizing(), 1d, 1d));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, null!, 1d, 1d));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgRootWriter.Start(writer, (SvgProfile)7, new SvgSizing(), 1d, 1d));

        _ = writer.StartElement("svg");
        _ = Assert.ThrowsExactly<ArgumentException>(() => SvgRootWriter.Start(writer, SvgProfile.Svg11, new SvgSizing(), 1d, 1d));
    }
}
