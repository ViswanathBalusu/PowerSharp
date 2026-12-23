// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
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
using PowerSharp.Rendering.Raster.Execution;
using PowerSharp.Rendering.Raster.Surfaces;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Execution;

/// <summary>
/// The no-throw guarantee of the rasterizer (T25.08.07, FR-RAS-381, FR-RAS-382): the guards of the drawing handlers, the pixel boxes
/// they compute in checked arithmetic, the diagnostics that replace exceptions, and a seeded run over lists with extreme values.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-381")]
[Requirement("FR-RAS-382")]
public sealed class NoThrowTests
{
    private const int SurfaceSize = 100;

    private static readonly Path s_square = new PathBuilder()
        .MoveTo(new Vector2(0f, 0f))
        .LineTo(new Vector2(10f, 0f))
        .LineTo(new Vector2(10f, 10f))
        .LineTo(new Vector2(0f, 10f))
        .Close()
        .ToPath();

    // A horizontal line has bounds without height: a fill of it covers no pixel, but a stroke of it does.
    private static readonly Path s_line = new PathBuilder()
        .MoveTo(new Vector2(10f, 20f))
        .LineTo(new Vector2(30f, 20f))
        .ToPath();

    private static readonly SolidPaint s_red = new(new ColorF(1f, 0f, 0f, 1f));

    private sealed class Harness : IDisposable
    {
        internal Harness(Matrix3x2? device = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), CancellationToken.None);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(SurfaceSize, SurfaceSize);
            Context = new RenderContext(Pool, Target, Budget, RasterLimits.Default, deviceTransform: device);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal IEnumerable<Diagnostic> Of(string code)
        {
            return Sink.Diagnostics.Where(d => d.Code.Value == code);
        }

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // The handlers of this executor do what a real handler does with the guards: they ask for the pixel box and compute the offsets of
    // its first and last byte in checked arithmetic. A box outside the surface fails the test.
    private sealed class ProbingExecutor : CommandExecutor
    {
        internal List<HandlerGuards.PixelBox> FillBoxes { get; } = [];

        internal List<HandlerGuards.PixelBox> StrokeBoxes { get; } = [];

        internal List<HandlerGuards.PixelBox> ImageBoxes { get; } = [];

        internal int Calls { get; private set; }

        internal int Hooks { get; private set; }

        internal Action<int>? OnFill { get; init; }

        internal Action? OnPopClip { get; init; }

        internal Action? OnPushLayer { get; init; }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            Assert.IsTrue(HandlerGuards.TryGetFillBox(context, command, out HandlerGuards.PixelBox box), "The executor calls a handler only when its guard allows.");
            CheckInside(context, box);
            FillBoxes.Add(box);
            Calls++;
            OnFill?.Invoke(Calls);
        }

        internal override void StrokePath(RenderContext context, StrokePathView command)
        {
            Assert.IsTrue(HandlerGuards.TryGetStrokeBox(context, command, out HandlerGuards.PixelBox box));
            CheckInside(context, box);
            StrokeBoxes.Add(box);
            Calls++;
        }

        internal override void DrawImage(RenderContext context, DrawImageView command)
        {
            Assert.IsTrue(HandlerGuards.TryGetImageBox(context, command, out HandlerGuards.PixelBox box));
            CheckInside(context, box);
            ImageBoxes.Add(box);
            Calls++;
        }

        internal override void PopClip(RenderContext context)
        {
            Hooks++;
            OnPopClip?.Invoke();
        }

        internal override void PushLayer(RenderContext context, PushLayerView command)
        {
            Hooks++;
            OnPushLayer?.Invoke();
        }

