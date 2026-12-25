// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Paints;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Tests.Raster.Reference;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster;

/// <summary>
/// The shortcuts that keep large inputs fast (T25.15.02): each must give the values of the direct definition, which these tests work out
/// for themselves, and the shape gradient must keep only what the surface can show.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-012")]
public sealed class LargeInputTests
{
    [TestMethod]
    [DataRow(1, 0, 0)]
    [DataRow(9, 1, 1)]
    [DataRow(9, 7, 6)]
    [DataRow(9, 500, 499)]
    [DataRow(300, 40000, 40000)]
    [DataRow(5, 70000, 69999)]
    public void ABoxOfAnySize_IsTheRoundedMeanOfItsWindow(int length, int left, int right)
    {
        ushort[] input = new ushort[length * 4];
        for (int i = 0; i < input.Length; i++)
        {
            input[i] = (ushort)(i % 7 == 0 ? 65535 : (i * 7919) % 65536);
        }

        ushort[] output = new ushort[input.Length];

        BoxBlurApproximation.Box(input, output, left, right);

        CollectionAssert.AreEqual(Mean(input, left, right), output);
    }

    [TestMethod]
    public void ABoxBlurOfRepeatedRowsAndColumns_EqualsTheDirectDefinition()
    {
        const int Width = 24;
        const int Height = 9;
        const double Sigma = 40;
        using var harness = new Harness(Width, Height);
        using Surface source = harness.Pool.Rent(Width, Height);
        using Surface destination = harness.Pool.Rent(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            Span<byte> row = source.GetRow(y);
            for (int x = 0; x < Width; x++)
            {
                // Runs of equal columns, and every row but one equal.
                byte value = (byte)((x / 6 * 60) + (y == 4 ? 30 : 0));
                row.Slice(x * 4, 4).Fill(value);
            }
        }

        var bounds = new LayerRect(0, 0, Width, Height);
        BoxBlurApproximation.Blur(harness.Context, source, bounds, destination, bounds, Sigma);

        (int Left, int Right)[] boxes = BoxBlurApproximation.Boxes(BoxBlurApproximation.BoxSize(Sigma));
        const int Pad = 200;
        ushort[][] rows = new ushort[Height][];
        for (int y = 0; y < Height; y++)
        {
            ushort[] line = new ushort[(Width + (2 * Pad)) * 4];
            for (int i = 0; i < Width * 4; i++)
            {
                line[(Pad * 4) + i] = Surface16.Widen(source.GetRow(y)[i]);
            }

            foreach ((int left, int right) in boxes)
            {
                line = Mean(line, left, right);
            }

            rows[y] = line.AsSpan(Pad * 4, Width * 4).ToArray();
        }

        for (int x = 0; x < Width * 4; x++)
        {
            ushort[] line = new ushort[(Height + (2 * Pad)) * 4];
            for (int y = 0; y < Height; y++)
            {
                line[(Pad + y) * 4] = rows[y][x];
            }

            foreach ((int left, int right) in boxes)
            {
                line = Mean(line, left, right);
            }

            for (int y = 0; y < Height; y++)
            {
                Assert.AreEqual(Surface16.Narrow(line[(Pad + y) * 4]), destination.GetRow(y)[x], $"sample {x}, row {y}");
            }
        }
    }

