// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry.Svg;

/// <summary>
/// <see cref="SvgPathWriter"/> and <see cref="CustomGeometry.ToSvgPathData"/> (T09.22.03, FR-SHP-166): evaluated geometry written as SVG path
/// data in a caller-chosen unit and precision with the invariant culture. The exact text of a rectangle, an ellipse and a quadratic curve is
/// worked out by hand; the number format (rounding ties away from zero, no exponent, no negative zero) and the option checks are tested on
/// their own. The round trip writes every preset shape and reads it back with <see cref="SvgPathParser"/> (the arc-to-cubic conversion of
/// the import, T09.22.02, is not needed: the parser output is compared directly with the evaluated segments), within 0.01 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-166")]
public sealed class SvgPathWriterTests
{
    // The control distance of a quarter circle as a fraction of the radius, (4/3)·tan(π/8).
    private const double Kappa = 0.5522847498307936;

    private static Length Pt(double points)
    {
        return Length.FromPoints(points);
    }

    // A rectangle path 144 pt (2 in) wide and 72 pt (1 in) high, in a path space equal to the shape.
    private static CustomGeometry Rectangle()
    {
        return CustomGeometry.CreateBuilder()
            .BeginPath(Pt(144), Pt(72))
            .MoveTo(Pt(0), Pt(0))
            .LineTo(Pt(144), Pt(0))
            .LineTo(Pt(144), Pt(72))
            .LineTo(Pt(0), Pt(72))
            .Close()
            .EndPath()
            .Build();
    }

    // A path of one move to (0,0) and one line to (x, y) in EMU, in a path space equal to the shape (path size 0 means no scaling).
    private static CustomGeometry Line(long x, long y)
    {
        var path = new GeometryPath(
            0,
            0,
            PathFillMode.Normal,
            stroke: true,
            extrusionOk: true,
            [
                new MoveToCommand(new GeometryPoint(GeometryValue.Of(0), GeometryValue.Of(0))),
                new LineToCommand(new GeometryPoint(GeometryValue.Of(x), GeometryValue.Of(y))),
            ]);
        return new CustomGeometry([], [], [], [], null, [path]);
    }

    private static string Write(ShapeGeometry geometry, Length width, Length height, SvgPathExportOptions? options = null)
    {
        return SvgPathWriter.ToSvgPathData(geometry, width, height, options);
    }

    // ---- Exact text ----

    [TestMethod]
    public void Rectangle_WithTheDefaults_IsWrittenInPointsAsAbsoluteCommands()
    {
        string data = Rectangle().ToSvgPathData(Pt(144), Pt(72));

        Assert.AreEqual("M 0 0 L 144 0 L 144 72 L 0 72 Z", data);
    }

    [TestMethod]
    public void Rectangle_ThroughTheWriterAndThroughTheGeometry_IsTheSame()
    {
        CustomGeometry geometry = Rectangle();

        Assert.AreEqual(geometry.ToSvgPathData(Pt(144), Pt(72)), SvgPathWriter.ToSvgPathData(geometry, Pt(144), Pt(72)));
        Assert.AreEqual(geometry.ToSvgPathData(Pt(144), Pt(72)), SvgPathWriter.ToSvgPathData(GeometryEvaluator.Evaluate(geometry, Pt(144), Pt(72)), null));
    }

    [TestMethod]
    [DataRow(LengthUnit.Emu, "M 0 0 L 1828800 0 L 1828800 914400 L 0 914400 Z")]
    [DataRow(LengthUnit.Point, "M 0 0 L 144 0 L 144 72 L 0 72 Z")]
    [DataRow(LengthUnit.Inch, "M 0 0 L 2 0 L 2 1 L 0 1 Z")]
    [DataRow(LengthUnit.Centimeter, "M 0 0 L 5.08 0 L 5.08 2.54 L 0 2.54 Z")]
    [DataRow(LengthUnit.Millimeter, "M 0 0 L 50.8 0 L 50.8 25.4 L 0 25.4 Z")]
    [DataRow(LengthUnit.Pica, "M 0 0 L 12 0 L 12 6 L 0 6 Z")]
    [DataRow(LengthUnit.Twip, "M 0 0 L 2880 0 L 2880 1440 L 0 1440 Z")]
    [DataRow(LengthUnit.Centipoint, "M 0 0 L 14400 0 L 14400 7200 L 0 7200 Z")]
    [DataRow(LengthUnit.HundredthMillimeter, "M 0 0 L 5080 0 L 5080 2540 L 0 2540 Z")]
    [DataRow(LengthUnit.MasterUnit, "M 0 0 L 1152 0 L 1152 576 L 0 576 Z")]
    [DataRow(LengthUnit.Pixel, "M 0 0 L 192 0 L 192 96 L 0 96 Z")]
    public void Rectangle_InEveryUnit_IsScaledBythatUnit(LengthUnit unit, string expected)
    {
        // 2 in x 1 in: 1,828,800 x 914,400 EMU, divided by the EMU of the unit (pixels at 96 dpi: 9,525 EMU).
        var options = new SvgPathExportOptions { Unit = unit };

        Assert.AreEqual(expected, Rectangle().ToSvgPathData(Pt(144), Pt(72), options));
    }

