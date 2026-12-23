// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The drawing group and the walk over a drawing (T22.08.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DrawingReaderTests
{
    [TestMethod]
    [Requirement("FR-PPT-130")]
    public void DrawingGroup_MapsClustersAndKeepsColorsAndDefaults()
    {
        byte[] menu = PptRecords.Atom(0xF11E, PptRecords.U32(0x0800000D, 0x0800000C, 0x08000017, 0x100000F7), 4);
        byte[] recent = PptRecords.Atom(0xF11A, PptRecords.U32(0x00FF0000), 1);
        byte[] defaults = F.Table(0xF00B, (0x0181, 0x000000FF), (0x01CB, 38100));
        var fixture = F.LoadWith(PptRecords.Join(F.DrawingGroupAtom(), defaults, recent, menu), F.Drawing([F.Shape(1)]));

        Assert.AreEqual(2060u, fixture.Group.MaxShapeId);
        Assert.AreEqual((1u, 12u), (fixture.Group.Clusters.Single().DrawingId, fixture.Group.Clusters.Single().ShapeCount));
        byte[][] kept = [.. fixture.Presentation.Settings.Preserved.Select(static p => p.Data.ToArray())];
        Assert.HasCount(3, kept);
        CollectionAssert.AreEqual(defaults, kept[0]);
        CollectionAssert.AreEqual(recent, kept[1]);
        CollectionAssert.AreEqual(menu, kept[2]);

        // PowerPoint gives a shape without a color the default of the format, not the one of the drawing group.
        var shape = (AutoShape)fixture.Shapes[0];
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 255, 255)), shape.Format.Fill);
        Assert.AreEqual(9525, shape.Format.Line!.Width!.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-PPT-130")]
    public void Drawing_GivesThePatriarchsShapesInOrder_AndTheBackgroundApart()
    {
        byte[] background = F.ShapeRecord(1, 2052, F.BackgroundFlag | F.HaveTypeFlag, [(0x0181, 0x0000FF00)]);
        var fixture = F.LoadWith(
            F.DrawingGroupAtom(),
            F.Drawing([F.ShapeRecord(1, 2049, F.HaveTypeFlag, []), F.ShapeRecord(3, 2050, F.HaveTypeFlag, [])], background));

        CollectionAssert.AreEqual(new uint[] { 2049, 2050 }, fixture.Shapes.Select(static s => s.Id).ToArray());
        CollectionAssert.AreEqual(new uint[] { 2049, 2050 }, fixture.Contexts.Select(static c => c.ShapeId).ToArray());
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(0, 255, 0)), fixture.Result.Background);
        Assert.AreEqual((ushort)1, fixture.Result.Header!.Value.DrawingId);
        Assert.AreEqual(3u, fixture.Result.Header!.Value.ShapeCount);
        Assert.IsEmpty(fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-130")]
    public void DeletedShapes_AreDropped()
    {
        byte[] deletedGroup = PptRecords.Container(0xF003, 0, F.ShapeRecord(1, 2055, F.HaveTypeFlag, []), F.ShapeRecord(1, 2056, F.HaveTypeFlag, []));
        var fixture = F.LoadWith(
            F.DrawingGroupAtom(),
            F.Drawing([F.ShapeRecord(1, 2049, F.HaveTypeFlag | F.DeletedFlag, []), F.Shape(1)], deletedGroup, F.ShapeRecord(1, 2057, F.HaveTypeFlag, [])));

        Assert.HasCount(1, fixture.Shapes);
        Assert.HasCount(1, fixture.Contexts);
        Assert.IsNull(fixture.Result.Background);
    }

    [TestMethod]
    [Requirement("FR-PPT-130")]
    public void RegroupTable_IsPreservedOnTheTree()
    {
        byte[] regroup = PptRecords.Atom(0xF118, PptRecords.U32(0x00020001), 1);
        var fixture = F.LoadWith(F.DrawingGroupAtom(), F.Drawing([F.Shape(1)], regroup));

        CollectionAssert.AreEqual(regroup, fixture.Slide.Shapes.Preserved.Single().Data.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PPT-131")]
    public void TwoShapesWithOneIdentifier_GetTwo()
    {
        var fixture = F.Load(F.Shape(1), F.Shape(3));

        Assert.AreNotEqual(fixture.Shapes[0].Id, fixture.Shapes[1].Id);
        Assert.HasCount(1, fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-130")]
    public void MoreShapesThanTheLimit_AreRefused()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxShapesPerSlide = 2 };
        byte[][] shapes = [F.Shape(1), F.Shape(1), F.Shape(1)];

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => F.LoadWith(F.DrawingGroupAtom(), F.Drawing(shapes), limits));
    }

    [TestMethod]
    [Requirement("FR-PPT-130")]
    public void DeeperGroupsThanTheLimit_AreRefused()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxGroupDepth = 3 };
        byte[] nested = F.Shape(1);
        for (uint i = 0; i < 6; i++)
        {
            nested = PptRecords.Container(0xF003, 0, F.ShapeRecord(0, 3000 + i, F.GroupFlag, []), nested);
        }

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => F.LoadWith(F.DrawingGroupAtom(), F.Drawing([nested]), limits));
    }
}
