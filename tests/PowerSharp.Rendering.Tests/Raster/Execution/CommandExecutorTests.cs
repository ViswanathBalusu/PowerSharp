// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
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
/// The command executor (T25.08.03, FR-RAS-002, FR-RAS-003, FR-RAS-006): transform composition, commands that draw nothing, <c>DrawList</c>
/// inheriting the transform and the clip, the sub-list depth limit and cancellation between commands.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-002")]
[Requirement("FR-RAS-003")]
[Requirement("FR-RAS-006")]
public sealed class CommandExecutorTests
{
    private const int SurfaceSize = 100;

    private static readonly MethodInfo s_addLink = typeof(DisplayListBuilder).GetMethod(
        "AddLink",
        BindingFlags.Instance | BindingFlags.NonPublic,
        [typeof(object)])!;

    // The square (0, 0)-(10, 10) in its own space.
    private static readonly Path s_square = new PathBuilder()
        .MoveTo(new Vector2(0f, 0f))
        .LineTo(new Vector2(10f, 0f))
        .LineTo(new Vector2(10f, 10f))
        .LineTo(new Vector2(0f, 10f))
        .Close()
        .ToPath();

    private static readonly SolidPaint s_red = new(new ColorF(1f, 0f, 0f, 1f));

    private static readonly string[] s_clipCallOrder =
        ["PushClip", "FillPath", "FillPath", "PushClip", "FillPath", "PopClip", "FillPath", "FillPath", "PopClip", "FillPath"];

    private static readonly string[] s_layerCallOrder = ["PushLayer", "PushLayer", "FillPath", "PopLayer", "FillPath", "PopLayer", "FillPath"];

    private static readonly int[] s_layerDepths = [1, 2, 2, 2, 1, 1, 0];

    private static readonly int[] s_chainDepths = [1, 2, 1, 2];

    private static readonly int[] s_chainSubLists = [3, 2, 3, 2];

    private sealed class Harness : IDisposable
    {
        internal Harness(RasterLimits? limits = null, Matrix3x2? device = null, CancellationToken callerToken = default, CancellationToken budgetToken = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Budget = new ResourceBudget(ResourceLimits.Server, new DiagnosticsReporter(Sink), budgetToken);
            Pool = new SurfacePool(Budget);
            Target = Pool.Rent(SurfaceSize, SurfaceSize);
            Context = new RenderContext(Pool, Target, Budget, limits ?? RasterLimits.Default, deviceTransform: device, cancellation: callerToken);
        }

        internal CollectingDiagnosticsSink Sink { get; }

        internal ResourceBudget Budget { get; }

        internal SurfacePool Pool { get; }

        internal Surface Target { get; }

        internal RenderContext Context { get; }

        internal IEnumerable<Diagnostic> Ps2502 => Sink.Diagnostics.Where(static d => d.Code.Value == "PS2502");

        public void Dispose()
        {
            Pool.Dispose();
            Budget.Dispose();
        }
    }

    // One handler call with the state that the handler saw.
    private sealed record Call(
        string Name,
        Matrix3x2 Transform,
        RectangleF Clip,
        int SubListDepth,
        int SubListIndex,
        int CommandIndex,
        int LayerDepth,
        float? LayerOpacity,
        string? ElementRef);

    private sealed class RecordingExecutor : CommandExecutor
    {
        internal List<Call> Calls { get; } = [];

        internal Action<int>? OnFill { get; init; }

        internal int Fills { get; private set; }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            Record(context, nameof(FillPath));
            Fills++;
            OnFill?.Invoke(Fills);
        }

        internal override void StrokePath(RenderContext context, StrokePathView command)
        {
            Record(context, nameof(StrokePath));
        }

        internal override void DrawImage(RenderContext context, DrawImageView command)
        {
            Record(context, nameof(DrawImage));
        }

        internal override void DrawGlyphRun(RenderContext context, DrawGlyphRunView command)
        {
            Record(context, nameof(DrawGlyphRun));
        }

