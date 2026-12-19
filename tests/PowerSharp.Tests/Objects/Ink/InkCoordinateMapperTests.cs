// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.InkML;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects;

/// <summary>
/// Tests of <see cref="InkCoordinateMapper"/> (T15.12.04, FR-MED-183): channel units, resolutions, orientation, canvas transforms, the inverse mapping,
/// pressure and time, the local box and the frame mapping. Lengths are written as EMU worked out by hand: 1 cm is 360,000 EMU, 1 mm 36,000, 1 in 914,400,
/// 1 pt 12,700, 1 pc 152,400 and 1 m 36,000,000. The values do not come from the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-183")]
public sealed class InkCoordinateMapperTests
{
    private const string Ns = "http://www.w3.org/2003/InkML";
    private const string Part = "/ppt/ink/ink1.xml";

    // ---- fixtures

    private static InkChannel Channel(
        string name,
        string? units = null,
        InkChannelType type = InkChannelType.Decimal,
        InkChannelOrientation orientation = InkChannelOrientation.Positive,
        double? min = null,
        double? max = null,
        bool intermittent = false)
    {
        return new InkChannel(null, name, type, null, min, max, orientation, null, units, intermittent, null);
    }

    private static InkTraceFormat Format(params InkChannel[] channels)
    {
        return new InkTraceFormat { Channels = channels };
    }

