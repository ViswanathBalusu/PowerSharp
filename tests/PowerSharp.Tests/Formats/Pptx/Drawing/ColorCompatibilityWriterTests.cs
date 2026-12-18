// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests of the writes that differ by conformance class (<see cref="DrawingColorWriter"/> and <see cref="RelativeRectWriter"/>, T04.08.04, SR-CORE-071, SR-CORE-043, SR-CORE-044,
/// FR-CORE-143, FR-CORE-275). The expected preset tokens come from <c>eng/data/st-presetcolorval.tsv</c> (the standard's table with its first-edition flag), read by the test, and from a
/// short list written out by hand; the expected attributes are written from the definitions of <c>ST_Percentage</c> (an integer count of 1/100,000 in Transitional and in the first
/// edition, a percent string in Strict) and of <c>CT_RelativeRect</c> and <c>CT_Ratio</c> in ECMA-376 Part 1 section 20.1.10.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-071")]
[Requirement("SR-CORE-043")]
[Requirement("SR-CORE-044")]
[Requirement("FR-CORE-143")]
[Requirement("FR-CORE-275")]
public sealed class ColorCompatibilityWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n";

    private sealed record TableRow(string Token, string Rgb, bool FirstEdition, string Canonical);

    private static readonly Lazy<List<TableRow>> s_table = new(ReadTable);

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static string Namespace(OoxmlConformance conformance)
    {
        return conformance == OoxmlConformance.Strict ? AStrict : A;
    }

    // Writes <a:root>BODY</a:root>, where the body is written by the callback, and returns the whole text.
    private static string WritePart(Action<PptxXmlWriter> body, OoxmlConformance conformance, RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart, conformance))
        {
            writer.StartRoot("root", new NamespaceOrder("a", Namespace(conformance)));
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The part with the color written inside a:solidFill.
    private static string WriteColor(ColorSpec spec, OoxmlConformance conformance)
    {
        return WritePart(
            writer =>
            {
                writer.StartElement("a", "solidFill");
                DrawingColorWriter.WriteChoice(writer, spec);
                writer.EndElement();
            },
            conformance);
    }

    private static string Part(string body, OoxmlConformance conformance)
    {
        // A first-edition part has the Transitional namespace.
        OoxmlConformance names = conformance == OoxmlConformance.Ecma376First ? OoxmlConformance.Transitional : conformance;
        return Declaration + "<a:root xmlns:a=\"" + Namespace(names) + "\">" + body + "</a:root>";
    }

    private static string Solid(string color)
    {
        return "<a:solidFill>" + color + "</a:solidFill>";
    }

    private static string PresetValue(string part)
    {
        return (string)XDocument.Parse(part).Root!.Elements().Single().Elements().Single().Attribute("val")!;
    }

    private static List<TableRow> ReadTable()
    {
        string directory = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory) ?? throw new InvalidOperationException("The repository root was not found.");
        }

        List<TableRow> rows = [];
        foreach (string line in File.ReadAllText(Path.Combine(directory, "eng", "data", "st-presetcolorval.tsv")).ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            string[] fields = line.Split('\t');
            rows.Add(new TableRow(fields[0], fields[1], fields[2] == "1", fields[3]));
        }

        return rows;
    }

    private static Rgb24 Rgb(string hex)
    {
        return new Rgb24(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex.Substring(2, 2), 16), Convert.ToByte(hex.Substring(4, 2), 16));
    }

    // ---- preset tokens of the first edition -------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("darkBlue", "dkBlue")]
    [DataRow("darkCyan", "dkCyan")]
    [DataRow("darkGray", "dkGray")]
    [DataRow("darkGrey", "dkGray")]
    [DataRow("dkGrey", "dkGray")]
    [DataRow("darkSlateGrey", "dkSlateGray")]
    [DataRow("lightBlue", "ltBlue")]
    [DataRow("lightGrey", "ltGray")]
    [DataRow("ltGrey", "ltGray")]
    [DataRow("lightSlateGrey", "ltSlateGray")]
    [DataRow("lightGoldenrodYellow", "ltGoldenrodYellow")]
    [DataRow("lightYellow", "ltYellow")]
    [DataRow("mediumPurple", "medPurple")]
    [DataRow("mediumVioletRed", "medVioletRed")]
    [DataRow("dimGrey", "dimGray")]
    [DataRow("slateGrey", "slateGray")]
    [DataRow("grey", "gray")]
    public void FirstEdition_ReplacesATokenThatTheFirstEditionLacksWithTheOneOfTheSameRgb(string token, string expected)
    {
        PresetColor preset = PresetColors.FromToken(token);
        Assert.AreNotEqual(PresetColor.Unknown, preset, token);

        string text = WriteColor(ColorSpec.FromPreset(preset), OoxmlConformance.Ecma376First);
        Assert.AreEqual(Part(Solid("<a:prstClr val=\"" + expected + "\" />"), OoxmlConformance.Ecma376First), text);

        // Same color, not just a similar name: the RGB values of the two tokens are those of the standard's table.
        TableRow original = s_table.Value.Single(row => row.Token == token);
        TableRow replacement = s_table.Value.Single(row => row.Token == expected);
        Assert.IsFalse(original.FirstEdition, token);
        Assert.IsTrue(replacement.FirstEdition, expected);
        Assert.AreEqual(original.Rgb, replacement.Rgb);
    }

    [TestMethod]
    [DataRow("darkBlue")]
    [DataRow("lightGrey")]
    [DataRow("mediumPurple")]
    [DataRow("grey")]
    public void TransitionalAndStrict_WriteTheTokenOfTheMemberAsItIs(string token)
    {
        var spec = ColorSpec.FromPreset(PresetColors.FromToken(token));
        Assert.AreEqual(Part(Solid("<a:prstClr val=\"" + token + "\" />"), OoxmlConformance.Transitional), WriteColor(spec, OoxmlConformance.Transitional));
        Assert.AreEqual(Part(Solid("<a:prstClr val=\"" + token + "\" />"), OoxmlConformance.Strict), WriteColor(spec, OoxmlConformance.Strict));
    }

    [TestMethod]
    [DataRow("red")]
    [DataRow("dkBlue")]
    [DataRow("ltGray")]
    [DataRow("medPurple")]
    [DataRow("gray")]
    [DataRow("aliceBlue")]
    public void FirstEdition_KeepsATokenThatTheFirstEditionHas(string token)
    {
        string text = WriteColor(ColorSpec.FromPreset(PresetColors.FromToken(token)), OoxmlConformance.Ecma376First);
        Assert.AreEqual(Part(Solid("<a:prstClr val=\"" + token + "\" />"), OoxmlConformance.Ecma376First), text);
    }

    [TestMethod]
    public void FirstEdition_EveryMemberIsWrittenAsAFirstEditionTokenWithItsOwnRgb()
    {
        List<TableRow> table = s_table.Value;
        Assert.AreEqual(PresetColors.Count, table.Count);
        int replaced = 0;
        foreach (TableRow row in table)
        {
            string written = PresetValue(WriteColor(ColorSpec.FromPreset(PresetColors.FromToken(row.Token)), OoxmlConformance.Ecma376First));
            TableRow target = table.Single(r => r.Token == written);

            Assert.IsTrue(target.FirstEdition, row.Token + " was written as " + written);
            Assert.AreEqual(row.Rgb, target.Rgb, row.Token + " was written as " + written);
            if (row.FirstEdition)
            {
                Assert.AreEqual(row.Token, written);
            }
            else
            {
                // The color of the full name when the abbreviation of it exists: darkBlue and darkGrey are never written as a grey of another name.
                Assert.AreEqual(row.Canonical, target.Canonical, row.Token + " was written as " + written);
                replaced++;
            }
        }

        // 190 tokens, 140 of them in the first edition (spec 04 section 5.1 and the table).
        Assert.AreEqual(50, replaced);
    }

    [TestMethod]
    public void FirstEdition_Replacement_AgreesWithThePublicTable()
    {
        foreach (TableRow row in s_table.Value)
        {
            PresetColor member = PresetColors.FromToken(row.Token);
            PresetColor replacement = DrawingColorWriter.GetFirstEditionPreset(member);
            Assert.IsTrue(PresetColors.IsFirstEditionToken(replacement), row.Token);
            Assert.AreEqual(PresetColors.GetRgb(member), PresetColors.GetRgb(replacement), row.Token);
            Assert.AreEqual(Rgb(row.Rgb), PresetColors.GetRgb(replacement), row.Token);
        }
    }

    [TestMethod]
    public void FirstEdition_PresetOfUnknownToken_IsWrittenAsItWas()
    {
        // A token that the schema does not have is kept verbatim, in every class.
        var spec = ColorSpec.FromUnknownToken(ColorKind.Preset, "rebeccaPurple");
        Assert.AreEqual(Part(Solid("<a:prstClr val=\"rebeccaPurple\" />"), OoxmlConformance.Ecma376First), WriteColor(spec, OoxmlConformance.Ecma376First));
    }

    [TestMethod]
    public void FirstEdition_ReplacementDoesNotChangeTheModel()
    {
        var spec = ColorSpec.FromPreset(PresetColor.DarkBlue);
        _ = WriteColor(spec, OoxmlConformance.Ecma376First);
        Assert.AreEqual(PresetColor.DarkBlue, spec.Preset);
    }

    [TestMethod]
    public void FirstEdition_ReplacesThePresetOfAColorWithTransforms()
    {
        ColorSpec spec = ColorSpec.FromPreset(PresetColor.LightGrey)
            .WithTransforms([new ColorTransform(ColorTransformKind.Alpha, 50_000)]);
        Assert.AreEqual(
            Part(Solid("<a:prstClr val=\"ltGray\"><a:alpha val=\"50000\" /></a:prstClr>"), OoxmlConformance.Ecma376First),
            WriteColor(spec, OoxmlConformance.Ecma376First));
    }

    [TestMethod]
    public void GetPresetToken_ForAnUndefinedMember_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorWriter.GetPresetToken(OoxmlConformance.Ecma376First, PresetColor.Unknown));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => DrawingColorWriter.GetFirstEditionPreset(PresetColor.Unknown));
    }

    // ---- percentages ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Percentages_AreIntegersInTheFirstEdition_AndPercentStringsInStrict()
    {
        ColorSpec spec = ColorSpec.FromScRgb(new Ratio(50_000), new Ratio(12_345), new Ratio(100_000))
            .WithTransforms([new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.Hue, 6_000_000)]);

        Assert.AreEqual(
            Part(Solid("<a:scrgbClr r=\"50000\" g=\"12345\" b=\"100000\"><a:lumMod val=\"75000\" /><a:hue val=\"6000000\" /></a:scrgbClr>"), OoxmlConformance.Ecma376First),
            WriteColor(spec, OoxmlConformance.Ecma376First));
        Assert.AreEqual(
            Part(Solid("<a:scrgbClr r=\"50%\" g=\"12.345%\" b=\"100%\"><a:lumMod val=\"75%\" /><a:hue val=\"6000000\" /></a:scrgbClr>"), OoxmlConformance.Strict),
            WriteColor(spec, OoxmlConformance.Strict));
    }

    [TestMethod]
    public void Hsl_PercentagesAreIntegersInTheFirstEdition()
    {
        var spec = ColorSpec.FromHsl(new Angle(12_600_000), new Ratio(75_000), new Ratio(50_000));
        Assert.AreEqual(
            Part(Solid("<a:hslClr hue=\"12600000\" sat=\"75000\" lum=\"50000\" />"), OoxmlConformance.Ecma376First),
            WriteColor(spec, OoxmlConformance.Ecma376First));
    }

    // ---- CT_RelativeRect --------------------------------------------------------------------------------------------------------------

    private static string WriteRect(RelativeRect rect, OoxmlConformance conformance, string name = "srcRect")
    {
        return WritePart(writer => RelativeRectWriter.WriteElement(writer, "a", name, rect), conformance);
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional)]
    [DataRow(OoxmlConformance.Strict)]
    [DataRow(OoxmlConformance.Ecma376First)]
    public void RelativeRect_AllZero_IsTheElementWithoutAttributes(OoxmlConformance conformance)
    {
        Assert.AreEqual(Part("<a:srcRect />", conformance), WriteRect(RelativeRect.None, conformance));
        Assert.AreEqual(Part("<a:fillRect />", conformance), WriteRect(default, conformance, "fillRect"));
    }

    [TestMethod]
    public void RelativeRect_WritesOnlyTheAttributesThatAreNotZero_InSchemaOrder()
    {
        var rect = new RelativeRect(new Ratio(10_000), Ratio.Zero, new Ratio(-25_000), new Ratio(12_500));
        Assert.AreEqual(Part("<a:srcRect l=\"10000\" r=\"-25000\" b=\"12500\" />", OoxmlConformance.Transitional), WriteRect(rect, OoxmlConformance.Transitional));
        Assert.AreEqual(Part("<a:srcRect l=\"10000\" r=\"-25000\" b=\"12500\" />", OoxmlConformance.Ecma376First), WriteRect(rect, OoxmlConformance.Ecma376First));
        Assert.AreEqual(Part("<a:srcRect l=\"10%\" r=\"-25%\" b=\"12.5%\" />", OoxmlConformance.Strict), WriteRect(rect, OoxmlConformance.Strict));
    }

    [TestMethod]
    public void RelativeRect_EachSideAlone_IsTheOnlyAttribute()
    {
        Assert.AreEqual(Part("<a:fillToRect l=\"1000\" />", OoxmlConformance.Transitional), WriteRect(new RelativeRect(new Ratio(1_000), Ratio.Zero, Ratio.Zero, Ratio.Zero), OoxmlConformance.Transitional, "fillToRect"));
        Assert.AreEqual(Part("<a:fillToRect t=\"2000\" />", OoxmlConformance.Transitional), WriteRect(new RelativeRect(Ratio.Zero, new Ratio(2_000), Ratio.Zero, Ratio.Zero), OoxmlConformance.Transitional, "fillToRect"));
        Assert.AreEqual(Part("<a:fillToRect r=\"3000\" />", OoxmlConformance.Transitional), WriteRect(new RelativeRect(Ratio.Zero, Ratio.Zero, new Ratio(3_000), Ratio.Zero), OoxmlConformance.Transitional, "fillToRect"));
        Assert.AreEqual(Part("<a:fillToRect b=\"4000\" />", OoxmlConformance.Transitional), WriteRect(new RelativeRect(Ratio.Zero, Ratio.Zero, Ratio.Zero, new Ratio(4_000)), OoxmlConformance.Transitional, "fillToRect"));
    }

    [TestMethod]
    public void RelativeRect_AllFour_AreWrittenInTheOrderLTRB()
    {
        var rect = new RelativeRect(new Ratio(1), new Ratio(2), new Ratio(3), new Ratio(4));
        Assert.AreEqual(Part("<a:tileRect l=\"1\" t=\"2\" r=\"3\" b=\"4\" />", OoxmlConformance.Transitional), WriteRect(rect, OoxmlConformance.Transitional, "tileRect"));
    }

    [TestMethod]
    [DataRow(OoxmlConformance.Transitional, ConformanceClass.Transitional)]
    [DataRow(OoxmlConformance.Strict, ConformanceClass.Strict)]
    public void RelativeRect_WrittenValue_ReadsBackAsTheSameRectangle(OoxmlConformance written, ConformanceClass read)
    {
        RelativeRect[] rects =
        [
            RelativeRect.None,
            new RelativeRect(new Ratio(10_000), Ratio.Zero, Ratio.Zero, Ratio.Zero),
            new RelativeRect(Ratio.Zero, new Ratio(-5_500), new Ratio(100_000), new Ratio(1)),
            new RelativeRect(new Ratio(int.MinValue), new Ratio(int.MaxValue), new Ratio(7), new Ratio(-7)),
        ];

        foreach (RelativeRect rect in rects)
        {
            string text = WriteRect(rect, written);
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
            var context = new PptxReadContext(scope, conformance: read);
            using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(text)), SlidePart, ownsStream: true);
            while (reader.Read() && !(reader.NodeType == System.Xml.XmlNodeType.Element && reader.LocalName == "srcRect"))
            {
            }

            Assert.IsTrue(new PptxValueReader(context, reader).TryReadRelativeRect(out RelativeRect back));
            Assert.AreEqual(rect, back, text);
        }
    }

    // ---- CT_Ratio ---------------------------------------------------------------------------------------------------------------------

    private static string WriteRatio(Rational ratio, OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        return WritePart(writer => RelativeRectWriter.WriteRatioElement(writer, "a", "sx", ratio), conformance);
    }

    [TestMethod]
    [DataRow(1L, 2L, "1", "2")]
    [DataRow(100L, 100L, "100", "100")]
    [DataRow(200_000L, 100_000L, "200000", "100000")]
    [DataRow(-3L, 6L, "-3", "6")]
    [DataRow(3L, -6L, "3", "-6")]
    [DataRow(0L, 0L, "0", "0")]
    [DataRow(0L, 5L, "0", "5")]
    [DataRow(7L, 0L, "7", "0")]
    [DataRow(long.MaxValue, long.MinValue, "9223372036854775807", "-9223372036854775808")]
    public void Ratio_IsWrittenAsStored_NeitherReducedNorNormalized(long n, long d, string expectedN, string expectedD)
    {
        foreach (OoxmlConformance conformance in new[] { OoxmlConformance.Transitional, OoxmlConformance.Strict, OoxmlConformance.Ecma376First })
        {
            Assert.AreEqual(
                Part("<a:sx n=\"" + expectedN + "\" d=\"" + expectedD + "\" />", conformance),
                WriteRatio(new Rational(n, d), conformance));
        }
    }

    [TestMethod]
    public void Ratio_WrittenValue_ParsesBackAsTheSameFraction()
    {
        var ratio = new Rational(100, 100);
        XElement sx = XDocument.Parse(WriteRatio(ratio)).Root!.Elements().Single();
        ValueParseResult<Rational> parsed = OoxmlValues.ParseRational((string)sx.Attribute("n")!, (string)sx.Attribute("d")!, ParseStrictness.Strict);
        Assert.AreEqual(ratio, parsed.Value);
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RelativeRectWriter.WriteAttributes(null!, RelativeRect.None));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RelativeRectWriter.WriteRatioAttributes(null!, new Rational(1, 1)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RelativeRectWriter.WriteElement(null!, "a", "srcRect", RelativeRect.None));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RelativeRectWriter.WriteRatioElement(null!, "a", "sx", new Rational(1, 1)));
    }
}
