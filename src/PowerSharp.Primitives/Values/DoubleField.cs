// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The schema type of the field that receives a <see cref="double"/>, which decides its text form
/// (spec 04 section 6.12, FR-CORE-302 to FR-CORE-304).
/// </summary>
public enum DoubleField
{
    /// <summary>
    /// An <c>xsd:double</c> field: the shortest digits that round-trip to the same <see cref="double"/>, fixed notation
    /// for decimal exponents from −7 to 20 and exponent notation otherwise; "NaN", "INF" and "-INF" are allowed.
    /// </summary>
    XsdDouble = 0,

    /// <summary>
    /// An <c>xsd:float</c> field: the value is first rounded to the nearest <see cref="float"/>, then written like
    /// <see cref="XsdDouble"/> with the shortest digits that round-trip to that <see cref="float"/>.
    /// </summary>
    XsdFloat = 1,

    /// <summary>
    /// An <c>xsd:decimal</c> field: the shortest round-trip digits of the <see cref="double"/>, always in fixed
    /// notation; NaN and infinities are not representable and are written as "0" (FR-CORE-304).
    /// </summary>
    XsdDecimal = 2,
}