    private static InkChannelProperty Resolution(string channel, string value, string? units)
    {
        double? number = double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) ? parsed : null;
        return new InkChannelProperty(channel, "resolution", value, number, units);
    }

    private static InkSource Source(params InkChannelProperty[] properties)
    {
        return new InkSource { ChannelProperties = properties };
    }

    private static InkCanvas CanvasOf(string? unitsX, string? unitsY, InkChannelOrientation orientation = InkChannelOrientation.Positive)
    {
        InkTraceFormat format = Format(Channel("X", unitsX, orientation: orientation), Channel("Y", unitsY, orientation: orientation));
        return new InkCanvas { TraceFormat = format, EffectiveTraceFormat = format };
    }

    private static InkMatrix Matrix(params double[][] rows)
    {
        return new InkMatrix(null, rows, false, false, null);
    }

    private static InkMapping AffineMapping(InkMatrix matrix, params InkBind[] binds)
    {
        return new InkMapping { Type = InkMappingType.Affine, Affine = matrix, Binds = binds };
    }

    private static InkCanvasTransform Transform(params InkMapping[] mappings)
    {
        return new InkCanvasTransform { Mappings = mappings };
    }

    private static InkMappedTrace MapText(InkCoordinateMapper mapper, string text, InkTraceFormat format)
    {
        return mapper.Map(TraceDataDecoder.Decode(text, format));
    }

    // The first point of "x y" under a mapper made of the parts, as EMU.
    private static (long X, long Y) First(InkMappedTrace trace)
    {
        Assert.IsGreaterThanOrEqualTo(1, trace.Points.Count);
        return (trace.Points[0].X.Emu, trace.Points[0].Y.Emu);
    }

    private static InkCoordinateMapper MapperXY(
        string? units = "mm",
        InkSource? source = null,
        InkCanvas? canvas = null,
        InkCanvasTransform? transform = null,
        InkDocument? document = null)
    {
        return InkCoordinateMapper.Create(Format(Channel("X", units), Channel("Y", units)), source, canvas, transform, document);
    }

    private static InkTraceFormat XY(string? units = "mm")
    {
        return Format(Channel("X", units), Channel("Y", units));
    }

    // ---- a document as Microsoft 365 writes it

    private const string OfficeContext =
        "<definitions><context xml:id=\"ctx0\"><inkSource xml:id=\"src0\"><traceFormat>"
        + "<channel name=\"X\" type=\"integer\" max=\"32767\" units=\"cm\"/>"
        + "<channel name=\"Y\" type=\"integer\" max=\"32767\" units=\"cm\"/>"
        + "<channel name=\"F\" type=\"integer\" max=\"1023\" units=\"dev\"/>"
        + "</traceFormat><channelProperties>"
        + "<channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>"
        + "<channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>"
        + "<channelProperty channel=\"F\" name=\"resolution\" value=\"0\" units=\"1/dev\"/>"
        + "</channelProperties></inkSource></context></definitions>";

    private static (InkDocument Document, IReadOnlyList<InkMappedTrace> Mapped) ReadAndMap(string body)
    {
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<ink xmlns=\"" + Ns + "\">" + body + "</ink>";
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        InkDocument? document = InkMLReader.Read(stream, scope, Part);
        Assert.IsNotNull(document);
        IReadOnlyList<InkTraceData>? decoded = TraceDataDecoder.DecodeAll(document, scope, Part);
        Assert.IsNotNull(decoded);
        Assert.AreEqual(0, sink.Count);
        return (document, InkCoordinateMapper.MapAll(decoded, document));
    }

    [TestMethod]
    public void MicrosoftLayout_ResolutionOf1000PerCentimetre_GivesTenthsOfAMillimetreInEmu()
    {
        // 1000 numbers per cm: 10 -> 0.01 cm = 3,600 EMU; 20 -> 7,200; 11 -> 3,960; 21 -> 7,560; 12 -> 4,320; 22 -> 7,920; "1 2" -> 360 and 720.
        (_, IReadOnlyList<InkMappedTrace> mapped) = ReadAndMap(
            OfficeContext
            + "<trace contextRef=\"#ctx0\">10 20 300, 11 21 310, 12 22 320</trace>"
            + "<trace contextRef=\"#ctx0\">1 2 3</trace>");

        Assert.HasCount(2, mapped);
        InkMappedTrace first = mapped[0];
        Assert.AreEqual(InkMappingIssues.None, first.Issues);
        Assert.AreEqual(0, first.DroppedPoints);
        CollectionAssert.AreEqual(new long[] { 3_600, 3_960, 4_320 }, first.Points.Select(p => p.X.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 7_200, 7_560, 7_920 }, first.Points.Select(p => p.Y.Emu).ToArray());
        CollectionAssert.AreEqual(new float?[] { 300f, 310f, 320f }, first.Points.Select(p => p.Pressure).ToArray());
        Assert.IsTrue(first.Points.All(p => p.Time is null));
        Assert.AreEqual((360L, 720L), First(mapped[1]));
    }

    [TestMethod]
    public void MicrosoftLayout_PressureKeepsTheRawValueAndNormalizesWithTheChannelMax()
    {
        var mapper = InkCoordinateMapper.Create(
            Format(Channel("X", "cm", InkChannelType.Integer), Channel("Y", "cm", InkChannelType.Integer), Channel("F", "dev", InkChannelType.Integer, max: 1023)),
            null,
            null,
            null);

        Assert.IsTrue(mapper.Pressure.IsKnown);
        Assert.AreEqual(0.5, mapper.Pressure.Normalize(511.5), 1e-12);
        Assert.AreEqual(0.0, mapper.Pressure.Normalize(0));
        Assert.AreEqual(1.0, mapper.Pressure.Normalize(1023));
        Assert.AreEqual(1.0, mapper.Pressure.Normalize(5000), "above the maximum is clamped");
        Assert.AreEqual(0.0, mapper.Pressure.Normalize(-3), "below the minimum is clamped");
        Assert.AreEqual(0.5, mapper.Pressure.Normalize(double.NaN), "unknown pressure leaves the brush width unchanged");
        Assert.AreEqual(InkMappingIssues.None, mapper.Issues);
    }

    // ---- units and resolutions

    [TestMethod]
    [DataRow("1/cm", "100", "250", 900_000L)] // 2.5 cm
    [DataRow("1/in", "5000", "2500", 457_200L)] // 0.5 in, the example of the Recommendation
    [DataRow("1/mm", "10", "25", 90_000L)] // 2.5 mm
    [DataRow("1/pt", "4", "8", 25_400L)] // 2 pt
    [DataRow("1/m", "100", "50", 18_000_000L)] // 0.5 m
    [DataRow("1/pc", "2", "6", 457_200L)] // 3 pc
    [DataRow("mm", "0.1", "5", 18_000L)] // a step of 0.1 mm, 5 steps
    [DataRow("in", "0.001", "1000", 914_400L)] // a step of 1/1000 in, 1000 steps
    [DataRow(" 1/ cm ", "1000", "500", 180_000L)] // white space in the unit
    public void Resolution_InLengthUnits_ScalesTheNumbers(string units, string value, string raw, long expected)
    {
        InkCoordinateMapper mapper = MapperXY("dev", Source(Resolution("X", value, units), Resolution("Y", value, units)));

        InkMappedTrace trace = MapText(mapper, raw + " " + raw, XY("dev"));

        Assert.AreEqual((expected, expected), First(trace));
        Assert.AreEqual(InkScaleSource.Resolution, mapper.ScaleX.Source);
        Assert.AreEqual(InkMappingIssues.None, trace.Issues);
    }

    [TestMethod]
    [DataRow("mm", "25.4", 914_400L)]
    [DataRow("cm", "1.5", 540_000L)]
    [DataRow("in", "2", 1_828_800L)]
    [DataRow("pt", "72", 914_400L)]
    [DataRow("pc", "6", 914_400L)]
    [DataRow("m", "0.01", 360_000L)]
    public void ChannelUnits_WithoutResolution_ScaleTheNumbers(string units, string raw, long expected)
    {
        InkCoordinateMapper mapper = MapperXY(units);

        InkMappedTrace trace = MapText(mapper, raw + " " + raw, XY(units));

        Assert.AreEqual((expected, expected), First(trace));
        Assert.AreEqual(InkScaleSource.ChannelUnits, mapper.ScaleY.Source);
        Assert.AreEqual(InkMappingIssues.None, trace.Issues);
    }

    [TestMethod]
    [DataRow((string?)null)]
    [DataRow("dev")]
    [DataRow("em")]
    [DataRow("%")]
    [DataRow("furlong")]
    public void ChannelWithoutALengthUnit_AssumesMillimetres_AndSaysSo(string? units)
    {
        InkCoordinateMapper mapper = MapperXY(units);

        InkMappedTrace trace = MapText(mapper, "10 20", XY(units));

        Assert.AreEqual((360_000L, 720_000L), First(trace));
        Assert.AreEqual(InkScaleSource.DefaultUnits, mapper.ScaleX.Source);
        Assert.AreEqual(InkMappingIssues.DefaultUnitsAssumed, trace.Issues);
    }

    [TestMethod]
    [DataRow("0", "1/cm")] // zero
    [DataRow("-5", "1/cm")] // negative
    [DataRow("abc", "1/cm")] // not a number
    [DataRow("NaN", "1/cm")]
    [DataRow("Infinity", "1/cm")]
    [DataRow("1000", "1/dev")] // not a length
    [DataRow("1000", "dev")]
    [DataRow("1000", (string?)null)]
    [DataRow("1000", "1/furlong")]
    [DataRow("1E-320", "1/cm")] // so small that EMU per step overflows
    [DataRow("1E+320", "cm")] // overflows to infinity when parsed as written, so it is not a number either
    public void DegenerateResolution_IsIgnored_AndTheChannelUnitsApply(string value, string? units)
    {
        InkCoordinateMapper mapper = MapperXY("mm", Source(Resolution("X", value, units), Resolution("Y", value, units)));

        InkMappedTrace trace = MapText(mapper, "10 20", XY("mm"));

        Assert.AreEqual((360_000L, 720_000L), First(trace));
        Assert.AreEqual(InkScaleSource.ChannelUnits, mapper.ScaleX.Source);
        Assert.AreEqual(InkMappingIssues.ResolutionIgnored, trace.Issues);
    }

    [TestMethod]
    public void DegenerateResolution_WithoutUnits_FallsBackToMillimetres_WithBothFlags()
    {
        InkCoordinateMapper mapper = MapperXY(null, Source(Resolution("X", "0", "1/cm"), Resolution("Y", "0", "1/cm")));

        InkMappedTrace trace = MapText(mapper, "1 1", XY(null));

        Assert.AreEqual((36_000L, 36_000L), First(trace));
        Assert.AreEqual(InkMappingIssues.ResolutionIgnored | InkMappingIssues.DefaultUnitsAssumed, trace.Issues);
    }

    [TestMethod]
    public void ResolutionOfAnotherChannel_OrAnotherProperty_IsNotUsed()
    {
        var source = new InkSource
        {
            ChannelProperties =
            [
                Resolution("F", "1000", "1/cm"),
                new InkChannelProperty("X", "threshold", "1000", 1000, "1/cm"),
            ],
        };
        InkCoordinateMapper mapper = MapperXY("mm", source);

        Assert.AreEqual((360_000L, 360_000L), First(MapText(mapper, "10 10", XY("mm"))));
        Assert.AreEqual(InkMappingIssues.None, mapper.Issues);
    }

    [TestMethod]
    public void Resolution_WinsOverTheUnitsOfTheChannel()
    {
        InkCoordinateMapper mapper = MapperXY("mm", Source(Resolution("X", "10", "1/cm"), Resolution("Y", "10", "1/cm")));

        // 10 numbers per cm: 25 -> 2.5 cm, not 25 mm.
        Assert.AreEqual((900_000L, 900_000L), First(MapText(mapper, "25 25", XY("mm"))));
    }

    [TestMethod]
    public void NegativeOrientation_NegatesTheAxis()
    {
        InkTraceFormat format = Format(Channel("X", "mm", orientation: InkChannelOrientation.Negative), Channel("Y", "mm"));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        Assert.AreEqual((-360_000L, 360_000L), First(mapper.Map(TraceDataDecoder.Decode("10 10", format))));
        Assert.IsLessThan(0, mapper.ScaleX.EmuPerValue);
        Assert.IsGreaterThan(0, mapper.ScaleY.EmuPerValue);
    }

    // ---- canvas transforms

    [TestMethod]
    public void AffineTransform_ToACanvasWithoutALengthUnit_KeepsTheScaleOfTheTraceFormat()
    {
        // (10, 20) -> (2*10 + 100, 3*20 - 50) = (120, 10) numbers; at 1000 per cm that is 0.12 cm = 43,200 EMU and 0.01 cm = 3,600 EMU.
        InkCoordinateMapper mapper = MapperXY(
            "dev",
            Source(Resolution("X", "1000", "1/cm"), Resolution("Y", "1000", "1/cm")),
            canvas: InkCanvas.Default,
            transform: Transform(AffineMapping(Matrix([2, 0, 100], [0, 3, -50]))));

        InkMappedTrace trace = MapText(mapper, "10 20", XY("dev"));

        Assert.AreEqual((43_200L, 3_600L), First(trace));
        Assert.IsTrue(mapper.HasCanvasTransform);
        Assert.AreEqual(InkScaleSource.Resolution, mapper.ScaleX.Source);
        Assert.AreEqual(InkMappingIssues.None, trace.Issues);
    }

    [TestMethod]
    public void AffineTransform_ToACanvasInMillimetres_UsesTheUnitsOfTheCanvas()
    {
        // The same numbers (120, 10) are millimetres on the canvas: 120 mm = 4,320,000 EMU and 10 mm = 360,000 EMU; the resolution no longer applies.
        InkCoordinateMapper mapper = MapperXY(
            "dev",
            Source(Resolution("X", "1000", "1/cm"), Resolution("Y", "1000", "1/cm")),
            canvas: CanvasOf("mm", "mm"),
            transform: Transform(AffineMapping(Matrix([2, 0, 100], [0, 3, -50]))));

        InkMappedTrace trace = MapText(mapper, "10 20", XY("dev"));

        Assert.AreEqual((4_320_000L, 360_000L), First(trace));
        Assert.AreEqual(InkScaleSource.CanvasUnits, mapper.ScaleX.Source);
        Assert.AreEqual(InkMappingIssues.None, trace.Issues, "a canvas in millimetres makes the default-unit and resolution flags moot");
    }

    [TestMethod]
    public void AffineTransform_WithBinds_FollowsTheExampleOfTheRecommendation()
    {
        // (X, Y) -> (-Y, X + 200), columns bound 1 and 2: (30, 50) -> (-50, 230) mm = (-1,800,000, 8,280,000) EMU.
        InkMapping mapping = AffineMapping(
            Matrix([0, -1, 0], [1, 0, 200]),
            new InkBind("X", null, 1, null),
            new InkBind("Y", null, 2, null));
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(mapping));

        Assert.AreEqual((-1_800_000L, 8_280_000L), First(MapText(mapper, "30 50", XY("mm"))));
    }

    [TestMethod]
    public void AffineTransform_WithSourceBindsInReverseOrder_UsesTheTargetsOfTheSources()
    {
        // u = (Y, X), targets the same: Y' = Y + 5, X' = 2 X + 7. (3, 4) -> X' = 13, Y' = 9 mm = (468,000, 324,000) EMU.
        InkMapping mapping = AffineMapping(
            Matrix([1, 0, 5], [0, 2, 7]),
            new InkBind("Y", null, 1, null),
            new InkBind("X", null, 2, null));
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(mapping));

        Assert.AreEqual((468_000L, 324_000L), First(MapText(mapper, "3 4", XY("mm"))));
    }

    [TestMethod]
    public void AffineTransform_WithBindsCountedFromZero_IsUnderstood()
    {
        InkMapping mapping = AffineMapping(
            Matrix([0, -1, 0], [1, 0, 200]),
            new InkBind("X", null, 0, null),
            new InkBind("Y", null, 1, null));
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(mapping));

        Assert.AreEqual((-1_800_000L, 8_280_000L), First(MapText(mapper, "30 50", XY("mm"))));
    }

    [TestMethod]
    public void AffineTransform_WithTargetBinds_ReordersTheOutputs()
    {
        // Rows are (Y', X'): row 1 = X + 1, row 2 = Y + 2 targets Y' and X'. (10, 20) -> Y' = 11, X' = 22 mm.
        InkMapping mapping = AffineMapping(
            Matrix([1, 0, 1], [0, 1, 2]),
            new InkBind("X", null, 1, null),
            new InkBind("Y", null, 2, null),
            new InkBind(null, "Y", 1, null),
            new InkBind(null, "X", 2, null));
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(mapping));

        Assert.AreEqual((792_000L, 396_000L), First(MapText(mapper, "10 20", XY("mm"))));
    }

    [TestMethod]
    public void ProductTransform_CombinesTheMappingsOfTheAxes()
    {
        // X' = 2 X, Y' = 3 Y + 10: (4, 5) -> (8, 25) mm = (288,000, 900,000) EMU.
        InkMapping product = new()
        {
            Type = InkMappingType.Product,
            Children =
            [
                AffineMapping(Matrix([2, 0]), new InkBind("X", null, 1, null), new InkBind(null, "X", 1, null)),
                AffineMapping(Matrix([3, 10]), new InkBind("Y", null, 1, null), new InkBind(null, "Y", 1, null)),
            ],
        };
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(product));

        Assert.AreEqual((288_000L, 900_000L), First(MapText(mapper, "4 5", XY("mm"))));
        Assert.IsTrue(mapper.CanUnmap);
    }

    [TestMethod]
    public void IdentityTransform_ToACanvasWithoutAUnit_ChangesNothing()
    {
        InkCoordinateMapper mapper = MapperXY("mm", transform: Transform(new InkMapping { Type = InkMappingType.Identity }));

        Assert.AreEqual((360_000L, 360_000L), First(MapText(mapper, "10 10", XY("mm"))));
        Assert.IsTrue(mapper.HasCanvasTransform);
        Assert.AreEqual(InkScaleSource.ChannelUnits, mapper.ScaleX.Source);
    }

    [TestMethod]
    public void IdentityTransform_ToACanvasInCentimetres_ReadsTheNumbersAsCentimetres()
    {
        // The numbers are canvas coordinates after the transform; the canvas is in cm, so 10 means 10 cm, whatever the unit of the channel.
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("cm", "cm"), transform: Transform(new InkMapping { Type = InkMappingType.Identity }));

        Assert.AreEqual((3_600_000L, 3_600_000L), First(MapText(mapper, "10 10", XY("mm"))));
    }

    [TestMethod]
    public void NegativeOrientationOfTheCanvas_NegatesTheAxis_AfterATransform()
    {
        InkCoordinateMapper mapper = MapperXY(
            "mm",
            canvas: CanvasOf("mm", "mm", InkChannelOrientation.Negative),
            transform: Transform(new InkMapping { Type = InkMappingType.Identity }));

        Assert.AreEqual((-360_000L, -360_000L), First(MapText(mapper, "10 10", XY("mm"))));
    }

    [TestMethod]
    public void CanvasWithoutATransform_IsNotConsulted()
    {
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("cm", "cm"));

        Assert.AreEqual((360_000L, 360_000L), First(MapText(mapper, "10 10", XY("mm"))));
        Assert.IsFalse(mapper.HasCanvasTransform);
    }

    [TestMethod]
    public void UnsupportedTransforms_AreIgnored_AndReported()
    {
        InkMapping[] unsupported =
        [
            new InkMapping { Type = InkMappingType.Unknown },
            new InkMapping { Type = InkMappingType.MathMl, MathMl = "<math/>" },
            new InkMapping { Type = InkMappingType.Table, Table = Matrix([0, 0], [1, 1]) },
            new InkMapping { Type = InkMappingType.Affine }, // malformed: no matrix
            new InkMapping { Type = InkMappingType.Unknown, MappingRef = "#nothing" },
            AffineMapping(Matrix([1, 1, 0], [0, 1, 0]), new InkBind("X", null, 1, null), new InkBind("F", null, 2, null)), // X' depends on F
            AffineMapping(Matrix([1, 1, 0], [0, 1, 0]), new InkBind("X", null, 1, null), new InkBind("X", null, 7, null)), // column out of range
        ];

        foreach (InkMapping mapping in unsupported)
        {
            InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("cm", "cm"), transform: Transform(mapping));

            InkMappedTrace trace = MapText(mapper, "10 10", XY("mm"));

            Assert.AreEqual((360_000L, 360_000L), First(trace), mapping.Type.ToString());
            Assert.IsFalse(mapper.HasCanvasTransform);
            Assert.AreEqual(InkMappingIssues.TransformIgnored, trace.Issues);
            Assert.IsTrue(mapper.CanUnmap, "an ignored transform is the identity both ways");
        }
    }

    [TestMethod]
    public void TransformWithoutMappings_IsNoTransform()
    {
        InkCoordinateMapper mapper = MapperXY("mm", transform: Transform());

        Assert.IsFalse(mapper.HasCanvasTransform);
        Assert.AreEqual(InkMappingIssues.None, mapper.Issues);
    }

    [TestMethod]
    public void MappingRef_IsResolvedThroughTheDocument()
    {
        // Office-like context plus a canvasTransform that names a mapping of the definitions: (X, Y) -> (2 X, Y + 1000), at 1000 per cm.
        (_, IReadOnlyList<InkMappedTrace> mapped) = ReadAndMap(
            "<definitions>"
            + "<mapping xml:id=\"m1\" type=\"affine\"><bind source=\"X\" column=\"1\"/><bind source=\"Y\" column=\"2\"/><affine>2 0 0, 0 1 1000</affine></mapping>"
            + "<canvasTransform xml:id=\"ct1\"><mapping mappingRef=\"#m1\"/></canvasTransform>"
            + "<context xml:id=\"c1\" canvasTransformRef=\"#ct1\"><inkSource><traceFormat><channel name=\"X\" type=\"integer\"/><channel name=\"Y\" type=\"integer\"/></traceFormat>"
            + "<channelProperties><channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/><channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/></channelProperties></inkSource></context>"
            + "</definitions>"
            + "<trace contextRef=\"#c1\">500 250</trace>");

        // (1000, 1250) numbers at 1000 per cm = (1 cm, 1.25 cm) = (360,000, 450,000) EMU.
        Assert.AreEqual((360_000L, 450_000L), First(mapped[0]));
        Assert.AreEqual(InkMappingIssues.None, mapped[0].Issues);
    }

    // ---- inverse mapping

    [TestMethod]
    public void Unmap_WithoutATransform_ReturnsTheNumbersOfTheChannels()
    {
        InkCoordinateMapper mapper = MapperXY("dev", Source(Resolution("X", "1000", "1/cm"), Resolution("Y", "1000", "1/cm")));

        Assert.IsTrue(mapper.CanUnmap);
        Assert.IsTrue(mapper.TryUnmap(new Length(3_600), new Length(7_200), out double x, out double y));
        Assert.AreEqual(10.0, x, 1e-9);
        Assert.AreEqual(20.0, y, 1e-9);
    }

    [TestMethod]
    public void Unmap_Inverts_AnAffineTransform_AndNegativeOrientation()
    {
        // Forward: (X, Y) -> (2 X + 100, 3 Y - 50) mm, X negated by the canvas. (10, 20) -> (120, 10) -> (-4,320,000, 360,000) EMU.
        InkCoordinateMapper mapper = MapperXY(
            "dev",
            canvas: new InkCanvas { EffectiveTraceFormat = Format(Channel("X", "mm", orientation: InkChannelOrientation.Negative), Channel("Y", "mm")) },
            transform: Transform(AffineMapping(Matrix([2, 0, 100], [0, 3, -50]))));

        Assert.AreEqual((-4_320_000L, 360_000L), First(MapText(mapper, "10 20", XY("dev"))));
        Assert.IsTrue(mapper.CanUnmap);
        Assert.IsTrue(mapper.TryUnmap(new Length(-4_320_000), new Length(360_000), out double x, out double y));
        Assert.AreEqual(10.0, x, 1e-9);
        Assert.AreEqual(20.0, y, 1e-9);
    }

    [TestMethod]
    public void Unmap_UsesTheExplicitInverse_WhenTheTransformGivesOne()
    {
        // Forward X' = X + 1; the stated inverse is X = X' - 1 and Y = Y' (deliberately not computed from the forward matrix).
        InkMapping forward = AffineMapping(Matrix([1, 0, 1], [0, 1, 0]));
        InkMapping inverse = AffineMapping(Matrix([1, 0, -1], [0, 1, 0]));
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(forward, inverse));

        Assert.IsTrue(mapper.TryUnmap(new Length(72_000), new Length(36_000), out double x, out double y));
        Assert.AreEqual(1.0, x, 1e-9); // 2 mm - 1
        Assert.AreEqual(1.0, y, 1e-9);
    }

    [TestMethod]
    public void Forward_IsDerivedFromTheInverse_WhenOnlyTheInverseIsGiven()
    {
        // <mapping type="unknown"/> then the inverse X = (X' - 100) / 2: the forward map is X' = 2 X + 100.
        InkMapping inverse = AffineMapping(Matrix([0.5, 0, -50], [0, 1, 0]));
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(new InkMapping { Type = InkMappingType.Unknown }, inverse));

        Assert.IsTrue(mapper.HasCanvasTransform);
        // X' = 2 * 100 + 100 = 300 mm and Y' = 10 mm.
        Assert.AreEqual((10_800_000L, 360_000L), First(MapText(mapper, "100 10", XY("mm"))));
    }

    [TestMethod]
    public void SingularTransform_StillMapsForward_ButCanNotBeUnmapped()
    {
        // X' = X + Y, Y' = 2 X + 2 Y: the determinant is 0.
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(AffineMapping(Matrix([1, 1, 0], [2, 2, 0]))));

        InkMappedTrace trace = MapText(mapper, "1 2", XY("mm"));

        Assert.AreEqual((108_000L, 216_000L), First(trace));
        Assert.IsFalse(mapper.CanUnmap);
        Assert.AreEqual(InkMappingIssues.TransformNotInvertible, trace.Issues);
        Assert.IsFalse(mapper.TryUnmap(new Length(1), new Length(1), out double x, out double y));
        Assert.IsTrue(double.IsNaN(x));
        Assert.IsTrue(double.IsNaN(y));
    }

    [TestMethod]
    public void NearlySingularTransform_IsNotInverted()
    {
        // The determinant is 1e-12 against products of 1 (a tolerance of 2e-12): too small to tell from rounding error.
        InkCoordinateMapper mapper = MapperXY("mm", canvas: CanvasOf("mm", "mm"), transform: Transform(AffineMapping(Matrix([1, 1, 0], [1, 1 + 1e-12, 0]))));

        Assert.IsFalse(mapper.CanUnmap);
    }

    [TestMethod]
    public void Unmap_FailsWithoutPositionChannels_AndForUnrepresentableResults()
    {
        var noY = InkCoordinateMapper.Create(Format(Channel("X", "mm")), null, null, null);
        Assert.IsFalse(noY.CanUnmap);
        Assert.IsFalse(noY.TryUnmap(Length.Zero, Length.Zero, out _, out _));

        // A scale of 1e-300 EMU per number makes the inverse overflow.
        InkCoordinateMapper tiny = MapperXY("dev", Source(Resolution("X", "1E+300", "1/cm"), Resolution("Y", "1E+300", "1/cm")));
        Assert.IsFalse(tiny.TryUnmap(new Length(long.MaxValue / 2), Length.Zero, out _, out _));
    }

    [TestMethod]
    public void RoundTrip_ThroughMapAndUnmap_ReturnsTheNumbers_ForTransformedAndPlainTraces()
    {
        // Rotation by 90 degrees plus a shift and a scale; round trip within one number of the channel (rounding to EMU).
        InkTraceFormat format = Format(Channel("X", "dev", InkChannelType.Integer), Channel("Y", "dev", InkChannelType.Integer));
        InkSource source = Source(Resolution("X", "1000", "1/cm"), Resolution("Y", "1000", "1/cm"));
        var mapper = InkCoordinateMapper.Create(format, source, InkCanvas.Default, Transform(AffineMapping(Matrix([0, -2, 40], [3, 0, -20]))));

        InkMappedTrace trace = mapper.Map(TraceDataDecoder.Decode("100 200, -50 75, 3000 4000", format));

        Assert.HasCount(3, trace.Points);
        double[][] expected = [[100, 200], [-50, 75], [3000, 4000]];
        for (int i = 0; i < 3; i++)
        {
            Assert.IsTrue(mapper.TryUnmap(trace.Points[i].X, trace.Points[i].Y, out double x, out double y));
            Assert.AreEqual(expected[i][0], x, 0.01, "x " + i);
            Assert.AreEqual(expected[i][1], y, 0.01, "y " + i);
            Assert.AreEqual(expected[i][0], mapper.Quantize("X", x));
            Assert.AreEqual(expected[i][1], mapper.Quantize("Y", y));
        }
    }

    [TestMethod]
    public void Quantize_RoundsIntegerChannels_AndClampsToTheRange()
    {
        var mapper = InkCoordinateMapper.Create(
            Format(
                Channel("X", "cm", InkChannelType.Integer, max: 1920),
                Channel("Y", "cm", min: -1.5, max: 2.5),
                Channel("F", "dev", InkChannelType.Integer, min: 0.5, max: 1023.5)),
            null,
            null,
            null);

        Assert.AreEqual(3.0, mapper.Quantize("X", 2.5), "ties away from zero");
        Assert.AreEqual(-3.0, mapper.Quantize("X", -2.5));
        Assert.AreEqual(1920.0, mapper.Quantize("X", 5000.2));
        Assert.AreEqual(-100.0, mapper.Quantize("X", -100.4), "no lower limit");
        Assert.AreEqual(0.123456789, mapper.Quantize("Y", 0.123456789), "decimal channels keep their fraction");
        Assert.AreEqual(-1.5, mapper.Quantize("Y", -9));
        Assert.AreEqual(2.5, mapper.Quantize("Y", 9));
        Assert.AreEqual(1.0, mapper.Quantize("F", 0.0), "an integer channel with a fractional minimum clamps to the next whole number inside");
        Assert.AreEqual(1023.0, mapper.Quantize("F", 2000));
        Assert.IsTrue(double.IsNaN(mapper.Quantize("X", double.NaN)));
        Assert.IsTrue(double.IsNaN(mapper.Quantize("X", double.PositiveInfinity)));
        Assert.IsTrue(double.IsNaN(mapper.Quantize("Z", 1)), "no such channel");
        Assert.ThrowsExactly<ArgumentNullException>(() => mapper.Quantize(null!, 1));
    }

    // ---- unspecified values, clamping, missing channels

    [TestMethod]
    public void UnspecifiedPosition_DropsThePoint_AndKeepsTheOthersInOrder()
    {
        // Only intermittent channels may be unspecified (W3C InkML section 3.2.1), so X and Y are intermittent here.
        InkTraceFormat format = Format(Channel("X", "mm", intermittent: true), Channel("Y", "mm", intermittent: true));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        InkMappedTrace trace = MapText(mapper, "1 1, ? 2, 3 ?, 4 4", format);

        CollectionAssert.AreEqual(new long[] { 36_000, 144_000 }, trace.Points.Select(p => p.X.Emu).ToArray());
        Assert.AreEqual(2, trace.DroppedPoints);
        Assert.AreEqual(InkMappingIssues.PointsDropped, trace.Issues);
    }

    [TestMethod]
    public void MissingPositionChannel_GivesNoPoints()
    {
        InkTraceFormat format = Format(Channel("X", "mm"), Channel("F"));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        InkMappedTrace trace = mapper.Map(TraceDataDecoder.Decode("1 5, 2 6", format));

        Assert.IsEmpty(trace.Points);
        Assert.AreEqual(2, trace.DroppedPoints);
        Assert.IsTrue(trace.Issues.HasFlag(InkMappingIssues.PositionChannelMissing));
        Assert.IsFalse(mapper.CanUnmap);
    }

    [TestMethod]
    public void MapperOfOtherFormat_MissingXOrY_StillAnswers()
    {
        // The data's channels are looked up by name, so data without X is handled even by a mapper of an XY format.
        InkCoordinateMapper mapper = MapperXY("mm");
        InkTraceFormat other = Format(Channel("Y", "mm"), Channel("F"));

        InkMappedTrace trace = mapper.Map(TraceDataDecoder.Decode("1 5", other));

        Assert.IsEmpty(trace.Points);
        Assert.IsTrue(trace.Issues.HasFlag(InkMappingIssues.PositionChannelMissing));
    }

    [TestMethod]
    public void HugePosition_IsClampedToTheCoordinateRange_AndReported()
    {
        InkCoordinateMapper mapper = MapperXY("m");

        InkMappedTrace trace = MapText(mapper, "1E300 -1E300, 1 1", XY("m"));

        Assert.AreEqual(Length.MaxCoordinate.Emu, trace.Points[0].X.Emu);
        Assert.AreEqual(Length.MinCoordinate.Emu, trace.Points[0].Y.Emu);
        Assert.AreEqual(36_000_000L, trace.Points[1].X.Emu);
        Assert.AreEqual(InkMappingIssues.PositionsClamped, trace.Issues);
        Assert.AreEqual(0, trace.DroppedPoints);
    }

    [TestMethod]
    public void TransformOverflow_DropsThePoint()
    {
        InkCoordinateMapper mapper = MapperXY(
            "mm",
            canvas: CanvasOf("mm", "mm"),
            transform: Transform(AffineMapping(Matrix([1E300, 0, 0], [0, 1, 0]))));

        InkMappedTrace trace = MapText(mapper, "1E300 1, 1 1", XY("mm"));

        Assert.HasCount(1, trace.Points);
        Assert.AreEqual(1, trace.DroppedPoints);
        Assert.IsTrue(trace.Issues.HasFlag(InkMappingIssues.PointsDropped));
    }

    [TestMethod]
    public void RoundsToTheNearestEmu_TiesAwayFromZero()
    {
        InkCoordinateMapper mapper = MapperXY("dev", Source(Resolution("X", "7", "1/in"), Resolution("Y", "2000000", "1/in")));

        // 1 step at 7 per inch = 914,400 / 7 = 130,628.571 EMU -> 130,629 and 2 steps -> 261,257.14 -> 261,257; at 2,000,000 per inch a step is 0.4572 EMU -> 0, and 3 steps are 1.3716 -> 1.
        InkMappedTrace trace = MapText(mapper, "1 1, -1 3, 2 -1", XY("dev"));

        CollectionAssert.AreEqual(new long[] { 130_629, -130_629, 261_257 }, trace.Points.Select(p => p.X.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 0, 1, 0 }, trace.Points.Select(p => p.Y.Emu).ToArray());

        // Exactly half an EMU rounds away from zero: 1 step at 1,828,800 per inch = 0.5 EMU.
        InkCoordinateMapper half = MapperXY("dev", Source(Resolution("X", "1828800", "1/in"), Resolution("Y", "1828800", "1/in")));
        InkMappedTrace tie = MapText(half, "1 -1", XY("dev"));
        Assert.AreEqual((1L, -1L), First(tie));
    }

    // ---- pressure and time

    [TestMethod]
    public void Pressure_NoChannel_IsNull_AndMissingOrNegativeValuesAreDefined()
    {
        InkCoordinateMapper plain = MapperXY("mm");
        Assert.IsTrue(MapText(plain, "1 1, 2 2", XY("mm")).Points.All(p => p.Pressure is null));
        Assert.AreEqual(InkMappingIssues.None, plain.Issues);

        InkTraceFormat format = Format(Channel("X", "mm"), Channel("Y", "mm"), Channel("F", max: 100, intermittent: true));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);
        InkMappedTrace trace = mapper.Map(TraceDataDecoder.Decode("1 1 50, 2 2 ?, 3 3 -4, 4 4 250.5", format));

        CollectionAssert.AreEqual(new float?[] { 50f, null, 0f, 250.5f }, trace.Points.Select(p => p.Pressure).ToArray());
        Assert.AreEqual(0.5, mapper.Pressure.Normalize(50), 1e-12);
    }

    [TestMethod]
    public void Pressure_WithoutAMaximum_IsTakenAsNormalized_AndReported()
    {
        InkTraceFormat format = Format(Channel("X", "mm"), Channel("Y", "mm"), Channel("F"));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        Assert.IsFalse(mapper.Pressure.IsKnown);
        Assert.AreEqual(InkMappingIssues.PressureRangeUnknown, mapper.Issues);
        Assert.AreEqual(0.25, mapper.Pressure.Normalize(0.25), 1e-12);
        Assert.AreEqual(1.0, mapper.Pressure.Normalize(700), "clamped");
    }

    [TestMethod]
    public void Pressure_OfANegativeOrientationChannel_IsInverted_AndUsesMin()
    {
        var pressure = new InkPressureScale(100, 300, IsInverted: true);

        Assert.AreEqual(0.75, pressure.Normalize(150), 1e-12); // (150 - 100) / 200 = 0.25 inverted
        Assert.AreEqual(0.0, pressure.Normalize(300));
        Assert.AreEqual(1.0, pressure.Normalize(100));
        Assert.IsFalse(default(InkPressureScale).IsKnown);
        Assert.AreEqual(0.5, default(InkPressureScale).Normalize(0.5));
        Assert.IsFalse(new InkPressureScale(5, 5, false).IsKnown);
        Assert.IsFalse(new InkPressureScale(0, double.PositiveInfinity, false).IsKnown);
    }

    [TestMethod]
    public void Time_IsRelativeToTheFirstSpecifiedValue_InMilliseconds()
    {
        InkTraceFormat format = Format(Channel("X", "mm"), Channel("Y", "mm"), Channel("T", "ms", InkChannelType.Integer, intermittent: true));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        InkMappedTrace trace = mapper.Map(TraceDataDecoder.Decode("1 1 ?, 1 1 1000, 2 2 1016, 3 3 ?, 4 4 1050", format));

        // The first specified T is 1000; the others are 0, 16 and 50 ms after it, in ticks of 100 ns.
        CollectionAssert.AreEqual(
            new TimeSpan?[] { null, TimeSpan.Zero, TimeSpan.FromTicks(160_000), null, TimeSpan.FromTicks(500_000) },
            trace.Points.Select(p => p.Time).ToArray());
        Assert.AreEqual(1.0, mapper.MillisecondsPerValue);
        Assert.AreEqual(InkMappingIssues.None, mapper.Issues);
    }

    [TestMethod]
    [DataRow("s", (string?)null, (string?)null, 1000.0)] // seconds
    [DataRow("ms", (string?)null, (string?)null, 1.0)]
    [DataRow((string?)null, (string?)null, (string?)null, 1.0)] // the default unit of T is the millisecond
    [DataRow("dev", "1", "1/dev", 1.0)] // Microsoft's device ticks: milliseconds assumed
    [DataRow("dev", "1000", "1/s", 1.0)] // 1000 per second
    [DataRow("dev", "10", "1/s", 100.0)]
    [DataRow("dev", "0.5", "s", 500.0)] // a step of half a second
    [DataRow("dev", "4", "ms", 4.0)]
    [DataRow("dev", "0", "1/s", 1.0)] // degenerate: ignored
    [DataRow("s", "-3", "1/ms", 1000.0)]
    public void Time_UnitsAndResolution_GiveMillisecondsPerNumber(string? units, string? resolution, string? resolutionUnits, double expected)
    {
        InkTraceFormat format = Format(Channel("X", "mm"), Channel("Y", "mm"), Channel("T", units));
        InkSource? source = resolution is null ? null : Source(Resolution("T", resolution, resolutionUnits));
        var mapper = InkCoordinateMapper.Create(format, source, null, null);

        Assert.AreEqual(expected, mapper.MillisecondsPerValue, 1e-9);
        Assert.AreEqual(2.0, mapper.UnmapTime(TimeSpan.FromTicks((long)(2 * expected * TimeSpan.TicksPerMillisecond))), 1e-9);
    }

    [TestMethod]
    public void Time_WithAnUnknownUnit_AssumesMilliseconds_AndSaysSo()
    {
        InkTraceFormat format = Format(Channel("X", "mm"), Channel("Y", "mm"), Channel("T", "dev"));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        Assert.AreEqual(InkMappingIssues.TimeUnitsAssumed, mapper.Issues);
        Assert.AreEqual(1.0, mapper.MillisecondsPerValue);
    }

    [TestMethod]
    public void Time_InSeconds_ConvertsToTicks()
    {
        InkTraceFormat format = Format(Channel("X", "mm"), Channel("Y", "mm"), Channel("T", "s"));
        var mapper = InkCoordinateMapper.Create(format, null, null, null);

        InkMappedTrace trace = mapper.Map(TraceDataDecoder.Decode("1 1 10, 2 2 10.25", format));

        Assert.AreEqual(TimeSpan.FromMilliseconds(250), trace.Points[1].Time);
    }

    // ---- many traces and contexts

    [TestMethod]
    public void MapAll_UsesTheContextOfEachTrace_InDocumentOrder()
    {
        // The first context is in millimetres, the second in centimetres with a resolution of 10 per cm.
        (_, IReadOnlyList<InkMappedTrace> mapped) = ReadAndMap(
            "<definitions>"
            + "<context xml:id=\"mm\"><traceFormat><channel name=\"X\" units=\"mm\"/><channel name=\"Y\" units=\"mm\"/></traceFormat></context>"
            + "<context xml:id=\"res\"><inkSource><traceFormat><channel name=\"X\" units=\"cm\"/><channel name=\"Y\" units=\"cm\"/></traceFormat>"
            + "<channelProperties><channelProperty channel=\"X\" name=\"resolution\" value=\"10\" units=\"1/cm\"/><channelProperty channel=\"Y\" name=\"resolution\" value=\"10\" units=\"1/cm\"/></channelProperties></inkSource></context>"
            + "</definitions>"
            + "<trace contextRef=\"#mm\">1 2</trace><trace contextRef=\"#res\">1 2</trace><trace contextRef=\"#mm\">3 4</trace>");

        Assert.HasCount(3, mapped);
        Assert.AreEqual((36_000L, 72_000L), First(mapped[0]));
        Assert.AreEqual((36_000L, 72_000L), First(mapped[1])); // 1 / 10 cm = 1 mm
        Assert.AreEqual((108_000L, 144_000L), First(mapped[2]));
    }

    [TestMethod]
    public void Document_WithoutAnyDefinitions_UsesTheDefaultTraceFormatInMillimetres()
    {
        // The default trace format has no units: millimetres are assumed and reported.
        (_, IReadOnlyList<InkMappedTrace> mapped) = ReadAndMap("<trace>1 2, 3 4</trace>");

        CollectionAssert.AreEqual(new long[] { 36_000, 108_000 }, mapped[0].Points.Select(p => p.X.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 72_000, 144_000 }, mapped[0].Points.Select(p => p.Y.Emu).ToArray());
        Assert.AreEqual(InkMappingIssues.DefaultUnitsAssumed, mapped[0].Issues);
    }

    [TestMethod]
    public void DataWithoutATrace_UsesTheDefaultContext()
    {
        InkTraceData data = TraceDataDecoder.Decode("1 1", InkTraceFormat.Default);

        IReadOnlyList<InkMappedTrace> mapped = InkCoordinateMapper.MapAll([data]);

        Assert.HasCount(1, mapped);
        Assert.AreEqual((36_000L, 36_000L), First(mapped[0]));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => InkCoordinateMapper.Create((InkContext)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkCoordinateMapper.Create(null!, null, null, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkCoordinateMapper.MapAll(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MapperXY().Map(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkBounds.Compute((IEnumerable<IReadOnlyList<InkPoint>>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkBounds.Compute((IEnumerable<InkTrace>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkFrameRule.For(null!));
    }

    // ---- local box and frame

    private static InkPoint Point(long x, long y)
    {
        return new(new Length(x), new Length(y), null, null);
    }

    [TestMethod]
    public void Bounds_AreTheBoxOfAllPoints()
    {
        // x from -500 to 1000, y from 0 to 2000. The pen is not in it.
        var expected = new InkBounds(new Length(-500), Length.Zero, new Length(1_500), new Length(2_000));

        Assert.AreEqual(expected, InkBounds.Compute([[Point(0, 0), Point(1000, 2000)], [Point(-500, 300)]]));
        Assert.AreEqual(expected, InkBounds.Compute(
        [
            new InkTrace("a", Pen(width: 100, height: 100), [Point(0, 0), Point(1000, 2000)], null, null),
            new InkTrace("b", Pen(width: 200, height: 400), [Point(-500, 300)], null, null),
        ]));
        Assert.IsNull(InkBounds.Compute(Array.Empty<IReadOnlyList<InkPoint>>()));
        Assert.IsNull(InkBounds.Compute([Array.Empty<InkPoint>()]));
    }

    [TestMethod]
    public void FrameRule_HasTheSmallestBrushWidth()
    {
        InkTrace[] traces =
        [
            new InkTrace("a", Pen(width: 300, height: 50), [Point(0, 0)], null, null),
            new InkTrace("b", Pen(width: 200, height: 400), [Point(0, 0)], null, null),
        ];

        Assert.AreEqual(new InkFrameRule(360, 360, new Length(200)), InkFrameRule.For(traces), "a height never counts");
        Assert.AreEqual(new InkFrameRule(3_600, 90, new Length(200)), InkFrameRule.For(traces, 3_600, 90));
        Assert.AreEqual(Length.Zero, InkFrameRule.For([]).SmallestBrushWidth);
    }

    // Measured with PowerPoint 16.0 (build 20625): ink parts made for this, exported at 2,000 EMU for a pixel. The spans are the length and the height of the center lines of the strokes
    // as drawn: the size of the black pixels less the pen. Each edge is uncertain by a pixel; the deck and the numbers are described in open question 6 of chapter 15.
    [TestMethod]
    [DataRow(3_999_600L, 599_760L, 36_000L, 360.0, -36_000L, 0L, 3_964_000, 600_000, DisplayName = "pen 0.1 cm, frame one pen smaller: scaled")]
    [DataRow(3_999_600L, 599_760L, 36_000L, 360.0, -35_640L, 0L, 4_000_000, 600_000, DisplayName = "pen 0.1 cm, one step less: not scaled")]
    [DataRow(3_999_600L, 599_760L, 36_000L, 360.0, 0L, 0L, 4_000_000, 600_000, DisplayName = "pen 0.1 cm, frame of the points")]
    [DataRow(3_999_600L, 599_760L, 36_000L, 360.0, 36_000L, 36_000L, 4_000_000, 600_000, DisplayName = "pen 0.1 cm, frame of the strokes: not scaled")]
    [DataRow(3_999_600L, 599_760L, 36_000L, 360.0, 36_360L, 0L, 4_000_000, 600_000, DisplayName = "pen 0.1 cm, one pen and a step larger: not scaled")]
    [DataRow(3_999_600L, 599_760L, 36_000L, 360.0, 36_540L, 0L, 4_036_000, 600_000, DisplayName = "pen 0.1 cm, half a step more: scaled")]
    [DataRow(3_999_600L, 599_760L, 180_000L, 360.0, -180_000L, 0L, 3_820_000, 600_000, DisplayName = "pen 0.5 cm, frame one pen smaller: scaled")]
    [DataRow(3_999_600L, 599_760L, 180_000L, 360.0, -179_640L, 0L, 4_000_000, 600_000, DisplayName = "pen 0.5 cm, one step less: not scaled")]
    [DataRow(3_999_600L, 599_760L, 180_000L, 360.0, 180_360L, 0L, 4_000_000, 600_000, DisplayName = "pen 0.5 cm, one pen and a step larger: not scaled")]
    [DataRow(3_999_600L, 599_760L, 180_000L, 360.0, 180_540L, 0L, 4_180_000, 600_000, DisplayName = "pen 0.5 cm, half a step more: scaled")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, 0L, -72_000L, 4_000_000, 528_000, DisplayName = "Y one pen smaller: scaled")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, 0L, 72_720L, 3_998_000, 672_000, DisplayName = "Y one pen and two steps larger: scaled")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, 36_000L, 144_000L, 4_036_000, 744_000, DisplayName = "Y two pens larger: X is scaled too")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, 144_000L, -28_800L, 4_142_000, 572_000, DisplayName = "X two pens larger: Y is scaled too")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, 36_000L, -144_000L, 4_036_000, 456_000, DisplayName = "Y two pens smaller: X is scaled too")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, -3_999_600L, 0L, 4_000_000, 600_000, DisplayName = "a frame without width: not scaled")]
    [DataRow(3_999_600L, 599_760L, 72_000L, 360.0, 400_000L, -599_760L, 4_000_000, 600_000, DisplayName = "a frame without height: not scaled")]
    [DataRow(3_999_600L, 0L, 72_000L, 360.0, 216_000L, 216_000L, 4_216_000, 0, DisplayName = "a horizontal line stays on the top edge")]
    [DataRow(360L, 0L, 180_000L, 360.0, 3_999_240L, 599_760L, 2_000_000, 0, DisplayName = "two points a step apart reach half of the frame")]
    [DataRow(3_600L, 0L, 180_000L, 3_600.0, 1_996_200L, 599_760L, 1_000_000, 0, DisplayName = "100 per cm: the step is the one of the channel")]
    [DataRow(2_001_600L, 601_200L, 72_000L, 3_600.0, 0L, 0L, 1_998_000, 598_000, DisplayName = "100 per cm: scaled even by a frame of the points")]
    [DataRow(2_001_600L, 601_200L, 72_000L, 3_600.0, 72_000L, 0L, 2_070_000, 598_000, DisplayName = "100 per cm: scaled by a frame one pen larger")]
    [DataRow(1_999_980L, 600_030L, 72_000L, 90.0, 36_000L, 0L, 2_036_000, 600_000, DisplayName = "4,000 per cm: scaled by a frame half a pen larger")]
    public void FrameMapping_DrawsWhatPowerPointDraws(long width, long height, long pen, double step, long extraWidth, long extraHeight, double drawnWidth, double drawnHeight)
    {
        var bounds = new InkBounds(new Length(360_000), new Length(720_000), new Length(width), new Length(height));
        var mapping = InkFrameMapping.Create(bounds, new Length(width + extraWidth), new Length(height + extraHeight), new InkFrameRule(step, step, new Length(pen)));

        Assert.AreEqual((0.0, 0.0), mapping.ToFrame(bounds.Left, bounds.Top), "The first point is on the corner of the frame.");
        (double x, double y) = mapping.ToFrame(new Length(360_000 + width), new Length(720_000 + height));
        Assert.AreEqual(drawnWidth, x, 2_000);
        Assert.AreEqual(drawnHeight, y, 2_000);
    }

    [TestMethod]
    public void FrameMapping_ScalesThePointsOntoTheFrame_AndBack()
    {
        // With the step the box is 1,600 by 2,100.
        var bounds = new InkBounds(new Length(-550), new Length(-50), new Length(1_240), new Length(1_740));
        var mapping = InkFrameMapping.Create(bounds, new Length(3_200), new Length(1_050), new InkFrameRule(360, 360, new Length(100)));

        Assert.AreEqual(new InkFrameMapping(-550, -50, 2.0, 0.5, 3_200, 1_050), mapping);
        Assert.AreEqual((1_100.0, 250.0), mapping.ToFrame(new Length(0), new Length(450)));

        Assert.IsTrue(mapping.TryToLocal(1_100, 250, out Length x, out Length y));
        Assert.AreEqual((0L, 450L), (x.Emu, y.Emu));
        Assert.IsTrue(mapping.TryToLocal(3_201, 0, out x, out _));
        Assert.AreEqual(1_051L, x.Emu, "3,201 / 2 = 1,600.5 - 550 = 1,050.5 rounds away from zero");
        Assert.IsFalse(mapping.TryToLocal(double.NaN, 1, out _, out _));
        Assert.IsFalse(mapping.TryToLocal(1e300, 1, out _, out _));
        Assert.IsFalse((mapping with { ScaleY = 0 }).TryToLocal(1, 1, out x, out y));
        Assert.AreEqual((0L, 0L), (x.Emu, y.Emu));
    }

    [TestMethod]
    public void FrameMapping_WithoutScale_HasTheSizeOfTheInk()
    {
        var bounds = new InkBounds(Length.Zero, Length.Zero, new Length(72_000), Length.Zero);
        var rule = new InkFrameRule(360, 360, new Length(18_000));

        Assert.AreEqual(new InkFrameMapping(0, 0, 1, 1, 72_360, 360), InkFrameMapping.Create(bounds, new Length(90_000), new Length(18_000), rule));
        Assert.AreEqual(new InkFrameMapping(0, 0, 1, 1, 72_360, 360), InkFrameMapping.Create(bounds, new Length(-5), new Length(500_000), rule));
        Assert.AreEqual(new InkFrameMapping(0, 0, 2, 1, 144_720, 500_000), InkFrameMapping.Create(bounds, new Length(144_720), new Length(500_000), rule));
    }

    [TestMethod]
    public void Steps_AreTheWholeNumbersOfTheChannels()
    {
        Assert.AreEqual((360.0, 360.0), StepsOf("integer", "<channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/><channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>"));
        Assert.AreEqual((90.0, 3_600.0), StepsOf("integer", "<channelProperty channel=\"X\" name=\"resolution\" value=\"4000\" units=\"1/cm\"/><channelProperty channel=\"Y\" name=\"resolution\" value=\"100\" units=\"1/cm\"/>"));
        Assert.AreEqual((360_000.0, 360_000.0), StepsOf("integer", string.Empty), "whole centimetres");
        Assert.AreEqual((0.0, 0.0), StepsOf("decimal", string.Empty), "decimals have no smallest step");
    }

    private static (double X, double Y) StepsOf(string type, string properties)
    {
        (_, IReadOnlyList<InkMappedTrace> mapped) = ReadAndMap(
            "<definitions><context xml:id=\"c\"><inkSource xml:id=\"s\"><traceFormat><channel name=\"X\" type=\"" + type + "\" units=\"cm\"/><channel name=\"Y\" type=\"" + type + "\" units=\"cm\"/></traceFormat>"
            + (properties.Length > 0 ? "<channelProperties>" + properties + "</channelProperties>" : string.Empty)
            + "</inkSource></context></definitions><trace contextRef=\"#c\">1 2</trace>");
        return InkCoordinateMapper.Create(mapped[0].Data.Trace!.Context).Steps;
    }

    [TestMethod]
    public void MovingTheFrame_DoesNotChangeTheLocalCoordinates()
    {
        // Invariant 6 of section 3.3: the points are local; a resize only changes the frame mapping.
        (_, IReadOnlyList<InkMappedTrace> mapped) = ReadAndMap(OfficeContext + "<trace contextRef=\"#ctx0\">10 20 5, 30 40 6</trace>");
        InkBounds? bounds = InkBounds.Compute([mapped[0].Points]);
        Assert.IsNotNull(bounds);
        var rule = new InkFrameRule(360, 360, Length.Zero);

        // 10 20 and 30 40 at 1000 per cm: (3,600, 7,200) and (10,800, 14,400); the box is 21 steps of 360 wide and high, from (3,600, 7,200).
        var small = InkFrameMapping.Create(bounds.Value, new Length(7_560), new Length(7_560), rule);
        var big = InkFrameMapping.Create(bounds.Value, new Length(22_680), new Length(22_680), rule);

        Assert.AreEqual(1.0, small.ScaleX);
        Assert.AreEqual(3.0, big.ScaleX);
        Assert.AreEqual((3_600L, 7_200L), (mapped[0].Points[0].X.Emu, mapped[0].Points[0].Y.Emu));
        Assert.AreEqual((7_200.0, 7_200.0), small.ToFrame(mapped[0].Points[1].X, mapped[0].Points[1].Y));
        Assert.AreEqual((21_600.0, 21_600.0), big.ToFrame(mapped[0].Points[1].X, mapped[0].Points[1].Y));
    }
    private static InkBrush Pen(long width, long height)
    {
        return new InkBrush(
            "b",
            ColorSpec.FromSrgb(0, 0, 0),
            new Length(width),
            new Length(height),
            InkTip.Ellipse,
            new Ratio(0),
            false,
            false,
            true,
            true,
            InkEffect.None,
            null);
    }
}