    [TestMethod]
    public void Rectangle_InPixelsAtAnotherResolution_UsesThatResolution()
    {
        // 2 in at 72 dpi is 144 px, 1 in is 72 px; at 300 dpi 600 and 300.
        Assert.AreEqual("M 0 0 L 144 0 L 144 72 L 0 72 Z", Rectangle().ToSvgPathData(Pt(144), Pt(72), new SvgPathExportOptions { Unit = LengthUnit.Pixel, Dpi = 72 }));
        Assert.AreEqual("M 0 0 L 600 0 L 600 300 L 0 300 Z", Rectangle().ToSvgPathData(Pt(144), Pt(72), new SvgPathExportOptions { Unit = LengthUnit.Pixel, Dpi = 300 }));
    }

    [TestMethod]
    public void Dpi_IsIgnoredForUnitsOtherThanPixels()
    {
        Assert.AreEqual("M 0 0 L 144 0 L 144 72 L 0 72 Z", Rectangle().ToSvgPathData(Pt(144), Pt(72), new SvgPathExportOptions { Dpi = 300 }));
    }

    [TestMethod]
    public void Rectangle_InAShapeLargerThanThePathSpace_IsScaledToTheShape()
    {
        // The path space 144 x 72 pt drawn in a shape of 288 x 144 pt doubles every coordinate.
        string data = Rectangle().ToSvgPathData(Pt(288), Pt(144));

        Assert.AreEqual("M 0 0 L 288 0 L 288 144 L 0 144 Z", data);
    }

    [TestMethod]
    public void Ellipse_IsWrittenAsFourCubicsWithTheQuarterCircleControlPoints()
    {
        // 100 x 100 pt: radius 50, start (0,50); each quarter has controls at 50 * 0.5523 = 27.614 from the ends; 50 - 27.614 = 22.386.
        string data = Write(PresetGeometry.Create(PresetShape.Ellipse), Pt(100), Pt(100));

        Assert.AreEqual(
            "M 0 50 C 0 22.386 22.386 0 50 0 C 77.614 0 100 22.386 100 50 C 100 77.614 77.614 100 50 100 C 22.386 100 0 77.614 0 50 Z",
            data);
    }

    [TestMethod]
    public void Ellipse_InInchesWithSixDecimals_KeepsMoreDigits()
    {
        // 100 pt is 1.388889 in, the radius 0.694444 in (50/72); the first control point is 50/72 * (1 - 0.5523) from the end.
        var options = new SvgPathExportOptions { Unit = LengthUnit.Inch, Decimals = 6 };

        string data = Write(PresetGeometry.Create(PresetShape.Ellipse), Pt(100), Pt(100), options);

        double radius = 50.0 / 72.0;
        double control = radius * (1.0 - Kappa);
        string expected = string.Create(CultureInfo.InvariantCulture, $"M 0 {radius:0.000000} C 0 {control:0.000000} {control:0.000000} 0 {radius:0.000000} 0 C ");
        Assert.StartsWith(expected, data);
    }

    [TestMethod]
    public void QuadraticAndCubicCurves_AreWrittenWithTheirLetters()
    {
        CustomGeometry geometry = CustomGeometry.CreateBuilder()
            .BeginPath(Pt(72), Pt(72))
            .MoveTo(Pt(0), Pt(0))
            .QuadraticBezierTo(Pt(36), Pt(72), Pt(72), Pt(0))
            .CubicBezierTo(Pt(60), Pt(10), Pt(50), Pt(20), Pt(40), Pt(30))
            .EndPath()
            .Build();

        string data = geometry.ToSvgPathData(Pt(72), Pt(72));

        Assert.AreEqual("M 0 0 Q 36 72 72 0 C 60 10 50 20 40 30", data);
    }

