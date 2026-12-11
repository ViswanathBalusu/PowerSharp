// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Processing;

/// <summary>
/// Tests of the colour-vision-deficiency simulation (T14.12.06, FR-IMG-597): reference colours per kind and severity, identity at severity 0,
/// neutral colours and white fixed by every matrix, the interpolation of severities between the published steps, a sweep against a
/// model written with <see cref="Math.Pow(double, double)"/>, and the behaviour on every pixel format.
/// </summary>
/// <remarks>
/// The reference colours of <see cref="ReferenceColors"/> were computed outside the library with the published matrices of Machado,
/// Oliveira and Fernandes (2009) applied to linear sRGB, in Wolfram Language with exact formulas of IEC 61966-2-1 and rounding of
/// <c>encode(l) × 255</c> half up.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-597")]
public sealed class ColorVisionTests
{
    private static readonly Rgba32[] s_inputs =
    [
        new(255, 0, 0, 255),
        new(0, 255, 0, 255),
        new(0, 0, 255, 255),
        new(200, 100, 50, 255),
        new(30, 200, 120, 255),
        new(255, 255, 0, 255),
        new(128, 128, 128, 255),
    ];

    /// <summary>Kind, severity and the expected result for each colour of <see cref="s_inputs"/>, as R, G, B triples.</summary>
    private static readonly (ColorVisionKind Kind, double Severity, byte[] Expected)[] s_references =
    [
        (ColorVisionKind.Protanopia, 1.0, [109, 95, 0, 255, 229, 0, 0, 89, 255, 128, 114, 44, 199, 183, 114, 255, 244, 0, 128, 128, 128]),
        (ColorVisionKind.Deuteranopia, 0.5, [195, 118, 0, 205, 229, 46, 0, 54, 253, 167, 125, 47, 155, 181, 124, 255, 251, 35, 128, 128, 128]),
        (ColorVisionKind.Tritanopia, 0.7, [255, 0, 0, 0, 253, 170, 0, 79, 203, 214, 86, 74, 0, 200, 159, 255, 246, 170, 128, 128, 128]),

        // 0.35 blends the 0.3 and 0.4 matrices with weight 0.5; 0.05 blends the identity and the 0.1 matrix.
        (ColorVisionKind.Tritanopia, 0.35, [247, 39, 29, 93, 249, 115, 0, 53, 233, 195, 102, 66, 74, 196, 138, 255, 251, 119, 128, 128, 128]),
        (ColorVisionKind.Protanopia, 0.05, [247, 32, 0, 85, 252, 0, 0, 22, 255, 195, 102, 49, 70, 198, 120, 255, 254, 0, 128, 128, 128]),
        (ColorVisionKind.Achromatopsia, 1.0, [127, 127, 127, 220, 220, 220, 76, 76, 76, 128, 128, 128, 175, 175, 175, 247, 247, 247, 128, 128, 128]),
        (ColorVisionKind.Achromatopsia, 0.5, [204, 92, 92, 161, 238, 161, 53, 53, 193, 169, 115, 99, 129, 188, 151, 251, 251, 181, 128, 128, 128]),
    ];

    // The severity 1.0 and the neighbouring matrices of the published table, written for the model below.
    private static readonly double[][] s_protanopia10 = [[0.152286, 1.052583, -0.204868], [0.114503, 0.786281, 0.099216], [-0.003882, -0.048116, 1.051998]];
    private static readonly double[][] s_deuteranopia08 = [[0.422823, 0.781057, -0.203881], [0.245752, 0.709602, 0.044646], [-0.011843, 0.037423, 0.974421]];
    private static readonly double[][] s_deuteranopia09 = [[0.392952, 0.823610, -0.216562], [0.263559, 0.690210, 0.046232], [-0.011910, 0.040281, 0.971630]];
    private static readonly double[][] s_tritanopia10 = [[1.255528, -0.076749, -0.178779], [-0.078411, 0.930809, 0.147602], [0.004733, 0.691367, 0.303900]];

