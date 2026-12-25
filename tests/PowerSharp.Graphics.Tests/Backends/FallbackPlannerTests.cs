// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Tests.Backends;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-070")]
[Requirement("FR-DLS-073")]
public sealed class FallbackPlannerTests
{
    // Every defined capability flag.
    private const BackendCapabilities All = (BackendCapabilities)0x1FFF;

    private static readonly ColorF s_color = new(0.2f, 0.4f, 0.6f, 1f);

    // ------------------------------------------------------------------ helpers

    private static BackendCapabilities Lacking(BackendCapabilities capability)
    {
        return All & ~capability;
    }

    private static DisplayListBuilder NewBuilder()
    {
        return new DisplayListBuilder(BuilderFixtures.Page);
    }

    private static void Fill(DisplayListBuilder builder, Paint? paint = null)
    {
        builder.FillPath(builder.AddPath(BuilderFixtures.Square), builder.AddPaint(paint ?? BuilderFixtures.Red));
    }

    private static LayerParams WithEffects()
    {
        return new LayerParams(1f, effects: EffectStack.Create(new GlowEffect(s_color, 4f)));
    }

    private static LayerParams Blending(bool isolated = false)
    {
        return new LayerParams(1f, BlendMode.Multiply, isolated);
    }

    private static LayerParams Plain(bool isolated = false)
    {
        return new LayerParams(0.5f, BlendMode.Normal, isolated);
    }

    private static GradientStops Stops()
    {
        return GradientStops.Create([new GradientStop(0f, s_color), new GradientStop(1f, new ColorF(1f, 1f, 1f, 1f))]);
    }

    private static FallbackEntry Entry(int index, int end, BackendCapabilities capability, FallbackRule rule, int? subList = null)
    {
        return new FallbackEntry(subList is { } id ? new SubListId(id) : null, index, end, capability, rule);
    }

