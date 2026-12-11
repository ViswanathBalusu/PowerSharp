// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Provenance.Cbor;

/// <summary>The kind of a <see cref="CborValue"/>.</summary>
public enum CborKind
{
    /// <summary>An integer in the range of <see cref="long"/> (major types 0 and 1).</summary>
    Integral,

    /// <summary>A byte string (major type 2).</summary>
    ByteString,

    /// <summary>A UTF-8 text string (major type 3).</summary>
    TextString,

    /// <summary>An array (major type 4).</summary>
    Array,

    /// <summary>A map (major type 5).</summary>
    Map,

    /// <summary>A tagged value (major type 6).</summary>
    Tag,

    /// <summary>The simple values <c>true</c> and <c>false</c>.</summary>
    Boolean,

    /// <summary>The simple value <c>null</c>.</summary>
    Null,

    /// <summary>The simple value <c>undefined</c>.</summary>
    Undefined,

    /// <summary>A floating-point number (half, single or double precision on the wire).</summary>
    FloatingPoint,
}
