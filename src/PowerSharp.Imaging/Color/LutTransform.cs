// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Imaging;

/// <summary>
/// Converts the colours of a profile with lookup tables to sRGB (spec 14 section 6.12 step 5, FR-IMG-615): the A2B table of the intent gives the colour in the connection space, PCSXYZ
/// or PCSLAB, and from there it goes the way of <see cref="MatrixTrcTransform"/>. Immutable and thread-safe.
/// </summary>
/// <remarks>
/// Components in [0, 1] stand for the whole range of a channel. For CIELAB data they are the encoding of ICC.1:2022 table 12: L* is 100 times the first, a* and b* are 255 times the
/// others minus 128; for XYZ data 1 stands for 1 + 32,767 ÷ 32,768. A gray profile gives its luminance as a neutral colour.
/// </remarks>
internal sealed class LutTransform
{
    // The older 16-bit encoding of CIELAB has 100 and 127 at 0xFF00.
    private const float LegacyLab = 65280f / 65535f;
    private const float XyzRange = 65535f / 32768f;

    private readonly IccLut _table;
    private readonly bool _labInput;
    private readonly bool _labConnection;
    private readonly bool _gray;
    private readonly float[] _matrix = new float[9];

    private LutTransform(IccLut table, IccProfile profile, IccXyz? mediaWhite)
    {
        _table = table;
        _labInput = profile.ColorSpace == IccColorSpace.Lab;
        _labConnection = profile.ConnectionSpace == IccColorSpace.Lab;
        _gray = profile.ComponentCount == 1;

        // PCSXYZ to linear sRGB; the media white over D50 makes the colours ICC-absolute (section 6.3.2.2).
        IccXyz d50 = MatrixTrcTransform.D50;
        IccXyz white = mediaWhite ?? d50;
        double[] matrix = Bradford.Invert(MatrixTrcTransform.SrgbToConnectionSpace());
        for (int row = 0; row < 3; row++)
        {
            _matrix[row * 3] = (float)(matrix[row * 3] * (white.X / d50.X));
            _matrix[(row * 3) + 1] = (float)(matrix[(row * 3) + 1] * (white.Y / d50.Y));
            _matrix[(row * 3) + 2] = (float)(matrix[(row * 3) + 2] * (white.Z / d50.Z));
        }
    }

    /// <summary>Gets the number of input components, at most <see cref="IccLut.MaxChannels"/>.</summary>
    internal int ComponentCount => _table.InputCount;

    /// <summary>Returns the transform of a profile for an intent.</summary>
    /// <param name="profile">The profile.</param>
    /// <param name="intent">The intent; without a table of its own the perceptual table stands for it, and without that any other (ICC.1:2022 section 8.10).</param>
    /// <param name="mediaWhite">The media white for ICC-absolute colours, or <see langword="null"/>.</param>
    /// <returns>The transform, or <see langword="null"/> when the profile has no usable table to its connection space.</returns>
    internal static LutTransform? TryCreate(IccProfile profile, IccRenderingIntent intent, IccXyz? mediaWhite = null)
    {
        if (!profile.HasDeviceToPcs || profile.ConnectionSpace is not (IccColorSpace.Xyz or IccColorSpace.Lab))
        {
            return null;
        }

        int own = intent switch
        {
            IccRenderingIntent.MediaRelativeColorimetric or IccRenderingIntent.IccAbsoluteColorimetric => 1,
            IccRenderingIntent.Saturation => 2,
            _ => 0,
        };
        foreach (int index in (ReadOnlySpan<int>)[own, 0, 1, 2])
        {
            ReadOnlyMemory<byte> tag = profile.DeviceToConnection[index];
            if (!tag.IsEmpty
                && IccLut.TryRead(tag, profile.ColorSpace == IccColorSpace.Xyz) is { } table
                && table.InputCount == profile.ComponentCount
                && table.OutputCount == 3)
            {
                return new LutTransform(table, profile, mediaWhite);
            }
        }

        return null;
    }

    /// <summary>Converts components in [0, 1] to linear sRGB components, which may lie outside [0, 1].</summary>
    /// <param name="values">The components; the call uses the span, which has <see cref="IccLut.MaxChannels"/> values or more, for its own.</param>
    /// <returns>The colour.</returns>
    internal (float R, float G, float B) ToLinear(Span<float> values)
    {
        if (_labInput && _table.IsLut16)
        {
            for (int i = 0; i < 3; i++)
            {
                values[i] *= LegacyLab;
            }
        }

        _table.Evaluate(values);
        (float x, float y, float z) = (values[0], values[1], values[2]);
        if (_labConnection)
        {
            float scale = _table.IsLut16 ? 1f / LegacyLab : 1f;
            float lightness = (float)(x * scale) * 100f;
            float f = (lightness + 16f) / 116f;
            float a = ((float)((float)(y * scale) * 255f) - 128f) / 500f;
            float b = ((float)((float)(z * scale) * 255f) - 128f) / 200f;
            IccXyz white = MatrixTrcTransform.D50;
            x = Cube(f + a) * (float)white.X;
            y = Cube(f);
            z = Cube(f - b) * (float)white.Z;
        }
        else
        {
            x *= XyzRange;
            y *= XyzRange;
            z *= XyzRange;
        }

        if (_gray)
        {
            return (y, y, y);
        }

        float[] m = _matrix;
        return (
            (float)((float)(m[0] * x) + (float)(m[1] * y)) + (float)(m[2] * z),
            (float)((float)(m[3] * x) + (float)(m[4] * y)) + (float)(m[5] * z),
            (float)((float)(m[6] * x) + (float)(m[7] * y)) + (float)(m[8] * z));
    }

    /// <summary>Converts one colour of components in [0, 1] to sRGB components in [0, 1].</summary>
    /// <param name="components">The components.</param>
    /// <returns>The colour.</returns>
    internal (float R, float G, float B) Convert(ReadOnlySpan<float> components)
    {
        Span<float> values = stackalloc float[IccLut.MaxChannels];
        values.Clear();
        components.CopyTo(values);
        (float r, float g, float b) = ToLinear(values);
        return (Encode(r), Encode(g), Encode(b));
    }

    private static float Encode(float linear)
    {
        return (float)SrgbTransfer.Encode(linear > 0 ? Math.Min(linear, 1f) : 0);
    }

    // The inverse of the CIE function f(t), with its line below 6/29.
    private static float Cube(float f)
    {
        return f > 6f / 29f ? (float)(f * f) * f : ((116f * f) - 16f) * (27f / 24389f);
    }
}
