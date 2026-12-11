// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Backends;

// FR-DLS-077: every fallback that the rewriter applies is reported as info PS0302 (capability, page index, command index, island pixel
// size) and counted by powersharp.render.fallbacks on Meter("PowerSharp"), tagged with the capability and the backend.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-077")]
[DoNotParallelize] // Resource: the process-wide Meter named "PowerSharp"; the listener sees the fallbacks of every test, and the tests count them exactly.
public sealed class FallbackReportingTests
{
    // Every defined capability flag.
    private const BackendCapabilities All = (BackendCapabilities)0x1FFF;

    private static readonly SizeF s_page = new(200f, 100f);

    private static readonly Paint s_red = new SolidPaint(new ColorF(1f, 0f, 0f, 1f));

    private static readonly Paint s_blue = new SolidPaint(new ColorF(0f, 0f, 1f, 1f));

    // ------------------------------------------------------------------ helpers

    private static BackendCapabilities Lacking(BackendCapabilities capability)
    {
        return All & ~capability;
    }

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static void FillRect(DisplayListBuilder builder, float x, float y, float width, float height, Paint? paint = null)
    {
        builder.FillPath(builder.AddPath(Rect(x, y, width, height)), builder.AddPaint(paint ?? s_red));
    }

    private static DisplayListBuilder NewBuilder(int pageIndex = 3)
    {
        return new DisplayListBuilder(s_page, new PageInfo(PageKind.Slide, pageIndex, "Slide"));
    }

