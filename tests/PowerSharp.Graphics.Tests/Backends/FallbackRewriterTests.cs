// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Backends;

// FR-DLS-073 and FR-DLS-070: the rewriter applies the fallbacks of spec 03 section 5.2 to hand-built lists. Lists without islands are
// compared with debug-text snapshots (.dl.txt); lists with islands, which the PSDL text cannot hold, with a test-local description.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-070")]
[Requirement("FR-DLS-073")]
public sealed class FallbackRewriterTests
{
    // Every defined capability flag.
    private const BackendCapabilities All = (BackendCapabilities)0x1FFF;

    private static readonly SizeF s_page = new(200f, 100f);

    private static readonly Paint s_red = new SolidPaint(new ColorF(1f, 0f, 0f, 1f));

    private static readonly Paint s_blue = new SolidPaint(new ColorF(0f, 0f, 1f, 1f));

    private static readonly ColorF s_shadow = new(0f, 0f, 0f, 0.5f);

    // ------------------------------------------------------------------ helpers

    private static BackendCapabilities Lacking(BackendCapabilities capability)
    {
        return All & ~capability;
    }

    private static DisplayListBuilder NewBuilder()
    {
        return new DisplayListBuilder(s_page);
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

    private static GradientStops Stops()
    {
        return GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);
    }

