// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Rendering.Raster.Text;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Text;

/// <summary>
/// The glyph fills of <c>DrawGlyphRun</c> (T25.10.01, FR-RAS-090, FR-RAS-094): outlines from the face, placed by the glyph matrices of
/// <c>GlyphRunGeometry</c> times the current transform, quantized (em size to 1/64 pixel, normalized matrix to 1/4096, origin to 1/4 pixel)
/// and filled glyph by glyph under the non-zero rule. The box-glyph face has boxes of known size: at an em size of 40 a glyph is a box 20
/// wide and 28 tall whose left side lies 2 pixels right of its origin, so the expected pixels come from paths placed by hand at the
/// quantized origins, filled by the ordinary <c>FillPath</c> pipeline.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-090")]
[Requirement("FR-RAS-094")]
public sealed class GlyphRunRendererTests
{
    private const int SurfaceSize = 100;

    private const float EmSize = 40f;

    private static readonly ColorF s_translucent = new(0.2f, 0.4f, 0.6f, 0.8f);

    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    private sealed class Harness : IDisposable
    {
        internal Harness(Matrix3x2? device = null)
        {
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(SurfaceSize, SurfaceSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, deviceTransform: device);
        }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal byte[] Snapshot()
        {
            return Target.Bytes.ToArray();
        }

        internal int CountPainted()
        {
            int count = 0;
            for (int i = 3; i < Target.Bytes.Length; i += 4)
            {
                if (Target.Bytes[i] != 0)
                {
                    count++;
                }
            }

            return count;
        }

        internal void Render(DisplayList page)
        {
            new CommandExecutor().RenderToSurface(page, Context);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // A box-glyph face that counts how often each glyph outline is asked for.
    private sealed class CountingFace : IFontFaceRef
    {
        private readonly BoxGlyphFontFace _inner = BoxGlyphFontFace.Default;

        internal Dictionary<uint, int> Lookups { get; } = [];

        public FontFaceIdentity Identity => _inner.Identity;

        public int UnitsPerEm => _inner.UnitsPerEm;

        public int GlyphCount => _inner.GlyphCount;

        public FontFaceMetrics Metrics => _inner.Metrics;

        public FontProgram Program => _inner.Program;

        public Path GetOutline(uint glyphId)
        {
            Lookups[glyphId] = Lookups.GetValueOrDefault(glyphId) + 1;
            return _inner.GetOutline(glyphId);
        }

        public float GetHorizontalAdvance(uint glyphId)
        {
            return _inner.GetHorizontalAdvance(glyphId);
        }

        public float GetVerticalAdvance(uint glyphId)
        {
            return _inner.GetVerticalAdvance(glyphId);
        }
    }

    // ------------------------------------------------------------------ scenes

    private static GlyphRun Run(float originX, float originY, float advance, params uint[] glyphs)
    {
        return Run(BoxGlyphFontFace.Default, EmSize, originX, originY, advance, glyphs);
    }

    private static GlyphRun Run(IFontFaceRef face, float emSize, float originX, float originY, float advance, params uint[] glyphs)
    {
        float[] advances = new float[glyphs.Length];
        var clusters = new GlyphCluster[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            advances[i] = advance;
            clusters[i] = new GlyphCluster(i, 1);
        }

        return GlyphRun.Create(
            face,
            emSize,
            glyphs,
            GlyphPositions.FromAdvances(advances),
            new PointF(originX, originY),
            GlyphOrientation.Horizontal,
            0,
            null,
            new string('x', glyphs.Length),
            clusters,
            new VerticalGlyphForm[glyphs.Length]);
    }

    private static DisplayList GlyphPage(GlyphRun run, ColorF color, Matrix3x2? transform = null)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        if (transform is { } matrix)
        {
            builder.PushTransform(matrix);
        }

        builder.DrawGlyphRun(builder.AddGlyphRun(run), builder.AddPaint(new SolidPaint(color)));
        if (transform is not null)
        {
            builder.PopTransform();
        }

        return builder.Build();
    }

    // The outline of a box glyph placed by hand: a point (x, y) of the em-unit outline lands at (originX + size x, originY - size y).
    private static Path Placed(uint glyph, double originX, double originY, double size = EmSize)
    {
        Path outline = BoxGlyphFontFace.Default.GetOutline(glyph);
        var builder = new PathBuilder();
        int point = 0;
        foreach (PathVerb verb in outline.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    builder.MoveTo(Place(outline.Points[point++], originX, originY, size));
                    break;
                case PathVerb.LineTo:
                    builder.LineTo(Place(outline.Points[point++], originX, originY, size));
                    break;
                case PathVerb.Close:
                    builder.Close();
                    break;
                default:
                    throw new InvalidOperationException("The box-glyph outline has only lines.");
            }
        }

        return builder.ToPath();
    }

