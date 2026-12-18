// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Text.Fonts;

/// <summary>
/// The location of a variable-font instance in the design space of its face: one normalized coordinate per axis, in the order of the
/// <c>fvar</c> axes (OpenType 1.9.1, "Variation data"; chapter 12 FR-LYT-330, FR-LYT-331, FR-LYT-333).
/// </summary>
/// <remarks>
/// <para>
/// A coordinate is a signed <c>F2DOT14</c> value held as an integer: -16384 is -1.0 (the axis minimum), 0 is the axis default and 16384 is
/// +1.0 (the axis maximum); the values are the result of normalization and of the <c>avar</c> version 1 and 2 mappings
/// (<see cref="FontFace.NamedInstances"/>). A coordinate that is not given is 0. The default value of the type is the default instance
/// of every face, so a face without axes and a face at its defaults compare equal and need no cache entry of their own.
/// </para>
/// <para>
/// The value is canonical: trailing zero coordinates are dropped, so that two locations are equal exactly when every coordinate is
/// equal, whatever the number of axes of the faces they were made for. It is immutable and can be a key of the per-instance caches
/// (FR-LYT-333).
/// </para>
/// </remarks>
public readonly struct VariationCoordinates : IEquatable<VariationCoordinates>
{
    /// <summary>The normalized value +1.0 as an <c>F2DOT14</c> integer; -1.0 is its negative.</summary>
    public const int One = 16384;

    private readonly int[]? _values;

    private VariationCoordinates(int[]? values)
    {
        _values = values;
    }

    /// <summary>Gets the default instance: every coordinate is 0.</summary>
    public static VariationCoordinates Default => default;

    /// <summary>Gets a value indicating whether every coordinate is 0, which is the default instance of every face.</summary>
    public bool IsDefault => _values is null;

    /// <summary>Gets the number of coordinates up to the last one that is not 0; coordinates after it are 0.</summary>
    public int Length => _values?.Length ?? 0;

    /// <summary>Gets the normalized coordinates as <c>F2DOT14</c> integers, one per axis up to <see cref="Length"/>.</summary>
    public ReadOnlySpan<int> Normalized => _values;

    /// <summary>Gets the normalized coordinate of an axis as an <c>F2DOT14</c> integer.</summary>
    /// <param name="axisIndex">The index of the axis in the <c>fvar</c> table.</param>
    /// <returns>The coordinate from -16384 to 16384; 0 for an axis that has none.</returns>
    public int this[int axisIndex] => _values is { } values && (uint)axisIndex < (uint)values.Length ? values[axisIndex] : 0;

    /// <summary>Tells whether two locations are equal.</summary>
    /// <param name="left">The first location.</param>
    /// <param name="right">The second location.</param>
    /// <returns><see langword="true"/> when every coordinate is equal.</returns>
    public static bool operator ==(VariationCoordinates left, VariationCoordinates right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two locations differ.</summary>
    /// <param name="left">The first location.</param>
    /// <param name="right">The second location.</param>
    /// <returns><see langword="true"/> when a coordinate differs.</returns>
    public static bool operator !=(VariationCoordinates left, VariationCoordinates right)
    {
        return !left.Equals(right);
    }

    /// <summary>Makes a location from normalized coordinates.</summary>
    /// <param name="coordinates">The <c>F2DOT14</c> coordinates, one per axis in <c>fvar</c> order; a value outside -16384 to 16384 is limited to it.</param>
    /// <returns>The location; <see cref="Default"/> when every coordinate is 0.</returns>
    public static VariationCoordinates FromNormalized(ReadOnlySpan<int> coordinates)
    {
        int length = coordinates.Length;
        while (length > 0 && coordinates[length - 1] == 0)
        {
            length--;
        }

        if (length == 0)
        {
            return default;
        }

        int[] values = new int[length];
        for (int i = 0; i < length; i++)
        {
            values[i] = Math.Clamp(coordinates[i], -One, One);
        }

        return new VariationCoordinates(values);
    }

    /// <summary>Tells whether another location has the same coordinates.</summary>
    /// <param name="other">The other location.</param>
    /// <returns><see langword="true"/> when every coordinate is equal.</returns>
    public bool Equals(VariationCoordinates other)
    {
        return Normalized.SequenceEqual(other.Normalized);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is VariationCoordinates other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        // FNV-1a over the coordinates: the same on every platform and run.
        uint hash = 2166136261;
        foreach (int value in Normalized)
        {
            hash = unchecked((hash ^ (uint)value) * 16777619);
        }

        return unchecked((int)hash);
    }

    /// <summary>Formats the coordinates as decimal fractions, for example <c>[0.6, -0.25]</c>; <c>[]</c> for the default instance.</summary>
    /// <returns>The text, culture-invariant.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder("[");
        for (int i = 0; i < Length; i++)
        {
            if (i > 0)
            {
                builder.Append(", ");
            }

            builder.Append((this[i] / (double)One).ToString("0.######", CultureInfo.InvariantCulture));
        }

        return builder.Append(']').ToString();
    }
}
