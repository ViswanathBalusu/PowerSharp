// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>The ECMA-376 percentage simple type that <see cref="OoxmlValues.ParsePercentage"/> enforces (spec 04 section 5.3).</summary>
public enum PercentageType
{
    /// <summary><c>ST_Percentage</c>: any <see cref="int"/> count of 1/100,000.</summary>
    Percentage = 0,

    /// <summary><c>ST_PositivePercentage</c>: 0 to <see cref="int.MaxValue"/> units.</summary>
    PositivePercentage = 1,

    /// <summary><c>ST_FixedPercentage</c>: -100,000 to 100,000 units (-100% to 100%).</summary>
    FixedPercentage = 2,

    /// <summary><c>ST_PositiveFixedPercentage</c>: 0 to 100,000 units (0% to 100%).</summary>
    PositiveFixedPercentage = 3,
}
