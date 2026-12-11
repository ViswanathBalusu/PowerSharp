// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// A change of the colour of the pixels that a PNG colour chunk asks for (FR-IMG-218 to FR-IMG-220): it works on the four 16-bit samples
/// (red, green, blue, alpha) of each pixel before they are packed into the pixel format, and leaves alpha as it is.
/// </summary>
internal abstract class PngColorTransform
{
    /// <summary>Changes the colour samples of the pixels in place.</summary>
    /// <param name="wide">Four 16-bit samples per pixel: red, green, blue, alpha. The length is a multiple of 4.</param>
    internal abstract void Apply(Span<ushort> wide);
}

/// <summary>
/// The transfer functions and chromaticities that the colour transforms use: the sRGB curve (IEC 61966-2-1), the perceptual quantizer
/// (SMPTE ST 2084 as BT.2100 uses it), hybrid log-gamma (BT.2100) and the primaries of ITU-T H.273 (the values of cICP).
/// </summary>
/// <remarks>
/// The functions are evaluated in double precision with <see cref="Math.Pow(double, double)"/> and <see cref="Math.Exp(double)"/>. The
/// platform maths library may differ in the last bit between runtime identifiers, so a sample can differ by one 16-bit code between them;
/// 8-bit output is the same (NFR-IMG-010 covers codecs, not colour management).
/// </remarks>
internal static class PngTransfer
{
    // SMPTE ST 2084 constants.
    private const double PqM1 = 2610.0 / 16384.0;
    private const double PqM2 = 2523.0 / 4096.0 * 128.0;
    private const double PqC1 = 3424.0 / 4096.0;
    private const double PqC2 = 2413.0 / 4096.0 * 32.0;
    private const double PqC3 = 2392.0 / 4096.0 * 32.0;

    /// <summary>The highest luminance that PQ can express in candelas per square metre.</summary>
    internal const double PqPeak = 10000.0;

    // BT.2100 HLG constants.
    private const double HlgA = 0.17883277;
    private const double HlgB = 0.28466892;
    private const double HlgC = 0.55991073;

