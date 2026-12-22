// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Backends;

// FR-DLS-071 and FR-DLS-076: the bounds of a raster island are the layer's effect bounds within the active clip and the page, expanded
// outward to whole pixels of the grid anchored at the page origin; a blend-mode island also names the backdrop under it.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-071")]
[Requirement("FR-DLS-076")]
public sealed class IslandBoundsTests
{
    private const long Limit = 67_108_864;

    private static readonly SizeF s_page = new(200f, 100f);

    private static readonly ColorF s_shadow = new(0f, 0f, 0f, 0.5f);

    // ------------------------------------------------------------------ helpers

    private static DisplayListBuilder NewBuilder(SizeF? page = null)
    {
        return new DisplayListBuilder(page ?? s_page);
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

    private static void FillRect(DisplayListBuilder builder, float x, float y, float width, float height)
    {
        builder.FillPath(builder.AddPath(Rect(x, y, width, height)), builder.AddPaint(BuilderFixtures.Red));
    }

    private static LayerParams Blending()
    {
        return new LayerParams(1f, BlendMode.Multiply);
    }

    private static LayerParams WithShadow(float distance)
    {
        return new LayerParams(1f, effects: EffectStack.Create(new OuterShadowEffect(s_shadow, 0f, distance, 0f)));
    }

    private static LayerParams WithGlow(float radius)
    {
        return new LayerParams(1f, effects: EffectStack.Create(new GlowEffect(s_shadow, radius)));
    }

    // One layer around one fill.
    private static DisplayList LayerAround(LayerParams layer, float x, float y, float width, float height, SizeF? page = null)
    {
        DisplayListBuilder builder = NewBuilder(page);
        builder.PushLayer(layer);
        FillRect(builder, x, y, width, height);
        builder.PopLayer();
        return builder.Build();
    }

    private static (DiagnosticsReporter Reporter, CollectingDiagnosticsSink Sink) NewReporter()
    {
        var sink = new CollectingDiagnosticsSink();
        return ((DiagnosticsOptions.Default with { Sink = sink }).CreateReporter(), sink);
    }

    // The device position of a point at a resolution, in double arithmetic written out here and not taken from the code under test.
    private static double Device(double points, double dpi)
    {
        return points * dpi / 72.0;
    }

    private static void AssertRect(RectangleF expected, RectangleF actual, float delta = 1e-3f)
    {
        Assert.AreEqual(expected.X, actual.X, delta, "X of " + actual);
        Assert.AreEqual(expected.Y, actual.Y, delta, "Y of " + actual);
        Assert.AreEqual(expected.Width, actual.Width, delta, "Width of " + actual);
        Assert.AreEqual(expected.Height, actual.Height, delta, "Height of " + actual);
    }

    // ------------------------------------------------------------------ pixel snapping

    [TestMethod]
    public void ForCommand_SnapsTheLayerBoundsOutwardToTheGridOf300Dpi()
    {
        // Left 10.1 pt is device pixel 42.08 and snaps down to 42; the right edge 60.1 pt is 250.42 and snaps up to 251. The same
        // for the vertical edges: 20.3 pt is 84.58 and 70.3 pt is 292.92.
        DisplayList list = LayerAround(Blending(), 10.1f, 20.3f, 50f, 50f);

        var island = IslandBounds.ForCommand(list, 0, false, null, Limit);

        Assert.IsFalse(island.IsEmpty);
        Assert.AreEqual(0, island.CommandIndex);
        Assert.AreEqual(2, island.EndIndex);
        Assert.AreEqual(300f, island.Dpi);
        Assert.AreEqual(300f, island.RequestedDpi);
        Assert.IsFalse(island.IsDpiReduced);
        Assert.AreEqual(42L, island.PixelX);
        Assert.AreEqual(84L, island.PixelY);
        Assert.AreEqual(new Size2I(209, 209), island.PixelSize);
        AssertRect(new RectangleF(10.1f, 20.3f, 50f, 50f), island.ConfinedBounds, 1e-4f);

        // The edges are the grid lines: pixel * 72 / 300 points.
        AssertRect(new RectangleF(42f * 0.24f, 84f * 0.24f, 209f * 0.24f, 209f * 0.24f), island.Bounds);
        Assert.IsTrue(island.Bounds.Contains(island.ConfinedBounds));
        Assert.AreEqual(IslandBackground.Transparent, island.Background);
        Assert.AreEqual(0, island.Backdrop.Length);
    }

    [TestMethod]
    public void ForCommand_AtTheDefaultTheResolutionIs300Dpi_AndAnOverrideIsHonoured()
    {
        DisplayList list = LayerAround(Blending(), 10.5f, 20.5f, 10f, 10f);

        var standard = IslandBounds.ForCommand(list, 0, false, null, Limit);
        var points = IslandBounds.ForCommand(list, 0, false, 72f, Limit);

        Assert.AreEqual(PlannerOptions.DefaultIslandDpi, standard.Dpi);

        // At 72 DPI a pixel is a point: 10.5 snaps down to 10 and 20.5 up to 21, so the island is 11 x 11 points from (10, 20).
        Assert.AreEqual(72f, points.Dpi);
        Assert.AreEqual(10L, points.PixelX);
        Assert.AreEqual(20L, points.PixelY);
        Assert.AreEqual(new Size2I(11, 11), points.PixelSize);
        Assert.AreEqual(new RectangleF(10f, 20f, 11f, 11f), points.Bounds);
    }

    [TestMethod]
    public void ForCommand_AnEdgeOnTheGridStaysOnTheGrid()
    {
        // 72 pt is pixel 300 at 300 DPI and 144 pt is pixel 600: no pixel is added on either side.
        DisplayList list = LayerAround(Blending(), 72f, 72f, 72f, 18f, new SizeF(300f, 200f));

        var island = IslandBounds.ForCommand(list, 0, false, 300f, Limit);

        Assert.AreEqual(300L, island.PixelX);
        Assert.AreEqual(300L, island.PixelY);
        Assert.AreEqual(new Size2I(300, 75), island.PixelSize);
        Assert.AreEqual(new RectangleF(72f, 72f, 72f, 18f), island.Bounds);
    }

    [TestMethod]
    [DataRow(300f)]
    [DataRow(150.5f)]
    [DataRow(96f)]
    [DataRow(146.28f)]
    [DataRow(600f)]
    public void ForCommand_TheRectangleSnapsToTheSamePixelsAgainAndContainsTheConfinedBounds(float dpi)
    {
        DisplayList list = LayerAround(Blending(), 13.37f, 7.77f, 101.3f, 55.55f, new SizeF(960f, 540f));

        var island = IslandBounds.ForCommand(list, 0, false, dpi, Limit);

        RectangleF bounds = island.Bounds;
        Assert.AreEqual(island.PixelX, (long)Math.Floor(Device(bounds.Left, island.Dpi)));
        Assert.AreEqual(island.PixelY, (long)Math.Floor(Device(bounds.Top, island.Dpi)));
        Assert.AreEqual(island.PixelX + island.PixelSize.Width, (long)Math.Ceiling(Device(bounds.Right, island.Dpi)));
        Assert.AreEqual(island.PixelY + island.PixelSize.Height, (long)Math.Ceiling(Device(bounds.Bottom, island.Dpi)));
        Assert.IsTrue(bounds.Left <= island.ConfinedBounds.Left && bounds.Top <= island.ConfinedBounds.Top);
        Assert.IsTrue(bounds.Right >= island.ConfinedBounds.Right && bounds.Bottom >= island.ConfinedBounds.Bottom);
        Assert.AreEqual(IslandResolution.Choose(island.ConfinedBounds, dpi, Limit).PixelSize, island.PixelSize);
        Assert.AreEqual(IslandResolution.Choose(bounds, island.Dpi, Limit).PixelSize, island.PixelSize);
    }

    // ------------------------------------------------------------------ effect bounds, clip and page

    [TestMethod]
    public void ForCommand_AShadowThatLeavesThePageIsCutAtThePageThenSnappedOutward()
    {
        // The content is (150.1, 60.1, 40, 30); a hard shadow 30 pt to the right makes the effect bounds x 150.1..220.1, beyond the
        // page edge at 200.
        DisplayList list = LayerAround(WithShadow(30f), 150.1f, 60.1f, 40f, 30f);

        var island = IslandBounds.ForCommand(list, 0, false, null, Limit);

        Assert.AreEqual(200f, island.ConfinedBounds.Right, "The page edge cuts the effect bounds.");
        Assert.AreEqual(150.1f, island.ConfinedBounds.Left, 1e-3f);
        Assert.AreEqual(60.1f, island.ConfinedBounds.Top, 1e-3f);
        Assert.AreEqual(90.1f, island.ConfinedBounds.Bottom, 1e-3f);

        // 150.1 pt is pixel 625.42 and 60.1 pt is 250.42; the page edge 200 pt is 833.33 and 90.1 pt is 375.42.
        Assert.AreEqual(625L, island.PixelX);
        Assert.AreEqual(250L, island.PixelY);
        Assert.AreEqual(new Size2I(834 - 625, 376 - 250), island.PixelSize);

        // The island is expanded after the intersection: it can reach a part of a pixel past the page edge.
        Assert.AreEqual(834f * 0.24f, island.Bounds.Right, 1e-3f);
        Assert.IsGreaterThan(200f, island.Bounds.Right);
    }

    [TestMethod]
    public void ForCommand_TheEffectBoundsGrowTheLayerBeyondItsContent()
    {
        DisplayList list = LayerAround(WithGlow(10f), 50.1f, 30.1f, 20f, 10f);

        var island = IslandBounds.ForCommand(list, 0, false, 72f, Limit);

        // The glow grows the content on every side by 1.25 times its radius.
        AssertRect(new RectangleF(37.6f, 17.6f, 45f, 35f), island.ConfinedBounds, 1e-3f);
        Assert.AreEqual(37L, island.PixelX);
        Assert.AreEqual(17L, island.PixelY);
        Assert.AreEqual(new Size2I(46, 36), island.PixelSize);
    }

    [TestMethod]
    public void ForCommand_TheActiveClipConfinesAnEffectLayer()
    {
        // A clip scope (20, 10, 60, 40) around a layer whose glow reaches (-5, -5) to (205, 105): only the clip is visible.
        DisplayListBuilder builder = NewBuilder();
        builder.PushClip(builder.AddPath(Rect(20f, 10f, 60f, 40f)));
        builder.PushLayer(WithGlow(5f));
        FillRect(builder, 0f, 0f, 200f, 100f);
        builder.PopLayer();
        builder.PopClip();
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 1, false, null, Limit);

        Assert.AreEqual(new RectangleF(20f, 10f, 60f, 40f), island.ConfinedBounds);

        // 20 pt is pixel 83.33, 80 pt is 333.33, 10 pt is 41.67 and 50 pt is 208.33.
        Assert.AreEqual(83L, island.PixelX);
        Assert.AreEqual(41L, island.PixelY);
        Assert.AreEqual(new Size2I(334 - 83, 209 - 41), island.PixelSize);
    }

