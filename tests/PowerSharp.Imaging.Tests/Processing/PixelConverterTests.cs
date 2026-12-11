// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// Tests of the pixel-format conversion matrix (T14.12.01, FR-IMG-580, FR-IMG-582, TR-IMG-018): every pair of formats against a
/// per-pixel reference written from the formulas of spec 14 section 6.11.1, scalar against vector paths, exhaustive checks of the 8-bit
/// and 16-bit scalings, the premultiplication round trips, and the allocation-free promise.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-580")]
public sealed class PixelConverterTests
{
    private static readonly PixelFormat[] s_formats = Enum.GetValues<PixelFormat>();

    // Widths around the chunk size (256), the vector width (4 pixels), and the byte boundaries of the sub-byte formats.
    private static readonly int[] s_widths = [1, 2, 3, 5, 7, 8, 9, 15, 16, 17, 31, 255, 256, 257, 300, 513];

    // ------------------------------------------------------------------ the reference model

    /// <summary>A straight pixel at the depth of its source: 8 bits, or 16 bits when <c>Wide</c>.</summary>
    private readonly record struct Straight(int R, int G, int B, int A, bool Wide);

    private static bool IsIndexed(PixelFormat format)
    {
        return format is PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8;
    }

    // Exactly rounded x / 255, written without the shift trick of the specification.
    private static int Round255(int x)
    {
        return ((2 * x) + 255) / 510;
    }

    private static int Word(byte[] row, int index)
    {
        return row[2 * index] | (row[(2 * index) + 1] << 8);
    }

    private static int To8(int sample16)
    {
        return ((sample16 * 255) + 32_767) / 65_535;
    }

    private static int Unpremultiplied(int color, int alpha)
    {
        return alpha == 0 ? 0 : Math.Min(255, ((color * 255) + (alpha / 2)) / alpha);
    }

    private static int GetIndex(byte[] row, int pixel, int bits)
    {
        int perByte = 8 / bits;
        int shift = 8 - bits - (bits * (pixel % perByte));
        return (row[pixel / perByte] >> shift) & ((1 << bits) - 1);
    }

    private static Straight Decode(PixelFormat format, byte[] row, int i, byte[] palette)
    {
        switch (format)
        {
            case PixelFormat.Gray8:
                return new Straight(row[i], row[i], row[i], 255, false);
            case PixelFormat.Gray16:
                int gray16 = Word(row, i);
                return new Straight(gray16, gray16, gray16, 65_535, true);
            case PixelFormat.GrayAlpha16:
                return new Straight(row[2 * i], row[2 * i], row[2 * i], row[(2 * i) + 1], false);
            case PixelFormat.Rgb24:
                return new Straight(row[3 * i], row[(3 * i) + 1], row[(3 * i) + 2], 255, false);
            case PixelFormat.Rgb48:
                return new Straight(Word(row, 3 * i), Word(row, (3 * i) + 1), Word(row, (3 * i) + 2), 65_535, true);
            case PixelFormat.Rgba32:
                return new Straight(row[4 * i], row[(4 * i) + 1], row[(4 * i) + 2], row[(4 * i) + 3], false);
            case PixelFormat.Rgba64:
                return new Straight(Word(row, 4 * i), Word(row, (4 * i) + 1), Word(row, (4 * i) + 2), Word(row, (4 * i) + 3), true);
            case PixelFormat.Rgba32Premultiplied:
                int alpha = row[(4 * i) + 3];
                return new Straight(Unpremultiplied(row[4 * i], alpha), Unpremultiplied(row[(4 * i) + 1], alpha), Unpremultiplied(row[(4 * i) + 2], alpha), alpha, false);
            case PixelFormat.Bgra32Premultiplied:
                int bgraAlpha = row[(4 * i) + 3];
                return new Straight(Unpremultiplied(row[(4 * i) + 2], bgraAlpha), Unpremultiplied(row[(4 * i) + 1], bgraAlpha), Unpremultiplied(row[4 * i], bgraAlpha), bgraAlpha, false);
            case PixelFormat.Cmyk32:
                int key = row[(4 * i) + 3];
                return new Straight(Round255((255 - row[4 * i]) * (255 - key)), Round255((255 - row[(4 * i) + 1]) * (255 - key)), Round255((255 - row[(4 * i) + 2]) * (255 - key)), 255, false);
            default:
                int index = GetIndex(row, i, format.GetBitsPerPixel());
                return index < palette.Length / 4
                    ? new Straight(palette[4 * index], palette[(4 * index) + 1], palette[(4 * index) + 2], palette[(4 * index) + 3], false)
                    : new Straight(0, 0, 0, 255, false);
        }
    }

    private static int Gray(Straight p)
    {
        return ((77 * p.R) + (150 * p.G) + (29 * p.B) + 128) >> 8;
    }