    /// <summary>The sRGB transfer function, linear light to encoded signal; the input is clipped to 0 to 1.</summary>
    /// <param name="linear">The linear value.</param>
    /// <returns>The encoded value from 0 to 1.</returns>
    internal static double SrgbEncode(double linear)
    {
        if (linear <= 0.0)
        {
            return 0.0;
        }

        if (linear >= 1.0)
        {
            return 1.0;
        }

        return linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1.0 / 2.4)) - 0.055;
    }

    /// <summary>The inverse of <see cref="SrgbEncode"/>, encoded signal to linear light.</summary>
    /// <param name="encoded">The encoded value from 0 to 1.</param>
    /// <returns>The linear value.</returns>
    internal static double SrgbDecode(double encoded)
    {
        return encoded <= 0.04045 ? encoded / 12.92 : Math.Pow((encoded + 0.055) / 1.055, 2.4);
    }

    /// <summary>The PQ electro-optical transfer function: an encoded signal from 0 to 1 to luminance in cd/m².</summary>
    /// <param name="encoded">The encoded signal.</param>
    /// <returns>The luminance from 0 to <see cref="PqPeak"/>.</returns>
    internal static double PqDecode(double encoded)
    {
        double e = Math.Clamp(encoded, 0.0, 1.0);
        double power = Math.Pow(e, 1.0 / PqM2);
        double numerator = Math.Max(power - PqC1, 0.0);
        double denominator = PqC2 - (PqC3 * power);
        return denominator <= 0.0 ? PqPeak : PqPeak * Math.Pow(numerator / denominator, 1.0 / PqM1);
    }

    /// <summary>The inverse of <see cref="PqDecode"/>: luminance in cd/m² to the encoded signal from 0 to 1.</summary>
    /// <param name="luminance">The luminance; clipped to 0 to <see cref="PqPeak"/>.</param>
    /// <returns>The encoded signal.</returns>
    internal static double PqEncode(double luminance)
    {
        double y = Math.Clamp(luminance / PqPeak, 0.0, 1.0);
        double power = Math.Pow(y, PqM1);
        return Math.Pow((PqC1 + (PqC2 * power)) / (1.0 + (PqC3 * power)), PqM2);
    }

    /// <summary>The inverse of the HLG opto-electronic transfer function: an encoded signal from 0 to 1 to scene light from 0 to 1.</summary>
    /// <param name="encoded">The encoded signal.</param>
    /// <returns>The scene linear value.</returns>
    internal static double HlgDecode(double encoded)
    {
        double e = Math.Clamp(encoded, 0.0, 1.0);
        return e <= 0.5 ? e * e / 3.0 : (Math.Exp((e - HlgC) / HlgA) + HlgB) / 12.0;
    }

    /// <summary>Gets the chromaticities of a colour primaries code of ITU-T H.273 (the second field of cICP).</summary>
    /// <param name="code">The code.</param>
    /// <param name="chromaticities">The primaries and the white point.</param>
    /// <returns><see langword="true"/> for 1 (BT.709 and sRGB), 5 (BT.470 B/G), 6 (SMPTE 170M), 9 (BT.2020) and 12 (Display P3).</returns>
    internal static bool TryGetPrimaries(byte code, out PngChromaticities chromaticities)
    {
        const double WhiteX = 0.3127;
        const double WhiteY = 0.3290;
        switch (code)
        {
            case 1:
                chromaticities = new PngChromaticities(0.640, 0.330, 0.300, 0.600, 0.150, 0.060, WhiteX, WhiteY);
                return true;
            case 5:
                chromaticities = new PngChromaticities(0.640, 0.330, 0.290, 0.600, 0.150, 0.060, WhiteX, WhiteY);
                return true;
            case 6:
                chromaticities = new PngChromaticities(0.630, 0.340, 0.310, 0.595, 0.155, 0.070, WhiteX, WhiteY);
                return true;
            case 9:
                chromaticities = new PngChromaticities(0.708, 0.292, 0.170, 0.797, 0.131, 0.046, WhiteX, WhiteY);
                return true;
            case 12:
                chromaticities = new PngChromaticities(0.680, 0.320, 0.265, 0.690, 0.150, 0.060, WhiteX, WhiteY);
                return true;
            default:
                chromaticities = default;
                return false;
        }
    }

    /// <summary>Builds the matrix that turns linear light in one set of primaries into linear light in sRGB (BT.709) primaries; both white points are D65.</summary>
    /// <param name="source">The primaries of the source.</param>
    /// <returns>A 3 × 3 matrix in row-major order.</returns>
    internal static double[] ToSrgbPrimaries(PngChromaticities source)
    {
        TryGetPrimaries(1, out PngChromaticities srgb);
        return Multiply(Invert(RgbToXyz(srgb)), RgbToXyz(source));
    }

    /// <summary>Tells whether a matrix is the identity within rounding error.</summary>
    /// <param name="matrix">A 3 × 3 matrix in row-major order.</param>
    /// <returns><see langword="true"/> when every entry is within 1e-6 of the identity.</returns>
    internal static bool IsIdentity(ReadOnlySpan<double> matrix)
    {
        for (int index = 0; index < 9; index++)
        {
            double expected = index % 4 == 0 ? 1.0 : 0.0;
            if (Math.Abs(matrix[index] - expected) > 1e-6)
            {
                return false;
            }
        }

        return true;
    }

    private static double[] RgbToXyz(PngChromaticities c)
    {
        double[] primaries =
        [
            c.RedX / c.RedY, c.GreenX / c.GreenY, c.BlueX / c.BlueY,
            1.0, 1.0, 1.0,
            (1.0 - c.RedX - c.RedY) / c.RedY, (1.0 - c.GreenX - c.GreenY) / c.GreenY, (1.0 - c.BlueX - c.BlueY) / c.BlueY,
        ];
        double whiteX = c.WhiteX / c.WhiteY;
        double whiteZ = (1.0 - c.WhiteX - c.WhiteY) / c.WhiteY;
        double[] inverse = Invert(primaries);
        double sr = (inverse[0] * whiteX) + inverse[1] + (inverse[2] * whiteZ);
        double sg = (inverse[3] * whiteX) + inverse[4] + (inverse[5] * whiteZ);
        double sb = (inverse[6] * whiteX) + inverse[7] + (inverse[8] * whiteZ);
        return
        [
            primaries[0] * sr, primaries[1] * sg, primaries[2] * sb,
            primaries[3] * sr, primaries[4] * sg, primaries[5] * sb,
            primaries[6] * sr, primaries[7] * sg, primaries[8] * sb,
        ];
    }

    private static double[] Invert(double[] m)
    {
        double a = (m[4] * m[8]) - (m[5] * m[7]);
        double b = (m[5] * m[6]) - (m[3] * m[8]);
        double c = (m[3] * m[7]) - (m[4] * m[6]);
        double determinant = (m[0] * a) + (m[1] * b) + (m[2] * c);
        double scale = 1.0 / determinant;
        return
        [
            a * scale, ((m[2] * m[7]) - (m[1] * m[8])) * scale, ((m[1] * m[5]) - (m[2] * m[4])) * scale,
            b * scale, ((m[0] * m[8]) - (m[2] * m[6])) * scale, ((m[2] * m[3]) - (m[0] * m[5])) * scale,
            c * scale, ((m[1] * m[6]) - (m[0] * m[7])) * scale, ((m[0] * m[4]) - (m[1] * m[3])) * scale,
        ];
    }

    private static double[] Multiply(double[] left, double[] right)
    {
        double[] product = new double[9];
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                product[(row * 3) + column] =
                    (left[row * 3] * right[column]) + (left[(row * 3) + 1] * right[3 + column]) + (left[(row * 3) + 2] * right[6 + column]);
            }
        }

        return product;
    }
}

