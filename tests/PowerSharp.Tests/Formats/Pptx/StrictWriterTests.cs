// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the translation of a part into another conformance class (T21.07.02, FR-PPTX-075, FR-PPTX-183). The expected XML is written by hand from the schemas of ISO/IEC 29500-1 and -4.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StrictWriterTests
{
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";
    private const string P = "xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"";
    private const string A = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"";
    private const string R = "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";
    private const string C = "xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\"";
    private const string StrictP = "xmlns:p=\"http://purl.oclc.org/ooxml/presentationml/main\"";
    private const string StrictA = "xmlns:a=\"http://purl.oclc.org/ooxml/drawingml/main\"";
    private const string StrictR = "xmlns:r=\"http://purl.oclc.org/ooxml/officeDocument/relationships\"";
    private const string StrictC = "xmlns:c=\"http://purl.oclc.org/ooxml/drawingml/chart\"";

    [TestMethod]
    [Requirement("FR-PPTX-075")]
    [Requirement("FR-PPTX-183")]
    public void Strict_PresentationPart_HasTheStrictNamespacesAndTheConformanceAttribute()
    {
        const string Body = "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/>";
        string transitional = Head + "<p:presentation " + P + " " + R + " serverZoom=\"62500\">" + Body + "</p:presentation>";
        string strict = Head + "<p:presentation " + StrictP + " " + StrictR + " serverZoom=\"62.5%\" conformance=\"strict\">" + Body + "</p:presentation>";

        Assert.AreEqual(strict, Translate(transitional, OoxmlConformance.Strict));
        Assert.AreEqual(strict, Translate(strict, OoxmlConformance.Strict));
        Assert.AreEqual(transitional, Translate(strict, OoxmlConformance.Transitional));
    }

    [TestMethod]
    [Requirement("FR-PPTX-183")]
    public void Strict_SlideWithPreservedContent_IsTranslatedAsAWhole()
    {
        // The value in the extension is of a vocabulary that is the same in every class.
        string transitional = Head + "<p:sld " + A + " " + R + " " + P + "><!-- note --><p:sp><a:gs pos=\"33330\"><a:alpha val=\"-100000\"/></a:gs><a:off x=\"762000\" y=\"-1\"/><a:t xml:space=\"preserve\"> a &amp; b </a:t>"
            + "<a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"/>"
            + "<a:ext uri=\"{1}\"><x:y xmlns:x=\"urn:test\" val=\"50000\"><a:blip r:embed=\"rId3\"/></x:y></a:ext></p:sp></p:sld>";
        string strict = Head + "<p:sld " + StrictA + " " + StrictR + " " + StrictP + "><!-- note --><p:sp><a:gs pos=\"33.33%\"><a:alpha val=\"-100%\"/></a:gs><a:off x=\"762000\" y=\"-1\"/><a:t xml:space=\"preserve\"> a &amp; b </a:t>"
            + "<a:graphicData uri=\"http://purl.oclc.org/ooxml/drawingml/table\"/>"
            + "<a:ext uri=\"{1}\"><x:y xmlns:x=\"urn:test\" val=\"50000\"><a:blip r:embed=\"rId3\"/></x:y></a:ext></p:sp></p:sld>";

        Assert.AreEqual(strict, Translate(transitional, OoxmlConformance.Strict));
        Assert.AreEqual(transitional, Translate(strict, OoxmlConformance.Transitional));
    }

    [TestMethod]
    [Requirement("FR-PPTX-183")]
    public void Strict_ChartPercentages_CountWholePercent()
    {
        string transitional = Head + "<c:barChart " + C + "><c:gapWidth val=\"150\"/><c:overlap val=\"-25\"/><c:ptCount val=\"4\"/></c:barChart>";
        string strict = Head + "<c:barChart " + StrictC + "><c:gapWidth val=\"150%\"/><c:overlap val=\"-25%\"/><c:ptCount val=\"4\"/></c:barChart>";

        Assert.AreEqual(strict, Translate(transitional, OoxmlConformance.Strict));
        Assert.AreEqual(transitional, Translate(strict, OoxmlConformance.Transitional));
    }

    [TestMethod]
    [Requirement("FR-PPTX-183")]
    [DataRow("0", "0%")]
    [DataRow("1", "0%")]
    [DataRow("12549", "12.55%")]
    [DataRow("99900", "99.9%")]
    [DataRow(" 5000 ", "5%")]
    [DataRow("indefinite", "indefinite")]
    [DataRow("", "")]
    [DataRow("99999999999", "99999999999")]
    public void Strict_TimeOfAnAnimationValue_IsAPercentStringUnlessItIsNoInteger(string value, string expected)
    {
        Assert.AreEqual(Head + "<p:tav " + StrictP + " tm=\"" + expected + "\"/>", Translate(Head + "<p:tav " + P + " tm=\"" + value + "\"/>", OoxmlConformance.Strict));
    }

    // The Strict types differ in the decimals that they take: any number, two, or none (ISO/IEC 29500-1, ST_Percentage, ST_FixedPercentage, ST_TextBulletSizePercent).
    [TestMethod]
    [Requirement("FR-PPTX-183")]
    [DataRow("<a:lumMod val=\"12549\"/>", "<a:lumMod val=\"12.549%\"/>")]
    [DataRow("<a:gs pos=\"33333\"/>", "<a:gs pos=\"33.33%\"/>")]
    [DataRow("<a:gs pos=\"12545\"/>", "<a:gs pos=\"12.55%\"/>")]
    [DataRow("<a:gs pos=\"99999\"/>", "<a:gs pos=\"100%\"/>")]
    [DataRow("<a:hsl sat=\"-12549\" lum=\"4\"/>", "<a:hsl sat=\"-12.55%\" lum=\"0%\"/>")]
    [DataRow("<a:hslClr hue=\"0\" sat=\"12549\" lum=\"4\"/>", "<a:hslClr hue=\"0\" sat=\"12.549%\" lum=\"0.004%\"/>")]
    [DataRow("<a:buSzPct val=\"80500\"/>", "<a:buSzPct val=\"81%\"/>")]
    [DataRow("<a:alpha val=\"100005\"/>", "<a:alpha val=\"100.005%\"/>")]
    public void Strict_Percentages_HaveTheDecimalsOfTheirType(string transitional, string strict)
    {
        Assert.AreEqual(Head + Declare(strict, StrictA), Translate(Head + Declare(transitional, A), OoxmlConformance.Strict));
    }

    // Office Math has its attributes in its own namespace, and the chart style takes the run properties of DrawingML in an element of its own.
    [TestMethod]
    [Requirement("FR-PPTX-183")]
    [DataRow("xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"", "<m:degHide m:val=\"on\"/>", "xmlns:m=\"http://purl.oclc.org/ooxml/officeDocument/math\"", "<m:degHide m:val=\"1\"/>")]
    [DataRow("xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\"", "<cs:defRPr sz=\"1862\" baseline=\"0\"/>", "xmlns:cs=\"http://schemas.microsoft.com/office/drawing/2012/chartStyle\"", "<cs:defRPr sz=\"1862\" baseline=\"0%\"/>")]
    [DataRow("xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"", "<a14:sharpenSoften amount=\"-25000\"/>", "xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"", "<a14:sharpenSoften amount=\"-25%\"/>")]
    public void Strict_ValuesOutsideTheMainVocabularies_AreTranslated(string transitionalName, string transitional, string strictName, string strict)
    {
        Assert.AreEqual(Head + Declare(strict, strictName), Translate(Head + Declare(transitional, transitionalName), OoxmlConformance.Strict));
    }

    [TestMethod]
    [Requirement("FR-PPTX-185")]
    public void FirstEdition_PercentagesAndLengths_AreIntegers()
    {
        string source = Head + "<p:sld " + StrictP + " " + StrictA + "><a:off x=\"1in\" y=\"-12.5pt\"/><a:pt x=\"wd2\" y=\"1cm\"/><a:rPr spc=\"1.5pt\" baseline=\"30%\"/></p:sld>";
        string expected = Head + "<p:sld " + P + " " + A + "><a:off x=\"914400\" y=\"-158750\"/><a:pt x=\"wd2\" y=\"360000\"/><a:rPr spc=\"150\" baseline=\"30000\"/></p:sld>";

        Assert.AreEqual(expected, Translate(source, OoxmlConformance.Ecma376First));
        Assert.Contains("x=\"1in\"", Translate(source, OoxmlConformance.Transitional));
    }

    [TestMethod]
    public void IsTranslated_OnlyTheOfficeVocabularies()
    {
        Assert.IsTrue(ConformanceTranslator.IsTranslated("application/vnd.openxmlformats-officedocument.presentationml.slide+xml"));
        Assert.IsTrue(ConformanceTranslator.IsTranslated("application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml"));
        foreach (string other in new[] { "application/xml", "application/vnd.openxmlformats-package.core-properties+xml", "image/svg+xml", "application/inkml+xml", "application/vnd.openxmlformats-officedocument.vmlDrawing", "image/png" })
        {
            Assert.IsFalse(ConformanceTranslator.IsTranslated(other), other);
        }
    }

    private static string Declare(string element, string declaration)
    {
        return element.Insert(element.IndexOf(' ', StringComparison.Ordinal), " " + declaration);
    }

    internal static string Translate(string xml, OoxmlConformance target, List<string>? dropped = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var output = new MemoryStream();
        new ConformanceTranslator(scope, target, (_, construct) => (dropped ?? throw new AssertFailedException("Dropped " + construct)).Add(construct))
            .Translate(new MemoryStream(Encoding.UTF8.GetBytes(xml)), output, "/ppt/x.xml");

        // The framework writer puts a space in front of the end of an empty element.
        return Encoding.UTF8.GetString(output.ToArray()).Replace(" />", "/>", StringComparison.Ordinal);
    }
}
