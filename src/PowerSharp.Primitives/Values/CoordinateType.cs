// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>The ECMA-376 coordinate simple type that <see cref="OoxmlValues.ParseCoordinate"/> enforces (spec 04 section 5.3).</summary>
public enum CoordinateType
{
    /// <summary><c>ST_Coordinate</c>: an integer EMU value from -27,273,042,329,600 to 27,273,042,316,900 or a universal measure.</summary>
    Coordinate = 0,

    /// <summary><c>ST_CoordinateUnqualified</c>: an integer EMU value in the range of <see cref="Coordinate"/>; no universal measure.</summary>
    CoordinateUnqualified = 1,

    /// <summary><c>ST_Coordinate32</c>: an integer EMU value in the range of <see cref="int"/> or a universal measure.</summary>
    Coordinate32 = 2,

    /// <summary><c>ST_Coordinate32Unqualified</c>: an integer EMU value in the range of <see cref="int"/>; no universal measure.</summary>
    Coordinate32Unqualified = 3,

    /// <summary><c>ST_PositiveCoordinate</c>: an integer EMU value from 0 to 27,273,042,316,900; no universal measure.</summary>
    PositiveCoordinate = 4,

    /// <summary><c>ST_PositiveCoordinate32</c>: an integer EMU value from 0 to <see cref="int.MaxValue"/>; no universal measure.</summary>
    PositiveCoordinate32 = 5,

    /// <summary><c>ST_LineWidth</c>: an integer EMU value from 0 to 20,116,800; no universal measure.</summary>
    LineWidth = 6,
}