    private static void AssertPlan(FallbackPlan plan, params ReadOnlySpan<FallbackEntry> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), plan.Entries.ToArray(), plan + " " + string.Join("; ", plan.Entries.ToArray()));
    }

    // A sub-list with a layer that has effects around a fill.
    private static SubListId GlowSubList(DisplayListBuilder builder)
    {
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(WithEffects());
        Fill(sub);
        sub.PopLayer();
        return sub.EndSubList();
    }

    // ------------------------------------------------------------------ nothing missing

    [TestMethod]
    public void Plan_AllCapabilitiesPresent_ReturnsTheSameListInstanceAndNoEntries()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(WithEffects());
        builder.PushLayer(Blending(isolated: true));
        Fill(builder);
        builder.PopLayer();
        builder.PopLayer();
        builder.BeginTag(builder.AddTag(new object()));
        builder.EndTag();
        DisplayList list = builder.Build();

        FallbackPlan plan = FallbackPlanner.Plan(list, All);

        Assert.IsTrue(plan.IsEmpty);
        Assert.AreEqual(0, plan.Count);
        Assert.AreSame(list, plan.List);
        Assert.AreEqual(All, plan.Capabilities);
        Assert.AreEqual(BackendCapabilities.None, plan.AffectedCapabilities);
        Assert.AreEqual("FallbackPlan: none", plan.ToString());
    }

    [TestMethod]
    public void Plan_PageWithOnlyPlainContent_IsEmptyForABackendWithNoCapabilities()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);
        builder.PushClip(builder.AddPath(BuilderFixtures.Triangle));
        builder.StrokePath(builder.AddPath(BuilderFixtures.Square), builder.AddStroke(BuilderFixtures.Thin), builder.AddPaint(BuilderFixtures.Blue));
        builder.PopClip();
        builder.PushLayer(Plain());
        Fill(builder);
        builder.PopLayer();
        DisplayList list = builder.Build();

        FallbackPlan plan = FallbackPlanner.Plan(list, BackendCapabilities.None);

        Assert.IsTrue(plan.IsEmpty);
        Assert.AreSame(list, plan.List);
    }

    [TestMethod]
    public void Plan_EmptyPage_IsEmpty()
    {
        DisplayList list = NewBuilder().Build();

        Assert.IsTrue(FallbackPlanner.Plan(list, BackendCapabilities.None).IsEmpty);
    }

    [TestMethod]
    public void Plan_NullList_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FallbackPlanner.Plan(null!, All));
    }

    // ------------------------------------------------------------------ one fixture per capability

    [TestMethod]
    public void Plan_LayerWithEffects_NeedsAnIslandOverTheWholeLayer()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(WithEffects());
        Fill(builder);
        builder.PopLayer();
        DisplayList list = builder.Build();

        FallbackPlan plan = FallbackPlanner.Plan(list, Lacking(BackendCapabilities.Effects));

        AssertPlan(plan, Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland));
        Assert.AreSame(list, plan.List);
        Assert.AreEqual(BackendCapabilities.Effects, plan.AffectedCapabilities);
        Assert.IsTrue(plan[0].IsScope);
    }

    [TestMethod]
    public void Plan_LayerWithAnEmptyEffectStack_NeedsNothing()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(0.5f, effects: EffectStack.Empty));
        Fill(builder);
        builder.PopLayer();

        Assert.IsTrue(FallbackPlanner.Plan(builder.Build(), BackendCapabilities.None).IsEmpty);
    }

    [TestMethod]
    [DataRow(BlendMode.Multiply)]
    [DataRow(BlendMode.Screen)]
    [DataRow(BlendMode.Luminosity)]
    public void Plan_LayerWithABlendMode_NeedsAnIslandWithItsBackdrop(BlendMode blend)
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);
        builder.PushLayer(new LayerParams(1f, blend));
        Fill(builder);
        builder.PopLayer();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.BlendModes));

        AssertPlan(plan, Entry(1, 3, BackendCapabilities.BlendModes, FallbackRule.BackdropIsland));
    }

    [TestMethod]
    public void Plan_LayerWithASoftMask_NeedsAnIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder maskContent = builder.BeginSubList();
        Fill(maskContent);
        SubListId mask = maskContent.EndSubList();
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(mask)));
        Fill(builder);
        builder.PopLayer();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.SoftMasks));

        AssertPlan(plan, Entry(0, 2, BackendCapabilities.SoftMasks, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_RectGradientFill_NeedsAFillIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);
        Fill(builder, new RectGradientPaint(new RectangleF(2f, 2f, 4f, 4f), new RectangleF(0f, 0f, 8f, 8f), Stops()));

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.RectGradients));

        AssertPlan(plan, Entry(1, 1, BackendCapabilities.RectGradients, FallbackRule.FillIsland));
        Assert.IsFalse(plan[0].IsScope);
    }

    [TestMethod]
    public void Plan_ShapeGradientFillAndStroke_NeedAFillIslandEach()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        PaintId paint = builder.AddPaint(new ShapeGradientPaint(square, new RectangleF(2f, 2f, 4f, 4f), Stops()));
        builder.FillPath(square, paint);
        builder.StrokePath(square, builder.AddStroke(BuilderFixtures.Thin), paint);

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.ShapeGradients));

        AssertPlan(
            plan,
            Entry(0, 0, BackendCapabilities.ShapeGradients, FallbackRule.FillIsland),
            Entry(1, 1, BackendCapabilities.ShapeGradients, FallbackRule.FillIsland));
    }

    [TestMethod]
    public void Plan_GradientCapabilities_AreIndependent()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        builder.FillPath(square, builder.AddPaint(new RectGradientPaint(new RectangleF(2f, 2f, 4f, 4f), new RectangleF(0f, 0f, 8f, 8f), Stops())));
        builder.FillPath(square, builder.AddPaint(new ShapeGradientPaint(square, new RectangleF(2f, 2f, 4f, 4f), Stops())));
        DisplayList list = builder.Build();

        AssertPlan(
            FallbackPlanner.Plan(list, Lacking(BackendCapabilities.ShapeGradients)),
            Entry(1, 1, BackendCapabilities.ShapeGradients, FallbackRule.FillIsland));
        AssertPlan(
            FallbackPlanner.Plan(list, Lacking(BackendCapabilities.RectGradients)),
            Entry(0, 0, BackendCapabilities.RectGradients, FallbackRule.FillIsland));
    }

    [TestMethod]
    public void Plan_PatternPaint_NeedsTileExpansionAndItsTileContentIsAnalyzed()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushLayer(WithEffects());
        Fill(tile);
        tile.PopLayer();
        SubListId tileId = tile.EndSubList();
        Fill(builder, PatternPaint.FromSubList(tileId, new RectangleF(0f, 0f, 4f, 4f)));

        BackendCapabilities backend = All & ~BackendCapabilities.PatternPaint & ~BackendCapabilities.Effects;
        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), backend);

        AssertPlan(
            plan,
            Entry(0, 0, BackendCapabilities.PatternPaint, FallbackRule.TileExpansion),
            Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland, subList: 0));
    }

    // A vector image is drawn as the sub-list of its content, whichever command or paint shows it.
    [TestMethod]
    [DataRow("draw")]
    [DataRow("paint")]
    [DataRow("tile")]
    public void Plan_VectorImage_HasItsContentAnalyzed(string use)
    {
        DisplayListBuilder builder = NewBuilder();
        SubListId content = GlowSubList(builder);
        ImageId image = builder.AddImage(ImageResource.CreateVector(BlobId.Compute([1]), ImageFormat.Svg, content, new SizeF(8f, 8f)));
        switch (use)
        {
            case "draw":
                builder.DrawImage(image, new Matrix3x2(8f, 0f, 0f, 8f, 0f, 0f), new RectangleF(0f, 0f, 1f, 1f));
                break;
            case "paint":
                Fill(builder, new ImagePaint(image));
                break;
            default:
                Fill(builder, PatternPaint.FromImage(image, new RectangleF(0f, 0f, 4f, 4f)));
                break;
        }

        DisplayList list = builder.Build();
        AssertPlan(FallbackPlanner.Plan(list, Lacking(BackendCapabilities.Effects)), Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland, subList: 0));
        Assert.IsTrue(FallbackPlanner.Plan(list, All).IsEmpty);
    }

    [TestMethod]
    public void Plan_ImageTiling_OnlyForATileModeOtherThanNone()
    {
        DisplayListBuilder builder = NewBuilder();
        ImageId image = builder.AddImage(new object());
        Fill(builder, new ImagePaint(image));
        Fill(builder, new ImagePaint(image, ImageTileMode.Tile));
        Fill(builder, new ImagePaint(image, ImageTileMode.FlipXY));

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.ImageTiling));

        AssertPlan(
            plan,
            Entry(1, 1, BackendCapabilities.ImageTiling, FallbackRule.TileExpansion),
            Entry(2, 2, BackendCapabilities.ImageTiling, FallbackRule.TileExpansion));
    }

    [TestMethod]
    public void Plan_GlyphRunAndGlyphClip_NeedOutlines()
    {
        DisplayListBuilder builder = NewBuilder();
        GlyphRunId run = builder.AddGlyphRun(new object());
        builder.DrawGlyphRun(run, builder.AddPaint(BuilderFixtures.Red));
        builder.PushClipGlyphs(run);
        Fill(builder);
        builder.PopClip();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.TextAsGlyphs));

        AssertPlan(
            plan,
            Entry(0, 0, BackendCapabilities.TextAsGlyphs, FallbackRule.GlyphOutlines),
            Entry(1, 3, BackendCapabilities.TextAsGlyphs, FallbackRule.GlyphOutlines));
    }

    [TestMethod]
    public void Plan_GlyphRunWithAGradientPaintAndStroke_NeedsTheTextAndThePaintFallbacks()
    {
        DisplayListBuilder builder = NewBuilder();
        PathId square = builder.AddPath(BuilderFixtures.Square);
        GlyphRunId run = builder.AddGlyphRun(new object());
        PaintId fill = builder.AddPaint(new ShapeGradientPaint(square, new RectangleF(2f, 2f, 4f, 4f), Stops()));
        PaintId stroke = builder.AddPaint(PatternPaint.FromImage(builder.AddImage(new object()), new RectangleF(0f, 0f, 4f, 4f)));
        builder.DrawGlyphRun(run, fill, builder.AddStroke(BuilderFixtures.Thin), stroke);

        BackendCapabilities lacking = All & ~(BackendCapabilities.TextAsGlyphs | BackendCapabilities.ShapeGradients | BackendCapabilities.PatternPaint);
        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), lacking);

        AssertPlan(
            plan,
            Entry(0, 0, BackendCapabilities.ShapeGradients, FallbackRule.FillIsland),
            Entry(0, 0, BackendCapabilities.PatternPaint, FallbackRule.TileExpansion),
            Entry(0, 0, BackendCapabilities.TextAsGlyphs, FallbackRule.GlyphOutlines));
    }

    [TestMethod]
    public void Plan_TagsAndArtifacts_AreIgnoredWithoutStructureTags()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.BeginTag(builder.AddTag(new object()));
        Fill(builder);
        builder.EndTag();
        builder.BeginArtifact(PowerSharp.Graphics.Commands.ArtifactKind.Background);
        Fill(builder);
        builder.EndArtifact();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.StructureTags));

        AssertPlan(
            plan,
            Entry(0, 2, BackendCapabilities.StructureTags, FallbackRule.Ignore),
            Entry(3, 5, BackendCapabilities.StructureTags, FallbackRule.Ignore));
    }

    [TestMethod]
    public void Plan_Link_IsIgnoredWithoutLinks()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);
        builder.Link(builder.AddPath(BuilderFixtures.Square), builder.AddLink(new object()));

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Links));

        AssertPlan(plan, Entry(1, 1, BackendCapabilities.Links, FallbackRule.Ignore));
    }

    [TestMethod]
    public void Plan_CapabilityThatTheBackendHas_NeedsNoEntry()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply, effects: EffectStack.Create(new GlowEffect(s_color, 4f))));
        Fill(builder);
        builder.PopLayer();
        DisplayList list = builder.Build();

        AssertPlan(
            FallbackPlanner.Plan(list, BackendCapabilities.Effects),
            Entry(0, 2, BackendCapabilities.BlendModes, FallbackRule.BackdropIsland));
        AssertPlan(
            FallbackPlanner.Plan(list, BackendCapabilities.BlendModes),
            Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland));
        Assert.IsTrue(FallbackPlanner.Plan(list, BackendCapabilities.BlendModes | BackendCapabilities.Effects).IsEmpty);
    }

    // ------------------------------------------------------------------ several capabilities, nesting

    [TestMethod]
    public void Plan_LayerNeedingSeveralCapabilities_HasOneEntryEachInCapabilityOrder()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder maskContent = builder.BeginSubList();
        Fill(maskContent);
        SubListId mask = maskContent.EndSubList();
        builder.PushLayer(new LayerParams(
            1f,
            BlendMode.Screen,
            isolated: false,
            mask: SoftMask.CreateLuminosity(mask),
            effects: EffectStack.Create(new GlowEffect(s_color, 4f))));
        Fill(builder);
        builder.PopLayer();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), BackendCapabilities.None);

        AssertPlan(
            plan,
            Entry(0, 2, BackendCapabilities.BlendModes, FallbackRule.BackdropIsland),
            Entry(0, 2, BackendCapabilities.SoftMasks, FallbackRule.LayerIsland),
            Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland));
        Assert.AreEqual(BackendCapabilities.BlendModes | BackendCapabilities.SoftMasks | BackendCapabilities.Effects, plan.AffectedCapabilities);
        Assert.AreEqual(1, plan.CountOf(BackendCapabilities.SoftMasks));
        Assert.AreEqual(3, plan.CountOf(BackendCapabilities.BlendModes | BackendCapabilities.SoftMasks | BackendCapabilities.Effects));
        Assert.AreEqual(0, plan.CountOf(BackendCapabilities.Links));
    }

    [TestMethod]
    public void Plan_NestedConstructs_AreAllListedWithTheirOwnRanges()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Blending());           // 0
        Fill(builder);                           // 1
        builder.PushLayer(WithEffects());        // 2
        builder.BeginTag(builder.AddTag(new object())); // 3
        Fill(builder);                           // 4
        builder.EndTag();                        // 5
        builder.PopLayer();                      // 6
        builder.PopLayer();                      // 7
        Fill(builder, new RectGradientPaint(new RectangleF(2f, 2f, 4f, 4f), new RectangleF(0f, 0f, 8f, 8f), Stops())); // 8

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), BackendCapabilities.None);

        AssertPlan(
            plan,
            Entry(0, 7, BackendCapabilities.BlendModes, FallbackRule.BackdropIsland),
            Entry(2, 6, BackendCapabilities.Effects, FallbackRule.LayerIsland),
            Entry(3, 5, BackendCapabilities.StructureTags, FallbackRule.Ignore),
            Entry(8, 8, BackendCapabilities.RectGradients, FallbackRule.FillIsland));
    }

    [TestMethod]
    public void Plan_SiblingLayers_GetTheirOwnClosingIndices()
    {
        DisplayListBuilder builder = NewBuilder();
        for (int i = 0; i < 3; i++)
        {
            builder.PushLayer(WithEffects());
            Fill(builder);
            builder.PopLayer();
        }

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Effects));

        AssertPlan(
            plan,
            Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland),
            Entry(3, 5, BackendCapabilities.Effects, FallbackRule.LayerIsland),
            Entry(6, 8, BackendCapabilities.Effects, FallbackRule.LayerIsland));
    }

    // ------------------------------------------------------------------ isolation

    [TestMethod]
    public void Plan_IsolatedLayerWithoutBlendingContent_NeedsNoIsolation()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true));
        Fill(builder);
        builder.PopLayer();

        Assert.IsTrue(FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Isolation)).IsEmpty);
    }

    [TestMethod]
    public void Plan_IsolatedLayerWithABlendingLayerInside_NeedsAnIsland()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.PushLayer(Blending());            // 1
        Fill(builder);                            // 2
        builder.PopLayer();                       // 3
        builder.PopLayer();                       // 4

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Isolation));

        AssertPlan(plan, Entry(0, 4, BackendCapabilities.Isolation, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_BlendReachingThroughANonIsolatedGroup_NeedsIsolationOfTheOuterGroup()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.PushLayer(Plain());               // 1
        builder.PushLayer(Blending());            // 2
        Fill(builder);                            // 3
        builder.PopLayer();                       // 4
        builder.PopLayer();                       // 5
        builder.PopLayer();                       // 6

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Isolation));

        AssertPlan(plan, Entry(0, 6, BackendCapabilities.Isolation, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_BlendInsideAnInnerIsolatedGroup_NeedsOnlyTheInnerGroupIsolated()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.PushLayer(Plain(isolated: true)); // 1
        builder.PushLayer(Blending());            // 2
        Fill(builder);                            // 3
        builder.PopLayer();                       // 4
        builder.PopLayer();                       // 5
        builder.PopLayer();                       // 6

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Isolation));

        AssertPlan(plan, Entry(1, 5, BackendCapabilities.Isolation, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_BlendOutsideAnyIsolatedGroup_NeedsNoIsolation()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Blending());
        Fill(builder);
        builder.PopLayer();
        builder.PushLayer(Plain(isolated: true));
        Fill(builder);
        builder.PopLayer();

        Assert.IsTrue(FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Isolation)).IsEmpty);
    }

    [TestMethod]
    public void Plan_BlendInASubListDrawnInsideAnIsolatedGroup_NeedsIsolation()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder inner = builder.BeginSubList();
        inner.PushLayer(Blending());
        Fill(inner);
        inner.PopLayer();
        SubListId innerId = inner.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.DrawList(innerId);
        SubListId outerId = outer.EndSubList();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.DrawList(outerId);                // 1
        builder.PopLayer();                       // 2

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Isolation));

        AssertPlan(plan, Entry(0, 2, BackendCapabilities.Isolation, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_IsolationAndBlendModesBothMissing_ListsBothInPageOrder()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.PushLayer(Blending());            // 1
        Fill(builder);                            // 2
        builder.PopLayer();                       // 3
        builder.PopLayer();                       // 4

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), All & ~(BackendCapabilities.Isolation | BackendCapabilities.BlendModes));

        AssertPlan(
            plan,
            Entry(0, 4, BackendCapabilities.Isolation, FallbackRule.LayerIsland),
            Entry(1, 3, BackendCapabilities.BlendModes, FallbackRule.BackdropIsland));
    }

    // ------------------------------------------------------------------ sub-lists

    [TestMethod]
    public void Plan_SubListDrawnTwice_IsAnalyzedOnceWithTheSubListInTheEntry()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);
        SubListId glow = GlowSubList(builder);
        builder.DrawList(glow);
        builder.DrawList(glow, Matrix3x2.CreateTranslation(20f, 0f));

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Effects));

        AssertPlan(plan, Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland, subList: glow.Index));
        Assert.AreEqual(glow, plan[0].SubList);
    }

    [TestMethod]
    public void Plan_SubListThatNothingDraws_IsNotAnalyzed()
    {
        DisplayListBuilder builder = NewBuilder();
        GlowSubList(builder);
        Fill(builder);

        Assert.IsTrue(FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Effects)).IsEmpty);
    }

    [TestMethod]
    public void Plan_NestedSubLists_ListPageEntriesFirstThenSubListsByID()
    {
        DisplayListBuilder builder = NewBuilder();
        SubListId first = GlowSubList(builder);                // 0
        DisplayListBuilder second = builder.BeginSubList();
        second.PushLayer(WithEffects());
        second.DrawList(first);
        second.PopLayer();
        SubListId secondId = second.EndSubList();              // 1
        builder.DrawList(secondId);                            // 0
        builder.PushLayer(WithEffects());                      // 1
        Fill(builder);
        builder.PopLayer();                                    // 3

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.Effects));

        AssertPlan(
            plan,
            Entry(1, 3, BackendCapabilities.Effects, FallbackRule.LayerIsland),
            Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland, subList: 0),
            Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland, subList: 1));
    }

    [TestMethod]
    public void Plan_SoftMaskContent_IsAnalyzed()
    {
        DisplayListBuilder builder = NewBuilder();
        SubListId maskContent = GlowSubList(builder);
        builder.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(maskContent)));
        Fill(builder);
        builder.PopLayer();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), BackendCapabilities.SoftMasks);

        AssertPlan(plan, Entry(0, 2, BackendCapabilities.Effects, FallbackRule.LayerIsland, subList: 0));
    }

    // ------------------------------------------------------------------ determinism and shape of the result

    [TestMethod]
    public void Plan_SameListAndCapabilities_GiveEqualPlans()
    {
        DisplayListBuilder builder = NewBuilder();
        SubListId glow = GlowSubList(builder);
        builder.PushLayer(Blending(isolated: true));
        builder.DrawList(glow);
        builder.PopLayer();
        Fill(builder, new RectGradientPaint(new RectangleF(2f, 2f, 4f, 4f), new RectangleF(0f, 0f, 8f, 8f), Stops()));
        DisplayList list = builder.Build();

        FallbackPlan one = FallbackPlanner.Plan(list, BackendCapabilities.None);
        FallbackPlan two = FallbackPlanner.Plan(list, BackendCapabilities.None);

        CollectionAssert.AreEqual(one.Entries.ToArray(), two.Entries.ToArray());
        Assert.AreEqual(3, one.Count);
        for (int i = 1; i < one.Count; i++)
        {
            Assert.IsLessThanOrEqualTo(0, FallbackEntry.Compare(one[i - 1], one[i]), "The entries are not in plan order.");
        }
    }

    [TestMethod]
    public void Plan_UnknownCapabilityBits_AreIgnored()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(WithEffects());
        Fill(builder);
        builder.PopLayer();
        DisplayList list = builder.Build();

        Assert.IsTrue(FallbackPlanner.Plan(list, (BackendCapabilities)0x7FFF_FFFF).IsEmpty);
    }

    [TestMethod]
    public void Indexer_OutOfRange_Throws()
    {
        FallbackPlan plan = FallbackPlanner.Plan(NewBuilder().Build(), All);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plan[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plan[-1]);
    }

    [TestMethod]
    public void ToString_NamesTheCountAndTheCapabilities()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(WithEffects());
        Fill(builder);
        builder.PopLayer();

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), BackendCapabilities.None);

        Assert.AreEqual("FallbackPlan: 1 fallbacks (Effects)", plan.ToString());
        Assert.AreEqual("Effects at 0..2: LayerIsland", plan[0].ToString());
    }

    [TestMethod]
    public void Entry_ToString_NamesTheSubListAndASingleCommand()
    {
        Assert.AreEqual("Links at sub-list 2, 4: Ignore", Entry(4, 4, BackendCapabilities.Links, FallbackRule.Ignore, subList: 2).ToString());
    }

    // ------------------------------------------------------------------ sweep gradients (FR-DLS-079)

    private static SweepGradientPaint Sweep()
    {
        return new SweepGradientPaint(new PointF(0.5f, 0.5f), 0f, MathF.PI, Stops());
    }

    private static GlyphRun Run()
    {
        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            10f,
            new uint[2],
            GlyphPositions.FromAdvances([6f, 6f]),
            new PointF(10f, 10f),
            GlyphOrientation.Horizontal,
            0,
            null,
            "xx",
            [new GlyphCluster(0, 1), new GlyphCluster(1, 1)],
            new VerticalGlyphForm[2]);
    }

    [TestMethod]
    public void Plan_SweepGradientFill_NeedsAFillIslandOnlyWithoutTheCapability()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);                 // 0
        Fill(builder, Sweep());        // 1
        DisplayList list = builder.Build();

        AssertPlan(FallbackPlanner.Plan(list, Lacking(BackendCapabilities.SweepGradients)), Entry(1, 1, BackendCapabilities.SweepGradients, FallbackRule.FillIsland));
        FallbackPlan complete = FallbackPlanner.Plan(list, All);
        Assert.IsTrue(complete.IsEmpty);
        Assert.AreSame(list, complete.List);
    }

    [TestMethod]
    public void Plan_SweepGradientStrokeAndGlyphPaint_AreFillIslandsToo()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.StrokePath(builder.AddPath(BuilderFixtures.Square), builder.AddStroke(BuilderFixtures.Thin), builder.AddPaint(Sweep())); // 0
        builder.DrawGlyphRun(builder.AddGlyphRun(Run()), builder.AddPaint(Sweep()));                                       // 1

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.SweepGradients));

        AssertPlan(plan, Entry(0, 0, BackendCapabilities.SweepGradients, FallbackRule.FillIsland), Entry(1, 1, BackendCapabilities.SweepGradients, FallbackRule.FillIsland));
    }

    [TestMethod]
    public void Plan_SweepGradientInASubList_IsFoundWhereTheSubListIsDrawn()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        Fill(sub);
        Fill(sub, Sweep());
        SubListId id = sub.EndSubList();
        builder.DrawList(id);

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.SweepGradients));

        AssertPlan(plan, Entry(1, 1, BackendCapabilities.SweepGradients, FallbackRule.FillIsland, subList: 0));
    }

    [TestMethod]
    public void Plan_SweepGradientBackendThatLacksOtherCapabilities_DoesNotListTheGradient()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder, Sweep());

        Assert.IsTrue(FallbackPlanner.Plan(builder.Build(), Lacking(BackendCapabilities.ShapeGradients | BackendCapabilities.RectGradients)).IsEmpty);
    }

    // ------------------------------------------------------------------ composite operators (FR-DLS-079)

    private static LayerParams Compositing(CompositeOperator composite = CompositeOperator.SourceIn, bool isolated = false)
    {
        return new LayerParams(1f, BlendMode.Normal, isolated, composite: composite);
    }

    private static BackendCapabilities NoOperators => Lacking(BackendCapabilities.CompositeOperators);

    [TestMethod]
    public void Plan_EveryOperatorOtherThanSourceOver_NeedsTheFallbackAndSourceOverDoesNot()
    {
        foreach (CompositeOperator composite in Enum.GetValues<CompositeOperator>())
        {
            DisplayListBuilder builder = NewBuilder();
            builder.PushLayer(Compositing(composite)); // 0
            Fill(builder);                             // 1
            builder.PopLayer();                        // 2

            FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

            if (composite == CompositeOperator.SourceOver)
            {
                Assert.IsTrue(plan.IsEmpty, composite.ToString());
            }
            else
            {
                AssertPlan(plan, Entry(0, 2, BackendCapabilities.CompositeOperators, FallbackRule.BackdropIsland));
            }
        }
    }

    [TestMethod]
    public void Plan_OperatorInAnIsolatedGroup_ListsTheGroup()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        Fill(builder);                            // 1
        builder.PushLayer(Compositing());         // 2
        Fill(builder);                            // 3
        builder.PopLayer();                       // 4
        builder.PopLayer();                       // 5

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(0, 5, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_OperatorBelowANonIsolatedGroup_ListsTheNearestIsolatedAncestor()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.PushLayer(Plain());               // 1
        builder.PushTransform(Matrix3x2.CreateTranslation(1f, 2f)); // 2
        builder.PushLayer(Compositing());         // 3
        Fill(builder);                            // 4
        builder.PopLayer();                       // 5
        builder.PopTransform();                   // 6
        builder.PopLayer();                       // 7
        builder.PopLayer();                       // 8

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(0, 8, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_OperatorInNestedIsolatedGroups_ListsOnlyTheInnerGroup()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.PushLayer(Plain(isolated: true)); // 1
        builder.PushLayer(Compositing());         // 2
        Fill(builder);                            // 3
        builder.PopLayer();                       // 4
        builder.PopLayer();                       // 5
        builder.PopLayer();                       // 6

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(1, 5, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_SeveralOperatorsInOneGroup_ListTheGroupOnce()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true));                    // 0
        builder.PushLayer(Compositing(CompositeOperator.SourceIn));  // 1
        Fill(builder);                                               // 2
        builder.PopLayer();                                          // 3
        builder.PushLayer(Compositing(CompositeOperator.Xor));       // 4
        Fill(builder);                                               // 5
        builder.PopLayer();                                          // 6
        builder.PopLayer();                                          // 7

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(0, 7, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_OperatorWithoutAnIsolatedAncestor_ListsTheLayerForItsBackdrop()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder);                           // 0
        builder.PushLayer(Plain());              // 1
        builder.PushLayer(Compositing());        // 2
        Fill(builder);                           // 3
        builder.PopLayer();                      // 4
        builder.PopLayer();                      // 5

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(2, 4, BackendCapabilities.CompositeOperators, FallbackRule.BackdropIsland));
    }

    [TestMethod]
    public void Plan_IsolatedLayerWithAnOperator_IsNotItsOwnIsolatedAncestor()
    {
        // The operator of an isolated layer composites the group result with what lies under the group.
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Compositing(isolated: true)); // 0
        Fill(builder);                                  // 1
        builder.PopLayer();                             // 2

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(0, 2, BackendCapabilities.CompositeOperators, FallbackRule.BackdropIsland));
    }

    [TestMethod]
    public void Plan_IsolatedLayerWithAnOperatorInsideAnIsolatedGroup_ListsTheOuterGroup()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Plain(isolated: true));       // 0
        builder.PushLayer(Compositing(isolated: true)); // 1
        Fill(builder);                                  // 2
        builder.PopLayer();                             // 3
        builder.PopLayer();                             // 4

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(0, 4, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland));
    }

    [TestMethod]
    public void Plan_OperatorInASubListDrawnInsideAnIsolatedGroup_ListsTheGroupAndTheSubListLayer()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(Compositing()); // 0
        Fill(sub);                    // 1
        sub.PopLayer();               // 2
        SubListId id = sub.EndSubList();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.DrawList(id);                     // 1
        builder.PopLayer();                       // 2

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        // The group on the page is the island; the sub-list alone has no isolated group, so its layer is listed for its backdrop.
        AssertPlan(
            plan,
            Entry(0, 2, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland),
            Entry(0, 2, BackendCapabilities.CompositeOperators, FallbackRule.BackdropIsland, subList: 0));
    }

    [TestMethod]
    public void Plan_OperatorInsideAnIsolatedGroupOfASubList_DoesNotReachTheGroupThatDrawsIt()
    {
        DisplayListBuilder builder = NewBuilder();
        DisplayListBuilder sub = builder.BeginSubList();
        sub.PushLayer(Plain(isolated: true)); // 0
        sub.PushLayer(Compositing());         // 1
        Fill(sub);                            // 2
        sub.PopLayer();                       // 3
        sub.PopLayer();                       // 4
        SubListId id = sub.EndSubList();
        DisplayListBuilder outer = builder.BeginSubList();
        outer.DrawList(id);
        SubListId outerId = outer.EndSubList();
        builder.PushLayer(Plain(isolated: true)); // 0
        builder.DrawList(outerId);                // 1
        builder.PopLayer();                       // 2

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), NoOperators);

        AssertPlan(plan, Entry(0, 4, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland, subList: 0));
    }

    [TestMethod]
    public void Plan_OperatorMissingNextToOtherMissingCapabilities_ListsEachInPageOrder()
    {
        DisplayListBuilder builder = NewBuilder();
        Fill(builder, Sweep());                   // 0
        builder.PushLayer(Plain(isolated: true)); // 1
        builder.PushLayer(Compositing());         // 2
        Fill(builder, Sweep());                   // 3
        builder.PopLayer();                       // 4
        builder.PopLayer();                       // 5

        FallbackPlan plan = FallbackPlanner.Plan(builder.Build(), All & ~(BackendCapabilities.CompositeOperators | BackendCapabilities.SweepGradients));

        AssertPlan(
            plan,
            Entry(0, 0, BackendCapabilities.SweepGradients, FallbackRule.FillIsland),
            Entry(1, 5, BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland),
            Entry(3, 3, BackendCapabilities.SweepGradients, FallbackRule.FillIsland));
        Assert.AreEqual(BackendCapabilities.SweepGradients | BackendCapabilities.CompositeOperators, plan.AffectedCapabilities);
    }

    [TestMethod]
    public void Plan_OperatorWithTheCapability_IsEmpty()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(Compositing(CompositeOperator.PlusLighter));
        Fill(builder, Sweep());
        builder.PopLayer();
        DisplayList list = builder.Build();

        FallbackPlan plan = FallbackPlanner.Plan(list, All);

        Assert.IsTrue(plan.IsEmpty);
        Assert.AreSame(list, plan.List);
    }

    // ------------------------------------------------------------------ the new fallbacks on a backend (recording backend)

    private static readonly SizeF s_wide = new(200f, 100f);

    private static DisplayListBuilder NewWideBuilder()
    {
        return new DisplayListBuilder(s_wide);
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
        builder.FillPath(builder.AddPath(Rect(x, y, width, height)), builder.AddPaint(paint ?? BuilderFixtures.Red));
    }

    // The bounds of a rectangle snapped outward to the pixel grid at 300 DPI anchored at the page origin, in double arithmetic.
    private static RectangleF Snapped(double x, double y, double width, double height)
    {
        const double Dpi = 300.0;
        double left = Math.Floor(x * Dpi / 72.0) * 72.0 / Dpi;
        double top = Math.Floor(y * Dpi / 72.0) * 72.0 / Dpi;
        double right = Math.Ceiling((x + width) * Dpi / 72.0) * 72.0 / Dpi;
        double bottom = Math.Ceiling((y + height) * Dpi / 72.0) * 72.0 / Dpi;
        return new RectangleF((float)left, (float)top, (float)(right - left), (float)(bottom - top));
    }

    private static DisplayList RenderOn(BackendCapabilities capabilities, DisplayList page)
    {
        var backend = new RecordingBackend(capabilities);
        BackendRunner.Render(backend, [page], null, CancellationToken.None);
        Assert.HasCount(1, backend.Pages);
        return backend.Pages[0];
    }

    private static Opcode[] Opcodes(DisplayList list)
    {
        var opcodes = new Opcode[list.CommandCount];
        for (int i = 0; i < opcodes.Length; i++)
        {
            opcodes[i] = list.Commands[i].Opcode;
        }

        return opcodes;
    }

    private static IslandImageResource IslandAt(DisplayList list, int index)
    {
        object image = list.Resources.Images[list.Commands[index].AsDrawImage(list.Payloads).Image];
        Assert.IsInstanceOfType<IslandImageResource>(image);
        return (IslandImageResource)image;
    }

    private static void AssertBounds(RectangleF expected, RectangleF actual)
    {
        Assert.AreEqual(expected.X, actual.X, 1e-3f, "X of " + actual);
        Assert.AreEqual(expected.Y, actual.Y, 1e-3f, "Y of " + actual);
        Assert.AreEqual(expected.Width, actual.Width, 1e-3f, "Width of " + actual);
        Assert.AreEqual(expected.Height, actual.Height, 1e-3f, "Height of " + actual);
    }

    [TestMethod]
    public void Backend_WithoutSweepGradients_GetsTheFillAsAnIslandAndKeepsTheOutlineVector()
    {
        DisplayListBuilder builder = NewWideBuilder();
        FillRect(builder, 0f, 0f, 5f, 5f);                              // 0
        PathId shape = builder.AddPath(Rect(10.1f, 20.3f, 50f, 30f));
        builder.FillPath(shape, builder.AddPaint(Sweep()));             // 1
        builder.StrokePath(shape, builder.AddStroke(BuilderFixtures.Thin), builder.AddPaint(BuilderFixtures.Blue)); // 2
        DisplayList page = builder.Build();

        DisplayList received = RenderOn(Lacking(BackendCapabilities.SweepGradients), page);

        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.DrawImage, Opcode.StrokePath }, Opcodes(received));
        IslandImageResource island = IslandAt(received, 1);
        Assert.AreEqual(BackendCapabilities.SweepGradients, island.Capabilities);
        Assert.AreEqual(IslandBackground.Transparent, island.Request.Background);
        Assert.AreSame(page, island.Request.Page);
        Assert.AreEqual(1, island.Request.FirstCommand);
        Assert.AreEqual(1, island.Request.CommandCount);
        AssertBounds(Snapped(10.1, 20.3, 50.0, 30.0), island.Bounds);
        for (int i = 0; i < received.Resources.PaintCount; i++)
        {
            Assert.AreNotEqual(PaintKind.SweepGradient, received.Resources.Paints[new PaintId(i)].Kind);
        }
    }

    [TestMethod]
    public void Backend_WithSweepGradients_ReceivesThePageItself()
    {
        DisplayListBuilder builder = NewWideBuilder();
        builder.FillPath(builder.AddPath(Rect(10f, 10f, 50f, 30f)), builder.AddPaint(Sweep()));
        DisplayList page = builder.Build();

        Assert.AreSame(page, RenderOn(All, page));
    }

    [TestMethod]
    public void Backend_WithoutOperators_GetsTheIsolatedGroupAsOneIslandWithoutBackdrop()
    {
        DisplayListBuilder builder = NewWideBuilder();
        FillRect(builder, 0f, 0f, 200f, 100f, BuilderFixtures.Blue);   // 0, outside the group: stays vector
        builder.PushLayer(Plain(isolated: true));                      // 1
        FillRect(builder, 10f, 10f, 40f, 40f);                         // 2
        builder.PushLayer(Compositing(CompositeOperator.SourceIn));    // 3
        FillRect(builder, 30f, 30f, 40f, 40f);                         // 4
        builder.PopLayer();                                            // 5
        builder.PopLayer();                                            // 6
        DisplayList page = builder.Build();

        DisplayList received = RenderOn(NoOperators, page);

        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.DrawImage }, Opcodes(received));
        IslandImageResource island = IslandAt(received, 1);
        Assert.AreEqual(BackendCapabilities.CompositeOperators, island.Capabilities);
        Assert.AreEqual(IslandBackground.Transparent, island.Request.Background);
        Assert.AreEqual(1, island.Request.FirstCommand);
        Assert.AreEqual(6, island.Request.CommandCount);
        AssertBounds(Snapped(10.0, 10.0, 60.0, 60.0), island.Bounds);
        Assert.AreEqual(IslandBounds.ForCommand(page, 1, false, null, ResourceLimits.Server.MaxRasterIslandPixels).Bounds, island.Bounds);
    }

    [TestMethod]
    public void Backend_WithoutOperators_GetsALayerWithoutAnIsolatedAncestorAsAnIslandWithItsBackdrop()
    {
        DisplayListBuilder builder = NewWideBuilder();
        FillRect(builder, 0f, 0f, 200f, 100f, BuilderFixtures.Blue);   // 0
        builder.PushLayer(Compositing(CompositeOperator.Xor));         // 1
        FillRect(builder, 30.5f, 30.5f, 40f, 40f);                     // 2
        builder.PopLayer();                                            // 3
        FillRect(builder, 150f, 10f, 10f, 10f);                        // 4
        DisplayList page = builder.Build();

        DisplayList received = RenderOn(NoOperators, page);

        // The backdrop under the layer is rendered into the island, and the commands that make it stay on the page.
        CollectionAssert.AreEqual(new[] { Opcode.FillPath, Opcode.DrawImage, Opcode.FillPath }, Opcodes(received));
        IslandImageResource island = IslandAt(received, 1);
        Assert.AreEqual(BackendCapabilities.CompositeOperators, island.Capabilities);
        Assert.AreEqual(IslandBackground.Backdrop, island.Request.Background);
        Assert.AreEqual(1, island.Request.FirstCommand);
        Assert.AreEqual(3, island.Request.CommandCount);
        AssertBounds(Snapped(30.5, 30.5, 40.0, 40.0), island.Bounds);
        var bounds = IslandBounds.ForCommand(page, 1, true, null, ResourceLimits.Server.MaxRasterIslandPixels);
        Assert.AreEqual(1, bounds.Backdrop.Length);
        Assert.AreEqual(0, bounds.Backdrop[0].FirstCommand);
    }

    [TestMethod]
    public void Backend_WithOperatorsButNotSweepGradients_RewritesOnlyTheSweepFill()
    {
        DisplayListBuilder builder = NewWideBuilder();
        builder.PushLayer(Compositing(CompositeOperator.DestinationOut)); // 0
        FillRect(builder, 10f, 10f, 40f, 40f);                            // 1
        builder.FillPath(builder.AddPath(Rect(60f, 10f, 40f, 40f)), builder.AddPaint(Sweep())); // 2
        builder.PopLayer();                                               // 3
        DisplayList page = builder.Build();

        DisplayList received = RenderOn(Lacking(BackendCapabilities.SweepGradients), page);

        // The operator is supported and stays on the layer, which stays vector; only the sweep fill inside it is an island.
        CollectionAssert.AreEqual(new[] { Opcode.PushLayer, Opcode.FillPath, Opcode.DrawImage, Opcode.PopLayer }, Opcodes(received));
        Assert.AreEqual(CompositeOperator.DestinationOut, received.Commands[0].AsPushLayer(received.Payloads).Parameters.Composite);
        Assert.AreEqual(BackendCapabilities.SweepGradients, IslandAt(received, 2).Capabilities);
        AssertBounds(Snapped(60.0, 10.0, 40.0, 40.0), IslandAt(received, 2).Bounds);
    }

    // ------------------------------------------------------------------ rules

    [TestMethod]
    [DataRow(BackendCapabilities.Effects, FallbackRule.LayerIsland)]
    [DataRow(BackendCapabilities.SoftMasks, FallbackRule.LayerIsland)]
    [DataRow(BackendCapabilities.Isolation, FallbackRule.LayerIsland)]
    [DataRow(BackendCapabilities.CompositeOperators, FallbackRule.LayerIsland)]
    [DataRow(BackendCapabilities.BlendModes, FallbackRule.BackdropIsland)]
    [DataRow(BackendCapabilities.RectGradients, FallbackRule.FillIsland)]
    [DataRow(BackendCapabilities.ShapeGradients, FallbackRule.FillIsland)]
    [DataRow(BackendCapabilities.SweepGradients, FallbackRule.FillIsland)]
    [DataRow(BackendCapabilities.PatternPaint, FallbackRule.TileExpansion)]
    [DataRow(BackendCapabilities.ImageTiling, FallbackRule.TileExpansion)]
    [DataRow(BackendCapabilities.TextAsGlyphs, FallbackRule.GlyphOutlines)]
    [DataRow(BackendCapabilities.Links, FallbackRule.Ignore)]
    [DataRow(BackendCapabilities.StructureTags, FallbackRule.Ignore)]
    public void RuleFor_FollowsSpecSection5_2(BackendCapabilities capability, FallbackRule expected)
    {
        Assert.AreEqual(expected, FallbackPlanner.RuleFor(capability));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(0x2000)]
    public void RuleFor_NotExactlyOneCapability_Throws(int value)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FallbackPlanner.RuleFor((BackendCapabilities)value));
    }

    // ------------------------------------------------------------------ cost

    [TestMethod]
    public void Plan_PageThatNeedsNothingTheBackendLacks_AllocatesOnlyThePlan()
    {
        DisplayListBuilder builder = NewBuilder();
        for (int i = 0; i < 40; i++)
        {
            builder.PushLayer(Plain(isolated: true));
            builder.PushTransform(Matrix3x2.CreateTranslation(i, 0f));
            Fill(builder);
            builder.PopTransform();
            builder.PopLayer();
        }

        DisplayList list = builder.Build();
        BackendCapabilities backend = Lacking(BackendCapabilities.Effects | BackendCapabilities.Isolation);
        Assert.IsTrue(FallbackPlanner.Plan(list, backend).IsEmpty); // warms up the array pool

        long before = GC.GetAllocatedBytesForCurrentThread();
        FallbackPlan plan = FallbackPlanner.Plan(list, backend);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.IsTrue(plan.IsEmpty);
        Assert.IsLessThanOrEqualTo(128L, allocated, "The analysis of a page without fallbacks allocated " + allocated + " bytes.");
    }

    // ------------------------------------------------------------------ the runner

    [TestMethod]
    public void Runner_GivesABackendThatLacksACapabilityThePageWithTheFallbackApplied()
    {
        DisplayListBuilder builder = NewBuilder();
        builder.PushLayer(WithEffects());
        Fill(builder);
        builder.PopLayer();
        DisplayList page = builder.Build();
        var backend = new PageCollector(BackendCapabilities.None);

        BackendRunner.Render(backend, [page], null, CancellationToken.None);

        // The layer with effects reaches the backend as one island image (T03.08.03).
        Assert.HasCount(1, backend.Pages);
        Assert.AreNotSame(page, backend.Pages[0]);
        Assert.AreEqual(1, backend.Pages[0].CommandCount);
        Assert.AreEqual(Opcode.DrawImage, backend.Pages[0].Commands[0].Opcode);
        Assert.IsInstanceOfType<IslandImageResource>(backend.Pages[0].Resources.Images[new ImageId(0)]);
    }

    private sealed class PageCollector : IDisplayListBackend
    {
        public PageCollector(BackendCapabilities capabilities)
        {
            Capabilities = capabilities;
        }

        public List<DisplayList> Pages { get; } = [];

        public BackendCapabilities Capabilities { get; }

        public void BeginDocument(DocumentInfo info)
        {
        }

        public void RenderPage(DisplayList page, CancellationToken ct)
        {
            Pages.Add(page);
        }

        public void EndDocument()
        {
        }
    }
}
