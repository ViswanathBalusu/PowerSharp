// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Building;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-015")]
[Requirement("FR-DLS-010")]
public sealed class SubListTests
{
    private static readonly RectangleF s_tile = new(0f, 0f, 4f, 4f);

    private static DisplayListBuilder NewBuilder()
    {
        return new DisplayListBuilder(BuilderFixtures.Page);
    }

    // Finishes a sub-list that holds one fill; when `inner` is given the sub-list draws it first, so its depth is one more.
    private static SubListId FinishChain(DisplayListBuilder page, SubListId? inner)
    {
        DisplayListBuilder sub = page.BeginSubList();
        if (inner is { } id)
        {
            sub.DrawList(id);
        }

        return sub.EndSubList();
    }

    // Finishes `count` sub-lists, each drawing the previous one; the sub-list at position i (counted from 1) has depth i.
    private static SubListId FinishChainOf(DisplayListBuilder page, int count)
    {
        SubListId? previous = null;
        for (int i = 0; i < count; i++)
        {
            previous = FinishChain(page, previous);
        }

        return previous!.Value;
    }

    [TestMethod]
    public void APathUsedInTheParentAndInASubListGetsOneId()
    {
        DisplayListBuilder page = NewBuilder();
        PathId path = page.AddPath(BuilderFixtures.Triangle);
        PaintId paint = page.AddPaint(BuilderFixtures.Red);
        page.FillPath(path, paint);

        DisplayListBuilder sub = page.BeginSubList();
        PathId inSub = sub.AddPath(BuilderFixtures.Triangle);
        sub.FillPath(inSub, paint);
        SubListId id = sub.EndSubList();
        page.DrawList(id, Matrix3x2.CreateTranslation(5f, 5f));
        DisplayList list = page.Build();

        Assert.AreEqual(path, inSub);
        Assert.AreEqual(1, list.Resources.PathCount);
        Assert.AreEqual(1, list.Resources.PaintCount);
        SubList stored = list.Resources[id];
        Assert.AreEqual(path, stored.Commands[0].AsFillPath().Path);
        Assert.AreSame(BuilderFixtures.Triangle, list.Resources[stored.Commands[0].AsFillPath().Path]);
    }

    [TestMethod]
    public void ResourcesAddedInASubListAreVisibleToTheParentAndNumberedInOrder()
    {
        DisplayListBuilder page = NewBuilder();
        Assert.AreEqual(new PathId(0), page.AddPath(BuilderFixtures.Triangle));
        DisplayListBuilder sub = page.BeginSubList();

        PathId addedInSub = sub.AddPath(BuilderFixtures.Square);
        PaintId paint = sub.AddPaint(BuilderFixtures.Blue);
        sub.FillPath(addedInSub, paint);
        SubListId id = sub.EndSubList();

        Assert.AreEqual(new PathId(1), addedInSub);
        page.PushClip(addedInSub);
        page.PopClip();
        page.FillPath(new PathId(0), paint);
        page.DrawList(id);
        DisplayList list = page.Build();
        Assert.AreEqual(2, list.Resources.PathCount);
        Assert.AreEqual(1, list.Resources.PaintCount);
    }

