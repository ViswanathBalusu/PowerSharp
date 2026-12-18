// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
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
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Coverage;
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Geometry;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Clipping;

/// <summary>
/// The clip of a glyph run (T25.01.08, FR-RAS-073): <c>PushClipGlyphs</c> clips to the union of the glyph outlines, rasterized together as one
/// non-zero path. The box-glyph face has boxes of known size, so the expected geometry is worked out by hand: at an em size of 40 a glyph is a
/// box 20 wide and 28 tall whose left side lies 2 pixels right of its origin, and glyph 0 has no notch.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-073")]
public sealed class GlyphClipTests
{
    private const int SurfaceSize = 100;

    private const float EmSize = 40f;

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

        internal byte AlphaAt(int x, int y)
        {
            return Target.GetRow(y)[(4 * x) + 3];
        }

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

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // A fill whose paint is a gradient shader: the gradient paints are drawn by later tasks, so the test supplies the shader and runs the same
    // pipeline as the solid fill (guards, edge clip, cells, clip view, compositor).
    private sealed class GradientExecutor : CommandExecutor
    {
        private readonly DeviceFlattener _flattener = new();

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            if (context.Page is not { } page
                || !page.Resources.Paths.TryGet(command.Path, out Path? path)
                || !HandlerGuards.TryGetFillBox(context, command, out HandlerGuards.PixelBox box))
            {
                return;
            }

            RectClip drawBox = new RectClip(box.Left, box.Top, box.Right, box.Bottom).Intersect(context.Clips.Box);
            if (drawBox.IsEmpty)
            {
                return;
            }

            box = new HandlerGuards.PixelBox(drawBox.Left, drawBox.Top, drawBox.Right, drawBox.Bottom);
            using var edges = new EdgeList(context.Budget);
            using var fixedEdges = new FixedEdgeList(context.Budget);
            using var cells = new CellBuffer(context.Budget);
            using var spans = new SpanList(context.Budget);
            using var clipped = new SpanList(context.Budget);
            _flattener.Flatten(path, context.State.Transform, edges);
            if (!EdgeClipper.TryClip(context, Opcode.FillPath, edges, in box, fixedEdges) || fixedEdges.Count == 0
                || !context.Clips.TryResolve(context, out ClipView clip))
            {
                return;
            }

