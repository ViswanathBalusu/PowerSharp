// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp;

/// <summary>
/// The conversion between the master units of the file and the <see cref="Length"/> of the model (spec 07 section 3.3,
/// FR-DOM-175): the guide positions <c>p15:guide@pos</c> and the legacy comment positions <c>p:cm/p:pos</c>.
/// </summary>
/// <remarks>
/// <para>
/// One master unit is 1/576 inch, which is 1,587.5 EMU ([MS-PPTX] 2.4.3.3); it is also one eighth of a point, the unit of legacy
/// comment positions ([MS-OI29500] 2.1.1136 and 2.1.1137), so the same conversion serves both and the eighth-point methods are
/// the master-unit methods under the name the comment positions use. EMU = round(units × 1587.5) and units = round(EMU / 1587.5),
/// each rounded half away from zero. An odd number of units is a half EMU, so the first conversion is exact only for even
/// numbers; the round trip through EMU and back is exact for every whole number of units. The arithmetic is exact (128-bit).
/// </para>
/// </remarks>
internal static class MasterUnits
{
    /// <summary>Converts master units to a length, rounded to the nearest EMU with ties away from zero.</summary>
    /// <param name="units">The number of master units.</param>
    /// <returns>The length.</returns>
    /// <exception cref="OverflowException">The length does not fit in 64 bits of EMU.</exception>
    internal static Length ToLength(long units)
    {
        return Length.FromMasterUnits(units);
    }

    /// <summary>Converts a length to whole master units, rounded to the nearest unit with ties away from zero.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The number of master units.</returns>
    internal static long FromLength(Length length)
    {
        return length.ToMasterUnits(RoundingMode.NearestAwayFromZero);
    }

    /// <summary>Converts eighth points, the unit of legacy comment positions, to a length. The same as <see cref="ToLength"/>.</summary>
    /// <param name="eighthPoints">The number of eighth points.</param>
    /// <returns>The length.</returns>
    /// <exception cref="OverflowException">The length does not fit in 64 bits of EMU.</exception>
    internal static Length FromEighthPoints(long eighthPoints)
    {
        return ToLength(eighthPoints);
    }

    /// <summary>Converts a length to whole eighth points, rounded to the nearest with ties away from zero. The same as <see cref="FromLength"/>.</summary>
    /// <param name="length">The length.</param>
    /// <returns>The number of eighth points.</returns>
    internal static long ToEighthPoints(Length length)
    {
        return FromLength(length);
    }

    /// <summary>Converts a pair of master units (<c>x</c>, <c>y</c>) to a point.</summary>
    /// <param name="x">The horizontal position in master units.</param>
    /// <param name="y">The vertical position in master units.</param>
    /// <returns>The point.</returns>
    /// <exception cref="OverflowException">A length does not fit in 64 bits of EMU.</exception>
    internal static Point2D ToPoint(long x, long y)
    {
        return new Point2D(ToLength(x), ToLength(y));
    }

    /// <summary>Converts a point to the pair of whole master units a file stores, each rounded half away from zero.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The horizontal and the vertical position in master units.</returns>
    internal static (long X, long Y) FromPoint(Point2D point)
    {
        return (FromLength(point.X), FromLength(point.Y));
    }
}
