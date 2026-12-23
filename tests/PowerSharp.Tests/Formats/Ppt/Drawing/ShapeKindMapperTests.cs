// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>The kinds of shapes and the connector rules (T22.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeKindMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-150")]
    [DataRow((ushort)1, 0u, ShapeKind.AutoShape)]
    [DataRow((ushort)202, 0u, ShapeKind.TextBox)]
    [DataRow((ushort)32, 0x100u, ShapeKind.Connector)]
    [DataRow((ushort)34, 0x100u, ShapeKind.Connector)]
    [DataRow((ushort)20, 0u, ShapeKind.Connector)]
    [DataRow((ushort)34, 0u, ShapeKind.AutoShape)]
    [DataRow((ushort)75, 0x010u, ShapeKind.OleObject)]
    [DataRow((ushort)190, 0u, ShapeKind.AutoShape)]
    public void TypeAndFlags_GiveTheKind(ushort type, uint flags, ShapeKind kind)
    {
        Assert.AreEqual(kind, F.Load(F.ShapeRecord(type, 2049, flags | F.HaveTypeFlag, [])).Shapes[0].Kind);
    }

    [TestMethod]
    [Requirement("FR-PPT-150")]
    public void PictureProperty_MakesAPicture_OnAnyType()
    {
        var fixture = F.Load(F.Shape(75, (0x0104, 1)), F.ShapeRecord(3, 2050, F.HaveTypeFlag, [(0x0104, 1)]));

        Assert.AreEqual(ShapeKind.Picture, fixture.Shapes[0].Kind);
        Assert.AreEqual(ShapeKind.Picture, fixture.Shapes[1].Kind);
        Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)((PictureFrame)fixture.Shapes[1]).Geometry!).Preset);
    }

    [TestMethod]
    [Requirement("FR-PPT-151")]
    public void ActionButton_KeepsItsPreset()
    {
        var button = (AutoShape)F.Load(F.Shape(193)).Shapes[0];

        Assert.AreEqual(PresetShape.ActionButtonForwardNext, ((PresetGeometry)button.Geometry!).Preset);
    }

    [TestMethod]
    [Requirement("FR-PPT-150")]
    public void LineWithText_StaysAShape()
    {
        var fixture = F.Load(F.ShapeRecord(20, 2049, F.HaveTypeFlag, [], F.Textbox()));

        Assert.AreEqual(ShapeKind.AutoShape, fixture.Shapes[0].Kind);
        Assert.IsNotNull(((AutoShape)fixture.Shapes[0]).TextBody);
    }

    [TestMethod]
    [Requirement("FR-PPT-150")]
    public void ShapeWithoutTextBox_HasNoTextBody()
    {
        Assert.IsNull(((AutoShape)F.Load(F.Shape(1, (0x0081, 0))).Shapes[0]).TextBody);
    }

    [TestMethod]
    [Requirement("FR-PPT-136")]
    public void ConnectorRule_GluesBothEnds()
    {
        DrawingFixture fixture = LoadWithSolver(PptRecords.Atom(0xF012, PptRecords.U32(1, 2049, 2050, 2051, 2, 0)));

        var connector = (Connector)fixture.Shapes[2];
        Assert.AreEqual((fixture.Shapes[0].Id, 2), (connector.Start!.Value.ShapeId, connector.Start!.Value.SiteIndex));
        Assert.AreEqual((fixture.Shapes[1].Id, 0), (connector.End!.Value.ShapeId, connector.End!.Value.SiteIndex));
        Assert.IsEmpty(fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-136")]
    public void ConnectorRule_WithoutOrWithAMissingShape_LeavesTheEndFree()
    {
        DrawingFixture fixture = LoadWithSolver(PptRecords.Atom(0xF012, PptRecords.U32(1, 0, 9999, 2051, 0xFFFFFFFF, 0)));

        var connector = (Connector)fixture.Shapes[2];
        Assert.IsNull(connector.Start);
        Assert.IsNull(connector.End);
        Assert.HasCount(1, fixture.Codes);
    }

    [TestMethod]
    [Requirement("FR-PPT-136")]
    public void ArcAndCalloutRules_ArePreserved()
    {
        byte[] arc = PptRecords.Atom(0xF014, PptRecords.U32(2, 2049));
        byte[] callout = PptRecords.Atom(0xF017, PptRecords.U32(4, 2050));
        DrawingFixture fixture = LoadWithSolver(arc, callout);

        byte[][] kept = [.. fixture.Slide.Shapes.Preserved.Select(static p => p.Data.ToArray())];
        Assert.HasCount(2, kept);
        CollectionAssert.AreEqual(arc, kept[0]);
        CollectionAssert.AreEqual(callout, kept[1]);
    }

    [TestMethod]
    [Requirement("FR-PPT-150")]
    public void OleShape_KeepsItsPreview_WhenNothingKnowsTheObject()
    {
        var frame = (OleObjectFrame)F.Load(F.ShapeRecord(75, 2049, F.HaveTypeFlag | F.OleFlag, [(0x0104, 1)], F.ClientData(PptRecords.Atom(0x0BC1, PptRecords.U32(5))))).Shapes[0];

        Assert.IsNotNull(frame.Preview);
    }

    [TestMethod]
    [Requirement("FR-PPT-150")]
    public void PhotoAlbumFlag_MarksThePicture()
    {
        byte[] data = F.ClientData(PptRecords.Atom(0x0BDC, [0x04]));
        var fixture = F.Load(F.ShapeRecord(75, 2049, F.HaveTypeFlag, [(0x0104, 1)], data));

        Assert.IsTrue(fixture.Shapes[0].IsPhoto);
    }

    private static DrawingFixture LoadWithSolver(params byte[][] rules)
    {
        byte[][] shapes =
        [
            F.ShapeRecord(1, 2049, F.HaveTypeFlag, []),
            F.ShapeRecord(1, 2050, F.HaveTypeFlag, []),
            F.ShapeRecord(32, 2051, F.HaveTypeFlag | F.ConnectorFlag, []),
        ];
        return F.LoadWith(F.DrawingGroupAtom(), F.Drawing(shapes, PptRecords.Container(0xF005, (ushort)rules.Length, rules)));
    }
}