    // The samples of a pixel in a destination format, as the rules of PixelConverter say: the colour model changes at the depth of the source,
    // the samples are scaled afterwards, and the premultiplied and CMYK formats work at 8 bits.
    private static List<byte> Encode(Straight p, PixelFormat format)
    {
        var bytes = new List<byte>();
        void Word16(int value)
        {
            bytes.Add((byte)value);
            bytes.Add((byte)(value >> 8));
        }

        int r8 = p.Wide ? To8(p.R) : p.R;
        int g8 = p.Wide ? To8(p.G) : p.G;
        int b8 = p.Wide ? To8(p.B) : p.B;
        int a8 = p.Wide ? To8(p.A) : p.A;
        int Scale(int v8, int v16)
        {
            return p.Wide ? v16 : v8 * 257;
        }

        switch (format)
        {
            case PixelFormat.Gray8:
                bytes.Add((byte)(p.Wide ? To8(Gray(p)) : Gray(p)));
                break;
            case PixelFormat.Gray16:
                Word16(p.Wide ? Gray(p) : Gray(p) * 257);
                break;
            case PixelFormat.GrayAlpha16:
                bytes.Add((byte)(p.Wide ? To8(Gray(p)) : Gray(p)));
                bytes.Add((byte)a8);
                break;
            case PixelFormat.Rgb24:
                bytes.AddRange([(byte)r8, (byte)g8, (byte)b8]);
                break;
            case PixelFormat.Rgb48:
                Word16(Scale(r8, p.R));
                Word16(Scale(g8, p.G));
                Word16(Scale(b8, p.B));
                break;
            case PixelFormat.Rgba32:
                bytes.AddRange([(byte)r8, (byte)g8, (byte)b8, (byte)a8]);
                break;
            case PixelFormat.Rgba64:
                Word16(Scale(r8, p.R));
                Word16(Scale(g8, p.G));
                Word16(Scale(b8, p.B));
                Word16(Scale(a8, p.A));
                break;
            case PixelFormat.Rgba32Premultiplied:
                bytes.AddRange([(byte)Round255(r8 * a8), (byte)Round255(g8 * a8), (byte)Round255(b8 * a8), (byte)a8]);
                break;
            case PixelFormat.Bgra32Premultiplied:
                bytes.AddRange([(byte)Round255(b8 * a8), (byte)Round255(g8 * a8), (byte)Round255(r8 * a8), (byte)a8]);
                break;
            case PixelFormat.Cmyk32:
                int max = Math.Max(r8, Math.Max(g8, b8));
                if (max == 0)
                {
                    bytes.AddRange([0, 0, 0, 255]);
                }
                else
                {
                    bytes.AddRange([(byte)((((max - r8) * 255) + (max / 2)) / max), (byte)((((max - g8) * 255) + (max / 2)) / max), (byte)((((max - b8) * 255) + (max / 2)) / max), (byte)(255 - max)]);
                }

                break;
            default:
                throw new InvalidOperationException("Indexed formats are handled by the caller.");
        }

        return bytes;
    }

    private static byte[] Expected(byte[] source, PixelFormat sourceFormat, PixelFormat destinationFormat, int width, byte[] palette)
    {
        long rowBytes = destinationFormat.GetRowBytes(width);
        if (sourceFormat == destinationFormat)
        {
            return [.. source.AsSpan(0, (int)rowBytes)];
        }

        byte[] expected = new byte[rowBytes];
        if (sourceFormat is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied && destinationFormat is PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied)
        {
            // Premultiplied to premultiplied only exchanges red and blue, without rounding.
            for (int i = 0; i < width; i++)
            {
                expected[4 * i] = source[(4 * i) + 2];
                expected[(4 * i) + 1] = source[(4 * i) + 1];
                expected[(4 * i) + 2] = source[4 * i];
                expected[(4 * i) + 3] = source[(4 * i) + 3];
            }

            return expected;
        }

        if (IsIndexed(destinationFormat))
        {
            int bits = destinationFormat.GetBitsPerPixel();
            int sourceBits = sourceFormat.GetBitsPerPixel();
            for (int i = 0; i < width; i++)
            {
                int perByte = 8 / bits;
                expected[i / perByte] |= (byte)(GetIndex(source, i, sourceBits) << (8 - bits - (bits * (i % perByte))));
            }

            return expected;
        }

        int offset = 0;
        for (int i = 0; i < width; i++)
        {
            List<byte> pixel = Encode(Decode(sourceFormat, source, i, palette), destinationFormat);
            pixel.CopyTo(expected, offset);
            offset += pixel.Count;
        }

        return expected;
    }

    private static byte[] RandomBytes(Random random, int length)
    {
        byte[] bytes = new byte[length];
        random.NextBytes(bytes);
        return bytes;
    }

    private static byte[] Convert(byte[] source, PixelFormat sourceFormat, PixelFormat destinationFormat, int width, byte[] palette, bool vector)
    {
        long rowBytes = destinationFormat.GetRowBytes(width);

        // Guard bytes after the row: the kernels must not write past the pixels they were asked for.
        byte[] destination = new byte[rowBytes + 16];
        Array.Fill(destination, (byte)0xCD);
        PixelConverter.Convert(source, sourceFormat, destination.AsSpan(0, (int)rowBytes), destinationFormat, width, palette, null, null, vector);
        for (int i = (int)rowBytes; i < destination.Length; i++)
        {
            Assert.AreEqual((byte)0xCD, destination[i], $"{sourceFormat} to {destinationFormat}: byte {i} past the row was written.");
        }

        return [.. destination.AsSpan(0, (int)rowBytes)];
    }

