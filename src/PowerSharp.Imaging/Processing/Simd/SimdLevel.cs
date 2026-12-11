// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.Intrinsics;

namespace PowerSharp.Imaging.Processing.Simd;

/// <summary>
/// The widest vector width that a kernel may use (spec 14 FR-IMG-582, TR-IMG-018). The kernels of one level use that width and the
/// narrower ones for the rest of a row, never a wider one; every level gives the same bytes as <see cref="Scalar"/>.
/// </summary>
internal enum SimdLevel
{
    /// <summary>Plain integer arithmetic on one sample at a time; the reference of the equivalence tests.</summary>
    Scalar = 0,

    /// <summary>128-bit vectors (<see cref="Vector128"/>).</summary>
    Vector128 = 1,

    /// <summary>256-bit vectors (<see cref="Vector256"/>).</summary>
    Vector256 = 2,

    /// <summary>512-bit vectors (<see cref="Vector512"/>).</summary>
    Vector512 = 3,
}

/// <summary>
/// Chooses the <see cref="SimdLevel"/> of the hardware and lists the levels for the equivalence tests.
/// </summary>
/// <remarks>
/// The public entry points use <see cref="Best"/>. An internal overload that takes a level forces it, also above what the hardware
/// accelerates: the vector types then run in software, slowly but with the same results, so that a test on any machine exercises the
/// code of every width. The vector kernels read multi-byte values in the order of the machine, so a big-endian machine uses
/// <see cref="SimdLevel.Scalar"/>.
/// </remarks>
internal static class SimdLevels
{
    private static readonly SimdLevel s_best = Detect();

    private static readonly SimdLevel[] s_all = [SimdLevel.Scalar, SimdLevel.Vector128, SimdLevel.Vector256, SimdLevel.Vector512];

    /// <summary>Gets the widest level that the hardware accelerates (<c>IsHardwareAccelerated</c> of the vector type).</summary>
    internal static SimdLevel Best => s_best;

    /// <summary>Gets every level, narrowest first: the list that a test forces one after the other.</summary>
    internal static ReadOnlySpan<SimdLevel> All => s_all;

    /// <summary>Tells whether a level is one of the four defined values.</summary>
    internal static bool IsDefined(SimdLevel level)
    {
        return level is >= SimdLevel.Scalar and <= SimdLevel.Vector512;
    }

    private static SimdLevel Detect()
    {
        if (!BitConverter.IsLittleEndian)
        {
            return SimdLevel.Scalar;
        }

        if (Vector512.IsHardwareAccelerated)
        {
            return SimdLevel.Vector512;
        }

        if (Vector256.IsHardwareAccelerated)
        {
            return SimdLevel.Vector256;
        }

        return Vector128.IsHardwareAccelerated ? SimdLevel.Vector128 : SimdLevel.Scalar;
    }
}