    [TestMethod]
    public void TwoPaths_AreWrittenInOrderAsSubpathsOfOneString()
    {
        CustomGeometry geometry = CustomGeometry.CreateBuilder()
            .BeginPath(Pt(10), Pt(10))
            .MoveTo(Pt(0), Pt(0))
            .LineTo(Pt(10), Pt(10))
            .EndPath()
            .BeginPath(Pt(10), Pt(10), PathFillMode.None)
            .MoveTo(Pt(1), Pt(2))
            .LineTo(Pt(3), Pt(4))
            .Close()
            .EndPath()
            .Build();

        Assert.AreEqual("M 0 0 L 10 10 M 1 2 L 3 4 Z", geometry.ToSvgPathData(Pt(10), Pt(10)));
    }

    [TestMethod]
    public void GeometryWithoutPaths_GivesAnEmptyString()
    {
        var geometry = new CustomGeometry([], [], [], [], null, []);

        Assert.AreEqual(string.Empty, geometry.ToSvgPathData(Pt(10), Pt(10)));
    }

    // ---- Precision and number format ----

    [TestMethod]
    [DataRow(0, "0")]
    [DataRow(1, "0")]
    [DataRow(2, "0.01")]
    [DataRow(3, "0.008")]
    [DataRow(4, "0.0079")]
    [DataRow(6, "0.007874")]
    public void Precision_RoundsToTheFractionalDigitsAsked(int decimals, string expectedX)
    {
        // 100 EMU = 100 / 12,700 pt = 0.0078740157…
        string data = Line(100, 0).ToSvgPathData(Pt(1), Pt(1), new SvgPathExportOptions { Decimals = decimals });

        Assert.AreEqual($"M 0 0 L {expectedX} 0", data);
    }

    [TestMethod]
    [DataRow(18_000L, 0, "1")]
    [DataRow(-18_000L, 0, "-1")]
    [DataRow(54_000L, 0, "2")]
    [DataRow(90_000L, 0, "3")]
    [DataRow(1_800L, 1, "0.1")]
    [DataRow(-1_800L, 1, "-0.1")]
    [DataRow(18_000L, 1, "0.5")]
    public void Rounding_OfATie_IsAwayFromZero(long emu, int decimals, string expected)
    {
        // In millimeters, 18,000 EMU is 0.5 mm, 54,000 is 1.5 mm, 90,000 is 2.5 mm and 1,800 is 0.05 mm: exact ties in decimal.
        var options = new SvgPathExportOptions { Unit = LengthUnit.Millimeter, Decimals = decimals };

        Assert.AreEqual($"M 0 0 L {expected} 0", Line(emu, 0).ToSvgPathData(Pt(1), Pt(1), options));
    }

    [TestMethod]
    public void ValueThatRoundsToZero_IsWrittenAsZeroNeverNegativeZero()
    {
        // -1 EMU is -0.0000277… mm.
        string data = Line(-1, 0).ToSvgPathData(Pt(1), Pt(1), new SvgPathExportOptions { Unit = LengthUnit.Millimeter, Decimals = 3 });

        Assert.AreEqual("M 0 0 L 0 0", data);
    }

    [TestMethod]
    public void TrailingZeros_AndThePoint_AreNotWritten()
    {
        // 12,700 EMU = 1 pt; 19,050 = 1.5 pt; 12,827 = 1.01 pt (to 3 digits: 1.01).
        Assert.AreEqual("M 0 0 L 1 0", Line(12_700, 0).ToSvgPathData(Pt(1), Pt(1), new SvgPathExportOptions { Decimals = 6 }));
        Assert.AreEqual("M 0 0 L 1.5 0", Line(19_050, 0).ToSvgPathData(Pt(1), Pt(1), new SvgPathExportOptions { Decimals = 6 }));
        Assert.AreEqual("M 0 0 L 1.01 0", Line(12_827, 0).ToSvgPathData(Pt(1), Pt(1)));
    }