    [TestMethod]
    public void ASubListHasItsOwnCommandsScopesAndTransform()
    {
        DisplayListBuilder page = NewBuilder();
        PathId path = page.AddPath(BuilderFixtures.Triangle);
        PaintId paint = page.AddPaint(BuilderFixtures.Red);
        page.PushTransform(Matrix3x2.CreateScale(2f));

        DisplayListBuilder sub = page.BeginSubList();
        Assert.IsTrue(sub.IsSubList);
        Assert.IsFalse(page.IsSubList);
        Assert.AreEqual(Matrix3x2.Identity, sub.CurrentTransform);
        Assert.AreEqual(0, sub.ScopeDepth);
        Assert.AreEqual(page.PageSize, sub.PageSize);
        using (sub.Transform(Matrix3x2.CreateTranslation(1f, 1f)))
        {
            sub.FillPath(path, paint);
        }

        SubListId id = sub.EndSubList();
        page.DrawList(id);
        page.PopTransform();
        DisplayList list = page.Build();

        Assert.AreEqual(3, list.CommandCount);
        SubList stored = list.Resources[id];
        Assert.AreEqual(3, stored.CommandCount);
        Assert.IsTrue(ScopeStack.Validate(stored.Commands, out string? error), error);
        Assert.AreEqual(Matrix3x2.CreateTranslation(1f, 1f), stored.Commands[0].AsPushTransform(stored.Payloads).Transform);
        Assert.AreEqual(1, stored.Payloads.MatrixCount);
        Assert.AreEqual(2, list.Payloads.MatrixCount, "The page holds its own matrices: the scale and the DrawList matrix.");
        Assert.AreEqual(Matrix3x2.Identity, list.Commands[1].AsDrawList(list.Payloads).Transform);
        Assert.AreEqual(id, list.Commands[1].AsDrawList(list.Payloads).SubList);
    }

    [TestMethod]
    public void ASubListUsedByTwoDrawListCommandsIsStoredOnce()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        sub.FillPath(page.AddPath(BuilderFixtures.Square), page.AddPaint(BuilderFixtures.Red));
        SubListId id = sub.EndSubList();

        page.DrawList(id, Matrix3x2.CreateTranslation(10f, 0f));
        page.DrawList(id, Matrix3x2.CreateTranslation(20f, 0f));
        DisplayList list = page.Build();

