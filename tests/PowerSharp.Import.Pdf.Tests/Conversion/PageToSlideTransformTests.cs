// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Conversion;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Conversion;

/// <summary>Tests of <see cref="PageToSlideTransform"/> (T31.06.07): the corners of the page for each rotation and fit.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-IMP-001")]
[Requirement("FR-IMP-273")]
public sealed class PageToSlideTransformTests
{
    // The box is 100 by 50 units of 2 points and the slide 400 by 400 points. Upright the page is 200 by 100 points and turned by 90 degrees 100 by 200, so
    // Contain and Cover scale by 2 and 4. The values are the slide points of the bottom left and top right corner of the box.
    [TestMethod]
    [DataRow(0, PageFit.Contain, 0, 300, 400, 100)]
    [DataRow(0, PageFit.Cover, -200, 400, 600, 0)]
    [DataRow(0, PageFit.Stretch, 0, 400, 400, 0)]
    [DataRow(0, PageFit.None, 0, 100, 200, 0)]
    [DataRow(90, PageFit.Contain, 100, 0, 300, 400)]
    [DataRow(90, PageFit.Cover, 0, -200, 400, 600)]
    [DataRow(90, PageFit.Stretch, 0, 0, 400, 400)]
    [DataRow(90, PageFit.None, 0, 0, 100, 200)]
    [DataRow(180, PageFit.Contain, 400, 100, 0, 300)]
    [DataRow(180, PageFit.Cover, 600, 0, -200, 400)]
    [DataRow(180, PageFit.Stretch, 400, 0, 0, 400)]
    [DataRow(180, PageFit.None, 200, 0, 0, 100)]
    [DataRow(270, PageFit.Contain, 300, 400, 100, 0)]
    [DataRow(270, PageFit.Cover, 400, 600, 0, -200)]
    [DataRow(270, PageFit.Stretch, 400, 400, 0, 0)]
    [DataRow(270, PageFit.None, 100, 200, 0, 0)]
    public void Corners_AreMapped(int rotation, object fit, double left, double bottom, double right, double top)
    {
        var page = new PageGeometry(new PdfRectangle(10, 20, 110, 70), 2, rotation);
        PdfMatrix transform = PageToSlideTransform.Create(page, 400, 400, (PageFit)fit);

        AssertPoint(left, bottom, transform.Transform(10, 20));
        AssertPoint(right, top, transform.Transform(110, 70));
        Assert.IsTrue(transform.TryInvert(out PdfMatrix back));
        AssertPoint(10, 70, back.Transform(transform.Transform(10, 70)));
    }

    [TestMethod]
    public void Emu_AreRoundedOnceAwayFromZero()
    {
        Assert.AreEqual(12_700, PageToSlideTransform.ToEmu(1).Emu);
        Assert.AreEqual(3, PageToSlideTransform.ToEmu(2.5 / 12_700).Emu);
        Assert.AreEqual(-3, PageToSlideTransform.ToEmu(-2.5 / 12_700).Emu);
        Assert.AreEqual(0, PageToSlideTransform.ToEmu(double.NaN).Emu);
        Assert.AreEqual(27_273_042_316_900, PageToSlideTransform.ToEmu(double.PositiveInfinity).Emu);
        Assert.AreEqual(-27_273_042_316_900, PageToSlideTransform.ToEmu(-1e30).Emu);
    }

    [TestMethod]
    public void BadArguments_Throw()
    {
        var page = new PageGeometry(new PdfRectangle(0, 0, 1, 1), 1, 0);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PageToSlideTransform.Create(page, 0, 1, PageFit.None));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PageToSlideTransform.Create(page, 1, 1, (PageFit)9));
    }

    private static void AssertPoint(double x, double y, PdfPoint actual)
    {
        Assert.AreEqual(x, actual.X, 1e-9);
        Assert.AreEqual(y, actual.Y, 1e-9);
    }
}
