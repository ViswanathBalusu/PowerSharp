// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry.Svg;

/// <summary>
/// <see cref="CustomGeometry.FromSvgPathData"/> (T09.22.02, FR-SHP-165): SVG path data imported as custom geometry, with the arcs converted and the
/// coordinates scaled from the <c>viewBox</c> to a path whose <c>w</c> and <c>h</c> are the shape size. The expected coordinates are worked out by hand in
/// EMU (1 pt = 12,700 EMU); the round trip writes every preset with <see cref="SvgPathWriter"/>, imports it and evaluates it, within 0.01 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-165")]
public sealed class SvgImportTests
{
    private static Length Pt(double points)
    {
        return Length.FromPoints(points);
    }

    private static GeometryPath SinglePath(CustomGeometry geometry)
    {
        Assert.HasCount(1, geometry.Paths);
        return geometry.Paths[0];
    }

    // The literal coordinates of a point command.
    private static (long X, long Y) At(PathCommand command)
    {
        GeometryPoint point = command switch
        {
            MoveToCommand move => move.Point,
            LineToCommand line => line.Point,
            QuadraticBezierToCommand quad => quad.End,
            CubicBezierToCommand cubic => cubic.End,
            _ => throw new AssertFailedException($"{command} has no end point."),
        };
        return (point.X.Literal, point.Y.Literal);
    }

    // ---- Scaling from the viewBox ----

