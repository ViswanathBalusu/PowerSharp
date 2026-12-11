// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives;

/// <summary>
/// How a value that falls between two whole units is rounded when it is converted to an integral unit
/// (FR-CORE-026). The default of every conversion is <see cref="NearestAwayFromZero"/>.
/// </summary>
public enum RoundingMode
{
    /// <summary>Round to the nearest whole unit; an exact half goes to the neighbour farther from zero (2.5 gives 3, -2.5 gives -3).</summary>
    NearestAwayFromZero,

    /// <summary>Round to the nearest whole unit; an exact half goes to the even neighbour (2.5 gives 2, 3.5 gives 4).</summary>
    NearestEven,

    /// <summary>Drop the fraction (2.9 gives 2, -2.9 gives -2).</summary>
    TowardZero,

    /// <summary>Round toward negative infinity (2.1 gives 2, -2.1 gives -3).</summary>
    Floor,

    /// <summary>Round toward positive infinity (2.1 gives 3, -2.1 gives -2).</summary>
    Ceiling,
}
