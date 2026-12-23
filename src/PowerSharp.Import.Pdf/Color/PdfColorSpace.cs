// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>An opaque color in 8-bit sRGB, the only colors that leave the interpreter (spec 31 section 6.3).</summary>
/// <param name="R">Red.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
internal readonly record struct PdfRgb(byte R, byte G, byte B)
{
    private const double Max = 255;

    /// <summary>Gets black.</summary>
    public static PdfRgb Black => default;

    /// <summary>Makes a color from components in [0, 1]; values outside are clipped, and halves round up.</summary>
    /// <param name="red">Red.</param>
    /// <param name="green">Green.</param>
    /// <param name="blue">Blue.</param>
    /// <returns>The color.</returns>
    public static PdfRgb From(double red, double green, double blue)
    {
        return new PdfRgb(ToByte(red), ToByte(green), ToByte(blue));
    }

    private static byte ToByte(double value)
    {
        // The comparison is false for a value that is not a number, which becomes 0.
        return value > 0 ? (byte)Math.Floor((Math.Min(value, 1) * Max) + 0.5) : (byte)0;
    }
}

/// <summary>The families of color spaces (ISO 32000-2 section 8.6).</summary>
internal enum PdfColorSpaceKind : byte
{
    /// <summary>DeviceGray.</summary>
    DeviceGray = 0,

    /// <summary>DeviceRGB.</summary>
    DeviceRgb,

    /// <summary>DeviceCMYK.</summary>
    DeviceCmyk,

    /// <summary>CalGray.</summary>
    CalGray,

    /// <summary>CalRGB.</summary>
    CalRgb,

    /// <summary>Lab.</summary>
    Lab,

    /// <summary>ICCBased.</summary>
    IccBased,

    /// <summary>Indexed.</summary>
    Indexed,

    /// <summary>Separation and DeviceN, NChannel included.</summary>
    Tint,

    /// <summary>Pattern.</summary>
    Pattern,
}

/// <summary>A color space: how many components a color has, their ranges, and its color in sRGB. Except for the caches of tint transforms it does not change.</summary>
internal abstract class PdfColorSpace
{
    /// <summary>The most components of a color (annex C, DeviceN).</summary>
    public const int MaxComponents = 32;

    /// <summary>Gets the family.</summary>
    public abstract PdfColorSpaceKind Kind { get; }

    /// <summary>Gets the number of components.</summary>
    public abstract int Components { get; }

    /// <summary>Gets a value that tells whether painting in this space leaves no mark: all of its colorants are <c>None</c>.</summary>
    public virtual bool PaintsNothing => false;

    /// <summary>Converts a color.</summary>
    /// <param name="components">The components, which are inside of their ranges.</param>
    /// <returns>The color in sRGB.</returns>
    public abstract PdfRgb ToRgb(ReadOnlySpan<double> components);

    /// <summary>Gets the range of a component.</summary>
    /// <param name="component">The index of the component.</param>
    /// <returns>The lowest and the highest value.</returns>
    public virtual (double Low, double High) RangeOf(int component)
    {
        return (0, 1);
    }

    /// <summary>Gets the color that selecting the space sets (section 8.6.8): the value nearest to zero for each component.</summary>
    /// <returns>The components.</returns>
    public virtual double[] CreateInitial()
    {
        double[] initial = new double[Components];
        Clamp(initial);
        return initial;
    }

    /// <summary>Moves components into their ranges.</summary>
    /// <param name="components">The components.</param>
    public void Clamp(Span<double> components)
    {
        for (int i = 0; i < components.Length; i++)
        {
            (double low, double high) = RangeOf(i);
            components[i] = components[i] >= low ? Math.Min(components[i], high) : low;
        }
    }
}
