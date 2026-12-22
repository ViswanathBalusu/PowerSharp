// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Effects;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Layers;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Effects;

/// <summary>
/// The soft edge and the glow (T25.05.07, FR-RAS-232, FR-RAS-233). Expected values come from a brute-force search for the nearest pixel
/// across the threshold and a float64 Gaussian computed here with <see cref="Math.Exp"/>, from the geometry of the test shapes worked out
/// by hand, and from the source-over formula of spec 25 section 6.4.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-232")]
[Requirement("FR-RAS-233")]
public sealed class MorphologyEffectTests
{
    private static readonly string[] s_clampedEffects = ["glow", "soft edge"];

    private sealed class Harness : IDisposable
    {
        internal Harness(int width = 100, int height = 100, RasterLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), System.Threading.CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(width, height);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal IEnumerable<Diagnostic> Ps2502 => Sink.Diagnostics.Where(static d => d.Code.Value == "PS2502");

        internal void Render(DisplayListBuilder builder)
        {
            new CommandExecutor().RenderToSurface(builder.Build(), Context);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // ------------------------------------------------------------------ helpers

    // The float64 Gaussian of half-width ceil(3 sigma), normalized to sum 1.
    private static double[] ReferenceKernel(double sigma)
    {
        int n = (int)Math.Ceiling(3.0 * sigma);
        double[] w = new double[(2 * n) + 1];
        double sum = 0.0;
        for (int i = -n; i <= n; i++)
        {
            w[i + n] = Math.Exp(-(i * i) / (2.0 * sigma * sigma));
            sum += w[i + n];
        }

        return [.. w.Select(v => v / sum)];
    }

    // The float64 blur of a 0/1 grid [y, x] with zeros outside it, times 255.
    private static double[,] ReferenceFeather(bool[,] mask, double sigma)
    {
        int height = mask.GetLength(0);
        int width = mask.GetLength(1);
        double[] g = ReferenceKernel(sigma);
        int n = g.Length / 2;
        double[,] rows = new double[height, width];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double sum = 0.0;
                for (int i = -n; i <= n; i++)
                {
                    int sx = x + i;
                    if (sx >= 0 && sx < width && mask[y, sx])
                    {
                        sum += g[i + n];
                    }
                }

                rows[y, x] = sum;
            }
        }

        double[,] result = new double[height, width];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                double sum = 0.0;
                for (int i = -n; i <= n; i++)
                {
                    int sy = y + i;
                    if (sy >= 0 && sy < height)
                    {
                        sum += g[i + n] * rows[sy, x];
                    }
                }

