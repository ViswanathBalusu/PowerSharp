// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>Anchors, groups, flips and rotations (T22.08.02). One master unit is 1587.5 EMU.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class AnchorMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-133")]
    [DataRow(false)]
    [DataRow(true)]
    public void ClientAnchor_InBothSizes_GivesTheFrame(bool isLarge)
    {
        byte[] anchor = isLarge ? F.LargeAnchor(80, 160, 880, 560) : F.Anchor(80, 160, 880, 560);

        AssertFrame(Load(1, 0, 0, anchor), 127000, 254000, 1270000, 635000);
    }

    [TestMethod]
    [Requirement("FR-PPT-133")]
    public void Edges_RoundHalfUp_AndTheExtentIsBetweenThem()
    {
        // Measured in PowerPoint: top 3,602,037.5 and height 1,655,762.5 become 3,602,038 and 1,655,762.
        AssertFrame(Load(1, 0, 0, F.Anchor(0, 2269, 2, 3312)), 0, 3602038, 3175, 1655762);
    }

    [TestMethod]
    [Requirement("FR-PPT-134")]
    [DataRow(30.0, 1800000, false)]
    [DataRow(90.0, 5400000, true)]
    [DataRow(200.0, 12000000, false)]
    [DataRow(300.0, 18000000, true)]
    [DataRow(45.0, 2700000, true)]
    [DataRow(135.0, 8100000, false)]
    [DataRow(-90.0, 16200000, true)]
    public void Rotation_IsClockwise_AndASwappedAnchorIsTurnedBack(double degrees, int units, bool isSwapped)
    {
        Shape shape = Load(1, 0, degrees, F.Anchor(80, 160, 880, 560));

        Assert.AreEqual(units, shape.DeclaredTransform!.Rotation!.Value.Units);
        if (isSwapped)
        {
            // Half as wide and twice as high about the center (762000, 571500).
            AssertFrame(shape, 444500, -63500, 635000, 1270000);
        }
        else
        {
            AssertFrame(shape, 127000, 254000, 1270000, 635000);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-134")]
    [DataRow(0x040u, true, false, 330)]
    [DataRow(0x080u, false, true, 330)]
    [DataRow(0x0C0u, true, true, 30)]
    public void Flips_AreFlags_AndOneFlipTurnsTheRotationRound(uint flags, bool horizontal, bool vertical, int degrees)
    {
        DeclaredTransform transform = Load(1, flags, 30, F.Anchor(80, 160, 880, 560)).DeclaredTransform!;

        Assert.AreEqual(horizontal, transform.FlipHorizontal ?? false);
        Assert.AreEqual(vertical, transform.FlipVertical ?? false);
        Assert.AreEqual(degrees * 60000, transform.Rotation!.Value.Units);
    }

    [TestMethod]
    [Requirement("FR-PPT-132")]
    public void NestedGroups_KeepTheirSpaces()
    {
        byte[] inner = PptRecords.Container(
            0xF003,
            0,
            F.ShapeRecord(0, 2050, F.GroupFlag | F.ChildFlag | F.HaveAnchorFlag, [], F.Space(10, 20, 110, 220), F.ChildAnchor(1000, 2000, 3000, 5000)),
            F.ShapeRecord(1, 2051, F.ChildFlag | F.HaveAnchorFlag | F.HaveTypeFlag, [], F.ChildAnchor(10, 20, 60, 120)));
        byte[] outer = PptRecords.Container(
            0xF003,
            0,
            F.ShapeRecord(0, 2049, F.GroupFlag | F.HaveAnchorFlag, [], F.Space(0, 0, 8000, 6000), F.Anchor(80, 160, 880, 560)),
            inner);
        var fixture = F.Load(outer);

        var group = (GroupShape)fixture.Shapes.Single();
        DeclaredGroupTransform transform = group.DeclaredGroupTransform!;
        Assert.AreEqual((127000L, 254000L, 1270000L, 635000L), (transform.Offset!.Value.X.Emu, transform.Offset!.Value.Y.Emu, transform.Extent!.Value.Width.Emu, transform.Extent!.Value.Height.Emu));
        Assert.AreEqual((0L, 0L, 8000L, 6000L), (transform.ChildOffset!.Value.X.Emu, transform.ChildOffset!.Value.Y.Emu, transform.ChildExtent!.Value.Width.Emu, transform.ChildExtent!.Value.Height.Emu));
        var nested = (GroupShape)group.Shapes.Single();
        DeclaredGroupTransform second = nested.DeclaredGroupTransform!;
        Assert.AreEqual((1000L, 2000L, 2000L, 3000L), (second.Offset!.Value.X.Emu, second.Offset!.Value.Y.Emu, second.Extent!.Value.Width.Emu, second.Extent!.Value.Height.Emu));
        Assert.AreEqual((10L, 20L, 100L, 200L), (second.ChildOffset!.Value.X.Emu, second.ChildOffset!.Value.Y.Emu, second.ChildExtent!.Value.Width.Emu, second.ChildExtent!.Value.Height.Emu));
        AssertFrame(nested.Shapes.Single(), 10, 20, 50, 100);
        CollectionAssert.AreEqual(new uint[] { 2049, 2050, 2051 }, fixture.Contexts.Select(static c => c.ShapeId).ToArray());
    }

    [TestMethod]
    [Requirement("FR-PPT-133")]
    public void SpeechBubble_HasTheHeightOfItsBody()
    {
        // Measured in PowerPoint: a height of 1,270,000 becomes 1,058,333, five sixths.
        AssertFrame(Load(17, 0, 0, F.Anchor(800, 800, 1600, 1600)), 1270000, 1270000, 1270000, 1058333);
    }

    [TestMethod]
    [Requirement("FR-PPT-133")]
    public void AnchorOfAnotherLength_IsReportedAndLeavesTheFrameOut()
    {
        var fixture = F.Load(F.ShapeRecord(1, 2049, F.HaveTypeFlag, [], PptRecords.Atom(0xF010, [1, 2, 3])));

        Assert.IsNull(fixture.Shapes[0].DeclaredTransform);
        CollectionAssert.Contains(fixture.Codes, "PS2204");
    }

    [TestMethod]
    [Requirement("SR-PPT-002")]
    public void ToAngle_WrapsAndRounds()
    {
        Assert.AreEqual(0, AnchorMapper.ToAngle(360L << 16).Units);
        Assert.AreEqual(1, AnchorMapper.ToAngle(1).Units);
        Assert.AreEqual(21599999, AnchorMapper.ToAngle(-1).Units);
        Assert.AreEqual(5430000, AnchorMapper.ToAngle((90L << 16) + 0x8000).Units);
    }

    private static Shape Load(ushort type, uint flags, double degrees, byte[] anchor)
    {
        (ushort, object)[] properties = degrees == 0 ? [] : [(0x0004, F.Fixed(degrees))];
        return F.Load(F.ShapeRecord(type, 2049, flags | F.HaveAnchorFlag | F.HaveTypeFlag, properties, anchor)).Shapes[0];
    }

    private static void AssertFrame(Shape shape, long x, long y, long width, long height)
    {
        DeclaredTransform transform = shape.DeclaredTransform!;
        Assert.AreEqual((x, y, width, height), (transform.Offset!.Value.X.Emu, transform.Offset!.Value.Y.Emu, transform.Extent!.Value.Width.Emu, transform.Extent!.Value.Height.Emu));
    }
}
