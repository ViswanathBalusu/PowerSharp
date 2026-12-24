// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Imaging;

/// <summary>
/// Converts the colours of an RGB matrix/TRC or gray TRC profile to sRGB through the D50 connection space (ICC.1:2022 annex F; spec 14
/// section 6.12, FR-IMG-612): linearize through the tone curve, multiply by one float 3 × 3 matrix in a fixed order without fused
/// multiply-add, and encode through a 4,096-entry sRGB table. Out-of-gamut values are clipped. Immutable and thread-safe.
/// </summary>
/// <remarks>
/// The matrix is the inverse of the sRGB matrix (IEC 61966-2-1 primaries and D65 white, the rational values of CSS Color 4) adapted to
/// the D50 of the profile connection space, times the colorants of the profile. A gray curve gives the luminance Y; with a CIELAB
/// connection space it gives L*/100. The linearization tables hold 256 entries for 8-bit and 4,096 for 16-bit input, which are
/// interpolated; a single colour goes through the curves themselves.
/// </remarks>
internal sealed class MatrixTrcTransform
{
    private static readonly double[] s_linearSrgbToXyz =
    [
        506752.0 / 1228815, 87881.0 / 245763, 12673.0 / 70218,
        87098.0 / 409605, 175762.0 / 245763, 12673.0 / 175545,
        7918.0 / 409605, 87881.0 / 737289, 1001167.0 / 1053270,
    ];

    private static readonly float[] s_encode = EncodeTable();

    private readonly IccCurve[] _curves;
    private readonly float[][] _linear8;
    private readonly float[][] _linear16;
    private readonly float[] _matrix = new float[9];
    private readonly bool _lab;

    private MatrixTrcTransform(IccCurve[] curves, bool lab)
    {
        _lab = lab;
        _curves = curves;
        _linear8 = new float[curves.Length][];
        _linear16 = new float[curves.Length][];
        for (int c = 0; c < curves.Length; c++)
        {
            _linear16[c] = curves[c].Tabulate();
            _linear8[c] = new float[256];
            for (int i = 0; i < 256; i++)
            {
                _linear8[c][i] = curves[c].Evaluate(i / 255f);
            }
        }
    }

    /// <summary>Gets the number of input components: 1 or 3.</summary>
    internal int ComponentCount => _linear8.Length;

    /// <summary>Gets the D50 white of the profile connection space (ICC.1:2022 section 7.2.16).</summary>
    internal static IccXyz D50 => new(0.9642, 1, 0.8249);

    /// <summary>Returns the matrix from linear sRGB to the D50 connection space; its columns are the colorants of an sRGB profile.</summary>
    internal static double[] SrgbToConnectionSpace()
    {
        // D65 by its chromaticity (0.3127, 0.3290).
        double[] adapt = Bradford.Adaptation(new IccXyz(0.3127 / 0.3290, 1, (1 - 0.3127 - 0.3290) / 0.3290), D50);
        return Bradford.Multiply(adapt, s_linearSrgbToXyz);
    }

    /// <summary>
    /// Returns the transform of a profile, or <see langword="null"/> when it is neither matrix/TRC nor gray TRC. A
    /// <paramref name="mediaWhite"/> makes the colorants ICC-absolute: XYZ times the media white over D50 (section 6.3.2.2).
    /// </summary>
    internal static MatrixTrcTransform? TryCreate(IccProfile profile, IccXyz? mediaWhite = null)
    {
        if (profile.IsGrayTrc)
        {
            return new MatrixTrcTransform([profile.GrayCurve!], profile.ConnectionSpace == IccColorSpace.Lab);
        }

        if (!profile.IsMatrixTrc)
        {
            return null;
        }

        var transform = new MatrixTrcTransform(profile.ColorCurves!, false);

        double[] toLinear = Bradford.Invert(SrgbToConnectionSpace());
        IccXyz[] columns = profile.Colorants!;
        double[] device =
        [
            columns[0].X, columns[1].X, columns[2].X,
            columns[0].Y, columns[1].Y, columns[2].Y,
            columns[0].Z, columns[1].Z, columns[2].Z,
        ];
        if (mediaWhite is { } white)
        {
            for (int i = 0; i < 3; i++)
            {
                device[i] *= white.X / D50.X;
                device[3 + i] *= white.Y / D50.Y;
                device[6 + i] *= white.Z / D50.Z;
            }
        }

        double[] matrix = Bradford.Multiply(toLinear, device);
        for (int i = 0; i < 9; i++)
        {
            transform._matrix[i] = (float)matrix[i];
        }

        return transform;
    }

