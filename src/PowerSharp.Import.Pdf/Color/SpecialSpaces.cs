// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Color.Functions;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>Indexed (ISO 32000-2 section 8.6.6.3, spec 31 FR-IMP-143). The colors of the table are converted once.</summary>
internal sealed class IndexedSpace : PdfColorSpace
{
    /// <summary>The highest index that a table may have.</summary>
    public const int MaxIndex = 255;

    private readonly PdfRgb[] _palette;

    /// <summary>Initializes the space.</summary>
    /// <param name="baseSpace">The space of the colors of the table.</param>
    /// <param name="maxIndex">The highest index.</param>
    /// <param name="table">The table: one byte for each component; missing bytes are 0.</param>
    public IndexedSpace(PdfColorSpace baseSpace, int maxIndex, ReadOnlySpan<byte> table)
    {
        ArgumentNullException.ThrowIfNull(baseSpace);
        ArgumentOutOfRangeException.ThrowIfNegative(maxIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxIndex, MaxIndex);
        _palette = new PdfRgb[maxIndex + 1];
        int components = baseSpace.Components;
        Span<double> color = stackalloc double[MaxComponents];
        for (int i = 0; i < _palette.Length; i++)
        {
            for (int c = 0; c < components; c++)
            {
                int position = (i * components) + c;
                (double low, double high) = baseSpace.RangeOf(c);
                color[c] = low + ((high - low) * (position < table.Length ? table[position] : 0) / 255.0);
            }

            _palette[i] = baseSpace.ToRgb(color[..components]);
        }
    }

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.Indexed;

    /// <inheritdoc />
    public override int Components => 1;

    /// <summary>Gets the colors.</summary>
    public ReadOnlySpan<PdfRgb> Palette => _palette;

    /// <inheritdoc />
    public override (double Low, double High) RangeOf(int component)
    {
        return (0, _palette.Length - 1);
    }

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        return _palette[(int)Math.Clamp(Math.Floor(components[0] + 0.5), 0, _palette.Length - 1)];
    }
}

/// <summary>Which colorants a <see cref="TintSpace"/> has.</summary>
internal enum TintColorants : byte
{
    /// <summary>Colorants that are converted through the alternate space.</summary>
    Named = 0,

    /// <summary><c>All</c>: every colorant of the device.</summary>
    All,

    /// <summary><c>None</c> only.</summary>
    None,
}

/// <summary>
/// Separation and DeviceN (sections 8.6.6.4 and 8.6.6.5, spec 31 FR-IMP-144), converted through the tint transform and the alternate space. NChannel spaces are
/// converted like this too, which the standard allows.
/// </summary>
/// <param name="components">The number of colorants.</param>
/// <param name="colorants">What the colorants are.</param>
/// <param name="alternate">The alternate space.</param>
/// <param name="transform">The tint transform, or <see langword="null"/> when it is not usable: the highest tint is then a gray, as for <c>All</c>.</param>
internal sealed class TintSpace(int components, TintColorants colorants, PdfColorSpace alternate, FunctionCache? transform) : PdfColorSpace
{
    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.Tint;

    /// <inheritdoc />
    public override int Components => components;

    /// <inheritdoc />
    public override bool PaintsNothing => colorants == TintColorants.None;

    /// <inheritdoc />
    public override double[] CreateInitial()
    {
        double[] initial = new double[components];
        Array.Fill(initial, 1);
        return initial;
    }

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        if (colorants != TintColorants.Named || transform is null)
        {
            double tint = 0;
            foreach (double component in components)
            {
                tint = Math.Max(tint, component);
            }

            return PdfRgb.From(1 - tint, 1 - tint, 1 - tint);
        }

        Span<double> color = stackalloc double[MaxComponents];
        color = color[..alternate.Components];
        transform.Evaluate(components, color);
        alternate.Clamp(color);
        return alternate.ToRgb(color);
    }
}

/// <summary>Pattern (section 8.6.6.2, spec 31 FR-IMP-145). Its colors are patterns, which the color operators look up; an uncolored pattern has a color of its own.</summary>
/// <param name="underlying">The space of the color of uncolored patterns, or <see langword="null"/>.</param>
internal sealed class PatternSpace(PdfColorSpace? underlying = null) : PdfColorSpace
{
    /// <summary>Gets the space without an underlying one.</summary>
    public static PatternSpace Instance { get; } = new();

    /// <summary>Gets the space of the color of uncolored patterns, or <see langword="null"/>.</summary>
    public PdfColorSpace? Underlying => underlying;

    /// <inheritdoc />
    public override PdfColorSpaceKind Kind => PdfColorSpaceKind.Pattern;

    /// <inheritdoc />
    public override int Components => underlying?.Components ?? 0;

    /// <summary>Gets a value that tells that the initial color paints nothing: it is a pattern without marks.</summary>
    public override bool PaintsNothing => true;

    /// <inheritdoc />
    public override (double Low, double High) RangeOf(int component)
    {
        return underlying?.RangeOf(component) ?? (0, 1);
    }

    /// <inheritdoc />
    public override PdfRgb ToRgb(ReadOnlySpan<double> components)
    {
        return underlying is null ? PdfRgb.Black : underlying.ToRgb(components);
    }
}
