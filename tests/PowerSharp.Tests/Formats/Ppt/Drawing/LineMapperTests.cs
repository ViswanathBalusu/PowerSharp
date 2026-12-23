// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Pictures;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>Lines (T22.09.03). The expected values are the ones that PowerPoint wrote into PPTX files for the same properties.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LineMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-139")]
    [Requirement("FR-PPT-142")]
    public void NothingStated_DeclaresTheDefaultsOfTheFormat()
    {
        Assert.AreEqual(new LineProperties(new Length(9525), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), join: LineJoin.Miter(new Ratio(800000))), Map());
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    public void ColorOpacityAndWidth_Map()
    {
        LineProperties line = Map((0x01C0, 0xFF), (0x01C1, 0x4000), (0x01CB, 38100));

        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).AddTransform(ColorTransform.Alpha(new Ratio(25000)))), line.Fill);
        Assert.AreEqual(38100, line.Width!.Value.Emu);
        Assert.AreEqual(20116800, Map((0x01CB, int.MaxValue)).Width!.Value.Emu);
        Assert.AreEqual(0, Map((0x01CB, -1)).Width!.Value.Emu);
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    [DataRow(0, PresetLineDash.Solid)]
    [DataRow(1, PresetLineDash.SystemDash)]
    [DataRow(2, PresetLineDash.SystemDot)]
    [DataRow(3, PresetLineDash.SystemDashDot)]
    [DataRow(4, PresetLineDash.SystemDashDotDot)]
    [DataRow(5, PresetLineDash.Dot)]
    [DataRow(6, PresetLineDash.Dash)]
    [DataRow(7, PresetLineDash.LargeDash)]
    [DataRow(8, PresetLineDash.DashDot)]
    [DataRow(9, PresetLineDash.LargeDashDot)]
    [DataRow(10, PresetLineDash.LargeDashDotDot)]
    public void Dashing_Maps(int value, PresetLineDash dash)
    {
        Assert.AreEqual(LineDash.Preset(dash), Map((0x01CE, value)).Dash);
        Assert.IsNull(Map((0x01CE, 11)).Dash);
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    [DataRow(0, CompoundLine.Single)]
    [DataRow(1, CompoundLine.Double)]
    [DataRow(2, CompoundLine.ThickThin)]
    [DataRow(3, CompoundLine.ThinThick)]
    [DataRow(4, CompoundLine.Triple)]
    public void Compound_Maps(int value, CompoundLine compound)
    {
        Assert.AreEqual(compound, Map((0x01CD, value)).Compound);
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    public void JoinAndCap_Map()
    {
        Assert.AreEqual(LineJoin.Bevel, Map((0x01D6, 0)).Join);
        Assert.AreEqual(LineJoin.Miter(new Ratio(800000)), Map((0x01D6, 1)).Join);
        Assert.AreEqual(LineJoin.Miter(new Ratio(250000)), Map((0x01D6, 1), (0x01CC, 0x28000)).Join);
        Assert.AreEqual(LineJoin.Round, Map((0x01D6, 2)).Join);
        Assert.AreEqual(LineCap.Round, Map((0x01D7, 0)).Cap);
        Assert.AreEqual(LineCap.Square, Map((0x01D7, 1)).Cap);
        Assert.AreEqual(LineCap.Flat, Map((0x01D7, 2)).Cap);
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    [DataRow(1, LineEndType.Triangle)]
    [DataRow(2, LineEndType.Stealth)]
    [DataRow(3, LineEndType.Diamond)]
    [DataRow(4, LineEndType.Oval)]
    [DataRow(5, LineEndType.Arrow)]
    public void Arrowheads_HaveTypeAndSizes(int value, LineEndType type)
    {
        LineProperties line = Map((0x01D0, value), (0x01D2, 0), (0x01D3, 2), (0x01D1, value));

        Assert.AreEqual(new LineEnd(type, LineEndSize.Small, LineEndSize.Large), line.Head);
        Assert.AreEqual(new LineEnd(type, LineEndSize.Medium, LineEndSize.Medium), line.Tail);
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    [DataRow(0)]
    [DataRow(6)]
    [DataRow(7)]
    public void OtherArrowheads_AreNone(int value)
    {
        Assert.AreEqual(new LineEnd(LineEndType.None), Map((0x01D0, value)).Head);
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    public void PatternLine_AndLineOff()
    {
        // The bitmap of the 50 percent pattern is a checkerboard: 0xAA and 0x55 in turn.
        byte[] store = PptRecords.Container(0xF001, 1, BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, BlipRecords.PatternPng(0xAA55AA55AA55AA55))));
        var fixture = F.LoadWith(PptRecords.Join(F.DrawingGroupAtom(), store), F.Drawing([F.Shape(1, (0x01C4, 1), (0x41C5, 1), (0x01C0, 0xFF), (0x01C2, 0xFF0000))]));

        Assert.AreEqual(Fill.Pattern(PresetPattern.Percent50, ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(0, 0, 255)), ((AutoShape)fixture.Shapes[0]).Format.Line!.Fill);
        Assert.AreEqual(new LineProperties(fill: Fill.None), Map((0x01FF, 0x00080000), (0x01CB, 38100)));
    }

    [TestMethod]
    [Requirement("FR-PPT-142")]
    public void ExtrudedShape_LeavesTheLineFillOut()
    {
        LineProperties filled = Map((0x02BF, 0x00080008), (0x01CB, 38100));
        LineProperties unfilled = Map((0x02BF, 0x00080008), (0x01BF, 0x00100000));

        Assert.IsNull(filled.Fill);
        Assert.AreEqual(38100, filled.Width!.Value.Emu);
        Assert.IsNotNull(unfilled.Fill);
    }

    [TestMethod]
    [Requirement("FR-PPT-140")]
    public void Placeholder_DeclaresItsOwnLineOnly()
    {
        Assert.IsNull(LineMapper.Map(F.Format(1, true)));
        Assert.IsNull(LineMapper.Map(F.Format(1, true, (0x01CB, 38100))));
        Assert.AreEqual(new LineProperties(new Length(38100)), LineMapper.Map(F.Format(1, true, (0x01CB, 38100), (0x01FF, 0x00080008))));
    }

    private static LineProperties Map(params (ushort Id, object Value)[] properties)
    {
        return LineMapper.Map(F.Format(1, false, properties))!;
    }
}