                result[y, x] = 255.0 * sum;
            }
        }

        return result;
    }

    // The squared distance from (x, y) to the nearest of the points, by trying them all.
    private static long Nearest(List<(int X, int Y)> points, int x, int y)
    {
        long best = long.MaxValue;
        foreach ((int px, int py) in points)
        {
            long dx = x - px;
            long dy = y - py;
            best = Math.Min(best, (dx * dx) + (dy * dy));
        }

        return best;
    }

    private static Surface Square(SurfacePool pool, int size, int left, int top, int right, int bottom, byte red, byte green, byte blue, byte alpha)
    {
        Surface surface = pool.Rent(size, size);
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                Set(surface, x, y, red, green, blue, alpha);
            }
        }

        return surface;
    }

    private static Surface Disc(SurfacePool pool, int size, int centre, int radius)
    {
        Surface surface = pool.Rent(size, size);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int dx = x - centre;
                int dy = y - centre;
                if ((dx * dx) + (dy * dy) <= radius * radius)
                {
                    Set(surface, x, y, 255, 0, 0, 255);
                }
            }
        }

        return surface;
    }

    private static void Set(Surface surface, int x, int y, byte red, byte green, byte blue, byte alpha)
    {
        Span<byte> row = surface.GetRow(y);
        row[4 * x] = red;
        row[(4 * x) + 1] = green;
        row[(4 * x) + 2] = blue;
        row[(4 * x) + 3] = alpha;
    }

    private static byte Channel(Surface surface, int x, int y, int channel)
    {
        return surface.GetRow(y)[(4 * x) + channel];
    }

    private static byte[] Bytes(Surface surface)
    {
        var bytes = new List<byte>();
        for (int y = 0; y < surface.Height; y++)
        {
            bytes.AddRange(surface.GetRow(y).ToArray());
        }

        return [.. bytes];
    }

    private static LayerRect Rect(Surface surface, int left = 0, int top = 0)
    {
        return new LayerRect(left, top, left + surface.Width, top + surface.Height);
    }

    private static Path Rectangle(float left, float top, float right, float bottom)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(left, top))
            .LineTo(new Vector2(right, top))
            .LineTo(new Vector2(right, bottom))
            .LineTo(new Vector2(left, bottom))
            .Close()
            .ToPath();
    }

    private static void Fill(DisplayListBuilder builder, float left, float top, float right, float bottom)
    {
        builder.FillPath(builder.AddPath(Rectangle(left, top, right, bottom)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
    }

    // ------------------------------------------------------------------ soft edge

    [TestMethod]
    public void SoftEdge_LeavesPixelsFartherThanTheErosionPlus3SigmaUnchanged_AndFadesTheEdgeMonotonically()
    {
        // A 100-pixel square at [10, 110) on a 120-pixel surface; radius 6: the erosion takes 5 pixels (5.31 + 0.5 = 5.81), 3 sigma is 6.
        const int Size = 120;
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, Size, 10, 10, 110, 110, 200, 100, 50, 255);
        byte[] before = Bytes(surface);

        LayerContent result = SoftEdge.Apply(harness.Context, new SoftEdgeEffect(6f), new LayerContent(surface, Rect(surface)));

        Assert.AreSame(surface, result.Surface, "The soft edge works in place.");
        Assert.AreEqual(Rect(surface), result.Bounds);
        int unchanged = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                double fromEdge = Math.Min(Math.Min(x + 0.5 - 10, 110 - (x + 0.5)), Math.Min(y + 0.5 - 10, 110 - (y + 0.5)));
                if (fromEdge > 11.0)
                {
                    int p = 4 * ((y * Size) + x);
                    for (int c = 0; c < 4; c++)
                    {
                        Assert.AreEqual(before[p + c], Channel(surface, x, y, c), $"Pixel ({x}, {y}) is {fromEdge} from the edge.");
                    }

                    unchanged++;
                }
                else if (fromEdge < 0.0)
                {
                    Assert.AreEqual(0, Channel(surface, x, y, 3), $"Outside the square ({x}, {y}).");
                }
            }
        }

        Assert.AreEqual(78 * 78, unchanged, "Pixels 21 to 98 on both axes keep their colour.");

        // Along the middle row the alpha rises from the edge inward, and every channel stays premultiplied.
        for (int x = 10; x < 60; x++)
        {
            Assert.IsLessThanOrEqualTo(Channel(surface, x + 1, 60, 3), Channel(surface, x, 60, 3), $"Monotonic at {x}.");
            Assert.IsLessThanOrEqualTo(Channel(surface, x, 60, 3), Channel(surface, x, 60, 0), "Premultiplied.");
        }

        Assert.IsLessThan((byte)64, Channel(surface, 10, 60, 3), "The outermost column has faded.");
        Assert.IsLessThan((byte)255, Channel(surface, 15, 60, 3), "Within the erosion and 3 sigma the edge is feathered.");
    }

    [TestMethod]
    [DataRow(8.0)]
    [DataRow(5.0)]
    [DataRow(13.0)]
    public void SoftEdge_MatchesTheBruteForceErosionAndTheFloat64FeatherWithinOneStep(double radius)
    {
        // An opaque square with a disc bitten out of its corner and a transparent bar with one faint row (alpha 1): every pixel is checked.
        const int Size = 60;
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, Size, 8, 8, 52, 52, 255, 255, 255, 255);
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (((x - 52) * (x - 52)) + ((y - 52) * (y - 52)) < 15 * 15)
                {
                    Set(surface, x, y, 0, 0, 0, 0);
                }
            }
        }

        for (int y = 20; y < 24; y++)
        {
            for (int x = 8; x < 40; x++)
            {
                byte faint = (byte)(y == 23 ? 1 : 0);
                Set(surface, x, y, faint, faint, faint, faint);
            }
        }

        // The pixels with A = 0, and the ring of transparent pixels around the surface.
        var outside = new List<(int X, int Y)>();
        for (int y = -1; y <= Size; y++)
        {
            for (int x = -1; x <= Size; x++)
            {
                if (x < 0 || y < 0 || x >= Size || y >= Size || Channel(surface, x, y, 3) == 0)
                {
                    outside.Add((x, y));
                }
            }
        }

        bool[,] mask = new bool[Size, Size];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                mask[y, x] = Math.Sqrt(Nearest(outside, x, y)) > (0.885 * radius) + 0.5;
            }
        }

        double[,] feather = ReferenceFeather(mask, radius / 3.0);
        byte[] before = Bytes(surface);

        SoftEdge.Apply(harness.Context, surface, radius);

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    double expected = before[(4 * ((y * Size) + x)) + c] * feather[y, x] / 255.0;
                    Assert.AreEqual(expected, Channel(surface, x, y, c), 1.5, $"Channel {c} of ({x}, {y}), radius {radius}.");
                }
            }
        }
    }

    /// <summary>
    /// The alpha across the edge of a black rectangle 100 pt high with an alpha of 40 % and a soft edge of 5 pt in a picture of PowerPoint
    /// 16.0 build 20625 with 4 pixels to the point, as shares of the 40 %. Opaque shapes fade in the same way.
    /// </summary>
    [TestMethod]
    [DataRow((byte)255)]
    [DataRow((byte)102)]
    public void SoftEdge_FadesAsInPowerPoint(byte alpha)
    {
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, 200, 0, 0, 200, 200, 0, 0, 0, alpha);

        SoftEdge.Apply(harness.Context, surface, 20.0);

        (int X, double Share)[] measured = [(4, 0.02), (8, 0.0775), (12, 0.205), (18, 0.53), (24, 0.8325), (32, 0.99), (40, 1.0)];
        foreach ((int x, double share) in measured)
        {
            Assert.AreEqual(share * alpha, Channel(surface, x, 100, 3), 0.02 * alpha, $"Column {x}.");
        }
    }

    [TestMethod]
    public void SoftEdge_TreatsThePixelsOutsideTheSurfaceAsTransparent()
    {
        // A square that fills its surface fades like the same square with a transparent margin around it.
        using var harness = new Harness();
        using Surface full = Square(harness.Pool, 40, 0, 0, 40, 40, 255, 0, 0, 255);
        using Surface padded = Square(harness.Pool, 60, 10, 10, 50, 50, 255, 0, 0, 255);

        SoftEdge.Apply(harness.Context, full, 6.0);
        SoftEdge.Apply(harness.Context, padded, 6.0);

        for (int y = 0; y < 40; y++)
        {
            CollectionAssert.AreEqual(padded.GetRow(y + 10).Slice(40, 160).ToArray(), full.GetRow(y).ToArray(), $"Row {y}.");
        }
    }

    [TestMethod]
    public void SoftEdge_RadiusIsConvertedWithTheDeviceScale()
    {
        using var harness = new Harness();
        harness.Context.State.PushTransform(Matrix3x2.CreateScale(2f));
        using Surface viaEffect = Square(harness.Pool, 50, 5, 5, 45, 45, 255, 0, 0, 255);
        using Surface direct = Square(harness.Pool, 50, 5, 5, 45, 45, 255, 0, 0, 255);

        SoftEdge.Apply(harness.Context, new SoftEdgeEffect(3f), new LayerContent(viaEffect, Rect(viaEffect)));
        SoftEdge.Apply(harness.Context, direct, 6.0);

        CollectionAssert.AreEqual(Bytes(direct), Bytes(viaEffect), "3 pt at 2 px/pt is 6 device pixels.");
    }

    // ------------------------------------------------------------------ glow

    [TestMethod]
    public void Glow_OfADisc_FallsOffRadiallyAndSymmetrically_WithinOneStepOfTheReference()
    {
        // A red disc of radius 10 centred on pixel 20 of a 41-pixel surface; an opaque blue glow of radius 8: dilation below 3.68 reaches
        // 3 pixels, sigma 4/3 reaches 4 more, so the glow surface is the content grown by 7.
        const int Size = 41;
        const int Centre = 20;
        using var harness = new Harness();
        using Surface disc = Disc(harness.Pool, Size, Centre, 10);
        var seeds = new List<(int X, int Y)>();
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                if (Channel(disc, x, y, 3) >= 128)
                {
                    seeds.Add((x, y));
                }
            }
        }

        LayerContent result = Glow.Apply(harness.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 8f), new LayerContent(disc, Rect(disc)), new LayerRect(-100, -100, 200, 200));
        try
        {
            Assert.AreEqual(new LayerRect(-7, -7, 48, 48), result.Bounds);
            Surface glow = result.Surface;
            const int Out = Size + 14;

            bool[,] dilated = new bool[Out, Out];
            for (int y = 0; y < Out; y++)
            {
                for (int x = 0; x < Out; x++)
                {
                    dilated[y, x] = Math.Sqrt(Nearest(seeds, x - 7, y - 7)) < 3.68;
                }
            }

            double[,] reference = ReferenceFeather(dilated, 8.0 / 6);
            for (int y = 0; y < Out; y++)
            {
                for (int x = 0; x < Out; x++)
                {
                    int dx = x - 7 - Centre;
                    int dy = y - 7 - Centre;
                    bool inDisc = (dx * dx) + (dy * dy) <= 100;
                    byte alpha = Channel(glow, x, y, 3);
                    if (inDisc)
                    {
                        Assert.AreEqual(255, Channel(glow, x, y, 0), "The opaque content covers its glow.");
                        Assert.AreEqual(255, alpha);
                        continue;
                    }

                    Assert.AreEqual(reference[y, x], alpha, 1.0, $"Glow at offset ({dx}, {dy}).");
                    Assert.AreEqual(alpha, Channel(glow, x, y, 2), "Opaque blue keeps blue equal to alpha.");
                    Assert.AreEqual(alpha, Channel(glow, Out - 1 - x, y, 3), "Mirror symmetric left to right.");
                    Assert.AreEqual(alpha, Channel(glow, x, Out - 1 - y, 3), "Mirror symmetric top to bottom.");
                    Assert.AreEqual(alpha, Channel(glow, y, x, 3), "Symmetric about the diagonal.");
                }
            }

            // Along the axes and the diagonals the glow does not rise away from the disc.
            foreach ((int sx, int sy) in new[] { (1, 0), (0, 1), (-1, 0), (0, -1), (1, 1), (-1, 1), (1, -1), (-1, -1) })
            {
                for (int k = 1; k < 26; k++)
                {
                    int x = 7 + Centre + (k * sx);
                    int y = 7 + Centre + (k * sy);
                    int nx = x + sx;
                    int ny = y + sy;
                    if (nx < 0 || ny < 0 || nx >= Out || ny >= Out)
                    {
                        break;
                    }

                    Assert.IsLessThanOrEqualTo(Channel(glow, x, y, 3), Channel(glow, nx, ny, 3), $"Direction ({sx}, {sy}), step {k}.");
                }
            }

            // The leftmost seed is at x = 17 of the glow surface: the dilation reaches 14 and the blur 4 further.
            Assert.AreEqual(0, Channel(glow, 9, 27, 3), "Five pixels beyond the dilation nothing is left.");
            Assert.AreNotEqual(0, Channel(glow, 12, 27, 3), "Two pixels beyond it the tail of the kernel.");
        }
        finally
        {
            result.Surface.Dispose();
        }

        Assert.AreEqual(2, harness.Pool.OutstandingCount, "The page and the disc; the mask came back.");
    }

    [TestMethod]
    public void Glow_ShowsThroughSemiTransparentContent()
    {
        // Gray content of alpha 128 (a seed) over an opaque blue glow: C + S x (255 - 128) / 255 deep inside.
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 40, 0, 0, 40, 40, 128, 128, 128, 128);

        LayerContent result = Glow.Apply(harness.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 8f), new LayerContent(content, Rect(content)), new LayerRect(-100, -100, 200, 200));
        try
        {
            Surface glow = result.Surface;
            int under = (int)Math.Round(255 * 127 / 255.0);
            Assert.AreEqual(128, Channel(glow, 27, 27, 0), "No red in the glow.");
            Assert.AreEqual(128 + under, Channel(glow, 27, 27, 2), "The blue glow shows through.");
            Assert.AreEqual(128 + under, Channel(glow, 27, 27, 3));
        }
        finally
        {
            result.Surface.Dispose();
        }

        // A translucent glow colour, alpha 0.4 = 102: S = (102, 0, 0, 102) premultiplied, beneath black of alpha 128.
        using Surface black = Square(harness.Pool, 40, 0, 0, 40, 40, 0, 0, 0, 128);
        LayerContent translucent = Glow.Apply(harness.Context, new GlowEffect(new ColorF(1f, 0f, 0f, 0.4f), 8f), new LayerContent(black, Rect(black)), new LayerRect(-100, -100, 200, 200));
        try
        {
            int shown = (int)Math.Round(102 * 127 / 255.0);
            Assert.AreEqual(shown, Channel(translucent.Surface, 27, 27, 0));
            Assert.AreEqual(0, Channel(translucent.Surface, 27, 27, 1));
            Assert.AreEqual(128 + shown, Channel(translucent.Surface, 27, 27, 3));
            byte beside = Channel(translucent.Surface, 5, 27, 3);
            Assert.IsGreaterThan((byte)0, beside, "Two pixels left of the content the glow is visible.");
            Assert.IsLessThan((byte)102, beside, "and fainter than the colour.");
            Assert.AreEqual(beside, Channel(translucent.Surface, 5, 27, 0), "Opaque red premultiplied: red equals alpha.");
        }
        finally
        {
            translucent.Surface.Dispose();
        }
    }

    [TestMethod]
    public void Glow_ComesFromEveryPixelThatIsNotTransparent()
    {
        using var harness = new Harness();
        using Surface faint = Square(harness.Pool, 20, 0, 0, 20, 20, 127, 0, 0, 127);

        LayerContent result = Glow.Apply(harness.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 8f), new LayerContent(faint, Rect(faint)), new LayerRect(-100, -100, 200, 200));
        try
        {
            Assert.AreEqual(new LayerRect(-7, -7, 27, 27), result.Bounds);
            Assert.AreEqual(127, Channel(result.Surface, 17, 17, 0), "The middle of the content.");
            Assert.AreEqual(128, Channel(result.Surface, 17, 17, 2), 1, "The whole glow lies under it, whatever its alpha.");
            Assert.IsGreaterThan((byte)128, Channel(result.Surface, 5, 17, 2), "Two pixels beside the content the glow is as strong as beside an opaque one.");
        }
        finally
        {
            result.Surface.Dispose();
        }
    }

    [TestMethod]
    public void Glow_IsCutDownToTheVisibleArea_ButNeverBelowTheContent()
    {
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 41, 0, 0, 41, 41, 255, 0, 0, 255);
        var glow = new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 8f);

        LayerContent cut = Glow.Apply(harness.Context, glow, new LayerContent(content, Rect(content)), new LayerRect(-100, -100, 45, 100));
        Assert.AreEqual(new LayerRect(-7, -7, 45, 48), cut.Bounds);
        cut.Surface.Dispose();

        LayerContent small = Glow.Apply(harness.Context, glow, new LayerContent(content, Rect(content)), new LayerRect(0, 0, 30, 30));
        Assert.AreEqual(new LayerRect(0, 0, 41, 41), small.Bounds);
        small.Surface.Dispose();

        Assert.AreEqual(2, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void TheDilationReach_IsTheLastWholePixelBelowTheDistance()
    {
        Assert.AreEqual(0, AlphaMorphology.DilationReach(0.0));
        Assert.AreEqual(0, AlphaMorphology.DilationReach(1.0), "A distance below 1 holds only the seed itself.");
        Assert.AreEqual(1, AlphaMorphology.DilationReach(1.5));
        Assert.AreEqual(3, AlphaMorphology.DilationReach(4.0), "Below 4: 3 pixels.");
        Assert.AreEqual(4, AlphaMorphology.DilationReach(4.01));
    }

    // ------------------------------------------------------------------ identity and limits

    [TestMethod]
    public void RadiusZero_IsTheIdentity()
    {
        using var harness = new Harness();
        using Surface surface = Square(harness.Pool, 30, 5, 5, 25, 25, 100, 50, 25, 100);
        Set(surface, 4, 10, 30, 30, 30, 60);
        byte[] before = Bytes(surface);
        var content = new LayerContent(surface, Rect(surface));

        LayerContent soft = SoftEdge.Apply(harness.Context, new SoftEdgeEffect(0f), content);
        LayerContent glow = Glow.Apply(harness.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 0f), content, new LayerRect(-100, -100, 200, 200));
        LayerContent clear = Glow.Apply(harness.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 0f), 8f), content, new LayerRect(-100, -100, 200, 200));

        Assert.AreEqual(content, soft);
        Assert.AreEqual(content, glow);
        Assert.AreEqual(content, clear, "A glow colour of alpha 0 draws nothing.");
        CollectionAssert.AreEqual(before, Bytes(surface));
        Assert.AreEqual(2, harness.Pool.OutstandingCount);
    }

    [TestMethod]
    public void ARadiusAboveTheLimit_IsClampedWithPS2502()
    {
        using var harness = new Harness();
        using Surface content = Square(harness.Pool, 10, 2, 2, 8, 8, 255, 0, 0, 255);
        LayerContent result = Glow.Apply(harness.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 3f), new LayerContent(content, Rect(content)), new LayerRect(0, 0, 10, 10));
        result.Surface.Dispose();
        Assert.AreEqual(0, harness.Ps2502.Count());

        using var limited = new Harness(limits: RasterLimits.Default with { MaxEffectRadiusPoints = 2f });
        using Surface clamped = Square(limited.Pool, 10, 2, 2, 8, 8, 255, 0, 0, 255);
        LayerContent glow = Glow.Apply(limited.Context, new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 3f), new LayerContent(clamped, Rect(clamped)), new LayerRect(0, 0, 10, 10));
        glow.Surface.Dispose();
        SoftEdge.Apply(limited.Context, new SoftEdgeEffect(3f), new LayerContent(clamped, Rect(clamped)));

        string[] effects = [.. limited.Ps2502.Select(static d => d.Arguments.Single(static p => p.Key == "effect").Value)];
        CollectionAssert.AreEquivalent(s_clampedEffects, effects);
    }

    // ------------------------------------------------------------------ in a render

    [TestMethod]
    public void AGlowAndASoftEdge_RenderThroughPopLayer_AndReturnTheirSurfaces()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100, 100));
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new GlowEffect(new ColorF(0f, 0f, 1f, 1f), 8f)), bounds: new RectangleF(20, 20, 40, 40)));
        Fill(builder, 30, 30, 50, 50);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, isolated: true, effects: EffectStack.Create(new SoftEdgeEffect(6f)), bounds: new RectangleF(57, 57, 40, 40)));
        Fill(builder, 62, 62, 92, 92);
        builder.PopLayer();

        harness.Render(builder);

        // The glow: the dilation reaches x = 27 and the blur 6 further; the square stays red.
        Assert.AreEqual(255, harness.Target.GetRow(40)[(4 * 40) + 0], "The square is red.");
        Assert.AreEqual(0, harness.Target.GetRow(40)[(4 * 40) + 2]);
        Assert.IsGreaterThan((byte)128, harness.Target.GetRow(40)[(4 * 28) + 2], "Two pixels left of the square, the glow is strong.");
        Assert.AreNotEqual(0, harness.Target.GetRow(40)[(4 * 23) + 3], "Seven pixels out, the blurred tail.");
        Assert.AreEqual(0, harness.Target.GetRow(40)[(4 * 18) + 3], "Twelve pixels out, beyond 3 + 6.");

        // The soft edge: the edge fades, the middle stays opaque.
        Assert.IsLessThan((byte)128, harness.Target.GetRow(77)[(4 * 62) + 3], "The edge column has faded.");
        Assert.AreEqual(255, harness.Target.GetRow(77)[(4 * 77) + 3], "Fifteen pixels in, the square is untouched.");
        Assert.AreEqual(255, harness.Target.GetRow(77)[4 * 77], "and still red.");

        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page is rented.");
        Assert.AreEqual(0L, harness.Context.Layers.LivePixels);
    }
}
