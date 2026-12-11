// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>The ECMA-376 angle simple type that <see cref="OoxmlValues.ParseAngle"/> enforces (spec 04 section 5.3).</summary>
public enum AngleType
{
    /// <summary><c>ST_Angle</c>: any <see cref="int"/> count of 1/60,000 degree.</summary>
    Angle = 0,

    /// <summary><c>ST_FixedAngle</c>: -5,400,000 to 5,400,000 units, both exclusive.</summary>
    FixedAngle = 1,

    /// <summary><c>ST_PositiveFixedAngle</c>: 0 (inclusive) to 21,600,000 (exclusive) units; values outside are normalized modulo 21,600,000.</summary>
    PositiveFixedAngle = 2,

    /// <summary><c>ST_FOVAngle</c>: 0 to 10,800,000 units, both inclusive.</summary>
    FovAngle = 3,
}
