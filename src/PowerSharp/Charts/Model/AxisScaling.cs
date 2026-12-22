// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>The scale of an axis (<c>c:scaling</c>). A bound that is <see langword="null"/> is automatic.</summary>
/// <param name="Orientation">The direction.</param>
/// <param name="Minimum">The smallest value, or <see langword="null"/>.</param>
/// <param name="Maximum">The largest value, or <see langword="null"/>.</param>
/// <param name="LogBase">The base of a logarithmic scale, from 2 to 1000, or <see langword="null"/> for a linear one.</param>
public sealed record AxisScaling(AxisOrientation Orientation = AxisOrientation.MinMax, double? Minimum = null, double? Maximum = null, double? LogBase = null)
{
    /// <summary>Gets a value indicating whether the base is one that the format allows.</summary>
    internal bool IsLogBaseValid => LogBase is null or (>= 2 and <= 1000);

    /// <summary>Gets a value indicating whether the bounds are finite and the minimum is below the maximum.</summary>
    internal bool AreBoundsValid => (Minimum is not { } minimum || double.IsFinite(minimum)) && (Maximum is not { } maximum || double.IsFinite(maximum)) && !(Minimum >= Maximum);

    internal static void Validate(AxisScaling value)
    {
        ArgumentNullException.ThrowIfNull(value);
        ModelProperty.ThrowIfUndefined(value.Orientation, nameof(value));
        if (!value.IsLogBaseValid)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value.LogBase, "The base of a logarithmic scale must be from 2 to 1000.");
        }

        if (!value.AreBoundsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The bounds must be finite, and the minimum must be below the maximum.");
        }
    }
}

/// <summary>The number format of an axis, a label or a trendline label (<c>c:numFmt</c>).</summary>
/// <param name="FormatCode">The number format.</param>
/// <param name="SourceLinked">Whether the format of the values applies instead.</param>
public readonly record struct AxisNumberFormat(string FormatCode, bool SourceLinked)
{
    internal static void Validate(AxisNumberFormat? value)
    {
        if (value is { FormatCode: null })
        {
            throw new ArgumentException("The format code must not be null.", nameof(value));
        }
    }
}