    private static Vector2 Place(Vector2 point, double originX, double originY, double size)
    {
        return new Vector2((float)(originX + (point.X * size)), (float)(originY - (point.Y * size)));
    }

    // One FillPath per glyph, in order, with the same paint.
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

    // ------------------------------------------------------------------ the fill equals the placed outlines

    [TestMethod]
    public void ABoxGlyphRun_EqualsFillingEachOutlinePlacedAtItsQuantizedOrigin_ByteForByte()
    {
        // Origins 10.3, 34.2 and 58.1 across and 60.6 down; on the quarter-pixel grid they are 10.25, 34.25 and 58, and 60.5. The notch slots
        // are 1.25 pixels wide, so partial coverage and a translucent paint (blending) are exercised.
        uint[] glyphs = [0xA5A5, 0x1234, 0x0F0F];
        using var byRun = new Harness();
        using var byPaths = new Harness();

        byRun.Render(GlyphPage(Run(10.3f, 60.6f, 23.9f, glyphs), s_translucent));
        byPaths.Render(FillPage(s_translucent, Placed(glyphs[0], 10.25, 60.5), Placed(glyphs[1], 34.25, 60.5), Placed(glyphs[2], 58.0, 60.5)));

        Assert.IsTrue(byRun.CountPainted() > 3 * 20 * 25, "The glyph boxes were painted.");
        CollectionAssert.AreEqual(byPaths.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void ARunUnderATransformAndADeviceTransform_EqualsTheOutlinesPlacedAtTheQuantizedDeviceOrigins()
    {
        // Device scale 0.5 with an offset, page transform scale 2 with an offset: together a scale of 1 and a shift of (3.1, 5.05) + (1, 2) / 2.
        // The glyph origins 10 and 34 land at 13.6 and 37.6 across (13.5 and 37.5 on the grid) and 65.55 down (65.5 on the grid).
        var device = new Matrix3x2(0.5f, 0f, 0f, 0.5f, 3.1f, 5.05f);
        var transform = new Matrix3x2(2f, 0f, 0f, 2f, 1f, 1f);
        uint[] glyphs = [0xA5A5, 0x1234];
        using var byRun = new Harness(device);
        using var byPaths = new Harness();

        byRun.Render(GlyphPage(Run(10f, 60f, 24f, glyphs), s_white, transform));
        byPaths.Render(FillPage(s_white, Placed(glyphs[0], 13.5, 65.5), Placed(glyphs[1], 37.5, 65.5)));

        Assert.IsTrue(byRun.CountPainted() > 0);
        CollectionAssert.AreEqual(byPaths.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void OverlappingGlyphs_AreCompositedOneAfterTheOther()
    {
        // Advance 10: the boxes overlap on 10 pixels; each glyph is its own mask, so the overlap is the translucent paint over itself,
        // exactly as two FillPath commands give it.
        using var byRun = new Harness();
        using var byPaths = new Harness();

        byRun.Render(GlyphPage(Run(10f, 60f, 10f, 0u, 0u), s_translucent));
        byPaths.Render(FillPage(s_translucent, Placed(0, 10.0, 60.0), Placed(0, 20.0, 60.0)));

        CollectionAssert.AreEqual(byPaths.Snapshot(), byRun.Snapshot());
    }

    // ------------------------------------------------------------------ quantization

    [TestMethod]
    [DataRow(10.0f, 10.0)]
    [DataRow(10.1f, 10.0)]
    [DataRow(10.2f, 10.25)]
    [DataRow(10.3f, 10.25)]
    [DataRow(10.4f, 10.5)]
    [DataRow(10.5f, 10.5)]
    [DataRow(10.6f, 10.5)]
    [DataRow(10.7f, 10.75)]
    [DataRow(10.8f, 10.75)]
    [DataRow(10.9f, 11.0)]
    [DataRow(11.0f, 11.0)]
    public void OriginsAtTenthPixelSteps_SnapToTheQuarterPixelGrid(float origin, double snapped)
    {
        // The same offset across and down: a glyph at (origin, origin + 40) is drawn at (snapped, snapped + 40).
        using var byRun = new Harness();
        using var byPath = new Harness();

        byRun.Render(GlyphPage(Run(origin, origin + 40f, 24f, 0u), s_translucent));
        byPath.Render(FillPage(s_translucent, Placed(0, snapped, snapped + 40.0)));

        Assert.IsTrue(byRun.CountPainted() >= 20 * 28);
        CollectionAssert.AreEqual(byPath.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void EmSizes_SnapToTheSixtyFourthPixelGrid_WithTheHalfRoundedUp()
    {
        // 40 + 1/128 is the half step between 40 and 40 + 1/64: one float step below it rounds down, the half itself rounds up.
        const float Half = 40f + (1f / 128f);
        float below = BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(Half) - 1);
        using var atForty = new Harness();
        using var belowHalf = new Harness();
        using var atHalf = new Harness();
        using var atNextStep = new Harness();

        atForty.Render(GlyphPage(Run(BoxGlyphFontFace.Default, 40f, 10f, 60f, 24f, 0xA5A5u), s_translucent));
        belowHalf.Render(GlyphPage(Run(BoxGlyphFontFace.Default, below, 10f, 60f, 24f, 0xA5A5u), s_translucent));
        atHalf.Render(GlyphPage(Run(BoxGlyphFontFace.Default, Half, 10f, 60f, 24f, 0xA5A5u), s_translucent));
        atNextStep.Render(GlyphPage(Run(BoxGlyphFontFace.Default, 40f + (1f / 64f), 10f, 60f, 24f, 0xA5A5u), s_translucent));

        CollectionAssert.AreEqual(atForty.Snapshot(), belowHalf.Snapshot());
        CollectionAssert.AreEqual(atNextStep.Snapshot(), atHalf.Snapshot());
        CollectionAssert.AreNotEqual(atForty.Snapshot(), atHalf.Snapshot(), "1/64 pixel of em size moves the right side of the box by 0.55/64 pixel.");
    }

    [TestMethod]
    [DataRow(40.0, 40.0)]
    [DataRow(40.0078125 - (1.0 / 1048576.0), 40.0)]
    [DataRow(40.0078125, 40.015625)]
    [DataRow(40.0234375, 40.03125)]
    [DataRow(1.0 / 128.0, 1.0 / 64.0)]
    public void Placement_RoundsTheEmSizeToTheSixtyFourthPixel_HalvesAwayFromZero(double size, double expected)
    {
        Assert.IsTrue(GlyphPlacement.TryCreate(size, 0d, 0d, -size, 0d, 0d, out GlyphPlacement placement));

        Assert.AreEqual(expected, placement.EmSize);
        Assert.AreEqual(1d, placement.M11);
        Assert.AreEqual(-1d, placement.M22);
        Assert.AreEqual(0d, placement.M12);
        Assert.AreEqual(0d, placement.M21);
    }

    [TestMethod]
    public void Placement_OfAnEmSizeBelowHalfAStep_DrawsNothing()
    {
        Assert.IsFalse(GlyphPlacement.TryCreate(1.0 / 256.0, 0d, 0d, -1.0 / 256.0, 10d, 10d, out _));
        Assert.IsFalse(GlyphPlacement.TryCreate(0d, 0d, 0d, 0d, 10d, 10d, out _));
    }

    [TestMethod]
    [DataRow(32.0078125, 2049.0 / 4096.0)]
    [DataRow(32.0078125 - (1.0 / 1048576.0), 0.5)]
    [DataRow(32.0078125 + (1.0 / 1048576.0), 2049.0 / 4096.0)]
    [DataRow(32.0, 0.5)]
    public void Placement_RoundsTheNormalizedMatrixToThe4096th_HalvesAwayFromZero(double minor, double expected)
    {
        // diag(64, minor) and diag(minor, -64): the em size is 64 and the minor entry normalizes to minor / 64; 32 + 1/128 is the half step
        // 0.5 + 1/8192, and its mirror image rounds to the mirrored value.
        Assert.IsTrue(GlyphPlacement.TryCreate(64d, 0d, 0d, -minor, 0d, 0d, out GlyphPlacement flipped));
        Assert.IsTrue(GlyphPlacement.TryCreate(minor, 0d, 0d, -64d, 0d, 0d, out GlyphPlacement upright));

        Assert.AreEqual(64d, flipped.EmSize);
        Assert.AreEqual(1d, flipped.M11);
        Assert.AreEqual(-expected, flipped.M22);
        Assert.AreEqual(expected, upright.M11);
        Assert.AreEqual(-1d, upright.M22);
        Assert.AreEqual((float)(64d * expected), upright.LocalTransform.M11);
        Assert.AreEqual(-64f, upright.LocalTransform.M22);
    }

    [TestMethod]
    public void Placement_NormalizesARotationByItsScale()
    {
        // A scale of 30 turned by 30 degrees, with the y flip: the em size is 30 and the normalized entries are the cosine and sine rounded to
        // 1/4096 (cos 30° = 0.866025… → 3547/4096, sin 30° = 0.5 → 2048/4096).
        double cos = Math.Sqrt(3d) / 2d;
        Assert.IsTrue(GlyphPlacement.TryCreate(30d * cos, 30d * 0.5, 30d * 0.5, -30d * cos, 0d, 0d, out GlyphPlacement placement));

        Assert.AreEqual(30d, placement.EmSize, 1e-12);
        Assert.AreEqual(3547d / 4096d, placement.M11);
        Assert.AreEqual(0.5, placement.M12);
        Assert.AreEqual(0.5, placement.M21);
        Assert.AreEqual(-3547d / 4096d, placement.M22);
    }

    [TestMethod]
    [DataRow(10.0, 10, 0)]
    [DataRow(10.124, 10, 0)]
    [DataRow(10.125, 10, 1)]
    [DataRow(10.6, 10, 2)]
    [DataRow(10.9, 11, 0)]
    [DataRow(-10.125, -10, 0)]
    [DataRow(-10.2, -11, 3)]
    [DataRow(-0.1, 0, 0)]
    public void Placement_SplitsTheOriginIntoAWholePixelAndAQuarterPhase_HalvesUp(double origin, int whole, int phase)
    {
        Assert.IsTrue(GlyphPlacement.TryCreate(40d, 0d, 0d, -40d, origin, origin, out GlyphPlacement placement));

        Assert.AreEqual(whole, placement.WholeX);
        Assert.AreEqual(phase, placement.PhaseX);
        Assert.AreEqual(whole, placement.WholeY);
        Assert.AreEqual(phase, placement.PhaseY);
        Assert.AreEqual(phase / 4f, placement.LocalTransform.M31);
        Assert.AreEqual((float)(whole + (phase / 4.0)), placement.DeviceTransform.M31);
    }

    [TestMethod]
    public void Placement_OfAnOriginBeyondTwoToTheThirty_IsRefused()
    {
        Assert.IsTrue(GlyphPlacement.TryCreate(40d, 0d, 0d, -40d, GlyphPlacement.MaxOrigin, 0d, out _));
        Assert.IsFalse(GlyphPlacement.TryCreate(40d, 0d, 0d, -40d, GlyphPlacement.MaxOrigin * 2d, 0d, out _));
        Assert.IsFalse(GlyphPlacement.TryCreate(40d, 0d, 0d, -40d, 0d, double.NaN, out _));
    }

    [TestMethod]
    public void Placement_ComposesTheGlyphMatrixWithTheTransform()
    {
        // The glyph matrix of a run at (10, 60) with em size 40 and a transform that scales by (0.75, 1.5) and moves by (4, -10): the glyph
        // reaches the device as diag(30, -60) at (11.5, 80); the em size is the larger stretch, 60.
        var glyph = new Matrix3x2(40f, 0f, 0f, -40f, 10f, 60f);
        var transform = new Matrix3x2(0.75f, 0f, 0f, 1.5f, 4f, -10f);

        Assert.IsTrue(GlyphPlacement.TryCreate(in glyph, in transform, out GlyphPlacement placement));

        Assert.AreEqual(60d, placement.EmSize);
        Assert.AreEqual(0.5, placement.M11);
        Assert.AreEqual(-1d, placement.M22);
        Assert.AreEqual(11, placement.WholeX);
        Assert.AreEqual(2, placement.PhaseX);
        Assert.AreEqual(80, placement.WholeY);
        Assert.AreEqual(0, placement.PhaseY);
        Assert.AreEqual(new Matrix3x2(30f, 0f, 0f, -60f, 11.5f, 80f), placement.DeviceTransform);
    }

    // ------------------------------------------------------------------ outlines

    [TestMethod]
    public void EachGlyphIdOfARepeatedRun_IsFetchedOncePerRender()
    {
        var face = new CountingFace();
        GlyphRun run = Run(face, EmSize, 5f, 50f, 12f, 7u, 9u, 7u, 7u, 9u, 32u);
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        GlyphRunId id = builder.AddGlyphRun(run);
        PaintId paint = builder.AddPaint(new SolidPaint(s_translucent));
        builder.PushClipGlyphs(id);
        builder.DrawGlyphRun(id, paint);
        builder.PopClip();
        builder.DrawGlyphRun(id, paint);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, 20f, 5f, 90f, 12f, 9u, 7u)), paint);
        DisplayList page = builder.Build();
        face.Lookups.Clear();
        using var harness = new Harness();

        harness.Render(page);

        Assert.AreEqual(3, face.Lookups.Count);
        Assert.AreEqual(1, face.Lookups[7u]);
        Assert.AreEqual(1, face.Lookups[9u]);
        Assert.AreEqual(1, face.Lookups[32u]);

        harness.Render(page);

        Assert.AreEqual(2, face.Lookups[7u], "A new render fetches the outlines again: they are kept for one page only.");
        Assert.AreEqual(2, face.Lookups[9u]);
    }

    [TestMethod]
    public void ARunWithoutPaint_DrawsNothingAndLooksUpNoOutline()
    {
        var face = new CountingFace();
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(face, EmSize, 10f, 60f, 24f, 1u, 2u)));
        DisplayList page = builder.Build();
        face.Lookups.Clear();
        using var harness = new Harness();

        harness.Render(page);

        Assert.AreEqual(0, harness.CountPainted());
        Assert.IsEmpty(face.Lookups);
    }