    private static RectGradientPaint Gradient()
    {
        return new RectGradientPaint(new RectangleF(0.5f, 0.5f, 0f, 0f), new RectangleF(0f, 0f, 1f, 1f), Stops());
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

    private static DisplayList Rewrite(DisplayList page, BackendCapabilities capabilities, PlannerOptions? options = null)
    {
        return FallbackRewriter.Rewrite(FallbackPlanner.Plan(page, capabilities), options);
    }

    private static Opcode[] Opcodes(ReadOnlySpan<Command> commands)
    {
        var opcodes = new Opcode[commands.Length];
        for (int i = 0; i < commands.Length; i++)
        {
            opcodes[i] = commands[i].Opcode;
        }

        return opcodes;
    }

    private static void AssertOpcodes(DisplayList list, params Opcode[] expected)
    {
        CollectionAssert.AreEqual(expected, Opcodes(list.Commands), string.Join(", ", Opcodes(list.Commands)));
    }

    private static IslandImageResource IslandAt(DisplayList list, int index)
    {
        DrawImageView view = list.Commands[index].AsDrawImage(list.Payloads);
        object image = list.Resources.Images[view.Image];
        Assert.IsInstanceOfType<IslandImageResource>(image);
        return (IslandImageResource)image;
    }

    // The bounds of a rectangle snapped outward to the pixel grid of a resolution anchored at the page origin, in double arithmetic.
    private static RectangleF Snapped(double x, double y, double width, double height, double dpi = 300.0)
    {
        double left = Math.Floor(x * dpi / 72.0) * 72.0 / dpi;
        double top = Math.Floor(y * dpi / 72.0) * 72.0 / dpi;
        double right = Math.Ceiling((x + width) * dpi / 72.0) * 72.0 / dpi;
        double bottom = Math.Ceiling((y + height) * dpi / 72.0) * 72.0 / dpi;
        return new RectangleF((float)left, (float)top, (float)(right - left), (float)(bottom - top));
    }

    private static void AssertRect(RectangleF expected, RectangleF actual, float delta = 1e-3f)
    {
        Assert.AreEqual(expected.X, actual.X, delta, "X of " + actual);
        Assert.AreEqual(expected.Y, actual.Y, delta, "Y of " + actual);
        Assert.AreEqual(expected.Width, actual.Width, delta, "Width of " + actual);
        Assert.AreEqual(expected.Height, actual.Height, delta, "Height of " + actual);
    }

    // The island image covers its bounds: the unit square goes through the image matrix and then the transform around the command.
    private static void AssertDrawnAtBounds(DisplayList list, int index, Matrix3x2 around)
    {
        DrawImageView view = list.Commands[index].AsDrawImage(list.Payloads);
        IslandImageResource island = IslandAt(list, index);
        Matrix3x2 toPage = view.Transform * around;
        var topLeft = Vector2.Transform(Vector2.Zero, toPage);
        var bottomRight = Vector2.Transform(Vector2.One, toPage);
        AssertRect(island.Bounds, new RectangleF(topLeft.X, topLeft.Y, bottomRight.X - topLeft.X, bottomRight.Y - topLeft.Y));
        Assert.AreEqual(new RectangleF(0f, 0f, 1f, 1f), view.SourceRect);
        Assert.AreEqual(1f, view.Opacity);
    }

    private static string Number(double value)
    {
        return value.ToString("0.####", CultureInfo.InvariantCulture);
    }

    // A description of a rewritten page for lists with islands: one line per command, with the request of every island image.
    private static string Describe(DisplayList list)
    {
        var text = new StringBuilder();
        text.Append("page ").Append(Number(list.PageSize.Width)).Append(' ').Append(Number(list.PageSize.Height))
            .Append(", sub-lists ").Append(list.Resources.SubListCount.ToString(CultureInfo.InvariantCulture)).Append('\n');
        ReadOnlySpan<Command> commands = list.Commands;
        for (int i = 0; i < commands.Length; i++)
        {
            text.Append(i.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(commands[i].Opcode.ToString());
            if (commands[i].Opcode == Opcode.DrawImage && list.Resources.Images[commands[i].AsDrawImage(list.Payloads).Image] is IslandImageResource island)
            {
                IslandRequest request = island.Request;
                RectangleF bounds = island.Bounds;
                text.Append(" island ").Append(island.Capabilities.ToString())
                    .Append(" background ").Append(request.Background.ToString())
                    .Append(" commands ").Append(request.FirstCommand.ToString(CultureInfo.InvariantCulture))
                    .Append('+').Append(request.CommandCount.ToString(CultureInfo.InvariantCulture))
                    .Append(ReferenceEquals(request.Page, list) ? " (self)" : string.Empty)
                    .Append(" [").Append(string.Join(" ", Opcodes(request.Commands))).Append(']')
                    .Append(" bounds ").Append(Number(bounds.X)).Append(' ').Append(Number(bounds.Y))
                    .Append(' ').Append(Number(bounds.Width)).Append(' ').Append(Number(bounds.Height))
                    .Append(" dpi ").Append(Number(island.Dpi))
                    .Append(" pixels ").Append(island.PixelSize.Width.ToString(CultureInfo.InvariantCulture))
                    .Append('x').Append(island.PixelSize.Height.ToString(CultureInfo.InvariantCulture));
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static void MatchIslands(DisplayList list, [CallerMemberName] string test = "", [CallerFilePath] string file = "")
    {
        Snapshot.Match(Describe(list), null, ".txt", file, test);
    }

    private static void MatchText(DisplayList list, [CallerMemberName] string test = "", [CallerFilePath] string file = "")
    {
        DisplayListSnapshot.AssertMatches(list, Snapshot.GetGoldenPath(file, test, null, DisplayListSnapshot.Extension));
    }

    private static (DiagnosticsReporter Reporter, CollectingDiagnosticsSink Sink) NewReporter()
    {
        var sink = new CollectingDiagnosticsSink();
        return ((DiagnosticsOptions.Default with { Sink = sink }).CreateReporter(), sink);
    }

    // A pattern whose tile sub-list fills its tile rectangle.
    private static PaintId Pattern(DisplayListBuilder builder, RectangleF tile, Matrix3x2? transform = null)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        FillRect(sub, tile.X, tile.Y, tile.Width / 2f, tile.Height / 2f, s_blue);
        SubListId id = sub.EndSubList();
        return builder.AddPaint(PatternPaint.FromSubList(id, tile, transform));
    }

    // ------------------------------------------------------------------ the plan

    [TestMethod]
    public void Rewrite_AnEmptyPlanReturnsTheSameListInstance()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        DisplayList page = builder.Build();

        Assert.AreSame(page, Rewrite(page, All));
        Assert.AreSame(page, FallbackRewriter.Rewrite(FallbackPlanner.Plan(page, All)));
    }

    [TestMethod]
    public void Rewrite_ANullPlanIsRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => FallbackRewriter.Rewrite(null!));
    }

    [TestMethod]
    public void Rewrite_PlainContentIsCopiedWithThePageDescription()
    {
        var builder = new DisplayListBuilder(s_page, new PageInfo(PageKind.Slide, 3, "Slide 4"), new ColorF(1f, 1f, 1f, 1f));
        builder.PushTransform(Matrix3x2.CreateTranslation(5f, 5f));
        builder.PushClip(builder.AddPath(Rect(0f, 0f, 50f, 50f)));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.StrokePath(builder.AddPath(Rect(1f, 1f, 3f, 3f)), builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(s_blue));
        builder.PopClip();
        builder.PopTransform();
        builder.BeginTag(builder.AddTag(new object()));
        builder.EndTag();
        DisplayList page = builder.Build();

        // Only the tag is missing; everything else reaches the backend as it was.
        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.StructureTags));

