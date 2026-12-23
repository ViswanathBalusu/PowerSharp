// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paints.Evaluation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// Every paint at every pixel centre against the double-precision evaluators of <c>PowerSharp.Graphics</c>, and the analytic fixtures of
/// <c>tests/fixtures/paints</c> at their sample points (T25.14.03, TR-RAS-003, RR-RAS-008).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-003")]
[Requirement("RR-RAS-008")]
public sealed class PaintReferenceTests
{
    private const int Size = 256;

    // One 8-bit step, and the rounding of the reference itself.
    private const double Step = 1.001;

    private static readonly string[] s_padded = ["solid", "rect", "shape"];
    private static readonly string[] s_extended = ["linear", "radial", "sweep"];
    private static readonly Lazy<IReadOnlyList<PaintFixtureCase>> s_cases = new(static () => PaintFixtureLoader.LoadAll());

    public static IEnumerable<object[]> Gradients =>
        s_padded.Select(static kind => new object[] { kind, ExtendMode.Pad })
            .Concat(
                from kind in s_extended
                from extend in Enum.GetValues<ExtendMode>()
                select new object[] { kind, extend });

    public static IEnumerable<object[]> Fixtures => s_cases.Value.Select(static fixture => new object[] { fixture.DisplayName });

    [TestMethod]
    [DynamicData(nameof(Gradients))]
    public void AGradient_AgreesWithTheReferenceAtEveryPixel(string kind, ExtendMode extend)
    {
        var stops = GradientStops.Create(
        [
            new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)),
            new GradientStop(0.35f, new ColorF(0f, 1f, 0f, 0.5f)),
            new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f)),
        ]);
        var boundary = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(Size, 0)).LineTo(new Vector2(Size, Size)).LineTo(new Vector2(0, Size)).Close().ToPath();
        Paint paint = kind switch
        {
            "solid" => new SolidPaint(new ColorF(0.2f, 0.4f, 0.8f, 0.7f)),
            "linear" => new LinearGradientPaint(new PointF(60.3f, 40.1f), new PointF(150.7f, 121.9f), stops, extend),
            "radial" => new RadialGradientPaint(new PointF(100.3f, 110.2f), 5f, new PointF(128.1f, 128.4f), 70f, stops, extend),
            "sweep" => new SweepGradientPaint(new PointF(128.3f, 127.6f), 10f, 200f, stops, extend),
            "rect" => new RectGradientPaint(new RectangleF(90.3f, 100.2f, 40f, 30f), new RectangleF(0f, 0f, Size, Size), stops),
            _ => new ShapeGradientPaint(new PathId(0), new RectangleF(100.3f, 110.2f, 50f, 30f), stops),
        };
        var shaped = paint as ShapeGradientPaint;

        DisplayList page = Page(Size, Size, builder =>
        {
            _ = builder.AddPath(boundary);
            return builder.AddPaint(paint);
        });
        byte[] pixels = RasterScene.Render(page, Size, Size);

        var worst = new Worst();
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                var point = new PointF(x + 0.5f, y + 0.5f);
                ColorF expected = shaped is null ? PaintEvaluator.Evaluate(paint, point) : ShapeReference(shaped, point);
                worst.Add(pixels, ((y * Size) + x) * 4, expected, x, y);
            }
        }

        worst.AssertWithin(kind + " " + extend);
    }

    [TestMethod]
    [DataRow(ImageTileMode.None)]
    [DataRow(ImageTileMode.Tile)]
    [DataRow(ImageTileMode.FlipX)]
    [DataRow(ImageTileMode.FlipY)]
    [DataRow(ImageTileMode.FlipXY)]
    public void AnImagePaint_AgreesWithTheReferenceAtEveryPixel(ImageTileMode mode)
    {
        PaintFixtureCase fixture = s_cases.Value.First(static candidate => candidate.Kind == PaintKind.Image);
        PaintFixtureImage image = fixture.Image!;
        var fill = new RectangleF(0f, 0f, Size, Size);

        // Texels of 16.3 points, so that no pixel centre lies on a texel edge.
        var paint = new ImagePaint(new ImageId(0), mode, ImageAlignment.TopLeft, 16.3f * 72f / image.Resource.DpiX * image.Width / image.Width, 16.3f * 72f / image.Resource.DpiY);
        DisplayList page = Page(Size, Size, builder =>
        {
            _ = builder.AddImage(image.Resource);
            return builder.AddPaint(paint);
        });
        using ResourceBudget budget = NewBudget();
        byte[] pixels = RasterScene.Render(page, Size, Size, materializer: image.CreateMaterializer(budget.Buffers), interpolationOverride: ImageInterpolation.Nearest);
        using var reference = new ImagePaintEvaluator(paint, image.Resource, image.CreateMaterializer(budget.Buffers), fill, ImageInterpolation.Nearest);

        var worst = new Worst();
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                worst.Add(pixels, ((y * Size) + x) * 4, reference.Evaluate(new PointF(x + 0.5f, y + 0.5f)), x, y);
            }
        }

        worst.AssertWithin("image " + mode);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void AFixture_HasItsAnalyticColorAtEverySample(string name)
    {
        PaintFixtureCase fixture = s_cases.Value.Single(candidate => candidate.DisplayName == name);
        using ResourceBudget budget = NewBudget();
        var failures = new List<string>();
        // An image paint is laid out in the box that it fills, so only the samples in that box can be drawn; other paints fill far around.
        RectangleF box = fixture.Image is null ? new RectangleF(-10_000f, -10_000f, 20_000f, 20_000f) : fixture.FillBox;
        // The fill box of an image paint is in its tiling space, so the page box is that box under the paint transform.
        if (fixture.Paint is ImagePaint { Transform: var tiling })
        {
            box = new RectangleF(box.X + tiling.M31, box.Y + tiling.M32, box.Width, box.Height);
        }

        // A shape gradient measures distances between pixel centres, so it is drawn large enough for its analytic values.
        float scale = fixture.Paint is ShapeGradientPaint ? 16f : 1f;
        foreach (PaintFixtureSample sample in fixture.Samples.Where(sample => !sample.IsBoundary && Inside(box, sample.Point)))
        {
            // One pixel whose centre is the sample point.
            DisplayList page = Page(1, 1, builder =>
            {
                if (fixture.Boundary is { } boundary)
                {
                    _ = builder.AddPath(boundary);
                }

                if (fixture.Image is { } image)
                {
                    _ = builder.AddImage(image.Resource);
                }

                return builder.AddPaint(fixture.Paint);
            }, Matrix3x2.CreateTranslation(-sample.Point.X, -sample.Point.Y) * Matrix3x2.CreateScale(scale) * Matrix3x2.CreateTranslation(0.5f, 0.5f), box);
            byte[] pixel = RasterScene.Render(
                page,
                1,
                1,
                materializer: fixture.Image?.CreateMaterializer(budget.Buffers),
                interpolationOverride: fixture.Image is null ? null : fixture.Interpolation);

            double allowed = (sample.Tolerance * 255.0) + Step;
            double alpha = sample.Expected.A;
            if (Math.Abs(pixel[0] - (sample.Expected.R * alpha * 255)) > allowed || Math.Abs(pixel[1] - (sample.Expected.G * alpha * 255)) > allowed
                || Math.Abs(pixel[2] - (sample.Expected.B * alpha * 255)) > allowed || Math.Abs(pixel[3] - (alpha * 255)) > allowed)
            {
                failures.Add(FormattableString.Invariant($"at {sample.Point}: expected {sample.Expected}, drawn ({pixel[0]}, {pixel[1]}, {pixel[2]}, {pixel[3]}) premultiplied"));
            }
        }

        Assert.IsEmpty(failures, name + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    // The shape gradient with brute-force distances. The boundary is the square of the page, and the boundary distance of a pixel is that from
    // its centre to the nearest centre of an outside pixel (spec 25 section 6.5), which for a square is along the row or the column.
    private static ColorF ShapeReference(ShapeGradientPaint paint, PointF point)
    {
        double boundary = Math.Min(Math.Min(point.X + 0.5, Size + 0.5 - point.X), Math.Min(point.Y + 0.5, Size + 0.5 - point.Y));
        double focus = ShapeGradient.DistanceToRectangle(paint.Focus, point.X, point.Y);
        return new GradientRamp(paint.Stops, paint.Space, paint.AlphaInterpolation).Evaluate(ShapeGradient.Combine(focus, boundary));
    }

    private static bool Inside(RectangleF box, PointF point)
    {
        return point.X - 0.5f >= box.Left && point.X + 0.5f <= box.Right && point.Y - 0.5f >= box.Top && point.Y + 0.5f <= box.Bottom;
    }

    private static ResourceBudget NewBudget()
    {
        return new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
    }

    // A page whose fill box (by default the page) is filled with the paint that the callback adds.
    private static DisplayList Page(int width, int height, Func<DisplayListBuilder, PaintId> add, Matrix3x2? transform = null, RectangleF? box = null)
    {
        var builder = new DisplayListBuilder(new SizeF(width, height));
        PaintId paint = add(builder);
        RectangleF fill = box ?? new RectangleF(0f, 0f, width, height);
        var path = new PathBuilder().MoveTo(new Vector2(fill.Left, fill.Top)).LineTo(new Vector2(fill.Right, fill.Top)).LineTo(new Vector2(fill.Right, fill.Bottom))
            .LineTo(new Vector2(fill.Left, fill.Bottom)).Close().ToPath();
        if (transform is { } matrix)
        {
            builder.PushTransform(matrix);
            builder.FillPath(builder.AddPath(path), paint);
            builder.PopTransform();
        }
        else
        {
            builder.FillPath(builder.AddPath(path), paint);
        }

        return builder.Build();
    }

    private sealed class Worst
    {
        private double _difference;
        private string _where = string.Empty;

        public void Add(byte[] pixels, int offset, ColorF expected, int x, int y)
        {
            double alpha = expected.A;
            double difference = Math.Max(
                Math.Max(Math.Abs(pixels[offset] - (expected.R * alpha * 255)), Math.Abs(pixels[offset + 1] - (expected.G * alpha * 255))),
                Math.Max(Math.Abs(pixels[offset + 2] - (expected.B * alpha * 255)), Math.Abs(pixels[offset + 3] - (alpha * 255))));
            if (difference > _difference)
            {
                _difference = difference;
                _where = FormattableString.Invariant(
                    $"pixel ({x}, {y}): expected {expected}, drawn ({pixels[offset]}, {pixels[offset + 1]}, {pixels[offset + 2]}, {pixels[offset + 3]}) premultiplied");
            }
        }

        public void AssertWithin(string what)
        {
            Assert.IsLessThanOrEqualTo(Step, _difference, what + ": " + _where);
        }
    }
}