        private static void CheckInside(RenderContext context, HandlerGuards.PixelBox box)
        {
            Surface target = context.Target;
            Assert.IsGreaterThanOrEqualTo(0, box.Left);
            Assert.IsGreaterThanOrEqualTo(0, box.Top);
            Assert.IsLessThanOrEqualTo(target.Width, box.Right);
            Assert.IsLessThanOrEqualTo(target.Height, box.Bottom);
            Assert.IsGreaterThan(0, box.Width);
            Assert.IsGreaterThan(0, box.Height);

            // The offsets of the first and the last byte of the box, the way a handler computes them.
            long first = checked((box.Top * (long)target.StrideBytes) + (box.Left * (long)Surface.BytesPerPixel));
            long last = checked(((box.Bottom - 1) * (long)target.StrideBytes) + (box.Right * (long)Surface.BytesPerPixel));
            Assert.IsGreaterThanOrEqualTo(0L, first);
            Assert.IsLessThanOrEqualTo((long)target.Length, last);
        }
    }

    private static Matrix3x2 Translation(float x, float y)
    {
        return new Matrix3x2(1f, 0f, 0f, 1f, x, y);
    }

    private static void AssertAtRest(Harness harness)
    {
        Assert.IsNull(harness.Context.Page);
        Assert.IsTrue(harness.Context.State.IsAtBase);
        Assert.AreEqual(0, harness.Context.State.Depth);
    }

    private static Dictionary<string, string> ArgumentsOf(Diagnostic diagnostic)
    {
        return diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
    }

    // ------------------------------------------------------------------ guards: what reaches a handler

    [TestMethod]
    public void Fill_ReachesTheHandlerWithTheOutwardRoundedPixelBox()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);

        // The square (0, 0)-(10, 10) scaled by 2 and moved by (10.25, 20.5) covers x 10.25..30.25 and y 20.5..40.5.
        builder.PushTransform(Translation(10.25f, 20.5f));
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.PopTransform();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(new HandlerGuards.PixelBox(10, 20, 31, 41), executor.FillBoxes.Single());
        Assert.IsEmpty(harness.Sink.Diagnostics);
        AssertAtRest(harness);
    }

    [TestMethod]
    public void Fill_IsCutDownByTheClip()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        PathId clipPath = builder.AddPath(new PathBuilder()
            .MoveTo(new Vector2(4.5f, 4.5f))
            .LineTo(new Vector2(6.5f, 4.5f))
            .LineTo(new Vector2(6.5f, 20f))
            .LineTo(new Vector2(4.5f, 20f))
            .Close()
            .ToPath());
        builder.PushClip(clipPath);
        builder.FillPath(path, paint);
        builder.PopClip();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The clip is x 4.5..6.5, y 4.5..20; the square is 0..10: x 4.5..6.5 gives columns 4 to 7, y 4.5..10 gives rows 4 to 10.
        Assert.AreEqual(new HandlerGuards.PixelBox(4, 4, 7, 10), executor.FillBoxes.Single());
    }

    [TestMethod]
    public void Fill_OutsideTheClipOrWithoutArea_NeverReachesAHandlerAndReportsNothing()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(300f, 300f));
        PathId square = builder.AddPath(s_square);
        PathId line = builder.AddPath(s_line);
        PaintId paint = builder.AddPaint(s_red);
        builder.FillPath(line, paint);
        builder.PushTransform(Translation(150f, 150f));
        builder.FillPath(square, paint);
        builder.PopTransform();
        builder.PushTransform(Translation(-50f, 0f));
        builder.FillPath(square, paint);
        builder.PopTransform();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(0, executor.Calls);
        Assert.IsEmpty(harness.Sink.Diagnostics);
    }

    [TestMethod]
    public void Stroke_OfALineWithoutHeight_ReachesAHandlerWithTheWidthOfTheStroke()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId line = builder.AddPath(s_line);
        PaintId paint = builder.AddPaint(s_red);
        StrokeId wide = builder.AddStroke(new StrokeStyle(4f, miterLimit: 1f));
        StrokeId hairline = builder.AddStroke(StrokeStyle.Hairline);
        builder.StrokePath(line, wide, paint);
        builder.StrokePath(line, hairline, paint);
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The line is x 10..30 at y = 20. The pad is half the width times 1.5 (the larger of the miter limit, here 1, and 1.5), plus one pixel for the edge:
        // 4 / 2 * 1.5 + 1 = 4 for the wide stroke. A hairline is one device pixel wide with miter joins up to the default limit 10 (T25.02.02):
        // 1 / 2 * 10 + 1 = 6.
        Assert.HasCount(2, executor.StrokeBoxes);
        Assert.AreEqual(new HandlerGuards.PixelBox(6, 16, 34, 24), executor.StrokeBoxes[0]);
        Assert.AreEqual(new HandlerGuards.PixelBox(4, 14, 36, 26), executor.StrokeBoxes[1]);
    }

    [TestMethod]
    public void Image_ReachesTheHandlerWithTheBoxOfItsUnitSquare_AndFullyTransparentOnesDoNot()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("no-throw image"u8), ImageFormat.Png, new Size2I(8, 8)));
        var whole = new RectangleF(0f, 0f, 1f, 1f);

        // The unit square scaled by 20 and moved by (5.5, 5.5): x and y 5.5..25.5.
        builder.DrawImage(image, new Matrix3x2(20f, 0f, 0f, 20f, 5.5f, 5.5f), whole);
        builder.DrawImage(image, new Matrix3x2(20f, 0f, 0f, 20f, 5.5f, 5.5f), whole, opacity: 0f);
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(new HandlerGuards.PixelBox(5, 5, 26, 26), executor.ImageBoxes.Single());
        Assert.IsEmpty(harness.Sink.Diagnostics);
    }

    // ------------------------------------------------------------------ non-finite geometry

    [TestMethod]
    public void TransformThatOverflowsWhileComposed_SkipsEveryCommandUnderItWithPS2503Once()
    {
        // The device transform and the page transform are each finite (so the builder accepts the page), but their product is not.
        using var harness = new Harness(device: Matrix3x2.CreateScale(1e30f));
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        StrokeId stroke = builder.AddStroke(new StrokeStyle(1f));
        builder.PushTransform(Matrix3x2.CreateScale(1e30f));
        builder.FillPath(path, paint);
        builder.StrokePath(path, stroke, paint);
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.FillPath(path, paint);
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // Only the fill outside the scope is drawn: the device transform alone is finite, and a square scaled by 1e30 covers the surface.
        Assert.AreEqual(1, executor.Calls);
        Assert.AreEqual(new HandlerGuards.PixelBox(0, 0, SurfaceSize, SurfaceSize), executor.FillBoxes.Single());
        Diagnostic fill = harness.Of("PS2503").Single(static d => d.Arguments.Any(static p => p.Key == "opcode" && p.Value == "FillPath"));
        Assert.AreEqual(DiagnosticSeverity.Warning, fill.Severity);
        Assert.AreEqual("transform", ArgumentsOf(fill)["reason"]);
        Assert.AreEqual(0, fill.Location!.PageIndex);
        Assert.IsTrue(harness.Of("PS2503").Any(static d => ArgumentsOf(d)["opcode"] == "StrokePath"));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void PushClip_UnderATransformThatOverflows_ExcludesEverythingInsideAndReportsPS2503()
    {
        using var harness = new Harness(device: Matrix3x2.CreateScale(1e30f));
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        builder.PushTransform(Matrix3x2.CreateScale(1e30f));
        builder.PushClip(path);
        builder.FillPath(path, paint);
        builder.PopClip();
        builder.PopTransform();
        var executor = new ProbingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(0, executor.Calls);
        Assert.AreEqual(1, executor.Hooks, "The hook of the end of the clip still ran.");
        Assert.IsTrue(harness.Of("PS2503").Any(static d => ArgumentsOf(d)["opcode"] == "PushClip"));
        AssertAtRest(harness);
    }

    [TestMethod]
    public void Fill_OfAPathWithInfiniteBounds_IsSkippedWithPS2503()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PaintId paint = builder.AddPaint(s_red);

        // Every point is finite, but the width of the bounds (6e38) is not a float.
        var wide = new PathBuilder()
            .MoveTo(new Vector2(-3e38f, 0f))
            .LineTo(new Vector2(3e38f, 0f))
            .LineTo(new Vector2(3e38f, 10f))
            .Close()
            .ToPath();
        PathId path;
        try
        {
            path = builder.AddPath(wide);
            builder.FillPath(path, paint);
        }
        catch (ArgumentException)
        {
            // The builder refuses such a path; then no list with it exists and nothing needs to be skipped.
            return;
        }

        var executor = new ProbingExecutor();
        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(0, executor.Calls);
        Assert.AreEqual("bounds", ArgumentsOf(harness.Of("PS2503").Single())["reason"]);
    }

    // ------------------------------------------------------------------ the pixel box itself

    [TestMethod]
    public void TryGetBox_WithExtremeNumbers_ClampsToTheClipOrRefusesWithoutThrowing()
    {
        using var harness = new Harness();
        RenderContext context = harness.Context;
        var huge = new RectangleF(-1e38f, -1e38f, 2e38f, 2e38f);
        var small = new RectangleF(1f, 2f, 3f, 4f);

        // A rectangle that covers everything is cut down to the surface.
        Assert.IsTrue(HandlerGuards.TryGetBox(context, Opcode.FillPath, huge, Matrix3x2.Identity, 0.0, out HandlerGuards.PixelBox all));
        Assert.AreEqual(new HandlerGuards.PixelBox(0, 0, SurfaceSize, SurfaceSize), all);

        // Scaled by 1e30, the small rectangle lies far beyond the surface, and one around the origin covers it.
        Assert.IsFalse(HandlerGuards.TryGetBox(context, Opcode.FillPath, small, Matrix3x2.CreateScale(1e30f), 0.0, out _));
        Assert.IsTrue(HandlerGuards.TryGetBox(context, Opcode.FillPath, new RectangleF(-1f, -1f, 2f, 2f), Matrix3x2.CreateScale(1e30f), 0.0, out HandlerGuards.PixelBox around));
        Assert.AreEqual(new HandlerGuards.PixelBox(0, 0, SurfaceSize, SurfaceSize), around);
        Assert.IsFalse(HandlerGuards.TryGetBox(context, Opcode.FillPath, small, Translation(3e38f, 0f), 0.0, out _));

        // The pad is capped by the caller's arithmetic: an enormous pad still gives a box inside the surface.
        Assert.IsTrue(HandlerGuards.TryGetBox(context, Opcode.StrokePath, small, Matrix3x2.Identity, 1e300, out HandlerGuards.PixelBox padded));
        Assert.AreEqual(new HandlerGuards.PixelBox(0, 0, SurfaceSize, SurfaceSize), padded);
        Assert.IsEmpty(harness.Sink.Diagnostics);

        // A transform with a NaN entry and bounds with an infinite size are reported, not drawn.
        Assert.IsFalse(HandlerGuards.TryGetBox(context, Opcode.FillPath, small, new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f), 0.0, out _));
        Assert.IsFalse(HandlerGuards.TryGetBox(context, Opcode.FillPath, new RectangleF(0f, 0f, float.PositiveInfinity, 1f), Matrix3x2.Identity, 0.0, out _));
        Assert.HasCount(2, harness.Of("PS2503"));
    }

    [TestMethod]
    public void PixelBox_ArithmeticIsCheckedAndExactInSixtyFourBits()
    {
        var box = new HandlerGuards.PixelBox(0, 0, 65_536, 65_536);
        Assert.AreEqual(4_294_967_296L, box.Area);
        _ = Assert.ThrowsExactly<OverflowException>(() => _ = new HandlerGuards.PixelBox(int.MinValue, 0, int.MaxValue, 1).Width);
    }

    // ------------------------------------------------------------------ overflow inside a handler

    [TestMethod]
    public void OverflowInAHandler_BecomesPS2502_AndTheRenderGoesOn()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        for (int i = 0; i < 4; i++)
        {
            builder.FillPath(path, paint);
        }

        // The second fill computes a size that does not fit in an int.
        var executor = new ProbingExecutor
        {
            OnFill = static n =>
            {
                if (n == 2)
                {
                    int width = int.MaxValue;
                    int height = n + 1;
                    _ = checked(width * height);
                }
            },
        };

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(4, executor.Calls, "Every fill reached its handler; the overflow cost only the rest of the second one.");
        Diagnostic diagnostic = harness.Of("PS2502").Single();
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.IsFalse(diagnostic.Message.Contains('{', StringComparison.Ordinal), diagnostic.Message);
        Assert.AreEqual(DiagnosticCategory.Limits, diagnostic.Category);
        Dictionary<string, string> arguments = ArgumentsOf(diagnostic);
        Assert.AreEqual("FillPath", arguments["opcode"]);
        Assert.AreEqual("arithmetic overflow", arguments["reason"]);
        Assert.AreEqual("1", arguments["command"]);
        Assert.AreEqual(0, diagnostic.Location!.PageIndex);
        AssertAtRest(harness);
    }

    [TestMethod]
    public void OverflowInAScopeHook_KeepsTheScopesBalanced()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        builder.PushClip(path);
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(path, paint);
        builder.PopLayer();
        builder.PopClip();
        builder.FillPath(path, paint);
        var executor = new ProbingExecutor
        {
            OnPopClip = static () => _ = checked(int.MaxValue + Environment.ProcessorCount),
            OnPushLayer = static () => _ = checked(int.MinValue - Environment.ProcessorCount),
        };

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(2, executor.Calls);
        Assert.AreEqual(2, executor.Hooks);
        Assert.AreEqual(2, harness.Of("PS2502").Count());
        AssertAtRest(harness);
    }

    [TestMethod]
    public void OtherExceptionsOfAHandler_AreNotHidden()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.FillPath(builder.AddPath(s_square), builder.AddPaint(s_red));
        var executor = new ProbingExecutor { OnFill = static _ => throw new InvalidOperationException("a bug of the handler") };

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => executor.RenderToSurface(builder.Build(), harness.Context));

        Assert.IsEmpty(harness.Sink.Diagnostics);
        AssertAtRest(harness);
    }

    [TestMethod]
    public void CancellationAndSizeFailures_StillEscape()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var harness = new Harness();
        var cancelled = new RenderContext(harness.Pool, harness.Target, harness.Budget, RasterLimits.Default, cancellation: cts.Token);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        builder.FillPath(builder.AddPath(s_square), builder.AddPaint(s_red));
        DisplayList page = builder.Build();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => new ProbingExecutor().RenderToSurface(page, cancelled));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => harness.Pool.Rent(int.MaxValue, int.MaxValue));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => harness.Pool.Rent16(int.MaxValue, 1));
        (long stride, long length) = SurfacePool.ComputeLayout(int.MaxValue, int.MaxValue, 8);
        Assert.AreEqual(int.MaxValue * 8L / 64 * 64 + 64, stride);
        Assert.AreEqual(long.MaxValue, length, "The length saturates instead of wrapping.");
    }

    // ------------------------------------------------------------------ seeded lists with extreme values

    private const int Seeds = 200;

    private static readonly string[] s_allowedCodes = ["PS2502", "PS2503"];

    private static float Extreme(Random random)
    {
        float sign = random.Next(2) == 0 ? 1f : -1f;
        return random.Next(9) switch
        {
            0 => 0f,
            1 => sign * float.Epsilon,
            2 => sign * 1e-30f,
            3 => sign * 1e19f,
            4 => sign * 3e38f,
            5 => sign * float.MaxValue,
            6 => sign * random.NextSingle() * 150f,
            7 => sign * random.NextSingle() * 3f,
            _ => random.NextSingle() * 100f,
        };
    }

    private static Matrix3x2 RandomMatrix(Random random)
    {
        if (random.Next(3) == 0)
        {
            return new Matrix3x2(Extreme(random), Extreme(random), Extreme(random), Extreme(random), Extreme(random), Extreme(random));
        }

        // Mostly sane: a scale or a rotation with a small translation.
        float scale = random.Next(4) == 0 ? Math.Abs(Extreme(random)) : (random.NextSingle() * 3f) + 0.1f;
        float translate = random.Next(3) == 0 ? Extreme(random) : (random.NextSingle() * 120f) - 20f;
        return Matrix3x2.CreateScale(scale) * Matrix3x2.CreateRotation(random.NextSingle() * 6f) * Translation(translate, random.NextSingle() * 90f);
    }

    private static Path RandomPath(Random random)
    {
        var builder = new PathBuilder();
        builder.MoveTo(new Vector2(Extreme(random), Extreme(random)));
        int segments = random.Next(1, 5);
        for (int i = 0; i < segments; i++)
        {
            builder.LineTo(new Vector2(Extreme(random), Extreme(random)));
        }

        if (random.Next(2) == 0)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    private sealed class Generator(Random random, ImageResource image)
    {
        private readonly List<SubListId> _subLists = [];

        internal DisplayList Build()
        {
            var builder = new DisplayListBuilder(new SizeF(100f, 100f));
            int subLists = random.Next(3);
            for (int i = 0; i < subLists; i++)
            {
                DisplayListBuilder sub = builder.BeginSubList();
                Emit(sub, 1, random.Next(1, 5));
                _subLists.Add(sub.EndSubList());
            }

            Emit(builder, 0, random.Next(5, 20));
            return builder.Build();
        }

        // Records random commands; whatever the builder refuses is not part of the list (FR-DLS-010).
        private void Emit(DisplayListBuilder builder, int depth, int count)
        {
            for (int i = 0; i < count; i++)
            {
                try
                {
                    EmitOne(builder, depth);
                }
                catch (ArgumentException)
                {
                    // Rejected by the builder: a NaN, a product that overflows or a path that does not fit; the list stays as it was.
                }
            }
        }

        private void EmitOne(DisplayListBuilder builder, int depth)
        {
            int kind = random.Next(depth >= 3 ? 7 : 11);
            switch (kind)
            {
                case 0:
                case 1:
                    builder.FillPath(builder.AddPath(RandomPath(random)), builder.AddPaint(new SolidPaint(new ColorF(0.2f, 0.4f, 0.6f, 1f))));
                    break;
                case 2:
                case 3:
                    builder.StrokePath(
                        builder.AddPath(RandomPath(random)),
                        builder.AddStroke(new StrokeStyle(Math.Abs(Extreme(random)), StrokeCap.Square, StrokeJoin.Miter, miterLimit: 1f + Math.Abs(Extreme(random)) % 50f)),
                        builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 1f))));
                    break;
                case 4:
                    builder.DrawImage(builder.AddImage(image), RandomMatrix(random), new RectangleF(0f, 0f, 1f, 1f), opacity: random.NextSingle());
                    break;
                case 5 when _subLists.Count > 0:
                    builder.DrawList(_subLists[random.Next(_subLists.Count)], random.Next(2) == 0 ? null : RandomMatrix(random));
                    break;
                case 6:
                    builder.PushTransform(RandomMatrix(random));
                    builder.PopTransform();
                    break;
                case 7:
                    {
                        BuilderScope scope = builder.Transform(RandomMatrix(random));
                        using (scope)
                        {
                            Emit(builder, depth + 1, random.Next(1, 5));
                        }

                        break;
                    }

                case 8:
                    {
                        BuilderScope scope = builder.Clip(builder.AddPath(RandomPath(random)));
                        using (scope)
                        {
                            Emit(builder, depth + 1, random.Next(1, 5));
                        }

                        break;
                    }

                case 9:
                    {
                        BuilderScope scope = builder.Layer(new LayerParams(random.NextSingle(), isolated: random.Next(2) == 0));
                        using (scope)
                        {
                            Emit(builder, depth + 1, random.Next(1, 5));
                        }

                        break;
                    }

                default:
                    {
                        BuilderScope scope = builder.Element("slide[1]/shape[1]");
                        using (scope)
                        {
                            Emit(builder, depth + 1, random.Next(1, 4));
                        }

                        break;
                    }
            }
        }
    }

    [TestMethod]
    public void SeededListsWithExtremeValues_RenderWithoutExceptions()
    {
        var image = ImageResource.CreateRaster(BlobId.Compute("seeded image"u8), ImageFormat.Png, new Size2I(4, 4));
        int handled = 0;
        int skipped = 0;
        int lists = 0;
        for (int seed = 0; seed < Seeds; seed++)
        {
            DisplayList page = new Generator(new Random(seed), image).Build();
            using var harness = new Harness();
            var executor = new ProbingExecutor();

            executor.RenderToSurface(page, harness.Context);

            AssertAtRest(harness);
            foreach (Diagnostic diagnostic in harness.Sink.Diagnostics)
            {
                CollectionAssert.Contains(s_allowedCodes, diagnostic.Code.Value, $"Seed {seed}: {diagnostic.Code.Value} is not a diagnostic of the guards.");
            }

            Assert.AreEqual(1, harness.Pool.OutstandingCount, $"Seed {seed}: only the page surface of the harness is rented.");
            handled += executor.Calls;
            skipped += harness.Sink.Diagnostics.Count;
            lists++;
        }

        Assert.AreEqual(Seeds, lists);
        Assert.IsGreaterThan(100, handled, "The generator reaches the handlers often enough to mean something.");
        Assert.IsGreaterThan(10, skipped, "The generator reaches the guards with values that must be refused.");
    }

    [TestMethod]
    public void SeededLists_ThroughTheBaseExecutor_AlsoRender()
    {
        var image = ImageResource.CreateRaster(BlobId.Compute("seeded image"u8), ImageFormat.Png, new Size2I(4, 4));
        for (int seed = 1_000; seed < 1_000 + Seeds; seed++)
        {
            DisplayList page = new Generator(new Random(seed), image).Build();
            using var harness = new Harness(Matrix3x2.CreateScale(0.5f));

            new CommandExecutor().RenderToSurface(page, harness.Context);

            AssertAtRest(harness);
        }
    }
}
