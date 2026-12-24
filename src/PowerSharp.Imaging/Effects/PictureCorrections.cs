// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Imaging.Effects;

/// <summary>
/// The picture corrections that Office stores beside a picture and bakes into it: brightness and contrast, saturation, color temperature, and sharpness (spec 10 FR-FMT-170).
/// </summary>
/// <remarks>
/// <para>
/// No standard says what the numbers of the file do to a pixel. The algorithms are the PowerSharp team's own; <c>docs/research/picture-corrections.md</c> gives the formulas, their sources and what a
/// comparison with PowerPoint has to settle. Every method leaves its argument alone and returns a new <see cref="PixelFormat.Rgba32"/> image with the size, resolution, profile and
/// metadata of the source, which the caller disposes. The pixels are taken as sRGB, and the alpha never changes. A value that means no change gives the pixels of the source.
/// </para>
/// <para>The arithmetic is scalar and uses only the basic operations of IEEE 754, so that the result has the same bytes on every machine (FR-FMT-172).</para>
/// </remarks>
public static class PictureCorrections
{
    /// <summary>The color temperature in kelvin that changes nothing.</summary>
    public const int NeutralTemperature = 6500;

    /// <summary>The lowest color temperature of the file format.</summary>
    public const int MinTemperature = 1500;

    /// <summary>The highest color temperature of the file format.</summary>
    public const int MaxTemperature = 11500;

