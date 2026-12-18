// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.Ole;

/// <summary>The variant type numbers of <c>PropertyType</c> in [MS-OLEPS] section 2.15 that <see cref="PropertySetReader"/> knows.</summary>
internal static class OleVarType
{
    /// <summary><c>VT_EMPTY</c>: no value.</summary>
    internal const ushort Empty = 0x0000;

    /// <summary><c>VT_NULL</c>: a null value.</summary>
    internal const ushort Null = 0x0001;

    /// <summary><c>VT_I2</c>: a signed 16-bit integer.</summary>
    internal const ushort I2 = 0x0002;

    /// <summary><c>VT_I4</c>: a signed 32-bit integer.</summary>
    internal const ushort I4 = 0x0003;

    /// <summary><c>VT_R4</c>: a single-precision number.</summary>
    internal const ushort R4 = 0x0004;

    /// <summary><c>VT_R8</c>: a double-precision number.</summary>
    internal const ushort R8 = 0x0005;

    /// <summary><c>VT_CY</c>: a currency amount, a signed 64-bit count of ten-thousandths.</summary>
    internal const ushort Cy = 0x0006;

    /// <summary><c>VT_DATE</c>: an OLE automation date, a double.</summary>
    internal const ushort Date = 0x0007;

    /// <summary><c>VT_BSTR</c>: a <c>CodePageString</c>.</summary>
    internal const ushort Bstr = 0x0008;

    /// <summary><c>VT_ERROR</c>: an unsigned 32-bit status code.</summary>
    internal const ushort Error = 0x000A;

    /// <summary><c>VT_BOOL</c>: a <c>VARIANT_BOOL</c> of 16 bits, 0 or 0xFFFF.</summary>
    internal const ushort Bool = 0x000B;

    /// <summary><c>VT_VARIANT</c>: a typed value, valid as the element of a vector.</summary>
    internal const ushort Variant = 0x000C;

    /// <summary><c>VT_DECIMAL</c>: a 16-byte decimal.</summary>
    internal const ushort DecimalNumber = 0x000E;

    /// <summary><c>VT_I1</c>: a signed 8-bit integer.</summary>
    internal const ushort I1 = 0x0010;

    /// <summary><c>VT_UI1</c>: an unsigned 8-bit integer.</summary>
    internal const ushort UI1 = 0x0011;

    /// <summary><c>VT_UI2</c>: an unsigned 16-bit integer.</summary>
    internal const ushort UI2 = 0x0012;

    /// <summary><c>VT_UI4</c>: an unsigned 32-bit integer.</summary>
    internal const ushort UI4 = 0x0013;

    /// <summary><c>VT_I8</c>: a signed 64-bit integer.</summary>
    internal const ushort I8 = 0x0014;

    /// <summary><c>VT_UI8</c>: an unsigned 64-bit integer.</summary>
    internal const ushort UI8 = 0x0015;

    /// <summary><c>VT_INT</c>: a signed 32-bit integer.</summary>
    internal const ushort Int = 0x0016;

    /// <summary><c>VT_UINT</c>: an unsigned 32-bit integer.</summary>
    internal const ushort UInt = 0x0017;

    /// <summary><c>VT_HRESULT</c>: an unsigned 32-bit status code.</summary>
    internal const ushort HResult = 0x0019;

    /// <summary><c>VT_LPSTR</c>: a <c>CodePageString</c>.</summary>
    internal const ushort LpStr = 0x001E;

    /// <summary><c>VT_LPWSTR</c>: a <c>UnicodeString</c>, always UTF-16LE.</summary>
    internal const ushort LpWStr = 0x001F;

    /// <summary><c>VT_FILETIME</c>: a 64-bit count of 100 ns intervals since 1601-01-01 UTC.</summary>
    internal const ushort FileTime = 0x0040;

    /// <summary><c>VT_BLOB</c>: a length-prefixed byte array.</summary>
    internal const ushort Blob = 0x0041;

    /// <summary><c>VT_STREAM</c>: the name of a stream; not interpreted.</summary>
    internal const ushort StreamName = 0x0042;

    /// <summary><c>VT_STORAGE</c>: the name of a storage; not interpreted.</summary>
    internal const ushort StorageName = 0x0043;

    /// <summary><c>VT_BLOB_OBJECT</c>: a length-prefixed byte array.</summary>
    internal const ushort BlobObject = 0x0046;

