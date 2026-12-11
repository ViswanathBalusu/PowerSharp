// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tests.Building;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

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