    // Of 65,536 shares of linear light the sRGB byte; the darkest step is a twentieth of a byte.
    private static readonly Lazy<byte[]> s_encoded = new(static () =>
    {
        byte[] table = new byte[65536];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = ToByte(SrgbTransfer.Encode(i / 65535.0) * 255);
        }

        return table;
    });

    // IEC 61966-2-1: linear sRGB to CIE XYZ, for the white D65.
    private static readonly double[] s_toXyz = [0.4124, 0.3576, 0.1805, 0.2126, 0.7152, 0.0722, 0.0193, 0.1192, 0.9505];

    /// <summary>Changes the brightness and the contrast.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="brightness">The change of the brightness, from -1 (black) to 1 (white).</param>
    /// <param name="contrast">The change of the contrast, from -1 (a flat gray) to 1 (only the darkest and the lightest values).</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A value is outside its range.</exception>
    public static RasterImage AdjustBrightnessContrast(RasterImage source, double brightness, double contrast)
    {
        Require(brightness, -1, 1, nameof(brightness));
        Require(contrast, -1, 1, nameof(contrast));

        // The formula of a:lum, which was measured in PowerPoint (spec 10 section 6.11), without its rounding to single precision.
        double factor = contrast >= 0 ? 1 / Math.Max(1 - contrast, 0.001) : 1 + contrast;
        double half = 127.5 * brightness;
        byte[] table = new byte[256];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = brightness == 0 && contrast == 0 ? (byte)i : (byte)Math.Clamp(Math.Floor(((i + half - 127.5) * factor) + 127.5 + half), 0, 255);
        }

        return Map(source, (ref byte r, ref byte g, ref byte b) =>
        {
            r = table[r];
            g = table[g];
            b = table[b];
        });
    }

    /// <summary>Changes the saturation: every channel moves away from the gray of the pixel, or towards it.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="saturation">The saturation: 0 gives grays, 1 changes nothing, and 4 is the most.</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="saturation"/> is not from 0 to 4.</exception>
    public static RasterImage AdjustSaturation(RasterImage source, double saturation)
    {
        Require(saturation, 0, 4, nameof(saturation));
        return Map(source, (ref byte r, ref byte g, ref byte b) =>
        {
            // The gray of PowerPoint (spec 10 section 6.11, P1).
            double gray = ((2125 * r) + (7154 * g) + (721 * b)) / 10000.0;
            r = ToByte(gray + ((r - gray) * saturation));
            g = ToByte(gray + ((g - gray) * saturation));
            b = ToByte(gray + ((b - gray) * saturation));
        });
    }

    /// <summary>
    /// Changes the color temperature: the picture becomes what it would be had its light, of the given temperature, been the neutral one. A temperature below <see cref="NeutralTemperature"/> makes it
    /// bluer, one above makes it more orange.
    /// </summary>
    /// <param name="source">The picture.</param>
    /// <param name="kelvin">The temperature of the light in kelvin, from <see cref="MinTemperature"/> to <see cref="MaxTemperature"/>.</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kelvin"/> is outside its range.</exception>
    public static RasterImage AdjustTemperature(RasterImage source, int kelvin)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(kelvin, MinTemperature);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(kelvin, MaxTemperature);
        if (kelvin == NeutralTemperature)
        {
            return Map(source, static (ref byte _, ref byte _, ref byte _) => { });
        }

        double[] matrix = GetAdaptation(kelvin);
        byte[] encoded = s_encoded.Value;
        double[] linear = new double[256];
        for (int i = 0; i < linear.Length; i++)
        {
            linear[i] = SrgbTransfer.Decode(i / 255.0);
        }

        return Map(source, (ref byte r, ref byte g, ref byte b) =>
        {
            (double x, double y, double z) = (linear[r], linear[g], linear[b]);
            r = Encode((matrix[0] * x) + (matrix[1] * y) + (matrix[2] * z));
            g = Encode((matrix[3] * x) + (matrix[4] * y) + (matrix[5] * z));
            b = Encode((matrix[6] * x) + (matrix[7] * y) + (matrix[8] * z));
        });

        byte Encode(double value)
        {
            return encoded[(int)Math.Floor((Math.Clamp(value, 0, 1) * 65535) + 0.5)];
        }
    }

    /// <summary>Sharpens or softens the picture with a blur over 5 by 5 pixels: a positive amount adds the difference to it, a negative one takes it away.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="amount">The amount, from -1 (the blurred picture) to 1.</param>
    /// <returns>The corrected picture.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="amount"/> is not from -1 to 1.</exception>
    public static RasterImage SharpenSoften(RasterImage source, double amount)
    {
        Require(amount, -1, 1, nameof(amount));
        RasterImage result = Map(source, static (ref byte _, ref byte _, ref byte _) => { });
        if (amount == 0 || result.Width == 0)
        {
            return result;
        }

        try
        {
            Filter(result, amount > 0 ? 2 * amount : amount);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    private delegate void PixelFunction(ref byte r, ref byte g, ref byte b);

    private static RasterImage Map(RasterImage source, PixelFunction function)
    {
        ArgumentNullException.ThrowIfNull(source);
        RasterImage result = PixelConverter.Convert(source, PixelFormat.Rgba32);
        for (int y = 0; y < result.Height; y++)
        {
            Span<byte> row = result.GetRowSpan(y);
            for (int i = 0; i < 4 * result.Width; i += 4)
            {
                function(ref row[i], ref row[i + 1], ref row[i + 2]);
            }
        }

        return result;
    }

    // Adds a multiple of the difference to the blur, in place. The blur is that of the premultiplied colors, so that the color of transparent pixels has no part in it. The weights are 1 4 6 4 1 in both
    // directions; beyond the edges the pixels of the edge go on.
    private static void Filter(RasterImage image, double strength)
    {
        int width = image.Width;
        int height = image.Height;

        // The rows of the source that the present one needs, already blurred along the row: sums with weights that add up to 16.
        int[][] blurred = new int[5][];
        for (int i = 0; i < blurred.Length; i++)
        {
            blurred[i] = new int[4 * width];
        }

        for (int i = -2; i < 2; i++)
        {
            BlurRow(image.GetRowSpan(Math.Clamp(i, 0, height - 1)), blurred[i + 2], width);
        }

        for (int y = 0; y < height; y++)
        {
            // The row two below was not changed yet; at the bottom it is the last one, whose sums are kept.
            if (y + 2 < height)
            {
                BlurRow(image.GetRowSpan(y + 2), blurred[4], width);
            }
            else
            {
                blurred[3].CopyTo(blurred[4], 0);
            }

            Span<byte> row = image.GetRowSpan(y);
            for (int i = 0; i < 4 * width; i += 4)
            {
                int alpha = Sum(blurred, i + 3);
                if (alpha == 0 || row[i + 3] == 0)
                {
                    continue;
                }

                for (int channel = i; channel < i + 3; channel++)
                {
                    double blur = Sum(blurred, channel) / (double)alpha;
                    row[channel] = ToByte(row[channel] + ((row[channel] - blur) * strength));
                }
            }

            (blurred[0], blurred[1], blurred[2], blurred[3], blurred[4]) = (blurred[1], blurred[2], blurred[3], blurred[4], blurred[0]);
        }
    }

    private static int Sum(int[][] rows, int index)
    {
        return rows[0][index] + (4 * rows[1][index]) + (6 * rows[2][index]) + (4 * rows[3][index]) + rows[4][index];
    }

    private static void BlurRow(ReadOnlySpan<byte> row, int[] target, int width)
    {
        for (int x = 0; x < width; x++)
        {
            int r = 0;
            int g = 0;
            int b = 0;
            int a = 0;
            for (int offset = -2; offset <= 2; offset++)
            {
                int at = 4 * Math.Clamp(x + offset, 0, width - 1);
                int weight = (offset switch { 0 => 6, 1 or -1 => 4, _ => 1 }) * row[at + 3];
                r += weight * row[at];
                g += weight * row[at + 1];
                b += weight * row[at + 2];
                a += weight;
            }

            target[4 * x] = r;
            target[(4 * x) + 1] = g;
            target[(4 * x) + 2] = b;
            target[(4 * x) + 3] = a;
        }
    }

    // The matrix on linear sRGB that turns the white of the light into the neutral white.
    private static double[] GetAdaptation(int kelvin)
    {
        return Bradford.Multiply(Bradford.Invert(s_toXyz), Bradford.Multiply(Bradford.Adaptation(GetWhite(kelvin), GetWhite(NeutralTemperature)), s_toXyz));
    }

    // The color of a black body, with the luminance 1: M. Krystek, "An algorithm to calculate correlated colour temperature", Color Research and Application 10 (1985), for 1,000 to 15,000 K.
    private static IccXyz GetWhite(double t)
    {
        double u = (0.860117757 + (1.54118254e-4 * t) + (1.28641212e-7 * t * t)) / (1 + (8.42420235e-4 * t) + (7.08145163e-7 * t * t));
        double v = (0.317398726 + (4.22806245e-5 * t) + (4.20481691e-8 * t * t)) / (1 - (2.89741816e-5 * t) + (1.61456053e-7 * t * t));
        double scale = (2 * u) - (8 * v) + 4;
        double x = 3 * u / scale;
        double y = 2 * v / scale;
        return new IccXyz(x / y, 1, (1 - x - y) / y);
    }

    private static byte ToByte(double value)
    {
        return (byte)Math.Clamp(Math.Round(value, MidpointRounding.ToEven), 0, 255);
    }

    private static void Require(double value, double least, double most, string name)
    {
        if (!(value >= least && value <= most))
        {
            throw new ArgumentOutOfRangeException(name, value, FormattableString.Invariant($"The value must be from {least} to {most}."));
        }
    }
}
