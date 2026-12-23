// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Tests.Imaging;

/// <summary>Tests of the comparison of fills and lines (FR-TST-141).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-141")]
public sealed class FlatAreasTests
{
    [TestMethod]
    public void EqualPictures_HaveNoDifference()
    {
        FlatAreaComparison result = FlatAreas.Compare(Draw(200, 0), Draw(200, 0));

        Assert.AreEqual((0, 0), (result.FlatDifference, result.EdgeDifference));

        // The line takes one column of 40, and the two columns on each side of it are not flat.
        Assert.AreEqual(35d / 40, result.FlatShare, 1e-9);
    }

    [TestMethod]
    public void AnotherFill_IsAFlatDifference()
    {
        Assert.AreEqual(5, FlatAreas.Compare(Draw(200, 0), Draw(205, 0)).FlatDifference);
    }

    [TestMethod]
    public void ALineOverTwoPixels_DiffersLessThanAMissingOne()
    {
        // The line has the color 0 on 200: as two half covered columns it is 100.
        FlatAreaComparison smoothed = FlatAreas.Compare(Draw(200, 0), Draw(200, 100, 2));
        FlatAreaComparison missing = FlatAreas.Compare(Draw(200, 0), Draw(200, 200));

        Assert.AreEqual((0, 100), (smoothed.FlatDifference, smoothed.EdgeDifference));
        Assert.AreEqual(200, missing.EdgeDifference);
    }

    [TestMethod]
    public void OtherSizes_AreRefused()
    {
        _ = Assert.Throws<ArgumentException>(static () => _ = FlatAreas.Compare(new RgbaImage(2, 2), new RgbaImage(3, 2)));
    }

    private static RgbaImage Draw(byte fill, byte line, int width = 1)
    {
        var image = new RgbaImage(40, 20);
        for (int i = 0; i < 40 * 20; i++)
        {
            int x = i % 40;
            byte value = x >= 20 && x < 20 + width ? line : fill;
            image[x, i / 40] = (value, value, value, 255);
        }

        return image;
    }
}
