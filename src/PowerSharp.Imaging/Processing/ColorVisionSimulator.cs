// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Imaging.Processing;

/// <summary>The kinds of colour vision deficiency that <see cref="ColorVisionSimulator"/> simulates (spec 14 FR-IMG-597).</summary>
public enum ColorVisionKind
{
    /// <summary>Protanopia: no long-wavelength (L) cones; red is dark and red and green are confused.</summary>
    Protanopia,

    /// <summary>Deuteranopia: no medium-wavelength (M) cones; red and green are confused.</summary>
    Deuteranopia,

    /// <summary>Tritanopia: no short-wavelength (S) cones; blue and yellow are confused.</summary>
    Tritanopia,

    /// <summary>Achromatopsia: no colour vision; every colour becomes its BT.709 luminance.</summary>
    Achromatopsia,
}

/// <summary>
/// Simulates colour vision deficiencies on raster images (spec 14 FR-IMG-597), for the vision and accessibility renders of
/// chapters 24 and 38.
/// </summary>
/// <remarks>
/// <para>
/// <b>Model.</b> Protanopia, deuteranopia and tritanopia use the matrices of G. M. Machado, M. M. Oliveira and L. A. F. Fernandes,
/// "A Physiologically-based Model for Simulation of Color Vision Deficiency", IEEE Transactions on Visualization and Computer
/// Graphics 15(6), 2009, pp. 1291-1298. The matrices are Table 1 of the authors' tutorial page
/// (<c>https://www.inf.ufrgs.br/~oliveira/pubs_files/CVD_Simulation/CVD_Simulation.html</c>): one 3×3 matrix per kind for each severity
/// from 0.0 to 1.0 in steps of 0.1, where 1.0 is dichromacy and 0.0 is normal vision (the identity). A simulated colour is the product
/// of the matrix and the reference colour, both as linear-light RGB. A severity between two steps blends the two nearest matrices
/// with the weight of the fraction, as the tutorial describes (severity 0.873 weighs 0.73 of the 0.9 matrix).
/// </para>
/// <para>
/// <b>Pipeline.</b> The sRGB samples are decoded to linear light with the IEC 61966-2-1 function of <see cref="SrgbTransfer"/> (which
/// uses <see cref="PowerSharp.Primitives.Geometry.DeterministicMath"/>), multiplied by the matrix in double precision in a fixed
/// order, clamped to [0, 1] and encoded again; the quantization is <c>round(encode(l) × 255)</c> with ties rounded up, evaluated
/// through a table of the 255 linear values at which the rounded result changes. The results are therefore the same bytes on every
/// machine. The image is assumed to be in sRGB, as materialized images are (FR-IMG-220). Alpha is never changed.
/// </para>
/// <para>
/// <b>Achromatopsia</b> maps the linear colour to the BT.709 luminance <c>Y = 0.2126 R + 0.7152 G + 0.0722 B</c> in all three channels.
/// The specification gives no severity for it; here the matrix of severity <c>s</c> is <c>(1 - s) I + s L</c>, where <c>L</c> has the
/// luminance row three times, so severity 1 is the full achromatopsia and 0 is the identity.
/// </para>
/// <para>
/// Neutral colours (R = G = B) are fixed by every matrix, since each row of a matrix sums to 1 (to 6 digits), so gray formats are
/// returned unchanged. Severity 0 returns an exact copy.
/// </para>
/// </remarks>
public static class ColorVisionSimulator
{
    /// <summary>Simulates a colour vision deficiency on an image.</summary>
    /// <param name="source">The image, in sRGB; it is not changed.</param>
    /// <param name="kind">The kind of deficiency.</param>
    /// <param name="severity">The severity, from 0 (normal vision) to 1 (the full deficiency).</param>
    /// <param name="palette">The colours of an indexed source, four bytes per entry (<c>R, G, B, A</c>, straight alpha); ignored for the other sources.</param>
    /// <returns>
    /// A new image that the caller disposes, with the size, resolution, profile and metadata of the source. It has the pixel format of
    /// the source, except that an indexed source gives <see cref="PixelFormat.Rgba32"/> (the palette is applied; to keep the indices,
    /// simulate the palette with <see cref="SimulateRgba(ReadOnlySpan{byte}, Span{byte}, ColorVisionKind, double)"/> instead). The 16-bit
    /// formats are processed at 16 bits; the others at 8 bits, the premultiplied ones through straight alpha and CMYK through the naive
    /// conversion of <see cref="PixelConverter"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="source"/> was disposed.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value, or <paramref name="severity"/> is not in [0, 1] (NaN included).</exception>
    /// <exception cref="ArgumentException">An indexed source has no palette.</exception>
    public static RasterImage SimulateColorVision(RasterImage source, ColorVisionKind kind, double severity = 1.0, ReadOnlySpan<byte> palette = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ObjectDisposedException.ThrowIf(source.IsDisposed, source);
        Matrix3 matrix = GetMatrix(kind, severity);
        PixelFormat sourceFormat = source.PixelFormat;
        bool indexed = PixelConverter.IsIndexed(sourceFormat);
        if (indexed && source.Width > 0 && palette.Length < 4)
        {
            throw new ArgumentException("A row of palette indices needs a palette of at least one entry.", nameof(palette));
        }

        PixelFormat destinationFormat = indexed ? PixelFormat.Rgba32 : sourceFormat;
        bool identity = matrix.IsIdentity || sourceFormat is PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16;
        var result = RasterImage.Create(source.Width, source.Height, destinationFormat);
        try
        {
            for (int y = 0; y < source.Height; y++)
            {
                ReadOnlySpan<byte> from = source.GetRowSpan(y);
                Span<byte> to = result.GetRowSpan(y);
                if (identity)
                {
                    PixelConverter.ConvertRow(from, sourceFormat, to, destinationFormat, source.Width, palette);
                }
                else if (sourceFormat is PixelFormat.Rgb48 or PixelFormat.Rgba64)
                {
                    ApplyWide(from, to, source.Width, sourceFormat == PixelFormat.Rgba64 ? 4 : 3, matrix);
                }
                else
                {
                    ApplyNarrowRow(from, sourceFormat, to, destinationFormat, source.Width, palette, matrix);
                }
            }

            result.SetDpi(source.DpiX, source.DpiY);
            result.SetProfile(source.Profile);
            result.SetMetadata(source.Metadata);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>Simulates a colour vision deficiency on straight 8-bit pixels, <c>R, G, B, A</c> in sRGB, for instance the entries of a palette. The alpha is copied.</summary>
    /// <param name="source">The pixels, four bytes each.</param>
    /// <param name="destination">Receives the simulated pixels; at least as long as <paramref name="source"/>. It may be the same memory as <paramref name="source"/>, but must not otherwise overlap it.</param>
    /// <param name="kind">The kind of deficiency.</param>
    /// <param name="severity">The severity, from 0 (normal vision) to 1 (the full deficiency).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value, or <paramref name="severity"/> is not in [0, 1] (NaN included).</exception>
    /// <exception cref="ArgumentException">The length of <paramref name="source"/> is not a multiple of four, <paramref name="destination"/> is shorter, or the spans overlap other than exactly.</exception>
    public static void SimulateRgba(ReadOnlySpan<byte> source, Span<byte> destination, ColorVisionKind kind, double severity = 1.0)
    {
        Matrix3 matrix = GetMatrix(kind, severity);
        if ((source.Length & 3) != 0)
        {
            throw new ArgumentException("A row of four-byte pixels has a multiple of four bytes.", nameof(source));
        }

        if (destination.Length < source.Length)
        {
            throw new ArgumentException("The destination is shorter than the source.", nameof(destination));
        }

        destination = destination.Slice(0, source.Length);
        if (source.Overlaps(destination, out int offset) && offset != 0)
        {
            throw new ArgumentException("The destination overlaps the source other than exactly.", nameof(destination));
        }

        if (matrix.IsIdentity)
        {
            source.CopyTo(destination);
            return;
        }

        ApplyRgba8(source, destination, source.Length / 4, matrix);
    }

    /// <summary>Simulates a colour vision deficiency on one colour.</summary>
    /// <param name="color">The sRGB colour with straight alpha.</param>
    /// <param name="kind">The kind of deficiency.</param>
    /// <param name="severity">The severity, from 0 (normal vision) to 1 (the full deficiency).</param>
    /// <returns>The simulated colour; the alpha is unchanged.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined value, or <paramref name="severity"/> is not in [0, 1] (NaN included).</exception>
    public static Rgba32 SimulateColor(Rgba32 color, ColorVisionKind kind, double severity = 1.0)
    {
        Span<byte> pixel = [color.R, color.G, color.B, color.A];
        SimulateRgba(pixel, pixel, kind, severity);
        return new Rgba32(pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    // ------------------------------------------------------------------ the pipeline

    private static void ApplyNarrowRow(ReadOnlySpan<byte> source, PixelFormat sourceFormat, Span<byte> destination, PixelFormat destinationFormat, int width, ReadOnlySpan<byte> palette, Matrix3 matrix)
    {
        int sourceBits = sourceFormat.GetBitsPerPixel();
        int destinationBits = destinationFormat.GetBitsPerPixel();
        Span<byte> rgba = stackalloc byte[PixelKernels.ChunkPixels * 4];
        for (int first = 0; first < width; first += PixelKernels.ChunkPixels)
        {
            int count = Math.Min(PixelKernels.ChunkPixels, width - first);
            ReadOnlySpan<byte> from = source.Slice((int)(((long)first * sourceBits) >> 3));
            Span<byte> to = destination.Slice((int)(((long)first * destinationBits) >> 3));
            if (destinationFormat == PixelFormat.Rgba32)
            {
                PixelConverter.ConvertRow(from, sourceFormat, to, PixelFormat.Rgba32, count, palette);
                ApplyRgba8(to, to, count, matrix);
            }
            else
            {
                PixelConverter.ConvertRow(from, sourceFormat, rgba, PixelFormat.Rgba32, count, palette);
                ApplyRgba8(rgba, rgba, count, matrix);
                PixelConverter.ConvertRow(rgba, PixelFormat.Rgba32, to, destinationFormat, count);
            }
        }
    }

    /// <summary>The 8-bit kernel: linear light through a 256-entry table, the matrix in double precision, and the 255-threshold encoding. The buffers are the same or disjoint.</summary>
    private static void ApplyRgba8(ReadOnlySpan<byte> source, Span<byte> destination, int count, Matrix3 matrix)
    {
        double[] decode = TransferTables.Decode8;
        double[] thresholds = TransferTables.EncodeThresholds;
        for (int p = 0; p < count; p++)
        {
            int index = 4 * p;
            double r = decode[source[index]];
            double g = decode[source[index + 1]];
            double b = decode[source[index + 2]];
            byte alpha = source[index + 3];
            destination[index] = Encode8(thresholds, (matrix.M00 * r) + (matrix.M01 * g) + (matrix.M02 * b));
            destination[index + 1] = Encode8(thresholds, (matrix.M10 * r) + (matrix.M11 * g) + (matrix.M12 * b));
            destination[index + 2] = Encode8(thresholds, (matrix.M20 * r) + (matrix.M21 * g) + (matrix.M22 * b));
            destination[index + 3] = alpha;
        }
    }

    /// <summary>The number of thresholds that do not exceed the linear value, which is <c>round(encode(l) × 255)</c> with ties rounded up.</summary>
    private static byte Encode8(double[] thresholds, double linear)
    {
        if (!(linear > 0.0))
        {
            return 0;
        }

        int low = 0;
        int high = thresholds.Length;
        while (low < high)
        {
            int middle = (low + high) >> 1;
            if (thresholds[middle] <= linear)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return (byte)low;
    }

    /// <summary>The 16-bit kernel for <see cref="PixelFormat.Rgb48"/> and <see cref="PixelFormat.Rgba64"/> rows: <c>round(encode(l) × 65,535)</c> with ties rounded up.</summary>
    private static void ApplyWide(ReadOnlySpan<byte> source, Span<byte> destination, int width, int samples, Matrix3 matrix)
    {
        for (int p = 0; p < width; p++)
        {
            int index = 2 * samples * p;
            double r = SrgbTransfer.Decode(BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(index)) / 65535.0);
            double g = SrgbTransfer.Decode(BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(index + 2)) / 65535.0);
            double b = SrgbTransfer.Decode(BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(index + 4)) / 65535.0);
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(index), Encode16((matrix.M00 * r) + (matrix.M01 * g) + (matrix.M02 * b)));
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(index + 2), Encode16((matrix.M10 * r) + (matrix.M11 * g) + (matrix.M12 * b)));
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(index + 4), Encode16((matrix.M20 * r) + (matrix.M21 * g) + (matrix.M22 * b)));
            if (samples == 4)
            {
                destination[index + 6] = source[index + 6];
                destination[index + 7] = source[index + 7];
            }
        }
    }

    private static ushort Encode16(double linear)
    {
        double scaled = SrgbTransfer.Encode(linear) * 65535.0;
        return (ushort)Math.Floor(scaled + 0.5);
    }

    // ------------------------------------------------------------------ the matrices

    private static Matrix3 GetMatrix(ColorVisionKind kind, double severity)
    {
        if (kind is < ColorVisionKind.Protanopia or > ColorVisionKind.Achromatopsia)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The colour vision kind is not a defined value.");
        }

        if (!(severity >= 0.0 && severity <= 1.0))
        {
            throw new ArgumentOutOfRangeException(nameof(severity), severity, "The severity is a number from 0 to 1.");
        }

        if (kind == ColorVisionKind.Achromatopsia)
        {
            return Matrix3.Blend(Matrix3.Identity, Matrix3.Luminance, severity);
        }

        double position = severity * 10.0;
        int step = (int)Math.Floor(position);
        double weight = position - step;
        if (weight < 1e-9)
        {
            weight = 0.0;
        }
        else if (weight > 1.0 - 1e-9)
        {
            step++;
            weight = 0.0;
        }

        double[] table = kind switch
        {
            ColorVisionKind.Protanopia => PublishedMatrices.Protanopia,
            ColorVisionKind.Deuteranopia => PublishedMatrices.Deuteranopia,
            _ => PublishedMatrices.Tritanopia,
        };
        var low = Matrix3.FromStep(table, step);
        return weight == 0.0 ? low : Matrix3.Blend(low, Matrix3.FromStep(table, step + 1), weight);
    }

    private readonly record struct Matrix3(double M00, double M01, double M02, double M10, double M11, double M12, double M20, double M21, double M22)
    {
        public static Matrix3 Identity { get; } = new(1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0);

        public static Matrix3 Luminance { get; } = new(0.2126, 0.7152, 0.0722, 0.2126, 0.7152, 0.0722, 0.2126, 0.7152, 0.0722);

        public bool IsIdentity => this == Identity;

        /// <summary>The matrix of severity <c>step / 10</c>: the identity for 0, else row <c>step - 1</c> of the table of 10.</summary>
        public static Matrix3 FromStep(double[] table, int step)
        {
            if (step <= 0)
            {
                return Identity;
            }

            int i = 9 * (step - 1);
            return new Matrix3(table[i], table[i + 1], table[i + 2], table[i + 3], table[i + 4], table[i + 5], table[i + 6], table[i + 7], table[i + 8]);
        }

        /// <summary>(1 - w) a + w b, element by element.</summary>
        public static Matrix3 Blend(Matrix3 a, Matrix3 b, double w)
        {
            double v = 1.0 - w;
            return new Matrix3(
                (v * a.M00) + (w * b.M00),
                (v * a.M01) + (w * b.M01),
                (v * a.M02) + (w * b.M02),
                (v * a.M10) + (w * b.M10),
                (v * a.M11) + (w * b.M11),
                (v * a.M12) + (w * b.M12),
                (v * a.M20) + (w * b.M20),
                (v * a.M21) + (w * b.M21),
                (v * a.M22) + (w * b.M22));
        }
    }

    private static class TransferTables
    {
        /// <summary>The linear light of every 8-bit sRGB value.</summary>
        public static readonly double[] Decode8 = BuildDecode();

        /// <summary>Entry k is the linear light at which the encoded value reaches k + 0.5 of 255, that is where the rounded 8-bit result becomes k + 1.</summary>
        public static readonly double[] EncodeThresholds = BuildThresholds();

        private static double[] BuildDecode()
        {
            double[] table = new double[256];
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = SrgbTransfer.Decode(i / 255.0);
            }

            return table;
        }

        private static double[] BuildThresholds()
        {
            double[] table = new double[255];
            for (int i = 0; i < table.Length; i++)
            {
                table[i] = SrgbTransfer.Decode((i + 0.5) / 255.0);
            }

            return table;
        }
    }

    /// <summary>
    /// Table 1 of the Machado, Oliveira and Fernandes tutorial page: for severities 0.1 to 1.0, nine numbers per severity, the rows of the
    /// matrix one after the other. Copied digit for digit from the page (which gives 0.990338 and -0.194214 for protanopia at 0.9).
    /// </summary>
    private static class PublishedMatrices
    {
        public static readonly double[] Protanopia =
        [
            0.856167, 0.182038, -0.038205, 0.029342, 0.955115, 0.015544, -0.002880, -0.001563, 1.004443,
            0.734766, 0.334872, -0.069637, 0.051840, 0.919198, 0.028963, -0.004928, -0.004209, 1.009137,
            0.630323, 0.465641, -0.095964, 0.069181, 0.890046, 0.040773, -0.006308, -0.007724, 1.014032,
            0.539009, 0.579343, -0.118352, 0.082546, 0.866121, 0.051332, -0.007136, -0.011959, 1.019095,
            0.458064, 0.679578, -0.137642, 0.092785, 0.846313, 0.060902, -0.007494, -0.016807, 1.024301,
            0.385450, 0.769005, -0.154455, 0.100526, 0.829802, 0.069673, -0.007442, -0.022190, 1.029632,
            0.319627, 0.849633, -0.169261, 0.106241, 0.815969, 0.077790, -0.007025, -0.028051, 1.035076,
            0.259411, 0.923008, -0.182420, 0.110296, 0.804340, 0.085364, -0.006276, -0.034346, 1.040622,
            0.203876, 0.990338, -0.194214, 0.112975, 0.794542, 0.092483, -0.005222, -0.041043, 1.046265,
            0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998,
        ];

        public static readonly double[] Deuteranopia =
        [
            0.866435, 0.177704, -0.044139, 0.049567, 0.939063, 0.011370, -0.003453, 0.007233, 0.996220,
            0.760729, 0.319078, -0.079807, 0.090568, 0.889315, 0.020117, -0.006027, 0.013325, 0.992702,
            0.675425, 0.433850, -0.109275, 0.125303, 0.847755, 0.026942, -0.007950, 0.018572, 0.989378,
            0.605511, 0.528560, -0.134071, 0.155318, 0.812366, 0.032316, -0.009376, 0.023176, 0.986200,
            0.547494, 0.607765, -0.155259, 0.181692, 0.781742, 0.036566, -0.010410, 0.027275, 0.983136,
            0.498864, 0.674741, -0.173604, 0.205199, 0.754872, 0.039929, -0.011131, 0.030969, 0.980162,
            0.457771, 0.731899, -0.189670, 0.226409, 0.731012, 0.042579, -0.011595, 0.034333, 0.977261,
            0.422823, 0.781057, -0.203881, 0.245752, 0.709602, 0.044646, -0.011843, 0.037423, 0.974421,
            0.392952, 0.823610, -0.216562, 0.263559, 0.690210, 0.046232, -0.011910, 0.040281, 0.971630,
            0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881,
        ];

        public static readonly double[] Tritanopia =
        [
            0.926670, 0.092514, -0.019184, 0.021191, 0.964503, 0.014306, 0.008437, 0.054813, 0.936750,
            0.895720, 0.133330, -0.029050, 0.029997, 0.945400, 0.024603, 0.013027, 0.104707, 0.882266,
            0.905871, 0.127791, -0.033662, 0.026856, 0.941251, 0.031893, 0.013410, 0.148296, 0.838294,
            0.948035, 0.089490, -0.037526, 0.014364, 0.946792, 0.038844, 0.010853, 0.193991, 0.795156,
            1.017277, 0.027029, -0.044306, -0.006113, 0.958479, 0.047634, 0.006379, 0.248708, 0.744913,
            1.104996, -0.046633, -0.058363, -0.032137, 0.971635, 0.060503, 0.001336, 0.317922, 0.680742,
            1.193214, -0.109812, -0.083402, -0.058496, 0.979410, 0.079086, -0.002346, 0.403492, 0.598854,
            1.257728, -0.139648, -0.118081, -0.078003, 0.975409, 0.102594, -0.003316, 0.501214, 0.502102,
            1.278864, -0.125333, -0.153531, -0.084748, 0.957674, 0.127074, -0.000989, 0.601151, 0.399838,
            1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900,
        ];
    }
}