    [TestMethod]
    public void ForCommand_TheClipOfTheLayerConfinesIt()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, clipPathId: builder.AddPath(Rect(30f, 20f, 20f, 20f))));
        FillRect(builder, 0f, 0f, 200f, 100f);
        builder.PopLayer();
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 0, false, null, Limit);

        Assert.AreEqual(new RectangleF(30f, 20f, 20f, 20f), island.ConfinedBounds);
        Assert.AreEqual(125L, island.PixelX);
        Assert.AreEqual(83L, island.PixelY);
        Assert.AreEqual(new Size2I(209 - 125, 167 - 83), island.PixelSize);
    }

    [TestMethod]
    public void ForCommand_ALayerThatDrawsInsideAClipIsConfinedByTheClip()
    {
        // The content is clipped inside the clip scope, so the island is not larger than the clip.
        DisplayListBuilder builder = NewBuilder();
        builder.PushClip(builder.AddPath(Rect(100f, 50f, 40f, 20f)));
        builder.PushLayer(Blending());
        FillRect(builder, 0f, 0f, 200f, 100f);
        builder.PopLayer();
        builder.PopClip();
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 1, false, 72f, Limit);

        Assert.AreEqual(new RectangleF(100f, 50f, 40f, 20f), island.ConfinedBounds);
        Assert.AreEqual(new RectangleF(100f, 50f, 40f, 20f), island.Bounds);
    }

    [TestMethod]
    public void ForCommand_TheBoundsHintOfTheLayerLimitsTheIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, bounds: new RectangleF(40f, 30f, 20f, 10f)));
        FillRect(builder, 0f, 0f, 200f, 100f);
        builder.PopLayer();
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 0, false, 72f, Limit);

        Assert.AreEqual(new RectangleF(40f, 30f, 20f, 10f), island.Bounds);
    }

    [TestMethod]
    public void ForCommand_AFillIsConfinedToItsOwnBounds()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 10f, 10f, 30f, 20f);
        FillRect(builder, 60.25f, 40.25f, 10f, 10f);
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 1, false, 72f, Limit);

        Assert.AreEqual(1, island.CommandIndex);
        Assert.AreEqual(1, island.EndIndex);
        Assert.AreEqual(new RectangleF(60f, 40f, 11f, 11f), island.Bounds);
    }

    // ------------------------------------------------------------------ empty results

    [TestMethod]
    public void ForCommand_ALayerBeyondThePageHasNoIsland()
    {
        DisplayList list = LayerAround(Blending(), 300f, 10f, 20f, 20f);

        var island = IslandBounds.ForCommand(list, 0, true, null, Limit);

        AssertEmpty(island, 0, 2);
    }

    [TestMethod]
    public void ForCommand_ALayerWithNoContentHasNoIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 50f, 50f);
        builder.PushLayer(Blending());
        builder.PopLayer();
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 1, true, null, Limit);

        AssertEmpty(island, 1, 2);
    }

    [TestMethod]
    public void ForCommand_ALayerThatTouchesThePageOnlyAtItsEdgeHasNoIsland()
    {
        DisplayList list = LayerAround(Blending(), 200f, 10f, 20f, 20f);

        Assert.IsTrue(IslandBounds.ForCommand(list, 0, false, null, Limit).IsEmpty);
    }

    private static void AssertEmpty(IslandBounds island, int commandIndex, int endIndex)
    {
        Assert.IsTrue(island.IsEmpty);
        Assert.AreEqual(commandIndex, island.CommandIndex);
        Assert.AreEqual(endIndex, island.EndIndex);
        Assert.AreEqual(default, island.Bounds);
        Assert.AreEqual(default, island.ConfinedBounds);
        Assert.AreEqual(default, island.PixelSize);
        Assert.AreEqual(0, island.Backdrop.Length);
        Assert.AreEqual(IslandBackground.Transparent, island.Background);
        Assert.AreEqual(300f, island.Dpi);
        StringAssert.EndsWith(island.ToString(), ": empty");
    }

    // ------------------------------------------------------------------ resolution

    [TestMethod]
    public void ForCommand_AnIslandThatExceedsThePixelLimitIsRenderedAtALowerResolutionAndReportsPS0301()
    {
        // A 56-inch page filled by one layer: 300 DPI would be 16,800 x 16,800 pixels.
        var page = new SizeF(4032f, 4032f);
        DisplayList list = LayerAround(Blending(), 0f, 0f, 4032f, 4032f, page);
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        var island = IslandBounds.ForCommand(list, 0, false, null, Limit, reporter);

        Assert.IsTrue(island.IsDpiReduced);
        Assert.AreEqual(300f, island.RequestedDpi);
        Assert.IsLessThan(300f, island.Dpi);
        Assert.IsLessThanOrEqualTo(Limit, island.PixelSize.PixelCount);
        Assert.IsGreaterThan(Limit * 99 / 100, island.PixelSize.PixelCount);
        Assert.AreEqual(0L, island.PixelX);
        Assert.AreEqual(0L, island.PixelY);
        Assert.AreEqual(1, sink.Count);
        Assert.AreEqual("PS0301", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(list.Info.Index, sink.Diagnostics[0].Location?.PageIndex);

        // The pixels of the rectangle at the lowered resolution are the pixels of the island.
        Assert.AreEqual(island.PixelX + island.PixelSize.Width, (long)Math.Ceiling(Device(island.Bounds.Right, island.Dpi)));
    }

    [TestMethod]
    public void ForCommand_AnIslandThatFitsReportsNothing()
    {
        DisplayList list = LayerAround(Blending(), 0f, 0f, 100f, 50f);
        (DiagnosticsReporter? reporter, CollectingDiagnosticsSink? sink) = NewReporter();

        var island = IslandBounds.ForCommand(list, 0, false, null, Limit, reporter);

        Assert.IsFalse(island.IsDpiReduced);
        Assert.AreEqual(0, sink.Count);
    }

    // ------------------------------------------------------------------ backdrop

    // The page used by the backdrop tests; the numbers are the command indices.
    //   0 fill A (0, 0, 40, 40)          under the layer
    //   1 fill B (100, 0, 40, 40)        far away
    //   2 BeginElement e1
    //   3   fill C (20, 20, 40, 40)      under the layer
    //   4   fill C2 (150, 80, 10, 10)    far away, but inside the same scope as C
    //   5 EndElement
    //   6 BeginElement e2                 open around the layer
    //   7   fill D (35, 35, 10, 10)      under the layer
    //   8   fill E (150, 80, 10, 10)     far away
    //   9   PushLayer Multiply
    //  10     fill F (30, 30, 20, 20)
    //  11   PopLayer
    //  12 EndElement
    //  13 fill G (30, 30, 5, 5)          later than the layer: not a backdrop
    private static DisplayList BackdropPage()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 40f, 40f);
        FillRect(builder, 100f, 0f, 40f, 40f);
        builder.BeginElement("slide:256/shape:1");
        FillRect(builder, 20f, 20f, 40f, 40f);
        FillRect(builder, 150f, 80f, 10f, 10f);
        builder.EndElement();
        builder.BeginElement("slide:256/shape:2");
        FillRect(builder, 35f, 35f, 10f, 10f);
        FillRect(builder, 150f, 80f, 10f, 10f);
        builder.PushLayer(Blending());
        FillRect(builder, 30f, 30f, 20f, 20f);
        builder.PopLayer();
        builder.EndElement();
        FillRect(builder, 30f, 30f, 5f, 5f);
        return builder.Build();
    }

    [TestMethod]
    public void ForCommand_ABlendIslandCollectsTheEarlierCommandsThatIntersectIt()
    {
        DisplayList list = BackdropPage();

        var island = IslandBounds.ForCommand(list, 9, true, 72f, Limit);

        Assert.AreEqual(9, island.CommandIndex);
        Assert.AreEqual(11, island.EndIndex);
        Assert.AreEqual(new RectangleF(30f, 30f, 20f, 20f), island.Bounds);

        // A at the page level, the whole scope of e1 (its children are not listed on their own, and C2 comes along with it), and D
        // inside e2, which is open around the layer. B and E are far away; G is later; e2 itself is entered, not listed.
        BackdropRange[] expected =
        [
            new BackdropRange(0, 1, -1),
            new BackdropRange(2, 4, -1),
            new BackdropRange(7, 1, 6),
        ];
        CollectionAssert.AreEqual(expected, island.Backdrop.ToArray(), string.Join("; ", island.Backdrop.ToArray()));
        Assert.AreEqual(5, island.Backdrop[1].LastCommand);
        Assert.AreEqual(IslandBackground.Backdrop, island.Background);
    }

    [TestMethod]
    public void ForCommand_WithoutTheBackdropNothingIsCollected()
    {
        DisplayList list = BackdropPage();

        var island = IslandBounds.ForCommand(list, 9, false, 72f, Limit);

        Assert.AreEqual(0, island.Backdrop.Length);
        Assert.AreEqual(IslandBackground.Transparent, island.Background);
        Assert.AreEqual(new RectangleF(30f, 30f, 20f, 20f), island.Bounds);
    }

    [TestMethod]
    public void ForCommand_TheBackdropIsTheCommandsUnderTheSnappedIslandNotOnlyUnderTheConfinedBounds()
    {
        // The island (50.1 .. 60.1 pt at 72 DPI) snaps outward to 50..61; a fill that starts at 60.5 lies under the snapped island only.
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 60.5f, 50.1f, 5f, 5f);
        FillRect(builder, 62f, 50.1f, 5f, 5f);
        builder.PushLayer(Blending());
        FillRect(builder, 50.1f, 50.1f, 10f, 10f);
        builder.PopLayer();
        DisplayList list = builder.Build();

        var island = IslandBounds.ForCommand(list, 2, true, 72f, Limit);

        CollectionAssert.AreEqual(new[] { new BackdropRange(0, 1, -1) }, island.Backdrop.ToArray());
    }

    [TestMethod]
    public void ForCommand_ABlendLayerWithNothingUnderItHasAnEmptyBackdropButStillAsksForTheBackground()
    {
        DisplayList list = LayerAround(Blending(), 10f, 10f, 20f, 20f);

        var island = IslandBounds.ForCommand(list, 0, true, null, Limit);

        Assert.AreEqual(0, island.Backdrop.Length);
        Assert.AreEqual(IslandBackground.Backdrop, island.Background, "The page background is under the layer.");
    }

    [TestMethod]
    public void ForCommand_AListWithoutStoredBoundsIsConfinedToThePageAndKeepsEveryEarlierCommand()
    {
        DisplayList source = BackdropPage();
        var list = new DisplayList(source.PageSize, source.Background, source.Info, source.Commands.ToArray(), [], source.Resources, source.Payloads);

        var island = IslandBounds.ForCommand(list, 9, true, 72f, Limit);

        Assert.AreEqual(new RectangleF(0f, 0f, 200f, 100f), island.ConfinedBounds);
        Assert.AreEqual(new RectangleF(0f, 0f, 200f, 100f), island.Bounds);
        BackdropRange[] expected =
        [
            new BackdropRange(0, 1, -1),
            new BackdropRange(1, 1, -1),
            new BackdropRange(2, 4, -1),
            new BackdropRange(7, 1, 6),
            new BackdropRange(8, 1, 6),
        ];
        CollectionAssert.AreEqual(expected, island.Backdrop.ToArray(), string.Join("; ", island.Backdrop.ToArray()));
    }

    // ------------------------------------------------------------------ entries of a plan

    [TestMethod]
    public void ForEntry_ABlendEntryCollectsTheBackdropAndAnEffectEntryDoesNot()
    {
        DisplayListBuilder builder = NewBuilder();
        FillRect(builder, 0f, 0f, 60f, 60f);
        builder.PushLayer(Blending());
        FillRect(builder, 30f, 30f, 20f, 20f);
        builder.PopLayer();
        builder.PushLayer(WithGlow(2f));
        FillRect(builder, 30f, 30f, 20f, 20f);
        builder.PopLayer();
        DisplayList list = builder.Build();
        FallbackPlan plan = FallbackPlanner.Plan(list, BackendCapabilities.None);

        Assert.AreEqual(2, plan.Count);
        var blend = IslandBounds.ForEntry(list, plan[0], 72f, Limit);
        var glow = IslandBounds.ForEntry(list, plan[1], 72f, Limit);

        Assert.AreEqual(BackendCapabilities.BlendModes, plan[0].Capability);
        Assert.AreEqual(1, blend.CommandIndex);
        Assert.AreEqual(3, blend.EndIndex);
        CollectionAssert.AreEqual(new[] { new BackdropRange(0, 1, -1) }, blend.Backdrop.ToArray());
        Assert.AreEqual(IslandBackground.Backdrop, blend.Background);
        Assert.AreEqual(BackendCapabilities.Effects, plan[1].Capability);
        Assert.AreEqual(4, glow.CommandIndex);
        Assert.AreEqual(0, glow.Backdrop.Length);
        Assert.AreEqual(IslandBackground.Transparent, glow.Background);
        AssertRect(new RectangleF(27.5f, 27.5f, 25f, 25f), glow.ConfinedBounds, 1e-3f);
    }

    [TestMethod]
    public void ForEntry_ASubListEntryIsRejected()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(WithGlow(2f));
        FillRect(sub, 1f, 1f, 4f, 4f);
        sub.PopLayer();
        SubListId id = sub.EndSubList();
        builder.DrawList(id);
        DisplayList list = builder.Build();
        FallbackPlan plan = FallbackPlanner.Plan(list, BackendCapabilities.None);

        Assert.AreEqual(1, plan.Count);
        Assert.AreEqual(id, plan[0].SubList);
        Assert.Throws<ArgumentException>(() => IslandBounds.ForEntry(list, plan[0], null, Limit));
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void ForCommand_RejectsBadArguments()
    {
        DisplayList list = LayerAround(Blending(), 10f, 10f, 20f, 20f);

        Assert.ThrowsExactly<ArgumentNullException>(() => IslandBounds.ForCommand(null!, 0, false, null, Limit));
        Assert.ThrowsExactly<ArgumentNullException>(() => IslandBounds.ForEntry(null!, default, null, Limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandBounds.ForCommand(list, -1, false, null, Limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandBounds.ForCommand(list, list.CommandCount, false, null, Limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandBounds.ForCommand(list, 0, false, 0f, Limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandBounds.ForCommand(list, 0, false, float.NaN, Limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => IslandBounds.ForCommand(list, 0, false, null, IslandResolution.MinimumPixelLimit - 1));
    }

    [TestMethod]
    public void ForCommand_AClosingCommandIsRejected()
    {
        DisplayList list = LayerAround(Blending(), 10f, 10f, 20f, 20f);

        Assert.ThrowsExactly<ArgumentException>(() => IslandBounds.ForCommand(list, 2, false, null, Limit));
    }

    [TestMethod]
    public void ToString_NamesTheCommandsTheBoundsAndTheBackdrop()
    {
        DisplayList list = BackdropPage();

        var island = IslandBounds.ForCommand(list, 9, true, 72f, Limit);

        Assert.AreEqual("IslandBounds 9..11: (30, 30, 20, 20) pt, 20 x 20 px at 72 dpi, 3 backdrop ranges", island.ToString());
        Assert.AreEqual("0 in page", new BackdropRange(0, 1, -1).ToString());
        Assert.AreEqual("2..5 in page", new BackdropRange(2, 4, -1).ToString());
        Assert.AreEqual("7 in 6", new BackdropRange(7, 1, 6).ToString());
    }
}