        Assert.AreEqual(1, list.Resources.SubListCount);
        Assert.AreEqual(2, list.CommandCount);
        Assert.AreEqual(id, list.Commands[0].AsDrawList(list.Payloads).SubList);
        Assert.AreEqual(id, list.Commands[1].AsDrawList(list.Payloads).SubList);
        Assert.AreEqual(Matrix3x2.CreateTranslation(20f, 0f), list.Commands[1].AsDrawList(list.Payloads).Transform);
    }

    [TestMethod]
    public void ASubListThatIsStillBeingRecordedCannotBeDrawn()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();

        // Its ID would be 0, but it has none until it is finished.
        ArgumentOutOfRangeException fromPage = Assert.Throws<ArgumentOutOfRangeException>(() => page.DrawList(new SubListId(0)));
        ArgumentOutOfRangeException fromItself = Assert.Throws<ArgumentOutOfRangeException>(() => sub.DrawList(new SubListId(0)));

        Assert.AreEqual("subList", fromPage.ParamName);
        StringAssert.Contains(fromPage.Message, "still being recorded");
        Assert.AreEqual("subList", fromItself.ParamName);
        Assert.AreEqual(0, page.CommandCount);
        Assert.AreEqual(0, sub.CommandCount);
    }

    [TestMethod]
    public void ASubListCannotDrawItsAncestorsSoNoCycleCanBeBuilt()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder outer = page.BeginSubList();
        DisplayListBuilder inner = outer.BeginSubList();

        Assert.Throws<ArgumentOutOfRangeException>(() => inner.DrawList(new SubListId(0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => inner.DrawList(new SubListId(1)));
        SubListId innerId = inner.EndSubList();
        outer.DrawList(innerId);
        SubListId outerId = outer.EndSubList();
        page.DrawList(outerId);

        Assert.AreEqual(new SubListId(0), innerId);
        Assert.AreEqual(new SubListId(1), outerId);
        DisplayList list = page.Build();
        Assert.AreEqual(2, list.Resources.SubListCount);
        Assert.AreEqual(1, list.Resources[innerId].Depth);
        Assert.AreEqual(2, list.Resources[outerId].Depth);
    }

    [TestMethod]
    public void AnUnfinishedSubListCannotBeUsedAsAPatternTileOrASoftMask()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        PaintId paint = page.AddPaint(BuilderFixtures.Red);
        _ = paint;

        ArgumentOutOfRangeException pattern = Assert.Throws<ArgumentOutOfRangeException>(() => page.AddPaint(PatternPaint.FromSubList(new SubListId(0), s_tile)));
        ArgumentOutOfRangeException mask = Assert.Throws<ArgumentOutOfRangeException>(() => page.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(new SubListId(0)))));

        StringAssert.Contains(pattern.Message, "paint.TileSubList");
        StringAssert.Contains(mask.Message, "parameters.Mask.SubList");
        Assert.AreEqual(0, page.CommandCount);
        Assert.AreEqual(0, page.ScopeDepth);
        Assert.AreEqual(0, sub.CommandCount);
    }

    [TestMethod]
    public void AFinishedSubListIsUsableAsAPatternTileAndASoftMask()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        sub.FillPath(page.AddPath(BuilderFixtures.Square), page.AddPaint(BuilderFixtures.Blue));
        SubListId tile = sub.EndSubList();

        PaintId pattern = page.AddPaint(PatternPaint.FromSubList(tile, s_tile));
        PathId path = page.AddPath(BuilderFixtures.Triangle);
        page.FillPath(path, pattern);
        using (page.Layer(new LayerParams(0.5f, mask: SoftMask.CreateLuminosity(tile))))
        {
            page.FillPath(path, pattern);
        }

        DisplayList list = page.Build();

        DisplayListAssert.HasOpcodes(list, Opcode.FillPath, Opcode.PushLayer, Opcode.FillPath, Opcode.PopLayer);
        Assert.AreEqual(1, list.Resources.SubListCount);
        Assert.AreEqual(tile, list.Commands[1].AsPushLayer(list.Payloads).Parameters.Mask!.SubList);
    }

    [TestMethod]
    public void NestingThirtyTwoLevelsIsAllowedAndThirtyThreeThrows()
    {
        DisplayListBuilder page = NewBuilder();
        SubListId deepest = FinishChainOf(page, 32);
        page.DrawList(deepest);
        Assert.AreEqual(1, page.CommandCount);
        Assert.AreEqual(32, ResourceLimits.Server.MaxSubListDepth);

        // The thirty-third sub-list may be recorded (it draws a sub-list of depth 32) but drawing it would nest 33 DrawList commands.
        SubListId tooDeep = FinishChain(page, deepest);
        ResourceLimitExceededException fromPage = Assert.Throws<ResourceLimitExceededException>(() => page.DrawList(tooDeep));
        DisplayListBuilder another = page.BeginSubList();
        ResourceLimitExceededException fromSub = Assert.Throws<ResourceLimitExceededException>(() => another.DrawList(tooDeep));

        Assert.AreEqual("MaxSubListDepth", fromPage.LimitId.Name);
        Assert.AreEqual(32L, fromPage.ConfiguredValue);
        Assert.AreEqual(33L, fromPage.ObservedValue);
        Assert.AreEqual("MaxSubListDepth", fromSub.LimitId.Name);
        Assert.AreEqual(1, page.CommandCount, "The rejected DrawList records nothing.");
        Assert.AreEqual(0, another.CommandCount);
        Assert.AreEqual(33, page.Build().Resources[tooDeep].Depth);
    }

    [TestMethod]
    public void ADeepSubListIsRejectedAsAPatternTileAndAsASoftMask()
    {
        DisplayListBuilder page = NewBuilder();
        SubListId tooDeep = FinishChain(page, FinishChainOf(page, 32));

        ResourceLimitExceededException pattern = Assert.Throws<ResourceLimitExceededException>(() => page.AddPaint(PatternPaint.FromSubList(tooDeep, s_tile)));
        ResourceLimitExceededException mask = Assert.Throws<ResourceLimitExceededException>(() => page.PushLayer(new LayerParams(1f, mask: SoftMask.CreateAlpha(tooDeep))));

        Assert.AreEqual(33L, pattern.ObservedValue);
        Assert.AreEqual(33L, mask.ObservedValue);
        Assert.AreEqual(0, page.ScopeDepth);
    }

    [TestMethod]
    public void DrawingWithAPatternPaintCountsTheTilesDepthTowardTheDrawingSubList()
    {
        DisplayListBuilder page = NewBuilder();
        SubListId tile = FinishChainOf(page, 3);
        PaintId pattern = page.AddPaint(PatternPaint.FromSubList(tile, s_tile));
        PathId path = page.AddPath(BuilderFixtures.Triangle);

        DisplayListBuilder sub = page.BeginSubList();
        sub.FillPath(path, pattern);
        SubListId user = sub.EndSubList();
        DisplayListBuilder plain = page.BeginSubList();
        plain.FillPath(path, page.AddPaint(BuilderFixtures.Red));
        SubListId plainId = plain.EndSubList();
        DisplayList list = page.Build();

        Assert.AreEqual(4, list.Resources[user].Depth);
        Assert.AreEqual(1, list.Resources[plainId].Depth);
    }

    [TestMethod]
    public void ASoftMaskAndAFillOverlayCountTowardTheDepthOfTheLayerSubList()
    {
        DisplayListBuilder page = NewBuilder();
        SubListId mask = FinishChainOf(page, 2);

        DisplayListBuilder sub = page.BeginSubList();
        using (sub.Layer(new LayerParams(1f, mask: SoftMask.CreateAlpha(mask))))
        {
        }

        SubListId user = sub.EndSubList();
        DisplayList list = page.Build();

        Assert.AreEqual(3, list.Resources[user].Depth);
    }

    [TestMethod]
    public void ASubListOfSubListsNumbersInnerOnesFirst()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder outer = page.BeginSubList();
        DisplayListBuilder first = outer.BeginSubList();
        SubListId firstId = first.EndSubList();
        DisplayListBuilder second = outer.BeginSubList();
        SubListId secondId = second.EndSubList();
        outer.DrawList(secondId);
        outer.DrawList(firstId);
        SubListId outerId = outer.EndSubList();

        Assert.AreEqual(new SubListId(0), firstId);
        Assert.AreEqual(new SubListId(1), secondId);
        Assert.AreEqual(new SubListId(2), outerId);
        Assert.AreEqual(2, page.Build().Resources[outerId].Depth);
    }

    [TestMethod]
    public void AnAbandonedSubListLeavesNoCommandsBehind()
    {
        DisplayListBuilder page = NewBuilder();
        PathId path = page.AddPath(BuilderFixtures.Triangle);
        PaintId paint = page.AddPaint(BuilderFixtures.Red);
        DisplayListBuilder abandoned = page.BeginSubList();
        abandoned.FillPath(path, paint);
        abandoned.PushTransform(Matrix3x2.Identity);

        DisplayListBuilder kept = page.BeginSubList();
        SubListId id = kept.EndSubList();
        DisplayList list = page.Build();

        Assert.AreEqual(new SubListId(0), id, "The abandoned sub-list never took an ID.");
        Assert.AreEqual(1, list.Resources.SubListCount);
        Assert.AreEqual(0, list.CommandCount);
        Assert.AreEqual(0, list.Resources[id].CommandCount);
    }

    [TestMethod]
    public void EndSubListOnAPageBuilderThrows()
    {
        DisplayListBuilder page = NewBuilder();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => page.EndSubList());

        StringAssert.Contains(exception.Message, "BeginSubList");
    }

    [TestMethod]
    public void BuildOnASubListBuilderThrows()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => sub.Build());

        StringAssert.Contains(exception.Message, "EndSubList");
        sub.EndSubList();
    }

    [TestMethod]
    public void EndSubListWithOpenScopesListsThemInnermostFirst()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        sub.BeginElement("slide:256");
        sub.PushTransform(Matrix3x2.Identity);

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => sub.EndSubList());

        Assert.AreEqual(
            "The sub-list cannot be finished: 2 scopes are still open, innermost first: PushTransform (command 1), BeginElement (command 0).",
            exception.Message);
        sub.PopTransform();
        sub.EndElement();
        sub.EndSubList();
        Assert.AreEqual(1, page.Build().Resources.SubListCount);
    }

    [TestMethod]
    public void AFinishedSubListBuilderRecordsNothingMore()
    {
        DisplayListBuilder page = NewBuilder();
        PathId path = page.AddPath(BuilderFixtures.Triangle);
        PaintId paint = page.AddPaint(BuilderFixtures.Red);
        DisplayListBuilder sub = page.BeginSubList();
        sub.EndSubList();

        Assert.Throws<InvalidOperationException>(() => sub.EndSubList());
        Assert.Throws<InvalidOperationException>(() => sub.FillPath(path, paint));
        Assert.Throws<InvalidOperationException>(() => sub.PushTransform(Matrix3x2.Identity));
        Assert.Throws<InvalidOperationException>(() => sub.PopTransform());
        Assert.Throws<InvalidOperationException>(() => sub.BeginSubList());
        Assert.Throws<InvalidOperationException>(() => sub.BeginElement("slide:256"));
        Assert.AreEqual(0, sub.CommandCount);
    }

    [TestMethod]
    public void ASubListOfABuiltPageCannotBeFinished()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        page.Build();

        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => sub.EndSubList());

        StringAssert.Contains(exception.Message, "already built");
    }

    [TestMethod]
    public void TheTablesOfTheNextPageStartAgainAtZero()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        SubListId first = sub.EndSubList();
        page.DrawList(first);
        page.Build();

        Assert.Throws<ArgumentOutOfRangeException>(() => page.DrawList(first));
        SubListId again = page.BeginSubList().EndSubList();

        Assert.AreEqual(first, again);
    }

    [TestMethod]
    public void BuildCopiesTheTablesSoALaterPageDoesNotChangeAFinishedList()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        sub.FillPath(page.AddPath(BuilderFixtures.Triangle), page.AddPaint(BuilderFixtures.Red));
        SubListId id = sub.EndSubList();
        page.DrawList(id);
        DisplayList first = page.Build();

        page.AddPath(BuilderFixtures.Square);
        page.BeginSubList().EndSubList();
        page.Build();

        Assert.AreEqual(1, first.Resources.PathCount);
        Assert.AreEqual(1, first.Resources.SubListCount);
        Assert.AreEqual(1, first.Resources[id].CommandCount);
    }

    [TestMethod]
    public void DrawListWithoutAMatrixUsesTheIdentity()
    {
        DisplayListBuilder page = NewBuilder();
        SubListId id = page.BeginSubList().EndSubList();

        page.DrawList(id);
        page.DrawList(id, Matrix3x2.CreateScale(2f));
        DisplayList list = page.Build();

        Assert.AreEqual(Matrix3x2.Identity, list.Commands[0].AsDrawList(list.Payloads).Transform);
        Assert.AreEqual(Matrix3x2.CreateScale(2f), list.Commands[1].AsDrawList(list.Payloads).Transform);
    }

    [TestMethod]
    public void ASubListIsImmutableAndDescribesItself()
    {
        DisplayListBuilder page = NewBuilder();
        DisplayListBuilder sub = page.BeginSubList();
        sub.FillPath(page.AddPath(BuilderFixtures.Triangle), page.AddPaint(BuilderFixtures.Red));
        SubListId id = sub.EndSubList();

        SubList stored = page.Build().Resources[id];

        ImmutabilityAssert.IsImmutable(typeof(SubList));
        Assert.AreEqual("SubList: 1 commands, depth 1", stored.ToString());
    }
}