            CellAccumulator.Accumulate(fixedEdges.Edges, in box, cells);
            var source = SpanSource.FromShader(new RampShader());
            new SpanCompositor(context.Simd).Composite(context.State.Target, cells, command.FillRule, spans, in source, context, false, clip.Mask, clipped);
        }
    }

    // Opaque, and different at every pixel of a row and of a column, so that a clip that moves or misses a pixel changes the bytes.
    private sealed class RampShader : ISpanShader
    {
        public bool IsOpaque => true;

        public void Shade(int x, int y, Span<byte> destination)
        {
            for (int i = 0; i < destination.Length / 4; i++)
            {
                destination[4 * i] = (byte)Math.Min(255, (x + i) * 2);
                destination[(4 * i) + 1] = (byte)Math.Min(255, y * 2);
                destination[(4 * i) + 2] = 77;
                destination[(4 * i) + 3] = 255;
            }
        }
    }

    // Records what the clip stack looked like right after the glyph clip was pushed.
    private sealed class ProbeExecutor : CommandExecutor
    {
        internal long MasksBuiltAfterPush { get; private set; } = -1;

        internal bool HasMaskAfterPush { get; private set; }

        internal bool EmptyAfterPush { get; private set; }

        internal RectClip BoxAfterPush { get; private set; }

        internal bool StateEmptyAfterPush { get; private set; }

        internal ClipMask? ResolvedMask { get; private set; }

        internal RectClip ResolvedMaskBounds { get; private set; }

        internal byte[] MaskBytes { get; private set; } = [];

        internal override void PushClipGlyphs(RenderContext context, PushClipGlyphsView command)
        {
            base.PushClipGlyphs(context, command);
            MasksBuiltAfterPush = context.Clips.MasksBuilt;
            HasMaskAfterPush = context.Clips.HasMask;
            EmptyAfterPush = context.Clips.IsEmpty;
            BoxAfterPush = context.Clips.Box;
            StateEmptyAfterPush = context.State.IsClipEmpty;
        }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            if (ResolvedMask is null && context.Clips.TryResolve(context, out ClipView view) && view.Mask is { } mask)
            {
                ResolvedMask = mask;
                ResolvedMaskBounds = mask.Bounds;
                MaskBytes = mask.Bytes.ToArray();
            }

            base.FillPath(context, command);
        }
    }

    // ------------------------------------------------------------------ scenes

    private static GlyphRun Run(float originX, float originY, float advance, params uint[] glyphs)
    {
        float[] advances = new float[glyphs.Length];
        var clusters = new GlyphCluster[glyphs.Length];
        for (int i = 0; i < glyphs.Length; i++)
        {
            advances[i] = advance;
            clusters[i] = new GlyphCluster(i, 1);
        }

        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            EmSize,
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

    private static Path WholePage()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(SurfaceSize, 0f))
            .LineTo(new Vector2(SurfaceSize, SurfaceSize))
            .LineTo(new Vector2(0f, SurfaceSize))
            .Close()
            .ToPath();
    }

    // The union path of a run, worked out here from the outlines of the face and the layout rule (the glyph origin is the first origin plus
    // the advances before it; a point (x, y) of the em-unit outline lands at (origin + size x, baseline - size y)), without GlyphRunGeometry.
    private static Path UnionOf(float originX, float originY, float advance, params uint[] glyphs)
    {
        var builder = new PathBuilder();
        for (int i = 0; i < glyphs.Length; i++)
        {
            Path outline = BoxGlyphFontFace.Default.GetOutline(glyphs[i]);
            float glyphX = originX + (i * advance);
            int point = 0;
            foreach (PathVerb verb in outline.Verbs)
            {
                switch (verb)
                {
                    case PathVerb.MoveTo:
                        builder.MoveTo(Place(outline.Points[point++], glyphX, originY));
                        break;
                    case PathVerb.LineTo:
                        builder.LineTo(Place(outline.Points[point++], glyphX, originY));
                        break;
                    case PathVerb.Close:
                        builder.Close();
                        break;
                    default:
                        throw new InvalidOperationException("The box-glyph outline has only lines.");
                }
            }
        }

        return builder.ToPath();
    }

    private static Vector2 Place(Vector2 point, float glyphX, float baselineY)
    {
        return new Vector2((float)(glyphX + ((double)point.X * EmSize)), (float)(baselineY - ((double)point.Y * EmSize)));
    }

    // One page: an optional transform, a clip (by run or by path), a gradient fill of the whole page, the pop.
    private static DisplayList GlyphClipPage(GlyphRun run, Matrix3x2? transform = null)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        if (transform is { } matrix)
        {
            builder.PushTransform(matrix);
        }

        builder.PushClipGlyphs(builder.AddGlyphRun(run));
        builder.FillPath(builder.AddPath(WholePage()), builder.AddPaint(new SolidPaint(s_white)));
        builder.PopClip();
        if (transform is not null)
        {
            builder.PopTransform();
        }

        return builder.Build();
    }

    private static DisplayList PathClipPage(Path union, Matrix3x2? transform = null)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        if (transform is { } matrix)
        {
            builder.PushTransform(matrix);
        }

        builder.PushClip(builder.AddPath(union), FillRule.NonZero, antialias: true);
        builder.FillPath(builder.AddPath(WholePage()), builder.AddPaint(new SolidPaint(s_white)));
        builder.PopClip();
        if (transform is not null)
        {
            builder.PopTransform();
        }

        return builder.Build();
    }

    // ------------------------------------------------------------------ the union path

    [TestMethod]
    public void AGradientFillUnderAGlyphClip_EqualsTheSameFillUnderTheUnionPath_ByteForByte()
    {
        // Three notched glyphs, 24 apart: the boxes 12..32, 36..56 and 60..80 across and 32..60 down, with edges at quarter pixels (the notch
        // slots are 1.25 pixels wide), so partial coverage is exercised.
        uint[] glyphs = [0xA5A5, 0x1234, 0x0F0F];
        using var byRun = new Harness();
        using var byPath = new Harness();

        new GradientExecutor().RenderToSurface(GlyphClipPage(Run(10f, 60f, 24f, glyphs)), byRun.Context);
        new GradientExecutor().RenderToSurface(PathClipPage(UnionOf(10f, 60f, 24f, glyphs)), byPath.Context);

        Assert.IsTrue(byRun.CountPainted() > 3 * 20 * 20, "The glyph boxes were painted.");
        Assert.IsTrue(byRun.CountPainted() < 3 * 20 * 28, "The notches and the gaps between the glyphs were left clear.");
        CollectionAssert.AreEqual(byPath.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void AGlyphClipUnderATransform_EqualsTheUnionPathUnderTheSameTransform()
    {
        uint[] glyphs = [0xA5A5, 0x1234];
        var transform = new Matrix3x2(0.75f, 0f, 0f, 1.5f, 4f, -10f);
        using var byRun = new Harness();
        using var byPath = new Harness();

        new GradientExecutor().RenderToSurface(GlyphClipPage(Run(10f, 60f, 24f, glyphs), transform), byRun.Context);
        new GradientExecutor().RenderToSurface(PathClipPage(UnionOf(10f, 60f, 24f, glyphs), transform), byPath.Context);

        Assert.IsTrue(byRun.CountPainted() > 0);
        CollectionAssert.AreEqual(byPath.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void TheClipIsTheSameUnderTheDeviceTransformOfTheRender()
    {
        var device = new Matrix3x2(0.5f, 0f, 0f, 0.5f, 3f, 5f);
        uint[] glyphs = [0xA5A5, 0x1234];
        using var byRun = new Harness(device);
        using var byPath = new Harness(device);

        new GradientExecutor().RenderToSurface(GlyphClipPage(Run(10f, 60f, 24f, glyphs)), byRun.Context);
        new GradientExecutor().RenderToSurface(PathClipPage(UnionOf(10f, 60f, 24f, glyphs)), byPath.Context);

        Assert.IsTrue(byRun.CountPainted() > 0);
        CollectionAssert.AreEqual(byPath.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void TheOutlinesArePlacedInDeviceSpaceAtTheQuantizedOrigins()
    {
        // T25.10.01: the clip uses the quantized placement of the glyph fills. Origins 10.3 and 34.2 across and 60.6 down land on the
        // quarter-pixel grid at 10.25, 34.25 and 60.5, so the boxes span x 12.25..56.25 and y 32.5..60.5, in device pixels.
        GlyphRun run = Run(10.3f, 60.6f, 23.9f, 0xA5A5u, 0x1234u);
        using var harness = new Harness();
        harness.Context.BeginPage(GlyphClipPage(run));
        try
        {
            Assert.IsTrue(GlyphClipBuilder.TryBuildOutline(harness.Context, new GlyphRunId(0), out Path outline));
            Assert.AreEqual(2, outline.SubpathCount);
            Assert.AreEqual(new RectangleF(12.25f, 32.5f, 44f, 28f), outline.Bounds);
            Assert.AreEqual(SyntheticStyle.None, GlyphClipBuilder.StyleOf(run));
        }
        finally
        {
            harness.Context.EndPage();
        }
    }

    // ------------------------------------------------------------------ overlap (FR-RAS-073: the union under the non-zero rule)

    [TestMethod]
    public void OverlappingGlyphBoxes_GiveCoverage255InTheOverlap()
    {
        // Glyph 0 is a plain box. Advance 10: the boxes are x 12..32 and x 22..42, y 32..60; they overlap on x 22..32.
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        executor.RenderToSurface(GlyphClipPage(Run(10f, 60f, 10f, 0u, 0u)), harness.Context);

        Assert.IsNotNull(executor.ResolvedMask, "Two glyphs are not a pixel-aligned rectangle: the clip has a mask.");
        Assert.AreEqual(new RectClip(12, 32, 42, 60), executor.ResolvedMaskBounds);
        int width = executor.ResolvedMaskBounds.Width;
        byte Coverage(int x, int y)
        {
            return executor.MaskBytes[((y - 32) * width) + (x - 12)];
        }

        for (int y = 32; y < 60; y++)
        {
            for (int x = 12; x < 42; x++)
            {
                Assert.AreEqual(255, Coverage(x, y), $"The union of the boxes covers ({x}, {y}) fully, overlap or not.");
            }
        }

        Assert.AreEqual(255, harness.AlphaAt(27, 45), "A fill in the overlap is fully opaque.");
        Assert.AreEqual(0, harness.AlphaAt(11, 45));
        Assert.AreEqual(0, harness.AlphaAt(42, 45));
        Assert.AreEqual(30 * 28, harness.CountPainted());
    }

    [TestMethod]
    public void OverlappingGlyphBoxesAtQuarterPixels_NeverExceedFullCoverageAndAgreeWithTheUnionPath()
    {
        // Advance 10.25: three plain boxes 20 wide that start 10.25 apart overlap by 9.75 pixels, so the edges of the union and of the overlaps
        // fall at quarter pixels and partial coverage is exercised next to the overlap.
        using var byRun = new Harness();
        using var byPath = new Harness();

        new GradientExecutor().RenderToSurface(GlyphClipPage(Run(10f, 60f, 10.25f, 0u, 0u, 0u)), byRun.Context);
        new GradientExecutor().RenderToSurface(PathClipPage(UnionOf(10f, 60f, 10.25f, 0u, 0u, 0u)), byPath.Context);

        CollectionAssert.AreEqual(byPath.Snapshot(), byRun.Snapshot());
        Assert.AreEqual(255, byRun.AlphaAt(30, 40));
    }

    // ------------------------------------------------------------------ empty and outside

    [TestMethod]
    public void AnEmptyRun_ClipsEverything()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        executor.RenderToSurface(GlyphClipPage(Run(10f, 60f, 24f)), harness.Context);

        Assert.IsTrue(executor.EmptyAfterPush, "The clip stack has no pixel left.");
        Assert.IsTrue(executor.StateEmptyAfterPush, "The state of the render has no pixel left, so the draw guards skip.");
        Assert.AreEqual(0L, executor.MasksBuiltAfterPush);
        Assert.IsNull(executor.ResolvedMask);
        Assert.AreEqual(0, harness.CountPainted());
    }

    [TestMethod]
    public void AnEmptyRun_ClipsEverythingNestedInIt_AndPopRestoresTheClip()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        PathId page = builder.AddPath(WholePage());
        PaintId paint = builder.AddPaint(new SolidPaint(s_white));
        builder.PushClipGlyphs(builder.AddGlyphRun(Run(10f, 60f, 24f)));
        builder.PushClip(page, FillRule.NonZero, antialias: true);
        builder.FillPath(page, paint);
        builder.PopClip();
        builder.PopClip();
        builder.FillPath(builder.AddPath(Rectangle(0f, 0f, 10f, 10f)), paint);

        new CommandExecutor().RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(100, harness.CountPainted(), "Only the fill after the pops drew.");
        Assert.AreEqual(255, harness.AlphaAt(9, 9));
    }

    [TestMethod]
    public void ARunOutsideThePage_ClipsEverything()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        executor.RenderToSurface(GlyphClipPage(Run(500f, 60f, 24f, 0xA5A5u, 0x1234u)), harness.Context);

        Assert.IsTrue(executor.EmptyAfterPush);
        Assert.AreEqual(0, harness.CountPainted());
    }

    // ------------------------------------------------------------------ rectangle shortcut, laziness, nesting

    [TestMethod]
    public void ASingleBoxGlyphOnWholePixels_IsARectangleAndRentsNoMask()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();
        long baseline = harness.Pool.RentedCount;

        executor.RenderToSurface(GlyphClipPage(Run(10f, 60f, 24f, 0u)), harness.Context);

        Assert.IsFalse(executor.HasMaskAfterPush);
        Assert.AreEqual(new RectClip(12, 32, 32, 60), executor.BoxAfterPush);
        Assert.AreEqual(baseline, harness.Pool.RentedCount, "No mask was rented, as for the equivalent rectangle path.");
        Assert.AreEqual(20 * 28, harness.CountPainted());
        Assert.AreEqual(255, harness.AlphaAt(12, 32));
        Assert.AreEqual(255, harness.AlphaAt(31, 59));
        Assert.AreEqual(0, harness.AlphaAt(32, 59));
        Assert.AreEqual(0, harness.AlphaAt(31, 60));
    }

    [TestMethod]
    public void TheMaskOfAGlyphClip_IsBuiltAtTheFirstDrawAndOverTheBoundsOfTheOutlines()
    {
        using var harness = new Harness();
        var executor = new ProbeExecutor();

        executor.RenderToSurface(GlyphClipPage(Run(10f, 60f, 24f, 0xA5A5u, 0x1234u)), harness.Context);

        Assert.IsTrue(executor.HasMaskAfterPush);
        Assert.AreEqual(0L, executor.MasksBuiltAfterPush, "Nothing was rasterized when the clip was pushed.");
        Assert.AreEqual(new RectClip(12, 32, 56, 60), executor.BoxAfterPush);
        Assert.AreEqual(executor.BoxAfterPush, executor.ResolvedMaskBounds);
        Assert.AreEqual(1L, harness.Context.Clips.MasksBuilt, "One mask was built, by the fill.");
        Assert.AreEqual(1, harness.Pool.OutstandingCount, "Only the page surface is still rented: the mask went back at PopClip.");
    }

    [TestMethod]
    public void AGlyphClipNestedInARectangle_IntersectsWithIt_AndAFillAfterPopIsUnclipped()
    {
        using var harness = new Harness();
        using var reference = new Harness();
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        PathId page = builder.AddPath(WholePage());
        PaintId paint = builder.AddPaint(new SolidPaint(s_white));
        builder.PushClip(builder.AddPath(Rectangle(0f, 0f, 30f, 100f)), FillRule.NonZero, antialias: true);
        builder.PushClipGlyphs(builder.AddGlyphRun(Run(10f, 60f, 24f, 0u, 0u)));
        builder.FillPath(page, paint);
        builder.PopClip();
        builder.PopClip();
        builder.FillPath(builder.AddPath(Rectangle(90f, 90f, 100f, 100f)), paint);

        new CommandExecutor().RenderToSurface(builder.Build(), harness.Context);

        // The boxes are x 12..32 and 36..56; the rectangle keeps x < 30 of the first one only.
        Assert.AreEqual((30 - 12) * 28, harness.CountPainted() - 100);
        Assert.AreEqual(255, harness.AlphaAt(29, 40));
        Assert.AreEqual(0, harness.AlphaAt(30, 40));
        Assert.AreEqual(0, harness.AlphaAt(40, 40));
        Assert.AreEqual(255, harness.AlphaAt(95, 95), "After both pops the fill is not clipped.");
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
}
