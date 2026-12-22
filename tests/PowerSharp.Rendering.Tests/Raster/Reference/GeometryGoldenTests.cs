// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Reference;

/// <summary>
/// Fill-rule, clip and stroke goldens, each with an analytic check (TR-RAS-002, T25.14.02). The goldens are the SHA-256 of the pixels in
/// <c>tests/fixtures/raster/geometry/hashes.txt</c>, rewritten only when <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> is set.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-RAS-002")]
[Requirement("RR-RAS-005")]
[Requirement("RR-RAS-006")]
[Requirement("RR-RAS-011")]
[DoNotParallelize]
public sealed class GeometryGoldenTests
{
    private const int Size = 128;

    private static readonly SolidPaint s_white = new(new ColorF(1f, 1f, 1f, 1f));

    private static Path Polygon(params Vector2[] points)
    {
        PathBuilder builder = new PathBuilder().MoveTo(points[0]);
        for (int i = 1; i < points.Length; i++)
        {
            builder.LineTo(points[i]);
        }

        return builder.Close().ToPath();
    }

    private static Path Line(Vector2 from, Vector2 to)
    {
        return new PathBuilder().MoveTo(from).LineTo(to).ToPath();
    }

    private static Path Square(float left, float top, float right, float bottom, bool reversed = false)
    {
        return reversed
            ? Polygon(new(left, top), new(left, bottom), new(right, bottom), new(right, top))
            : Polygon(new(left, top), new(right, top), new(right, bottom), new(left, bottom));
    }

    private static DisplayListBuilder NewPage()
    {
        return new DisplayListBuilder(new SizeF(Size, Size));
    }

    private static void Fill(DisplayListBuilder builder, Path path, FillRule rule = FillRule.NonZero)
    {
        builder.FillPath(builder.AddPath(path), builder.AddPaint(s_white), rule);
    }