/// <summary>The chromaticities of a set of RGB primaries and its white point (CIE 1931 x and y).</summary>
/// <param name="RedX">The x of the red primary.</param>
/// <param name="RedY">The y of the red primary.</param>
/// <param name="GreenX">The x of the green primary.</param>
/// <param name="GreenY">The y of the green primary.</param>
/// <param name="BlueX">The x of the blue primary.</param>
/// <param name="BlueY">The y of the blue primary.</param>
/// <param name="WhiteX">The x of the white point.</param>
/// <param name="WhiteY">The y of the white point.</param>
internal readonly record struct PngChromaticities(
    double RedX,
    double RedY,
    double GreenX,
    double GreenY,
    double BlueX,
    double BlueY,
    double WhiteX,
    double WhiteY);

/// <summary>
/// Applies a gAMA chunk (spec 14 section 6.4.3, FR-IMG-219): with g = value ÷ 100,000, linear = s^(1/g) for each normalized sample s and
/// the output is the sRGB transfer of the linear value. The curve is tabulated once for all 65,536 sample values.
/// </summary>
internal sealed class PngGammaTransform : PngColorTransform
{
    private readonly ushort[] _table = new ushort[65536];

    /// <summary>Initializes the transform.</summary>
    /// <param name="gamma">The gAMA value: the file gamma times 100,000. Positive.</param>
    internal PngGammaTransform(uint gamma)
    {
        double exponent = 100_000.0 / gamma;
        for (int sample = 0; sample < _table.Length; sample++)
        {
            double linear = Math.Pow(sample / 65535.0, exponent);
            _table[sample] = ToSample(PngTransfer.SrgbEncode(linear));
        }
    }

    /// <inheritdoc />
    internal override void Apply(Span<ushort> wide)
    {
        ushort[] table = _table;
        for (int index = 0; index < wide.Length; index += 4)
        {
            wide[index] = table[wide[index]];
            wide[index + 1] = table[wide[index + 1]];
            wide[index + 2] = table[wide[index + 2]];
        }
    }

    internal static ushort ToSample(double value)
    {
        return (ushort)Math.Clamp((int)((value * 65535.0) + 0.5), 0, 65535);
    }
}

/// <summary>
/// The colour change of a cICP chunk for SDR content (FR-IMG-220): the samples are decoded with the sRGB curve (or taken as linear for
/// transfer 8), moved from the primaries of the file to the sRGB primaries with a matrix, and encoded with the sRGB curve again.
/// </summary>
internal sealed class PngSdrTransform : PngColorTransform
{
    private readonly float[] _decode = new float[65536];
    private readonly double[] _matrix;
    private readonly bool _gray;

