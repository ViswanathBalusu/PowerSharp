// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp;

/// <summary>
/// The value of a custom document property: one of the variant types of ECMA-376 Part 1 section 22.4 that the model understands,
/// or the XML of one it does not (spec 07 section 3.7, FR-DOM-184, FR-DOM-185, SR-DOM-065).
/// </summary>
/// <remarks>
/// <para>
/// The value is immutable and holds all fifteen <see cref="PropertyValueKind"/>s without boxing: numbers, Booleans, dates, GUIDs
/// and decimals sit in two 64-bit slots next to the kind, and only strings, blobs and raw XML refer to an object. A value is
/// created with <see cref="From(string)"/> and its overloads, <see cref="FromCurrency"/>, <see cref="FromError"/> or
/// <see cref="FromRaw"/>, and read back with the <c>TryGet</c> methods. A <c>TryGet</c> method returns <see langword="false"/>
/// for a value of any other kind: there is no conversion between kinds, so a 32-bit integer is not a 64-bit integer, a decimal is
/// not a currency amount and a double is not a float (FR-DOM-184).
/// </para>
/// <para>
/// Nothing is rounded or normalized. A decimal keeps its scale (<c>2.50</c> stays <c>2.50</c>), a date keeps its ticks and its
/// offset, a floating-point number keeps its bits (including <c>-0</c> and the payload of a NaN) and a blob keeps every byte.
/// The text of a value, in a file or in <see cref="ToString"/>, never depends on the current culture.
/// </para>
/// <para>
/// Two values are equal when they have the same kind and the same value. Strings and raw XML compare ordinally; floating-point
/// numbers, decimals and dates compare by value (<c>0.0</c> equals <c>-0.0</c>, <c>2.50</c> equals <c>2.5</c>, and a date equals
/// the same instant written with another offset); blobs compare byte by byte. The default value is the empty string.
/// </para>
/// </remarks>
public readonly record struct PropertyValue
{
    // The largest and smallest currency amount: the 64-bit counts of ten-thousandths at their limits.
    private const decimal MaxCurrency = 922_337_203_685_477.5807m;
    private const decimal MinCurrency = -922_337_203_685_477.5808m;
    private const decimal CurrencyUnitsPerOne = 10_000m;

    // The kind of the value. Its default, String, makes default(PropertyValue) the empty string.
    private readonly PropertyValueKind _kind;

    // The first slot: the integer, the bits of a floating-point number, the ticks of a date, the low half of a decimal or GUID.
    private readonly long _first;

    // The second slot: the offset of a date in ticks, the high half of a decimal or GUID.
    private readonly long _second;

    // The string, the blob (byte[]) or the raw XML (string).
    private readonly object? _reference;

    private PropertyValue(PropertyValueKind kind, long first, long second, object? reference)
    {
        _kind = kind;
        _first = first;
        _second = second;
        _reference = reference;
    }

    /// <summary>Gets the kind of the value.</summary>
    public PropertyValueKind Kind => _kind;

    /// <summary>Creates a string value (<c>vt:lpwstr</c>).</summary>
    /// <param name="value">The string. May be empty.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static PropertyValue From(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new PropertyValue(PropertyValueKind.String, 0, 0, value);
    }

    /// <summary>Creates a 32-bit integer value (<c>vt:i4</c>).</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(int value)
    {
        return new PropertyValue(PropertyValueKind.Int32, value, 0, null);
    }

    /// <summary>Creates a 64-bit integer value (<c>vt:i8</c>).</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(long value)
    {
        return new PropertyValue(PropertyValueKind.Int64, value, 0, null);
    }

    /// <summary>Creates a 32-bit unsigned integer value (<c>vt:ui4</c>).</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(uint value)
    {
        return new PropertyValue(PropertyValueKind.UInt32, value, 0, null);
    }

    /// <summary>Creates a 64-bit unsigned integer value (<c>vt:ui8</c>).</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(ulong value)
    {
        return new PropertyValue(PropertyValueKind.UInt64, unchecked((long)value), 0, null);
    }

    /// <summary>Creates a double-precision value (<c>vt:r8</c>). Infinities and NaN are kept; the file writer decides how a file holds them.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(double value)
    {
        return new PropertyValue(PropertyValueKind.Double, BitConverter.DoubleToInt64Bits(value), 0, null);
    }

    /// <summary>Creates a single-precision value (<c>vt:r4</c>).</summary>
    /// <param name="value">The number.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(float value)
    {
        return new PropertyValue(PropertyValueKind.Single, BitConverter.SingleToInt32Bits(value), 0, null);
    }

    /// <summary>Creates a decimal value (<c>vt:decimal</c>). The scale of <paramref name="value"/> is kept.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(decimal value)
    {
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(value, bits);
        return new PropertyValue(PropertyValueKind.Decimal, Join(bits[0], bits[1]), Join(bits[2], bits[3]), null);
    }

    /// <summary>Creates a Boolean value (<c>vt:bool</c>).</summary>
    /// <param name="value">The Boolean.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(bool value)
    {
        return new PropertyValue(PropertyValueKind.Boolean, value ? 1 : 0, 0, null);
    }

    /// <summary>
    /// Creates a date and time value (<c>vt:filetime</c>). The ticks and the offset are kept, so the value reads back exactly as
    /// given; a file writer converts it to UTC (FR-DOM-186).
    /// </summary>
    /// <param name="value">The date and time.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(DateTimeOffset value)
    {
        return new PropertyValue(PropertyValueKind.DateTime, value.Ticks, value.Offset.Ticks, null);
    }

    /// <summary>Creates a GUID value (<c>vt:clsid</c>).</summary>
    /// <param name="value">The GUID.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(Guid value)
    {
        Span<byte> bytes = stackalloc byte[16];
        _ = value.TryWriteBytes(bytes);
        return new PropertyValue(
            PropertyValueKind.Guid,
            BinaryPrimitives.ReadInt64LittleEndian(bytes),
            BinaryPrimitives.ReadInt64LittleEndian(bytes.Slice(8)),
            null);
    }

    /// <summary>Creates a blob value (<c>vt:blob</c>). The bytes are copied, so later changes to the source do not reach the value.</summary>
    /// <param name="value">The bytes. May be empty.</param>
    /// <returns>The value.</returns>
    public static PropertyValue From(ReadOnlyMemory<byte> value)
    {
        return new PropertyValue(PropertyValueKind.Blob, 0, 0, value.ToArray());
    }

    /// <summary>Creates a currency value (<c>vt:cy</c>): an amount with at most four decimal places.</summary>
    /// <param name="amount">The amount, a whole number of ten-thousandths from -922,337,203,685,477.5808 to 922,337,203,685,477.5807.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="amount"/> is outside the range of a 64-bit count of ten-thousandths or has more than four decimal places.
    /// </exception>
    public static PropertyValue FromCurrency(decimal amount)
    {
        if (amount < MinCurrency || amount > MaxCurrency)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "A currency amount is a 64-bit count of ten-thousandths.");
        }

        decimal units = amount * CurrencyUnitsPerOne;
        if (decimal.Truncate(units) != units)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), amount, "A currency amount has at most four decimal places.");
        }

        return new PropertyValue(PropertyValueKind.Currency, decimal.ToInt64(units), 0, null);
    }

    /// <summary>Creates an error value (<c>vt:error</c>).</summary>
    /// <param name="code">The status code, the unsigned 32-bit HRESULT.</param>
    /// <returns>The value.</returns>
    public static PropertyValue FromError(uint code)
    {
        return new PropertyValue(PropertyValueKind.Error, code, 0, null);
    }

    /// <summary>
    /// Creates a value for a variant type that has no kind of its own, from the XML of its element (FR-DOM-185). The text is kept
    /// exactly as given, with its prefixes and white space, and written back unchanged.
    /// </summary>
    /// <param name="xml">The XML of the variant element, for example <c>&lt;vt:vector size="2" baseType="i4"&gt;...&lt;/vt:vector&gt;</c>.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xml"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="xml"/> is empty or only white space.</exception>
    public static PropertyValue FromRaw(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        if (string.IsNullOrWhiteSpace(xml))
        {
            throw new ArgumentException("The XML of a raw value must not be empty.", nameof(xml));
        }

        return new PropertyValue(PropertyValueKind.Raw, 0, 0, xml);
    }

    /// <summary>Gets the string of a <see cref="PropertyValueKind.String"/> value.</summary>
    /// <param name="value">The string, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a string.</returns>
    public bool TryGet([NotNullWhen(true)] out string? value)
    {
        if (_kind == PropertyValueKind.String)
        {
            value = _reference as string ?? string.Empty;
            return true;
        }

        value = null;
        return false;
    }

    /// <summary>Gets the integer of a <see cref="PropertyValueKind.Int32"/> value.</summary>
    /// <param name="value">The integer, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a 32-bit integer.</returns>
    public bool TryGet(out int value)
    {
        value = _kind == PropertyValueKind.Int32 ? (int)_first : 0;
        return _kind == PropertyValueKind.Int32;
    }

    /// <summary>Gets the integer of a <see cref="PropertyValueKind.Int64"/> value.</summary>
    /// <param name="value">The integer, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a 64-bit integer.</returns>
    public bool TryGet(out long value)
    {
        value = _kind == PropertyValueKind.Int64 ? _first : 0;
        return _kind == PropertyValueKind.Int64;
    }

    /// <summary>Gets the integer of a <see cref="PropertyValueKind.UInt32"/> value.</summary>
    /// <param name="value">The integer, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a 32-bit unsigned integer.</returns>
    public bool TryGet(out uint value)
    {
        value = _kind == PropertyValueKind.UInt32 ? (uint)_first : 0;
        return _kind == PropertyValueKind.UInt32;
    }

    /// <summary>Gets the integer of a <see cref="PropertyValueKind.UInt64"/> value.</summary>
    /// <param name="value">The integer, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a 64-bit unsigned integer.</returns>
    public bool TryGet(out ulong value)
    {
        value = _kind == PropertyValueKind.UInt64 ? unchecked((ulong)_first) : 0;
        return _kind == PropertyValueKind.UInt64;
    }

    /// <summary>Gets the number of a <see cref="PropertyValueKind.Double"/> value.</summary>
    /// <param name="value">The number, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a double-precision number.</returns>
    public bool TryGet(out double value)
    {
        value = _kind == PropertyValueKind.Double ? BitConverter.Int64BitsToDouble(_first) : 0;
        return _kind == PropertyValueKind.Double;
    }

    /// <summary>Gets the number of a <see cref="PropertyValueKind.Single"/> value.</summary>
    /// <param name="value">The number, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a single-precision number.</returns>
    public bool TryGet(out float value)
    {
        value = _kind == PropertyValueKind.Single ? BitConverter.Int32BitsToSingle((int)_first) : 0;
        return _kind == PropertyValueKind.Single;
    }

    /// <summary>Gets the number of a <see cref="PropertyValueKind.Decimal"/> value. A currency amount is not a decimal: use <see cref="TryGetCurrency"/>.</summary>
    /// <param name="value">The number, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a decimal.</returns>
    public bool TryGet(out decimal value)
    {
        value = _kind == PropertyValueKind.Decimal ? ReadDecimal() : 0m;
        return _kind == PropertyValueKind.Decimal;
    }

    /// <summary>Gets the Boolean of a <see cref="PropertyValueKind.Boolean"/> value.</summary>
    /// <param name="value">The Boolean, or <see langword="false"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a Boolean.</returns>
    public bool TryGet(out bool value)
    {
        value = _kind == PropertyValueKind.Boolean && _first != 0;
        return _kind == PropertyValueKind.Boolean;
    }

    /// <summary>Gets the date and time of a <see cref="PropertyValueKind.DateTime"/> value, with the offset it was created with.</summary>
    /// <param name="value">The date and time, or the default value when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a date and time.</returns>
    public bool TryGet(out DateTimeOffset value)
    {
        if (_kind == PropertyValueKind.DateTime)
        {
            value = new DateTimeOffset(_first, TimeSpan.FromTicks(_second));
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Gets the GUID of a <see cref="PropertyValueKind.Guid"/> value.</summary>
    /// <param name="value">The GUID, or <see cref="Guid.Empty"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a GUID.</returns>
    public bool TryGet(out Guid value)
    {
        if (_kind == PropertyValueKind.Guid)
        {
            Span<byte> bytes = stackalloc byte[16];
            BinaryPrimitives.WriteInt64LittleEndian(bytes, _first);
            BinaryPrimitives.WriteInt64LittleEndian(bytes.Slice(8), _second);
            value = new Guid(bytes);
            return true;
        }

        value = Guid.Empty;
        return false;
    }

    /// <summary>
    /// Gets the bytes of a <see cref="PropertyValueKind.Blob"/> value. The memory is a read-only view of the bytes the value holds;
    /// it is not copied.
    /// </summary>
    /// <param name="value">The bytes, or an empty memory when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a blob.</returns>
    public bool TryGet(out ReadOnlyMemory<byte> value)
    {
        if (_kind == PropertyValueKind.Blob && _reference is byte[] bytes)
        {
            value = bytes;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Gets the amount of a <see cref="PropertyValueKind.Currency"/> value.</summary>
    /// <param name="amount">The amount, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is a currency amount.</returns>
    public bool TryGetCurrency(out decimal amount)
    {
        amount = _kind == PropertyValueKind.Currency ? new decimal(_first) / CurrencyUnitsPerOne : 0m;
        return _kind == PropertyValueKind.Currency;
    }

    /// <summary>Gets the code of a <see cref="PropertyValueKind.Error"/> value.</summary>
    /// <param name="code">The status code, or 0 when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is an error.</returns>
    public bool TryGetError(out uint code)
    {
        code = _kind == PropertyValueKind.Error ? (uint)_first : 0;
        return _kind == PropertyValueKind.Error;
    }

    /// <summary>Gets the XML of a <see cref="PropertyValueKind.Raw"/> value exactly as it was read or given.</summary>
    /// <param name="xml">The XML of the variant element, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the value is raw XML.</returns>
    public bool TryGetRaw([NotNullWhen(true)] out string? xml)
    {
        if (_kind == PropertyValueKind.Raw && _reference is string text)
        {
            xml = text;
            return true;
        }

        xml = null;
        return false;
    }

    /// <summary>Returns whether <paramref name="other"/> has the same kind and the same value.</summary>
    /// <param name="other">The value to compare with.</param>
    /// <returns><see langword="true"/> when the values are equal.</returns>
    public bool Equals(PropertyValue other)
    {
        if (_kind != other._kind)
        {
            return false;
        }

        return _kind switch
        {
            PropertyValueKind.String => string.Equals(Text, other.Text, StringComparison.Ordinal),
            PropertyValueKind.Raw => string.Equals(Text, other.Text, StringComparison.Ordinal),
            PropertyValueKind.Double => BitConverter.Int64BitsToDouble(_first).Equals(BitConverter.Int64BitsToDouble(other._first)),
            PropertyValueKind.Single => BitConverter.Int32BitsToSingle((int)_first).Equals(BitConverter.Int32BitsToSingle((int)other._first)),
            PropertyValueKind.Decimal => ReadDecimal() == other.ReadDecimal(),
            PropertyValueKind.DateTime => _first - _second == other._first - other._second,
            PropertyValueKind.Guid => _first == other._first && _second == other._second,
            PropertyValueKind.Blob => Bytes.SequenceEqual(other.Bytes),
            _ => _first == other._first,
        };
    }

    /// <summary>Returns a hash code that agrees with <see cref="Equals(PropertyValue)"/>.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        switch (_kind)
        {
            case PropertyValueKind.String:
            case PropertyValueKind.Raw:
                return HashCode.Combine(_kind, string.GetHashCode(Text, StringComparison.Ordinal));
            case PropertyValueKind.Double:
                return HashCode.Combine(_kind, BitConverter.Int64BitsToDouble(_first));
            case PropertyValueKind.Single:
                return HashCode.Combine(_kind, BitConverter.Int32BitsToSingle((int)_first));
            case PropertyValueKind.Decimal:
                return HashCode.Combine(_kind, ReadDecimal());
            case PropertyValueKind.DateTime:
                return HashCode.Combine(_kind, _first - _second);
            case PropertyValueKind.Guid:
                return HashCode.Combine(_kind, _first, _second);
            case PropertyValueKind.Blob:
                var hash = default(HashCode);
                hash.Add(_kind);
                hash.AddBytes(Bytes);
                return hash.ToHashCode();
            default:
                return HashCode.Combine(_kind, _first);
        }
    }

    /// <summary>
    /// Returns the kind and the value as text for diagnostics. The text never depends on the current culture; a blob shows its
    /// length and a raw value its XML.
    /// </summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        string value = _kind switch
        {
            PropertyValueKind.String => Text,
            PropertyValueKind.Raw => Text,
            PropertyValueKind.Int32 => ((int)_first).ToString(CultureInfo.InvariantCulture),
            PropertyValueKind.Int64 => _first.ToString(CultureInfo.InvariantCulture),
            PropertyValueKind.UInt32 => ((uint)_first).ToString(CultureInfo.InvariantCulture),
            PropertyValueKind.UInt64 => unchecked((ulong)_first).ToString(CultureInfo.InvariantCulture),
            PropertyValueKind.Double => BitConverter.Int64BitsToDouble(_first).ToString("R", CultureInfo.InvariantCulture),
            PropertyValueKind.Single => BitConverter.Int32BitsToSingle((int)_first).ToString("R", CultureInfo.InvariantCulture),
            PropertyValueKind.Decimal => ReadDecimal().ToString(CultureInfo.InvariantCulture),
            PropertyValueKind.Currency => (new decimal(_first) / CurrencyUnitsPerOne).ToString("0.0000", CultureInfo.InvariantCulture),
            PropertyValueKind.Boolean => _first != 0 ? "true" : "false",
            PropertyValueKind.DateTime => new DateTimeOffset(_first, TimeSpan.FromTicks(_second)).ToString("o", CultureInfo.InvariantCulture),
            PropertyValueKind.Guid => ReadGuid().ToString("D", CultureInfo.InvariantCulture),
            PropertyValueKind.Blob => Bytes.Length.ToString(CultureInfo.InvariantCulture) + " bytes",
            PropertyValueKind.Error => "0x" + ((uint)_first).ToString("X8", CultureInfo.InvariantCulture),
            _ => string.Empty,
        };
        return _kind + ": " + value;
    }

    private string Text => _reference as string ?? string.Empty;

    private ReadOnlySpan<byte> Bytes => _reference is byte[] bytes ? bytes : default;

    private static long Join(int low, int high)
    {
        return unchecked((uint)low | ((long)(uint)high << 32));
    }

    private decimal ReadDecimal()
    {
        ReadOnlySpan<int> bits =
        [
            unchecked((int)_first),
            unchecked((int)(_first >> 32)),
            unchecked((int)_second),
            unchecked((int)(_second >> 32)),
        ];
        return new decimal(bits);
    }

    private Guid ReadGuid()
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, _first);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.Slice(8), _second);
        return new Guid(bytes);
    }
}
