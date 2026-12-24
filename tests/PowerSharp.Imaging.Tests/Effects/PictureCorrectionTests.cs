// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging;
using PowerSharp.Imaging.Effects;
using PowerSharp.Imaging.Processing;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Effects;

/// <summary>
/// The picture corrections (T10.13.01). The expected values follow from the formulas of <c>docs/research/picture-corrections.md</c>; the comparison with PowerPoint is open.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-170")]
[Requirement("FR-FMT-172")]
public sealed class PictureCorrectionTests
{
    private static RasterImage Image(int width, params byte[] pixels)
    {
        var image = RasterImage.Create(width, pixels.Length / 4 / width, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            pixels.AsSpan(4 * width * y, 4 * width).CopyTo(image.GetRowSpan(y));
        }

        return image;
    }

    private static byte[] Bytes(RasterImage image)
    {
        using (image)
        {
            byte[] bytes = new byte[4 * image.Width * image.Height];
            for (int y = 0; y < image.Height; y++)
            {
                image.GetRowSpan(y)[..(4 * image.Width)].CopyTo(bytes.AsSpan(4 * image.Width * y));
            }

            return bytes;
        }
    }

    // A gradient with color, and with an alpha that is not opaque everywhere.
    private static byte[] Ramp(int width, int height)
    {
        byte[] pixels = new byte[4 * width * height];
        for (int i = 0; i < width * height; i++)
        {
            pixels[4 * i] = (byte)(i * 7);
            pixels[(4 * i) + 1] = (byte)(255 - (i * 3));
            pixels[(4 * i) + 2] = (byte)(i * 13);
            pixels[(4 * i) + 3] = (byte)(i % 3 == 0 ? 128 : 255);
        }

        return pixels;
    }