    private static void Stroke(DisplayListBuilder builder, Path path, StrokeStyle style)
    {
        builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), builder.AddPaint(s_white));
    }

    private static byte[] Golden(string name, DisplayListBuilder builder, bool antialias = true)
    {
        byte[] pixels = RasterScene.Render(builder.Build(), Size, Size, antialias: antialias);
        string hash = Convert.ToHexStringLower(SHA256.HashData(pixels));
        string file = HashFile();
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        if (File.Exists(file))
        {
            foreach (string line in File.ReadAllLines(file))
            {
                string[] parts = line.Split(' ');
                hashes[parts[0]] = parts[1];
            }
        }

        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_SNAPSHOTS") == "1")
        {
            hashes[name] = hash;
            var text = new StringBuilder();
            foreach ((string key, string value) in hashes)
            {
                text.Append(key).Append(' ').Append(value).Append('\n');
            }

            File.WriteAllText(file, text.ToString());
        }
        else
        {
            Assert.IsTrue(hashes.TryGetValue(name, out string? expected), $"{file} has no golden for {name}. Generate it with POWERSHARP_UPDATE_SNAPSHOTS=1.");
            Assert.AreEqual(expected, hash, $"{name} differs from its golden. Regenerate on purpose with POWERSHARP_UPDATE_SNAPSHOTS=1.");
        }

        return pixels;
    }

    private static string HashFile()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = System.IO.Path.GetDirectoryName(directory);
        }

        Assert.IsNotNull(directory, "The repository root was not found.");
        return System.IO.Path.Combine(directory, "tests", "fixtures", "raster", "geometry", "hashes.txt");
    }

    private static int Alpha(byte[] pixels, int x, int y)
    {
        return pixels[(((y * Size) + x) * 4) + 3];
    }

    private static double Total(byte[] pixels)
    {
        long sum = 0;
        for (int i = 3; i < pixels.Length; i += 4)
        {
            sum += pixels[i];
        }

        return sum / 255.0;
    }

    private static void AreClose(double expected, double actual, double relative, string what)
    {
        Assert.AreEqual(expected, actual, expected * relative, what);
    }

    // ------------------------------------------------------------------ fill rules

    [TestMethod]
    [DataRow(FillRule.NonZero)]
    [DataRow(FillRule.EvenOdd)]
    public void Star(FillRule rule)
    {
        const double Radius = 55;
        var points = new Vector2[5];
        for (int i = 0; i < 5; i++)
        {
            // Every second corner of a regular pentagon.
            double angle = (-Math.PI / 2) + (i * 4 * Math.PI / 5);
            points[i] = new Vector2((float)(64 + (Radius * Math.Cos(angle))), (float)(64 + (Radius * Math.Sin(angle))));
        }

        DisplayListBuilder builder = NewPage();
        Fill(builder, Polygon(points), rule);
        byte[] pixels = Golden($"star-{rule}", builder);

        // The outline is a decagon with inner radius r; its centre pentagon has winding 2.
        double r = Radius * Math.Cos(2 * Math.PI / 5) / Math.Cos(Math.PI / 5);
        double outline = 5 * Radius * r * Math.Sin(Math.PI / 5);
        double pentagon = 2.5 * r * r * Math.Sin(2 * Math.PI / 5);
        AreClose(rule == FillRule.NonZero ? outline : outline - pentagon, Total(pixels), 0.005, "area");
        Assert.AreEqual(rule == FillRule.NonZero ? 255 : 0, Alpha(pixels, 64, 64), "centre");
    }

    [TestMethod]
    [DataRow(FillRule.NonZero, false)]
    [DataRow(FillRule.NonZero, true)]
    [DataRow(FillRule.EvenOdd, false)]
    [DataRow(FillRule.EvenOdd, true)]
    public void NestedRings(FillRule rule, bool reversed)
    {
        var builder = new PathBuilder();
        foreach ((float inset, bool back) in (ReadOnlySpan<(float, bool)>)[(10.25f, false), (40.5f, reversed)])
        {
            Vector2[] corners = [new(inset, inset), new(Size - inset, inset), new(Size - inset, Size - inset), new(inset, Size - inset)];
            if (back)
            {
                Array.Reverse(corners);
            }

            builder.MoveTo(corners[0]).LineTo(corners[1]).LineTo(corners[2]).LineTo(corners[3]).Close();
        }

        DisplayListBuilder page = NewPage();
        Fill(page, builder.ToPath(), rule);
        byte[] pixels = Golden($"rings-{rule}-{(reversed ? "opposite" : "same")}", page);

        bool hole = rule == FillRule.EvenOdd || reversed;
        double outer = 107.5 * 107.5;
        double inner = 47.0 * 47.0;
        AreClose(hole ? outer - inner : outer, Total(pixels), 0.005, "area");
        Assert.AreEqual(hole ? 0 : 255, Alpha(pixels, 64, 64));
    }

    // ------------------------------------------------------------------ clips

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TriangleClip(bool antialias)
    {
        (double X, double Y)[] triangle = [(10.5, 12.25), (118, 40), (44, 115.5)];
        DisplayListBuilder builder = NewPage();
        builder.PushClip(builder.AddPath(Polygon(new(10.5f, 12.25f), new(118f, 40f), new(44f, 115.5f))), antialias: antialias);
        Fill(builder, Square(0f, 0f, Size, Size));
        builder.PopClip();
        byte[] pixels = Golden($"clip-triangle-{(antialias ? "aa" : "aliased")}", builder);

        double area = Math.Abs(((triangle[1].X - triangle[0].X) * (triangle[2].Y - triangle[0].Y)) - ((triangle[2].X - triangle[0].X) * (triangle[1].Y - triangle[0].Y))) / 2;
        AreClose(area, Total(pixels), 0.005, "area");
        if (!antialias)
        {
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    bool inside = ExactCoverage.Winding(triangle, x + 0.5, y + 0.5) != 0;
                    Assert.AreEqual(inside ? 255 : 0, Alpha(pixels, x, y), $"pixel centre ({x}, {y})");
                }
            }
        }
    }

    [TestMethod]
    public void NestedClips()
    {
        DisplayListBuilder builder = NewPage();
        builder.PushClip(builder.AddPath(Square(10.5f, 20.25f, 90.5f, 100.25f)));
        builder.PushClip(builder.AddPath(Polygon(new(64f, 4f), new(124f, 64f), new(64f, 124f), new(4f, 64f))));
        Fill(builder, Square(0f, 0f, Size, Size));
        builder.PopClip();
        builder.PopClip();
        byte[] pixels = Golden("clip-nested", builder);

        (double X, double Y)[] diamond = [(64, 4), (124, 64), (64, 124), (4, 64)];
        double area = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                // The rectangle and the diamond masks multiply.
                double across = Math.Clamp(Math.Min(x + 1, 90.5) - Math.Max(x, 10.5), 0, 1);
                double down = Math.Clamp(Math.Min(y + 1, 100.25) - Math.Max(y, 20.25), 0, 1);
                area += across * down * Math.Abs(ExactCoverage.SignedArea(diamond, x, y));
            }
        }

        AreClose(area, Total(pixels), 0.005, "area");
    }

    // ------------------------------------------------------------------ hairlines and thin strokes

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(0.6)]
    [DataRow(1.9)]
    public void HairlineUnderRotationAndScale(double angle)
    {
        Matrix3x2 transform = Matrix3x2.CreateScale(3f, 0.5f) * Matrix3x2.CreateRotation((float)angle) * Matrix3x2.CreateTranslation(64f, 64f);
        var from = new Vector2(-12f, -20f);
        var to = new Vector2(11f, 24f);
        DisplayListBuilder builder = NewPage();
        builder.PushTransform(transform);
        Stroke(builder, Line(from, to), StrokeStyle.Hairline);
        builder.PopTransform();
        byte[] pixels = Golden($"hairline-{angle.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}", builder);

        double length = Vector2.Distance(Vector2.Transform(from, transform), Vector2.Transform(to, transform));
        AreClose(length, Total(pixels), 0.01, "one pixel per unit of length");
    }

    [TestMethod]
    [DataRow(0.25f)]
    [DataRow(0.6f)]
    public void ThinStroke(float width)
    {
        var from = new Vector2(10.3f, 20.7f);
        var to = new Vector2(110.8f, 90.1f);
        DisplayListBuilder builder = NewPage();
        Stroke(builder, Line(from, to), new StrokeStyle(width));
        byte[] pixels = Golden($"thin-{(int)(width * 100)}", builder);

        // Drawn as wide as one pixel.
        AreClose(Vector2.Distance(from, to), Total(pixels), 0.02, "weight");
    }

    // ------------------------------------------------------------------ dashes

    [TestMethod]
    [DataRow(StrokeCap.Flat, false)]
    [DataRow(StrokeCap.Square, true)]
    [DataRow(StrokeCap.Square, false)]
    [DataRow(StrokeCap.Round, true)]
    public void DashOffsetAndCaps(StrokeCap cap, bool capsOnDashes)
    {
        // The line runs from x = 10 to 110 on y = 50, width 4, dashes 12 on 8 off, offset 3: the dashes of the pattern are
        // [-3, 9], [17, 29], [37, 49], [57, 69], [77, 89] and [97, 109] along the line.
        DisplayListBuilder builder = NewPage();
        Stroke(builder, Line(new(10f, 50f), new(110f, 50f)), new StrokeStyle(4f, cap, dashArray: [12f, 8f], dashOffset: 3f, capsOnDashes: capsOnDashes));
        byte[] pixels = Golden($"dash-{cap}-{(capsOnDashes ? "capped" : "bare")}", builder);

        var runs = new List<(double Start, double End)>();
        for (int x = 0; x < Size; x++)
        {
            double value = Alpha(pixels, x, 49) / 255.0;
            if (value == 0)
            {
                continue;
            }

            if (x == 0 || Alpha(pixels, x - 1, 49) == 0)
            {
                runs.Add((x + 1 - value, x + 1));
            }
            else
            {
                runs[^1] = (runs[^1].Start, x + value);
            }
        }

        // A cap of half the width lengthens each dash end; without caps on dashes only the ends of the path are capped.
        double extra = cap == StrokeCap.Flat ? 0 : 2;
        double inner = capsOnDashes ? extra : 0;
        (double Start, double End)[] dashes = [(0, 9), (17, 29), (37, 49), (57, 69), (77, 89), (97, 100)];
        Assert.AreEqual(dashes.Length, runs.Count, "number of dashes");
        for (int i = 0; i < dashes.Length; i++)
        {
            double start = 10 + dashes[i].Start - (i == 0 ? extra : inner);
            double end = 10 + dashes[i].End + (i == dashes.Length - 1 ? extra : inner);
            Assert.AreEqual(start, runs[i].Start, 0.5, $"start of dash {i}");
            Assert.AreEqual(end, runs[i].End, 0.5, $"end of dash {i}");
        }
    }

    // ------------------------------------------------------------------ joins and caps

    [TestMethod]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat, 2.1f)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Flat, 1.9f)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Square, 2.1f)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Square, 1.9f)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Round, 2.1f)]
    [DataRow(StrokeJoin.Miter, StrokeCap.Round, 1.9f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Flat, 2.1f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Flat, 1.9f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Square, 2.1f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Square, 1.9f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Round, 2.1f)]
    [DataRow(StrokeJoin.Round, StrokeCap.Round, 1.9f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Flat, 2.1f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Flat, 1.9f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Square, 2.1f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Square, 1.9f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Round, 2.1f)]
    [DataRow(StrokeJoin.Bevel, StrokeCap.Round, 1.9f)]
    public void JoinsAndCaps(StrokeJoin join, StrokeCap cap, float miterLimit)
    {
        // An interior angle of 60 degrees at the apex (64, 40): the miter ratio is 1 / sin 30 = 2, between the two limits.
        const float Width = 16f;
        const float Leg = 60f;
        var apex = new Vector2(64f, 40f);
        Vector2 left = apex + (Leg * new Vector2(-0.5f, MathF.Sqrt(3f) / 2f));
        Vector2 right = apex + (Leg * new Vector2(0.5f, MathF.Sqrt(3f) / 2f));
        DisplayListBuilder builder = NewPage();
        Stroke(builder, new PathBuilder().MoveTo(left).LineTo(apex).LineTo(right).ToPath(), new StrokeStyle(Width, cap, join, miterLimit));
        string limit = miterLimit > 2f ? "above" : "below";
        byte[] pixels = Golden($"join-{join}-{cap}-{limit}", builder);

        // Outward from the apex: the miter tip is at 16, the round join at 8, the bevel at 4.
        bool miter = join == StrokeJoin.Miter && miterLimit > 2f;
        Assert.AreEqual(miter, Alpha(pixels, 64, 40 - 13) > 0, "a miter tip 13 pixels out exists only within the limit");
        Assert.AreEqual(miter || join == StrokeJoin.Round, Alpha(pixels, 64, 40 - 7) > 0, "6 to 7 pixels out");
        Assert.AreEqual(255, Alpha(pixels, 64, 40 - 2), "inside every join");

        // Behind the start point, along the left leg: a square or round cap covers it, a flat one does not.
        Vector2 beyond = left + (5f * new Vector2(-0.5f, MathF.Sqrt(3f) / 2f));
        Assert.AreEqual(cap != StrokeCap.Flat, Alpha(pixels, (int)beyond.X, (int)beyond.Y) > 0, "cap");
    }
}