        internal override void PushClip(RenderContext context, PushClipView command)
        {
            Record(context, nameof(PushClip));
        }

        internal override void PushClipGlyphs(RenderContext context, PushClipGlyphsView command)
        {
            Record(context, nameof(PushClipGlyphs));
        }

        internal override void PopClip(RenderContext context)
        {
            Record(context, nameof(PopClip));
        }

        internal override void PushLayer(RenderContext context, PushLayerView command)
        {
            Record(context, nameof(PushLayer));
        }

        internal override void PopLayer(RenderContext context)
        {
            Record(context, nameof(PopLayer));
        }

        private void Record(RenderContext context, string name)
        {
            RasterState state = context.State;
            Calls.Add(new Call(
                name,
                state.Transform,
                state.ClipBounds,
                state.SubListDepth,
                context.SubListIndex,
                context.CommandIndex,
                state.LayerDepth,
                state.Layer?.Opacity,
                state.ElementRef));
        }
    }

    private static Matrix3x2 Translation(float x, float y)
    {
        return new Matrix3x2(1f, 0f, 0f, 1f, x, y);
    }

    private static void AssertAtRest(RenderContext context, Surface target)
    {
        Assert.IsNull(context.Page, "The context keeps no display list after the page.");
        Assert.IsTrue(context.State.IsAtBase, "The state is back at the start of the page.");
        Assert.AreEqual(0, context.State.Depth);
        Assert.AreSame(target, context.State.Target);
    }

    // ------------------------------------------------------------------ transforms

    [TestMethod]
    public void PushTransform_PreMultipliesInTheRowVectorConvention()
    {
        // Device transform: translate by (1, 1). Page: scale 2, then translate (5, 0) inside it.
        using var harness = new Harness(device: Translation(1f, 1f));
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PushTransform(Translation(5f, 0f));
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.FillPath(path, paint);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // p' = p x T(5, 0) x S(2) x T(1, 1): x' = (x + 5) * 2 + 1, y' = y * 2 + 1. Written out: [2 0; 0 2; 11 1].
        Assert.HasCount(3, executor.Calls);
        Assert.AreEqual(new Matrix3x2(2f, 0f, 0f, 2f, 11f, 1f), executor.Calls[0].Transform);
        Assert.AreEqual(new Vector2(13f, 3f), Vector2.Transform(new Vector2(1f, 1f), executor.Calls[0].Transform));

        // After PopTransform: S(2) x T(1, 1) = [2 0; 0 2; 1 1]; after the second: T(1, 1).
        Assert.AreEqual(new Matrix3x2(2f, 0f, 0f, 2f, 1f, 1f), executor.Calls[1].Transform);
        Assert.AreEqual(Translation(1f, 1f), executor.Calls[2].Transform);
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void PushTransform_OrderMatters_RotationThenTranslation()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);

        // Outer: translate (10, 0); inner: a quarter turn (x, y) -> (-y, x) as a row-vector matrix [0 1; -1 0; 0 0].
        builder.PushTransform(Translation(10f, 0f));
        builder.PushTransform(new Matrix3x2(0f, 1f, -1f, 0f, 0f, 0f));
        builder.FillPath(path, paint);
        builder.PopTransform();
        builder.PopTransform();
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // The point (1, 0) turns to (0, 1) first and then moves to (10, 1).
        Assert.AreEqual(new Matrix3x2(0f, 1f, -1f, 0f, 10f, 0f), executor.Calls[0].Transform);
        Assert.AreEqual(new Vector2(10f, 1f), Vector2.Transform(new Vector2(1f, 0f), executor.Calls[0].Transform));
    }

    // ------------------------------------------------------------------ commands that draw nothing

    [TestMethod]
    public void TagArtifactLinkAndElementCommands_LeaveTheSurfaceUntouchedAndCallNoHandler()
    {
        using var harness = new Harness();
        harness.Target.Fill(10, 20, 30, 40);
        byte[] before = harness.Target.Bytes.ToArray();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId region = builder.AddPath(s_square);
        TagId tag = builder.AddTag(new StructureTag(StructureRole.P));
        var link = (LinkId)s_addLink.Invoke(builder, [new object()])!;
        using (builder.Tag(tag))
        using (builder.Artifact(ArtifactKind.Pagination))
        using (builder.Element("slide[1]/shape[2]"))
        {
            builder.Link(region, link);
        }

        DisplayList page = builder.Build();
        CollectionAssert.AreEqual(
            new[] { Opcode.BeginTag, Opcode.BeginArtifact, Opcode.BeginElement, Opcode.Link, Opcode.EndElement, Opcode.EndArtifact, Opcode.EndTag },
            page.Commands.ToArray().Select(static c => c.Opcode).ToArray());

        var recording = new RecordingExecutor();
        recording.RenderToSurface(page, harness.Context);
        new CommandExecutor().RenderToSurface(page, harness.Context);

        Assert.IsEmpty(recording.Calls);
        CollectionAssert.AreEqual(before, harness.Target.Bytes.ToArray());
        Assert.IsEmpty(harness.Sink.Diagnostics);
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void BeginElement_NamesTheElementOfTheCommandsInside()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        using (builder.Element("slide[1]/shape[1]"))
        {
            builder.FillPath(path, paint);
            using (builder.Element("slide[1]/shape[1]/run[1]"))
            {
                builder.FillPath(path, paint);
            }

            builder.FillPath(path, paint);
        }

        builder.FillPath(path, paint);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        CollectionAssert.AreEqual(
            new string?[] { "slide[1]/shape[1]", "slide[1]/shape[1]/run[1]", "slide[1]/shape[1]", null },
            executor.Calls.Select(static c => c.ElementRef).ToArray());
    }

    // ------------------------------------------------------------------ clips, layers and DrawList

    [TestMethod]
    public void DrawList_InsideATranslatedClip_InheritsTheTransformAndTheClip()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId square = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);

        DisplayListBuilder sub = builder.BeginSubList();
        PathId subSquare = sub.AddPath(s_square);
        PaintId subPaint = sub.AddPaint(s_red);
        sub.FillPath(subSquare, subPaint);
        sub.PushClip(subSquare);
        sub.FillPath(subSquare, subPaint);
        sub.PopClip();
        sub.FillPath(subSquare, subPaint);
        SubListId subId = sub.EndSubList();

        builder.PushTransform(Translation(10f, 20f));
        builder.PushClip(square);
        builder.FillPath(square, paint);
        builder.DrawList(subId, Translation(1f, 2f));
        builder.FillPath(square, paint);
        builder.PopClip();
        builder.PopTransform();
        builder.FillPath(square, paint);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        string[] names = executor.Calls.Select(static c => c.Name).ToArray();
        CollectionAssert.AreEqual(
            s_clipCallOrder,
            names);

        // The page clip is the square moved by (10, 20): (10, 20)-(20, 30).
        var pageClip = new RectangleF(10f, 20f, 10f, 10f);
        Call beforeList = executor.Calls[1];
        Assert.AreEqual(Translation(10f, 20f), beforeList.Transform);
        Assert.AreEqual(pageClip, beforeList.Clip);
        Assert.AreEqual(0, beforeList.SubListDepth);
        Assert.AreEqual(-1, beforeList.SubListIndex);

        // Inside the sub-list: T(1, 2) x T(10, 20) = T(11, 22), the clip of the page, depth 1.
        Call inside = executor.Calls[2];
        Assert.AreEqual(Translation(11f, 22f), inside.Transform);
        Assert.AreEqual(pageClip, inside.Clip);
        Assert.AreEqual(1, inside.SubListDepth);
        Assert.AreEqual(subId.Index, inside.SubListIndex);
        Assert.AreEqual(0, inside.CommandIndex);

        // A clip of the sub-list intersects the inherited one: (11, 22)-(21, 32) with (10, 20)-(20, 30) is (11, 22)-(20, 30).
        Assert.AreEqual(RectangleF.FromEdges(11f, 22f, 20f, 30f), executor.Calls[4].Clip);

        // PopClip restores the inherited clip exactly, and the end of the sub-list restores the page transform.
        Assert.AreEqual(pageClip, executor.Calls[6].Clip);
        Assert.AreEqual(Translation(11f, 22f), executor.Calls[6].Transform);
        Assert.AreEqual(Translation(10f, 20f), executor.Calls[7].Transform);
        Assert.AreEqual(pageClip, executor.Calls[7].Clip);
        Assert.AreEqual(0, executor.Calls[7].SubListDepth);

        // Outside every clip, the clip is the whole surface.
        Assert.AreEqual(new RectangleF(0f, 0f, SurfaceSize, SurfaceSize), executor.Calls[9].Clip);
        Assert.AreEqual(Matrix3x2.Identity, executor.Calls[9].Transform);
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void PushClip_OutsideTheSurface_LeavesAnEmptyClip()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(300f, 300f));
        PathId square = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        builder.PushTransform(Translation(200f, 200f));
        builder.PushClip(square);
        builder.FillPath(square, paint);
        builder.PopClip();
        builder.PopTransform();
        var executor = new RecordingExecutor();

        // The page is 300 pt square, so the builder keeps the fill; the 100-pixel surface ends before the clip at (200, 200) starts.
        executor.RenderToSurface(builder.Build(), harness.Context);

        // The clip hook sees the empty clip; the fill inside it never reaches its handler, because its guard finds no pixel to change (T25.08.07).
        Call clip = executor.Calls.Single(static c => c.Name == "PushClip");
        Assert.IsTrue(clip.Clip.IsEmpty);
        Assert.AreEqual(0, executor.Fills);
    }

    [TestMethod]
    public void PushLayer_HooksSeeTheLayerScopeAndTheParentSurface()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        builder.PushLayer(new LayerParams(0.5f));
        builder.PushLayer(new LayerParams(0.25f, isolated: true));
        builder.FillPath(path, paint);
        builder.PopLayer();
        builder.FillPath(path, paint);
        builder.PopLayer();
        builder.FillPath(path, paint);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        CollectionAssert.AreEqual(
            s_layerCallOrder,
            executor.Calls.Select(static c => c.Name).ToArray());
        CollectionAssert.AreEqual(
            s_layerDepths,
            executor.Calls.Select(static c => c.LayerDepth).ToArray());
        CollectionAssert.AreEqual(
            new float?[] { 0.5f, 0.25f, 0.25f, 0.25f, 0.5f, 0.5f, null },
            executor.Calls.Select(static c => c.LayerOpacity).ToArray());
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void PopLayer_RestoresTheTargetThatAHookRedirected()
    {
        using var harness = new Harness();
        using Surface layer = harness.Pool.Rent(10, 10);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        builder.PushLayer(new LayerParams(0.5f));
        builder.FillPath(path, paint);
        builder.PopLayer();
        builder.FillPath(path, paint);
        var executor = new RedirectingExecutor(layer);

        executor.RenderToSurface(builder.Build(), harness.Context);

        CollectionAssert.AreEqual(new[] { layer, harness.Target }, executor.Targets);
        Assert.AreSame(harness.Target, executor.ParentAtPop);
        AssertAtRest(harness.Context, harness.Target);
    }

    private sealed class RedirectingExecutor(Surface layer) : CommandExecutor
    {
        internal List<Surface> Targets { get; } = [];

        internal Surface? ParentAtPop { get; private set; }

        internal override void PushLayer(RenderContext context, PushLayerView command)
        {
            context.State.Target = layer;
        }

        internal override void PopLayer(RenderContext context)
        {
            ParentAtPop = context.State.LayerParent;
        }

        internal override void FillPath(RenderContext context, FillPathView command)
        {
            Targets.Add(context.State.Target);
        }
    }

    // ------------------------------------------------------------------ depth limit

    // A chain of sub-lists: sub-list k fills and then draws sub-list k - 1; sub-list 0 only fills. Returns the outermost one.
    private static SubListId Chain(DisplayListBuilder builder, int length)
    {
        SubListId? previous = null;
        for (int k = 0; k < length; k++)
        {
            DisplayListBuilder sub = builder.BeginSubList();
            sub.FillPath(sub.AddPath(s_square), sub.AddPaint(s_red));
            if (previous is { } inner)
            {
                sub.DrawList(inner, Translation(1f, 0f));
            }

            previous = sub.EndSubList();
        }

        return previous!.Value;
    }

    [TestMethod]
    public void DrawList_PastTheDepthLimit_IsSkippedWithPS2502Once()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 2 });
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        SubListId outer = Chain(builder, 4);
        builder.DrawList(outer);
        builder.DrawList(outer);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        // Sub-lists 3 (depth 1) and 2 (depth 2) fill; sub-list 1 would be depth 3 and is skipped with what it draws, each time.
        Assert.AreEqual(4, executor.Fills);
        CollectionAssert.AreEqual(s_chainDepths, executor.Calls.Select(static c => c.SubListDepth).ToArray());
        CollectionAssert.AreEqual(s_chainSubLists, executor.Calls.Select(static c => c.SubListIndex).ToArray());

        // The inner transform is T(1, 0) once: the skipped DrawList pushed nothing.
        Assert.AreEqual(Translation(1f, 0f), executor.Calls[1].Transform);

        Diagnostic diagnostic = harness.Ps2502.Single();
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual(DiagnosticCategory.Limits, diagnostic.Category);
        var arguments = diagnostic.Arguments.ToDictionary(static p => p.Key, static p => p.Value);
        Assert.AreEqual("MaxRasterLayerDepth", arguments["limit"]);
        Assert.AreEqual("2", arguments["configured"]);
        Assert.AreEqual("3", arguments["observed"]);
        Assert.AreEqual("1", arguments["subList"]);
        Assert.AreEqual(0, diagnostic.Location!.PageIndex);
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void DrawList_WithALimitOf0_SkipsEverySubList()
    {
        using var harness = new Harness(RasterLimits.Default with { MaxRasterLayerDepth = 0 });
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        SubListId outer = Chain(builder, 1);
        builder.DrawList(outer);
        builder.FillPath(path, paint);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(1, executor.Fills);
        Assert.AreEqual(-1, executor.Calls[0].SubListIndex);
        Assert.AreEqual(1, harness.Ps2502.Count());
    }

    [TestMethod]
    public void DrawList_WithinTheDefaultLimit_DrawsTheDeepestChainTheBuilderAllows()
    {
        using var harness = new Harness();
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        SubListId outer = Chain(builder, 32);
        builder.DrawList(outer);
        var executor = new RecordingExecutor();

        executor.RenderToSurface(builder.Build(), harness.Context);

        Assert.AreEqual(32, executor.Fills);
        Assert.AreEqual(32, executor.Calls[^1].SubListDepth);

        // 31 DrawLists of T(1, 0) nested inside each other.
        Assert.AreEqual(Translation(31f, 0f), executor.Calls[^1].Transform);
        Assert.IsEmpty(harness.Ps2502);
    }

    // ------------------------------------------------------------------ cancellation and cleanup

    private static DisplayList FivePaths()
    {
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        PathId path = builder.AddPath(s_square);
        PaintId paint = builder.AddPaint(s_red);
        using (builder.Transform(Translation(1f, 1f)))
        using (builder.Clip(path))
        {
            for (int i = 0; i < 5; i++)
            {
                builder.FillPath(path, paint);
            }
        }

        return builder.Build();
    }

    [TestMethod]
    public void CallerTokenCancelledDuringTheThirdCommand_StopsBeforeTheFourth()
    {
        using var cts = new CancellationTokenSource();
        using var harness = new Harness(callerToken: cts.Token);
        var executor = new RecordingExecutor { OnFill = n => { if (n == 3) { cts.Cancel(); } } };

        OperationCanceledException exception = Assert.ThrowsExactly<OperationCanceledException>(
            () => executor.RenderToSurface(FivePaths(), harness.Context));

        Assert.AreEqual(cts.Token, exception.CancellationToken);
        Assert.AreEqual(3, executor.Fills);
        Assert.AreEqual("PushClip", executor.Calls[0].Name);
        Assert.AreEqual(4, executor.Calls.Count, "PushClip and three fills; no PopClip, because the render stopped inside the clip.");
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void BudgetTokenCancelledDuringTheThirdCommand_StopsBeforeTheFourth()
    {
        using var cts = new CancellationTokenSource();
        using var harness = new Harness(budgetToken: cts.Token);
        var executor = new RecordingExecutor { OnFill = n => { if (n == 3) { cts.Cancel(); } } };

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => executor.RenderToSurface(FivePaths(), harness.Context));

        Assert.AreEqual(3, executor.Fills);
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void TokenCancelledBeforeTheRender_DrawsNothing()
    {
        using var harness = new Harness(callerToken: new CancellationToken(canceled: true));
        var executor = new RecordingExecutor();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => executor.RenderToSurface(FivePaths(), harness.Context));

        Assert.IsEmpty(executor.Calls);
        AssertAtRest(harness.Context, harness.Target);
    }

    [TestMethod]
    public void HandlerThatThrows_LeavesTheContextAtRestAndReusable()
    {
        using var harness = new Harness(device: Matrix3x2.CreateScale(2f));
        var failing = new RecordingExecutor { OnFill = static _ => throw new InvalidOperationException("handler failed") };

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(
            () => failing.RenderToSurface(FivePaths(), harness.Context));

        Assert.AreEqual("handler failed", exception.Message);
        AssertAtRest(harness.Context, harness.Target);
        Assert.AreEqual(Matrix3x2.CreateScale(2f), harness.Context.State.Transform);

        var executor = new RecordingExecutor();
        executor.RenderToSurface(FivePaths(), harness.Context);
        Assert.AreEqual(5, executor.Fills);
        Assert.AreEqual(new Matrix3x2(2f, 0f, 0f, 2f, 2f, 2f), executor.Calls[1].Transform);
    }

    [TestMethod]
    public void RenderToSurface_ChecksItsArguments()
    {
        using var harness = new Harness();
        var executor = new CommandExecutor();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => executor.RenderToSurface(null!, harness.Context));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => executor.RenderToSurface(FivePaths(), null!));
    }

    [TestMethod]
    public void RenderContext_RefusesANonFiniteDeviceTransformAndAReturnedSurface()
    {
        using var harness = new Harness();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(
            () => new RenderContext(harness.Pool, harness.Target, harness.Budget, RasterLimits.Default, deviceTransform: Matrix3x2.CreateScale(float.NaN)));

        Surface returned = harness.Pool.Rent(1, 1);
        returned.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(
            () => new RenderContext(harness.Pool, returned, harness.Budget, RasterLimits.Default));
    }

    [TestMethod]
    public void RenderContext_DefaultsToTheReporterOfTheBudgetAndCarriesItsSettings()
    {
        using var harness = new Harness();
        var context = new RenderContext(
            harness.Pool,
            harness.Target,
            harness.Budget,
            RasterLimits.Default,
            antialias: false,
            interpolationOverride: PowerSharp.Graphics.Images.ImageInterpolation.Nearest);

        Assert.AreSame(harness.Budget.Diagnostics, context.Diagnostics);
        Assert.IsFalse(context.Antialias);
        Assert.AreEqual(PowerSharp.Graphics.Images.ImageInterpolation.Nearest, context.InterpolationOverride);
        Assert.AreSame(harness.Target, context.State.Target);
        Assert.AreEqual(new RectangleF(0f, 0f, SurfaceSize, SurfaceSize), context.State.ClipBounds);
        Assert.IsTrue(harness.Context.Antialias);
        Assert.IsNull(harness.Context.InterpolationOverride);
    }
}
