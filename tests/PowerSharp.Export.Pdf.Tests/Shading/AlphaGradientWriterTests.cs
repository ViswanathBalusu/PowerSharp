// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Reuse;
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
/// Tests of gradients with transparent stops (T27.06.03, spec 27 FR-PDF-114, section 6.5 step 2, FR-PDF-094, RR-PDF-008): an opaque color
/// shading under a luminosity soft mask whose group paints a DeviceGray shading of the same geometry with a function of the stop alphas,
/// over the fill bounds in paint space. The objects and operators are written by hand from ISO 32000-2 Tables 77, 144 and 58; in place of a
/// viewer, the reading of <see cref="ShadingFillReader"/> is compared with the closed-form colors and alphas of the paint fixtures.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AlphaGradientWriterTests
{
    private const double ColorBound = 2.0 / 255.0;

    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly ColorF s_clearBlue = new(0f, 0f, 1f, 0f);
    private static readonly ColorF s_halfBlue = new(0f, 0f, 1f, 0.5f);
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };

    /// <summary>Gets the cases of the linear and radial paint fixtures with a stop alpha below 1 that are shadings.</summary>
    public static IEnumerable<object[]> FixtureCases => LoadFixtures()
        .Where(static c => HasAlphaStops(c.Paint))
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

    private static bool HasAlphaStops(Paint paint)
    {
        GradientStops? stops = paint switch
        {
            LinearGradientPaint linear => linear.Stops,
            RadialGradientPaint radial => radial.Stops,
            _ => null,
        };

        return stops is { IsSolid: false } && stops.AsSpan().ToArray().Any(static s => s.Color.A < 1f);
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

    private sealed record Filled(string Content, WrittenObjects Objects, PdfResourceScope Resources, int MaskCount, PageTransparencyTracker Transparency);

    // Fills paths with paints through one writer with soft masks, and returns the content stream and the objects.
    private static Filled Fill(params (Paint Paint, Path Path)[] fills)
    {
        string content = string.Empty;
        PdfResourceScope resources = new();
        PageTransparencyTracker transparency = new();
        int masks = 0;
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            AlphaGradientWriter alpha = new(writer, streams, new ExtGStateRegistry(writer, transparency: transparency), PdfStreamFilter.None);
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer), alphaMasks: alpha);
            using PooledBufferWriter output = new(1);
            PdfContentWriter contentWriter = new(output, s_lines);
            foreach ((Paint paint, Path path) in fills)
            {
                Assert.IsTrue(gradients.TryFill(contentWriter, resources, path, FillRule.NonZero, paint));
            }

            contentWriter.Finish();
            content = Encoding.ASCII.GetString(output.WrittenSpan);
            masks = alpha.MaskCount;
        });
        return new Filled(content, objects, resources, masks, transparency);
    }

    private static string Where(double x, double y)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({x}, {y})");
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    [Requirement("FR-PDF-094")]
    public void AlphaStops_AreAnOpaqueShadingUnderALuminosityMaskOfAGrayShading()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_clearBlue)), alphaInterpolation: AlphaInterpolation.Straight);

        Filled filled = Fill((paint, Rect(0, 0, 100, 50)));
        WrittenObjects objects = filled.Objects;

        // The color shading and its function, the mask dictionary, its group, the alpha shading and its function, then the ExtGState.
        Assert.AreEqual("<</ShadingType 2/ColorSpace/DeviceRGB/Coords[0 0 10 0]/Domain[0 1]/Function 4 0 R/Extend[true true]>>", objects[3]);
        Assert.AreEqual("<</FunctionType 2/Domain[0 1]/C0[1 0 0]/C1[0 0 1]/N 1>>", objects[4]);
        Assert.AreEqual("<</Type/Mask/S/Luminosity/G 6 0 R>>", objects[5]);
        Assert.AreEqual(
            "<</Type/XObject/Subtype/Form/BBox[0 0 100 50]/Group<</S/Transparency/I true/K false/CS/DeviceRGB>>/Resources<</Shading<</Sh1 7 0 R>>>>/Length 8>>\nstream\n/Sh1 sh\n\nendstream",
            objects[6]);
        Assert.AreEqual("<</ShadingType 2/ColorSpace/DeviceGray/Coords[0 0 10 0]/Domain[0 1]/Function 8 0 R/Extend[true true]>>", objects[7]);
        Assert.AreEqual("<</FunctionType 2/Domain[0 1]/C0[1]/C1[0]/N 1>>", objects[8]);
        Assert.AreEqual("<</Type/ExtGState/SMask 5 0 R>>", objects[9]);
        Assert.AreEqual(7, objects.Count);

        // Section 6.5 step 2: the ExtGState follows the cm (none here: the paint transform is the identity) and precedes sh.
        Assert.AreEqual("q\n0 0 100 50 re\nW\nn\n/GS1 gs\n/Sh1 sh\nQ\n", filled.Content);
        Assert.IsTrue(filled.Resources.TryGetName(PdfResourceKind.ExtGState, 9, out string? name));
        Assert.AreEqual("GS1", name);
        Assert.IsTrue(filled.Transparency.IsMarked(9), "FR-PDF-098: the page holds transparency.");
        Assert.AreEqual(1, filled.MaskCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void MaskBox_IsTheFillBoundsInPaintSpace()
    {
        // The paint transform scales by 2 and moves by (100, 50): the fill (100, 50)-(140, 70) is (0, 0)-(20, 10) in paint space.
        Matrix3x2 transform = Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(100, 50);
        RadialGradientPaint paint = new(new PointF(0, 0), 0f, new PointF(0, 0), 10f, Stops((0f, s_red), (1f, s_halfBlue)), transform: transform);

        Filled filled = Fill((paint, Rect(100, 50, 140, 70.5f)));
        ShadingFillReader reader = new(filled.Content, filled.Objects, filled.Resources);

        Assert.Contains("/BBox[0 0 20 10.25]", reader.MaskGroup!);
        Assert.AreEqual("q\n100 50 40 20.5 re\nW\nn\n2 0 0 2 100 50 cm\n/GS1 gs\n/Sh1 sh\nQ\n", filled.Content);
        Assert.AreEqual("DeviceGray", reader.Alpha!.ColorSpace);
        CollectionAssert.AreEqual(reader.Color.Coords, reader.Alpha.Coords, "The mask has the geometry of the color shading.");
        CollectionAssert.AreEqual(reader.Color.Domain, reader.Alpha.Domain);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    [Requirement("FR-PDF-115")]
    public void AlphaWithRepeat_WidensTheMaskShadingTheSameWay()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_halfBlue)), ExtendMode.Reflect, alphaInterpolation: AlphaInterpolation.Straight);

        Filled filled = Fill((paint, Rect(-15, 0, 25, 5)));
        ShadingFillReader reader = new(filled.Content, filled.Objects, filled.Resources);

        CollectionAssert.AreEqual(new[] { -20.0, 0, 30, 0 }, reader.Color.Coords);
        CollectionAssert.AreEqual(new[] { -2.0, 3 }, reader.Color.Domain);
        CollectionAssert.AreEqual(reader.Color.Coords, reader.Alpha!.Coords);
        CollectionAssert.AreEqual(reader.Color.Domain, reader.Alpha.Domain);

        // Reflect: at x = -12.5 (t = -1.25) the gradient is at 0.75, at x = 17.5 (t = 1.75) at 0.25.
        foreach ((double x, double at) in new[] { (-12.5, 0.75), (-5.0, 0.5), (2.5, 0.25), (17.5, 0.25), (22.5, 0.25) })
        {
            double[] painted = reader.ColorAt(x, 2)!;
            Assert.AreEqual(1 - at, painted[0], ColorBound, Where(x, 2) + " red");
            Assert.AreEqual(at, painted[2], ColorBound, Where(x, 2) + " blue");
            Assert.AreEqual(1 - (0.5 * at), painted[3], ColorBound, Where(x, 2) + " alpha");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    [Requirement("RR-PDF-002")]
    [DynamicData(nameof(FixtureCases))]
    public void FixtureCase_ReadsAsTheClosedFormColorsAndAlphas(string file, string name)
    {
        PaintFixtureCase fixture = LoadFixtures().Single(c => c.File == file && c.Name == name);
        float left = fixture.Samples.Min(static s => s.Point.X) - 3, right = fixture.Samples.Max(static s => s.Point.X) + 3;
        float top = fixture.Samples.Min(static s => s.Point.Y) - 3, bottom = fixture.Samples.Max(static s => s.Point.Y) + 3;
        Filled filled = Fill((fixture.Paint, Rect(left, top, right, bottom)));
        ShadingFillReader reader = new(filled.Content, filled.Objects, filled.Resources);
        GradientStops stops = fixture.Paint is LinearGradientPaint linear ? linear.Stops : ((RadialGradientPaint)fixture.Paint).Stops;
        AlphaInterpolation alpha = fixture.Paint is LinearGradientPaint l ? l.AlphaInterpolation : ((RadialGradientPaint)fixture.Paint).AlphaInterpolation;

        // Premultiplied colors between two partial alphas are approximated by the straight ones (StopFunctionBuilder); the alphas are exact.
        bool exactColors = alpha == AlphaInterpolation.Straight || stops.AsSpan().ToArray().All(static s => s.Color.A is 0f or 1f);

        int checkedSamples = 0;
        foreach (PaintFixtureSample sample in fixture.Samples)
        {
            if (sample.IsBoundary)
            {
                continue;
            }

            double[]? painted = reader.ColorAt(sample.Point.X, sample.Point.Y);
            string where = name + " at " + Where(sample.Point.X, sample.Point.Y);
            double bound = Math.Max(ColorBound, sample.Tolerance);
            Assert.IsNotNull(painted, where + " is inside the shading");
            Assert.AreEqual(sample.Expected.A, painted[3], bound, where + " alpha");
            if (exactColors && sample.Expected.A > 0f)
            {
                Assert.AreEqual(sample.Expected.R, painted[0], bound, where + " red");
                Assert.AreEqual(sample.Expected.G, painted[1], bound, where + " green");
                Assert.AreEqual(sample.Expected.B, painted[2], bound, where + " blue");
            }

            checkedSamples++;
        }

        Assert.IsGreaterThan(0, checkedSamples);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void RadialMask_IsZeroOutsideTheCone()
    {
        // A cone from (-20, 0) opening to radius 5 at the origin: above it the color shading paints nothing and the mask is 0 (black backdrop).
        RadialGradientPaint paint = new(new PointF(-20, 0), 0f, new PointF(0, 0), 5f, Stops((0f, s_red), (1f, s_halfBlue)));

        Filled filled = Fill((paint, Rect(-30, -20, 10, 20)));
        ShadingFillReader reader = new(filled.Content, filled.Objects, filled.Resources);

        Assert.IsNull(reader.ColorAt(-25, 15));
        Assert.DoesNotContain("/BC", reader.MaskDictionary!);
        double[] inside = reader.ColorAt(-12.5, 0)!;
        Assert.AreEqual(0.75, inside[3], ColorBound, "Half way along the cone the alpha is half way from 1 to 0.5.");
    }

    [TestMethod]
    [Requirement("FR-PDF-120")]
    public void SameGradientOverTheSameBounds_SharesTheMask()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_halfBlue)));
        LinearGradientPaint straight = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_halfBlue)), alphaInterpolation: AlphaInterpolation.Straight);

        Filled filled = Fill((paint, Rect(0, 0, 100, 50)), (paint, Rect(0, 0, 100, 50)), (straight, Rect(0, 0, 100, 50)), (paint, Rect(0, 0, 50, 50)));

        // The first three fills share one mask (the alpha function does not depend on the alpha interpolation); the narrower fill has its own box.
        Assert.AreEqual(2, filled.MaskCount);
        Assert.AreEqual(1, filled.Objects.Order.Count(n => filled.Objects[n].Contains("/ColorSpace/DeviceGray", StringComparison.Ordinal)));
        Assert.AreEqual(2, filled.Objects.Order.Count(n => filled.Objects[n].StartsWith("<</Type/ExtGState", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void WithoutMasksOrUnderPdfA1_AlphaStopsAreRefusedWithNothingWritten()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_halfBlue)));
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            GradientFillWriter without = new(writer, new StopFunctionBuilder(writer));
            AlphaGradientWriter pdfA1 = new(writer, streams, new ExtGStateRegistry(writer, pdfAPart: 1));
            GradientFillWriter flattened = new(writer, new StopFunctionBuilder(writer), alphaMasks: pdfA1);
            using PooledBufferWriter output = new(1);
            PdfContentWriter content = new(output);
            _ = Assert.ThrowsExactly<NotSupportedException>(() => without.TryFill(content, new PdfResourceScope(), Rect(0, 0, 10, 10), FillRule.NonZero, paint));
            _ = Assert.ThrowsExactly<NotSupportedException>(() => flattened.TryFill(content, new PdfResourceScope(), Rect(0, 0, 10, 10), FillRule.NonZero, paint));
            Assert.IsFalse(pdfA1.AllowsMasks);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => pdfA1.GetMaskState("key", new SubListBox(0, 0, 1, 1), static () => 1));
            Assert.AreEqual(0, output.WrittenCount);
        });

        Assert.AreEqual(0, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void GetShading_GivesTheOpaqueColorShading()
    {
        LinearGradientPaint paint = new(new PointF(0, 0), new PointF(10, 0), Stops((0f, s_red), (1f, s_halfBlue)), alphaInterpolation: AlphaInterpolation.Straight);
        var objects = WrittenObjects.Capture(writer =>
        {
            GradientFillWriter gradients = new(writer, new StopFunctionBuilder(writer));
            Assert.AreEqual(3, gradients.GetShading(paint));
        });

        Assert.AreEqual("<</ShadingType 2/ColorSpace/DeviceRGB/Coords[0 0 10 0]/Domain[0 1]/Function 4 0 R/Extend[true true]>>", objects[3]);
        Assert.AreEqual(2, objects.Count);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void EmptyBox_MasksEverythingOut()
    {
        var objects = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            AlphaGradientWriter alpha = new(writer, streams, new ExtGStateRegistry(writer), PdfStreamFilter.None);
            int shading = 0;
            int state = alpha.GetMaskState("key", SubListBox.Empty, () =>
            {
                shading = writer.AllocateObjectNumber();
                writer.WriteObject(shading, 0, static (values, _) => values.WriteNull());
                return shading;
            });
            Assert.AreEqual(state, alpha.GetMaskState("key", SubListBox.Empty, static () => throw new AssertFailedException("The mask is shared.")));
        });

        Assert.Contains("/BBox[0 0 0 0]", objects[4]);
    }

    [TestMethod]
    [Requirement("FR-PDF-114")]
    public void Arguments_AreChecked()
    {
        _ = WrittenObjects.Capture(writer =>
        {
            using PdfStreamWriter streams = new(writer);
            ExtGStateRegistry states = new(writer);
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new AlphaGradientWriter(null!, streams, states));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new AlphaGradientWriter(writer, null!, states));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => new AlphaGradientWriter(writer, streams, null!));
            AlphaGradientWriter alpha = new(writer, streams, states);
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => alpha.GetMaskState(null!, default, static () => 1));
            _ = Assert.ThrowsExactly<ArgumentNullException>(() => alpha.GetMaskState("key", default, null!));

            int number = writer.AllocateObjectNumber();
            _ = writer.BeginObject(number);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => alpha.GetMaskState("key", default, static () => 1));
            writer.Values.WriteNull();
            writer.EndObject();
        });
    }
}
