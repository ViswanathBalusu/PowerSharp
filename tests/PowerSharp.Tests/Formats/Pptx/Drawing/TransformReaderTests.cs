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
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Drawing;

/// <summary>
/// Tests of the transform element reader (<see cref="DrawingColorReader"/>, T04.07.02, SR-CORE-009, SR-CORE-020 to SR-CORE-026). The documents are written by
/// hand, and the expected values are worked out from the simple types of ECMA-376 Part 1 section 20.1.2.3 and spec 04 section 5.2: percentages in 1/100,000 units
/// (1 percent is 1,000, so 40 percent is 40,000) and angles in 1/60,000 degree (1 degree is 60,000), not taken from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CORE-009")]
[Requirement("SR-CORE-020")]
[Requirement("SR-CORE-021")]
[Requirement("SR-CORE-022")]
[Requirement("SR-CORE-023")]
[Requirement("SR-CORE-024")]
[Requirement("SR-CORE-025")]
[Requirement("SR-CORE-026")]
public sealed class TransformReaderTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";

    private static readonly int[] s_severalIndexes = [0, 1, 1, 2];
    private static readonly int[] s_threeAtIndexOne = [1, 1, 1];
    private static readonly string[] s_severalNames = ["alpha", "lumMod", "lumMod", "hue"];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    // A part <a:root><a:solidFill>COLOR</a:solidFill></a:root> with the reader on a:solidFill, the parent that holds the color choice.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;

        public Harness(string color, ConformanceClass conformance = ConformanceClass.Transitional)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            var context = new PptxReadContext(_scope, conformance: conformance);
            string ns = conformance == ConformanceClass.Strict ? AStrict : A;
            string xml = "<a:root xmlns:a=\"" + ns + "\"><a:solidFill>" + color + "</a:solidFill></a:root>";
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

        public ColorSpec Read()
        {
            ColorSpec? spec = DrawingColorReader.ReadChoice(Reader, Values);
            Assert.IsNotNull(spec);
            return spec;
        }

        public string Position()
        {
            return Reader.NodeType + ":" + Reader.LocalName;
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static string Red(string transforms)
    {
        return "<a:srgbClr val=\"FF0000\">" + transforms + "</a:srgbClr>";
    }

    private static ColorSpec Read(string transforms)
    {
        using Harness h = new(Red(transforms));
        ColorSpec spec = h.Read();
        h.Sink.AssertNone();
        return spec;
    }

    // ---- every element ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("tint", "40000", ColorTransformKind.Tint, 40_000)]
    [DataRow("shade", "60000", ColorTransformKind.Shade, 60_000)]
    [DataRow("alpha", "50000", ColorTransformKind.Alpha, 50_000)]
    [DataRow("alphaOff", "-20000", ColorTransformKind.AlphaOffset, -20_000)]
    [DataRow("alphaMod", "250000", ColorTransformKind.AlphaModulation, 250_000)]
    [DataRow("hue", "5400000", ColorTransformKind.Hue, 5_400_000)]
    [DataRow("hueOff", "-1200000", ColorTransformKind.HueOffset, -1_200_000)]
    [DataRow("hueMod", "150000", ColorTransformKind.HueModulation, 150_000)]
    [DataRow("sat", "80000", ColorTransformKind.Saturation, 80_000)]
    [DataRow("satOff", "-10000", ColorTransformKind.SaturationOffset, -10_000)]
    [DataRow("satMod", "120000", ColorTransformKind.SaturationModulation, 120_000)]
    [DataRow("lum", "30000", ColorTransformKind.Luminance, 30_000)]
    [DataRow("lumOff", "25000", ColorTransformKind.LuminanceOffset, 25_000)]
    [DataRow("lumMod", "75000", ColorTransformKind.LuminanceModulation, 75_000)]
    [DataRow("red", "10000", ColorTransformKind.Red, 10_000)]
    [DataRow("redOff", "-5000", ColorTransformKind.RedOffset, -5_000)]
    [DataRow("redMod", "90000", ColorTransformKind.RedModulation, 90_000)]
    [DataRow("green", "20000", ColorTransformKind.Green, 20_000)]
    [DataRow("greenOff", "15000", ColorTransformKind.GreenOffset, 15_000)]
    [DataRow("greenMod", "110000", ColorTransformKind.GreenModulation, 110_000)]
    [DataRow("blue", "70000", ColorTransformKind.Blue, 70_000)]
    [DataRow("blueOff", "-30000", ColorTransformKind.BlueOffset, -30_000)]
    [DataRow("blueMod", "130000", ColorTransformKind.BlueModulation, 130_000)]
    public void ValueElement_IsReadWithItsKindAndValue(string element, string text, ColorTransformKind kind, int units)
    {
        ColorSpec spec = Read("<a:" + element + " val=\"" + text + "\"/>");
        ColorTransform transform = spec.Transforms.Single();
        Assert.AreEqual(kind, transform.Kind);
        Assert.AreEqual(units, transform.Value);
        Assert.AreEqual(element, transform.ElementName);
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
    }

    [TestMethod]
    [DataRow("comp", ColorTransformKind.Complement)]
    [DataRow("inv", ColorTransformKind.Inverse)]
    [DataRow("gray", ColorTransformKind.Gray)]
    [DataRow("gamma", ColorTransformKind.Gamma)]
    [DataRow("invGamma", ColorTransformKind.InverseGamma)]
    public void ElementWithoutValue_IsReadAsATransformWithoutAValue(string element, ColorTransformKind kind)
    {
        ColorSpec spec = Read("<a:" + element + "/>");
        ColorTransform transform = spec.Transforms.Single();
        Assert.AreEqual(kind, transform.Kind);
        Assert.AreEqual(0, transform.Value);
        Assert.IsFalse(transform.HasValue);
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
    }

    [TestMethod]
    public void ElementWithoutValue_WrittenWithAnEndTagIsReadTheSame()
    {
        ColorSpec spec = Read("<a:gray></a:gray><a:comp> </a:comp>");
        CollectionAssert.AreEqual(
            new[] { ColorTransformKind.Gray, ColorTransformKind.Complement },
            spec.Transforms.Select(t => t.Kind).ToArray());
    }

    [TestMethod]
    public void TheTwentyEightElementsTogetherAreReadInDocumentOrder()
    {
        string[] names =
        [
            "tint", "shade", "comp", "inv", "gray", "alpha", "alphaOff", "alphaMod", "hue", "hueOff", "hueMod", "sat", "satOff", "satMod", "lum", "lumOff",
            "lumMod", "red", "redOff", "redMod", "green", "greenOff", "greenMod", "blue", "blueOff", "blueMod", "gamma", "invGamma",
        ];
        var xml = new StringBuilder();
        for (int i = names.Length - 1; i >= 0; i--)
        {
            bool noValue = names[i] is "comp" or "inv" or "gray" or "gamma" or "invGamma";
            _ = xml.Append("<a:").Append(names[i]).Append(noValue ? string.Empty : " val=\"1000\"").Append("/>");
        }

        ColorSpec spec = Read(xml.ToString());
        Assert.AreEqual(28, spec.Transforms.Count);
        CollectionAssert.AreEqual(
            names.Reverse().ToArray(),
            spec.Transforms.Select(t => t.ElementName).ToArray());
    }

    // ---- order and repeats ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Transforms_AreReadInDocumentOrderAndRepeatsAreKept()
    {
        ColorSpec spec = Read("<a:lumMod val=\"75000\"/><a:lumOff val=\"25000\"/><a:lumMod val=\"50000\"/><a:alpha val=\"80000\"/><a:lumOff val=\"5000\"/>");
        ColorTransform[] expected =
        [
            new(ColorTransformKind.LuminanceModulation, 75_000),
            new(ColorTransformKind.LuminanceOffset, 25_000),
            new(ColorTransformKind.LuminanceModulation, 50_000),
            new(ColorTransformKind.Alpha, 80_000),
            new(ColorTransformKind.LuminanceOffset, 5_000),
        ];
        CollectionAssert.AreEqual(expected, spec.Transforms.ToArray());
    }

    [TestMethod]
    public void Transforms_AreReadOnEveryColorModel()
    {
        string[] colors =
        [
            "<a:srgbClr val=\"102030\">@T@</a:srgbClr>",
            "<a:scrgbClr r=\"1000\" g=\"2000\" b=\"3000\">@T@</a:scrgbClr>",
            "<a:hslClr hue=\"600000\" sat=\"50000\" lum=\"50000\">@T@</a:hslClr>",
            "<a:sysClr val=\"windowText\" lastClr=\"000000\">@T@</a:sysClr>",
            "<a:schemeClr val=\"accent1\">@T@</a:schemeClr>",
            "<a:prstClr val=\"red\">@T@</a:prstClr>",
        ];
        ColorKind[] kinds = [ColorKind.Srgb, ColorKind.ScRgb, ColorKind.Hsl, ColorKind.System, ColorKind.Scheme, ColorKind.Preset];
        for (int i = 0; i < colors.Length; i++)
        {
            using Harness h = new(colors[i].Replace("@T@", "<a:tint val=\"20000\"/><a:satMod val=\"90000\"/>", StringComparison.Ordinal));
            ColorSpec spec = h.Read();
            Assert.AreEqual(kinds[i], spec.Kind);
            CollectionAssert.AreEqual(
                new[] { new ColorTransform(ColorTransformKind.Tint, 20_000), new ColorTransform(ColorTransformKind.SaturationModulation, 90_000) },
                spec.Transforms.ToArray());
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void ColorWithoutTransforms_HasNoneAndTheReaderEndsOnTheParent()
    {
        using Harness h = new("<a:srgbClr val=\"FF0000\"/>");
        ColorSpec spec = h.Read();
        Assert.AreEqual(0, spec.Transforms.Count);
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
        Assert.AreEqual("EndElement:solidFill", h.Position());
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void ReaderEndsOnTheParentAfterTheTransforms()
    {
        using Harness h = new(Red("<a:tint val=\"1000\"/><a:gray/><a:alpha val=\"x\"/>"));
        _ = h.Read();
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    public void Transforms_AreNotConfusedByWhitespaceCommentsAndTextBetweenThem()
    {
        ColorSpec spec = Read("\n  <a:tint val=\"1000\"/>\n  <!-- note -->  <a:shade val=\"2000\"></a:shade>\n");
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Tint, 1_000), new ColorTransform(ColorTransformKind.Shade, 2_000) },
            spec.Transforms.ToArray());
    }

    [TestMethod]
    public void TransformWithContent_IsReadAndItsContentSkipped()
    {
        ColorSpec spec = Read("<a:alpha val=\"1000\"><a:ext val=\"9\"><a:deep/></a:ext></a:alpha><a:lumMod val=\"2000\"/>");
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Alpha, 1_000), new ColorTransform(ColorTransformKind.LuminanceModulation, 2_000) },
            spec.Transforms.ToArray());
        Assert.AreEqual(0, spec.OpaqueChildren.Count);
    }

    // ---- lexical forms ----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("75%", 75_000)]
    [DataRow("-12.5%", -12_500)]
    [DataRow("0", 0)]
    public void Percentage_IsReadInTheIntegerAndThePercentSignForm(string text, int units)
    {
        ColorSpec spec = Read("<a:lumMod val=\"" + text + "\"/>");
        Assert.AreEqual(units, spec.Transforms.Single().Value);
    }

    [TestMethod]
    public void StrictPackage_ReadsTheTransformsOfTheStrictNamespace()
    {
        using Harness h = new(Red("<a:tint val=\"40%\"/><a:hue val=\"5400000\"/><a:inv/>"), ConformanceClass.Strict);
        ColorSpec spec = h.Read();
        CollectionAssert.AreEqual(
            new[]
            {
                new ColorTransform(ColorTransformKind.Tint, 40_000),
                new ColorTransform(ColorTransformKind.Hue, 5_400_000),
                new ColorTransform(ColorTransformKind.Inverse, 0),
            },
            spec.Transforms.ToArray());
        h.Sink.AssertNone();
    }

    // ---- out-of-range values (SR-CORE-026) --------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("alpha", "150000", ColorTransformKind.Alpha, 150_000)]
    [DataRow("alpha", "-5000", ColorTransformKind.Alpha, -5_000)]
    [DataRow("tint", "200000", ColorTransformKind.Tint, 200_000)]
    [DataRow("shade", "-1", ColorTransformKind.Shade, -1)]
    [DataRow("alphaOff", "250000", ColorTransformKind.AlphaOffset, 250_000)]
    [DataRow("alphaOff", "-100001", ColorTransformKind.AlphaOffset, -100_001)]
    [DataRow("alphaMod", "-100", ColorTransformKind.AlphaModulation, -100)]
    [DataRow("hueMod", "-40000", ColorTransformKind.HueModulation, -40_000)]
    [DataRow("hue", "21600000", ColorTransformKind.Hue, 21_600_000)]
    [DataRow("hue", "-60000", ColorTransformKind.Hue, -60_000)]
    [DataRow("hue", "32400000", ColorTransformKind.Hue, 32_400_000)]
    public void OutOfRangeValue_IsStoredAsReadWithoutADiagnostic(string element, string text, ColorTransformKind kind, int units)
    {
        ColorSpec spec = Read("<a:" + element + " val=\"" + text + "\"/>");
        ColorTransform transform = spec.Transforms.Single();
        Assert.AreEqual(kind, transform.Kind);
        Assert.AreEqual(units, transform.Value);
        Assert.IsFalse(transform.IsInSchemaRange);
    }

    [TestMethod]
    public void ValueBeyondInt32_IsClampedToInt32WithPs0411()
    {
        using Harness h = new(Red("<a:alpha val=\"3000000000\"/><a:satOff val=\"-3000000000\"/>"));
        ColorSpec spec = h.Read();
        Assert.AreEqual(int.MaxValue, spec.Transforms[0].Value);
        Assert.AreEqual(int.MinValue, spec.Transforms[1].Value);
        h.Sink.AssertCount("PS0411", 1);
    }

    // ---- missing or invalid val (SR-CORE-025) -----------------------------------------------------------------------------------------

    [TestMethod]
    public void InvalidValue_IsKeptAsAnOpaqueChildAtItsPositionWithPs0410()
    {
        using Harness h = new(Red("<a:alpha val=\"50000\"/><a:lumMod val=\"abc\"/><a:tint val=\"10000\"/>"));
        ColorSpec spec = h.Read();

        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Alpha, 50_000), new ColorTransform(ColorTransformKind.Tint, 10_000) },
            spec.Transforms.ToArray());
        OpaqueChild child = spec.OpaqueChildren.Single();
        Assert.AreEqual(1, child.Index);
        var kept = XElement.Parse(child.Xml);
        Assert.AreEqual(XName.Get("lumMod", A), kept.Name);
        Assert.AreEqual("abc", (string?)kept.Attribute("val"));

        Diagnostic diagnostic = h.Sink.Only("PS0410");
        Assert.AreEqual(1, h.Sink.Diagnostics.Count);
        Assert.AreEqual(SlidePart, diagnostic.Location!.PartName);
        Assert.AreEqual("a:root/a:solidFill/a:srgbClr/a:lumMod/@val", diagnostic.Location!.XmlPath);
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    [TestMethod]
    [DataRow("<a:satMod/>")]
    [DataRow("<a:satMod val=\"\"/>")]
    [DataRow("<a:satMod val=\"  \"/>")]
    [DataRow("<a:satMod other=\"5\"/>")]
    public void MissingValue_IsKeptAsAnOpaqueChildWithPs0410(string element)
    {
        using Harness h = new(Red("<a:tint val=\"1000\"/>" + element));
        ColorSpec spec = h.Read();
        Assert.AreEqual(ColorTransformKind.Tint, spec.Transforms.Single().Kind);
        OpaqueChild child = spec.OpaqueChildren.Single();
        Assert.AreEqual(1, child.Index);
        Assert.AreEqual(XName.Get("satMod", A), XElement.Parse(child.Xml).Name);
        _ = h.Sink.Only("PS0410");
    }

    [TestMethod]
    [DataRow("hue", "red")]
    [DataRow("hue", "1.5e3")]
    [DataRow("hueOff", "12 34")]
    [DataRow("alphaMod", "50%%")]
    [DataRow("tint", "0x10")]
    public void InvalidValueOfEachType_IsNotATransform(string element, string text)
    {
        using Harness h = new(Red("<a:" + element + " val=\"" + text + "\"/>"));
        ColorSpec spec = h.Read();
        Assert.AreEqual(0, spec.Transforms.Count);
        Assert.AreEqual(1, spec.OpaqueChildren.Count);
        Assert.AreEqual(0, spec.OpaqueChildren[0].Index);
        h.Sink.AssertCount("PS0410", 1);
    }

    [TestMethod]
    public void InvalidFirstTransform_IsKeptAtIndexZeroAndInvalidLastAtTheTransformCount()
    {
        ColorSpec first;
        using (Harness h = new(Red("<a:lumMod val=\"x\"/><a:lumOff val=\"1000\"/>")))
        {
            first = h.Read();
        }

        Assert.AreEqual(0, first.OpaqueChildren.Single().Index);
        Assert.AreEqual(1, first.Transforms.Count);

        ColorSpec last;
        using (Harness h = new(Red("<a:lumOff val=\"1000\"/><a:lumMod val=\"x\"/>")))
        {
            last = h.Read();
        }

        Assert.AreEqual(1, last.OpaqueChildren.Single().Index);
        Assert.AreEqual(1, last.Transforms.Count);
    }

    [TestMethod]
    public void SeveralInvalidTransforms_AreKeptInOrderWithTheirIndexes()
    {
        using Harness h = new(Red("<a:alpha val=\"q\"/><a:alpha val=\"1000\"/><a:lumMod val=\"r\"/><a:lumMod val=\"s\"/><a:gray/><a:hue val=\"t\"/>"));
        ColorSpec spec = h.Read();
        Assert.AreEqual(2, spec.Transforms.Count);
        CollectionAssert.AreEqual(s_severalIndexes, spec.OpaqueChildren.Select(c => c.Index).ToArray());
        CollectionAssert.AreEqual(
            s_severalNames,
            spec.OpaqueChildren.Select(c => XElement.Parse(c.Xml).Name.LocalName).ToArray());

        // The value reader reports a fault once per part and attribute name (FR-DIA-042).
        h.Sink.AssertCount("PS0410", 1);
    }

    [TestMethod]
    public void InvalidTransformWithContent_KeepsTheContentInTheRawXml()
    {
        using Harness h = new(Red("<a:lumMod val=\"bad\"><a:ext uri=\"u\">text</a:ext></a:lumMod><a:tint val=\"1000\"/>"));
        ColorSpec spec = h.Read();
        var kept = XElement.Parse(spec.OpaqueChildren.Single().Xml);
        Assert.AreEqual("bad", (string?)kept.Attribute("val"));
        Assert.AreEqual("text", kept.Element(XName.Get("ext", A))!.Value);
        Assert.AreEqual(ColorTransformKind.Tint, spec.Transforms.Single().Kind);
        Assert.AreEqual("EndElement:solidFill", h.Position());
    }

    // ---- what is not a transform ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ElementsThatAreNotTransforms_AreNotTransformsAndDoNotMoveTheIndex()
    {
        using Harness h = new(Red(
            "<a:tint val=\"1000\"/>"
            + "<b:lumMod xmlns:b=\"urn:example\" val=\"5\"/>"
            + "<a:LumMod val=\"6\"/>"
            + "<a:extLst><a:ext uri=\"u\"><a:lumMod val=\"7\"/></a:ext></a:extLst>"
            + "<a:shade val=\"2000\"/>"));
        ColorSpec spec = h.Read();
        CollectionAssert.AreEqual(
            new[] { new ColorTransform(ColorTransformKind.Tint, 1_000), new ColorTransform(ColorTransformKind.Shade, 2_000) },
            spec.Transforms.ToArray());

        // The three elements are kept as opaque children (T04.07.03) in front of the transform that follows them, whose index they do not change.
        CollectionAssert.AreEqual(s_threeAtIndexOne, spec.OpaqueChildren.Select(c => c.Index).ToArray());
        CollectionAssert.AreEqual(
            new[] { XName.Get("lumMod", "urn:example"), XName.Get("LumMod", A), XName.Get("extLst", A) },
            spec.OpaqueChildren.Select(c => XElement.Parse(c.Xml).Name).ToArray());

        // The only diagnostic is the one of the markup-compatibility layer for the foreign namespace; the reader adds none.
        _ = h.Sink.Only("PS0653");
        Assert.AreEqual(1, h.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void TransformWithoutAValue_IgnoresAValAttributeAsAValueAndKeepsItAsAnOpaqueAttribute()
    {
        // a:comp has no val; an attribute on it does not make it a different transform, and SR-CORE-021 has the attribute kept (T04.07.03).
        ColorSpec spec = Read("<a:comp val=\"123\"/>");
        ColorTransform transform = spec.Transforms.Single();
        Assert.AreEqual(ColorTransformKind.Complement, transform.Kind);
        Assert.AreEqual(0, transform.Value);
        Assert.AreEqual(new OpaqueAttribute(0, null, "val", "123"), spec.OpaqueAttributes.Single());
    }
}