    private static readonly double[][] s_deuteranopia10 = [[0.367322, 0.860646, -0.227968], [0.280085, 0.672501, 0.047413], [-0.011820, 0.042940, 0.968881]];

    // ------------------------------------------------------------------ the model written from the formulas

    private static double Decode(int value)
    {
        double c = value / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static int Encode(double linear)
    {
        double l = Math.Min(1.0, Math.Max(0.0, linear));
        double e = l <= 0.0031308 ? 12.92 * l : (1.055 * Math.Pow(l, 1.0 / 2.4)) - 0.055;
        return (int)Math.Floor((e * 255.0) + 0.5);
    }

    private static int[] Model(double[][] matrix, Rgba32 color)
    {
        double[] rgb = [Decode(color.R), Decode(color.G), Decode(color.B)];
        int[] result = new int[3];
        for (int row = 0; row < 3; row++)
        {
            result[row] = Encode((matrix[row][0] * rgb[0]) + (matrix[row][1] * rgb[1]) + (matrix[row][2] * rgb[2]));
        }

        return result;
    }

    private static double[][] Blend(double[][] a, double[][] b, double weight)
    {
        double[][] result = [new double[3], new double[3], new double[3]];
        for (int i = 0; i < 3; i++)
        {
            for (int j = 0; j < 3; j++)
            {
                result[i][j] = ((1.0 - weight) * a[i][j]) + (weight * b[i][j]);
            }
        }

        return result;
    }

    private static IEnumerable<Rgba32> Lattice()
    {
        // 17 levels per channel, the extremes and the dark region where the transfer function is linear included.
        int[] levels = [0, 1, 2, 5, 10, 13, 17, 32, 48, 64, 96, 128, 160, 192, 224, 254, 255];
        foreach (int r in levels)
        {
            foreach (int g in levels)
            {
                foreach (int b in levels)
                {
                    yield return new Rgba32((byte)r, (byte)g, (byte)b, 200);
                }
            }
        }
    }

    // ------------------------------------------------------------------ reference colours

    [TestMethod]
    public void ReferenceColors_MatchTheIndependentComputation()
    {
        foreach ((ColorVisionKind kind, double severity, byte[] expected) in s_references)
        {
            for (int i = 0; i < s_inputs.Length; i++)
            {
                Rgba32 actual = ColorVisionSimulator.SimulateColor(s_inputs[i], kind, severity);
                Assert.AreEqual(expected[3 * i], actual.R, $"{kind} {severity} input {i} R");
                Assert.AreEqual(expected[(3 * i) + 1], actual.G, $"{kind} {severity} input {i} G");
                Assert.AreEqual(expected[(3 * i) + 2], actual.B, $"{kind} {severity} input {i} B");
                Assert.AreEqual(255, actual.A);
            }
        }
    }

    [TestMethod]
    public void FullSeverity_MatchesTheModelOverALattice()
    {
        (ColorVisionKind Kind, double[][] Matrix)[] kinds =
        [
            (ColorVisionKind.Protanopia, s_protanopia10),
            (ColorVisionKind.Deuteranopia, s_deuteranopia10),
            (ColorVisionKind.Tritanopia, s_tritanopia10),
            (ColorVisionKind.Achromatopsia, [[0.2126, 0.7152, 0.0722], [0.2126, 0.7152, 0.0722], [0.2126, 0.7152, 0.0722]]),
        ];
        int count = 0;
        foreach ((ColorVisionKind kind, double[][] matrix) in kinds)
        {
            foreach (Rgba32 color in Lattice())
            {
                int[] expected = Model(matrix, color);
                Rgba32 actual = ColorVisionSimulator.SimulateColor(color, kind);
                Assert.AreEqual(expected[0], actual.R, $"{kind} {color}");
                Assert.AreEqual(expected[1], actual.G, $"{kind} {color}");
                Assert.AreEqual(expected[2], actual.B, $"{kind} {color}");
                Assert.AreEqual(200, actual.A);
                count++;
            }
        }

        Assert.AreEqual(4 * 17 * 17 * 17, count);
    }

    [TestMethod]
    public void InterpolatedSeverity_BlendsTheTwoNearestPublishedMatrices()
    {
        // The tutorial's example: severity 0.873 weighs the 0.9 matrix with 0.73 and the 0.8 matrix with 0.27.
        double[][] matrix = Blend(s_deuteranopia08, s_deuteranopia09, 0.73);
        foreach (Rgba32 color in Lattice())
        {
            int[] expected = Model(matrix, color);
            Rgba32 actual = ColorVisionSimulator.SimulateColor(color, ColorVisionKind.Deuteranopia, 0.873);
            Assert.AreEqual(expected[0], actual.R, $"{color}");
            Assert.AreEqual(expected[1], actual.G, $"{color}");
            Assert.AreEqual(expected[2], actual.B, $"{color}");
        }
    }

    [TestMethod]
    public void PublishedStep_UsesItsMatrixExactly()
    {
        // 0.8 and 0.9 are published steps, whatever rounding the product severity x 10 has.
        double[][] matrix08 = s_deuteranopia08;
        double[][] matrix09 = s_deuteranopia09;
        foreach (Rgba32 color in Lattice())
        {
            int[] at08 = Model(matrix08, color);
            int[] at09 = Model(matrix09, color);
            Rgba32 actual08 = ColorVisionSimulator.SimulateColor(color, ColorVisionKind.Deuteranopia, 0.8);
            Rgba32 actual09 = ColorVisionSimulator.SimulateColor(color, ColorVisionKind.Deuteranopia, 0.9);
            Assert.AreEqual(at08[0], actual08.R);
            Assert.AreEqual(at08[1], actual08.G);
            Assert.AreEqual(at08[2], actual08.B);
            Assert.AreEqual(at09[0], actual09.R);
            Assert.AreEqual(at09[1], actual09.G);
            Assert.AreEqual(at09[2], actual09.B);
        }
    }

    // ------------------------------------------------------------------ invariants of the matrices

    [TestMethod]
    public void SeverityZero_IsTheIdentity()
    {
        foreach (ColorVisionKind kind in Enum.GetValues<ColorVisionKind>())
        {
            byte[] pixels = new byte[4 * 4096];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = (byte)((i * 73) + (i >> 5));
            }

            byte[] result = new byte[pixels.Length];
            ColorVisionSimulator.SimulateRgba(pixels, result, kind, 0.0);
            CollectionAssert.AreEqual(pixels, result, $"{kind}");
        }
    }