    [TestMethod]
    public void NeutralValues_ChangeNothing()
    {
        byte[] pixels = Ramp(9, 7);
        using RasterImage image = Image(9, pixels);

        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.AdjustBrightnessContrast(image, 0, 0)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.AdjustSaturation(image, 1)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.AdjustTemperature(image, PictureCorrections.NeutralTemperature)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.SharpenSoften(image, 0)));
        CollectionAssert.AreEqual(pixels, Bytes(PixelConverter.Convert(image, PixelFormat.Rgba32)), "The source has changed.");
    }

    [TestMethod]
    [DataRow(1, 0, 255, 255, 255)]
    [DataRow(-1, 0, 0, 0, 0)]
    [DataRow(0, -1, 127, 127, 127)]
    [DataRow(0, 1, 0, 255, 255)]
    [DataRow(0.2, 0, 115, 179, 251)] // v + 51
    [DataRow(0, 0.5, 0, 128, 255)] // 2 (v - 127.5) + 127.5, rounded down
    public void BrightnessAndContrast_FollowTheFormula(double brightness, double contrast, int r, int g, int b)
    {
        using RasterImage image = Image(1, 64, 128, 200, 77);

        CollectionAssert.AreEqual(new[] { (byte)r, (byte)g, (byte)b, (byte)77 }, Bytes(PictureCorrections.AdjustBrightnessContrast(image, brightness, contrast)));
    }

    [TestMethod]
    public void Saturation_MovesTheChannelsFromTheGrayOfThePixel()
    {
        // The gray is (2125 x 200 + 7154 x 100 + 721 x 50) / 10000 = 117.645.
        using RasterImage image = Image(1, 200, 100, 50, 255);

        CollectionAssert.AreEqual(new byte[] { 118, 118, 118, 255 }, Bytes(PictureCorrections.AdjustSaturation(image, 0)));
        CollectionAssert.AreEqual(new byte[] { 159, 109, 84, 255 }, Bytes(PictureCorrections.AdjustSaturation(image, 0.5)));
        CollectionAssert.AreEqual(new byte[] { 255, 82, 0, 255 }, Bytes(PictureCorrections.AdjustSaturation(image, 2)));
    }

    [TestMethod]
    public void Temperature_MakesAPictureBluerBelowTheNeutralOne_AndMoreOrangeAbove()
    {
        using RasterImage image = Image(1, 128, 128, 128, 255);

        byte[] cool = Bytes(PictureCorrections.AdjustTemperature(image, 4700));
        byte[] warm = Bytes(PictureCorrections.AdjustTemperature(image, 11200));

        Assert.IsTrue(cool[0] < cool[1] && cool[1] < cool[2], string.Join(' ', cool));
        Assert.IsTrue(warm[0] > warm[1] && warm[1] > warm[2], string.Join(' ', warm));
        for (int kelvin = PictureCorrections.MinTemperature; kelvin <= PictureCorrections.MaxTemperature; kelvin += 500)
        {
            using RasterImage dark = Image(1, 0, 0, 0, 9);
            CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 9 }, Bytes(PictureCorrections.AdjustTemperature(dark, kelvin)));
        }
    }

    [TestMethod]
    public void Softening_IsTheBlur_AndSharpeningGoesTheOtherWay()
    {
        // One bright pixel in the middle of 5 by 5: 6 x 6 of the 256 parts stay there, 4 x 6 come to its neighbor.
        byte[] pixels = [.. Enumerable.Range(0, 25).SelectMany(static i => new byte[] { (byte)(i == 12 ? 200 : 40), 40, 40, 255 })];
        using RasterImage image = Image(5, pixels);

        byte[] soft = Bytes(PictureCorrections.SharpenSoften(image, -1));
        byte[] sharp = Bytes(PictureCorrections.SharpenSoften(image, 0.5));

        Assert.AreEqual(Math.Round(40 + (160 * 36 / 256.0)), soft[4 * 12]);
        Assert.AreEqual(Math.Round(40 + (160 * 24 / 256.0)), soft[4 * 11]);
        Assert.AreEqual(soft[4 * 11], soft[4 * 7]);
        Assert.AreEqual(255, sharp[4 * 12]);
        Assert.AreEqual(40 - 15, sharp[4 * 11]);
        Assert.AreEqual(40, sharp[(4 * 12) + 1]);
    }

    [TestMethod]
    public void TheColorOfTransparentPixels_DoesNotBleed()
    {
        using RasterImage image = Image(3, 255, 0, 0, 0, 10, 20, 30, 255, 10, 20, 30, 255);

        byte[] soft = Bytes(PictureCorrections.SharpenSoften(image, -1));

        CollectionAssert.AreEqual(new byte[] { 255, 0, 0, 0, 10, 20, 30, 255, 10, 20, 30, 255 }, soft);
    }

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(1, 4)]
    [DataRow(4, 1)]
    [DataRow(2, 2)]
    public void APlainPicture_StaysAsItIs_AtEverySize(int width, int height)
    {
        byte[] pixels = [.. Enumerable.Range(0, width * height).SelectMany(static _ => new byte[] { 90, 60, 30, 255 })];
        using RasterImage image = Image(width, pixels);

        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.SharpenSoften(image, 1)));
        CollectionAssert.AreEqual(pixels, Bytes(PictureCorrections.SharpenSoften(image, -1)));
    }

    /// <summary>The bytes of every correction are the same on every machine.</summary>
    [TestMethod]
    public void TheResults_AreFixed()
    {
        using RasterImage image = Image(16, Ramp(16, 16));
        byte[] all =
        [
            .. Bytes(PictureCorrections.AdjustBrightnessContrast(image, 0.13, -0.37)),
            .. Bytes(PictureCorrections.AdjustSaturation(image, 1.7)),
            .. Bytes(PictureCorrections.AdjustTemperature(image, 3100)),
            .. Bytes(PictureCorrections.AdjustTemperature(image, 9700)),
            .. Bytes(PictureCorrections.SharpenSoften(image, 0.6)),
        ];

        Assert.AreEqual("8DF40A7D0DFA7C02123B899E65CF853E0351C0743E83C5BBD9237D43222A0FA8", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(all)));
    }

    [TestMethod]
    public void ValuesOutsideTheRanges_AreRefused()
    {
        using RasterImage image = Image(1, 1, 2, 3, 4);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustBrightnessContrast(image, 1.1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustBrightnessContrast(image, 0, double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustSaturation(image, 4.1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.AdjustTemperature(image, 1499));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PictureCorrections.SharpenSoften(image, -1.1));
        Assert.ThrowsExactly<ArgumentNullException>(static () => PictureCorrections.AdjustSaturation(null!, 1));
    }
}
