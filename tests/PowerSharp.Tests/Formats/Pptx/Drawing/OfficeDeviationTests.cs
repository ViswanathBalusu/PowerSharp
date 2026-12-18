// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// One test per deviation of Office from ISO/IEC 29500 that spec 04 section 5.4 accepts for the color elements and the simple types of section 5.3 (T04.07.05,
/// SR-CORE-072). Each test names the note of [MS-OI29500] that it follows by section and letter, the way spec 04 section 5.4 lists them (<c>2.1.1218(b)</c> is note b of
/// section 2.1.1218 of revision 25.0, which is Part 1 section 20.1.2.3.1, alpha). The documents are written by hand and the expected values are worked out from the definitions of the units (1 percent is
/// 1,000 units of 1/100,000; 1 inch is 914,400 EMU, 72 points, 25.4 mm), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-072")]
public sealed class OfficeDeviationTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A part <a:root>INNER</a:root> with the reader on the first element child of the root: the parent of a color choice, or an element that has attributes.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;

        public Harness(string inner, ConformanceClass conformance = ConformanceClass.Transitional)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(_scope, conformance: conformance);
            string ns = conformance == ConformanceClass.Strict ? AStrict : A;
            string xml = "<a:root xmlns:a=\"" + ns + "\">" + inner + "</a:root>";
            Reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
            _ = Reader.Read();
            do
            {
                _ = Reader.Read();
            }
            while (Reader.NodeType != XmlNodeType.Element);

            Values = new PptxValueReader(context, Reader);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxPartReader Reader { get; }

        public PptxValueReader Values { get; }

        public ColorSpec ReadColor()
        {
            ColorSpec? spec = DrawingColorReader.ReadChoice(Reader, Values);
            Assert.IsNotNull(spec);
            return spec;
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static Harness Fill(string color, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        return new Harness("<a:solidFill>" + color + "</a:solidFill>", conformance);
    }

    private static Harness Attributes(string attributes, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        return new Harness("<a:t1 " + attributes + "/>", conformance);
    }

    // The transforms of <a:srgbClr val="FF0000"><a:ELEMENT val="TEXT"/></a:srgbClr>, read with no diagnostic.
    private static ColorTransform ReadTransform(string element, string text, ConformanceClass conformance = ConformanceClass.Transitional)
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"><a:" + element + " val=\"" + text + "\"/></a:srgbClr>", conformance);
        ColorSpec spec = h.ReadColor();
        h.Sink.AssertNone();
        return spec.Transforms.Single();
    }

    // ---- 2.1.1218(b) alpha and its siblings: percentages are read with or without the percent sign -------------------------------------

    // Notes: 2.1.1218(b) alpha, 2.1.1219(a) alphaMod, 2.1.1220(a) alphaOff, 2.1.1221(b) blue, 2.1.1222(a) blueMod, 2.1.1223(a) blueOff,
    // 2.1.1224(a) green, 2.1.1225(a) greenMod, 2.1.1226(a) greenOff, 2.1.1229(a) hueMod, 2.1.1231(b) lum, 2.1.1232(a) lumMod,
    // 2.1.1233(b) lumOff, 2.1.1235(a) red, 2.1.1236(a) redMod, 2.1.1237(a) redOff, 2.1.1238(b) sat, 2.1.1239(a) satMod,
    // 2.1.1240(b) satOff, 2.1.1241(a) shade and 2.1.1243(a) tint. Each says that Office reads a trailing percent sign or an integer count of 1/1,000 percent.
    [TestMethod]
    [DataRow("alpha", "40000", "40%", 40_000)]
    [DataRow("alpha", "12500", "12.5%", 12_500)]
    [DataRow("alphaMod", "250000", "250%", 250_000)]
    [DataRow("alphaOff", "-20000", "-20%", -20_000)]
    [DataRow("blue", "70000", "70%", 70_000)]
    [DataRow("blueMod", "130000", "130%", 130_000)]
    [DataRow("blueOff", "-30000", "-30%", -30_000)]
    [DataRow("green", "20000", "20%", 20_000)]
    [DataRow("greenMod", "110000", "110%", 110_000)]
    [DataRow("greenOff", "15000", "15%", 15_000)]
    [DataRow("hueMod", "150000", "150%", 150_000)]
    [DataRow("lum", "30000", "30%", 30_000)]
    [DataRow("lumMod", "75000", "75%", 75_000)]
    [DataRow("lumOff", "25000", "25%", 25_000)]
    [DataRow("red", "10000", "10%", 10_000)]
    [DataRow("redMod", "90000", "90%", 90_000)]
    [DataRow("redOff", "-5000", "-5%", -5_000)]
    [DataRow("sat", "80000", "80%", 80_000)]
    [DataRow("satMod", "120000", "120%", 120_000)]
    [DataRow("satOff", "-10000", "-10%", -10_000)]
    [DataRow("shade", "60000", "60%", 60_000)]
    [DataRow("tint", "35000", "35%", 35_000)]
    public void Transform_ReadsTheIntegerFormAndThePercentSignFormAsOneValue(string element, string integerForm, string percentForm, int units)
    {
        Assert.AreEqual(units, ReadTransform(element, integerForm).Value);
        Assert.AreEqual(units, ReadTransform(element, percentForm).Value);
    }

    // The same notes on a package of the Strict class: Office does not refuse the integer form, so the reader takes it (and notes it as non-canonical, SR-CORE-041).
    [TestMethod]
    public void Transform_InAStrictPackage_StillReadsTheIntegerFormThatOfficeWrites()
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"><a:lumMod val=\"75000\"/><a:lumOff val=\"25%\"/></a:srgbClr>", ConformanceClass.Strict);
        ColorSpec spec = h.ReadColor();
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.LuminanceModulation, 75_000), new ColorTransform(ColorTransformKind.LuminanceOffset, 25_000) },
            spec.Transforms.ToArray());
        _ = h.Sink.Only("PS0412");
    }

    // 2.1.1227(a) hslClr: the saturation and the luminance of the color element are read in both forms, like the transforms. The same holds for scrgbClr,
    // whose three attributes have the same type, although [MS-OI29500] has no note for that element.
    [TestMethod]
    public void HslAndScRgbAttributes_ReadTheIntegerFormAndThePercentSignForm()
    {
        using Harness integer = Fill("<a:hslClr hue=\"10800000\" sat=\"50000\" lum=\"75000\"/>");
        ColorSpec hslInteger = integer.ReadColor();
        using Harness percent = Fill("<a:hslClr hue=\"10800000\" sat=\"50%\" lum=\"75%\"/>");
        ColorSpec hslPercent = percent.ReadColor();
        Assert.AreEqual(50_000, hslInteger.Hsl.Saturation.Units);
        Assert.AreEqual(75_000, hslInteger.Hsl.Luminance.Units);
        Assert.AreEqual(hslInteger, hslPercent);
        integer.Sink.AssertNone();
        percent.Sink.AssertNone();

        using Harness sc = Fill("<a:scrgbClr r=\"50%\" g=\"25000\" b=\"100%\"/>");
        ColorSpec scrgb = sc.ReadColor();
        Assert.AreEqual(50_000, scrgb.ScRgb.R.Units);
        Assert.AreEqual(25_000, scrgb.ScRgb.G.Units);
        Assert.AreEqual(100_000, scrgb.ScRgb.B.Units);
        sc.Sink.AssertNone();
    }

    // 2.1.1322(a) ST_FixedPercentage, 2.1.1329(a) ST_Percentage, 2.1.1331(a) ST_PositiveFixedPercentage and 2.1.1332(a) ST_PositivePercentage: the same rule for the simple types themselves, so that every
    // attribute of these types in any part is read in both forms.
    [TestMethod]
    [DataRow(PercentageType.Percentage, "-250000", "-250%", -250_000)]
    [DataRow(PercentageType.PositivePercentage, "250000", "250%", 250_000)]
    [DataRow(PercentageType.FixedPercentage, "-50000", "-50%", -50_000)]
    [DataRow(PercentageType.PositiveFixedPercentage, "50000", "50%", 50_000)]
    public void PercentageTypes_ReadTheIntegerFormAndThePercentSignFormAsOneValue(PercentageType type, string integerForm, string percentForm, int units)
    {
        foreach (string text in new[] { integerForm, percentForm })
        {
            using Harness h = Attributes("val=\"" + text + "\"");
            Assert.IsTrue(h.Values.TryReadPercentage("val", type, out Ratio value), text);
            Assert.AreEqual(units, value.Units, text);
            h.Sink.AssertNone();
        }
    }

    // ---- 2.1.1228(a) hue and 2.1.1230(a) hueOff: a percent sign on an angle is not adopted -----------------------------------------

    // The notes of hue and hueOff repeat the percentage sentence of the other elements, although both hold an angle (ST_PositiveFixedAngle, ST_Angle) and no mapping from a
    // percentage to an angle is defined. The reader keeps the angle grammar: the element is not a transform, it is kept as an opaque child, and PS0410 is reported.
    [TestMethod]
    [DataRow("hue")]
    [DataRow("hueOff")]
    public void HueAndHueOffset_WithAPercentSign_AreNotATransformAndAreKeptOpaque(string element)
    {
        using Harness h = Fill("<a:srgbClr val=\"FF0000\"><a:" + element + " val=\"50%\"/></a:srgbClr>");
        ColorSpec spec = h.ReadColor();
        Assert.AreEqual(0, spec.Transforms.Count);
        OpaqueChild child = spec.OpaqueChildren.Single();
        Assert.AreEqual(XName.Get(element, A), XElement.Parse(child.Xml).Name);
        _ = h.Sink.Only("PS0410");
    }

    // The angle forms that the notes leave alone are read as before.
    [TestMethod]
    public void HueAndHueOffset_AsIntegersOf1Per60000Degree_AreRead()
    {
        Assert.AreEqual(5_400_000, ReadTransform("hue", "5400000").Value);
        Assert.AreEqual(-1_200_000, ReadTransform("hueOff", "-1200000").Value);
    }

    // ---- 2.1.1233(a) lumOff and 2.1.1240(a) satOff: "not supported by Office" -----------------------------------------------------

    // The notes say that Office does not support the two offsets and may produce an unexpected color. A reader that dropped them would lose the value of every
    // file that has them, so the reader reads them like any other transform, in order, and leaves the decision to the resolver.
    [TestMethod]
    public void LuminanceOffsetAndSaturationOffset_AreReadAndKeptInDocumentOrder()
    {
        using Harness h = Fill("<a:srgbClr val=\"336699\"><a:lumMod val=\"50000\"/><a:lumOff val=\"50000\"/><a:satOff val=\"-10000\"/></a:srgbClr>");
        ColorSpec spec = h.ReadColor();
        CollectionAssert.AreEqual(
            new[]
            {
                new ColorTransform(ColorTransformKind.LuminanceModulation, 50_000),
                new ColorTransform(ColorTransformKind.LuminanceOffset, 50_000),
                new ColorTransform(ColorTransformKind.SaturationOffset, -10_000),
            },
            spec.Transforms.ToArray());
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
        h.Sink.AssertNone();
    }

    // ---- 2.1.1231(a) lum and 2.1.1238(a) sat: a child element overrides the attribute of the parent --------------------------------

    // The standard allows the saturation and the luminance as an attribute of the color element and as a child. Office lets the child win. The reader does not merge
    // them: the attribute stays in the Hsl value, the child stays a transform after it, and applying the transform is the resolver's step, which gives Office's result.
    [TestMethod]
    public void SaturationAndLuminanceChildren_AreKeptAsTransformsNextToTheAttributesOfTheParent()
    {
        using Harness h = Fill("<a:hslClr hue=\"0\" sat=\"50000\" lum=\"50000\"><a:sat val=\"20000\"/><a:lum val=\"90000\"/></a:hslClr>");
        ColorSpec spec = h.ReadColor();
        Assert.AreEqual(ColorKind.Hsl, spec.Kind);
        Assert.AreEqual(50_000, spec.Hsl.Saturation.Units);
        Assert.AreEqual(50_000, spec.Hsl.Luminance.Units);
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Saturation, 20_000), new ColorTransform(ColorTransformKind.Luminance, 90_000) },
            spec.Transforms.ToArray());
        h.Sink.AssertNone();
    }

    // ---- 2.1.1234(a) prstClr: the val attribute is required -------------------------------------------------------------------------

    // The schema marks val optional, Office requires it. A prstClr without val has no color: the reader keeps a preset spec with an empty token (so that the element
    // is written back as it was) and reports PS0410, and the resolver treats it as a color that failed to resolve.
    [TestMethod]
    [DataRow("<a:prstClr/>")]
    [DataRow("<a:prstClr other=\"1\"/>")]
    public void PresetColorWithoutAValue_IsAPresetWithAnEmptyTokenAndPs0410(string element)
    {
        using Harness h = Fill(element);
        ColorSpec spec = h.ReadColor();
        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(PresetColor.Unknown, spec.Preset);
        Assert.AreEqual(string.Empty, spec.UnknownToken);
        _ = h.Sink.Only("PS0410");
    }

    // An attribute that is there but empty is a value of the wrong kind, not a missing one: the empty token is kept without a reader diagnostic, and the resolver
    // reports it with the other unknown tokens (PS0402), as it does for an empty scheme or system color.
    [TestMethod]
    public void PresetColorWithAnEmptyValue_IsAPresetWithAnEmptyTokenAndNoReaderDiagnostic()
    {
        using Harness h = Fill("<a:prstClr val=\"\"/>");
        ColorSpec spec = h.ReadColor();
        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(PresetColor.Unknown, spec.Preset);
        Assert.AreEqual(string.Empty, spec.UnknownToken);
        h.Sink.AssertNone();
    }

    // ---- 2.1.1333(a) ST_PresetColorVal: "transparent" ------------------------------------------------------------------------------

    // Office also writes and reads the value "transparent" (RGB 255,255,255) and persists it when it appears in a file. The token is not in the enumeration of the
    // schema, so the reader keeps it as the raw token of a preset spec, without a diagnostic (an unknown token is the resolver's to report), and a writer gives it back.
    [TestMethod]
    public void PresetColorTransparent_IsKeptAsTheRawTokenOfAPresetSpecWithoutADiagnostic()
    {
        using Harness h = Fill("<a:prstClr val=\"transparent\"><a:alpha val=\"50000\"/></a:prstClr>");
        ColorSpec spec = h.ReadColor();
        Assert.AreEqual(ColorKind.Preset, spec.Kind);
        Assert.AreEqual(PresetColor.Unknown, spec.Preset);
        Assert.AreEqual("transparent", spec.UnknownToken);
        Assert.AreEqual(new ColorTransform(ColorTransformKind.Alpha, 50_000), spec.Transforms.Single());
        h.Sink.AssertNone();
    }

    // ---- 2.1.1242(a) sysClr: lastClr stores the RGB value of the last system color used ---------------------------------------------

    // lastClr is optional. When it is there it is the value of the color at the time the file was written, and the reader keeps it as the last color; when it is not
    // there the spec has none, and no diagnostic is reported for the missing attribute.
    [TestMethod]
    public void SystemColor_KeepsTheLastColorWhenThereIsOneAndNoneWhenThereIsNot()
    {
        using Harness with = Fill("<a:sysClr val=\"window\" lastClr=\"F0F0F0\"/>");
        ColorSpec spec = with.ReadColor();
        Assert.AreEqual(SystemColor.Window, spec.System);
        Assert.AreEqual(new Rgb24(0xF0, 0xF0, 0xF0), spec.LastColor);
        with.Sink.AssertNone();

        using Harness without = Fill("<a:sysClr val=\"windowText\"/>");
        ColorSpec bare = without.ReadColor();
        Assert.AreEqual(SystemColor.WindowText, bare.System);
        Assert.IsNull(bare.LastColor);
        without.Sink.AssertNone();
    }

    // ---- 2.1.1319(b) ST_Coordinate and 2.1.1320(a) ST_Coordinate32: lengths with a unit -------------------------------------------

    // Office reads either a length followed by a unit or an EMU count, and writes EMU counts. 1 inch is 914,400 EMU, 72 points, 25.4 millimeters, 2.54 centimeters
    // and 6 picas.
    [TestMethod]
    [DataRow(CoordinateType.Coordinate, ConformanceClass.Transitional)]
    [DataRow(CoordinateType.Coordinate, ConformanceClass.Strict)]
    [DataRow(CoordinateType.Coordinate32, ConformanceClass.Transitional)]
    [DataRow(CoordinateType.Coordinate32, ConformanceClass.Strict)]
    public void Coordinate_ReadsAnEmuCountAndEveryUniversalMeasureAsOneLength(CoordinateType type, ConformanceClass conformance)
    {
        foreach (string text in new[] { "914400", "1in", "72pt", "25.4mm", "2.54cm", "6pc", "6pi" })
        {
            using Harness h = Attributes("x=\"" + text + "\"", conformance);
            Assert.IsTrue(h.Values.TryReadCoordinate("x", type, out Length value), text);
            Assert.AreEqual(914_400L, value.Emu, text);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Coordinate_ReadsANegativeMeasure()
    {
        using Harness h = Attributes("x=\"-0.5in\"");
        Assert.IsTrue(h.Values.TryReadCoordinate("x", CoordinateType.Coordinate, out Length value));
        Assert.AreEqual(-457_200L, value.Emu);
        h.Sink.AssertNone();
    }

    // ---- 2.1.1319(a) ST_Coordinate, 2.1.1330(a) ST_PositiveCoordinate and ST_CoordinateUnqualified: the range ------------------------

    // Word and PowerPoint restrict these types to the Int32 range, while the standard allows 27,273,042,316,900. The reader takes the standard's range, which contains
    // Office's, so a value that only another producer writes is read as it is, without a diagnostic. A writer that targets PowerPoint keeps to Int32 (spec 04 section 5.4).
    [TestMethod]
    public void Coordinate_BeyondInt32ButInsideTheStandardRange_IsReadWithoutADiagnostic()
    {
        using Harness h = Attributes("x=\"3000000000\" y=\"-3000000000\" w=\"27273042316900\"");
        Assert.IsTrue(h.Values.TryReadCoordinate("x", CoordinateType.Coordinate, out Length x));
        Assert.IsTrue(h.Values.TryReadCoordinate("y", CoordinateType.CoordinateUnqualified, out Length y));
        Assert.IsTrue(h.Values.TryReadCoordinate("w", CoordinateType.PositiveCoordinate, out Length w));
        Assert.AreEqual(3_000_000_000L, x.Emu);
        Assert.AreEqual(-3_000_000_000L, y.Emu);
        Assert.AreEqual(27_273_042_316_900L, w.Emu);
        h.Sink.AssertNone();
    }

    // ---- 2.1.1326(a) ST_LineWidth: a zero width ----------------------------------------------------------------------------------------

    // Office draws a zero-width line as the thinnest line that the device can draw. That is a rendering rule; the reader keeps the zero, so that it writes back as zero.
    [TestMethod]
    public void LineWidth_Zero_IsKeptAsZero()
    {
        using Harness h = Attributes("w=\"0\"");
        Assert.IsTrue(h.Values.TryReadCoordinate("w", CoordinateType.LineWidth, out Length value));
        Assert.AreEqual(0L, value.Emu);
        h.Sink.AssertNone();
    }

    // ---- 2.1.1747(a) to (c) ST_Xstring: the escapes ----------------------------------------------------------------------------------------

    // Office writes the escape of a carriage return, and of a line feed and a tab inside an attribute, and escapes an underscore only when it starts something that
    // looks like an escape. It does not take an escaped line feed or tab in element content. The reader decodes every well-formed _xHHHH_ escape that it meets, whatever
    // character it names, so that no text is lost; it never decodes its own output, so the escaped underscore keeps the text that follows it literal.
    [TestMethod]
    [DataRow("a_x000D_b", "a\rb")]
    [DataRow("a_x000A_b", "a\nb")]
    [DataRow("a_x0009_b", "a\tb")]
    [DataRow("_x005F_x0041_", "_x0041_")]
    [DataRow("a_b_c", "a_b_c")]
    public void Xstring_DecodesEveryWellFormedEscape(string written, string expected)
    {
        using Harness h = Attributes("s=\"" + written + "\"");
        Assert.IsTrue(h.Values.TryReadString("s", out string? value));
        Assert.AreEqual(expected, value);
        h.Sink.AssertNone();
    }
}