    [TestMethod]
    public void NeutralColorsAndWhite_AreFixedByEveryKindAndSeverity()
    {
        double[] severities = [0.0, 0.05, 0.1, 0.25, 0.35, 0.5, 0.65, 0.73, 0.873, 0.9, 0.95, 1.0];
        foreach (ColorVisionKind kind in Enum.GetValues<ColorVisionKind>())
        {
            foreach (double severity in severities)
            {
                for (int v = 0; v < 256; v++)
                {
                    var color = new Rgba32((byte)v, (byte)v, (byte)v, 77);
                    Assert.AreEqual(color, ColorVisionSimulator.SimulateColor(color, kind, severity), $"{kind} {severity} gray {v}");
                }
            }
        }
    }

    [TestMethod]
    public void Alpha_IsNeverChanged()
    {
        for (int alpha = 0; alpha < 256; alpha++)
        {
            Rgba32 actual = ColorVisionSimulator.SimulateColor(new Rgba32(10, 200, 90, (byte)alpha), ColorVisionKind.Protanopia, 0.6);
            Assert.AreEqual(alpha, actual.A);
        }
    }

    [TestMethod]
    public void MoreSeverity_MovesAColorFurtherFromTheOriginal()
    {
        // Red under protanopia: the green sample rises from 0 and the red falls as the severity grows.
        int previousRed = 256;
        for (int tenth = 0; tenth <= 10; tenth++)
        {
            Rgba32 actual = ColorVisionSimulator.SimulateColor(new Rgba32(255, 0, 0, 255), ColorVisionKind.Protanopia, tenth / 10.0);
            Assert.IsTrue(actual.R < previousRed, $"severity {tenth / 10.0}");
            previousRed = actual.R;
        }
    }