    private static void AssertSame(byte[] expected, byte[] actual, string what)
    {
        Assert.HasCount(expected.Length, actual, what);
        for (int i = 0; i < expected.Length; i++)
        {
            if (expected[i] != actual[i])
            {
                Assert.Fail($"{what}: byte {i} is {actual[i]}, expected {expected[i]}.");
            }
        }
    }

    // ------------------------------------------------------------------ the matrix

    [TestMethod]
    public void CanConvert_AllPairs_OnlyAnIndexedDestinationNeedsAnIndexedSourceOfFewerOrEqualBits()
    {
        foreach (PixelFormat source in s_formats)
        {
            foreach (PixelFormat destination in s_formats)
            {
                bool expected = !IsIndexed(destination) || (IsIndexed(source) && destination.GetBitsPerPixel() >= source.GetBitsPerPixel());
                Assert.AreEqual(expected, PixelConverter.CanConvert(source, destination), $"{source} to {destination}");
            }
        }
    }

    [TestMethod]
    public void CanConvert_UndefinedFormat_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.CanConvert((PixelFormat)99, PixelFormat.Rgba32));
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.CanConvert(PixelFormat.Rgba32, (PixelFormat)99));
    }

    [TestMethod]
    public void ConvertRow_EveryPair_MatchesTheReferenceOfSection6111_ScalarAndVector()
    {
        Random random = TestRandom.Create();
        byte[] palette = RandomBytes(random, 4 * 150);
        int pairs = 0;
        foreach (PixelFormat source in s_formats)
        {
            foreach (PixelFormat destination in s_formats)
            {
                if (!PixelConverter.CanConvert(source, destination))
                {
                    continue;
                }

                pairs++;
                foreach (int width in s_widths)
                {
                    byte[] row = RandomBytes(random, (int)source.GetRowBytes(width));
                    byte[] expected = Expected(row, source, destination, width, palette);
                    string what = $"{source} to {destination}, width {width}";
                    AssertSame(expected, Convert(row, source, destination, width, palette, vector: false), what + " (scalar)");
                    AssertSame(expected, Convert(row, source, destination, width, palette, vector: true), what + " (vector)");
                }
            }
        }

        // 14 x 10 pairs to colour formats, plus the indexed to indexed pairs: 1 to 4 bits widen to 2, 4 and 8.
        Assert.AreEqual((14 * 10) + 10, pairs);
    }

    [TestMethod]
    public void ConvertRow_PublicEntry_GivesTheSameBytesAsTheInternalOne()
    {
        Random random = TestRandom.Create();
        byte[] row = RandomBytes(random, 4 * 77);
        byte[] expected = Convert(row, PixelFormat.Rgba32, PixelFormat.Bgra32Premultiplied, 77, [], vector: false);
        byte[] actual = new byte[4 * 77];

        PixelConverter.ConvertRow(row, PixelFormat.Rgba32, actual, PixelFormat.Bgra32Premultiplied, 77);

        AssertSame(expected, actual, "public ConvertRow");
    }

    [TestMethod]
    public void ConvertRow_WidthZero_WritesNothing()
    {
        byte[] destination = [1, 2, 3];

        PixelConverter.ConvertRow([], PixelFormat.Rgba32, destination, PixelFormat.Rgb24, 0);

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, destination);
    }

    [TestMethod]
    public void ConvertRow_SameFormat_CopiesTheRow()
    {
        Random random = TestRandom.Create();
        foreach (PixelFormat format in s_formats)
        {
            byte[] row = RandomBytes(random, (int)format.GetRowBytes(37));
            byte[] copy = new byte[row.Length];

            PixelConverter.ConvertRow(row, format, copy, format, 37, new byte[8]);

            CollectionAssert.AreEqual(row, copy, format.ToString());
        }
    }

    // ------------------------------------------------------------------ the formulas, with known values

    [TestMethod]
    public void Gray_PrimariesAndWhite_UseTheCoefficients77_150_29()
    {
        byte[] rgb = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255, 0, 0, 0];
        byte[] gray = new byte[5];

        PixelConverter.ConvertRow(rgb, PixelFormat.Rgb24, gray, PixelFormat.Gray8, 5);

        CollectionAssert.AreEqual(new byte[] { 77, 149, 29, 255, 0 }, gray); // 150 x 255 + 128 >> 8 is 149
    }

    [TestMethod]
    public void Gray_EverySampleOfAnRgbPixelOfEqualChannels_IsTheSample()
    {
        byte[] rgb = new byte[3 * 256];
        for (int i = 0; i < 256; i++)
        {
            rgb[3 * i] = rgb[(3 * i) + 1] = rgb[(3 * i) + 2] = (byte)i;
        }

        byte[] gray = new byte[256];
        PixelConverter.ConvertRow(rgb, PixelFormat.Rgb24, gray, PixelFormat.Gray8, 256);

        for (int i = 0; i < 256; i++)
        {
            Assert.AreEqual((byte)i, gray[i]);
        }
    }

    [TestMethod]
    public void GrayToRgb_ReplicatesTheSample_AndGrayAlphaKeepsTheAlpha()
    {
        byte[] source = [10, 200, 30, 40];
        byte[] rgba = new byte[8];

        PixelConverter.ConvertRow(source, PixelFormat.GrayAlpha16, rgba, PixelFormat.Rgba32, 2);

        CollectionAssert.AreEqual(new byte[] { 10, 10, 10, 200, 30, 30, 30, 40 }, rgba);
    }

    [TestMethod]
    public void Gray_SixteenBitColour_IsComputedAtSixteenBitsBeforeItIsReduced()
    {
        // 77 R + 150 G + 29 B + 128 >> 8 at 16 bits, then (v x 255 + 32,767) / 65,535.
        byte[] rgb48 = [0x34, 0x12, 0x78, 0x56, 0xBC, 0x9A];
        int r = 0x1234;
        int g = 0x5678;
        int b = 0x9ABC;
        int gray16 = ((77 * r) + (150 * g) + (29 * b) + 128) >> 8;
        byte[] gray8 = new byte[1];
        byte[] gray16Row = new byte[2];

        PixelConverter.ConvertRow(rgb48, PixelFormat.Rgb48, gray8, PixelFormat.Gray8, 1);
        PixelConverter.ConvertRow(rgb48, PixelFormat.Rgb48, gray16Row, PixelFormat.Gray16, 1);

        Assert.AreEqual((byte)To8(gray16), gray8[0]);
        Assert.AreEqual((ushort)gray16, (ushort)(gray16Row[0] | (gray16Row[1] << 8)));
    }

    [TestMethod]
    public void WidenAndReduce_EverySixteenBitValue_UsesTheFormulasOfTheSpecification()
    {
        byte[] gray16 = new byte[2 * 65_536];
        for (int v = 0; v < 65_536; v++)
        {
            gray16[2 * v] = (byte)v;
            gray16[(2 * v) + 1] = (byte)(v >> 8);
        }

        foreach (bool vector in new[] { false, true })
        {
            byte[] gray8 = new byte[65_536];
            PixelConverter.Convert(gray16, PixelFormat.Gray16, gray8, PixelFormat.Gray8, 65_536, [], null, null, vector);
            for (int v = 0; v < 65_536; v++)
            {
                if (gray8[v] != (byte)(((v * 255) + 32_767) / 65_535))
                {
                    Assert.Fail($"{(vector ? "vector" : "scalar")}: 16 to 8 bits of {v} is {gray8[v]}.");
                }
            }

            // The same through RGBA 64, where the vector kernel runs on four samples per pixel.
            byte[] rgba64 = new byte[8 * 16_384];
            byte[] rgba32 = new byte[4 * 16_384];
            for (int p = 0; p < 16_384; p++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int v = (4 * p) + c;
                    rgba64[(8 * p) + (2 * c)] = (byte)v;
                    rgba64[(8 * p) + (2 * c) + 1] = (byte)(v >> 8);
                }
            }

            PixelConverter.Convert(rgba64, PixelFormat.Rgba64, rgba32, PixelFormat.Rgba32, 16_384, [], null, null, vector);
            for (int i = 0; i < rgba32.Length; i++)
            {
                if (rgba32[i] != gray8[i])
                {
                    Assert.Fail($"{(vector ? "vector" : "scalar")}: RGBA 64 to RGBA 32 differs at sample {i}.");
                }
            }
        }
    }

    [TestMethod]
    public void Widen_EveryByte_IsTimes257_AndReducingBringsItBack()
    {
        byte[] gray8 = new byte[256];
        for (int v = 0; v < 256; v++)
        {
            gray8[v] = (byte)v;
        }

        foreach (bool vector in new[] { false, true })
        {
            byte[] gray16 = new byte[512];
            byte[] back = new byte[256];
            PixelConverter.Convert(gray8, PixelFormat.Gray8, gray16, PixelFormat.Gray16, 256, [], null, null, vector);
            PixelConverter.Convert(gray16, PixelFormat.Gray16, back, PixelFormat.Gray8, 256, [], null, null, vector);
            for (int v = 0; v < 256; v++)
            {
                Assert.AreEqual(v * 257, gray16[2 * v] | (gray16[(2 * v) + 1] << 8));
            }

            CollectionAssert.AreEqual(gray8, back);
        }
    }

    // ------------------------------------------------------------------ premultiplication through the converter

    [TestMethod]
    public void Premultiply_EveryColourAndAlpha_ThroughTheConverter_MatchesDiv255()
    {
        // Pixel i: colour c = i & 255 in R, 255 - c in G, c ^ 0x5A in B, alpha a = i >> 8: all 65,536 pairs in three channels.
        byte[] straight = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            straight[4 * i] = (byte)i;
            straight[(4 * i) + 1] = (byte)(255 - (i & 255));
            straight[(4 * i) + 2] = (byte)((i & 255) ^ 0x5A);
            straight[(4 * i) + 3] = (byte)(i >> 8);
        }

        foreach (bool vector in new[] { false, true })
        {
            byte[] rgbaP = new byte[straight.Length];
            byte[] bgraP = new byte[straight.Length];
            PixelConverter.Convert(straight, PixelFormat.Rgba32, rgbaP, PixelFormat.Rgba32Premultiplied, 65_536, [], null, null, vector);
            PixelConverter.Convert(straight, PixelFormat.Rgba32, bgraP, PixelFormat.Bgra32Premultiplied, 65_536, [], null, null, vector);
            for (int i = 0; i < 65_536; i++)
            {
                int a = straight[(4 * i) + 3];
                for (int c = 0; c < 3; c++)
                {
                    byte expected = (byte)Round255(straight[(4 * i) + c] * a);
                    if (rgbaP[(4 * i) + c] != expected || bgraP[(4 * i) + (2 - c)] != expected)
                    {
                        Assert.Fail($"{(vector ? "vector" : "scalar")}: premultiplying {straight[(4 * i) + c]} by {a} gave {rgbaP[(4 * i) + c]} / {bgraP[(4 * i) + (2 - c)]}, expected {expected}.");
                    }
                }

                Assert.AreEqual((byte)a, rgbaP[(4 * i) + 3]);
                Assert.AreEqual((byte)a, bgraP[(4 * i) + 3]);
            }
        }
    }

    [TestMethod]
    public void Unpremultiply_EveryColourAndAlpha_ThroughTheConverter_MatchesTheRoundedDivision()
    {
        // Includes the invalid pixels whose colour is above the alpha: they clamp to 255.
        byte[] premultiplied = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            premultiplied[4 * i] = (byte)i;
            premultiplied[(4 * i) + 1] = (byte)(255 - (i & 255));
            premultiplied[(4 * i) + 2] = (byte)((i & 255) ^ 0xA5);
            premultiplied[(4 * i) + 3] = (byte)(i >> 8);
        }

        foreach (bool vector in new[] { false, true })
        {
            byte[] rgba = new byte[premultiplied.Length];
            byte[] fromBgra = new byte[premultiplied.Length];
            PixelConverter.Convert(premultiplied, PixelFormat.Rgba32Premultiplied, rgba, PixelFormat.Rgba32, 65_536, [], null, null, vector);
            PixelConverter.Convert(premultiplied, PixelFormat.Bgra32Premultiplied, fromBgra, PixelFormat.Rgba32, 65_536, [], null, null, vector);
            for (int i = 0; i < 65_536; i++)
            {
                int a = premultiplied[(4 * i) + 3];
                for (int c = 0; c < 3; c++)
                {
                    byte expected = (byte)Unpremultiplied(premultiplied[(4 * i) + c], a);
                    if (rgba[(4 * i) + c] != expected || fromBgra[(4 * i) + (2 - c)] != expected)
                    {
                        Assert.Fail($"{(vector ? "vector" : "scalar")}: unpremultiplying {premultiplied[(4 * i) + c]} by alpha {a} gave {rgba[(4 * i) + c]} / {fromBgra[(4 * i) + (2 - c)]}, expected {expected}.");
                    }
                }

                Assert.AreEqual((byte)a, rgba[(4 * i) + 3]);
            }
        }
    }

    [TestMethod]
    public void Premultiplied_RoundTrip_FromTheStraightSide_IsExactAtAlpha255AndStableAtEveryAlpha()
    {
        // straight -> premultiplied -> straight -> premultiplied: the premultiplied value is a fixed point, and at alpha 255 nothing is lost.
        byte[] straight = new byte[4 * 65_536];
        for (int i = 0; i < 65_536; i++)
        {
            straight[4 * i] = (byte)i;
            straight[(4 * i) + 1] = (byte)i;
            straight[(4 * i) + 2] = (byte)i;
            straight[(4 * i) + 3] = (byte)(i >> 8);
        }

        byte[] once = new byte[straight.Length];
        byte[] back = new byte[straight.Length];
        byte[] twice = new byte[straight.Length];
        PixelConverter.ConvertRow(straight, PixelFormat.Rgba32, once, PixelFormat.Rgba32Premultiplied, 65_536);
        PixelConverter.ConvertRow(once, PixelFormat.Rgba32Premultiplied, back, PixelFormat.Rgba32, 65_536);
        PixelConverter.ConvertRow(back, PixelFormat.Rgba32, twice, PixelFormat.Rgba32Premultiplied, 65_536);

        CollectionAssert.AreEqual(once, twice, "premultiplied -> straight -> premultiplied must be stable");
        for (int c = 0; c < 256; c++)
        {
            int i = (255 << 8) | c;
            Assert.AreEqual((byte)c, back[4 * i], $"alpha 255, colour {c}");
        }
    }

    [TestMethod]
    public void Premultiplied_ThenUnpremultiplied_ErrorOfTheColourIsBoundedByTheAlpha()
    {
        // The unpremultiplied colour of a premultiplied pixel is within 255 / (2 a) + 1 of the colour that produced it.
        for (int a = 1; a < 256; a++)
        {
            for (int c = 0; c < 256; c++)
            {
                int p = Round255(c * a);
                int s = Unpremultiplied(p, a);
                Assert.IsLessThanOrEqualTo((255 / (2 * a)) + 1, Math.Abs(s - c), $"colour {c}, alpha {a}");
            }
        }
    }

    [TestMethod]
    public void Premultiplied_ToTheOtherPremultipliedFormat_OnlyExchangesRedAndBlue()
    {
        // Including invalid pixels (colour above alpha) and alpha 0: nothing is divided or multiplied.
        Random random = TestRandom.Create();
        byte[] row = RandomBytes(random, 4 * 1000);
        byte[] swapped = new byte[row.Length];
        byte[] back = new byte[row.Length];

        PixelConverter.ConvertRow(row, PixelFormat.Rgba32Premultiplied, swapped, PixelFormat.Bgra32Premultiplied, 1000);
        PixelConverter.ConvertRow(swapped, PixelFormat.Bgra32Premultiplied, back, PixelFormat.Rgba32Premultiplied, 1000);

        for (int i = 0; i < 1000; i++)
        {
            Assert.AreEqual(row[4 * i], swapped[(4 * i) + 2]);
            Assert.AreEqual(row[(4 * i) + 1], swapped[(4 * i) + 1]);
            Assert.AreEqual(row[(4 * i) + 2], swapped[4 * i]);
            Assert.AreEqual(row[(4 * i) + 3], swapped[(4 * i) + 3]);
        }

        CollectionAssert.AreEqual(row, back);
    }

    [TestMethod]
    public void Premultiplied_SixteenBitSource_IsReducedToEightBitsBeforeItIsPremultiplied()
    {
        // 0x1234 reduces to 18 (0x12), alpha 0x8000 to 128: 18 x 128 / 255 = 9.03 -> 9.
        byte[] rgba64 = [0x34, 0x12, 0x00, 0x00, 0x00, 0x00, 0x00, 0x80];
        byte[] premultiplied = new byte[4];

        PixelConverter.ConvertRow(rgba64, PixelFormat.Rgba64, premultiplied, PixelFormat.Rgba32Premultiplied, 1);

        CollectionAssert.AreEqual(new byte[] { 9, 0, 0, 128 }, premultiplied);
    }

    [TestMethod]
    public void AlphaZero_Unpremultiplied_IsBlackWithAlphaZero()
    {
        byte[] premultiplied = [200, 100, 50, 0];
        byte[] straight = new byte[4];

        PixelConverter.ConvertRow(premultiplied, PixelFormat.Rgba32Premultiplied, straight, PixelFormat.Rgba32, 1);

        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 0 }, straight);
    }

    // ------------------------------------------------------------------ CMYK

    [TestMethod]
    public void Cmyk_ToRgb_IsTheNaiveModel()
    {
        byte[] cmyk = [0, 0, 0, 0, 255, 0, 0, 0, 0, 0, 0, 255, 51, 102, 153, 204];
        byte[] rgb = new byte[12];

        PixelConverter.ConvertRow(cmyk, PixelFormat.Cmyk32, rgb, PixelFormat.Rgb24, 4);

        // (255 - 51) x (255 - 204) / 255 = 40.8 -> 41; (255 - 102) x 51 / 255 = 30.6 -> 31; (255 - 153) x 51 / 255 = 20.4 -> 20.
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 0, 255, 255, 0, 0, 0, 41, 31, 20 }, rgb);
    }

    [TestMethod]
    public void Cmyk_FromRgb_ThenToRgb_ReturnsEveryColourOfTheRgbCube()
    {
        // 16,777,216 colours, one row per red value: the naive CMYK model inverts exactly the RGB to CMYK mapping.
        byte[] rgb = new byte[3 * 65_536];
        byte[] cmyk = new byte[4 * 65_536];
        byte[] back = new byte[rgb.Length];
        for (int r = 0; r < 256; r++)
        {
            for (int g = 0; g < 256; g++)
            {
                for (int b = 0; b < 256; b++)
                {
                    int i = (g << 8) | b;
                    rgb[3 * i] = (byte)r;
                    rgb[(3 * i) + 1] = (byte)g;
                    rgb[(3 * i) + 2] = (byte)b;
                }
            }

            PixelConverter.ConvertRow(rgb, PixelFormat.Rgb24, cmyk, PixelFormat.Cmyk32, 65_536);
            PixelConverter.ConvertRow(cmyk, PixelFormat.Cmyk32, back, PixelFormat.Rgb24, 65_536);
            if (!rgb.AsSpan().SequenceEqual(back))
            {
                for (int i = 0; i < rgb.Length; i++)
                {
                    if (rgb[i] != back[i])
                    {
                        Assert.Fail($"The CMYK round trip changed sample {i % 3} of ({r}, {i / 3 >> 8}, {(i / 3) & 255}) from {rgb[i]} to {back[i]}.");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Cmyk_FromGrayAndBlack_PutsEverythingInTheKey()
    {
        byte[] gray = [0, 100, 255];
        byte[] cmyk = new byte[12];

        PixelConverter.ConvertRow(gray, PixelFormat.Gray8, cmyk, PixelFormat.Cmyk32, 3);

        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255, 0, 0, 0, 155, 0, 0, 0, 0 }, cmyk);
    }

    // ------------------------------------------------------------------ palettes and indices

    [TestMethod]
    public void Indexed_LooksUpThePalette_AndAnIndexBeyondItIsOpaqueBlack()
    {
        byte[] palette = [10, 20, 30, 255, 40, 50, 60, 128];
        byte[] indices = [0, 1, 2, 255];
        byte[] rgba = new byte[16];

        PixelConverter.ConvertRow(indices, PixelFormat.Indexed8, rgba, PixelFormat.Rgba32, 4, palette);

        CollectionAssert.AreEqual(new byte[] { 10, 20, 30, 255, 40, 50, 60, 128, 0, 0, 0, 255, 0, 0, 0, 255 }, rgba);
    }

    [TestMethod]
    public void Indexed_OneBit_LeftmostPixelIsTheMostSignificantBit()
    {
        byte[] palette = [0, 0, 0, 255, 255, 255, 255, 255];
        byte[] bits = [0b1010_0000];
        byte[] gray = new byte[3];

        PixelConverter.ConvertRow(bits, PixelFormat.Indexed1, gray, PixelFormat.Gray8, 3, palette);

        CollectionAssert.AreEqual(new byte[] { 255, 0, 255 }, gray);
    }

    [TestMethod]
    public void Indexed_ToSixteenBitFormats_LooksUpThenScales()
    {
        byte[] palette = [0x12, 0x34, 0x56, 0x80];
        byte[] indices = [0];
        byte[] rgba64 = new byte[8];

        PixelConverter.ConvertRow(indices, PixelFormat.Indexed8, rgba64, PixelFormat.Rgba64, 1, palette);

        CollectionAssert.AreEqual(new byte[] { 0x12, 0x12, 0x34, 0x34, 0x56, 0x56, 0x80, 0x80 }, rgba64);
    }

    [TestMethod]
    public void Indexed_ToWiderIndexedFormat_KeepsTheIndices_AndZeroesThePadding()
    {
        byte[] oneBit = [0b1011_0111];
        byte[] fourBit = new byte[4];

        PixelConverter.ConvertRow(oneBit, PixelFormat.Indexed1, fourBit, PixelFormat.Indexed4, 7);

        // Pixels 1 0 1 1 0 1 1 become the nibbles 1 0 1 1 0 1 1 0; the unused nibble is zero.
        CollectionAssert.AreEqual(new byte[] { 0x10, 0x11, 0x01, 0x10 }, fourBit);
    }

    [TestMethod]
    public void Indexed_WithoutAPalette_ToColour_IsAnArgumentError()
    {
        byte[] destination = new byte[4];

        Assert.Throws<ArgumentException>(() => PixelConverter.ConvertRow([0], PixelFormat.Indexed8, destination, PixelFormat.Rgba32, 1));
    }

    [TestMethod]
    public void ToIndexed_FromColour_ReportsPs1404_AndThrowsFeatureNotSupported()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        FeatureNotSupportedException exception = Assert.Throws<FeatureNotSupportedException>(
            () => PixelConverter.ConvertRow(new byte[4], PixelFormat.Rgba32, new byte[1], PixelFormat.Indexed8, 1, default, reporter));

        Assert.AreEqual("PS1404", exception.Code.Value);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS1404"), "PS1404 must be reported before the throw.");
    }

    [TestMethod]
    public void ToIndexed_FromWiderIndices_Throws_WithoutAReporter()
    {
        Assert.Throws<FeatureNotSupportedException>(() => PixelConverter.ConvertRow(new byte[1], PixelFormat.Indexed8, new byte[1], PixelFormat.Indexed4, 1));
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void ConvertRow_ShortBuffers_Throw()
    {
        Assert.Throws<ArgumentException>(() => PixelConverter.ConvertRow(new byte[7], PixelFormat.Rgba32, new byte[8], PixelFormat.Rgba32, 2));
        Assert.Throws<ArgumentException>(() => PixelConverter.ConvertRow(new byte[8], PixelFormat.Rgba32, new byte[5], PixelFormat.Rgb24, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.ConvertRow(new byte[8], PixelFormat.Rgba32, new byte[8], PixelFormat.Rgba32, -1));
    }

    [TestMethod]
    public void ConvertRow_PartlyOverlappingBuffers_Throw_ButTheSameMemoryOfEqualPixelSizeConverts()
    {
        byte[] buffer = new byte[16];
        Assert.Throws<ArgumentException>(() => PixelConverter.ConvertRow(buffer.AsSpan(0, 8), PixelFormat.Rgba32, buffer.AsSpan(4, 8), PixelFormat.Rgba32Premultiplied, 2));
        Assert.Throws<ArgumentException>(() => PixelConverter.ConvertRow(buffer.AsSpan(0, 8), PixelFormat.Rgba32, buffer.AsSpan(0, 6), PixelFormat.Rgb24, 2));

        byte[] row = [200, 100, 50, 128, 10, 20, 30, 255];
        byte[] expected = new byte[8];
        PixelConverter.ConvertRow(row, PixelFormat.Rgba32, expected, PixelFormat.Bgra32Premultiplied, 2);
        PixelConverter.ConvertRow(row, PixelFormat.Rgba32, row, PixelFormat.Bgra32Premultiplied, 2);
        CollectionAssert.AreEqual(expected, row);
    }

    [TestMethod]
    public void ConvertRow_InPlace_EveryEqualSizedPair_MatchesTheOutOfPlaceResult()
    {
        Random random = TestRandom.Create();
        byte[] palette = RandomBytes(random, 4 * 150);
        foreach (PixelFormat source in s_formats)
        {
            foreach (PixelFormat destination in s_formats)
            {
                if (!PixelConverter.CanConvert(source, destination) || source.GetBitsPerPixel() != destination.GetBitsPerPixel() || source == destination)
                {
                    continue;
                }

                byte[] row = RandomBytes(random, (int)source.GetRowBytes(600));
                byte[] expected = Convert(row, source, destination, 600, palette, vector: true);
                byte[] inPlace = [.. row];

                PixelConverter.ConvertRow(inPlace, source, inPlace, destination, 600, palette);

                AssertSame(expected, inPlace, $"{source} to {destination} in place");
            }
        }
    }

    // ------------------------------------------------------------------ images

    [TestMethod]
    public void Convert_Image_KeepsSizeResolutionAndConvertsEveryRow()
    {
        using var source = RasterImage.Create(5, 3, PixelFormat.Rgba32);
        for (int y = 0; y < 3; y++)
        {
            Span<byte> row = source.GetRowSpan(y);
            for (int x = 0; x < 5; x++)
            {
                row[4 * x] = (byte)(50 * x);
                row[(4 * x) + 1] = (byte)(40 * y);
                row[(4 * x) + 2] = 200;
                row[(4 * x) + 3] = (byte)(255 - (60 * y));
            }
        }

        using RasterImage result = PixelConverter.Convert(source, PixelFormat.Bgra32Premultiplied);

        Assert.AreEqual(5, result.Width);
        Assert.AreEqual(3, result.Height);
        Assert.AreEqual(PixelFormat.Bgra32Premultiplied, result.PixelFormat);
        byte[] expected = new byte[20];
        for (int y = 0; y < 3; y++)
        {
            PixelConverter.ConvertRow(source.GetRowSpan(y), PixelFormat.Rgba32, expected, PixelFormat.Bgra32Premultiplied, 5);
            CollectionAssert.AreEqual(expected, result.GetRowSpan(y).ToArray(), $"row {y}");
        }
    }

    [TestMethod]
    public void Convert_Image_ToAnUnreachableIndexedFormat_ThrowsBeforeAllocating()
    {
        using var source = RasterImage.Create(2, 2, PixelFormat.Rgb24);

        Assert.Throws<FeatureNotSupportedException>(() => PixelConverter.Convert(source, PixelFormat.Indexed8));
    }

    [TestMethod]
    public void Convert_DisposedOrNullImage_Throws()
    {
        var source = RasterImage.Create(2, 2, PixelFormat.Rgb24);
        source.Dispose();

        Assert.Throws<ObjectDisposedException>(() => PixelConverter.Convert(source, PixelFormat.Rgba32));
        Assert.Throws<ArgumentNullException>(() => PixelConverter.Convert(null!, PixelFormat.Rgba32));
    }

    // ------------------------------------------------------------------ allocation

    [TestMethod]
    public void ConvertRow_AfterWarmUp_AllocatesNothing()
    {
        byte[] palette = new byte[4 * 256];
        (PixelFormat Source, PixelFormat Destination)[] pairs =
        [
            (PixelFormat.Rgba32, PixelFormat.Bgra32Premultiplied),
            (PixelFormat.Rgba32Premultiplied, PixelFormat.Rgb24),
            (PixelFormat.Rgb24, PixelFormat.Gray8),
            (PixelFormat.Rgba64, PixelFormat.Gray8),
            (PixelFormat.Gray8, PixelFormat.Rgb48),
            (PixelFormat.Cmyk32, PixelFormat.Rgba32),
            (PixelFormat.Indexed4, PixelFormat.Rgba32),
            (PixelFormat.Indexed1, PixelFormat.Indexed8),
        ];
        foreach ((PixelFormat source, PixelFormat destination) in pairs)
        {
            byte[] from = new byte[(int)source.GetRowBytes(1000)];
            byte[] to = new byte[(int)destination.GetRowBytes(1000)];
            for (int i = 0; i < 20; i++)
            {
                PixelConverter.ConvertRow(from, source, to, destination, 1000, palette);
            }

            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
            {
                PixelConverter.ConvertRow(from, source, to, destination, 1000, palette);
            }

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreEqual(0L, allocated, $"{source} to {destination} allocated {allocated} bytes.");
        }
    }
}