    [TestMethod]
    public void LargeAndNegativeValues_AreWrittenWithoutExponentOrGrouping()
    {
        // 4e15 EMU is beyond the range that is converted through decimal; 12,700,000,000 EMU is 1,000,000 pt.
        Assert.AreEqual("M 0 0 L 4000000000000000 -4000000000000000", Line(4_000_000_000_000_000, -4_000_000_000_000_000).ToSvgPathData(Pt(1), Pt(1), new SvgPathExportOptions { Unit = LengthUnit.Emu }));
        Assert.AreEqual("M 0 0 L 1000000 -2000000", Line(12_700_000_000, -25_400_000_000).ToSvgPathData(Pt(1), Pt(1)));
    }

    [TestMethod]
    public void Output_DoesNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo("de-DE");

            Assert.AreEqual("M 0 0 L 1.5 -0.008", Line(19_050, -100).ToSvgPathData(Pt(1), Pt(1)));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void Output_IsTheSameOnEveryCall()
    {
        IReadOnlyList<string> runs = [.. Enumerable.Range(0, 3).Select(static _ => Write(PresetGeometry.Create(PresetShape.Star5), Pt(200), Pt(190)))];

        Assert.AreEqual(runs[0], runs[1]);
        Assert.AreEqual(runs[0], runs[2]);
    }

    // ---- Options ----