    [TestMethod]
    [DataRow(37, 23, false)]
    [DataRow(37, 23, true)]
    [DataRow(3, 90, false)]
    [DataRow(4, 4, true)]
    public void AScaledImageTile_IsTheBilinearResampleOfItsSource(int width, int height, bool flip)
    {
        const int Side = 4;
        byte[] texels = new byte[Side * Side * 4];
        for (int i = 0; i < texels.Length; i++)
        {
            texels[i] = (byte)(i % 4 == 3 ? 255 : (i * 37) % 256);
        }

        using var materializer = new TexelMaterializer(Side, Side, texels);
        var builder = new DisplayListBuilder(new SizeF(width, height));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("tile"u8), ImageFormat.Png, new Size2I(Side, Side)));
        Matrix3x2? mirror = flip ? Matrix3x2.CreateScale(-1f, -1f) * Matrix3x2.CreateTranslation(width, height) : null;
        PaintId paint = builder.AddPaint(PatternPaint.FromImage(image, new RectangleF(0f, 0f, width, height), mirror));
        builder.FillPath(builder.AddPath(Polygon([new(0, 0), new(width, 0), new(width, height), new(0, height)])), paint);

        byte[] pixels = RasterScene.Render(builder.Build(), width, height, materializer: materializer);

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double sx = (((flip ? width - 1 - x : x) + 0.5) * Side / width) - 0.5;
                double sy = (((flip ? height - 1 - y : y) + 0.5) * Side / height) - 0.5;
                int x0 = (int)Math.Floor(sx);
                int y0 = (int)Math.Floor(sy);
                int wx = (int)Math.Floor(((sx - x0) * 256) + 0.5);
                int wy = (int)Math.Floor(((sy - y0) * 256) + 0.5);
                for (int c = 0; c < 4; c++)
                {
                    int Texel(int tx, int ty)
                    {
                        return texels[((((ty + Side) % Side * Side) + ((tx + Side) % Side)) * 4) + c];
                    }
                    int top = (Texel(x0, y0) * (256 - wx)) + (Texel(x0 + 1, y0) * wx);
                    int bottom = (Texel(x0, y0 + 1) * (256 - wx)) + (Texel(x0 + 1, y0 + 1) * wx);
                    int expected = ((top * (256 - wy)) + (bottom * wy) + 32768) >> 16;
                    Assert.AreEqual(expected, pixels[(((y * width) + x) * 4) + c], $"{x},{y},{c}");
                }
            }
        }
    }

    [TestMethod]
    public void AShapeGradientFarLargerThanTheSurface_KeepsOnlyTheSurface_WithExactDistances()
    {
        const int Width = 40;
        const int Height = 30;

        // An L: a tall arm from column -300 to 20 and a foot from row 10 on that reaches column 2000.
        const int ArmRight = 20;
        const int FootTop = 10;
        static bool Inside(int x, int y)
        {
            return x >= -300 && y >= -200 && y < 25 && x < (y < FootTop ? ArmRight : 2000);
        }
        Path boundary = Polygon([new(-300, -200), new(ArmRight, -200), new(ArmRight, FootTop), new(2000, FootTop), new(2000, 25), new(-300, 25)]);
        var focus = new RectangleF(5f, 5f, 2f, 2f);
        var paint = new ShapeGradientPaint(new PathId(0), focus, GradientStops.Create([new(0f, new ColorF(0f, 0f, 0f, 1f)), new(1f, new ColorF(1f, 1f, 1f, 1f))]));
        using var harness = new Harness(Width, Height);

        using ShapeGradientMap map = ShapeGradientMap.Build(harness.Context, paint, boundary, Matrix3x2.Identity)!;

        // The box ends one row below the shape, at row 26, so the surface shows 26 of its rows.
        Assert.AreEqual((long)Width * 26 * sizeof(ushort), map.Bytes);
        Assert.IsTrue(map.Covers(new LayerRect(0, 0, Width, Height)));
        Assert.IsFalse(map.Covers(new LayerRect(0, 0, Width + 1, Height)));
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                double nearest = 0;
                if (Inside(x, y))
                {
                    // Every outside pixel that can be nearest is within 30 rows and columns: the foot ends at row 25.
                    nearest = double.PositiveInfinity;
                    for (int j = y - 30; j <= y + 30; j++)
                    {
                        for (int i = x - 30; i <= x + 30; i++)
                        {
                            if (!Inside(i, j))
                            {
                                nearest = Math.Min(nearest, Math.Sqrt(((i - x) * (i - x)) + ((j - y) * (j - y))));
                            }
                        }
                    }
                }

                double dx = Math.Max(0, Math.Max(5 - (x + 0.5), x + 0.5 - 7));
                double dy = Math.Max(0, Math.Max(5 - (y + 0.5), y + 0.5 - 7));
                Assert.AreEqual(ShapeGradientMap.IndexOf(Math.Sqrt((dx * dx) + (dy * dy)), nearest), map.IndexAt(x, y), $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void AShapeGradientOverlay_OfALayerAwayFromTheOrigin_HasTheColoursOfAFill()
    {
        const int Size = 40;
        static DisplayList Page(bool overlay)
        {
            var builder = new DisplayListBuilder(new SizeF(Size, Size));
            PathId boundary = builder.AddPath(Polygon([new(0, 0), new(Size, 0), new(Size, Size), new(0, Size)]));
            PaintId gradient = builder.AddPaint(new ShapeGradientPaint(boundary, new RectangleF(20f, 20f, 1f, 1f), GradientStops.Create([new(0f, new ColorF(0f, 0f, 0f, 1f)), new(1f, new ColorF(1f, 1f, 1f, 1f))])));
            PathId square = builder.AddPath(Polygon([new(22, 24), new(34, 24), new(34, 36), new(22, 36)]));
            if (!overlay)
            {
                builder.FillPath(square, gradient);
                return builder.Build();
            }

            var effects = EffectStack.Create(new FillOverlayEffect(gradient, BlendMode.Normal));
            builder.PushLayer(new LayerParams(1f, effects: effects, bounds: new RectangleF(22f, 24f, 12f, 12f)));
            builder.FillPath(square, builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
            builder.PopLayer();
            return builder.Build();
        }

        CollectionAssert.AreEqual(RasterScene.Render(Page(false), Size, Size), RasterScene.Render(Page(true), Size, Size));
    }

    // The direct definition of one box over a line of pixels of four samples, zero outside the line.
    private static ushort[] Mean(ushort[] line, int left, int right)
    {
        int length = line.Length / 4;
        long size = (long)left + right + 1;
        ushort[] result = new ushort[line.Length];
        long[] sums = new long[(length + 1) * 4];
        for (int i = 0; i < line.Length; i++)
        {
            sums[i + 4] = sums[i] + line[i];
        }

        for (int p = 0; p < length; p++)
        {
            long from = Math.Max(0, (long)p - left);
            long to = Math.Min(length, (long)p + right + 1);
            for (int c = 0; c < 4; c++)
            {
                result[(p * 4) + c] = (ushort)((sums[(to * 4) + c] - sums[(from * 4) + c] + (size / 2)) / size);
            }
        }

        return result;
    }

    private static Path Polygon(ReadOnlySpan<Vector2> points)
    {
        PathBuilder path = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            path.LineTo(points[i]);
        }

        return path.Close().ToPath();
    }

    private sealed class Harness : IDisposable
    {
        internal Harness(int width, int height)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(width, height);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default);
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        public void Dispose()
        {
            Target.Dispose();
            Pool.Dispose();
            Budget.Dispose();
        }
    }
}
