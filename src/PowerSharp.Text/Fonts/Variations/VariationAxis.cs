// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// One variation axis of a variable font, from its <c>fvar</c> table (OpenType 1.9.1, "fvar"; chapter 12 FR-LYT-330): its tag, the
/// range and default of its user values and its display name.
/// </summary>
/// <remarks>
/// Values are in the user space of the axis (for <c>wght</c> 100 to 900 with a default of 400, for <c>wdth</c> a percentage, for
/// <c>slnt</c> degrees). <see cref="VariationCoordinates"/> holds the same locations after normalization. The axis is immutable.
/// </remarks>
public sealed class VariationAxis
{
    /// <summary>Initializes an axis.</summary>
    /// <param name="index">The index of the axis in the <c>fvar</c> table.</param>
    /// <param name="tag">The axis tag, such as <c>wght</c>.</param>
    /// <param name="minimum">The smallest user value.</param>
    /// <param name="defaultValue">The user value of the default instance, from <paramref name="minimum"/> to <paramref name="maximum"/>.</param>
    /// <param name="maximum">The largest user value.</param>
    /// <param name="name">The display name of the axis, never empty.</param>
    /// <param name="isHidden"><see langword="true"/> when the axis is not meant to be shown to a person (<c>fvar</c> flag <c>HIDDEN_AXIS</c>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative, or the minimum, default and maximum are not in order.</exception>
    public VariationAxis(int index, OpenTypeTag tag, double minimum, double defaultValue, double maximum, string name, bool isHidden)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (!(minimum <= defaultValue && defaultValue <= maximum))
        {
            throw new ArgumentOutOfRangeException(nameof(defaultValue), "The axis values must satisfy minimum <= default <= maximum.");
        }

        Index = index;
        Tag = tag;
        Minimum = minimum;
        Default = defaultValue;
        Maximum = maximum;
        Name = name;
        IsHidden = isHidden;
    }

    /// <summary>Gets the index of the axis in the <c>fvar</c> table, which is also the index of its coordinate in a <see cref="VariationCoordinates"/>.</summary>
    public int Index { get; }

    /// <summary>Gets the axis tag, such as <c>wght</c>, <c>wdth</c>, <c>ital</c>, <c>slnt</c> or <c>opsz</c>.</summary>
    public OpenTypeTag Tag { get; }

    /// <summary>Gets the smallest user value.</summary>
    public double Minimum { get; }

    /// <summary>Gets the user value of the default instance.</summary>
    public double Default { get; }

    /// <summary>Gets the largest user value.</summary>
    public double Maximum { get; }

    /// <summary>Gets the display name of the axis from the <c>name</c> table; the tag as text when the font has no such name.</summary>
    public string Name { get; }

    /// <summary>Gets a value indicating whether the axis is hidden (<c>fvar</c> axis flag 0x0001).</summary>
    public bool IsHidden { get; }

    /// <inheritdoc />
    public override string ToString()
    {
        return Tag.ToString();
    }
}