    // ------------------------------------------------------------------ glyph clips use the same placement

    [TestMethod]
    public void AnOpaqueFillUnderTheGlyphClipOfARun_CoversExactlyThePixelsOfTheRunsGlyphFill()
    {
        // Origins off the grid in both directions, so the quantized placement matters; the glyphs share no pixel.
        GlyphRun run = Run(10.3f, 60.6f, 23.9f, 0xA5A5, 0x1234, 0x0F0F);
        AssertClipCoversTheFill(run, transform: null);
    }

    [TestMethod]
    public void UnderARotationAndAScale_TheGlyphClipStillCoversExactlyThePixelsOfTheGlyphFill()
    {
        // Turned by 20 degrees and scaled by 1.1 about a point off the pixel grid: the glyph edges are slanted and every vertex is off the
        // grid, so the clip and the fill agree only if both use the same quantized vertices.
        Matrix3x2 transform = Matrix3x2.CreateRotation(20f * MathF.PI / 180f, new Vector2(10.3f, 40.7f)) * Matrix3x2.CreateScale(1.1f);
        GlyphRun run = Run(10.3f, 50.6f, 23.9f, 0xA5A5, 0x1234, 0x0F0F);
        AssertClipCoversTheFill(run, transform);
    }

    private static void AssertClipCoversTheFill(GlyphRun run, Matrix3x2? transform)
    {
        using var filled = new Harness();
        using var clipped = new Harness();
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.PushTransform(transform ?? Matrix3x2.Identity);
        builder.PushClipGlyphs(builder.AddGlyphRun(run));

        // A square far larger than the page, so that it covers the page under any of the transforms of these tests.
        builder.FillPath(builder.AddPath(Square(-1000f, 1000f)), builder.AddPaint(new SolidPaint(s_white)));
        builder.PopClip();
        builder.PopTransform();

        filled.Render(GlyphPage(run, s_white, transform));
        clipped.Render(builder.Build());

        // White under coverage c is (c, c, c, c) either way: the glyph fill composites c, the clipped fill 255 × c / 255.
        Assert.IsTrue(filled.CountPainted() > 3 * 20 * 20);
        CollectionAssert.AreEqual(filled.Snapshot(), clipped.Snapshot());
    }
}