        Assert.AreNotSame(page, rewritten);
        Assert.AreEqual(page.PageSize, rewritten.PageSize);
        Assert.AreEqual(page.Info, rewritten.Info);
        Assert.AreEqual(page.Background, rewritten.Background);
        AssertOpcodes(rewritten, Opcode.PushTransform, Opcode.PushClip, Opcode.FillPath, Opcode.StrokePath, Opcode.PopClip, Opcode.PopTransform);
        MatchText(rewritten);
    }

    // ------------------------------------------------------------------ layer islands

    [TestMethod]
    public void Rewrite_ABlendModeLayerBecomesAnIslandWithItsBackdrop()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 200f, 100f, s_blue);
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10.1f, 20.3f, 50f, 50f);
        builder.PopLayer();
        FillRect(builder, 150f, 10f, 10f, 10f);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes));

        AssertOpcodes(rewritten, Opcode.FillPath, Opcode.DrawImage, Opcode.FillPath);
        IslandImageResource island = IslandAt(rewritten, 1);
        Assert.AreEqual(BackendCapabilities.BlendModes, island.Capabilities);
        Assert.AreSame(page, island.Request.Page);
        Assert.IsNull(island.Request.SubListId);
        Assert.AreEqual(1, island.Request.FirstCommand);
        Assert.AreEqual(3, island.Request.CommandCount);
        Assert.AreEqual(IslandBackground.Backdrop, island.Request.Background);
        Assert.AreEqual(300f, island.Dpi);
        Assert.AreEqual(300f, island.RequestedDpi);
        AssertRect(Snapped(10.1, 20.3, 50.0, 50.0), island.Bounds);

        // 10.1 pt to 60.1 pt is device 42.08 to 250.42 at 300 DPI: pixels 42 to 251.
        Assert.AreEqual(new Size2I(209, 209), island.PixelSize);
        AssertDrawnAtBounds(rewritten, 1, Matrix3x2.Identity);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_ALayerWithEffectsBecomesAnIslandWithoutBackdrop()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new OuterShadowEffect(s_shadow, 0f, 10f, 0f))));
        FillRect(builder, 20f, 20f, 30f, 30f);
        builder.PopLayer();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.Effects));

        AssertOpcodes(rewritten, Opcode.DrawImage);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.Effects, island.Capabilities);
        Assert.AreEqual(IslandBackground.Transparent, island.Request.Background);
        Assert.AreEqual(0, island.Request.FirstCommand);
        Assert.AreEqual(3, island.Request.CommandCount);

        // The shadow at distance 10 and angle 0 lies to the right, so the island covers at least 20 to 60 by 20 to 50; its exact
        // bounds are those of IslandBounds (FR-DLS-071), which adds the margin of the effect.
        Assert.IsTrue(island.Bounds.Contains(Snapped(20.0, 20.0, 40.0, 30.0)), island.Bounds.ToString());
        Assert.AreEqual(IslandBounds.ForCommand(page, 0, false, null, ResourceLimits.Server.MaxRasterIslandPixels).Bounds, island.Bounds);
        AssertDrawnAtBounds(rewritten, 0, Matrix3x2.Identity);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_ASoftMaskLayerBecomesAnIslandAndItsMaskIsNotCopied()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder mask = builder.BeginSubList();
        FillRect(mask, 0f, 0f, 100f, 100f);
        SubListId maskId = mask.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(maskId)));
        FillRect(builder, 10f, 10f, 40f, 40f);
        builder.PopLayer();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.SoftMasks));

        AssertOpcodes(rewritten, Opcode.DrawImage);
        Assert.AreEqual(0, rewritten.Resources.SubListCount);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.SoftMasks, island.Capabilities);
        Assert.AreEqual(IslandBackground.Transparent, island.Request.Background);
        AssertRect(Snapped(10.0, 10.0, 40.0, 40.0), island.Bounds);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_AnIsolatedGroupWithABlendInsideBecomesOneIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Normal, isolated: true));
        FillRect(builder, 10f, 10f, 30f, 30f, s_blue);
        builder.PushLayer(new LayerParams(1f, BlendMode.Screen));
        FillRect(builder, 20f, 20f, 30f, 30f);
        builder.PopLayer();
        builder.PopLayer();
        DisplayList page = builder.Build();

        // A backend that blends but cannot isolate: the whole group is one island, which starts from transparency.
        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.Isolation));

        AssertOpcodes(rewritten, Opcode.DrawImage);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.Isolation, island.Capabilities);
        Assert.AreEqual(IslandBackground.Transparent, island.Request.Background);
        Assert.AreEqual(6, island.Request.CommandCount);
        AssertRect(Snapped(10.0, 10.0, 40.0, 40.0), island.Bounds);
    }

    [TestMethod]
    public void Rewrite_AnIslandUnderATransformIsDrawnThroughTheInverseOfThatTransform()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushTransform(Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(10f, 5f));
        builder.PushLayer(new LayerParams(0.5f, BlendMode.Multiply));
        FillRect(builder, 5f, 5f, 10f, 10f);
        builder.PopLayer();
        builder.PopTransform();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes));

        AssertOpcodes(rewritten, Opcode.PushTransform, Opcode.DrawImage, Opcode.PopTransform);

        // The fill covers 5 to 15 in its space, so 20 to 40 by 15 to 35 on the page.
        IslandImageResource island = IslandAt(rewritten, 1);
        AssertRect(Snapped(20.0, 15.0, 20.0, 20.0), island.Bounds);
        AssertDrawnAtBounds(rewritten, 1, Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(10f, 5f));
    }

    [TestMethod]
    public void Rewrite_StructureInsideAnIslandIsKeptAroundTheImage()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        builder.BeginElement("shape-1");
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(new object()));
        builder.PushClip(builder.AddPath(Rect(0f, 0f, 50f, 50f)));
        FillRect(builder, 10f, 10f, 20f, 20f);
        FillRect(builder, 15f, 15f, 20f, 20f, s_blue);
        builder.PopClip();
        builder.EndElement();
        builder.PopLayer();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes));

        // The element and the link survive; the clip and the layer are inside the island image, which is drawn once.
        AssertOpcodes(rewritten, Opcode.BeginElement, Opcode.Link, Opcode.DrawImage, Opcode.EndElement);
        Assert.AreEqual("shape-1", rewritten.Commands[0].AsBeginElement(rewritten.Payloads).ElementRef);
        Assert.AreEqual(9, IslandAt(rewritten, 2).Request.CommandCount);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_AnIslandDropsTheLinksAndTagsInsideItWhenTheyAreMissingToo()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        builder.BeginTag(builder.AddTag(new object()));
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(new object()));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.EndTag();
        builder.PopLayer();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, BackendCapabilities.None);

        AssertOpcodes(rewritten, Opcode.DrawImage);
        Assert.AreEqual(BackendCapabilities.BlendModes, IslandAt(rewritten, 0).Capabilities);
    }

    [TestMethod]
    public void Rewrite_AnIslandLoweredToThePixelLimitReportsPS0301()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 0f, 0f, 72f, 72f);
        builder.PopLayer();
        DisplayList page = builder.Build();
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = NewReporter();
        var options = new PlannerOptions { Limits = ResourceLimits.Server with { MaxRasterIslandPixels = 10_000 }, Diagnostics = reporter };

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes), options);

        // One inch at 300 DPI is 90,000 pixels; 10,000 pixels allow 100 DPI at most.
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(300f, island.RequestedDpi);
        Assert.IsLessThanOrEqualTo(100f, island.Dpi);
        Assert.IsLessThanOrEqualTo(10_000L, (long)island.PixelSize.Width * island.PixelSize.Height);
        // The reduction is PS0301; the island itself is the one fallback that the rewrite applied (PS0302, FR-DLS-077).
        Assert.AreEqual(2, sink.Count);
        Assert.AreEqual("PS0301", sink.Diagnostics[0].Code.ToString());
        Assert.AreEqual("PS0302", sink.Diagnostics[1].Code.ToString());
    }

    [TestMethod]
    public void Rewrite_TheIslandResolutionOfTheOptionsIsUsed()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 0f, 0f, 72f, 36f);
        builder.PopLayer();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes), new PlannerOptions { IslandDpi = 150f });

        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(150f, island.Dpi);
        Assert.AreEqual(new Size2I(150, 75), island.PixelSize);
    }

    [TestMethod]
    public void Rewrite_AnEmptyLayerOutsideThePageDrawsNothing()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 500f, 500f, 10f, 10f);
        builder.PopLayer();
        FillRect(builder, 1f, 1f, 2f, 2f);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes));

        AssertOpcodes(rewritten, Opcode.FillPath);
        Assert.AreEqual(0, rewritten.Resources.ImageCount);
    }

    // ------------------------------------------------------------------ sub-lists

    [TestMethod]
    public void Rewrite_ADrawListOfASubListThatNeedsAnIslandBecomesAnIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new GlowEffect(s_shadow, 4f))));
        FillRect(sub, 0f, 0f, 10f, 10f);
        sub.PopLayer();
        SubListId id = sub.EndSubList();
        builder.DrawList(id, Matrix3x2.CreateTranslation(50f, 20f));
        FillRect(builder, 1f, 1f, 2f, 2f);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.Effects));

        AssertOpcodes(rewritten, Opcode.DrawImage, Opcode.FillPath);
        Assert.AreEqual(0, rewritten.Resources.SubListCount);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.Effects, island.Capabilities);
        Assert.AreEqual(0, island.Request.FirstCommand);
        Assert.AreEqual(1, island.Request.CommandCount);

        // A glow of radius 4 reaches 4 around 50 to 60 by 20 to 30.
        AssertRect(Snapped(46.0, 16.0, 18.0, 18.0), island.Bounds);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_ASubListIsRewrittenInPlaceWhenItNeedsNoIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.DrawGlyphRun(sub.AddGlyphRun(Run(new PointF(0f, 10f))), sub.AddPaint(s_red));
        sub.BeginTag(sub.AddTag(new object()));
        FillRect(sub, 0f, 0f, 4f, 4f);
        sub.EndTag();
        SubListId id = sub.EndSubList();
        builder.DrawList(id, Matrix3x2.CreateTranslation(20f, 20f));
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.TextAsGlyphs | BackendCapabilities.StructureTags));

        AssertOpcodes(rewritten, Opcode.DrawList);
        Assert.AreEqual(1, rewritten.Resources.SubListCount);
        SubList copy = rewritten.Resources.SubLists[new SubListId(0)];
        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.FillPath }, Opcodes(copy.Commands));
        MatchText(rewritten);
    }

    // ------------------------------------------------------------------ gradient fills

    [TestMethod]
    public void Rewrite_AGradientFillBecomesAnIslandAndTheStrokeStaysVector()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId shape = builder.AddPath(Rect(10f, 10f, 40f, 20f));
        builder.FillPath(shape, builder.AddPaint(Gradient()));
        builder.StrokePath(shape, builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(s_blue));
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.RectGradients));

        AssertOpcodes(rewritten, Opcode.DrawImage, Opcode.StrokePath);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.RectGradients, island.Capabilities);
        Assert.AreEqual(0, island.Request.FirstCommand);
        Assert.AreEqual(1, island.Request.CommandCount);
        Assert.AreEqual(Opcode.FillPath, island.Request.Commands[0].Opcode);
        Assert.AreEqual(IslandBackground.Transparent, island.Request.Background);
        AssertRect(Snapped(10.0, 10.0, 40.0, 20.0), island.Bounds);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_AShapeGradientStrokeBecomesAnIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId boundary = builder.AddPath(Rect(0f, 0f, 1f, 1f));
        PaintId gradient = builder.AddPaint(new ShapeGradientPaint(boundary, new RectangleF(0.5f, 0.5f, 0f, 0f), Stops()));
        FillRect(builder, 10f, 10f, 40f, 20f, s_blue);
        builder.StrokePath(builder.AddPath(Rect(10f, 10f, 40f, 20f)), builder.AddStroke(new StrokeStyle(2f)), gradient);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.ShapeGradients));

        AssertOpcodes(rewritten, Opcode.FillPath, Opcode.DrawImage);
        IslandImageResource island = IslandAt(rewritten, 1);
        Assert.AreEqual(BackendCapabilities.ShapeGradients, island.Capabilities);
        Assert.AreEqual(1, island.Request.FirstCommand);

        // The stroke of width 2 reaches at least one point outside the rectangle; the island has the bounds that the list records for
        // the stroke, which allow for miter joins.
        Assert.IsTrue(island.Bounds.Contains(Snapped(9.0, 9.0, 42.0, 22.0)), island.Bounds.ToString());
        Assert.AreEqual(IslandBounds.ForCommand(page, 1, false, null, ResourceLimits.Server.MaxRasterIslandPixels).Bounds, island.Bounds);
    }

    [TestMethod]
    public void Rewrite_AGlyphRunFilledWithAGradientKeepsItsStrokeVector()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushTransform(Matrix3x2.CreateTranslation(30f, 0f));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(10f, 40f))), builder.AddPaint(Gradient()), builder.AddStroke(new StrokeStyle(1f)), builder.AddPaint(s_blue));
        builder.PopTransform();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.RectGradients));

        AssertOpcodes(rewritten, Opcode.PushTransform, Opcode.DrawImage, Opcode.DrawGlyphRun, Opcode.PopTransform);
        DrawGlyphRunView stroke = rewritten.Commands[2].AsDrawGlyphRun(rewritten.Payloads);
        Assert.IsNull(stroke.FillPaint);
        Assert.IsNotNull(stroke.Stroke);
        Assert.AreEqual(s_blue, rewritten.Resources.Paints[stroke.StrokePaint!.Value]);

        // The island draws the fill alone, in page space, from a list of its own.
        IslandImageResource island = IslandAt(rewritten, 1);
        Assert.AreNotSame(page, island.Request.Page);
        CollectionAssert.AreEqual(new[] { Opcode.PushTransform, Opcode.DrawGlyphRun, Opcode.PopTransform }, Opcodes(island.Request.Commands));
        DrawGlyphRunView fill = island.Request.Commands[1].AsDrawGlyphRun(island.Request.Payloads);
        Assert.IsNotNull(fill.FillPaint);
        Assert.IsNull(fill.Stroke);
        Assert.AreEqual(Matrix3x2.CreateTranslation(30f, 0f), island.Request.Commands[0].AsPushTransform(island.Request.Payloads).Transform);
        AssertDrawnAtBounds(rewritten, 1, Matrix3x2.CreateTranslation(30f, 0f));
        MatchIslands(rewritten);
    }

    // ------------------------------------------------------------------ patterns

    [TestMethod]
    public void Rewrite_APatternFillBecomesAClipAndOneDrawListPerTile()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 10f, 10f));
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 25f, 15f)), pattern, FillRule.EvenOdd);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        // 25 by 15 needs 3 columns and 2 rows of 10 by 10 tiles.
        AssertOpcodes(
            rewritten,
            Opcode.PushClip,
            Opcode.DrawList,
            Opcode.DrawList,
            Opcode.DrawList,
            Opcode.DrawList,
            Opcode.DrawList,
            Opcode.DrawList,
            Opcode.PopClip);
        Assert.AreEqual(FillRule.EvenOdd, rewritten.Commands[0].AsPushClip().FillRule);
        var offsets = new List<Vector2>();
        for (int i = 1; i <= 6; i++)
        {
            Matrix3x2 transform = rewritten.Commands[i].AsDrawList(rewritten.Payloads).Transform;
            offsets.Add(transform.Translation);
            Assert.AreEqual(1f, transform.M11);
            Assert.AreEqual(1f, transform.M22);
        }

        CollectionAssert.AreEqual(
            new[] { new Vector2(0f, 0f), new Vector2(10f, 0f), new Vector2(20f, 0f), new Vector2(0f, 10f), new Vector2(10f, 10f), new Vector2(20f, 10f) },
            offsets);

        // Every tile draws the same wrapper, which clips the tile content to the tile rectangle.
        SubListId wrapper = rewritten.Commands[1].AsDrawList(rewritten.Payloads).SubList;
        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.DrawList, Opcode.PopClip }, Opcodes(rewritten.Resources.SubLists[wrapper].Commands));
        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_PatternTilesStartAtTheTileRectangleInPatternSpace()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(5f, 5f, 10f, 10f), Matrix3x2.CreateScale(2f));
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 30f, 10f)), pattern);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        // In pattern space the fill is 0 to 15 by 0 to 5; tiles start at 5, so columns -1 and 0 (-5 to 15) and row -1 (-5 to 5):
        // tile (c, r) moves the tile rectangle by (10 c, 10 r) in pattern space, which the pattern transform doubles.
        var offsets = new List<Vector2>();
        foreach (Command command in rewritten.Commands)
        {
            if (command.Opcode == Opcode.DrawList)
            {
                offsets.Add(command.AsDrawList(rewritten.Payloads).Transform.Translation);
            }
        }

        CollectionAssert.AreEqual(new[] { new Vector2(-20f, -20f), new Vector2(0f, -20f) }, offsets);
        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_APatternStrokeIsClippedToTheOutlineOfTheStroke()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 10f, 10f));
        builder.StrokePath(builder.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 5f)).LineTo(new Vector2(20f, 5f)).ToPath()), builder.AddStroke(new StrokeStyle(2f)), pattern);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        // The butt-capped stroke covers 0 to 20 by 4 to 6: two tiles.
        AssertOpcodes(rewritten, Opcode.PushClip, Opcode.DrawList, Opcode.DrawList, Opcode.PopClip);
        Path clip = rewritten.Resources.Paths[rewritten.Commands[0].AsPushClip().Path];
        AssertRect(new RectangleF(0f, 4f, 20f, 2f), clip.Bounds);
        Assert.AreEqual(FillRule.NonZero, rewritten.Commands[0].AsPushClip().FillRule);
    }

    [TestMethod]
    public void Rewrite_APatternFillInsideASubListIsExpandedThere()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 10f, 10f));
        DisplayListBuilder sub = builder.BeginSubList();
        sub.FillPath(sub.AddPath(Rect(0f, 0f, 20f, 10f)), pattern);
        SubListId id = sub.EndSubList();
        builder.DrawList(id, Matrix3x2.CreateTranslation(40f, 40f));
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        // The page draws the rewritten sub-list, which clips to the fill and draws two tiles of the wrapper.
        AssertOpcodes(rewritten, Opcode.DrawList);
        SubList copy = rewritten.Resources.SubLists[rewritten.Commands[0].AsDrawList(rewritten.Payloads).SubList];
        CollectionAssert.AreEqual(new[] { Opcode.PushClip, Opcode.DrawList, Opcode.DrawList, Opcode.PopClip }, Opcodes(copy.Commands));
        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_APatternOfExactlyTheTileLimitIsExpanded()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 1f, 1f));
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 100f, 100f)), pattern);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        Assert.AreEqual(FallbackRewriter.MaxPatternTiles + 2, rewritten.CommandCount);
        Assert.AreEqual(0, rewritten.Resources.ImageCount);
    }

    [TestMethod]
    public void Rewrite_APatternOfMoreTilesThanTheLimitBecomesAnIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 1f, 1f));
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 101f, 100f)), pattern);
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        // 101 by 100 tiles is 10,100, more than 10,000.
        AssertOpcodes(rewritten, Opcode.DrawImage);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.PatternPaint, island.Capabilities);
        Assert.AreEqual(1, island.Request.CommandCount);
        Assert.AreEqual(0, rewritten.Resources.SubListCount);
        MatchIslands(rewritten);
    }

    [TestMethod]
    public void Rewrite_APatternWhoseTileNeedsAnIslandBecomesAnIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(sub, 0f, 0f, 5f, 5f);
        sub.PopLayer();
        SubListId tile = sub.EndSubList();
        builder.FillPath(builder.AddPath(Rect(0f, 0f, 30f, 30f)), builder.AddPaint(PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 10f, 10f))));
        DisplayList page = builder.Build();

        // The backend draws patterns but cannot blend: the tile has no place without an island, so the fill becomes one.
        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.BlendModes));

        AssertOpcodes(rewritten, Opcode.DrawImage);
        IslandImageResource island = IslandAt(rewritten, 0);
        Assert.AreEqual(BackendCapabilities.BlendModes, island.Capabilities);
        Assert.AreEqual(IslandBackground.Backdrop, island.Request.Background);
    }

    // ------------------------------------------------------------------ image tiling

    [TestMethod]
    public void Rewrite_ATiledImagePaintBecomesAClipAndOneImagePerTile()
    {
        DisplayListBuilder builder = NewBuilder();
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("tile"u8), ImageFormat.Png, new Size2I(10, 10), 72f, 72f));
        builder.FillPath(builder.AddPath(Rect(5f, 5f, 25f, 15f)), builder.AddPaint(new ImagePaint(image, ImageTileMode.FlipX)));
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.ImageTiling));

        // 10 by 10 pixels at 72 DPI is 10 by 10 points; the tiles start at the top-left corner of the fill, 3 columns by 2 rows.
        AssertOpcodes(
            rewritten,
            Opcode.PushClip,
            Opcode.DrawImage,
            Opcode.DrawImage,
            Opcode.DrawImage,
            Opcode.DrawImage,
            Opcode.DrawImage,
            Opcode.DrawImage,
            Opcode.PopClip);
        var expected = new Matrix3x2[]
        {
            new(10f, 0f, 0f, 10f, 5f, 5f),
            new(-10f, 0f, 0f, 10f, 25f, 5f),
            new(10f, 0f, 0f, 10f, 25f, 5f),
            new(10f, 0f, 0f, 10f, 5f, 15f),
            new(-10f, 0f, 0f, 10f, 25f, 15f),
            new(10f, 0f, 0f, 10f, 25f, 15f),
        };
        for (int i = 0; i < expected.Length; i++)
        {
            DrawImageView view = rewritten.Commands[i + 1].AsDrawImage(rewritten.Payloads);
            Assert.AreEqual(expected[i], view.Transform, "tile " + i.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(new RectangleF(0f, 0f, 1f, 1f), view.SourceRect);
            Assert.IsInstanceOfType<ImageResource>(rewritten.Resources.Images[view.Image]);
        }

        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_AnImagePaintThatDoesNotTileIsKept()
    {
        DisplayListBuilder builder = NewBuilder();
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("stretch"u8), ImageFormat.Png, new Size2I(10, 10), 72f, 72f));
        builder.FillPath(builder.AddPath(Rect(5f, 5f, 25f, 15f)), builder.AddPaint(new ImagePaint(image)));
        builder.BeginTag(builder.AddTag(new object()));
        builder.EndTag();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.ImageTiling | BackendCapabilities.StructureTags));

        AssertOpcodes(rewritten, Opcode.FillPath);
        Assert.IsInstanceOfType<ImagePaint>(rewritten.Resources.Paints[rewritten.Commands[0].AsFillPath().Paint]);
    }

    // ------------------------------------------------------------------ glyph outlines

    [TestMethod]
    public void Rewrite_AGlyphRunBecomesAFillAndAStrokeOfItsOutline()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(10f, 40f))), builder.AddPaint(s_red), builder.AddStroke(new StrokeStyle(0.5f)), builder.AddPaint(s_blue));
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.TextAsGlyphs));

        AssertOpcodes(rewritten, Opcode.FillPath, Opcode.StrokePath);
        FillPathView fill = rewritten.Commands[0].AsFillPath();
        StrokePathView stroke = rewritten.Commands[1].AsStrokePath();
        Assert.AreEqual(FillRule.NonZero, fill.FillRule);
        Assert.AreEqual(fill.Path, stroke.Path);
        Assert.AreEqual(s_red, rewritten.Resources.Paints[fill.Paint]);
        Assert.AreEqual(s_blue, rewritten.Resources.Paints[stroke.Paint]);
        Assert.AreEqual(0, rewritten.Resources.GlyphRunCount);

        // Two box glyphs of 10 pt: boxes from 0.05 to 0.55 em across and 0 to 0.7 em above the baseline, 6 pt apart.
        AssertRect(new RectangleF(10.5f, 33f, 11f, 7f), rewritten.Resources.Paths[fill.Path].Bounds);
        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_AGlyphClipBecomesAClipToTheOutline()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushClipGlyphs(builder.AddGlyphRun(Run(new PointF(0f, 20f), 1)));
        FillRect(builder, 0f, 0f, 50f, 50f);
        builder.PopClip();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.TextAsGlyphs));

        AssertOpcodes(rewritten, Opcode.PushClip, Opcode.FillPath, Opcode.PopClip);
        PushClipView clip = rewritten.Commands[0].AsPushClip();
        Assert.AreEqual(FillRule.NonZero, clip.FillRule);
        AssertRect(new RectangleF(0.5f, 13f, 5f, 7f), rewritten.Resources.Paths[clip.Path].Bounds);
        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_AGlyphRunWithAPatternFillIsClippedToItsOutline()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 10f, 10f));
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(2f, 9f), 1)), pattern);
        DisplayList page = builder.Build();

        // A backend that draws glyph runs but no patterns keeps the run as the clip.
        DisplayList withGlyphs = Rewrite(page, Lacking(BackendCapabilities.PatternPaint));

        // The box covers 2.5 to 7.5 by 2 to 9: one tile.
        AssertOpcodes(withGlyphs, Opcode.PushClipGlyphs, Opcode.DrawList, Opcode.PopClip);

        // Without glyph runs either, the clip is the outline.
        DisplayList withoutGlyphs = Rewrite(page, Lacking(BackendCapabilities.PatternPaint | BackendCapabilities.TextAsGlyphs));

        AssertOpcodes(withoutGlyphs, Opcode.PushClip, Opcode.DrawList, Opcode.PopClip);
        Assert.AreEqual(0, withoutGlyphs.Resources.GlyphRunCount);
    }

    // ------------------------------------------------------------------ tags and links

    [TestMethod]
    public void Rewrite_TagsArtifactsAndLinksAreRemovedWhenUnsupported()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginTag(builder.AddTag(new object()));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.BeginArtifact(ArtifactKind.Pagination);
        FillRect(builder, 0f, 90f, 200f, 10f, s_blue);
        builder.EndArtifact();
        builder.EndTag();
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(new object()));
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.StructureTags | BackendCapabilities.Links));

        AssertOpcodes(rewritten, Opcode.FillPath, Opcode.FillPath);
        Assert.AreEqual(0, rewritten.Resources.TagCount);
        Assert.AreEqual(0, rewritten.Resources.LinkCount);
        MatchText(rewritten);
    }

    [TestMethod]
    public void Rewrite_LinksStayWhenOnlyTagsAreMissing()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginTag(builder.AddTag(new object()));
        object target = new();
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(target));
        builder.EndTag();
        DisplayList page = builder.Build();

        DisplayList rewritten = Rewrite(page, Lacking(BackendCapabilities.StructureTags));

        AssertOpcodes(rewritten, Opcode.Link);
        Assert.AreSame(target, rewritten.Resources.Links[rewritten.Commands[0].AsLink().Target]);
    }

    // ------------------------------------------------------------------ backend runner

    [TestMethod]
    public void BackendRunner_GivesABackendThePageWithItsFallbacksApplied()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        builder.Link(builder.AddPath(Rect(10f, 10f, 20f, 20f)), builder.AddLink(new object()));
        DisplayList page = builder.Build();
        var backend = new RecordingBackend(Lacking(BackendCapabilities.BlendModes | BackendCapabilities.Links));

        BackendRunner.Render(backend, [page], new PlannerOptions { IslandDpi = 72f }, default);

        Assert.HasCount(1, backend.Pages);
        DisplayList received = backend.Pages[0];
        AssertOpcodes(received, Opcode.DrawImage);
        IslandImageResource island = IslandAt(received, 0);
        Assert.AreEqual(72f, island.Dpi);
        Assert.AreEqual(new Size2I(20, 20), island.PixelSize);
    }

    [TestMethod]
    public void BackendRunner_AFullyCapableBackendReceivesThePageItself()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 10f, 10f, 20f, 20f);
        builder.PopLayer();
        DisplayList page = builder.Build();
        var backend = new RecordingBackend(All);

        BackendRunner.Render(backend, [page], null, default);

        Assert.AreSame(page, backend.Pages[0]);
    }

    // ------------------------------------------------------------------ the island image

    [TestMethod]
    public void IslandImageResource_RendersItsRequestWithTheGivenRenderer()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        FillRect(builder, 0f, 0f, 10f, 10f);
        builder.PopLayer();
        DisplayList rewritten = Rewrite(builder.Build(), Lacking(BackendCapabilities.BlendModes));
        IslandImageResource island = IslandAt(rewritten, 0);
        var renderer = new CapturingRenderer();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => island.Render(null!));
        _ = Assert.ThrowsExactly<NotSupportedException>(() => island.Render(renderer));

        Assert.AreSame(island.Request, renderer.Received);
        Assert.AreEqual(island.Request.Bounds, island.Bounds);
        Assert.AreEqual(island.Request.Dpi, island.Dpi);
        StringAssert.StartsWith(island.ToString(), "IslandImageResource BlendModes, ");
    }

    [TestMethod]
    public void Rewrite_IsDeterministic()
    {
        DisplayListBuilder builder = NewBuilder();
        PaintId pattern = Pattern(builder, new RectangleF(0f, 0f, 7f, 7f));
        builder.FillPath(builder.AddPath(Rect(3f, 3f, 40f, 20f)), pattern);
        builder.DrawGlyphRun(builder.AddGlyphRun(Run(new PointF(10f, 60f))), builder.AddPaint(s_red));
        DisplayList page = builder.Build();
        BackendCapabilities capabilities = Lacking(BackendCapabilities.PatternPaint | BackendCapabilities.TextAsGlyphs);

        string first = PowerSharp.Graphics.Debug.DisplayListTextWriter.ToText(Rewrite(page, capabilities));
        string second = PowerSharp.Graphics.Debug.DisplayListTextWriter.ToText(Rewrite(page, capabilities));

        Assert.AreEqual(first, second);
    }

    // A renderer that records the request it was given and renders nothing.
    private sealed class CapturingRenderer : IRasterIslandRenderer
    {
        public IslandRequest? Received { get; private set; }

        public RasterIsland Render(IslandRequest request, System.Threading.CancellationToken ct)
        {
            Received = request;
            throw new NotSupportedException("The test renderer does not draw.");
        }
    }
}
