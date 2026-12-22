// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>Tests of mapping modes and world transforms (T14.05.01, spec 14 section 6.7.2). The device has 1000 pixels on 254 mm in both directions.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-395")]
[Requirement("RR-IMG-002")]
public sealed class MappingModeTests
{
    private const int Red = 0x0000FF;

    // Finds the device box of a logical rectangle by its corners: just inside is painted, just outside is not.
    private static void AssertBox(EmfBuilder builder, int[] logical, float left, float top, float right, float bottom)
    {
        byte[] data = builder.NoPen().Brush(1, Red).Rectangle(logical[0], logical[1], logical[2], logical[3]).ToArray();
        using var image = new MetafileSampler(data);
        const float Near = 0.1f;
        float x = (left + right) / 2;
        float y = (top + bottom) / 2;
        Assert.AreEqual("FF0000", image.At(left + Near, y), "left");
        Assert.AreEqual("FFFFFF", image.At(left - Near, y), "left");
        Assert.AreEqual("FF0000", image.At(right - Near, y), "right");
        Assert.AreEqual("FFFFFF", image.At(right + Near, y), "right");
        Assert.AreEqual("FF0000", image.At(x, top + Near), "top");
        Assert.AreEqual("FFFFFF", image.At(x, top - Near), "top");
        Assert.AreEqual("FF0000", image.At(x, bottom - Near), "bottom");
        Assert.AreEqual("FFFFFF", image.At(x, bottom + Near), "bottom");
    }

    // One unit in millimeters: MM_LOMETRIC 0.1, MM_HIMETRIC 0.01, MM_LOENGLISH 0.254, MM_HIENGLISH 0.0254, MM_TWIPS 25.4 / 1440.
    [TestMethod]
    [DataRow(2, 0.1)]
    [DataRow(3, 0.01)]
    [DataRow(4, 0.254)]
    [DataRow(5, 0.0254)]
    [DataRow(6, 25.4 / 1440)]
    public void MetricModes_HaveYUpwards(int mode, double millimeters)
    {
        double scale = millimeters / 0.254;
        int right = (int)(60 / scale);
        int top = (int)(40 / scale);

        // The origin is moved down by 80 pixels.
        AssertBox(
            new EmfBuilder().Record(17, mode).Record(12, 10, 80), [0, 0, right, top], 10, (float)(80 - (top * scale)), (float)(10 + (right * scale)), 80);
    }

    [TestMethod]
    public void TextMode_IgnoresExtents()
    {
        AssertBox(new EmfBuilder().Record(17, 1).Record(9, 500, 500).Record(11, 10, 10).Record(10, 5, 5).Record(12, 20, 30), [10, 10, 40, 50], 25, 35, 55, 75);
    }

    [TestMethod]
    public void AnisotropicMode_ScalesBothAxes()
    {
        // x: (l - 100) * 50 / 200 + 10; y: (l - 0) * -100 / 400 + 90.
        AssertBox(
            new EmfBuilder().Record(17, 8).Record(9, 200, 400).Record(11, 50, -100).Record(10, 100, 0).Record(12, 10, 90), [140, 40, 300, 280], 20, 20, 60, 80);
    }

    [TestMethod]
    public void IsotropicMode_ShrinksTheLongerAxis()
    {
        // 100 / 100 and 50 / 100: both axes get the smaller factor, 0.5.
        AssertBox(new EmfBuilder().Record(17, 7).Record(9, 100, 100).Record(11, 100, 50), [20, 40, 100, 120], 10, 20, 50, 60);
    }

    [TestMethod]
    public void WorldTransform_ComesBeforeThePage()
    {
        // World: x * 2 + 10, y * 3; page: * 0.5.
        AssertBox(
            new EmfBuilder().Record(17, 8).Record(9, 100, 100).Record(11, 50, 50).Record(35, 2f, 0f, 0f, 3f, 10f, 0f), [5, 20, 45, 40], 10, 30, 50, 60);
    }

    // Set to a scale of 2, then changed by a translation of (10, 0).
    [TestMethod]
    [DataRow(1, 20, 60)]
    [DataRow(2, 60, 140)]
    [DataRow(3, 50, 130)]
    [DataRow(4, 30, 70)]
    public void ModifyWorldTransform(int mode, float left, float right)
    {
        // Identity: 20..60. Left multiply: (x + 10) * 2. Right multiply: x * 2 + 10. Set: x + 10.
        AssertBox(
            new EmfBuilder(200).Record(35, 2f, 0f, 0f, 1f, 0f, 0f).Record(36, 1f, 0f, 0f, 1f, 10f, 0f, mode), [20, 20, 60, 50], left, 20, right, 50);
    }

    [TestMethod]
    public void ScaleWindowAndViewport_MultiplyTheExtents()
    {
        // The window extent 100 * 2 / 1 is on the viewport extent 100 * 1 / 2: a quarter.
        AssertBox(
            new EmfBuilder().Record(17, 8).Record(9, 100, 100).Record(11, 100, 100).Record(32, 2, 1, 2, 1).Record(31, 1, 2, 1, 2),
            [40, 80, 200, 240], 10, 20, 50, 60);
    }

    [TestMethod]
    public void TransformThatIsNotFinite_IsNotTaken()
    {
        AssertBox(new EmfBuilder().Record(35, float.NaN, 0f, 0f, 1f, 0f, 0f), [20, 20, 60, 50], 20, 20, 60, 50);
    }
}
