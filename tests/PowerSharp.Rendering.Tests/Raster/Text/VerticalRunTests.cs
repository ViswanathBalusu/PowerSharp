// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Raster.Text.GlyphTestScenes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Text;

/// <summary>
/// Vertical glyph runs in the raster backend (T25.10.02, FR-RAS-090): each glyph stands at <c>GlyphRun.GetGlyphOrigin(i)</c> with the
/// vertical advances and offsets of the run, <c>Rotated90</c> glyphs turn a quarter turn about their pen on the em-box centre line,
/// <c>Upright</c> glyphs keep their orientation, offsets apply before the 1/4-pixel quantization and a mixed run renders glyph by glyph.
/// </summary>
/// <remarks>
/// The box-glyph face has an ascender of 0.8 em, a descender of −0.2 em and a horizontal advance of 0.6 em. With an em size of 40 an upright
/// glyph whose pen is (px, py) has its baseline origin at (px − 12, py + 32), and a turned glyph maps the outline point (x, y) to
/// (px − 12 + 40y, py + 40x) (S03.07 geometry).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-090")]
public sealed class VerticalRunTests
{
    private static readonly ColorF s_translucent = new(0.2f, 0.4f, 0.6f, 0.8f);

    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    private static DisplayList GlyphPage(GlyphRun run, ColorF color, Matrix3x2? transform = null)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.PushTransform(transform ?? Matrix3x2.Identity);
        builder.DrawGlyphRun(builder.AddGlyphRun(run), builder.AddPaint(new SolidPaint(color)));
        builder.PopTransform();
        return builder.Build();
    }

    private static DisplayList FillPage(ColorF color, params Path[] glyphs)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        PaintId paint = builder.AddPaint(new SolidPaint(color));
        foreach (Path glyph in glyphs)
        {
            builder.FillPath(builder.AddPath(glyph), paint);
        }

        return builder.Build();
    }

    // A run that mixes both forms, with offsets off the pixel grid, from a pen off the grid.
    private static GlyphRun MixedRun()
    {
        return VerticalRun(
            60.3f,
            10.2f,
            40f,
            [0xA5A5, 0x1234, 0x0F0F, 0x8001],
            [VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90, VerticalGlyphForm.Upright, VerticalGlyphForm.Rotated90],
            [new PointF(0f, 0f), new PointF(1.1f, 0.6f), new PointF(-0.7f, 2.3f), new PointF(0.35f, -0.4f)]);
    }

    [TestMethod]
    public void AMixedVerticalRun_PlacesEveryGlyphByItsGeometryTransform_OnTheQuarterPixelGrid()
    {
        // Every glyph matrix of S03.07 has the linear part diag(40, -40) or the quarter turn [0 40; 40 0], which the quantization keeps; only
        // the origin moves, to the nearest quarter pixel. Each outline is placed by hand with that matrix and filled on its own.
        GlyphRun run = MixedRun();
        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);
        var expected = new Path[run.GlyphCount];
        for (int i = 0; i < run.GlyphCount; i++)
        {
            Matrix3x2 m = matrices[i];
            expected[i] = Placed(run.GetGlyphId(i), m.M11, m.M12, m.M21, m.M22, Quarter(m.M31), Quarter(m.M32));
        }

        using var byRun = new GlyphHarness();
        using var byPaths = new GlyphHarness();

        byRun.Render(GlyphPage(run, s_translucent));
        byPaths.Render(FillPage(s_translucent, expected));

        Assert.IsTrue(byRun.CountPainted() > 4 * 20 * 20, "Every glyph was painted.");
        CollectionAssert.AreEqual(byPaths.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void TheGlyphsOfAMixedRun_StandWhereTheSpecPutsThem()
    {
        // By hand, from the face metrics: glyph 0 has its pen at (60.3, 10.2), upright, so its baseline origin is (48.3, 42.2), on the grid
        // (48.25, 42.25); its box covers x from 50.25 to 70.25 and y from 14.25 to 42.25. Glyph 1 has its pen at (61.4, 50.8) and is turned,
        // so its outline point (x, y) lands at (49.4 + 40y, 50.8 + 40x), on the grid (49.5 + 40y, 50.75 + 40x): x from 49.5 to 77.5 and y
        // from 52.75 to 72.75.
        using var harness = new GlyphHarness();
        harness.Render(GlyphPage(MixedRun(), s_white));
        byte[] pixels = harness.Snapshot();

        // Glyph 0: full inside, partial on its left, right and bottom edges, nothing outside.
        AssertCoverage(1.0, pixels, 60, 30);
        AssertCoverage(0.75, pixels, 50, 30, "The left side at x = 50.25 covers three quarters of column 50.");
        AssertCoverage(0.25, pixels, 70, 30, "The right side at x = 70.25 covers a quarter of column 70.");
        AssertCoverage(0.25, pixels, 60, 42, "The baseline at y = 42.25 covers a quarter of row 42.");
        AssertCoverage(0.0, pixels, 49, 30);
        AssertCoverage(0.0, pixels, 71, 30);
        AssertCoverage(0.0, pixels, 60, 43);

        // Glyph 1: turned, so it is 28 pixels wide and 20 tall, with its baseline on the left.
        AssertCoverage(1.0, pixels, 60, 62);
        AssertCoverage(0.5, pixels, 49, 62, "The baseline at x = 49.5 covers half of column 49.");
        AssertCoverage(0.25, pixels, 60, 52, "The side at y = 52.75 covers a quarter of row 52.");
        AssertCoverage(0.75, pixels, 60, 72, "The side at y = 72.75 covers three quarters of row 72.");
        AssertCoverage(0.0, pixels, 48, 62);
        AssertCoverage(0.0, pixels, 60, 51);
        AssertCoverage(0.0, pixels, 60, 73);
    }

    // White paint under coverage c gives the alpha 255 c; the coverage of the rasterizer is within one 8-bit step (RR-RAS-002).
    private static void AssertCoverage(double coverage, byte[] pixels, int x, int y, string? message = null)
    {
        Assert.AreEqual(coverage * 255d, Alpha(pixels, x, y), 1d, message ?? $"Pixel ({x}, {y}).");
    }

    [TestMethod]
    public void AnUprightAndARotatedGlyphAtTheSamePen_DifferByExactlyAQuarterTurn()
    {
        // Pen (50, 10). Upright: (x, y) -> (38 + 40x, 42 - 40y). Turned: (x, y) -> (38 + 40y, 10 + 40x). So the turned glyph is the upright one
        // turned by (u, v) -> (80 - v, u - 28): pixel (i, j) of the upright glyph becomes pixel (79 - j, i - 28) of the turned one.
        uint[] glyph = [0xA5A5];
        using var upright = new GlyphHarness();
        using var turned = new GlyphHarness();

        upright.Render(GlyphPage(VerticalRun(50f, 10f, 40f, glyph, [VerticalGlyphForm.Upright]), s_translucent));
        turned.Render(GlyphPage(VerticalRun(50f, 10f, 40f, glyph, [VerticalGlyphForm.Rotated90]), s_translucent));
        byte[] a = upright.Snapshot();
        byte[] b = turned.Snapshot();

        int painted = 0;
        for (int j = 0; j < SurfaceSize; j++)
        {
            for (int i = 0; i < SurfaceSize; i++)
            {
                int ti = 79 - j;
                int tj = i - 28;
                bool inside = ti >= 0 && ti < SurfaceSize && tj >= 0 && tj < SurfaceSize;
                int source = ((j * SurfaceSize) + i) * 4;
                for (int c = 0; c < 4; c++)
                {
                    byte expected = a[source + c];
                    byte actual = inside ? b[(((tj * SurfaceSize) + ti) * 4) + c] : (byte)0;
                    Assert.AreEqual(expected, actual, $"Pixel ({i}, {j}), channel {c}.");
                }

                painted += a[source + 3] != 0 ? 1 : 0;
            }
        }

        Assert.AreEqual(upright.CountPainted(), turned.CountPainted());
        Assert.IsTrue(painted >= 20 * 24, "The upright box covers 20 × 28 pixels less its notches, at most 4 deep.");
    }

    [TestMethod]
    public void PerGlyphOffsets_ApplyBeforeTheQuantization()
    {
        // The pen (50.1, 10.1) plus the offset (0.1, 0.1) is (50.2, 10.2); the upright glyph origin (38.2, 42.2) rounds to (38.25, 42.25).
        // Rounding the pen and the offset on their own would give (38, 42) instead.
        using var byRun = new GlyphHarness();
        using var byPath = new GlyphHarness();
        using var unrounded = new GlyphHarness();

        byRun.Render(GlyphPage(VerticalRun(50.1f, 10.1f, 40f, [0x0F0F], [VerticalGlyphForm.Upright], [new PointF(0.1f, 0.1f)]), s_translucent));
        byPath.Render(FillPage(s_translucent, PlacedUpright(0x0F0F, 38.25, 42.25)));
        unrounded.Render(FillPage(s_translucent, PlacedUpright(0x0F0F, 38.0, 42.0)));

        CollectionAssert.AreEqual(byPath.Snapshot(), byRun.Snapshot());
        CollectionAssert.AreNotEqual(unrounded.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void TheGlyphClipOfAMixedVerticalRun_CoversExactlyThePixelsOfItsFill()
    {
        // Under a rotation and a scale too, so that every vertex is off the grid.
        AssertClipCoversTheFill(MixedRun(), transform: null);
        AssertClipCoversTheFill(MixedRun(), Matrix3x2.CreateRotation(0.3f, new Vector2(70.3f, 90.7f)) * Matrix3x2.CreateScale(0.9f));
    }

    private static void AssertClipCoversTheFill(GlyphRun run, Matrix3x2? transform)
    {
        using var filled = new GlyphHarness();
        using var clipped = new GlyphHarness();
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.PushTransform(transform ?? Matrix3x2.Identity);
        builder.PushClipGlyphs(builder.AddGlyphRun(run));
        builder.FillPath(builder.AddPath(Square(-1000f, 1000f)), builder.AddPaint(new SolidPaint(s_white)));
        builder.PopClip();
        builder.PopTransform();

        filled.Render(GlyphPage(run, s_white, transform));
        clipped.Render(builder.Build());

        Assert.IsTrue(filled.CountPainted() > 4 * 15 * 15);
        CollectionAssert.AreEqual(filled.Snapshot(), clipped.Snapshot());
    }

    private static Path Square(float from, float to)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(from, from))
            .LineTo(new Vector2(to, from))
            .LineTo(new Vector2(to, to))
            .LineTo(new Vector2(from, to))
            .Close()
            .ToPath();
    }
}
