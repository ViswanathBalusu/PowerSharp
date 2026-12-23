// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests of the transform writer (<see cref="DrawingColorWriter"/>, T04.08.02, SR-CORE-009, SR-CORE-020 to SR-CORE-026). The expected XML is written out by hand from the simple
/// types of ECMA-376 Part 1 section 20.1.2.3 and spec 04 section 5.2: percentages in 1/100,000 units (1 percent is 1,000, a percent string in Strict) and angles in 1/60,000
/// degree (1 degree is 60,000), with the ranges of <c>ST_PositiveFixedPercentage</c> (0 to 100,000), <c>ST_FixedPercentage</c> (-100,000 to 100,000),
/// <c>ST_PositivePercentage</c> (0 or more) and <c>ST_PositiveFixedAngle</c> (0 up to 21,600,000), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-009")]
[Requirement("SR-CORE-020")]
[Requirement("SR-CORE-021")]
[Requirement("SR-CORE-022")]
[Requirement("SR-CORE-023")]
[Requirement("SR-CORE-024")]
[Requirement("SR-CORE-026")]
public sealed class TransformWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private static readonly string[] s_cultures = ["tr-TR", "ar-SA", "fa-IR", "de-DE", "hi-IN"];

    // All 28 transform elements with a valid value each: the element name, the value in the units of its type, and the text of the attribute in Transitional and in Strict.
    private static readonly (ColorTransformKind Kind, string Name, int Value, string Transitional, string Strict)[] s_all =
    [
        (ColorTransformKind.Tint, "tint", 10_000, "10000", "10%"),
        (ColorTransformKind.Shade, "shade", 20_000, "20000", "20%"),
        (ColorTransformKind.Complement, "comp", 0, "", ""),
        (ColorTransformKind.Inverse, "inv", 0, "", ""),
        (ColorTransformKind.Gray, "gray", 0, "", ""),
        (ColorTransformKind.Alpha, "alpha", 30_000, "30000", "30%"),
        (ColorTransformKind.AlphaOffset, "alphaOff", -40_000, "-40000", "-40%"),
        (ColorTransformKind.AlphaModulation, "alphaMod", 50_000, "50000", "50%"),
        (ColorTransformKind.Hue, "hue", 6_000_000, "6000000", "6000000"),
        (ColorTransformKind.HueOffset, "hueOff", -1_200_000, "-1200000", "-1200000"),
        (ColorTransformKind.HueModulation, "hueMod", 150_000, "150000", "150%"),
        (ColorTransformKind.Saturation, "sat", 12_000, "12000", "12%"),
        (ColorTransformKind.SaturationOffset, "satOff", -13_000, "-13000", "-13%"),
        (ColorTransformKind.SaturationModulation, "satMod", 140_000, "140000", "140%"),
        (ColorTransformKind.Luminance, "lum", 15_000, "15000", "15%"),
        (ColorTransformKind.LuminanceOffset, "lumOff", -16_000, "-16000", "-16%"),
        (ColorTransformKind.LuminanceModulation, "lumMod", 170_000, "170000", "170%"),
        (ColorTransformKind.Red, "red", 18_000, "18000", "18%"),
        (ColorTransformKind.RedOffset, "redOff", -19_000, "-19000", "-19%"),
        (ColorTransformKind.RedModulation, "redMod", 200_000, "200000", "200%"),
        (ColorTransformKind.Green, "green", 21_000, "21000", "21%"),
        (ColorTransformKind.GreenOffset, "greenOff", -22_000, "-22000", "-22%"),
        (ColorTransformKind.GreenModulation, "greenMod", 230_000, "230000", "230%"),
        (ColorTransformKind.Blue, "blue", 24_000, "24000", "24%"),
        (ColorTransformKind.BlueOffset, "blueOff", -25_000, "-25000", "-25%"),
        (ColorTransformKind.BlueModulation, "blueMod", 260_000, "260000", "260%"),
        (ColorTransformKind.Gamma, "gamma", 0, "", ""),
        (ColorTransformKind.InverseGamma, "invGamma", 0, "", ""),
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // Writes <a:root><a:solidFill>COLOR</a:solidFill></a:root> for the color srgbClr 000000 with the given transforms and returns the whole text.
    private static string WritePart(
        IEnumerable<ColorTransform> transforms,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        RecordingDiagnosticsSink? sink = null,
        string prefix = "a")
    {
        return WritePart(ColorSpec.FromHex("000000").WithTransforms(transforms), conformance, sink, prefix);
    }

    private static string WritePart(
        ColorSpec spec,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        RecordingDiagnosticsSink? sink = null,
        string prefix = "a")
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            writer.StartRoot("root", new NamespaceOrder(prefix, Namespace(conformance)));
            writer.StartElement(prefix, "solidFill");
            DrawingColorWriter.WriteChoice(writer, spec, prefix);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string Namespace(OoxmlConformance conformance)
    {
        return conformance == OoxmlConformance.Strict ? AStrict : A;
    }

    // The part that WritePart writes for srgbClr 000000 with the given transform XML inside.
    private static string Part(string transforms, OoxmlConformance conformance = OoxmlConformance.Transitional, string prefix = "a")
    {
        string color = transforms.Length == 0 ? "<" + prefix + ":srgbClr val=\"000000\" />" : "<" + prefix + ":srgbClr val=\"000000\">" + transforms + "</" + prefix + ":srgbClr>";
        return Declaration
            + "<" + prefix + ":root xmlns:" + prefix + "=\"" + Namespace(conformance) + "\"><" + prefix + ":solidFill>"
            + color
            + "</" + prefix + ":solidFill></" + prefix + ":root>";
    }

    private static string Element(string name, string value)
    {
        return value.Length == 0 ? "<a:" + name + " />" : "<a:" + name + " val=\"" + value + "\" />";
    }

    private static ColorSpec ReadChoice(string choice, ConformanceClass conformance)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope, conformance: conformance);
        string ns = conformance == ConformanceClass.Strict ? AStrict : A;
        string xml = "<a:root xmlns:a=\"" + ns + "\"><a:solidFill>" + choice + "</a:solidFill></a:root>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        _ = reader.Read();
        do
        {
            _ = reader.Read();
        }
        while (reader.NodeType != XmlNodeType.Element);

        ColorSpec? spec = DrawingColorReader.ReadChoice(reader, new PptxValueReader(context, reader));
        Assert.IsNotNull(spec);
        return spec;
    }

    // ---- all 28 elements --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void AllTwentyEightElements_AreWrittenInOrder_InTransitional()
    {
        Assert.AreEqual(28, s_all.Length);
        ColorTransform[] transforms = [.. s_all.Select(t => new ColorTransform(t.Kind, t.Value))];
        string expected = string.Concat(s_all.Select(t => Element(t.Name, t.Transitional)));

        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(Part(expected), WritePart(transforms, OoxmlConformance.Transitional, sink));
        sink.AssertNone();
    }

    [TestMethod]
    public void AllTwentyEightElements_UsePercentStringsInStrict_AndIntegersForAngles()
    {
        ColorTransform[] transforms = [.. s_all.Select(t => new ColorTransform(t.Kind, t.Value))];
        string expected = string.Concat(s_all.Select(t => Element(t.Name, t.Strict)));

        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(Part(expected, OoxmlConformance.Strict), WritePart(transforms, OoxmlConformance.Strict, sink));
        sink.AssertNone();
    }

    [TestMethod]
    public void AllTwentyEightElements_UseIntegersInTheFirstEdition()
    {
        ColorTransform[] transforms = [.. s_all.Select(t => new ColorTransform(t.Kind, t.Value))];
        string expected = string.Concat(s_all.Select(t => Element(t.Name, t.Transitional)));

        // The first edition of ECMA-376 knows only the integer form, which is the Transitional namespace and text.
        Assert.AreEqual(Part(expected), WritePart(transforms, OoxmlConformance.Ecma376First));
    }

    [TestMethod]
    public void Transforms_KeepTheirOrder_AndTheirRepeats()
    {
        // lumMod then lumOff is not lumOff then lumMod, and a repeat is a second step: nothing is sorted or merged.
        ColorTransform[] transforms =
        [
            new(ColorTransformKind.LuminanceOffset, 25_000),
            new(ColorTransformKind.LuminanceModulation, 75_000),
            new(ColorTransformKind.LuminanceOffset, 25_000),
            new(ColorTransformKind.Alpha, 50_000),
            new(ColorTransformKind.Complement, 0),
            new(ColorTransformKind.LuminanceModulation, 75_000),
        ];
        string expected = "<a:lumOff val=\"25000\" /><a:lumMod val=\"75000\" /><a:lumOff val=\"25000\" /><a:alpha val=\"50000\" /><a:comp /><a:lumMod val=\"75000\" />";
        Assert.AreEqual(Part(expected), WritePart(transforms));
    }

    [TestMethod]
    public void NoTransforms_LeaveTheColorElementEmpty()
    {
        Assert.AreEqual(Part(string.Empty), WritePart(Array.Empty<ColorTransform>()));
    }

    [TestMethod]
    public void TransformsFollowTheColorModel_OfEveryKind()
    {
        // The transforms are children of whichever color element it is.
        ColorTransform[] transforms = [new(ColorTransformKind.Alpha, 40_000), new(ColorTransformKind.Shade, 60_000)];
        string children = "<a:alpha val=\"40000\" /><a:shade val=\"60000\" />";
        ColorSpec[] specs =
        [
            ColorSpec.FromScRgb(Ratio.One, Ratio.Zero, Ratio.Zero),
            ColorSpec.FromHsl(new Angle(0), Ratio.One, new Ratio(50_000)),
            ColorSpec.FromSystem(SystemColor.WindowText),
            ColorSpec.FromScheme(SchemeColor.Accent1),
            ColorSpec.FromPreset(PresetColor.Red),
        ];
        string[] starts =
        [
            "<a:scrgbClr r=\"100000\" g=\"0\" b=\"0\">",
            "<a:hslClr hue=\"0\" sat=\"100000\" lum=\"50000\">",
            "<a:sysClr val=\"windowText\" lastClr=\"000000\">",
            "<a:schemeClr val=\"accent1\">",
            "<a:prstClr val=\"red\">",
        ];
        string[] ends = ["</a:scrgbClr>", "</a:hslClr>", "</a:sysClr>", "</a:schemeClr>", "</a:prstClr>"];

        for (int i = 0; i < specs.Length; i++)
        {
            string text = WritePart(specs[i].WithTransforms(transforms));
            string expected = Declaration
                + "<a:root xmlns:a=\"" + A + "\"><a:solidFill>" + starts[i] + children + ends[i] + "</a:solidFill></a:root>";
            Assert.AreEqual(expected, text, specs[i].Kind.ToString());
        }
    }

    [TestMethod]
    public void Prefix_IsTheOneTheCallerGives()
    {
        ColorTransform[] transforms = [new(ColorTransformKind.LuminanceModulation, 75_000), new(ColorTransformKind.Gray, 0)];
        Assert.AreEqual(
            Part("<d:lumMod val=\"75000\" /><d:gray />", OoxmlConformance.Transitional, "d"),
            WritePart(transforms, OoxmlConformance.Transitional, null, "d"));
    }

    // ---- values without an attribute --------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(ColorTransformKind.Complement, "comp")]
    [DataRow(ColorTransformKind.Inverse, "inv")]
    [DataRow(ColorTransformKind.Gray, "gray")]
    [DataRow(ColorTransformKind.Gamma, "gamma")]
    [DataRow(ColorTransformKind.InverseGamma, "invGamma")]
    public void ValuelessTransforms_AreWrittenWithoutAttributes_WhateverValueTheyHold(ColorTransformKind kind, string name)
    {
        // The constructor stores any value; an element that has no val cannot say it, and the writer reports nothing for it.
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(Part("<a:" + name + " />"), WritePart([new ColorTransform(kind, 7)], OoxmlConformance.Transitional, sink));
        sink.AssertNone();
    }

    [TestMethod]
    public void ATransformOfAKindThatIsNotDefined_HasNoElementAndIsLeftOut()
    {
        ColorTransform[] transforms =
        [
            new(ColorTransformKind.Alpha, 50_000),
            new((ColorTransformKind)99, 5),
            new(ColorTransformKind.Shade, 10_000),
        ];
        Assert.AreEqual(Part("<a:alpha val=\"50000\" /><a:shade val=\"10000\" />"), WritePart(transforms));
    }

    // ---- clamping ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(ColorTransformKind.Tint, "tint", 100_001, "100000")]
    [DataRow(ColorTransformKind.Tint, "tint", -1, "0")]
    [DataRow(ColorTransformKind.Shade, "shade", int.MaxValue, "100000")]
    [DataRow(ColorTransformKind.Shade, "shade", int.MinValue, "0")]
    [DataRow(ColorTransformKind.Alpha, "alpha", 150_000, "100000")]
    [DataRow(ColorTransformKind.Alpha, "alpha", -50_000, "0")]
    [DataRow(ColorTransformKind.AlphaOffset, "alphaOff", 100_001, "100000")]
    [DataRow(ColorTransformKind.AlphaOffset, "alphaOff", -150_000, "-100000")]
    [DataRow(ColorTransformKind.AlphaModulation, "alphaMod", -1, "0")]
    [DataRow(ColorTransformKind.HueModulation, "hueMod", int.MinValue, "0")]
    public void PercentagesOutsideTheirRange_AreClampedToTheNearestBound_AndReported(ColorTransformKind kind, string name, int stored, string written)
    {
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(Part(Element(name, written)), WritePart([new ColorTransform(kind, stored)], OoxmlConformance.Transitional, sink));

        sink.AssertCount("PS0420", 1);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual(DiagnosticSeverity.Warning, sink.Diagnostics[0].Severity);
        Assert.AreEqual(SlidePart, sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual("a:root/a:solidFill/a:srgbClr/a:" + name + "/@val", sink.Diagnostics[0].Location?.XmlPath);
    }

    [TestMethod]
    public void AStoredAlphaOf150Percent_IsWrittenAs100Percent_InEveryClass()
    {
        ColorTransform[] transforms = [new(ColorTransformKind.Alpha, 150_000)];
        foreach ((OoxmlConformance conformance, string text) in new[]
        {
            (OoxmlConformance.Transitional, "100000"),
            (OoxmlConformance.Ecma376First, "100000"),
            (OoxmlConformance.Strict, "100%"),
        })
        {
            var sink = new RecordingDiagnosticsSink();
            OoxmlConformance expectedNamespace = conformance == OoxmlConformance.Strict ? OoxmlConformance.Strict : OoxmlConformance.Transitional;
            Assert.AreEqual(Part(Element("alpha", text), expectedNamespace), WritePart(transforms, conformance, sink), conformance.ToString());
            sink.AssertCount("PS0420", 1);
        }
    }

    [TestMethod]
    [DataRow(ColorTransformKind.AlphaOffset, "alphaOff", -100_000, "-100000")]
    [DataRow(ColorTransformKind.AlphaOffset, "alphaOff", 100_000, "100000")]
    [DataRow(ColorTransformKind.Alpha, "alpha", 0, "0")]
    [DataRow(ColorTransformKind.Alpha, "alpha", 100_000, "100000")]
    [DataRow(ColorTransformKind.AlphaModulation, "alphaMod", 2_000_000, "2000000")]
    [DataRow(ColorTransformKind.AlphaModulation, "alphaMod", int.MaxValue, "2147483647")]
    [DataRow(ColorTransformKind.Luminance, "lum", int.MinValue, "-2147483648")]
    [DataRow(ColorTransformKind.SaturationModulation, "satMod", int.MaxValue, "2147483647")]
    [DataRow(ColorTransformKind.RedOffset, "redOff", -500_000, "-500000")]
    [DataRow(ColorTransformKind.BlueModulation, "blueMod", -300_000, "-300000")]
    public void ValuesAtTheBoundsAndPercentagesWithoutARange_AreWrittenAsStored_WithoutAReport(ColorTransformKind kind, string name, int stored, string written)
    {
        // ST_Percentage is any Int32, so sat, lum, red, green and blue (and their offsets and modulations) are never clamped.
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(Part(Element(name, written)), WritePart([new ColorTransform(kind, stored)], OoxmlConformance.Transitional, sink));
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow(21_600_000, "0")]
    [DataRow(21_600_001, "1")]
    [DataRow(-60_000, "21540000")]
    [DataRow(43_200_000, "0")]
    public void HueOutsideZeroToThreeHundredSixtyDegrees_IsNormalized_AndReported(int stored, string written)
    {
        // ST_PositiveFixedAngle is periodic: the codec normalizes modulo 21,600,000 (spec 04 section 6.4), which keeps the direction of the hue.
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(Part(Element("hue", written)), WritePart([new ColorTransform(ColorTransformKind.Hue, stored)], OoxmlConformance.Transitional, sink));
        sink.AssertCount("PS0420", 1);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(21_599_999)]
    public void HueInRange_IsWrittenAsStored(int stored)
    {
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(
            Part(Element("hue", stored.ToString(CultureInfo.InvariantCulture))),
            WritePart([new ColorTransform(ColorTransformKind.Hue, stored)], OoxmlConformance.Transitional, sink));
        sink.AssertNone();
    }

    [TestMethod]
    [DataRow(int.MinValue)]
    [DataRow(-21_600_000)]
    [DataRow(43_200_000)]
    [DataRow(int.MaxValue)]
    public void HueOffset_IsAnyAngle_AndIsNeverChanged(int stored)
    {
        var sink = new RecordingDiagnosticsSink();
        Assert.AreEqual(
            Part(Element("hueOff", stored.ToString(CultureInfo.InvariantCulture))),
            WritePart([new ColorTransform(ColorTransformKind.HueOffset, stored)], OoxmlConformance.Transitional, sink));
        sink.AssertNone();
    }

    [TestMethod]
    public void ClampedValues_AreReportedOncePerPartAndElement()
    {
        // Three a:alpha out of range in one part are one diagnostic; the first names the location. A different element is a second one.
        var sink = new RecordingDiagnosticsSink();
        ColorTransform[] transforms =
        [
            new(ColorTransformKind.Alpha, 150_000),
            new(ColorTransformKind.Alpha, 200_000),
            new(ColorTransformKind.AlphaModulation, -1),
            new(ColorTransformKind.Alpha, -10),
            new(ColorTransformKind.AlphaModulation, -2),
        ];
        string expected = "<a:alpha val=\"100000\" /><a:alpha val=\"100000\" /><a:alphaMod val=\"0\" /><a:alpha val=\"0\" /><a:alphaMod val=\"0\" />";
        Assert.AreEqual(Part(expected), WritePart(transforms, OoxmlConformance.Transitional, sink));

        Assert.AreEqual(2, sink.Count);
        sink.AssertCount("PS0420", 2);
        Assert.AreEqual("a:root/a:solidFill/a:srgbClr/a:alpha/@val", sink.Diagnostics[0].Location?.XmlPath);
        Assert.AreEqual("a:root/a:solidFill/a:srgbClr/a:alphaMod/@val", sink.Diagnostics[1].Location?.XmlPath);
    }

    [TestMethod]
    public void ClampedValues_AreReportedOncePerElement_AcrossColors_OfTheSamePart()
    {
        // The de-duplication key is the part and the element name, so a second color in the same part that has the same fault adds nothing.
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            writer.StartRoot("root", new NamespaceOrder("a", A));
            for (int i = 0; i < 3; i++)
            {
                writer.StartElement("a", "solidFill");
                DrawingColorWriter.WriteChoice(writer, ColorSpec.FromHex("FF0000").WithTransforms([new ColorTransform(ColorTransformKind.Tint, 120_000)]));
                writer.EndElement();
            }

            writer.EndElement();
            writer.Complete();
        }

        sink.AssertCount("PS0420", 1);
        Assert.AreEqual(1, sink.Count);
        string text = Encoding.UTF8.GetString(stream.ToArray());
        Assert.AreEqual(3, CountOccurrences(text, "<a:tint val=\"100000\" />"));
    }

    [TestMethod]
    public void ClampedValues_AreReportedAgain_InAnotherPart()
    {
        var sink = new RecordingDiagnosticsSink();
        ColorTransform[] transforms = [new(ColorTransformKind.Alpha, 150_000)];
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        foreach (string part in new[] { "/ppt/slides/slide1.xml", "/ppt/slides/slide2.xml" })
        {
            using var stream = new MemoryStream();
            using var writer = new PptxXmlWriter(stream, scope, part);
            writer.StartRoot("root", new NamespaceOrder("a", A));
            writer.StartElement("a", "solidFill");
            DrawingColorWriter.WriteChoice(writer, ColorSpec.FromHex("FF0000").WithTransforms(transforms));
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        sink.AssertCount("PS0420", 2);
        Assert.AreEqual("/ppt/slides/slide1.xml", sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual("/ppt/slides/slide2.xml", sink.Diagnostics[1].Location?.PartName);
    }

    [TestMethod]
    public void ValuesInRange_ReportNothing()
    {
        var sink = new RecordingDiagnosticsSink();
        _ = WritePart([.. s_all.Select(t => new ColorTransform(t.Kind, t.Value))], OoxmlConformance.Transitional, sink);
        sink.AssertNone();
    }

    // ---- round trip with the reader ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReaderAndWriter_RoundTripAllTwentyEightElements_InTransitional()
    {
        string children = string.Concat(s_all.Select(t => Element(t.Name, t.Transitional)));
        string choice = "<a:srgbClr val=\"000000\">" + children + "</a:srgbClr>";

        ColorSpec spec = ReadChoice(choice, ConformanceClass.Transitional);
        Assert.AreEqual(28, spec.Transforms.Count);
        Assert.AreEqual(Part(children), WritePart(spec));
    }

    [TestMethod]
    public void ReaderAndWriter_RoundTripAllTwentyEightElements_InStrict()
    {
        string children = string.Concat(s_all.Select(t => Element(t.Name, t.Strict)));
        string choice = "<a:srgbClr val=\"000000\">" + children + "</a:srgbClr>";

        ColorSpec spec = ReadChoice(choice, ConformanceClass.Strict);
        Assert.AreEqual(28, spec.Transforms.Count);
        Assert.AreEqual(Part(children, OoxmlConformance.Strict), WritePart(spec, OoxmlConformance.Strict));
    }

    [TestMethod]
    public void ReaderAndWriter_RoundTripOrderAndRepeats()
    {
        string children = "<a:lumMod val=\"75000\" /><a:lumOff val=\"25000\" /><a:lumMod val=\"50000\" /><a:alpha val=\"0\" /><a:inv />";
        ColorSpec spec = ReadChoice("<a:schemeClr val=\"accent2\">" + children + "</a:schemeClr>", ConformanceClass.Transitional);
        Assert.AreEqual(
            Declaration + "<a:root xmlns:a=\"" + A + "\"><a:solidFill><a:schemeClr val=\"accent2\">" + children + "</a:schemeClr></a:solidFill></a:root>",
            WritePart(spec));
    }

    [TestMethod]
    public void ReaderStoresOutOfRangeValues_AndTheWriterClampsThem()
    {
        // The reader keeps what the file says (SR-CORE-026); the file that is written validates.
        string choice = "<a:srgbClr val=\"336699\"><a:alpha val=\"150000\" /><a:hue val=\"21600000\" /><a:alphaMod val=\"-5\" /><a:lum val=\"-20000\" /></a:srgbClr>";
        ColorSpec spec = ReadChoice(choice, ConformanceClass.Transitional);
        Assert.AreEqual(150_000, spec.Transforms[0].Value);
        Assert.AreEqual(21_600_000, spec.Transforms[1].Value);

        var sink = new RecordingDiagnosticsSink();
        string text = WritePart(spec, OoxmlConformance.Transitional, sink);
        Assert.AreEqual(
            Declaration + "<a:root xmlns:a=\"" + A + "\"><a:solidFill><a:srgbClr val=\"336699\">"
            + "<a:alpha val=\"100000\" /><a:hue val=\"0\" /><a:alphaMod val=\"0\" /><a:lum val=\"-20000\" />"
            + "</a:srgbClr></a:solidFill></a:root>",
            text);
        sink.AssertCount("PS0420", 3);
    }

    // ---- invariants -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Output_DoesNotDependOnTheCulture()
    {
        ColorTransform[] transforms =
        [
            new(ColorTransformKind.Alpha, 33_333),
            new(ColorTransformKind.LuminanceOffset, -1_234),
            new(ColorTransformKind.Hue, 12_345_678),
            new(ColorTransformKind.AlphaModulation, 5_000_001),
        ];

        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            foreach (OoxmlConformance conformance in new[] { OoxmlConformance.Transitional, OoxmlConformance.Strict })
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                string invariant = WritePart(transforms, conformance);
                foreach (string name in s_cultures)
                {
                    CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);
                    Assert.AreEqual(invariant, WritePart(transforms, conformance), name);
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void StrictPercentStrings_HaveTheDecimalsOfTheirType()
    {
        // 33,333 units is 33.333 percent, of which ST_PositiveFixedPercentage takes two decimals; 1 unit is 0.001 percent, which ST_Percentage takes.
        Assert.AreEqual(
            Part("<a:alpha val=\"33.33%\" /><a:lumOff val=\"0.001%\" /><a:lumMod val=\"-12.5%\" />", OoxmlConformance.Strict),
            WritePart(
                [new ColorTransform(ColorTransformKind.Alpha, 33_333), new ColorTransform(ColorTransformKind.LuminanceOffset, 1), new ColorTransform(ColorTransformKind.LuminanceModulation, -12_500)],
                OoxmlConformance.Strict));
    }

    // ---- arguments --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void WriteTransforms_WritesTheRangeItIsGiven()
    {
        ColorTransform[] transforms =
        [
            new(ColorTransformKind.Tint, 10_000),
            new(ColorTransformKind.Shade, 20_000),
            new(ColorTransformKind.Alpha, 30_000),
            new(ColorTransformKind.Gray, 0),
        ];

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            writer.StartRoot("root", new NamespaceOrder("a", A));
            DrawingColorWriter.WriteTransforms(writer, "a", transforms, 1, 3);
            DrawingColorWriter.WriteTransforms(writer, "a", transforms, 4, 4);
            writer.EndElement();
            writer.Complete();
        }

        Assert.AreEqual(
            Declaration + "<a:root xmlns:a=\"" + A + "\"><a:shade val=\"20000\" /><a:alpha val=\"30000\" /></a:root>",
            Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public void WriteTransforms_RefusesWhatIsNotARange()
    {
        ColorTransform[] transforms = [new(ColorTransformKind.Tint, 10_000), new(ColorTransformKind.Shade, 20_000)];
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, SlidePart);
        writer.StartRoot("root", new NamespaceOrder("a", A));

        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteTransforms(null!, "a", transforms, 0, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteTransforms(writer, null!, transforms, 0, 0));
        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteTransforms(writer, "a", null!, 0, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorWriter.WriteTransforms(writer, "a", transforms, -1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorWriter.WriteTransforms(writer, "a", transforms, 0, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorWriter.WriteTransforms(writer, "a", transforms, 2, 1));
        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteTransform(null!, "a", transforms[0]));
        Assert.ThrowsExactly<ArgumentNullException>(() => DrawingColorWriter.WriteTransform(writer, null!, transforms[0]));
    }

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += value.Length;
        }

        return count;
    }
}
