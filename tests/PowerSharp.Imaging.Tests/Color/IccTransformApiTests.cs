// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Linq;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-619")]
[Requirement("FR-IMG-620")]
[Requirement("TR-IMG-026")]
public sealed class IccTransformApiTests
{
    private const float Step = 1f / 255;

    private static IccTransform Of(string name)
    {
        return IccTransform.ToSrgb(IccProfile.Parse(IccTestProfile.Corpus().Single(p => p.Name == name).Data));
    }

    private static void AssertNear(ColorF expected, ReadOnlySpan<byte> rgb, string message)
    {
        Assert.AreEqual(expected.R, rgb[0] / 255f, Step, message);
        Assert.AreEqual(expected.G, rgb[1] / 255f, Step, message);
        Assert.AreEqual(expected.B, rgb[2] / 255f, Step, message);
    }

    // The colours of MatrixTrcTests, which come from Little CMS.
    [TestMethod]
    [DataRow("v2-gamma", 0xC89664, 0xD99761)]
    [DataRow("v2-gamma", 0x1E78C8, 0x0079CC)]
    [DataRow("v4-para3", 0xC89664, 0xD1935B)]
    [DataRow("v4-para4", 0x402010, 0x674429)]
    public void ConvertColor_GivesTheReferenceColour(string name, int source, int expected)
    {
        ColorF color = Of(name).ConvertColor([(source >> 16) / 255f, ((source >> 8) & 255) / 255f, (source & 255) / 255f]);

        Assert.AreEqual((expected >> 16) / 255f, color.R, 1.5f * Step);
        Assert.AreEqual(((expected >> 8) & 255) / 255f, color.G, 1.5f * Step);
        Assert.AreEqual((expected & 255) / 255f, color.B, 1.5f * Step);
        Assert.AreEqual(1f, color.A);
    }

    [TestMethod]
    public void BulkConversions_AreWithinOneStepOfSingleConversions()
    {
        const int Count = 4096;
        var random = new Random(14);
        foreach ((string name, byte[] data) in IccTestProfile.Corpus())
        {
            var transform = IccTransform.ToSrgb(IccProfile.Parse(data));
            bool gray = name.StartsWith("gray", StringComparison.Ordinal);
            int components = gray ? 1 : 3;
            byte[] source8 = new byte[Count * components];
            ushort[] source16 = new ushort[Count * (components + 1)];
            random.NextBytes(source8);
            for (int i = 0; i < source16.Length; i++)
            {
                source16[i] = (ushort)random.Next(i < 2000 ? 1500 : 65536);
            }

            byte[] rgb = new byte[Count * 3];
            byte[] rgba = new byte[Count * 4];
            transform.ConvertPixels(source8, gray ? PixelFormat.Gray8 : PixelFormat.Rgb24, rgb, PixelFormat.Rgb24, Count);
            transform.ConvertPixels16(source16, components + 1, rgba, Count);

            float[] color = new float[components];
            for (int i = 0; i < Count; i++)
            {
                for (int c = 0; c < components; c++)
                {
                    color[c] = source8[(i * components) + c] / 255f;
                }

                AssertNear(transform.ConvertColor(color), rgb.AsSpan(i * 3, 3), $"{name}, 8 bits, pixel {i}");
                for (int c = 0; c < components; c++)
                {
                    color[c] = source16[(i * (components + 1)) + c] / 65535f;
                }

                AssertNear(transform.ConvertColor(color), rgba.AsSpan(i * 4, 3), $"{name}, 16 bits, pixel {i}");
                Assert.AreEqual(source16[(i * (components + 1)) + components] / 65535f, rgba[(i * 4) + 3] / 255f, Step);
            }
        }
    }

    [TestMethod]
    public void ConvertPixels_HandlesTheOrderAlphaAndDepthOfTheFormats()
    {
        IccTransform transform = Of("v2-gamma");
        byte[] rgb = new byte[3];
        transform.ConvertPixels([200, 150, 100], PixelFormat.Rgb24, rgb, PixelFormat.Rgb24, 1);

        byte[] straight = new byte[4];
        transform.ConvertPixels([200, 150, 100, 128], PixelFormat.Rgba32, straight, PixelFormat.Rgba32, 1);
        CollectionAssert.AreEqual(new byte[] { rgb[0], rgb[1], rgb[2], 128 }, straight);

        byte[] bgr = new byte[4];
        transform.ConvertPixels([200, 150, 100, 128], PixelFormat.Rgba32, bgr, PixelFormat.Bgra32Premultiplied, 1);
        Assert.AreEqual(rgb[2] * 128 / 255.0, bgr[0], 1);
        Assert.AreEqual(rgb[1] * 128 / 255.0, bgr[1], 1);
        Assert.AreEqual(rgb[0] * 128 / 255.0, bgr[2], 1);
        Assert.AreEqual(128, bgr[3]);

        // 100, 75, 50 at alpha 128 is 199, 149, 100 unpremultiplied.
        byte[] fromPremultiplied = new byte[3];
        transform.ConvertPixels([50, 75, 100, 128], PixelFormat.Bgra32Premultiplied, fromPremultiplied, PixelFormat.Rgb24, 1);
        for (int c = 0; c < 3; c++)
        {
            Assert.AreEqual(rgb[c], fromPremultiplied[c], 2.0);
        }

        byte[] transparent = [9, 9, 9, 0];
        transform.ConvertPixels(transparent, PixelFormat.Rgba32Premultiplied, transparent, PixelFormat.Rgba32Premultiplied, 1);
        CollectionAssert.AreEqual(new byte[4], transparent);

        byte[] wide = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(wide, 200 * 257);
        BinaryPrimitives.WriteUInt16LittleEndian(wide.AsSpan(2), 150 * 257);
        BinaryPrimitives.WriteUInt16LittleEndian(wide.AsSpan(4), 100 * 257);
        BinaryPrimitives.WriteUInt16LittleEndian(wide.AsSpan(6), 12345);
        transform.ConvertPixels(wide, PixelFormat.Rgba64, wide, PixelFormat.Rgba64, 1);
        for (int c = 0; c < 3; c++)
        {
            Assert.AreEqual(rgb[c], BinaryPrimitives.ReadUInt16LittleEndian(wide.AsSpan(c * 2)) / 257.0, 0.6);
        }

        Assert.AreEqual(12345, BinaryPrimitives.ReadUInt16LittleEndian(wide.AsSpan(6)));
    }

