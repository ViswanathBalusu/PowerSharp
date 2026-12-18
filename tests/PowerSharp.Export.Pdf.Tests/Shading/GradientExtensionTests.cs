// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of repeat and reflect (T27.06.04, spec 27 FR-PDF-115, section 6.5 steps 3 and 4, RR-PDF-002): the widened domain and coordinates,
/// worked out by hand from the formulas of the spec; the stitching function of copies with <c>/Bounds</c> at the integers and <c>/Encode</c>
/// <c>[0 1]</c> or alternately <c>[1 0]</c>; the limit of 1,024 copies with <c>PS2711</c>; and, in place of a viewer, a reading of the written
/// shading by the rules of ISO 32000-2 compared with the reference evaluator of spec 03 section 6.5 (largest circle parameter, then
/// <c>t - floor(t)</c> or the fold with period 2) within 2/255 at a grid of points and at the samples of the paint fixtures.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class GradientExtensionTests
{
    private const double ColorBound = 2.0 / 255.0;

    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_green = new(0f, 1f, 0f, 1f);

    /// <summary>Gets the radial and linear geometries that the reading tests cover, by name.</summary>
    public static IEnumerable<object[]> Geometries =>
    [
        ["linear-rotated"],
        ["linear-diagonal-scaled"],
        ["concentric"],
        ["inner-radius"],
        ["focal-inside"],
        ["shrinking"],
        ["cone"],
        ["cylinder"],
        ["three-stops-hard-edge"],
    ];

    /// <summary>Gets the repeat and reflect cases of the linear and radial paint fixtures that a finite domain covers.</summary>
    public static IEnumerable<object[]> FixtureCases => LoadFixtures()
        .Where(static c => ExtendOf(c.Paint) != ExtendMode.Pad)
        .Select(static c => new object[] { c.File, c.Name });

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        return GradientStops.Create([.. stops.Select(static s => new GradientStop(s.Offset, s.Color))]);
    }

    private static GradientStops BlackToWhite => Stops((0f, s_black), (1f, s_white));

    private static IEnumerable<PaintFixtureCase> LoadFixtures()
    {
        string folder = PaintFixtureLoader.FixtureDirectory;
        return PaintFixtureLoader.Load(System.IO.Path.Combine(folder, "linear-gradient.json"))
            .Concat(PaintFixtureLoader.Load(System.IO.Path.Combine(folder, "radial-gradient.json")));
    }

    private static ExtendMode ExtendOf(Paint paint)
    {
        return paint switch
        {
            LinearGradientPaint linear => linear.Extend,
            RadialGradientPaint radial => radial.Extend,
            _ => ExtendMode.Pad,
        };
    }

    private static Path Rect(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static RectangleF Box(float left, float top, float right, float bottom)
    {
        return new RectangleF(left, top, right - left, bottom - top);
    }

    // Fills a path with a paint and returns the content stream, the objects and the resources.
    private static (string Content, WrittenObjects Objects, PdfResourceScope Resources) Fill(Paint paint, Path path)
    {
        string content = string.Empty;
        PdfResourceScope resources = new();
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, new PdfContentWriterSettings { OneOperatorPerLine = true });
            Assert.IsTrue(gradients.TryFill(contentWriter, resources, path, FillRule.NonZero, paint));
            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });
        return (content, objects, resources);
    }

    // The reference of spec 03 section 6.5, written from the spec: the parameter of the point, mapped by the extend mode, on the ramp of the stops.
    private static double[]? Reference(Paint paint, double x, double y, out double parameter)
    {
        GradientStops stops;
        ExtendMode extend;
        double? s;
        switch (paint)
        {
            case LinearGradientPaint linear:
                double dx = linear.End.X - linear.Start.X, dy = linear.End.Y - linear.Start.Y;
                s = (((x - linear.Start.X) * dx) + ((y - linear.Start.Y) * dy)) / ((dx * dx) + (dy * dy));
                (stops, extend) = (linear.Stops, linear.Extend);
                break;
            case RadialGradientPaint radial:
                s = ShadingFillReader.LargestRoot(radial.FocalCenter.X, radial.FocalCenter.Y, radial.FocalRadius, radial.Center.X, radial.Center.Y, radial.Radius, x, y);
                (stops, extend) = (radial.Stops, radial.Extend);
                break;
            default:
                throw new AssertFailedException("Not a gradient.");
        }

        parameter = s ?? double.NaN;
        if (s is null)
        {
            return null;
        }

        double t = s.Value;
        if (t < 0 || t > 1)
        {
            t = extend switch
            {
                ExtendMode.Repeat => t - Math.Floor(t),
                ExtendMode.Reflect => (t - (2 * Math.Floor(t / 2))) is var m && m <= 1 ? m : 2 - m,
                _ => Math.Clamp(t, 0, 1),
            };
        }

        return Ramp(stops, t);
    }

    // Piecewise-linear colors between the stops, the later stop at equal offsets, the end colors held outside them.
    private static double[] Ramp(GradientStops stops, double t)
    {
        GradientStop[] all = stops.AsSpan().ToArray();
        if (t <= all[0].Offset)
        {
            return Components(all[0].Color);
        }

        for (int i = 1; i < all.Length; i++)
        {
            if (t < all[i].Offset)
            {
                double f = (t - all[i - 1].Offset) / (all[i].Offset - all[i - 1].Offset);
                double[] a = Components(all[i - 1].Color), b = Components(all[i].Color);
                return [.. a.Select((value, k) => value + (f * (b[k] - value)))];
            }
        }

        return Components(all[^1].Color);
    }

    private static double[] Components(ColorF color)
    {
        return [color.R, color.G, color.B];
    }

    private static Paint Geometry(string name, ExtendMode extend)
    {
        return name switch
        {
            "linear-rotated" => new LinearGradientPaint(new PointF(0, 0), new PointF(10, 0), BlackToWhite, extend, transform: new Matrix3x2(0, 1, -1, 0, 50, 20)),
            "linear-diagonal-scaled" => new LinearGradientPaint(new PointF(5, 5), new PointF(12, 9), Stops((0f, s_red), (0.5f, s_green), (1f, s_blue)), extend, transform: Matrix3x2.CreateScale(1.5f, 0.75f)),
            "concentric" => new RadialGradientPaint(new PointF(0, 0), 0f, new PointF(0, 0), 10f, BlackToWhite, extend),
            "inner-radius" => new RadialGradientPaint(new PointF(0, 0), 4f, new PointF(0, 0), 10f, BlackToWhite, extend),
            "focal-inside" => new RadialGradientPaint(new PointF(3, 1), 1f, new PointF(0, 0), 8f, Stops((0f, s_red), (1f, s_blue)), extend, transform: Matrix3x2.CreateScale(2f, 1f)),
            "shrinking" => new RadialGradientPaint(new PointF(0, 0), 10f, new PointF(1, 0), 2f, BlackToWhite, extend),
            "cone" => new RadialGradientPaint(new PointF(-20, 0), 0f, new PointF(0, 0), 5f, BlackToWhite, extend),
            "cylinder" => new RadialGradientPaint(new PointF(0, 0), 3f, new PointF(10, 0), 3f, BlackToWhite, extend),
            "three-stops-hard-edge" => new LinearGradientPaint(new PointF(0, 0), new PointF(0, 8), Stops((0f, s_red), (0.5f, s_red), (0.5f, s_blue), (1f, s_white)), extend),
            _ => throw new AssertFailedException(name),
        };
    }

    private static string Where(double x, double y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({x}, {y})");
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Axial_DomainIsTheFloorAndCeilingOfTheProjectedCorners()
    {
        // Axis (10, 0) to (20, 0): x = -5 projects to t = -1.5 and x = 37 to t = 2.7, so the domain is [-2 3] and the coordinates move to
        // P0 - 2 (P1 - P0) = (-10, 0) and P0 + 3 (P1 - P0) = (40, 0).
        LinearGradientPaint paint = new(new PointF(10, 0), new PointF(20, 0), BlackToWhite, ExtendMode.Repeat);

        GradientExtent extent = GradientExtension.Evaluate(paint, Box(-5, 0, 37, 5));

        Assert.IsTrue(extent.IsWithin);
        Assert.IsTrue(extent.IsWidened);
        Assert.AreEqual(ExtendMode.Repeat, extent.Mode);
        Assert.AreEqual(-2.0, extent.Start);
        Assert.AreEqual(3.0, extent.End);
        Assert.AreEqual(5L, extent.Repetitions);
        CollectionAssert.AreEqual(new[] { -10.0, 0, 40, 0 }, new[] { extent.C0, extent.C1, extent.C2, extent.C3 });
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Axial_CornersAreProjectedInPaintSpace()
    {
        // The paint transform turns paint x into command y (and moves it by (50, 20)): command y from 20 to 45 is paint x from 0 to 25, t from 0 to 2.5.
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Reflect, transform: new Matrix3x2(0, 1, -1, 0, 50, 20));

        GradientExtent extent = GradientExtension.Evaluate(paint, Box(47, 20, 53, 45));

        Assert.AreEqual(0.0, extent.Start);
        Assert.AreEqual(3.0, extent.End);
        CollectionAssert.AreEqual(new[] { 0.0, 0, 30, 0 }, new[] { extent.C0, extent.C1, extent.C2, extent.C3 });
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Axial_StitchingFunctionHasACopyPerCellEncodedByTheMode()
    {
        LinearGradientPaint repeat = new(new PointF(10, 0), new PointF(20, 0), BlackToWhite, ExtendMode.Repeat);
        LinearGradientPaint reflect = new(new PointF(10, 0), new PointF(20, 0), BlackToWhite, ExtendMode.Reflect);
        Path path = Rect(-5, 0, 37, 5);

        (string content, WrittenObjects objects, _) = Fill(repeat, path);

        // FR-PDF-022: the shading (3), the stitching function it names (4), the stop function that one names (5).
        Assert.AreEqual("<</ShadingType 2/ColorSpace/DeviceRGB/Coords[-10 0 40 0]/Domain[-2 3]/Function 4 0 R/Extend[true true]>>", objects[3]);
        Assert.AreEqual("<</FunctionType 3/Domain[-2 3]/Functions[5 0 R 5 0 R 5 0 R 5 0 R 5 0 R]/Bounds[-1 0 1 2]/Encode[0 1 0 1 0 1 0 1 0 1]>>", objects[4]);
        Assert.AreEqual("<</FunctionType 2/Domain[0 1]/C0[0 0 0]/C1[1 1 1]/N 1>>", objects[5]);
        Assert.AreEqual(3, objects.Count);
        Assert.AreEqual("q\n-5 0 42 5 re\nW\nn\n/Sh1 sh\nQ\n", content);

        (_, WrittenObjects reflected, _) = Fill(reflect, path);

        // Even cells run forward and odd cells backward, also below 0: cell -1 is odd.
        Assert.AreEqual("<</FunctionType 3/Domain[-2 3]/Functions[5 0 R 5 0 R 5 0 R 5 0 R 5 0 R]/Bounds[-1 0 1 2]/Encode[0 1 1 0 0 1 1 0 0 1]>>", reflected[4]);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void BoundsWithinTheFirstCell_AreThePadShading()
    {
        LinearGradientPaint pad = new(new PointF(0, 0), new PointF(100, 0), BlackToWhite);
        LinearGradientPaint repeat = new(new PointF(0, 0), new PointF(100, 0), BlackToWhite, ExtendMode.Repeat);
        Path path = Rect(0, 0, 100, 50);

        Assert.IsFalse(GradientExtension.Evaluate(repeat, path.Bounds).IsWidened);
        (string padContent, WrittenObjects padObjects, _) = Fill(pad, path);
        (string repeatContent, WrittenObjects repeatObjects, _) = Fill(repeat, path);

        Assert.AreEqual(padContent, repeatContent);
        Assert.AreEqual(padObjects[3], repeatObjects[3]);
        Assert.Contains("/Domain[0 1]", repeatObjects[3]);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Radial_GrowingCircles_EndAtTheSmallestIntegerCircleHoldingTheCorners()
    {
        // Concentric circles of radius 0 and 10: the corners of [-13, 13]^2 lie at sqrt(338) = 18.38, t = 1.84, so n1 = 2 and the end circle has radius 20.
        RadialGradientPaint paint = new(new PointF(0, 0), 0f, new PointF(0, 0), 10f, BlackToWhite, ExtendMode.Repeat);

        GradientExtent extent = GradientExtension.Evaluate(paint, Box(-13, -13, 13, 13));

        Assert.AreEqual(0.0, extent.Start);
        Assert.AreEqual(2.0, extent.End);
        Assert.AreEqual(2L, extent.Repetitions);
        CollectionAssert.AreEqual(new[] { 0.0, 0, 0, 0, 0, 20 }, new[] { extent.C0, extent.C1, extent.C2, extent.C3, extent.C4, extent.C5 });
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Radial_FocalInside_EndsAtTheCeilingOfTheLargestCornerParameter()
    {
        RadialGradientPaint paint = new(new PointF(2, 0), 0f, new PointF(0, 0), 10f, BlackToWhite, ExtendMode.Reflect);
        RectangleF box = Box(-31, -12, 25, 17);
        double largest = new[] { (-31.0, -12.0), (25.0, -12.0), (25.0, 17.0), (-31.0, 17.0) }
            .Max(static c => ShadingFillReader.LargestRoot(2, 0, 0, 0, 0, 10, c.Item1, c.Item2)!.Value);

        GradientExtent extent = GradientExtension.Evaluate(paint, box);

        Assert.AreEqual(0.0, extent.Start);
        Assert.AreEqual(Math.Ceiling(largest), extent.End);
        Assert.AreEqual(2 - (2 * extent.End), extent.C3, 1e-12);
        Assert.AreEqual(10 * extent.End, extent.C5, 1e-12);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Radial_InnerRadius_StartsAtTheCircleOfRadiusZero()
    {
        // Radii 4 and 10: the circle of radius 0 is at s = -4/6, and points inside the focal circle have parameters down to it, which repeat too.
        RadialGradientPaint repeat = new(new PointF(0, 0), 4f, new PointF(0, 0), 10f, BlackToWhite, ExtendMode.Repeat);
        RadialGradientPaint reflect = new(new PointF(0, 0), 4f, new PointF(0, 0), 10f, BlackToWhite, ExtendMode.Reflect);
        Path path = Rect(-13, -13, 13, 13);

        GradientExtent extent = GradientExtension.Evaluate(repeat, path.Bounds);
        Assert.AreEqual(-666_667L, extent.StartUnits);
        Assert.AreEqual(3_000_000L, extent.EndUnits);
        Assert.AreEqual(4L, extent.Repetitions);

        (_, WrittenObjects objects, _) = Fill(repeat, path);
        Assert.AreEqual("<</ShadingType 3/ColorSpace/DeviceRGB/Coords[0 0 0 0 0 22]/Domain[-0.666667 3]/Function 4 0 R/Extend[true true]>>", objects[3]);
        Assert.AreEqual("<</FunctionType 3/Domain[-0.666667 3]/Functions[5 0 R 5 0 R 5 0 R 5 0 R]/Bounds[0 1 2]/Encode[0.333333 1 0 1 0 1 0 1]>>", objects[4]);

        (_, WrittenObjects reflected, _) = Fill(reflect, path);
        Assert.AreEqual("<</FunctionType 3/Domain[-0.666667 3]/Functions[5 0 R 5 0 R 5 0 R 5 0 R]/Bounds[0 1 2]/Encode[0.666667 0 0 1 1 0 0 1]>>", reflected[4]);

        // Bounds that stay outside the focal circle start at 0, as spec 27 section 6.5 step 4 says.
        GradientExtent outside = GradientExtension.Evaluate(repeat, Box(5, -2, 13, 2));
        Assert.AreEqual(0.0, outside.Start);
        Assert.AreEqual(2.0, outside.End);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Radial_ShrinkingCircles_EndAtTheCircleOfRadiusZero()
    {
        // Radius 10 at the focal center and 2 at (1, 0): the radius is 0 at s = 1.25, whose center (1.25, 0) lies in the bounds.
        RadialGradientPaint paint = new(new PointF(0, 0), 10f, new PointF(1, 0), 2f, BlackToWhite, ExtendMode.Repeat);
        double smallest = new[] { (-20.0, -20.0), (20.0, -20.0), (20.0, 20.0), (-20.0, 20.0) }
            .Min(static c => ShadingFillReader.LargestRoot(0, 0, 10, 1, 0, 2, c.Item1, c.Item2)!.Value);

        GradientExtent extent = GradientExtension.Evaluate(paint, Box(-20, -20, 20, 20));

        Assert.AreEqual(Math.Floor(smallest), extent.Start);
        Assert.AreEqual(1.25, extent.End);
        Assert.AreEqual(0.0, extent.C5, "The end circle has radius 0.");
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Radial_FocalCircleTouchingTheEndCircle_IsUnboundedAcrossTheTangent()
    {
        // All circles pass through (10, 0); points near the line x = 10 have parameters without bound, so no domain covers bounds that cross it.
        RadialGradientPaint paint = new(new PointF(10, 0), 0f, new PointF(0, 0), 10f, BlackToWhite, ExtendMode.Repeat);

        GradientExtent across = GradientExtension.Evaluate(paint, Box(-20, -5, 15, 5));
        GradientExtent before = GradientExtension.Evaluate(paint, Box(-20, -5, 9, 5));

        Assert.IsFalse(across.IsWithin);
        Assert.AreEqual(long.MaxValue, across.Repetitions);
        Assert.IsTrue(before.IsWithin);
        Assert.AreEqual(2.0, before.End, "The corner (-20, 5) has the largest parameter, 925 / 600.");
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Radial_BoundsThatNoCircleMeets_KeepTheUnitDomain()
    {
        // A cone from (-20, 0) opening to radius 5 at the origin never reaches far above the axis on its left.
        RadialGradientPaint paint = new(new PointF(-20, 0), 0f, new PointF(0, 0), 5f, BlackToWhite, ExtendMode.Repeat);

        GradientExtent extent = GradientExtension.Evaluate(paint, Box(-40, 30, -30, 40));

        Assert.IsTrue(extent.IsWithin);
        Assert.IsFalse(extent.IsWidened);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void PadAndOneStop_AreNeverWidened()
    {
        RectangleF far = Box(-1000, -1000, 1000, 1000);

        Assert.IsFalse(GradientExtension.Evaluate(new LinearGradientPaint(new PointF(0, 0), new PointF(1, 0), BlackToWhite), far).IsWidened);
        Assert.IsFalse(GradientExtension.Evaluate(new LinearGradientPaint(new PointF(0, 0), new PointF(1, 0), GradientStops.Solid(s_red), ExtendMode.Repeat), far).IsWidened);
        Assert.IsFalse(GradientExtension.Evaluate(new RadialGradientPaint(new PointF(0, 0), 0f, new PointF(0, 0), 1f, GradientStops.Solid(s_red), ExtendMode.Reflect), far).IsWidened);
        Assert.IsFalse(GradientExtension.Evaluate(new LinearGradientPaint(new PointF(0, 0), new PointF(1, 0), BlackToWhite, ExtendMode.Repeat, transform: Matrix3x2.CreateScale(0f, 1f)), far).IsWidened);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    [DataRow(10_240f, true, 1_024L)]
    [DataRow(10_241f, false, 1_025L)]
    public void RepetitionLimit_Is1024Copies(float right, bool within, long repetitions)
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Repeat);

        GradientExtent extent = GradientExtension.Evaluate(paint, Box(0, 0, right, 1));

        Assert.AreEqual(within, extent.IsWithin);
        Assert.AreEqual(repetitions, extent.Repetitions);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Check_ReportsPS2711OncePerPage()
    {
        CollectingDiagnosticsSink sink = new();
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Reflect);
        _ = WrittenObjects.Capture(writer =>
        {
            GradientExtension extension = new(writer, new DiagnosticsReporter(sink)) { PageIndex = 2 };
            Assert.IsTrue(extension.Check(paint, Box(0, 0, 100, 1)).IsWithin);
            Assert.AreEqual(0, extension.RasterizedCount);

            Assert.IsFalse(extension.Check(paint, Box(-10_000, 0, 10_000, 1)).IsWithin);
            Assert.IsFalse(extension.Check(paint, Box(0, 0, 20_000, 1)).IsWithin);
            Assert.AreEqual(2, extension.RasterizedCount);
        });

        Diagnostic diagnostic = sink.Diagnostics.Single();
        Assert.AreEqual("PS2711", diagnostic.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains(new KeyValuePair<string, string>("page", "2"), diagnostic.Arguments);
        Assert.Contains(new KeyValuePair<string, string>("repetitions", "2000"), diagnostic.Arguments);
        Assert.Contains(new KeyValuePair<string, string>("limit", "1024"), diagnostic.Arguments);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void FillOverTheLimit_IsRefusedWithNothingWritten()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Repeat);
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output);
            NotSupportedException error = Assert.ThrowsExactly<NotSupportedException>(
                () => gradients.TryFill(content, new PdfResourceScope(), Rect(-10_000, 0, 10_000, 5), FillRule.NonZero, paint));
            Assert.Contains("PS2711", error.Message);
            Assert.AreEqual(0, output.WrittenCount);
            Assert.AreEqual(0, gradients.ShadingCount);
        });

        Assert.AreEqual(0, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    [Requirement("RR-PDF-002")]
    [DynamicData(nameof(Geometries))]
    public void RepeatAndReflect_ReadAsTheReferenceAtEveryPoint(string name)
    {
        foreach (ExtendMode extend in new[] { ExtendMode.Repeat, ExtendMode.Reflect })
        {
            Paint paint = Geometry(name, extend);
            Matrix3x2 transform = paint is LinearGradientPaint l ? l.Transform : ((RadialGradientPaint)paint).Transform;
            Path path = Rect(-25, -18, 31, 23);
            (string content, WrittenObjects objects, PdfResourceScope resources) = Fill(paint, path);
            ShadingFillReader reader = new(content, objects, resources);
            Assert.IsTrue(Matrix3x2.Invert(transform, out Matrix3x2 inverse));

            int compared = 0, mismatched = 0;
            for (float x = -24.7f; x <= 31f; x += 0.9f)
            {
                for (float y = -17.3f; y <= 23f; y += 0.9f)
                {
                    var local = Vector2.Transform(new Vector2(x, y), inverse);
                    double[]? expected = Reference(paint, local.X, local.Y, out double s);
                    double[]? painted = reader.ColorAt(x, y);
                    string where = name + " " + extend.ToString() + " at " + Where(x, y);

                    // Seams of the repeat mode and of hard edges, and the rim of a cone, are left out: both sides are right there.
                    double fraction = s - Math.Floor(s);
                    if (!double.IsNaN(s) && (fraction < 1e-3 || fraction > 1 - 1e-3 || Math.Abs(fraction - 0.5) < 1e-3))
                    {
                        continue;
                    }

                    if ((expected is null) != (painted is null))
                    {
                        mismatched++;
                        continue;
                    }

                    if (expected is null)
                    {
                        continue;
                    }

                    for (int k = 0; k < 3; k++)
                    {
                        Assert.AreEqual(expected[k], painted![k], ColorBound, where);
                    }

                    Assert.AreEqual(1.0, painted![3], where);
                    compared++;
                }
            }

            Assert.IsGreaterThan(300, compared, name);
            Assert.IsLessThanOrEqualTo(compared / 100, mismatched, name + ": painted where the reference paints nothing, or the reverse");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    [Requirement("RR-PDF-002")]
    [DynamicData(nameof(FixtureCases))]
    public void FixtureCase_ReadsAsTheClosedFormColors(string file, string name)
    {
        PaintFixtureCase fixture = LoadFixtures().Single(c => c.File == file && c.Name == name);
        float left = fixture.Samples.Min(static s => s.Point.X) - 3, right = fixture.Samples.Max(static s => s.Point.X) + 3;
        float top = fixture.Samples.Min(static s => s.Point.Y) - 3, bottom = fixture.Samples.Max(static s => s.Point.Y) + 3;
        (string content, WrittenObjects objects, PdfResourceScope resources) = Fill(fixture.Paint, Rect(left, top, right, bottom));
        ShadingFillReader reader = new(content, objects, resources);

        int checkedSamples = 0;
        foreach (PaintFixtureSample sample in fixture.Samples)
        {
            if (sample.IsBoundary)
            {
                continue;
            }

            double[]? painted = reader.ColorAt(sample.Point.X, sample.Point.Y);
            string where = name + " at " + Where(sample.Point.X, sample.Point.Y);
            Assert.IsNotNull(painted, where + " is painted");
            double bound = Math.Max(ColorBound, sample.Tolerance);
            Assert.AreEqual(sample.Expected.R, painted[0], bound, where + " red");
            Assert.AreEqual(sample.Expected.G, painted[1], bound, where + " green");
            Assert.AreEqual(sample.Expected.B, painted[2], bound, where + " blue");
            checkedSamples++;
        }

        Assert.IsGreaterThan(0, checkedSamples);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void EqualDomains_ShareTheStitchingFunction()
    {
        LinearGradientPaint repeat = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Repeat);
        LinearGradientPaint reflect = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Reflect);
        int[] numbers = new int[4];
        int functions = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            numbers[0] = gradients.GetShading(repeat, Box(0, 0, 25, 5));
            numbers[1] = gradients.GetShading(repeat, Box(1, 2, 29, 9));
            numbers[2] = gradients.GetShading(reflect, Box(0, 0, 25, 5));
            numbers[3] = gradients.GetShading(repeat, Box(0, 0, 45, 5));
            functions = gradients.Extension.FunctionCount;
        });

        Assert.AreEqual(numbers[0], numbers[1], "Both bounds give the domain [0 3].");
        Assert.AreNotEqual(numbers[0], numbers[2]);
        Assert.AreNotEqual(numbers[0], numbers[3]);
        Assert.AreEqual(3, functions);

        // The stop function is one object for all three stitching functions.
        Assert.AreEqual(1, objects.Order.Count(n => objects[n].StartsWith("<</FunctionType 2", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-115")]
    public void Arguments_AreChecked()
    {
        LinearGradientPaint repeat = new(new PointF(0, 0), new PointF(10, 0), BlackToWhite, ExtendMode.Repeat);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => GradientExtension.Evaluate(null!, default));
        _ = Assert.ThrowsExactly<ArgumentException>(() => GradientExtension.Evaluate(new SolidPaint(s_red), default));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new GradientExtension(null!));
        _ = WrittenObjects.Capture(writer =>
        {
            GradientExtension extension = new(writer);
            GradientExtent tooMany = GradientExtension.Evaluate(repeat, Box(0, 0, 100_000, 1));
            _ = Assert.ThrowsExactly<ArgumentException>(() => extension.GetFunction("key", tooMany, static () => 1));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => extension.GetFunction(null!, default, static () => 1));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => extension.GetFunction("key", default, null!));

            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            _ = Assert.ThrowsExactly<ArgumentException>(() => gradients.GetShading(repeat));

            int number = writer.AllocateObjectNumber();
            _ = writer.BeginObject(number);
            GradientExtent widened = GradientExtension.Evaluate(repeat, Box(0, 0, 25, 1));
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => extension.GetFunction("key", widened, static () => 1));
            writer.Values.WriteNull();
            writer.EndObject();
        });
    }
}