    /// <summary><c>VT_CF</c>: a <c>ClipboardData</c>, kept as bytes.</summary>
    internal const ushort ClipboardFormat = 0x0047;

    /// <summary><c>VT_CLSID</c>: a GUID.</summary>
    internal const ushort ClassId = 0x0048;

    /// <summary>The flag that makes a type a vector of that type.</summary>
    internal const ushort Vector = 0x1000;

    /// <summary>The flag that makes a type an array of that type; arrays are not interpreted.</summary>
    internal const ushort Array = 0x2000;

    /// <summary>The mask of the base type.</summary>
    internal const ushort BaseMask = 0x0FFF;
}

/// <summary>What <see cref="OleValue"/> holds.</summary>
internal enum OleValueKind
{
    /// <summary><c>VT_EMPTY</c> or <c>VT_NULL</c>: no value.</summary>
    Empty = 0,

    /// <summary>An integer type; <see cref="OleValue.Integer"/> holds the value (an unsigned 64-bit value keeps its bit pattern).</summary>
    Integer,

    /// <summary>A floating-point type, also <c>VT_DATE</c>; <see cref="OleValue.Real"/> holds the value.</summary>
    Real,

    /// <summary><c>VT_BOOL</c>; <see cref="OleValue.Integer"/> is 1 for true and 0 for false.</summary>
    Boolean,

    /// <summary><c>VT_FILETIME</c>; <see cref="OleValue.Integer"/> holds the 64-bit count of 100 ns intervals.</summary>
    FileTime,

    /// <summary><c>VT_LPSTR</c>, <c>VT_LPWSTR</c> or <c>VT_BSTR</c>; <see cref="OleValue.Text"/> holds the decoded text without its terminator.</summary>
    Text,

    /// <summary>A blob, a clipboard value or a decimal; <see cref="OleValue.Bytes"/> holds the bytes.</summary>
    Bytes,

    /// <summary><c>VT_CLSID</c>; <see cref="OleValue.ClassId"/> holds the GUID.</summary>
    ClassId,

    /// <summary>A vector; <see cref="OleValue.Items"/> holds the elements.</summary>
    Vector,
}

/// <summary>
/// One typed value of a property set (<c>TypedPropertyValue</c>, [MS-OLEPS] section 2.15), decoded with the code page of the set it was read
/// from (FR-PPT-260). The value is immutable.
/// </summary>
internal sealed class OleValue
{
    /// <summary>The largest <c>FILETIME</c> that is a <see cref="DateTime"/>: 9999-12-31 23:59:59.9999999 UTC.</summary>
    private const long MaxFileTime = 2_650_467_743_999_999_999L;

    private OleValue(ushort varType, OleValueKind kind)
    {
        VarType = varType;
        Kind = kind;
    }

    /// <summary>Gets the variant type as read, including the vector flag.</summary>
    internal ushort VarType { get; }

    /// <summary>Gets what the value holds.</summary>
    internal OleValueKind Kind { get; }

    /// <summary>Gets the integer, Boolean or file time of the value; 0 for the other kinds.</summary>
    internal long Integer { get; private init; }

    /// <summary>Gets the number of a <see cref="OleValueKind.Real"/> value; 0 for the other kinds.</summary>
    internal double Real { get; private init; }

    /// <summary>Gets the text of a <see cref="OleValueKind.Text"/> value, cut at its first NUL; <see langword="null"/> for the other kinds.</summary>
    internal string? Text { get; private init; }

    /// <summary>Gets the bytes of a <see cref="OleValueKind.Bytes"/> value; <see langword="null"/> for the other kinds.</summary>
    internal byte[]? Bytes { get; private init; }

    /// <summary>Gets the GUID of a <see cref="OleValueKind.ClassId"/> value; <see cref="Guid.Empty"/> for the other kinds.</summary>
    internal Guid ClassId { get; private init; }

    /// <summary>Gets the elements of a <see cref="OleValueKind.Vector"/> value; <see langword="null"/> for the other kinds.</summary>
    internal IReadOnlyList<OleValue>? Items { get; private init; }

    /// <summary>Gets a value indicating whether the value is a vector (the vector flag of the type is set).</summary>
    internal bool IsVector => (VarType & OleVarType.Vector) != 0;

    /// <summary>Gets the base variant type, without the vector flag.</summary>
    internal ushort BaseType => (ushort)(VarType & OleVarType.BaseMask);