    [TestMethod]
    public void ArgumentsThatDoNotFit_AreRefused()
    {
        IccTransform rgb = Of("v2-gamma");
        IccTransform gray = Of("gray-v2");

        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertColor([0.5f]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels(new byte[1], PixelFormat.Gray8, new byte[3], PixelFormat.Rgb24, 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels(new byte[3], PixelFormat.Rgb24, new byte[3], PixelFormat.Gray8, 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels(new byte[4], PixelFormat.Cmyk32, new byte[4], PixelFormat.Rgba32, 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => gray.ConvertPixels(new byte[3], PixelFormat.Rgb24, new byte[3], PixelFormat.Rgb24, 1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels(new byte[5], PixelFormat.Rgb24, new byte[6], PixelFormat.Rgb24, 2));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels(new byte[6], PixelFormat.Rgb24, new byte[5], PixelFormat.Rgb24, 2));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels(new byte[6], PixelFormat.Rgb24, new byte[6], PixelFormat.Rgb24, int.MaxValue));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => rgb.ConvertPixels([], PixelFormat.Rgb24, [], PixelFormat.Rgb24, -1));
        _ = Assert.ThrowsExactly<ArgumentException>(() => rgb.ConvertPixels16(new ushort[5], 5, new byte[4], 1));
    }

    [TestMethod]
    public void AnIntentThatTheProfileDoesNotSupport_IsReplacedByThatOfTheHeader()
    {
        byte[] data = IccTestProfile.Rgb(IccTestProfile.WideGamut, IccTestProfile.Curve(563), 4, ("A2B0", IccTestProfile.Text("table")));
        data[67] = (byte)IccRenderingIntent.MediaRelativeColorimetric;
        var tables = IccProfile.Parse(data);
        IccTransform matrix = Of("v2-gamma");

        Assert.AreEqual(IccRenderingIntent.MediaRelativeColorimetric, IccTransform.ToSrgb(tables).Intent);
        Assert.AreEqual(IccRenderingIntent.Perceptual, IccTransform.ToSrgb(tables, IccRenderingIntent.Perceptual).Intent);
        Assert.AreEqual(IccRenderingIntent.MediaRelativeColorimetric, IccTransform.ToSrgb(tables, IccRenderingIntent.Saturation).Intent);
        Assert.AreEqual(IccRenderingIntent.Perceptual, matrix.Intent);
    }

    [TestMethod]
    public void AbsoluteColorimetric_KeepsTheMediaWhiteOfAProfileThatIsNotForADisplay()
    {
        // A medium of half the luminance: white is sRGB(0.5) = 0.7354.
        byte[] data = IccTestProfile.Build(
            "RGB ",
            "XYZ ",
            4,
            ("wtpt", IccTestProfile.Xyz(0.4821, 0.5, 0.41245)),
            ("rXYZ", IccTestProfile.Xyz(0.4361, 0.2225, 0.0139)),
            ("gXYZ", IccTestProfile.Xyz(0.3851, 0.7169, 0.0971)),
            ("bXYZ", IccTestProfile.Xyz(0.1431, 0.0606, 0.7141)),
            ("rTRC", IccTestProfile.Curve(563)),
            ("gTRC", IccTestProfile.Curve(563)),
            ("bTRC", IccTestProfile.Curve(563)));
        var display = IccProfile.Parse(data);
        "prtr"u8.CopyTo(data.AsSpan(12));
        var output = IccProfile.Parse(data);

        Assert.AreEqual(0.7354f, IccTransform.ToSrgb(output, IccRenderingIntent.IccAbsoluteColorimetric).ConvertColor([1f, 1f, 1f]).G, 0.002f);
        Assert.AreEqual(1f, IccTransform.ToSrgb(output, IccRenderingIntent.MediaRelativeColorimetric).ConvertColor([1f, 1f, 1f]).G, 0.002f);
        Assert.AreEqual(1f, IccTransform.ToSrgb(display, IccRenderingIntent.IccAbsoluteColorimetric).ConvertColor([1f, 1f, 1f]).G, 0.002f);
    }

    [TestMethod]
    public void AnUnsupportedProfile_IsRefused()
    {
        var cmyk = IccProfile.Parse(IccTestProfile.Build("CMYK", "Lab ", 4));

        Assert.IsFalse(IccTransform.TryToSrgb(cmyk, null, out IccTransform? transform));
        Assert.IsNull(transform);
        IccProfileException thrown = Assert.ThrowsExactly<IccProfileException>(() => IccTransform.ToSrgb(cmyk));
        Assert.AreEqual("PS1407", thrown.Code.ToString());
    }
}