    // ------------------------------------------------------------------ images

    private static RasterImage Gradient(int width, int height, PixelFormat format)
    {
        var image = RasterImage.Create(width, height, format);
        long state = 12345;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < row.Length; i++)
            {
                state = ((state * 1103515245) + 12345) & 0x7FFFFFFF;
                row[i] = (byte)(state >> 16);
            }
        }

        return image;
    }

    private static byte[] RowBytes(RasterImage image, int y)
    {
        return image.GetRowSpan(y).Slice(0, (int)image.PixelFormat.GetRowBytes(image.Width)).ToArray();
    }

    [TestMethod]
    public void Rgba32Image_MatchesTheRowKernelAcrossChunkBoundaries()
    {
        using RasterImage source = Gradient(600, 3, PixelFormat.Rgba32);
        using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Tritanopia, 0.6);
        Assert.AreEqual(PixelFormat.Rgba32, result.PixelFormat);
        Assert.AreEqual(600, result.Width);
        Assert.AreEqual(3, result.Height);
        for (int y = 0; y < 3; y++)
        {
            byte[] row = RowBytes(source, y);
            byte[] expected = new byte[row.Length];
            ColorVisionSimulator.SimulateRgba(row, expected, ColorVisionKind.Tritanopia, 0.6);
            CollectionAssert.AreEqual(expected, RowBytes(result, y), $"row {y}");
        }
    }

    [TestMethod]
    public void Rgb24Image_SimulatesTheColourSamples()
    {
        using RasterImage source = Gradient(301, 2, PixelFormat.Rgb24);
        using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Protanopia);
        Assert.AreEqual(PixelFormat.Rgb24, result.PixelFormat);
        byte[] from = RowBytes(source, 1);
        byte[] to = RowBytes(result, 1);
        for (int x = 0; x < 301; x++)
        {
            Rgba32 expected = ColorVisionSimulator.SimulateColor(new Rgba32(from[3 * x], from[(3 * x) + 1], from[(3 * x) + 2], 255), ColorVisionKind.Protanopia, 1.0);
            Assert.AreEqual(expected.R, to[3 * x], $"x {x}");
            Assert.AreEqual(expected.G, to[(3 * x) + 1]);
            Assert.AreEqual(expected.B, to[(3 * x) + 2]);
        }
    }

    [TestMethod]
    public void PremultipliedImages_ArePassedThroughStraightAlpha()
    {
        foreach (PixelFormat format in new[] { PixelFormat.Rgba32Premultiplied, PixelFormat.Bgra32Premultiplied })
        {
            using RasterImage source = Gradient(40, 2, PixelFormat.Rgba32);
            using RasterImage premultiplied = PixelConverter.Convert(source, format);
            using RasterImage result = ColorVisionSimulator.SimulateColorVision(premultiplied, ColorVisionKind.Deuteranopia, 0.7);
            Assert.AreEqual(format, result.PixelFormat);

            // The expected image: straight pixels of the premultiplied source, simulated, premultiplied again.
            using RasterImage straight = PixelConverter.Convert(premultiplied, PixelFormat.Rgba32);
            byte[] row = RowBytes(straight, 0);
            byte[] simulated = new byte[row.Length];
            ColorVisionSimulator.SimulateRgba(row, simulated, ColorVisionKind.Deuteranopia, 0.7);
            byte[] expected = new byte[row.Length];
            PixelConverter.ConvertRow(simulated, PixelFormat.Rgba32, expected, format, 40);
            CollectionAssert.AreEqual(expected, RowBytes(result, 0), $"{format}");
        }
    }

    [TestMethod]
    public void Rgba64Image_IsSimulatedAtSixteenBitsAndKeepsItsAlpha()
    {
        using var source = RasterImage.Create(3, 1, PixelFormat.Rgba64);
        ushort[] samples = [65535, 0, 0, 40000, 0, 65535, 0, 1234, 51400, 25700, 12850, 65535];
        Span<byte> row = source.GetRowSpan(0);
        for (int i = 0; i < samples.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(row.Slice(2 * i), samples[i]);
        }

        using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Protanopia, 1.0);
        Assert.AreEqual(PixelFormat.Rgba64, result.PixelFormat);
        Span<byte> actual = result.GetRowSpan(0);
        for (int p = 0; p < 3; p++)
        {
            double[] rgb = [Decode16(samples[4 * p]), Decode16(samples[(4 * p) + 1]), Decode16(samples[(4 * p) + 2])];
            for (int c = 0; c < 3; c++)
            {
                double linear = (s_protanopia10[c][0] * rgb[0]) + (s_protanopia10[c][1] * rgb[1]) + (s_protanopia10[c][2] * rgb[2]);
                int expected = Encode16(linear);
                int value = BinaryPrimitives.ReadUInt16LittleEndian(actual.Slice(2 * ((4 * p) + c)));
                Assert.IsTrue(Math.Abs(expected - value) <= 1, $"pixel {p} channel {c}: {value} against {expected}");
            }

            Assert.AreEqual(samples[(4 * p) + 3], BinaryPrimitives.ReadUInt16LittleEndian(actual.Slice(2 * ((4 * p) + 3))));
        }

        // Pure red at 16 bits: the first column of the matrix, encoded.
        Assert.IsTrue(Math.Abs(Encode16(0.152286) - BinaryPrimitives.ReadUInt16LittleEndian(actual)) <= 1);
    }

    private static double Decode16(int value)
    {
        double c = value / 65535.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static int Encode16(double linear)
    {
        double l = Math.Min(1.0, Math.Max(0.0, linear));
        double e = l <= 0.0031308 ? 12.92 * l : (1.055 * Math.Pow(l, 1.0 / 2.4)) - 0.055;
        return (int)Math.Floor((e * 65535.0) + 0.5);
    }

    [TestMethod]
    public void Rgb48Image_KeepsItsFormat()
    {
        using RasterImage source = Gradient(5, 2, PixelFormat.Rgb48);
        using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Achromatopsia);
        Assert.AreEqual(PixelFormat.Rgb48, result.PixelFormat);
        Span<byte> row = result.GetRowSpan(0);
        for (int x = 0; x < 5; x++)
        {
            int r = BinaryPrimitives.ReadUInt16LittleEndian(row.Slice(6 * x));
            int g = BinaryPrimitives.ReadUInt16LittleEndian(row.Slice((6 * x) + 2));
            int b = BinaryPrimitives.ReadUInt16LittleEndian(row.Slice((6 * x) + 4));
            Assert.AreEqual(r, g);
            Assert.AreEqual(g, b);
        }
    }

    [TestMethod]
    public void GrayFormats_AreReturnedUnchanged()
    {
        foreach (PixelFormat format in new[] { PixelFormat.Gray8, PixelFormat.Gray16, PixelFormat.GrayAlpha16 })
        {
            using RasterImage source = Gradient(37, 2, format);
            using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Tritanopia);
            Assert.AreEqual(format, result.PixelFormat);
            for (int y = 0; y < 2; y++)
            {
                CollectionAssert.AreEqual(RowBytes(source, y), RowBytes(result, y), $"{format}");
            }
        }
    }

    [TestMethod]
    public void SeverityZero_ReturnsAnExactCopyOfEveryFormat()
    {
        foreach (PixelFormat format in Enum.GetValues<PixelFormat>())
        {
            using RasterImage source = Gradient(33, 2, format);
            byte[] palette = new byte[4 * 256];
            for (int i = 0; i < palette.Length; i++)
            {
                palette[i] = (byte)(i * 11);
            }

            using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Deuteranopia, 0.0, palette);
            bool indexed = PixelConverter.IsIndexed(format);
            Assert.AreEqual(indexed ? PixelFormat.Rgba32 : format, result.PixelFormat);
            if (!indexed)
            {
                for (int y = 0; y < 2; y++)
                {
                    CollectionAssert.AreEqual(RowBytes(source, y), RowBytes(result, y), $"{format}");
                }
            }
        }
    }

    [TestMethod]
    public void IndexedImage_BecomesRgba32WithThePaletteApplied()
    {
        using var source = RasterImage.Create(4, 1, PixelFormat.Indexed2);
        source.GetRowSpan(0)[0] = 0b00_01_10_11;
        byte[] palette = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 128, 200, 100, 50, 255];
        using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Protanopia, 1.0, palette);
        Assert.AreEqual(PixelFormat.Rgba32, result.PixelFormat);
        byte[] simulatedPalette = new byte[palette.Length];
        ColorVisionSimulator.SimulateRgba(palette, simulatedPalette, ColorVisionKind.Protanopia, 1.0);
        CollectionAssert.AreEqual(simulatedPalette, RowBytes(result, 0));
        CollectionAssert.AreEqual(new byte[] { 109, 95, 0, 255 }, RowBytes(result, 0)[..4]);
    }

    [TestMethod]
    public void Result_KeepsResolutionAndDoesNotChangeTheSource()
    {
        using RasterImage source = Gradient(8, 8, PixelFormat.Rgba32);
        byte[] before = RowBytes(source, 3);
        using RasterImage result = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Protanopia, 0.4);
        Assert.AreEqual(source.DpiX, result.DpiX);
        Assert.AreEqual(source.DpiY, result.DpiY);
        CollectionAssert.AreEqual(before, RowBytes(source, 3));
        using RasterImage again = ColorVisionSimulator.SimulateColorVision(source, ColorVisionKind.Protanopia, 0.4);
        CollectionAssert.AreEqual(RowBytes(result, 3), RowBytes(again, 3));
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void BadArguments_Throw()
    {
        using RasterImage image = Gradient(2, 2, PixelFormat.Rgba32);
        Assert.Throws<ArgumentNullException>(() => ColorVisionSimulator.SimulateColorVision(null!, ColorVisionKind.Protanopia));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorVisionSimulator.SimulateColorVision(image, ColorVisionKind.Protanopia, -0.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorVisionSimulator.SimulateColorVision(image, ColorVisionKind.Protanopia, 1.01));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorVisionSimulator.SimulateColorVision(image, ColorVisionKind.Protanopia, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorVisionSimulator.SimulateColorVision(image, (ColorVisionKind)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => ColorVisionSimulator.SimulateColor(default, ColorVisionKind.Tritanopia, double.PositiveInfinity));

        using var indexed = RasterImage.Create(2, 2, PixelFormat.Indexed8);
        Assert.Throws<ArgumentException>(() => ColorVisionSimulator.SimulateColorVision(indexed, ColorVisionKind.Protanopia));

        var disposed = RasterImage.Create(2, 2, PixelFormat.Rgba32);
        disposed.Dispose();
        Assert.Throws<ObjectDisposedException>(() => ColorVisionSimulator.SimulateColorVision(disposed, ColorVisionKind.Protanopia));
    }

    [TestMethod]
    public void SimulateRgba_ChecksItsBuffers()
    {
        byte[] pixels = new byte[8];
        Assert.Throws<ArgumentException>(() => ColorVisionSimulator.SimulateRgba(new byte[7], new byte[8], ColorVisionKind.Protanopia));
        Assert.Throws<ArgumentException>(() => ColorVisionSimulator.SimulateRgba(pixels, new byte[4], ColorVisionKind.Protanopia));
        Assert.Throws<ArgumentException>(() => ColorVisionSimulator.SimulateRgba(pixels.AsSpan(0, 4), pixels.AsSpan(2, 4), ColorVisionKind.Protanopia));

        // In place is allowed.
        byte[] inPlace = [255, 0, 0, 9, 0, 255, 0, 9];
        ColorVisionSimulator.SimulateRgba(inPlace, inPlace, ColorVisionKind.Protanopia);
        CollectionAssert.AreEqual(new byte[] { 109, 95, 0, 9, 255, 229, 0, 9 }, inPlace);
    }
}
