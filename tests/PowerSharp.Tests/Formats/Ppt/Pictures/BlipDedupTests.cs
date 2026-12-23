// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Drawing;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>Equal and missing blips (T22.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlipDedupTests
{
    [TestMethod]
    [Requirement("FR-PPT-176")]
    public void TwoEntriesWithEqualData_AreOneImage()
    {
        byte[] png = BlipRecords.PatternPng(1);
        DrawingFixture fixture = BlipStoreReaderTests.Load(
            [BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, png)), BlipRecords.Entry(6, null, 0)],
            BlipRecords.Bitmap(0xF01E, 0x6E1, png),
            F.ShapeRecord(75, 2049, F.HaveTypeFlag, [(0x0104, 1)]),
            F.ShapeRecord(75, 2050, F.HaveTypeFlag, [(0x0104, 2)]));

        ImageReference? first = ((PictureFrame)fixture.Shapes[0]).Image;
        ImageReference? second = ((PictureFrame)fixture.Shapes[1]).Image;
        Assert.IsNotNull(first);
        Assert.AreEqual(first, second);
        Assert.HasCount(1, fixture.Presentation.Images);
    }

    [TestMethod]
    [Requirement("FR-PPT-177")]
    public void DanglingReference_IsAnEmptyPictureReportedOnce()
    {
        DrawingFixture fixture = BlipStoreReaderTests.Load(
            [BlipRecords.Entry(6, null)],
            null,
            F.ShapeRecord(75, 2049, F.HaveTypeFlag, [(0x0104, 1)]),
            F.ShapeRecord(75, 2050, F.HaveTypeFlag, [(0x0104, 1)]),
            F.ShapeRecord(75, 2051, F.HaveTypeFlag, [(0x0104, 99)]));

        Assert.HasCount(3, fixture.Shapes);
        foreach (Shape shape in fixture.Shapes)
        {
            Assert.IsNull(((PictureFrame)shape).Fill.Blip.Image);
        }

        Assert.AreEqual("PS2209 PS2209", string.Join(' ', fixture.Codes));
    }
}
