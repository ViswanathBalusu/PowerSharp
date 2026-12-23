// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>What a shape declares when its tables are empty (T22.09.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class DrawingDefaultsTests
{
    [TestMethod]
    [Requirement("FR-PPT-139")]
    public void DefaultRectangle_DeclaresWhiteFillAndBlackLine()
    {
        AutoShape shape = F.Auto(1);

        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 255, 255)), shape.Format.Fill);
        Assert.AreEqual(new LineProperties(new Length(9525), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), join: LineJoin.Miter(new Ratio(800000))), shape.Format.Line);
        Assert.IsNull(shape.Format.Effects);
        Assert.IsNull(shape.Format.Scene3D);
    }

    [TestMethod]
    [Requirement("FR-PPT-140")]
    public void DefaultPlaceholder_DeclaresNothing()
    {
        var shape = (AutoShape)F.Load(F.ShapeRecord(1, 2049, F.HaveTypeFlag, [], F.Placeholder(0, 13))).Shapes[0];

        Assert.IsNull(shape.Format.Fill);
        Assert.IsNull(shape.Format.Line);
        Assert.IsNull(shape.Format.Effects);
        Assert.IsNull(shape.DeclaredTransform);
    }

    [TestMethod]
    [Requirement("FR-PPT-139")]
    [DataRow(19)]
    [DataRow(20)]
    [DataRow(32)]
    [DataRow(40)]
    [DataRow(85)]
    [DataRow(88)]
    [DataRow(185)]
    [DataRow(186)]
    public void OpenShapes_HaveNoFillUnlessTheyStateOne(int type)
    {
        Assert.IsFalse(DrawingDefaults.IsFilled((ushort)type));
        Assert.IsTrue(DrawingDefaults.HasLine((ushort)type));
        Assert.IsNull(FillMapper.Map(F.Format((ushort)type, false, (0x0181, 0xFF))).Fill);
        Assert.IsNotNull(FillMapper.Map(F.Format((ushort)type, false, (0x0181, 0xFF), (0x01BF, 0x00100010))).Fill);
    }

    [TestMethod]
    [Requirement("FR-PPT-139")]
    public void PictureFrame_HasNeither()
    {
        Assert.IsFalse(DrawingDefaults.IsFilled(75));
        Assert.IsFalse(DrawingDefaults.HasLine(75));
    }

    [TestMethod]
    [Requirement("FR-PPT-139")]
    public void Joins_AreRoundForCurvesOnly()
    {
        Assert.AreEqual(LineJoin.Round, DrawingDefaults.GetJoin(3));
        Assert.AreEqual(LineJoin.Round, DrawingDefaults.GetJoin(0));
        Assert.AreEqual(LineJoin.Miter(new Ratio(800000)), DrawingDefaults.GetJoin(4));
    }
}
