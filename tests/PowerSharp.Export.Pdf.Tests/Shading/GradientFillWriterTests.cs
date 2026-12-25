// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Shading;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Shading;

/// <summary>
/// Tests of the axial and radial shadings (T27.06.02, spec 27 FR-PDF-110, FR-PDF-111, SR-PDF-041, SR-PDF-042, section 6.5 step 1): the
/// shading dictionaries of ISO 32000-2 Tables 77 to 79 and the operators <c>q path W n cm /Shn sh Q</c>, written by hand; and, in place of a
/// viewer, a reading of the written shading by the rules of ISO 32000-2 section 8.7.4.5 at the analytic samples of the paint fixtures and at
/// points of a rotated and scaled gradient, compared with the closed-form colors within RR-PDF-002 (2/255).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class GradientFillWriterTests
{
    private const double ColorBound = 2.0 / 255.0;

    private static readonly string[] s_coveredCases =
        ["two-stops-pad", "hard-stop", "linear-light-interpolation", "transform-scale", "transform-rotate-90", "concentric-pad", "focal-outside-cone", "transform-scale-translate"];

    private static readonly int[] s_sharedNumbers = [3, 3, 5];
    private static readonly string[] s_sharedNames = ["Sh1", "Sh1", "Sh2"];

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_blue = new(0f, 0f, 1f, 1f);
    private static readonly ColorF s_black = new(0f, 0f, 0f, 1f);
    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    private static readonly Path s_rect = new PathBuilder()
        .MoveTo(new Vector2(0, 0))
        .LineTo(new Vector2(100, 0))
        .LineTo(new Vector2(100, 50))
        .LineTo(new Vector2(0, 50))
        .Close()
        .ToPath();

    // A clip far larger than any sample of the fixtures, so the shading is read everywhere.
    private static readonly Path s_everywhere = new PathBuilder()
        .MoveTo(new Vector2(-10_000, -10_000))
        .LineTo(new Vector2(10_000, -10_000))
        .LineTo(new Vector2(10_000, 10_000))
        .LineTo(new Vector2(-10_000, 10_000))
        .Close()
        .ToPath();

    /// <summary>Gets the shadable cases of the linear and radial paint fixtures: pad (or one stop) and opaque stops.</summary>
    public static IEnumerable<object[]> FixtureCases => LoadFixtures()
        .Where(static c => IsShadable(c.Paint))
        .Select(static c => new object[] { c.File, c.Name });

    private static GradientStops Stops(params (float Offset, ColorF Color)[] stops)
    {
        return GradientStops.Create([.. stops.Select(static s => new GradientStop(s.Offset, s.Color))]);
    }

    private static IEnumerable<PaintFixtureCase> LoadFixtures()
    {
        string folder = PaintFixtureLoader.FixtureDirectory;
        return PaintFixtureLoader.Load(System.IO.Path.Combine(folder, "linear-gradient.json"))
            .Concat(PaintFixtureLoader.Load(System.IO.Path.Combine(folder, "radial-gradient.json")));
    }

    private static bool IsShadable(Paint paint)
    {
        (GradientStops stops, ExtendMode extend) = paint switch
        {
            LinearGradientPaint linear => (linear.Stops, linear.Extend),
            RadialGradientPaint radial => (radial.Stops, radial.Extend),
            _ => (GradientStops.Solid(s_black), ExtendMode.Repeat),
        };

        bool opaque = stops.AsSpan().ToArray().All(static s => s.Color.A == 1f);
        return opaque && (extend == ExtendMode.Pad || stops.IsSolid);
    }

    // Fills a path with a paint and returns the content stream, the objects and the resources.
    private static (string Content, WrittenObjects Objects, PdfResourceScope Resources) Fill(
        Paint paint,
        Path? path = null,
        FillRule fillRule = FillRule.NonZero,
        PdfContentWriterSettings? settings = null)
    {
        string content = string.Empty;
        PdfResourceScope resources = new();
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, settings ?? new PdfContentWriterSettings { OneOperatorPerLine = true });
            Assert.IsTrue(gradients.TryFill(contentWriter, resources, path ?? s_rect, fillRule, paint));
            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });
        return (content, objects, resources);
    }

    private static string Axial(string coords, int function)
    {
        return "<</ShadingType 2/ColorSpace/DeviceRGB/Coords[" + coords + "]/Domain[0 1]/Function "
            + function.ToString(CultureInfo.InvariantCulture) + " 0 R/Extend[true true]>>";
    }

    private static string Radial(string coords, int function)
    {
        return "<</ShadingType 3/ColorSpace/DeviceRGB/Coords[" + coords + "]/Domain[0 1]/Function "
            + function.ToString(CultureInfo.InvariantCulture) + " 0 R/Extend[true true]>>";
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    [Requirement("SR-PDF-041")]
    public void LinearGradient_IsAnAxialShadingWithItsPointsAsCoords()
    {
        LinearGradientPaint paint = new(new PointF(10, 20), new PointF(110, 20), Stops((0f, s_red), (1f, s_blue)));

        (string content, WrittenObjects objects, PdfResourceScope resources) = Fill(paint);

        // FR-PDF-022: the shading (3) is numbered before the function it names (4), which is written first.
        Assert.AreEqual(Axial("10 20 110 20", 4), objects[3]);
        Assert.AreEqual("<</FunctionType 2/Domain[0 1]/C0[1 0 0]/C1[0 0 1]/N 1>>", objects[4]);
        Assert.AreEqual(2, objects.Count);
        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n/Sh1 sh\nQ\n", content);
        Assert.IsTrue(resources.TryGetName(PdfResourceKind.Shading, 3, out string? name));
        Assert.AreEqual("Sh1", name);
    }

    [TestMethod]
    [Requirement("FR-PDF-111")]
    [Requirement("SR-PDF-042")]
    public void RadialGradient_IsARadialShadingWithTheFocalCircleFirst()
    {
        RadialGradientPaint paint = new(new PointF(20, 25), 2.5f, new PointF(50, 25), 40f, Stops((0f, s_white), (0.5f, s_red), (1f, s_black)));

        (string content, WrittenObjects objects, _) = Fill(paint);

        Assert.AreEqual(Radial("20 25 2.5 50 25 40", 4), objects[3]);
        StringAssert.StartsWith(objects[4], "<</FunctionType 3/Domain[0 1]/Functions[5 0 R 6 0 R]/Bounds[0.5]");
        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n/Sh1 sh\nQ\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    [Requirement("SR-PDF-041")]
    public void PaintTransform_IsACmAfterTheClip()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_black), (1f, s_white)), transform: Matrix3x2.CreateTranslation(15, 25));

        (string content, _, _) = Fill(paint);

        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n1 0 0 1 15 25 cm\n/Sh1 sh\nQ\n", content);
    }

    [TestMethod]
    [Requirement("SR-PDF-041")]
    public void RotatedAndScaledGradient_WritesTheProductAsOneCm()
    {
        // Scale (2, 0.5) then rotate 30 degrees: [2 cos, 2 sin; -0.5 sin, 0.5 cos] = [1.7321 1; -0.25 0.433] at 1/10,000.
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 0.5f) * Matrix3x2.CreateRotation(MathF.PI / 6f);
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_black), (1f, s_white)), transform: transform);

        (string content, WrittenObjects objects, _) = Fill(paint);

        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n1.7321 1 -0.25 0.433 0 0 cm\n/Sh1 sh\nQ\n", content);
        Assert.AreEqual(Axial("0 0 10 0", 4), objects[3], "The coordinates stay in paint space.");
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void RotatedAndScaledGradient_ReadsAsTheGradientAtEveryPoint()
    {
        // A point that the transform maps from paint space (x, y) has t = x / 10 and the gray t; the written shading must agree within 2/255.
        Matrix3x2 transform = Matrix3x2.CreateScale(2f, 0.5f) * Matrix3x2.CreateRotation(MathF.PI / 6f) * Matrix3x2.CreateTranslation(40, -10);
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_black), (1f, s_white)), transform: transform);
        (string content, WrittenObjects objects, _) = Fill(paint, s_everywhere);
        PdfShadingReader reader = new(content, objects);

        for (float x = -5f; x <= 15f; x += 0.5f)
        {
            foreach (float y in new[] { -30f, 0f, 7f, 100f })
            {
                var page = Vector2.Transform(new Vector2(x, y), transform);
                double gray = Math.Clamp(x / 10.0, 0.0, 1.0);
                double[]? painted = reader.ColorAt(page.X, page.Y);
                Assert.IsNotNull(painted);
                Assert.AreEqual(gray, painted[0], ColorBound, Where(x, y));
                Assert.AreEqual(gray, painted[1], ColorBound, Where(x, y));
                Assert.AreEqual(gray, painted[2], ColorBound, Where(x, y));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-111")]
    public void ScaledRadialGradient_ReadsAsTheGradientAtEveryPoint()
    {
        // Concentric circles of radius 0 and 10 at the origin, scaled by (3, 1) and rotated 45 degrees: t is the paint-space distance / 10.
        Matrix3x2 transform = Matrix3x2.CreateScale(3f, 1f) * Matrix3x2.CreateRotation(MathF.PI / 4f);
        RadialGradientPaint paint = new(new PointF(0, 0), 0f, new PointF(0, 0), 10f, Stops((0f, s_black), (1f, s_white)), transform: transform);
        (string content, WrittenObjects objects, _) = Fill(paint, s_everywhere);
        PdfShadingReader reader = new(content, objects);

        for (float x = -12f; x <= 12f; x += 1.5f)
        {
            for (float y = -12f; y <= 12f; y += 1.5f)
            {
                var page = Vector2.Transform(new Vector2(x, y), transform);
                double gray = Math.Clamp(Math.Sqrt((x * x) + (y * y)) / 10.0, 0.0, 1.0);
                double[]? painted = reader.ColorAt(page.X, page.Y);
                Assert.IsNotNull(painted);
                Assert.AreEqual(gray, painted[0], ColorBound, Where(x, y));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    [Requirement("FR-PDF-111")]
    [DynamicData(nameof(FixtureCases))]
    public void FixtureCase_ReadsAsTheClosedFormColors(string file, string name)
    {
        PaintFixtureCase fixture = LoadFixtures().Single(c => c.File == file && c.Name == name);
        (string content, WrittenObjects objects, _) = Fill(fixture.Paint, s_everywhere);
        PdfShadingReader reader = new(content, objects);

        int checkedSamples = 0;
        foreach (PaintFixtureSample sample in fixture.Samples)
        {
            if (sample.IsBoundary)
            {
                continue;
            }

            double[]? painted = reader.ColorAt(sample.Point.X, sample.Point.Y);
            string where = name + " at " + Where(sample.Point.X, sample.Point.Y);
            if (sample.Expected.A == 0f)
            {
                Assert.IsNull(painted, where + " is not painted");
                checkedSamples++;
                continue;
            }

            Assert.AreEqual(1f, sample.Expected.A, where);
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
    [Requirement("FR-PDF-110")]
    public void FixtureCases_CoverBothShadingsAndTheTransforms()
    {
        string[] names = [.. FixtureCases.Select(static c => (string)c[1])];

        CollectionAssert.IsSubsetOf(
            s_coveredCases,
            names);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void EvenOddFill_ClipsWithWStar()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_black), (1f, s_white)));

        (string content, _, _) = Fill(paint, fillRule: FillRule.EvenOdd);

        Assert.AreEqual("q\n0 0 100 50 re\nW*\nn\n/Sh1 sh\nQ\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void EqualGradients_ShareOneShading()
    {
        // Two paints with equal geometry and stops but different transforms and alpha modes (all stops opaque) are one shading.
        LinearGradientPaint first = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)));
        LinearGradientPaint second = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)), alphaInterpolation: AlphaInterpolation.Straight, transform: Matrix3x2.CreateScale(3));
        LinearGradientPaint other = new(new PointF(0, 0), new PointF(20, 0), Stops((0f, s_red), (1f, s_blue)));

        int count = 0;
        int[] numbers = [];
        string[] names = [];
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            PdfResourceScope page1 = new();
            PdfResourceScope page2 = new();
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output);
            Assert.IsTrue(gradients.TryFill(content, page1, s_rect, FillRule.NonZero, first));
            Assert.IsTrue(gradients.TryFill(content, page2, s_rect, FillRule.NonZero, second));
            Assert.IsTrue(gradients.TryFill(content, page2, s_rect, FillRule.NonZero, other));
            content.Finish();
            numbers = [gradients.GetShading(first), gradients.GetShading(second), gradients.GetShading(other)];
            _ = page1.TryGetName(PdfResourceKind.Shading, numbers[0], out string? a);
            _ = page2.TryGetName(PdfResourceKind.Shading, numbers[1], out string? b);
            _ = page2.TryGetName(PdfResourceKind.Shading, numbers[2], out string? c);
            names = [a!, b!, c!];
            count = gradients.ShadingCount;
        });

        // The third gradient has another axis and the same function: a new shading (5) that names function 4 again.
        CollectionAssert.AreEqual(s_sharedNumbers, numbers);
        CollectionAssert.AreEqual(s_sharedNames, names);
        Assert.AreEqual(2, count);
        Assert.AreEqual(3, objects.Count);
        Assert.AreEqual(Axial("0 0 20 0", 4), objects[5]);
    }

    // Between visible stops of different alpha, premultiplied colors are others than straight ones, in both spaces; with one alpha they are the same.
    [TestMethod]
    [Requirement("FR-DLS-032")]
    [DataRow(0.25f, 4)]
    [DataRow(1f, 2)]
    public void AlphaInterpolation_CountsBetweenStopsOfDifferentAlpha(float alpha, int expected)
    {
        int count = 0;
        _ = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            foreach (GradientSpace space in Enum.GetValues<GradientSpace>())
            {
                foreach (AlphaInterpolation mode in Enum.GetValues<AlphaInterpolation>())
                {
                    _ = gradients.GetShading(new LinearGradientPaint(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, alpha))), space: space, alphaInterpolation: mode));
                }
            }

            count = gradients.ShadingCount;
        });

        Assert.AreEqual(expected, count);
    }

    [TestMethod]
    [Requirement("FR-PDF-116")]
    public void LinearSrgbGradient_NamesAStitchingFunctionOfInsertedStops()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_black), (1f, s_white)), space: GradientSpace.LinearSrgb);

        (_, WrittenObjects objects, _) = Fill(paint);

        Assert.AreEqual(Axial("0 0 10 0", 4), objects[3]);
        StringAssert.StartsWith(objects[4], "<</FunctionType 3/Domain[0 1]/Functions[");
        Assert.IsGreaterThan(10, WrittenObjects.ReferencesAfter(objects[4], "Functions").Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void LinearGradientWithoutAxis_IsTheLastStopAsASolidFill()
    {
        LinearGradientPaint paint = new(new PointF(3, 3), new PointF(3, 3), Stops((0f, s_red), (1f, s_blue)), ExtendMode.Repeat);

        (string content, WrittenObjects objects, PdfResourceScope resources) = Fill(paint);

        Assert.AreEqual("0 0 1 rg\n0 0 100 50 re\nf\n", content);
        Assert.AreEqual(0, objects.Count);
        Assert.IsTrue(resources.IsEmpty);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void LinearGradientWithOneStop_IsASolidFillInAnyExtendMode()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), GradientStops.Solid(new ColorF(0.25f, 0.5f, 0.75f, 1f)), ExtendMode.Reflect);

        (string content, WrittenObjects objects, _) = Fill(paint);

        Assert.AreEqual("0.25 0.5 0.75 rg\n0 0 100 50 re\nf\n", content);
        Assert.AreEqual(0, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-111")]
    public void RadialGradientWithOneStop_IsAShadingWhateverTheExtendMode()
    {
        // The circles still decide where it paints, so it stays a shading; one color makes repeat the same as pad.
        RadialGradientPaint paint = new(new PointF(-20, 0), 0f, new PointF(0, 0), 5f, GradientStops.Solid(s_red), ExtendMode.Repeat);

        (string content, WrittenObjects objects, _) = Fill(paint);

        Assert.AreEqual(Radial("-20 0 0 0 0 5", 4), objects[3]);
        Assert.AreEqual("<</FunctionType 2/Domain[0 1]/C0[1 0 0]/C1[1 0 0]/N 1>>", objects[4]);
        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n/Sh1 sh\nQ\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-111")]
    public void IdenticalCircles_AreTheLastStopForRadiusZeroAndNothingOtherwise()
    {
        RadialGradientPaint point = new(new PointF(5, 5), 0f, new PointF(5, 5), 0f, Stops((0f, s_red), (1f, s_blue)));
        RadialGradientPaint circle = new(new PointF(5, 5), 10f, new PointF(5, 5), 10f, Stops((0f, s_red), (1f, s_blue)));

        (string pointContent, WrittenObjects pointObjects, _) = Fill(point);
        (string circleContent, WrittenObjects circleObjects, _) = Fill(circle);

        Assert.AreEqual("0 0 1 rg\n0 0 100 50 re\nf\n", pointContent);
        Assert.AreEqual(0, pointObjects.Count);
        Assert.AreEqual(string.Empty, circleContent);
        Assert.AreEqual(0, circleObjects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void SingularTransformOrTransparentStops_DrawNothing()
    {
        LinearGradientPaint singular = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)), transform: new Matrix3x2(1, 2, 2, 4, 0, 0));
        LinearGradientPaint invisible = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, new ColorF(1f, 0f, 0f, 0f)), (1f, new ColorF(0f, 0f, 1f, 0f))));

        (string singularContent, WrittenObjects singularObjects, PdfResourceScope singularResources) = Fill(singular);
        (string invisibleContent, WrittenObjects invisibleObjects, _) = Fill(invisible);

        Assert.AreEqual(string.Empty, singularContent);
        Assert.AreEqual(0, singularObjects.Count);
        Assert.IsTrue(singularResources.IsEmpty);
        Assert.AreEqual(string.Empty, invisibleContent);
        Assert.AreEqual(0, invisibleObjects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void TransformThatRoundsToSingular_DrawsNothing()
    {
        // Invertible in floats, but its entries round to 0 at 1/10,000, so no cm could express it.
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)), transform: Matrix3x2.CreateScale(0.00001f));

        (string content, _, _) = Fill(paint);

        Assert.AreEqual(string.Empty, content);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void EmptyPath_DrawsNothing()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)));

        (string content, WrittenObjects objects, _) = Fill(paint, Path.Empty);

        Assert.AreEqual(string.Empty, content);
        Assert.AreEqual(0, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    [Requirement("FR-PDF-115")]
    public void AlphaStopsWithoutSoftMasks_AreRefusedAndRepeatOrReflectAreShadings()
    {
        // T27.06.03 needs an AlphaGradientWriter (AlphaGradientWriterTests); T27.06.04 widens the domain (GradientExtensionTests).
        LinearGradientPaint alpha = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0.5f))));
        LinearGradientPaint repeat = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)), ExtendMode.Repeat);
        RadialGradientPaint reflect = new(new PointF(0, 0), 0f, new PointF(0, 0), 10f, Stops((0f, s_red), (1f, s_blue)), ExtendMode.Reflect);

        _ = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output);
            PdfResourceScope resources = new();
            _ = Assert.ThrowsExactly<NotSupportedException>(() => gradients.TryFill(content, resources, s_rect, FillRule.NonZero, alpha));
            Assert.AreEqual(0, gradients.ShadingCount);
            Assert.AreEqual(0, output.WrittenCount);
            Assert.IsTrue(gradients.TryFill(content, resources, s_rect, FillRule.NonZero, repeat));
            Assert.IsTrue(gradients.TryFill(content, resources, s_rect, FillRule.NonZero, reflect));
            Assert.AreEqual(2, gradients.ShadingCount);
            Assert.AreEqual(2, gradients.Extension.FunctionCount);
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void TranslucentSolidFill_NeedsTheOpacityStates()
    {
        LinearGradientPaint paint = new(new PointF(3, 3), new PointF(3, 3), Stops((0f, s_red), (1f, new ColorF(0f, 0f, 1f, 0.5f))));

        _ = Assert.ThrowsExactly<NotSupportedException>(() => Fill(paint));

        (string content, _, _) = Fill(paint, settings: new PdfContentWriterSettings { OneOperatorPerLine = true, OpacityStates = new OpacityStateBinding(new FakeRegistry(), new PdfResourceScope()) });
        Assert.AreEqual("0 0 1 rg\n/GS1 gs\n0 0 100 50 re\nf\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void ShadingAfterATranslucentFill_ResetsTheFillOpacityInItsScope()
    {
        // The shading is opaque, so the 0.5 of the red fill before it must not apply to it; after the Q it is in effect again.
        var registry = new FakeRegistry();
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)));
        string content = string.Empty;
        _ = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, new PdfContentWriterSettings { OneOperatorPerLine = true, OpacityStates = new OpacityStateBinding(registry, new PdfResourceScope()) });
            contentWriter.FillPath(s_rect, FillRule.NonZero, new ColorF(1f, 0f, 0f, 0.5f));
            Assert.IsTrue(gradients.TryFill(contentWriter, new PdfResourceScope(), s_rect, FillRule.NonZero, paint));
            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
        });

        Assert.AreEqual("1 0 0 rg\n/GS1 gs\n0 0 100 50 re\nf\nq\n/GS2 gs\n0 0 100 50 re\nW\nn\n/Sh1 sh\nQ\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void DepthLimit_WritesNothingAndSaysSo()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)));
        _ = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output, new PdfContentWriterSettings { OneOperatorPerLine = true, MaxSaveDepth = 1 });
            Assert.IsTrue(content.TrySaveState());
            int before = output.WrittenCount;
            Assert.IsFalse(gradients.TryFill(content, new PdfResourceScope(), s_rect, FillRule.NonZero, paint));
            Assert.AreEqual(before, output.WrittenCount);
            content.RestoreState();
            content.Finish();
        });
    }

    [TestMethod]
    [Requirement("FR-PDF-043")]
    public void CoordinatesBeyondTheRealLimit_AreClampedAndCounted()
    {
        LinearGradientPaint paint = new(new PointF(-40_000, 0), new PointF(100_000, 0.5f), Stops((0f, s_red), (1f, s_blue)));
        int clamped = -1;
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer), PdfContentWriterSettings.Pdf14MaxRealMagnitude);
            _ = gradients.GetShading(paint);
            clamped = gradients.TakeClampedValueCount();
            Assert.AreEqual(0, gradients.TakeClampedValueCount());
        });

        Assert.AreEqual(Axial("-32767 0 32767 0.5", 4), objects[3]);
        Assert.AreEqual(2, clamped);
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void ObjectNumbers_DependOnTheRequestsOnly()
    {
        static WrittenObjects Write()
        {
            return WrittenObjects.Capture(writer =>
            {
                GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
                _ = gradients.GetShading(new RadialGradientPaint(new PointF(1, 2), 0f, new PointF(3, 4), 5f, Stops((0f, s_red), (0.3f, s_white), (1f, s_blue))));
                _ = gradients.GetShading(new LinearGradientPaint(new PointF(0, 0), new PointF(0, 9), Stops((0f, s_black), (1f, s_white)), space: GradientSpace.LinearSrgb));
            });
        }

        WrittenObjects first = Write();
        WrittenObjects second = Write();

        CollectionAssert.AreEqual(first.Order.ToArray(), second.Order.ToArray());
        foreach (int number in first.Order)
        {
            Assert.AreEqual(first[number], second[number]);
        }

        // Dense: every number from 3 up to the largest is written.
        CollectionAssert.AreEquivalent(Enumerable.Range(3, first.Count).ToArray(), first.Order.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-110")]
    public void Arguments_AreChecked()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_blue)));
        _ = WrittenObjects.Capture(writer =>
        {
            StopFunctionBuilder functions = new(writer);
            GradientFillWriter gradients = new(writer, functions);
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output);
            PdfResourceScope resources = new();
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => gradients.TryFill(null!, resources, s_rect, FillRule.NonZero, paint));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => gradients.TryFill(content, null!, s_rect, FillRule.NonZero, paint));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => gradients.TryFill(content, resources, null!, FillRule.NonZero, paint));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => gradients.TryFill(content, resources, s_rect, FillRule.NonZero, null!));
            _ = Assert.ThrowsExactly<ArgumentException>(() => gradients.TryFill(content, resources, s_rect, FillRule.NonZero, new SolidPaint(s_red)));
            _ = Assert.ThrowsExactly<ArgumentException>(() => gradients.GetShading(new LinearGradientPaint(new PointF(1, 1), new PointF(1, 1), Stops((0f, s_red), (1f, s_blue)))));
            _ = Assert.ThrowsExactly<ArgumentException>(() => gradients.GetShading(new RadialGradientPaint(new PointF(1, 1), 2f, new PointF(1, 1), 2f, Stops((0f, s_red), (1f, s_blue)))));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new GradientFillWriter(null!, functions));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new GradientFillWriter(writer, null!));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new GradientFillWriter(writer, functions, 0));
            Assert.IsTrue(GradientFillWriter.Handles(paint));
            Assert.IsFalse(GradientFillWriter.Handles(new SolidPaint(s_red)));

            int number = writer.AllocateObjectNumber();
            _ = writer.BeginObject(number);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => gradients.GetShading(paint));
            writer.Values.WriteNull();
            writer.EndObject();
        });
    }

    private static string Where(double x, double y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({x}, {y})");
    }

    /// <summary>
    /// Reads what a content stream of one shading fill paints, by the rules of ISO 32000-2 sections 8.7.4.5.3 (axial), 8.7.4.5.4 (radial),
    /// 7.10.3 (type 2) and 7.10.4 (type 3, later sub-domain at a shared bound): the cm, the shading and its functions are parsed from the text,
    /// the point is mapped into shading space by the inverse of the cm, and both ends are extended. A solid fill reads as its rg color.
    /// </summary>
    private sealed partial class PdfShadingReader
    {
        private readonly string _content;
        private readonly WrittenObjects _objects;
        private readonly double[] _cm = [1, 0, 0, 1, 0, 0];
        private readonly double[]? _coords;
        private readonly int _type;
        private readonly int _function;

        public PdfShadingReader(string content, WrittenObjects objects)
        {
            _content = content;
            _objects = objects;
            if (!content.Contains(" sh\n", StringComparison.Ordinal))
            {
                return;
            }

            Match cm = Cm().Match(content);
            if (cm.Success)
            {
                for (int i = 0; i < 6; i++)
                {
                    _cm[i] = double.Parse(cm.Groups[i + 1].Value, CultureInfo.InvariantCulture);
                }
            }

            int shading = objects.Order.Single(n => objects[n].StartsWith("<</ShadingType", StringComparison.Ordinal));
            string body = objects[shading];
            _type = int.Parse(ShadingType().Match(body).Groups[1].Value, CultureInfo.InvariantCulture);
            _coords = Numbers(Coords().Match(body).Groups[1].Value);
            _function = int.Parse(FunctionReference().Match(body).Groups[1].Value, CultureInfo.InvariantCulture);
            Assert.Contains("/Extend[true true]", body);
        }

        // The encoded RGB color at a point of the content space, or null where nothing is painted.
        public double[]? ColorAt(double x, double y)
        {
            if (_coords is null)
            {
                Match solid = Rg().Match(_content);
                return solid.Success && _content.Contains("\nf\n", StringComparison.Ordinal)
                    ? Numbers(solid.Groups[1].Value)
                    : null;
            }

            // Inverse of [a b 0; c d 0; e f 1] for row vectors.
            double a = _cm[0], b = _cm[1], c = _cm[2], d = _cm[3];
            double determinant = (a * d) - (b * c);
            double px = x - _cm[4];
            double py = y - _cm[5];
            double sx = ((px * d) - (py * c)) / determinant;
            double sy = ((py * a) - (px * b)) / determinant;

            double? t = _type == 2 ? Axial(sx, sy) : Radial(sx, sy);
            return t is null ? null : Evaluate(_function, Math.Clamp(t.Value, 0.0, 1.0));
        }

        private double? Axial(double x, double y)
        {
            double[] p = _coords!;
            double dx = p[2] - p[0];
            double dy = p[3] - p[1];
            return (((x - p[0]) * dx) + ((y - p[1]) * dy)) / ((dx * dx) + (dy * dy));
        }

        // The largest s with r(s) >= 0 whose circle passes through the point: |p - c(s)|^2 = r(s)^2 is quadratic in s.
        private double? Radial(double x, double y)
        {
            double[] p = _coords!;
            double x0 = p[0], y0 = p[1], r0 = p[2];
            double dcx = p[3] - x0, dcy = p[4] - y0, dr = p[5] - r0;
            double qx = x - x0, qy = y - y0;
            double qa = (dcx * dcx) + (dcy * dcy) - (dr * dr);
            double qb = -2 * ((qx * dcx) + (qy * dcy) + (r0 * dr));
            double qc = (qx * qx) + (qy * qy) - (r0 * r0);
            List<double> roots = [];
            if (Math.Abs(qa) < 1e-12)
            {
                if (qb != 0)
                {
                    roots.Add(-qc / qb);
                }
            }
            else
            {
                double discriminant = (qb * qb) - (4 * qa * qc);
                if (discriminant >= 0)
                {
                    roots.Add((-qb + Math.Sqrt(discriminant)) / (2 * qa));
                    roots.Add((-qb - Math.Sqrt(discriminant)) / (2 * qa));
                }
            }

            double? best = null;
            foreach (double s in roots)
            {
                if (r0 + (s * dr) >= -1e-9 && (best is null || s > best))
                {
                    best = s;
                }
            }

            return best;
        }

        private double[] Evaluate(int function, double t)
        {
            string body = _objects[function];
            if (body.Contains("/FunctionType 2", StringComparison.Ordinal))
            {
                double[] c0 = Numbers(C0().Match(body).Groups[1].Value);
                double[] c1 = Numbers(C1().Match(body).Groups[1].Value);
                return [.. c0.Select((value, i) => value + (t * (c1[i] - value)))];
            }

            List<int> functions = WrittenObjects.ReferencesAfter(body, "Functions");
            double[] bounds = Numbers(Bounds().Match(body).Groups[1].Value);

            // The sub-domain is the first whose upper bound lies above t; at a shared bound the later one wins.
            int index = 0;
            while (index < bounds.Length && bounds[index] <= t)
            {
                index++;
            }

            double low = index == 0 ? 0 : bounds[index - 1];
            double high = index == bounds.Length ? 1 : bounds[index];
            double encoded = high > low ? (t - low) / (high - low) : 0;
            return Evaluate(functions[index], encoded);
        }

        private static double[] Numbers(string text)
        {
            return [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static s => double.Parse(s, CultureInfo.InvariantCulture))];
        }

        [GeneratedRegex(@"^(\S+) (\S+) (\S+) (\S+) (\S+) (\S+) cm$", RegexOptions.Multiline)]
        private static partial Regex Cm();

        [GeneratedRegex(@"^(\S+ \S+ \S+) rg$", RegexOptions.Multiline)]
        private static partial Regex Rg();

        [GeneratedRegex(@"/ShadingType (\d)")]
        private static partial Regex ShadingType();

        [GeneratedRegex(@"/Coords\[([^\]]*)\]")]
        private static partial Regex Coords();

        [GeneratedRegex(@"/Function (\d+) 0 R")]
        private static partial Regex FunctionReference();

        [GeneratedRegex(@"/C0\[([^\]]*)\]")]
        private static partial Regex C0();

        [GeneratedRegex(@"/C1\[([^\]]*)\]")]
        private static partial Regex C1();

        [GeneratedRegex(@"/Bounds\[([^\]]*)\]")]
        private static partial Regex Bounds();
    }

    private sealed class FakeRegistry : IExtGStateRegistry
    {
        private readonly Dictionary<(long?, long?), int> _numbers = [];

        public int GetOpacityState(long? strokingAlphaUnits, long? nonStrokingAlphaUnits)
        {
            (long?, long?) key = (strokingAlphaUnits, nonStrokingAlphaUnits);
            if (!_numbers.TryGetValue(key, out int number))
            {
                number = 10 + _numbers.Count;
                _numbers.Add(key, number);
            }

            return number;
        }
    }
}
