// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Raster;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation.Transitions;

/// <summary>
/// Two pages of 320 by 180 points whose colors tell the page and the place of every point, in cells of 20 points. A test says which point of which page should be seen at each point of a frame, by the words of the
/// requirement, and the drawn pixels are compared with that.
/// </summary>
internal static class TransitionProbe
{
    public const int Width = 320;
    public const int Height = 180;
    private const int Cell = 20;

    public static DisplayList Outgoing { get; } = Page(230, new ColorF(0, 0, 0.4f, 1), "s:256");

    public static DisplayList Incoming { get; } = Page(20, new ColorF(0.4f, 0, 0, 1), "s:257");

    public static double[] Moments { get; } = [0.1, 0.25, 0.5, 0.75, 0.9];

    /// <summary>The smooth step, cut off at both ends.</summary>
    public static double Smooth(double p)
    {
        p = Math.Clamp(p, 0, 1);
        return (3 * p * p) - (2 * p * p * p);
    }

    /// <summary>Compares a frame with the slide that comes drawn over the slide that leaves with an alpha of its own at every point.</summary>
    public static void AssertMix(TransitionKind kind, TransitionOptions? options, double progress, Func<double, double, double> alpha)
    {
        DisplayList frame = TransitionComposer.Compose(kind, options ?? TransitionFamilies.DefaultOf(kind), progress, Outgoing, Incoming);
        using RasterImage image = Rasterize(frame);
        for (int y = 2; y < Height; y += 5)
        {
            for (int x = 2; x < Width; x += 5)
            {
                double part = alpha(x + 0.5, y + 0.5);
                (int red, int green, int from) = ColorOf(Out(x + 0.5, y + 0.5));
                int to = ColorOf(In(x + 0.5, y + 0.5)).Blue;
                Span<byte> pixel = image.GetRowSpan(y).Slice(x * 4, 4);
                Assert.AreEqual(red, pixel[0], 3);
                Assert.AreEqual(green, pixel[1], 3);
                Assert.AreEqual(from + ((to - from) * part), pixel[2], 6, $"{kind} {options} at {progress}: pixel ({x}, {y})");
            }
        }
    }

    /// <summary>Makes a page of one color.</summary>
    public static DisplayList Plain(ColorF color, string? source = null)
    {
        return new DisplayListBuilder(new SizeF(Width, Height), new PageInfo(Graphics.PageKind.Slide, 0, "1", null, source), color).Build();
    }

    public static Seen Out(double x, double y)
    {
        return new Seen(TransitionPage.Outgoing, x, y);
    }

    public static Seen In(double x, double y)
    {
        return new Seen(TransitionPage.Incoming, x, y);
    }

    public static RasterImage Rasterize(DisplayList list)
    {
        return new ManagedRasterBackend().Rasterize(list, new PixelSize(Width, Height), CancellationToken.None);
    }

    /// <summary>Compares a frame with what should be seen where.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="options">Its options, or <see langword="null"/> for the default ones.</param>
    /// <param name="progress">The moment.</param>
    /// <param name="expected">What is seen at a point of the frame.</param>
    /// <param name="fewest">The least part of the points that has to be far enough from an edge to be compared.</param>
    public static void AssertFrame(TransitionKind kind, TransitionOptions? options, double progress, Func<double, double, Seen> expected, double fewest = 0.4)
    {
        DisplayList frame = TransitionComposer.Compose(kind, options ?? TransitionFamilies.DefaultOf(kind), progress, Outgoing, Incoming);
        using RasterImage image = Rasterize(frame);
        int compared = 0;
        int all = 0;
        for (int y = 2; y < Height; y += 4)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 2; x < Width; x += 4)
            {
                all++;
                Seen seen = expected(x + 0.5, y + 0.5);
                if (double.IsNaN(seen.X) || !IsInside(expected, seen, x + 0.5, y + 0.5))
                {
                    continue;
                }

                compared++;
                (int red, int green, int blue) = ColorOf(seen);
                Span<byte> pixel = row.Slice(x * 4, 4);
                int error = Math.Max(Math.Abs(pixel[0] - red), Math.Max(Math.Abs(pixel[1] - green), Math.Abs(pixel[2] - blue)));
                Assert.IsLessThanOrEqualTo(3, error, $"{kind} {options} at {progress}: pixel ({x}, {y}) is ({pixel[0]}, {pixel[1]}, {pixel[2]}), not ({red}, {green}, {blue}) of {seen}.");
            }
        }

        Assert.IsGreaterThanOrEqualTo(fewest * all, compared);
    }

    private static bool IsInside(Func<double, double, Seen> expected, Seen seen, double x, double y)
    {
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                Seen near = expected(x + (dx * 1.6), y + (dy * 1.6));
                if (near.Page != seen.Page || CellOf(near.X, Width) != CellOf(seen.X, Width) || CellOf(near.Y, Height) != CellOf(seen.Y, Height))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static int CellOf(double place, int length)
    {
        return Math.Clamp((int)Math.Floor(place / Cell), 0, (length / Cell) - 1);
    }

    private static (int Red, int Green, int Blue) ColorOf(Seen seen)
    {
        return (10 + (15 * CellOf(seen.X, Width)), 10 + (25 * CellOf(seen.Y, Height)), seen.Page == TransitionPage.Outgoing ? 230 : 20);
    }

    private static DisplayList Page(int blue, ColorF background, string source)
    {
        var builder = new DisplayListBuilder(new SizeF(Width, Height), new PageInfo(Graphics.PageKind.Slide, 0, "1", null, source), background);
        for (int y = 0; y < Height; y += Cell)
        {
            for (int x = 0; x < Width; x += Cell)
            {
                var color = new ColorF((10 + (15 * (x / Cell))) / 255f, (10 + (25 * (y / Cell))) / 255f, blue / 255f, 1);
                builder.FillPath(builder.AddPath(TransitionFrame.Rectangle(x, y, x + Cell, y + Cell)), builder.AddPaint(new SolidPaint(color)));
            }
        }

        return builder.Build();
    }

    /// <summary>A point of a page.</summary>
    public readonly record struct Seen(TransitionPage Page, double X, double Y);
}
