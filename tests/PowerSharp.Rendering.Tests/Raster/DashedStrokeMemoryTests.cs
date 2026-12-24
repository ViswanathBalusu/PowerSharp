// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Fuzz.Raster;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Rendering.Raster.Strokes;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster;

/// <summary>
/// The dashes of a path that is much longer than the picture (T25.15.05): those that cannot reach the drawn pixels are left out before they are outlined, so that the
/// outline stays under the memory budget, and the pixels are those of the whole outline.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-381")]
public sealed class DashedStrokeMemoryTests
{
    private const int Size = 100;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TheListOfTheFuzzFinding_StaysUnderTheBudget()
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));

        RasterFuzzOutcome outcome = RasterFuzzCase.Run([0x06, 0x3F], scope);

        // The pixel as it was drawn with every dash, under a budget of 16 GiB.
        Assert.AreEqual("generated", outcome.Label);
        Assert.AreEqual("A8B3CFF3", Convert.ToHexString(outcome.Pixels));
    }

    [TestMethod]
    [DataRow(2f, StrokeCap.Flat, StrokeJoin.Miter, 0f, false)]
    [DataRow(2f, StrokeCap.Round, StrokeJoin.Round, 1.25f, true)]
    [DataRow(3f, StrokeCap.Square, StrokeJoin.Miter, -0.5f, true)]
    [DataRow(1.5f, StrokeCap.Square, StrokeJoin.Bevel, 100.3f, false)]
    [DataRow(0.4f, StrokeCap.Round, StrokeJoin.Round, 0f, false)]
    [DataRow(0f, StrokeCap.Flat, StrokeJoin.Miter, 0.75f, true)]
    public void ClippedDashes_DrawThePixelsOfAllDashes(float width, StrokeCap cap, StrokeJoin join, float offset, bool closed)
    {
        var style = new StrokeStyle(width, cap, join, 10f, [1.7f, 0.9f], offset, capsOnDashes: true);
        Path path = Zigzag(closed);
        int inked = 0;
        foreach (Matrix3x2 linear in (Matrix3x2[])[Matrix3x2.Identity, new Matrix3x2(1.1f, 0.06f, -0.4f, 0.9f, 3.3f, -7.7f)])
        {
            foreach (float left in (float[])[0f, 613.4f, 1150f])
            {
                Matrix3x2 transform = linear * Matrix3x2.CreateTranslation(-left, 0f);

                byte[] part = Draw(path, style, transform, everyDash: false);
                byte[] whole = Draw(path, style, transform, everyDash: true);

                Assert.IsTrue(part.AsSpan().SequenceEqual(whole), $"The pixels from {left} on differ.");
                inked += part.Count(static b => b != 0);
            }
        }

        Assert.IsGreaterThan(1000, inked);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeptDashes_AreThoseOfTheWholePath(bool closed)
    {
        var style = new StrokeStyle(2f, StrokeCap.Round, StrokeJoin.Round, 10f, [1.7f, 0.9f], 0.3f, capsOnDashes: true);
        Path path = Zigzag(closed);

        List<string> whole = Contours(path, style, null, out bool wholeLeftOut);
        List<string> part = Contours(path, style, new DashClip(600.0, 40.0, 640.0, 60.0), out bool partLeftOut);

        Assert.IsFalse(wholeLeftOut);
        Assert.IsTrue(partLeftOut);
        Assert.IsGreaterThan(0, part.Count);
        Assert.IsLessThan(whole.Count / 10, part.Count);

        // In the same order, with the same points.
        int next = 0;
        foreach (string contour in part)
        {
            next = whole.IndexOf(contour, next) + 1;
            Assert.IsGreaterThan(0, next, contour);
        }
    }

    [TestMethod]
    public void Hairline_LeavesDashesOut()
    {
        var style = new StrokeStyle(0f, StrokeCap.Flat, StrokeJoin.Miter, 10f, [1.7f, 0.9f], 0f, capsOnDashes: false);
        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var hairlines = new HairlineRasterizer(budget);
        using var points = new OutlineBuffer<Vector2>(budget, 64);
        using var contours = new OutlineBuffer<FlatSubpath>(budget, 64);

        hairlines.Outline(Zigzag(closed: false), style, Matrix3x2.Identity, 0.1f, points, contours);
        int whole = contours.Count;
        points.Clear();
        contours.Clear();
        hairlines.Outline(Zigzag(closed: false), style, Matrix3x2.Identity, 0.1f, points, contours, new HandlerGuards.PixelBox(0, 0, 100, 100));

        Assert.IsGreaterThan(0, contours.Count);
        Assert.IsLessThan(whole / 5, contours.Count);
    }

    [TestMethod]
    public void ShortPaths_KeepEveryDash()
    {
        var style = new StrokeStyle(2f, StrokeCap.Flat, StrokeJoin.Round, 10f, [1.7f, 0.9f], 0f, capsOnDashes: false);
        var line = new PathBuilder().MoveTo(new Vector2(0f, 5f)).LineTo(new Vector2(500f, 5f)).ToPath();

        List<string> part = Contours(line, style, new DashClip(0.0, 0.0, 10.0, 10.0), out bool leftOut);

        Assert.IsFalse(leftOut, "The outline can be used again where the path is moved.");
        Assert.HasCount(Contours(line, style, null, out _).Count, part);
    }

    // Eight rows across the page with sharp turns: about 9,600 points long, 3,700 dashes.
    private static Path Zigzag(bool closed)
    {
        PathBuilder builder = new PathBuilder().MoveTo(new Vector2(-20f, 3f));
        for (int row = 0; row < 8; row++)
        {
            float to = row % 2 == 0 ? 1210f : -12f;
            builder.LineTo(new Vector2(to, 8f + (row * 12f)));
        }

        if (closed)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    // Draws the path on a surface of 100 x 100 pixels.
    private static byte[] Draw(Path path, StrokeStyle style, Matrix3x2 transform, bool everyDash)
    {
        var builder = new DisplayListBuilder(new SizeF(Size, Size));
        builder.PushTransform(transform);
        builder.StrokePath(builder.AddPath(path), builder.AddStroke(style), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
        builder.PopTransform();

        using var budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
        using var pool = new SurfacePool(budget);
        using Surface target = pool.Rent(Size, Size);
        var context = new RenderContext(pool, target, budget, RasterLimits.Default, simd: RasterSimd.Select(0)) { OutlinesEveryDash = everyDash };
        new CommandExecutor().RenderToSurface(builder.Build(), context);
        byte[] pixels = new byte[Size * Size * 4];
        for (int y = 0; y < Size; y++)
        {
            target.GetRow(y)[..(Size * 4)].CopyTo(pixels.AsSpan(y * Size * 4));
        }

        return pixels;
    }

    private static List<string> Contours(Path path, StrokeStyle style, DashClip? clip, out bool leftOut)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var contours = new ArrayBufferWriter<FlatSubpath>();
        leftOut = Stroker.StrokeWithin(path, style, 0.1f, clip, points, contours);
        var texts = new List<string>();
        foreach (FlatSubpath contour in contours.WrittenSpan)
        {
            texts.Add(string.Join(' ', points.WrittenSpan.Slice(contour.Start, contour.Count).ToArray()));
        }

        return texts;
    }
}