    /// <summary>Creates a value with no content (<c>VT_EMPTY</c> or <c>VT_NULL</c>).</summary>
    /// <param name="varType">The variant type.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForEmpty(ushort varType)
    {
        return new OleValue(varType, OleValueKind.Empty);
    }

    /// <summary>Creates an integer value.</summary>
    /// <param name="varType">The variant type.</param>
    /// <param name="value">The value, sign-extended or zero-extended by the caller as the type requires.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForInteger(ushort varType, long value)
    {
        return new OleValue(varType, OleValueKind.Integer) { Integer = value };
    }

    /// <summary>Creates a floating-point value.</summary>
    /// <param name="varType">The variant type.</param>
    /// <param name="value">The number.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForReal(ushort varType, double value)
    {
        return new OleValue(varType, OleValueKind.Real) { Real = value };
    }

    /// <summary>Creates a Boolean value.</summary>
    /// <param name="value">The Boolean.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForBoolean(bool value)
    {
        return new OleValue(OleVarType.Bool, OleValueKind.Boolean) { Integer = value ? 1 : 0 };
    }

    /// <summary>Creates a file time value.</summary>
    /// <param name="ticks">The count of 100 ns intervals since 1601-01-01 UTC, as the file stores it.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForFileTime(long ticks)
    {
        return new OleValue(OleVarType.FileTime, OleValueKind.FileTime) { Integer = ticks };
    }

    /// <summary>Creates a text value.</summary>
    /// <param name="varType">The variant type.</param>
    /// <param name="text">The decoded text without its terminator.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForText(ushort varType, string text)
    {
        return new OleValue(varType, OleValueKind.Text) { Text = text };
    }

    /// <summary>Creates a byte-array value.</summary>
    /// <param name="varType">The variant type.</param>
    /// <param name="bytes">The bytes; the value keeps the array.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForBytes(ushort varType, byte[] bytes)
    {
        return new OleValue(varType, OleValueKind.Bytes) { Bytes = bytes };
    }

    /// <summary>Creates a GUID value.</summary>
    /// <param name="value">The GUID.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForClassId(Guid value)
    {
        return new OleValue(OleVarType.ClassId, OleValueKind.ClassId) { ClassId = value };
    }

    /// <summary>Creates a vector value.</summary>
    /// <param name="varType">The variant type with the vector flag.</param>
    /// <param name="items">The elements.</param>
    /// <returns>The value.</returns>
    internal static OleValue ForVector(ushort varType, IReadOnlyList<OleValue> items)
    {
        return new OleValue(varType, OleValueKind.Vector) { Items = items };
    }

    /// <summary>
    /// Converts a <c>FILETIME</c> to a date and time without any time-zone conversion: a <c>FILETIME</c> is UTC, so the result has offset 0
    /// (SR-PPT-010).
    /// </summary>
    /// <param name="ticks">The count of 100 ns intervals since 1601-01-01 UTC.</param>
    /// <param name="value">The date and time, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="false"/> when <paramref name="ticks"/> is negative or beyond year 9999.</returns>
    internal static bool TryFileTimeToDateTimeOffset(long ticks, out DateTimeOffset value)
    {
        if (ticks < 0 || ticks > MaxFileTime)
        {
            value = default;
            return false;
        }

        value = new DateTimeOffset(DateTime.FromFileTimeUtc(ticks), TimeSpan.Zero);
        return true;
    }

    /// <summary>Converts a date and time to the <c>FILETIME</c> that stores it: the UTC instant, with no zone of its own (SR-PPT-010).</summary>
    /// <param name="value">The date and time.</param>
    /// <returns>The count of 100 ns intervals since 1601-01-01 UTC.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The instant is before 1601-01-01 UTC.</exception>
    internal static long ToFileTime(DateTimeOffset value)
    {
        return value.UtcDateTime.ToFileTimeUtc();
    }

    /// <summary>Gets the value of a <see cref="OleValueKind.FileTime"/> value as a date and time in UTC.</summary>
    /// <param name="value">The date and time, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a file time within the range of <see cref="DateTime"/>.</returns>
    internal bool TryGetFileTime(out DateTimeOffset value)
    {
        if (Kind == OleValueKind.FileTime)
        {
            return TryFileTimeToDateTimeOffset(Integer, out value);
        }

        value = default;
        return false;
    }
}
