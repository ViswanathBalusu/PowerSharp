// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable CA1720 // The members are the kind names of spec 07 section 3.7 (FR-DOM-184); they name the variant types and are not System types.

namespace PowerSharp;

/// <summary>
/// The kind of a <see cref="PropertyValue"/>: which of the variant types of ECMA-376 Part 1 section 22.4 the value stands for
/// (spec 07 FR-DOM-184, SR-DOM-065). Variant types without a kind of their own are <see cref="Raw"/>.
/// </summary>
public enum PropertyValueKind
{
    /// <summary>A string (<c>vt:lpwstr</c>, <c>vt:lpstr</c>, <c>vt:bstr</c>). The kind of the default value, which is the empty string.</summary>
    String = 0,

    /// <summary>A 32-bit signed integer (<c>vt:i4</c>, <c>vt:i1</c>, <c>vt:i2</c>, <c>vt:int</c>).</summary>
    Int32 = 1,

    /// <summary>A 64-bit signed integer (<c>vt:i8</c>).</summary>
    Int64 = 2,

    /// <summary>A 32-bit unsigned integer (<c>vt:ui4</c>, <c>vt:ui1</c>, <c>vt:ui2</c>, <c>vt:uint</c>).</summary>
    UInt32 = 3,

    /// <summary>A 64-bit unsigned integer (<c>vt:ui8</c>).</summary>
    UInt64 = 4,

    /// <summary>A double-precision floating-point number (<c>vt:r8</c>).</summary>
    Double = 5,

    /// <summary>A single-precision floating-point number (<c>vt:r4</c>).</summary>
    Single = 6,

    /// <summary>A decimal number (<c>vt:decimal</c>).</summary>
    Decimal = 7,

    /// <summary>A currency amount, a 64-bit integer count of ten-thousandths (<c>vt:cy</c>).</summary>
    Currency = 8,

    /// <summary>A Boolean (<c>vt:bool</c>).</summary>
    Boolean = 9,

    /// <summary>A date and time (<c>vt:filetime</c>, <c>vt:date</c>).</summary>
    DateTime = 10,

    /// <summary>A GUID (<c>vt:clsid</c>).</summary>
    Guid = 11,

    /// <summary>A byte array (<c>vt:blob</c>, <c>vt:oblob</c>).</summary>
    Blob = 12,

    /// <summary>An error code, an unsigned 32-bit status or HRESULT (<c>vt:error</c>).</summary>
    Error = 13,

    /// <summary>
    /// A variant type without a kind of its own (vectors, arrays, clipboard data, streams, <c>vt:null</c>, <c>vt:empty</c> and
    /// the others of section 22.4), kept as the XML of its element and written back unchanged (FR-DOM-185).
    /// </summary>
    Raw = 14,
}
