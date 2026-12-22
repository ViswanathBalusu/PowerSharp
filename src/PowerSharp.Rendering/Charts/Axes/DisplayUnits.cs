// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The divisors of the display units of a value axis (FR-CHR-040). They change the labels only, never the scale.</summary>
internal static class DisplayUnitDivisors
{
    /// <summary>Gets the divisor of a built-in unit.</summary>
    internal static double Of(BuiltInDisplayUnit unit)
    {
        return unit switch
        {
            BuiltInDisplayUnit.Hundreds => 1e2,
            BuiltInDisplayUnit.Thousands => 1e3,
            BuiltInDisplayUnit.TenThousands => 1e4,
            BuiltInDisplayUnit.HundredThousands => 1e5,
            BuiltInDisplayUnit.Millions => 1e6,
            BuiltInDisplayUnit.TenMillions => 1e7,
            BuiltInDisplayUnit.HundredMillions => 1e8,
            BuiltInDisplayUnit.Billions => 1e9,
            BuiltInDisplayUnit.Trillions => 1e12,
            BuiltInDisplayUnit.Percentage => 1e-2,
            _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, "The display unit is not known."),
        };
    }

    /// <summary>Gets the divisor of an axis: the built-in unit, else the divisor of its own when it is usable, else 1.</summary>
    internal static double Of(BuiltInDisplayUnit? builtIn, double? custom)
    {
        return builtIn is { } unit ? Of(unit) : custom is > 0 and < double.PositiveInfinity ? custom.Value : 1;
    }

    /// <summary>Gets the value that the label of a tick shows.</summary>
    internal static double LabelValue(double tick, double divisor)
    {
        return NiceNumbers.Round15(tick / divisor);
    }
}