    /// <summary>Converts one colour of components in [0, 1] to sRGB components in [0, 1].</summary>
    internal (float R, float G, float B) Convert(ReadOnlySpan<float> components)
    {
        float r = _curves[0].Evaluate(components[0]);
        (float red, float green, float blue) = ComponentCount == 1
            ? GrayLuminance(r)
            : Multiply(r, _curves[1].Evaluate(components[1]), _curves[2].Evaluate(components[2]));
        return ((float)SrgbTransfer.Encode(Clip(red)), (float)SrgbTransfer.Encode(Clip(green)), (float)SrgbTransfer.Encode(Clip(blue)));
    }

    /// <summary>Converts 8-bit pixels of <see cref="ComponentCount"/> components to 8-bit RGB triples.</summary>
    internal void Convert(ReadOnlySpan<byte> source, Span<byte> rgb, int pixelCount)
    {
        int components = ComponentCount;
        for (int i = 0; i < pixelCount; i++)
        {
            int at = i * components;
            (float r, float g, float b) = components == 1
                ? Gray(_linear8[0][source[at]])
                : Rgb(_linear8[0][source[at]], _linear8[1][source[at + 1]], _linear8[2][source[at + 2]]);
            rgb[i * 3] = (byte)((r * 255f) + 0.5f);
            rgb[(i * 3) + 1] = (byte)((g * 255f) + 0.5f);
            rgb[(i * 3) + 2] = (byte)((b * 255f) + 0.5f);
        }
    }

    /// <summary>Returns the linear value of an 8-bit component.</summary>
    internal float Linear(int channel, byte value)
    {
        return _linear8[channel][value];
    }

    /// <summary>Returns the linear value of a component in [0, 1], interpolated between the entries of the table.</summary>
    internal float Linear(int channel, float value)
    {
        float[] table = _linear16[channel];
        float position = Clip(value) * (IccCurve.TableSize - 1);
        int low = Math.Min((int)position, IccCurve.TableSize - 2);
        float step = (float)((float)(position - low) * (float)(table[low + 1] - table[low]));
        return table[low] + step;
    }

    /// <summary>Converts linear components to sRGB components in [0, 1].</summary>
    internal (float R, float G, float B) FromLinear(float r, float g, float b)
    {
        return ComponentCount == 1 ? Gray(r) : Rgb(r, g, b);
    }

    private static float Clip(float value)
    {
        return value > 0 ? Math.Min(value, 1f) : 0;
    }

    private (float R, float G, float B) Multiply(float r, float g, float b)
    {
        float[] m = _matrix;
        return (
            (float)((float)(m[0] * r) + (float)(m[1] * g)) + (float)(m[2] * b),
            (float)((float)(m[3] * r) + (float)(m[4] * g)) + (float)(m[5] * b),
            (float)((float)(m[6] * r) + (float)(m[7] * g)) + (float)(m[8] * b));
    }

    private (float R, float G, float B) Rgb(float r, float g, float b)
    {
        (r, g, b) = Multiply(r, g, b);
        return (Encode(r), Encode(g), Encode(b));
    }

    private (float R, float G, float B) Gray(float value)
    {
        float gray = Encode(GrayLuminance(value).R);
        return (gray, gray, gray);
    }

    private (float R, float G, float B) GrayLuminance(float value)
    {
        if (_lab)
        {
            // The CIE lightness function of CSS Color 4, with L* = 100 × value.
            float lightness = value * 100f;
            float f = (lightness + 16f) / 116f;
            value = lightness > 8f ? f * f * f : lightness / (24389f / 27f);
        }

        return (value, value, value);
    }

    /// <summary>Encodes a linear component, clipped to [0, 1], through the output table.</summary>
    internal static float Encode(float linear)
    {
        return s_encode[(int)((Clip(linear) * (IccCurve.TableSize - 1)) + 0.5f)];
    }

    private static float[] EncodeTable()
    {
        float[] table = new float[IccCurve.TableSize];
        for (int i = 0; i < table.Length; i++)
        {
            table[i] = (float)SrgbTransfer.Encode(i / (double)(IccCurve.TableSize - 1));
        }

        return table;
    }
}