    [TestMethod]
    public void Options_Default_IsPointsWithThreeDecimals()
    {
        var options = new SvgPathExportOptions();

        Assert.AreEqual(LengthUnit.Point, options.Unit);
        Assert.AreEqual(3, options.Decimals);
        Assert.AreEqual(96.0, options.Dpi);
        Assert.AreEqual(options, SvgPathExportOptions.Default);
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(16)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void Options_DecimalsOutsideTheRange_AreRejected(int decimals)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgPathExportOptions { Decimals = decimals });
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(15)]
    public void Options_DecimalsAtTheEdgesOfTheRange_AreAccepted(int decimals)
    {
        var options = new SvgPathExportOptions { Decimals = decimals };

        Assert.AreEqual(decimals, options.Decimals);
        Assert.IsNotNull(Rectangle().ToSvgPathData(Pt(144), Pt(72), options));
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.5)]
    [DataRow(-96.0)]
    [DataRow(1_000_001.0)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void Options_DpiOutsideTheRange_IsRejected(double dpi)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgPathExportOptions { Dpi = dpi });
    }

    [TestMethod]
    public void Options_UnitThatIsNotALengthUnit_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgPathExportOptions { Unit = (LengthUnit)99 });
    }

    [TestMethod]
    public void Writer_RejectsNullGeometry()
    {
        Assert.Throws<ArgumentNullException>(() => SvgPathWriter.ToSvgPathData((ShapeGeometry)null!, Pt(1), Pt(1)));
        Assert.Throws<ArgumentNullException>(() => SvgPathWriter.ToSvgPathData((EvaluatedGeometry)null!, null));
    }

    // ---- Round trip through the parser ----

    // The evaluated segments in points, in the sequence the parser gives: a repeated close is written once.
    private static List<EvaluatedSegment> Expected(EvaluatedGeometry evaluated)
    {
        var segments = new List<EvaluatedSegment>();
        foreach (EvaluatedPath path in evaluated.Paths)
        {
            foreach (EvaluatedSegment segment in path.Segments)
            {
                if (segment.Kind == SegmentKind.Close && segments.Count > 0 && segments[^1].Kind == SegmentKind.Close)
                {
                    continue;
                }

                segments.Add(segment);
            }
        }

        return segments;
    }

    private static void AssertRoundTrip(ShapeGeometry geometry, Length width, Length height, string label)
    {
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(geometry, width, height);
        string data = SvgPathWriter.ToSvgPathData(evaluated, null);

        SvgPath path = SvgPathParser.Parse(data);

        List<EvaluatedSegment> expected = Expected(evaluated);
        Assert.AreEqual(expected.Count, path.Commands.Count, label);
        for (int i = 0; i < expected.Count; i++)
        {
            EvaluatedSegment segment = expected[i];
            SvgPathCommand command = path.Commands[i];
            string where = $"{label}, command {i}";
            (SvgPathCommandKind kind, double[] points) = segment.Kind switch
            {
                SegmentKind.MoveTo => (SvgPathCommandKind.MoveTo, new[] { segment.X1, segment.Y1 }),
                SegmentKind.LineTo => (SvgPathCommandKind.LineTo, new[] { segment.X1, segment.Y1 }),
                SegmentKind.QuadTo => (SvgPathCommandKind.QuadTo, new[] { segment.X1, segment.Y1, segment.X2, segment.Y2 }),
                SegmentKind.CubicTo => (SvgPathCommandKind.CubicTo, new[] { segment.X1, segment.Y1, segment.X2, segment.Y2, segment.X3, segment.Y3 }),
                _ => (SvgPathCommandKind.Close, Array.Empty<double>()),
            };
            Assert.AreEqual(kind, command.Kind, where);
            double[] actual = kind switch
            {
                SvgPathCommandKind.MoveTo or SvgPathCommandKind.LineTo => [command.X, command.Y],
                SvgPathCommandKind.QuadTo => [command.X1, command.Y1, command.X, command.Y],
                SvgPathCommandKind.CubicTo => [command.X1, command.Y1, command.X2, command.Y2, command.X, command.Y],
                _ => [],
            };
            Assert.HasCount(points.Length, actual, where);
            for (int k = 0; k < points.Length; k++)
            {
                Assert.AreEqual(points[k] / 12_700.0, actual[k], 0.01, $"{where}, value {k}");
            }
        }
    }

    [TestMethod]
    public void RoundTrip_OfEveryPresetShape_ReadsBackWithin001Point()
    {
        PresetShape[] presets = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown)];

        Assert.IsGreaterThan(150, presets.Length);
        foreach (PresetShape preset in presets)
        {
            AssertRoundTrip(PresetGeometry.Create(preset), Pt(300), Pt(200), preset.ToString());
        }
    }

    [TestMethod]
    public void RoundTrip_AtOtherSizes_ReadsBackWithin001Point()
    {
        foreach (PresetShape preset in new[] { PresetShape.Ellipse, PresetShape.RoundRectangle, PresetShape.Star5, PresetShape.Rectangle })
        {
            AssertRoundTrip(PresetGeometry.Create(preset), Pt(7.3), Pt(1.1), preset + " small");
            AssertRoundTrip(PresetGeometry.Create(preset), Pt(12345.678), Pt(54321.987), preset + " large");
        }
    }

    [TestMethod]
    public void RoundTrip_OfCustomGeometryWithEverySegmentKind_ReadsBackWithin001Point()
    {
        CustomGeometry geometry = CustomGeometry.CreateBuilder()
            .BeginPath(Pt(400), Pt(300))
            .MoveTo(Pt(10), Pt(20))
            .LineTo(Pt(110.123), Pt(20.456))
            .QuadraticBezierTo(Pt(200), Pt(5), Pt(310.5), Pt(60.25))
            .CubicBezierTo(Pt(350), Pt(100), Pt(390), Pt(150), Pt(320), Pt(290))
            .ArcTo(Pt(40), Pt(25), new Angle(0), new Angle(90 * Angle.UnitsPerDegree))
            .Close()
            .MoveTo(Pt(50), Pt(50))
            .LineTo(Pt(60), Pt(80))
            .EndPath()
            .Build();

        AssertRoundTrip(geometry, Pt(400), Pt(300), "custom");
    }

    [TestMethod]
    public void RoundTrip_InOtherUnits_ReadsBackThroughTheUnit()
    {
        // In millimeters and six decimals the coordinates read back are millimeters; 1 mm = 36,000 EMU.
        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.RoundRectangle), Pt(300), Pt(200));
        string data = SvgPathWriter.ToSvgPathData(evaluated, new SvgPathExportOptions { Unit = LengthUnit.Millimeter, Decimals = 6 });

        SvgPath path = SvgPathParser.Parse(data);

        List<EvaluatedSegment> expected = Expected(evaluated);
        Assert.HasCount(expected.Count, path.Commands);
        Assert.AreEqual(expected[0].X1 / 36_000.0, path.Commands[0].X, 1e-6);
        Assert.AreEqual(expected[0].Y1 / 36_000.0, path.Commands[0].Y, 1e-6);
        Assert.AreEqual(300 * 12_700.0 / 36_000.0, path.Commands.Max(static command => command.X), 1e-5, "The widest x is the shape width, 105.833333 mm.");
    }
}
