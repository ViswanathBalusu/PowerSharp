// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>Names, descriptions, locks and the old diagrams (T22.08.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeMetadataMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-147")]
    public void NameDescriptionAndHidden_Map()
    {
        var shape = (AutoShape)F.Load(F.Shape(1, (0x0380, F.Text("Box")), (0x0381, F.Text("A box")), (0x03BF, 0x00020002))).Shapes[0];

        Assert.AreEqual("Box", shape.Name);
        Assert.AreEqual("A box", shape.AltText);
        Assert.IsTrue(shape.IsHidden);
    }

    [TestMethod]
    [Requirement("FR-PPT-148")]
    [DataRow(0, ShapeLockFlags.Grouping)]
    [DataRow(1, ShapeLockFlags.AdjustHandles)]
    [DataRow(2, ShapeLockFlags.EditText)]
    [DataRow(3, ShapeLockFlags.EditPoints)]
    [DataRow(4, ShapeLockFlags.Crop)]
    [DataRow(5, ShapeLockFlags.Select)]
    [DataRow(6, ShapeLockFlags.Move)]
    [DataRow(7, ShapeLockFlags.AspectRatio)]
    [DataRow(8, ShapeLockFlags.Rotate)]
    [DataRow(9, ShapeLockFlags.Ungrouping)]
    public void EachProtectionBit_IsOneLock(int bit, ShapeLockFlags expected)
    {
        PptShapeContext context = F.Load(F.Shape(1, (0x007F, 0x00010001 << bit))).Contexts[0];
        Assert.AreEqual(expected, ShapeMetadataMapper.GetLocks(context.Properties));

        // Without the use bit the value bit says nothing.
        context = F.Load(F.Shape(1, (0x007F, 1 << bit))).Contexts[0];
        Assert.AreEqual(ShapeLockFlags.None, ShapeMetadataMapper.GetLocks(context.Properties));
    }

    [TestMethod]
    [Requirement("FR-PPT-148")]
    public void LocksThatTheKindDoesNotHave_AreLeftOut()
    {
        var fixture = F.Load(F.Shape(1, (0x007F, 0x03FF03FF)), F.ShapeRecord(75, 2050, F.HaveTypeFlag, [(0x0104, 1), (0x007F, 0x03FF03FF)]));

        Assert.IsFalse(fixture.Shapes[0].Locks.HasFlag(ShapeLockFlags.Crop));
        Assert.IsTrue(fixture.Shapes[0].Locks.HasFlag(ShapeLockFlags.EditText));
        Assert.IsTrue(fixture.Shapes[1].Locks.HasFlag(ShapeLockFlags.Crop));
    }

    [TestMethod]
    [Requirement("FR-PPT-156")]
    public void OrganizationChartGroup_IsAGroupThatIsReportedAndKeepsItsProperties()
    {
        // dgmt (0x0500) 1 is an organization chart, dgmStyle is 0x0501.
        byte[] group = PptRecords.Container(
            0xF003,
            0,
            F.ShapeRecord(0, 2049, F.GroupFlag, [(0x0500, 1), (0x0501, 2)], F.Space(0, 0, 100, 100)),
            F.ShapeRecord(1, 2050, F.ChildFlag | F.HaveTypeFlag, [], F.ChildAnchor(0, 0, 50, 50)));
        var fixture = F.Load(group);

        Assert.HasCount(1, ((GroupShape)fixture.Shapes[0]).Shapes);
        Assert.AreEqual("diagram.legacy", fixture.Report.Losses.Single().Feature);
        CollectionAssert.AreEqual(F.Table(0xF00B, (0x0500, 1), (0x0501, 2)), fixture.Shapes[0].Preserved.Single().Data.ToArray());
    }
}