    /// <summary>Initializes the transform.</summary>
    /// <param name="linearTransfer"><see langword="true"/> when the samples are linear light (transfer 8); otherwise they follow the sRGB or BT.709 curve.</param>
    /// <param name="matrix">The 3 × 3 matrix from the primaries of the file to the sRGB primaries, row-major.</param>
    /// <param name="gray">Whether the image has no colour: the first sample then stands for all three.</param>
    internal PngSdrTransform(bool linearTransfer, double[] matrix, bool gray)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        _matrix = matrix;
        _gray = gray;
        for (int sample = 0; sample < _decode.Length; sample++)
        {
            double encoded = sample / 65535.0;
            _decode[sample] = (float)(linearTransfer ? encoded : PngTransfer.SrgbDecode(encoded));
        }
    }

    /// <inheritdoc />
    internal override void Apply(Span<ushort> wide)
    {
        float[] decode = _decode;
        double[] m = _matrix;
        for (int index = 0; index < wide.Length; index += 4)
        {
            double red = decode[wide[index]];
            double green = _gray ? red : decode[wide[index + 1]];
            double blue = _gray ? red : decode[wide[index + 2]];
            double outRed = PngTransfer.SrgbEncode((m[0] * red) + (m[1] * green) + (m[2] * blue));
            if (_gray)
            {
                ushort gray = PngGammaTransform.ToSample(outRed);
                wide[index] = gray;
                wide[index + 1] = gray;
                wide[index + 2] = gray;
                continue;
            }

            wide[index] = PngGammaTransform.ToSample(outRed);
            wide[index + 1] = PngGammaTransform.ToSample(PngTransfer.SrgbEncode((m[3] * red) + (m[4] * green) + (m[5] * blue)));
            wide[index + 2] = PngGammaTransform.ToSample(PngTransfer.SrgbEncode((m[6] * red) + (m[7] * green) + (m[8] * blue)));
        }
    }
}

/// <summary>
/// The colour change of a cICP chunk with a PQ or HLG transfer (FR-IMG-220, TR-IMG-002): the samples are decoded to display light in
/// cd/m², moved to the sRGB primaries, mapped from the range of the source to the 100 cd/m² of an SDR display and encoded with the sRGB
/// curve.
/// </summary>
/// <remarks>
/// <para>
/// <b>BT.2390 EETF.</b> The mapping is applied to the luminance Y of the pixel (BT.709 weights, after the primaries are converted) and the
/// three colour values are scaled by the ratio of the new to the old luminance, so hue is kept. For a luminance Y: e = PQ⁻¹(Y);
/// e₁ = (e − PQ⁻¹(Lb)) ÷ (PQ⁻¹(Lw) − PQ⁻¹(Lb)) limited to 0 to 1, where Lb and Lw are the black and peak luminance of the source; the
/// knee is KS = 1.5 × maxT − 0.5, with maxT the peak of the target (100 cd/m²) in the same normalization; below the knee e₂ = e₁, above
/// it the Hermite spline of BT.2390 section 5.4 takes e₁ to maxT at the peak; the mapped luminance is PQ(e₂ × (PQ⁻¹(Lw) − PQ⁻¹(Lb)) +
/// PQ⁻¹(Lb)). A source whose peak is not above 100 cd/m² is not compressed.
/// </para>
/// <para>
/// <b>Source range.</b> Lw is the mastering display peak of mDCV (the content peak MaxCLL of cLLI when that is lower), 10,000 cd/m² for PQ
/// and 1,000 cd/m² for HLG without either; Lb is the mastering black level of mDCV, else 0. HLG scene light is turned into display light
/// with the BT.2100 system gamma of 1.2 at a 1,000 cd/m² display. With <see cref="HdrToneMapping.Clip"/> the light is divided by 100 cd/m²
/// and clipped, without a roll-off.
/// </para>
/// </remarks>
internal sealed class PngHdrTransform : PngColorTransform
{
    private const double SdrPeak = 100.0;
    private const double HlgDisplayPeak = 1000.0;
    private const double HlgSystemGamma = 1.2;
    private const double Bt2020Red = 0.2627;
    private const double Bt2020Green = 0.6780;
    private const double Bt2020Blue = 0.0593;
    private const double Bt709Red = 0.2126;
    private const double Bt709Green = 0.7152;
    private const double Bt709Blue = 0.0722;

    private readonly float[] _decode = new float[65536];
    private readonly double[] _matrix;
    private readonly bool _hlg;
    private readonly bool _clip;
    private readonly bool _gray;
    private readonly double _minimum;
    private readonly double _range;
    private readonly double _kneeStart;
    private readonly double _targetPeak;