    private static GlyphRun Run(PointF origin, int count = 2)
    {
        float[] advances = new float[count];
        var clusters = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            advances[i] = 6f;
            clusters[i] = new GlyphCluster(i, 1);
        }

        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            10f,
            new uint[count],
            GlyphPositions.FromAdvances(advances),
            origin,
            GlyphOrientation.Horizontal,
            0,
            null,
            new string('x', count),
            clusters,
            new VerticalGlyphForm[count]);
    }

    private static RectGradientPaint Gradient()
    {
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        return new RectGradientPaint(new RectangleF(0.5f, 0.5f, 0f, 0f), new RectangleF(0f, 0f, 1f, 1f), stops);
    }

    private static (PlannerOptions Options, CollectingDiagnosticsSink Sink) NewOptions(string backend, DiagnosticSeverity minimum = DiagnosticSeverity.Info)
    {
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink, MinimumSeverity = minimum }).CreateReporter();
        return (new PlannerOptions { Diagnostics = reporter, BackendName = backend }, sink);
    }

    private static DisplayList Rewrite(DisplayList page, BackendCapabilities capabilities, PlannerOptions options)
    {
        return FallbackRewriter.Rewrite(FallbackPlanner.Plan(page, capabilities), options);
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(argument => argument.Key == name).Value;
    }

    // The PS0302 diagnostics of a sink as "capability@command" in report order.
    private static string[] Reported(CollectingDiagnosticsSink sink)
    {
        return sink.Diagnostics
            .Where(diagnostic => diagnostic.Code.Value == "PS0302")
            .Select(diagnostic => Argument(diagnostic, "capability") + "@" + Argument(diagnostic, "command"))
            .ToArray();
    }

    private static void AssertReported(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Reported(sink));
    }

    private static IslandImageResource IslandAt(DisplayList list, int index)
    {
        DrawImageView view = list.Commands[index].AsDrawImage(list.Payloads);
        object image = list.Resources.Images[view.Image];
        Assert.IsInstanceOfType<IslandImageResource>(image);
        return (IslandImageResource)image;
    }

    // ------------------------------------------------------------------ the diagnostic

    [TestMethod]
    public void AnIslandReportsPS0302WithCapabilityPageCommandAndPixelSize()
    {
        DisplayListBuilder builder = NewBuilder(pageIndex: 3);
        FillRect(builder, 0f, 0f, 200f, 100f, s_blue);
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 0f, 0f, 72f, 36f);
        builder.PopLayer();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("pdf");

        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes), options);

        Assert.HasCount(1, sink.Diagnostics);
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("PS0302", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual(3, diagnostic.Location?.PageIndex);
        Assert.AreEqual("BlendModes", Argument(diagnostic, "capability"));
        Assert.AreEqual("BackdropIsland", Argument(diagnostic, "rule"));
        Assert.AreEqual("3", Argument(diagnostic, "page"));
        Assert.AreEqual("1", Argument(diagnostic, "command"));
        Assert.AreEqual("-", Argument(diagnostic, "subList"));

        // 72 x 36 points are 1 x 0.5 inch: 300 x 150 pixels at 300 DPI.
        Assert.AreEqual("300", Argument(diagnostic, "pixelWidth"));
        Assert.AreEqual("150", Argument(diagnostic, "pixelHeight"));
        Assert.AreEqual("pdf", Argument(diagnostic, "backend"));
        Assert.AreEqual(new Size2I(300, 150), IslandAt(rewritten, 1).PixelSize);
    }

    [TestMethod]
    public void AnIslandForSeveralMissingCapabilitiesReportsEachOfThem()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, effects: EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 0f, 10f, 0f))));
        FillRect(builder, 10f, 10f, 40f, 20f);
        builder.PopLayer();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("pdf");

        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes | BackendCapabilities.Effects), options);

        AssertReported(sink, "BlendModes@0", "Effects@0");
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.BlendModes | BackendCapabilities.Effects, island.Capabilities);
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            Assert.AreEqual(island.PixelSize.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), Argument(diagnostic, "pixelWidth"));
            Assert.AreEqual(island.PixelSize.Height.ToString(System.Globalization.CultureInfo.InvariantCulture), Argument(diagnostic, "pixelHeight"));
        }
    }

    [TestMethod]
    public void EveryFallbackIsReportedOnItsOwn()
    {
        DisplayListBuilder builder = NewBuilder();
        for (int i = 0; i < 3; i++)
        {
            builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
            FillRect(builder, 10f + (i * 20f), 10f, 10f, 10f);
            builder.PopLayer();
        }

        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("pdf");

        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes), options);

        // The three layers have the same capability and size, and are three reports, not one.
        AssertReported(sink, "BlendModes@0", "BlendModes@3", "BlendModes@6");
    }

    [TestMethod]
    public void FallbacksThatAreNotIslandsReportAZeroPixelSize()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginTag(builder.AddTag(new object()));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(10f, 40f))), builder.AddPaint(s_red));
        builder.EndTag();
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(new object()));
        builder.PushClipGlyphs(builder.AddGlyphRun(Run(new PointF(0f, 60f), 1)));
        FillRect(builder, 0f, 50f, 20f, 20f);
        builder.PopClip();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("svg");

        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.StructureTags | BackendCapabilities.Links | BackendCapabilities.TextAsGlyphs), options);

        // The tag opens at 0, the run is at 1, the tag ends at 2, the link is at 3 and the glyph clip opens at 4.
        AssertReported(sink, "StructureTags@0", "TextAsGlyphs@1", "Links@3", "TextAsGlyphs@4");
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            Assert.AreEqual("0", Argument(diagnostic, "pixelWidth"));
            Assert.AreEqual("0", Argument(diagnostic, "pixelHeight"));
            Assert.AreEqual("svg", Argument(diagnostic, "backend"));
        }

        Assert.AreEqual("Ignore", Argument(sink.Diagnostics[0], "rule"));
        Assert.AreEqual("GlyphOutlines", Argument(sink.Diagnostics[1], "rule"));
    }

    [TestMethod]
    public void AnExpandedPatternReportsPatternPaint()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder tile = builder.BeginSubList();
        FillRect(tile, 0f, 0f, 5f, 5f, s_blue);
        SubListId id = tile.EndSubList();
        PaintId pattern = builder.AddPaint(PatternPaint.FromSubList(id, new RectangleF(0f, 0f, 10f, 10f), null));
        FillRect(builder, 0f, 0f, 20f, 20f);
        builder.FillPath(builder.AddPath(Rect(5f, 5f, 30f, 30f)), pattern);
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("xps");

        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.PatternPaint), options);

        AssertReported(sink, "PatternPaint@1");
        Assert.AreEqual("TileExpansion", Argument(sink.Diagnostics[0], "rule"));
        Assert.AreEqual("0", Argument(sink.Diagnostics[0], "pixelWidth"));
    }

    [TestMethod]
    public void AGradientFillThatStaysApartFromItsStrokeReportsTheIslandOfTheFill()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 10f, 10f);
        PaintId gradient = builder.AddPaint(Gradient());
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(10f, 40f))), gradient, builder.AddStroke(new StrokeStyle(0.5f)), builder.AddPaint(s_blue));
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("xps");

        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.RectGradients), options);

        AssertReported(sink, "RectGradients@1");
        int image = Enumerable.Range(0, rewritten.CommandCount).Single(i => rewritten.Commands[i].Opcode == Opcode.DrawImage);
        Size2I size = IslandAt(rewritten, image).PixelSize;
        Assert.IsGreaterThan(0, size.Width);
        Assert.AreEqual(size.Width.ToString(System.Globalization.CultureInfo.InvariantCulture), Argument(sink.Diagnostics[0], "pixelWidth"));
        Assert.AreEqual(size.Height.ToString(System.Globalization.CultureInfo.InvariantCulture), Argument(sink.Diagnostics[0], "pixelHeight"));
    }

    [TestMethod]
    public void AnIslandCoversTheConstructsInsideItButNotTheLinksItLeavesOut()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(10f, 40f))), builder.AddPaint(s_red));
        builder.Link(builder.AddPath(Rect(10f, 30f, 20f, 20f)), builder.AddLink(new object()));
        builder.PopLayer();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("pdf");

        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes | BackendCapabilities.TextAsGlyphs | BackendCapabilities.Links), options);

        // The island rasterizes the glyph run, which is not applied on its own; the link is left out.
        AssertReported(sink, "BlendModes@0", "Links@2");
    }

    [TestMethod]
    public void AFallbackInASubListNamesTheSubList()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.DrawGlyphRun(sub.AddGlyphRun(Run(new PointF(0f, 10f))), sub.AddPaint(s_red));
        SubListId id = sub.EndSubList();
        builder.DrawList(id);
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("svg");

        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.TextAsGlyphs), options);

        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("TextAsGlyphs", Argument(sink.Diagnostics[0], "capability"));
        Assert.AreEqual("0", Argument(sink.Diagnostics[0], "subList"));
        Assert.AreEqual("0", Argument(sink.Diagnostics[0], "command"));
        Assert.AreEqual(3, sink.Diagnostics[0].Location?.PageIndex);
    }

    [TestMethod]
    public void ANeededCapabilityThatIsPresentReportsNothing()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        DisplayList page = builder.Build();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("raster");
        using var capture = new FallbackCapture("raster");

        DisplayList rewritten = Rewrite(page, All, options);

        Assert.AreSame(page, rewritten);
        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(0L, capture.Total);
    }

    [TestMethod]
    public void ADiagnosticBelowTheMinimumSeverityIsNotDeliveredButTheFallbackIsCounted()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("quiet", DiagnosticSeverity.Warning);
        using var capture = new FallbackCapture("quiet");

        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes), options);

        Assert.AreEqual(0, sink.Count);
        Assert.AreEqual(1L, capture.Total);
    }

    [TestMethod]
    public void AnAbortingReporterStopsTheRewriteAtTheFirstFallback()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        var sink = new CollectingDiagnosticsSink();
        DiagnosticsReporter reporter = (DiagnosticsOptions.Default with { Sink = sink, AbortAt = DiagnosticSeverity.Info }).CreateReporter();
        var options = new PlannerOptions { Diagnostics = reporter, BackendName = "abort" };

        _ = Assert.ThrowsExactly<DiagnosticAbortedException>(() => Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes), options));
    }

    // ------------------------------------------------------------------ the counter

    [TestMethod]
    public void TheCounterIsPublishedOnTheSharedMeterWithItsUnit()
    {
        Assert.AreEqual("powersharp.render.fallbacks", FallbackReporting.FallbacksInstrumentName);
        Assert.AreEqual("powersharp.render.fallback.capability", FallbackReporting.CapabilityTagName);
        Assert.AreEqual("powersharp.render.fallback.backend", FallbackReporting.BackendTagName);
        var published = new List<Instrument>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, _) =>
        {
            if (instrument.Meter.Name == "PowerSharp")
            {
                published.Add(instrument);
            }
        };
        listener.Start();

        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        _ = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes), new PlannerOptions { BackendName = "published" });
        listener.RecordObservableInstruments();

        Instrument? counter = published.FirstOrDefault(instrument => instrument.Name == "powersharp.render.fallbacks");
        Assert.IsNotNull(counter);
        Assert.IsInstanceOfType<Counter<long>>(counter);
        Assert.AreEqual("{fallback}", counter.Unit);
    }

    [TestMethod]
    public void TheCounterCountsEveryFallbackByCapabilityAndBackend()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, effects: EffectStack.Create(new OuterShadowEffect(new ColorF(0f, 0f, 0f, 0.5f), 0f, 10f, 0f))));
        FillRect(builder, 10f, 10f, 40f, 20f);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, BlendMode.Screen));
        FillRect(builder, 100f, 10f, 40f, 20f);
        builder.PopLayer();
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(new object()));
        DisplayList page = builder.Build();
        BackendCapabilities capabilities = Lacking(BackendCapabilities.BlendModes | BackendCapabilities.Effects | BackendCapabilities.Links);
        using var counted = new FallbackCapture("pdf");
        using var other = new FallbackCapture("svg");

        // No diagnostics reporter is set: the counter does not depend on one.
        _ = Rewrite(page, capabilities, new PlannerOptions { BackendName = "pdf" });

        Assert.AreEqual(4L, counted.Total);
        Assert.AreEqual(2L, counted.Count("BlendModes"));
        Assert.AreEqual(1L, counted.Count("Effects"));
        Assert.AreEqual(1L, counted.Count("Links"));
        Assert.AreEqual(0L, other.Total);
    }

    [TestMethod]
    public void BackendRunnerTagsTheCounterWithTheTypeNameOfTheBackend()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        DisplayList page = builder.Build();
        var backend = new RecordingBackend(Lacking(BackendCapabilities.BlendModes));
        using var named = new FallbackCapture(nameof(RecordingBackend));
        using var explicitName = new FallbackCapture("custom");

        BackendRunner.Render(backend, [page], null, default);
        BackendRunner.Render(backend, [page], new PlannerOptions { BackendName = "custom" }, default);

        Assert.AreEqual(1L, named.Count("BlendModes"));
        Assert.AreEqual(1L, explicitName.Count("BlendModes"));
    }

    [TestMethod]
    public void AnUnnamedBackendIsTaggedUnknown()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        using var capture = new FallbackCapture("unknown");

        _ = FallbackRewriter.Rewrite(FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.BlendModes)));

        Assert.AreEqual(1L, capture.Count("BlendModes"));
    }

    // ------------------------------------------------------------------ sweep gradients and composite operators (FR-DLS-079)

    private static SweepGradientPaint Sweep()
    {
        var stops = GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
        return new SweepGradientPaint(new PointF(0.5f, 0.5f), 0f, MathF.PI, stops);
    }

    [TestMethod]
    public void ASweepGradientFillReportsSweepGradientsWithItsIslandSize()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 10f, 10f);
        FillRect(builder, 0f, 0f, 72f, 36f, Sweep());
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("xps");
        using var counted = new FallbackCapture("xps");

        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.SweepGradients), options);

        AssertReported(sink, "SweepGradients@1");
        Diagnostic diagnostic = sink.Diagnostics[0];
        Assert.AreEqual("FillIsland", Argument(diagnostic, "rule"));
        Assert.AreEqual("300", Argument(diagnostic, "pixelWidth"));
        Assert.AreEqual("150", Argument(diagnostic, "pixelHeight"));
        Assert.AreEqual(new Size2I(300, 150), IslandAt(rewritten, 1).PixelSize);
        Assert.AreEqual(1L, counted.Total);
        Assert.AreEqual(1L, counted.Count("SweepGradients"));
    }

    [TestMethod]
    public void AnOperatorInAnIsolatedGroupReportsCompositeOperatorsOnceForTheGroupIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Normal, isolated: true));
        FillRect(builder, 0f, 0f, 72f, 36f);
        builder.PushLayer(new LayerParams(1f, composite: CompositeOperator.SourceIn));
        FillRect(builder, 0f, 0f, 36f, 36f, s_blue);
        builder.PopLayer();
        builder.PushLayer(new LayerParams(1f, composite: CompositeOperator.Xor));
        FillRect(builder, 36f, 0f, 36f, 36f, s_blue);
        builder.PopLayer();
        builder.PopLayer();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("pdf");
        using var counted = new FallbackCapture("pdf");

        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.CompositeOperators), options);

        // The group is the island; the operators inside it are covered by it and are not reported on their own.
        AssertReported(sink, "CompositeOperators@0");
        Assert.AreEqual("LayerIsland", Argument(sink.Diagnostics[0], "rule"));
        Assert.AreEqual("300", Argument(sink.Diagnostics[0], "pixelWidth"));
        Assert.AreEqual("150", Argument(sink.Diagnostics[0], "pixelHeight"));
        Assert.AreEqual(IslandBackground.Transparent, IslandAt(rewritten, 0).Request.Background);
        Assert.AreEqual(1L, counted.Count("CompositeOperators"));
    }

    [TestMethod]
    public void AnOperatorWithoutAnIsolatedGroupReportsTheBackdropIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 200f, 100f, s_blue);
        builder.PushLayer(new LayerParams(1f, composite: CompositeOperator.DestinationOut));
        FillRect(builder, 0f, 0f, 72f, 36f);
        builder.PopLayer();
        (PlannerOptions options, CollectingDiagnosticsSink sink) = NewOptions("pdf");

        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.CompositeOperators), options);

        AssertReported(sink, "CompositeOperators@1");
        Assert.AreEqual("BackdropIsland", Argument(sink.Diagnostics[0], "rule"));
        Assert.AreEqual(IslandBackground.Backdrop, IslandAt(rewritten, 1).Request.Background);
    }

    // Counts the measurements of the fallback counter whose backend tag has a given value.
    private sealed class FallbackCapture : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly Dictionary<string, long> _counts = [];
        private readonly string _backend;

        public FallbackCapture(string backend)
        {
            _backend = backend;
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == "PowerSharp" && instrument.Name == "powersharp.render.fallbacks")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            {
                string? capability = null;
                string? backendTag = null;
                foreach (KeyValuePair<string, object?> tag in tags)
                {
                    if (tag.Key == "powersharp.render.fallback.capability")
                    {
                        capability = tag.Value as string;
                    }
                    else if (tag.Key == "powersharp.render.fallback.backend")
                    {
                        backendTag = tag.Value as string;
                    }
                }

                if (backendTag == _backend && capability is not null)
                {
                    lock (_counts)
                    {
                        _counts[capability] = _counts.GetValueOrDefault(capability) + value;
                    }
                }
            });
            _listener.Start();
        }

        public long Total
        {
            get
            {
                lock (_counts)
                {
                    return _counts.Values.Sum();
                }
            }
        }

        public long Count(string capability)
        {
            lock (_counts)
            {
                return _counts.GetValueOrDefault(capability);
            }
        }

        public void Dispose()
        {
            _listener.Dispose();
        }
    }
}