    [TestMethod]
    public void ViewBox_IsScaledToTheShapeSize()
    {
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 50), Width = Pt(200), Height = Pt(100) };

        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L100 0 L100 50 L0 50 Z", options));

        Assert.AreEqual(2_540_000L, path.Width, "200 pt in EMU: the path space is the shape size, so the path follows a resize.");
        Assert.AreEqual(1_270_000L, path.Height);
        Assert.AreEqual(PathFillMode.Normal, path.Fill);
        Assert.IsTrue(path.Stroke);
        Assert.HasCount(5, path.Commands);
        Assert.AreEqual((0L, 0L), At(path.Commands[0]));
        Assert.AreEqual((2_540_000L, 0L), At(path.Commands[1]));
        Assert.AreEqual((2_540_000L, 1_270_000L), At(path.Commands[2]));
        Assert.AreEqual((0L, 1_270_000L), At(path.Commands[3]));
        Assert.IsInstanceOfType<CloseCommand>(path.Commands[4]);
    }

    [TestMethod]
    public void ViewBox_WithAnOffset_MovesItsOriginToTheTopLeftOfTheShape()
    {
        // viewBox -10 -20 100 50 on a shape of 100 pt by 50 pt: 12,700 EMU per user unit on both axes.
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(-10, -20, 100, 50), Width = Pt(100), Height = Pt(50) };

        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M-10 -20 L40 5 L90 30", options));

        Assert.AreEqual(1_270_000L, path.Width);
        Assert.AreEqual(635_000L, path.Height);
        Assert.AreEqual((0L, 0L), At(path.Commands[0]));
        Assert.AreEqual((635_000L, 317_500L), At(path.Commands[1]), "(40, 5) is 50 and 25 units from the origin of the box.");
        Assert.AreEqual((1_270_000L, 635_000L), At(path.Commands[2]));
    }

    [TestMethod]
    public void ViewBox_OfADifferentAspectRatio_IsStretchedOnEachAxis()
    {
        // 10 by 10 units on 20 pt by 10 pt: 2 pt per unit horizontally, 1 pt vertically.
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 10, 10), Width = Pt(20), Height = Pt(10) };

        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M5 5 L10 10", options));

        Assert.AreEqual((127_000L, 63_500L), At(path.Commands[0]));
        Assert.AreEqual((254_000L, 127_000L), At(path.Commands[1]));
    }

    [TestMethod]
    public void ViewBox_WithoutAShapeSize_GivesTheShapeTheSizeOfTheBoxInTheUnit()
    {
        var points = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 30, 20) };
        var inches = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 3, 2), Unit = LengthUnit.Inch };

        GeometryPath inPoints = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L30 20", points));
        GeometryPath inInches = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L3 2", inches));

        Assert.AreEqual((381_000L, 254_000L), (inPoints.Width, inPoints.Height));
        Assert.AreEqual((2_743_200L, 1_828_800L), (inInches.Width, inInches.Height));
        Assert.AreEqual((381_000L, 254_000L), At(inPoints.Commands[1]));
        Assert.AreEqual((2_743_200L, 1_828_800L), At(inInches.Commands[1]));
    }

    [TestMethod]
    public void ViewBox_WithOnlyOneSizeGiven_TakesTheOtherFromTheBox()
    {
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 10, 10), Width = Pt(50) };

        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L10 10", options));

        Assert.AreEqual(635_000L, path.Width);
        Assert.AreEqual(127_000L, path.Height, "10 user units are 10 pt.");
        Assert.AreEqual((635_000L, 127_000L), At(path.Commands[1]));
    }

    [TestMethod]
    public void ViewBox_VeryLargeAndVerySmall_ScalesToTheShape()
    {
        var large = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1e30, 1e30), Width = Pt(100), Height = Pt(100) };
        var small = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1e-30, 1e-30), Width = Pt(100), Height = Pt(100) };

        GeometryPath fromLarge = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L1e30 5e29", large));
        GeometryPath fromSmall = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L1e-30 5e-31", small));

        Assert.AreEqual((1_270_000L, 635_000L), At(fromLarge.Commands[1]));
        Assert.AreEqual((1_270_000L, 635_000L), At(fromSmall.Commands[1]), "The same shape at the other end of the double range.");
    }

    [TestMethod]
    public void ViewBox_ThatGivesAShapeBeyondTheFormat_NeedsAShapeSize()
    {
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 1e30, 1e30) };

        Assert.Throws<ArgumentException>(() => CustomGeometry.FromSvgPathData("M0 0 L1 1", options));
    }

    [TestMethod]
    [DataRow(0.0, 10.0)]
    [DataRow(10.0, 0.0)]
    [DataRow(-5.0, 10.0)]
    [DataRow(10.0, -5.0)]
    [DataRow(double.NaN, 10.0)]
    [DataRow(10.0, double.PositiveInfinity)]
    public void ViewBox_WithoutExtent_IsRejected(double width, double height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgViewBox(0, 0, width, height));
    }

    [TestMethod]
    public void ViewBox_WithANonFiniteOrigin_IsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgViewBox(double.NaN, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgViewBox(0, double.NegativeInfinity, 1, 1));
    }

    [TestMethod]
    public void ViewBox_MadeWithDefault_IsRefusedWhenUsed()
    {
        var options = new SvgImportOptions { ViewBox = default(SvgViewBox) };

        Assert.Throws<ArgumentException>(() => CustomGeometry.FromSvgPathData("M0 0 L1 1", options));
    }

    [TestMethod]
    [DataRow(0L)]
    [DataRow(-1L)]
    [DataRow((1L << 40) + 1)]
    public void ShapeSize_OutsideTheRange_IsRejected(long emu)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgImportOptions { Width = new Length(emu) });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgImportOptions { Height = new Length(emu) });
    }

    [TestMethod]
    public void Options_Default_HaveNoBoxNoSizeAndPoints()
    {
        var options = new SvgImportOptions();

        Assert.IsNull(options.ViewBox);
        Assert.IsNull(options.Width);
        Assert.IsNull(options.Height);
        Assert.AreEqual(LengthUnit.Point, options.Unit);
        Assert.AreEqual(96.0, options.Dpi);
        Assert.AreEqual(options, SvgImportOptions.Default);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgImportOptions { Unit = (LengthUnit)99 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new SvgImportOptions { Dpi = 0.5 });
    }

    // ---- Without a viewBox ----

    [TestMethod]
    public void WithoutAViewBox_AUserUnitIsAPointAndTheShapeIsTheExtentOfThePath()
    {
        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L72 36"));

        Assert.AreEqual(914_400L, path.Width, "72 pt.");
        Assert.AreEqual(457_200L, path.Height);
        Assert.AreEqual((914_400L, 457_200L), At(path.Commands[1]));
    }

    [TestMethod]
    public void WithoutAViewBox_TheUnitAndTheResolutionGiveTheUserUnit()
    {
        GeometryPath inches = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L2 1", new SvgImportOptions { Unit = LengthUnit.Inch }));
        GeometryPath pixels = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L96 48", new SvgImportOptions { Unit = LengthUnit.Pixel, Dpi = 96 }));
        GeometryPath dense = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L300 150", new SvgImportOptions { Unit = LengthUnit.Pixel, Dpi = 300 }));

        Assert.AreEqual((1_828_800L, 914_400L), (inches.Width, inches.Height));
        Assert.AreEqual((914_400L, 457_200L), (pixels.Width, pixels.Height), "96 px at 96 dpi is one inch.");
        Assert.AreEqual((914_400L, 457_200L), (dense.Width, dense.Height), "300 px at 300 dpi is one inch.");
    }

    [TestMethod]
    public void WithoutAViewBox_AGivenSizeIsTheShapeAndTheCoordinatesKeepTheirUnit()
    {
        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L10 10", new SvgImportOptions { Width = Pt(100), Height = Pt(40) }));

        Assert.AreEqual((1_270_000L, 508_000L), (path.Width, path.Height));
        Assert.AreEqual((127_000L, 127_000L), At(path.Commands[1]), "10 pt, not stretched.");
    }

    [TestMethod]
    public void WithoutAViewBox_APathWithNoExtentToTheRightGetsTheLeastShape()
    {
        GeometryPath point = SinglePath(CustomGeometry.FromSvgPathData("M-5 -5 L-1 -1"));
        GeometryPath vertical = SinglePath(CustomGeometry.FromSvgPathData("M0 0 L0 10"));

        Assert.AreEqual((1L, 1L), (point.Width, point.Height), "A shape is at least one EMU, so that the path still has a coordinate space.");
        Assert.AreEqual((-63_500L, -63_500L), At(point.Commands[0]));
        Assert.AreEqual((1L, 127_000L), (vertical.Width, vertical.Height));
    }

    [TestMethod]
    public void EmptyData_GivesGeometryWithoutPaths()
    {
        Assert.IsEmpty(CustomGeometry.FromSvgPathData(string.Empty).Paths);
        Assert.IsEmpty(CustomGeometry.FromSvgPathData("  \t\n").Paths);
    }

    // ---- Every command ----

    [TestMethod]
    public void EveryCommand_BecomesTheMatchingGeometryCommand()
    {
        // Absolute and relative, horizontal and vertical, smooth, quadratic, and the move that follows a Z.
        const string Data = "M10 10 h20 v20 H10 Z m5 5 l10 0 q5 -5 10 0 t10 0 c0 -5 5 -5 5 0 s5 5 5 0 z L1 1";
        var geometry = CustomGeometry.FromSvgPathData(Data, new SvgImportOptions { Unit = LengthUnit.Emu });

        IReadOnlyList<PathCommand> commands = SinglePath(geometry).Commands;
        Assert.HasCount(14, commands);
        Assert.IsInstanceOfType<MoveToCommand>(commands[0]);
        Assert.AreEqual((30L, 10L), At(commands[1]));
        Assert.AreEqual((30L, 30L), At(commands[2]));
        Assert.AreEqual((10L, 30L), At(commands[3]));
        Assert.IsInstanceOfType<CloseCommand>(commands[4]);
        Assert.IsInstanceOfType<MoveToCommand>(commands[5], "m after Z is relative to the start of the closed subpath (10, 10).");
        Assert.AreEqual((15L, 15L), At(commands[5]));
        Assert.AreEqual((25L, 15L), At(commands[6]));
        Assert.IsInstanceOfType<QuadraticBezierToCommand>(commands[7]);
        Assert.AreEqual((35L, 15L), At(commands[7]));
        Assert.IsInstanceOfType<QuadraticBezierToCommand>(commands[8], "T reflects the control point of the quadratic before it.");
        Assert.AreEqual((45L, 15L), At(commands[8]));
        Assert.IsInstanceOfType<CubicBezierToCommand>(commands[9]);
        Assert.IsInstanceOfType<CubicBezierToCommand>(commands[10]);
        Assert.IsInstanceOfType<CloseCommand>(commands[11]);
        Assert.IsInstanceOfType<MoveToCommand>(commands[12], "L after Z starts at the start of the closed subpath.");
        Assert.AreEqual((15L, 15L), At(commands[12]));
        Assert.AreEqual((1L, 1L), At(commands[13]));
    }

    [TestMethod]
    public void Arc_BecomesCubicsThatEndWhereTheCommandEnds()
    {
        // A semicircle of radius 40 from (10, 50) to (90, 50) in a 100 x 100 box on a 100 pt shape: 4 pieces of 45 degrees, the second ends at the apex (50, 10).
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100), Width = Pt(100), Height = Pt(100) };

        GeometryPath path = SinglePath(CustomGeometry.FromSvgPathData("M10 50 A40 40 0 0 1 90 50", options));

        Assert.HasCount(5, path.Commands);
        Assert.IsInstanceOfType<MoveToCommand>(path.Commands[0]);
        for (int i = 1; i <= 4; i++)
        {
            Assert.IsInstanceOfType<CubicBezierToCommand>(path.Commands[i]);
        }

        (long apexX, long apexY) = At(path.Commands[2]);
        Assert.AreEqual(635_000L, apexX, 1, "The apex (50, 10) is 50 pt and 10 pt, within a rounding of an EMU.");
        Assert.AreEqual(127_000L, apexY, 1);
        Assert.AreEqual((1_143_000L, 635_000L), At(path.Commands[4]), "The end point (90, 50), exactly.");
    }

    [TestMethod]
    public void Arc_OfZeroRadiusEqualEndPointsAndTheFlags_FollowsAppendixF()
    {
        const string Data = "M0 0 A0 5 0 0 1 10 0 A5 5 0 0 1 10 0 A5 5 0 1 1 20 0";
        var geometry = CustomGeometry.FromSvgPathData(Data, new SvgImportOptions { Unit = LengthUnit.Emu });

        IReadOnlyList<PathCommand> commands = SinglePath(geometry).Commands;
        Assert.IsInstanceOfType<MoveToCommand>(commands[0]);
        Assert.IsInstanceOfType<LineToCommand>(commands[1], "A radius of zero is a line to the end point.");
        Assert.AreEqual((10L, 0L), At(commands[1]));
        Assert.IsInstanceOfType<CubicBezierToCommand>(commands[2], "The arc with equal end points is left out, so the next command is the next arc.");
        Assert.AreEqual((20L, 0L), At(commands[^1]));
    }

    [TestMethod]
    public void Arc_OfAnEllipse_EvaluatesToPointsOnTheEllipse()
    {
        // A rotated half ellipse: centre (50, 50), rx 40, ry 20, rotated 30 degrees, from the point at parametric angle 200 degrees to the one at 20 degrees.
        double phi = 30 * Math.PI / 180;
        double X(double t)
        {
            return 50 + (Math.Cos(phi) * 40 * Math.Cos(t)) - (Math.Sin(phi) * 20 * Math.Sin(t));
        }

        double Y(double t)
        {
            return 50 + (Math.Sin(phi) * 40 * Math.Cos(t)) + (Math.Cos(phi) * 20 * Math.Sin(t));
        }

        double t0 = 200 * Math.PI / 180;
        double t1 = 380 * Math.PI / 180;
        string data = FormattableString.Invariant($"M{X(t0):R} {Y(t0):R} A40 20 30 0 1 {X(t1):R} {Y(t1):R}");
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100), Width = Pt(100), Height = Pt(100) };

        EvaluatedGeometry evaluated = GeometryEvaluator.Evaluate(CustomGeometry.FromSvgPathData(data, options), Pt(100), Pt(100));

        // The first point is the start, every end point of a piece is on the ellipse, and the last is the end point as written.
        EvaluatedSegment[] segments = [.. evaluated.Paths.Single().Segments];
        Assert.IsGreaterThanOrEqualTo(5, segments.Length, "A move and at least four pieces of at most 45 degrees.");
        Assert.AreEqual(X(t0) * 12_700, segments[0].X1, 1.0);
        Assert.AreEqual(Y(t0) * 12_700, segments[0].Y1, 1.0);
        for (int i = 1; i < segments.Length; i++)
        {
            double dx = (segments[i].X3 / 12_700.0) - 50;
            double dy = (segments[i].Y3 / 12_700.0) - 50;
            double xr = (Math.Cos(phi) * dx) + (Math.Sin(phi) * dy);
            double yr = (-Math.Sin(phi) * dx) + (Math.Cos(phi) * dy);
            Assert.AreEqual(1.0, Math.Sqrt(((xr / 40) * (xr / 40)) + ((yr / 20) * (yr / 20))), 1e-5, $"The end of piece {i} is off the ellipse.");
        }

        Assert.AreEqual(X(t1) * 12_700, segments[^1].X3, 1.0);
        Assert.AreEqual(Y(t1) * 12_700, segments[^1].Y3, 1.0);
    }

    // ---- Following a resize ----

    [TestMethod]
    public void Geometry_FollowsAResizeOfTheShape()
    {
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 50), Width = Pt(200), Height = Pt(100) };
        var geometry = CustomGeometry.FromSvgPathData("M0 0 L100 0 L100 50 L0 50 Z M50 25 L100 50", options);

        EvaluatedGeometry atSize = GeometryEvaluator.Evaluate(geometry, Pt(200), Pt(100));
        EvaluatedGeometry doubled = GeometryEvaluator.Evaluate(geometry, Pt(400), Pt(300));

        EvaluatedSegment[] a = [.. atSize.Paths.Single().Segments];
        EvaluatedSegment[] b = [.. doubled.Paths.Single().Segments];
        Assert.AreEqual(a.Length, b.Length);
        Assert.AreEqual(200 * 12_700.0, a[1].X1, 1e-9);
        Assert.AreEqual(100 * 12_700.0, a[2].Y1, 1e-9);
        Assert.AreEqual(400 * 12_700.0, b[1].X1, 1e-9, "x scales with the width of the shape.");
        Assert.AreEqual(300 * 12_700.0, b[2].Y1, 1e-9, "y scales with the height of the shape.");
        Assert.AreEqual(200 * 12_700.0, b[5].X1, 1e-9, "The point (50, 25) is the middle of the box.");
        Assert.AreEqual(150 * 12_700.0, b[5].Y1, 1e-9);
    }

    // ---- Errors ----

    [TestMethod]
    public void Data_WithAnError_FailsWithPsa0916AtTheOffset()
    {
        SvgPathException exception = Assert.Throws<SvgPathException>(() => CustomGeometry.FromSvgPathData("M0 0 L 1 x"));

        Assert.AreEqual("PSA0916", exception.Code.ToString());
        Assert.AreEqual(9, exception.Offset);
    }

    [TestMethod]
    public void Coordinate_BeyondWhatTheGeometryHolds_FailsAtItsCommand()
    {
        // 1e20 user units on a 100 pt shape of a box of 100 units is 1.27e24 EMU; the failing command is the L at offset 5.
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100) };

        SvgPathException exception = Assert.Throws<SvgPathException>(() => CustomGeometry.FromSvgPathData("M0 0 L1e20 0", options));

        Assert.AreEqual(5, exception.Offset);
        Assert.IsFalse(exception.IsLimitExceeded);
        Assert.AreEqual("PSA0916", exception.Code.ToString());
    }

    [TestMethod]
    public void Coordinate_BeyondTheShapeExtentWithoutABox_FailsAtItsCommandToo()
    {
        SvgPathException exception = Assert.Throws<SvgPathException>(() => CustomGeometry.FromSvgPathData("M0 0 L1 1 L1e20 0"));

        Assert.AreEqual(10, exception.Offset);
    }

    [TestMethod]
    public void Arc_ThatOverflowsTheDouble_FailsAtItsCommand()
    {
        // A large arc of radius 1.7e308 reaches beyond the range of the double: the pieces are infinite, which no geometry holds.
        SvgPathException exception = Assert.Throws<SvgPathException>(() => CustomGeometry.FromSvgPathData("M0 0 A1.7e308 1.7e308 0 1 1 10 0", new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100), Width = Pt(10), Height = Pt(10) }));

        Assert.AreEqual(5, exception.Offset);
    }

    [TestMethod]
    public void NullData_IsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => CustomGeometry.FromSvgPathData(null!));
    }

    [TestMethod]
    public void Geometry_ThatIsImported_IsValid()
    {
        var geometry = CustomGeometry.FromSvgPathData(
            "M10 80 C40 10 65 10 95 80 S150 150 180 80 Q200 10 190 20 T170 40 A30 20 45 1 0 150 120 Z",
            new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 200, 160), Width = Pt(300), Height = Pt(240) });

        Assert.IsTrue(geometry.TryValidate(out string? problem), problem);
    }

    // ---- Round trip ----

    [TestMethod]
    public void RoundTrip_OfEveryPresetShape_ExportThenImportThenEvaluateIsWithin001Point()
    {
        PresetShape[] presets = [.. Enum.GetValues<PresetShape>().Where(static preset => preset != PresetShape.Unknown)];
        Assert.IsGreaterThan(150, presets.Length);

        foreach (PresetShape preset in presets)
        {
            AssertRoundTrip(PresetGeometry.Create(preset), Pt(300), Pt(200), preset.ToString());
        }
    }

    [TestMethod]
    public void RoundTrip_AtOtherSizes_IsWithin001Point()
    {
        foreach (PresetShape preset in new[] { PresetShape.Ellipse, PresetShape.RoundRectangle, PresetShape.Star5, PresetShape.Heart })
        {
            AssertRoundTrip(PresetGeometry.Create(preset), Pt(7.3), Pt(1.1), preset + " small");
            AssertRoundTrip(PresetGeometry.Create(preset), Pt(2345.678), Pt(1234.987), preset + " large");
        }
    }

    [TestMethod]
    public void RoundTrip_InMillimetersWithAViewBoxOfTheExportedSize_IsWithin001Point()
    {
        // The exported data is in mm with a viewBox of 0 0 width height in mm, imported at the shape size.
        Length width = Pt(300);
        Length height = Pt(200);
        EvaluatedGeometry original = GeometryEvaluator.Evaluate(PresetGeometry.Create(PresetShape.RoundRectangle), width, height);
        string data = SvgPathWriter.ToSvgPathData(original, new SvgPathExportOptions { Unit = LengthUnit.Millimeter, Decimals = 6 });

        var imported = CustomGeometry.FromSvgPathData(data, new SvgImportOptions { Unit = LengthUnit.Millimeter });

        AssertSameSegments(original, GeometryEvaluator.Evaluate(imported, width, height), "mm");
    }

    private static void AssertRoundTrip(ShapeGeometry geometry, Length width, Length height, string label)
    {
        EvaluatedGeometry original = GeometryEvaluator.Evaluate(geometry, width, height);
        string data = SvgPathWriter.ToSvgPathData(original, null);

        // The exported viewBox is "0 0 width height" in points.
        var options = new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, width.Emu / 12_700.0, height.Emu / 12_700.0), Width = width, Height = height };
        var imported = CustomGeometry.FromSvgPathData(data, options);

        AssertSameSegments(original, GeometryEvaluator.Evaluate(imported, width, height), label);
    }

    // The segments in the order of the data, compared in EMU within 0.01 pt (127 EMU), apart from the moves the import writes after a Z and a repeated Z.
    private static void AssertSameSegments(EvaluatedGeometry original, EvaluatedGeometry actual, string label)
    {
        var expected = new List<EvaluatedSegment>();
        foreach (EvaluatedSegment segment in original.Paths.SelectMany(static path => path.Segments))
        {
            if (segment.Kind == SegmentKind.Close && expected.Count > 0 && expected[^1].Kind == SegmentKind.Close)
            {
                continue;
            }

            expected.Add(segment);
        }

        EvaluatedSegment[] imported = [.. actual.Paths.SelectMany(static path => path.Segments)];
        Assert.AreEqual(expected.Count, imported.Length, label);
        for (int i = 0; i < imported.Length; i++)
        {
            Assert.AreEqual(expected[i].Kind, imported[i].Kind, $"{label}, segment {i}");
            AssertNear(expected[i].X1, imported[i].X1, label, i);
            AssertNear(expected[i].Y1, imported[i].Y1, label, i);
            AssertNear(expected[i].X2, imported[i].X2, label, i);
            AssertNear(expected[i].Y2, imported[i].Y2, label, i);
            AssertNear(expected[i].X3, imported[i].X3, label, i);
            AssertNear(expected[i].Y3, imported[i].Y3, label, i);
        }
    }

    private static void AssertNear(double expected, double actual, string label, int index)
    {
        Assert.AreEqual(expected, actual, 127.0, $"{label}, segment {index}");
    }
}