    /// <summary>Initializes the transform.</summary>
    /// <param name="hlg"><see langword="true"/> for hybrid log-gamma, <see langword="false"/> for the perceptual quantizer.</param>
    /// <param name="matrix">The 3 × 3 matrix from the primaries of the file to the sRGB primaries, row-major.</param>
    /// <param name="sourceBlack">The black level of the source in cd/m².</param>
    /// <param name="sourcePeak">The peak of the source in cd/m²; above <paramref name="sourceBlack"/>.</param>
    /// <param name="clip">Whether to clip instead of applying the EETF.</param>
    /// <param name="gray">Whether the image has no colour: the first sample then stands for all three.</param>
    internal PngHdrTransform(bool hlg, double[] matrix, double sourceBlack, double sourcePeak, bool clip, bool gray)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        _matrix = matrix;
        _hlg = hlg;
        _clip = clip;
        _gray = gray;
        _minimum = PngTransfer.PqEncode(sourceBlack);
        double maximum = PngTransfer.PqEncode(sourcePeak);
        _range = Math.Max(maximum - _minimum, 1e-9);
        _targetPeak = (PngTransfer.PqEncode(SdrPeak) - _minimum) / _range;
        _kneeStart = (1.5 * _targetPeak) - 0.5;
        for (int sample = 0; sample < _decode.Length; sample++)
        {
            double encoded = sample / 65535.0;
            _decode[sample] = (float)(hlg ? PngTransfer.HlgDecode(encoded) : PngTransfer.PqDecode(encoded));
        }
    }

    /// <summary>Maps one luminance from the range of the source to the range of an SDR display (the BT.2390 EETF).</summary>
    /// <param name="luminance">The luminance in cd/m².</param>
    /// <returns>The mapped luminance in cd/m², at most 100.</returns>
    internal double MapLuminance(double luminance)
    {
        if (luminance <= 0.0)
        {
            return 0.0;
        }

        if (_clip)
        {
            return Math.Min(luminance, SdrPeak);
        }

        double e1 = Math.Clamp((PngTransfer.PqEncode(luminance) - _minimum) / _range, 0.0, 1.0);
        double e2 = e1;
        if (e1 >= _kneeStart)
        {
            double t = (e1 - _kneeStart) / (1.0 - _kneeStart);
            double t2 = t * t;
            double t3 = t2 * t;
            e2 = (((2 * t3) - (3 * t2) + 1) * _kneeStart) + ((t3 - (2 * t2) + t) * (1.0 - _kneeStart)) + (((-2 * t3) + (3 * t2)) * _targetPeak);
        }

        return Math.Min(PngTransfer.PqDecode((e2 * _range) + _minimum), SdrPeak);
    }

    /// <inheritdoc />
    internal override void Apply(Span<ushort> wide)
    {
        for (int index = 0; index < wide.Length; index += 4)
        {
            double red = _decode[wide[index]];
            double green = _gray ? red : _decode[wide[index + 1]];
            double blue = _gray ? red : _decode[wide[index + 2]];
            if (_hlg)
            {
                // Scene light to display light: the system gamma depends on the luminance of the pixel (BT.2100, table 5).
                double scene = (Bt2020Red * red) + (Bt2020Green * green) + (Bt2020Blue * blue);
                double gain = HlgDisplayPeak * Math.Pow(Math.Max(scene, 0.0), HlgSystemGamma - 1.0);
                red *= gain;
                green *= gain;
                blue *= gain;
            }

            double[] m = _matrix;
            double r = (m[0] * red) + (m[1] * green) + (m[2] * blue);
            double g = _gray ? r : (m[3] * red) + (m[4] * green) + (m[5] * blue);
            double b = _gray ? r : (m[6] * red) + (m[7] * green) + (m[8] * blue);
            double luminance = (Bt709Red * r) + (Bt709Green * g) + (Bt709Blue * b);
            double scale = 1.0;
            if (!_clip)
            {
                scale = luminance > 1e-9 ? MapLuminance(luminance) / luminance : 0.0;
            }

            scale /= SdrPeak;
            ushort outRed = PngGammaTransform.ToSample(PngTransfer.SrgbEncode(r * scale));
            if (_gray)
            {
                wide[index] = outRed;
                wide[index + 1] = outRed;
                wide[index + 2] = outRed;
                continue;
            }

            wide[index] = outRed;
            wide[index + 1] = PngGammaTransform.ToSample(PngTransfer.SrgbEncode(g * scale));
            wide[index + 2] = PngGammaTransform.ToSample(PngTransfer.SrgbEncode(b * scale));
        }
    }
}
