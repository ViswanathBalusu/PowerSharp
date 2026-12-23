// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>The kinds of value of the PDF object model (ISO 32000-2 section 7.3, spec 31 FR-IMP-025).</summary>
internal enum PdfObjectKind : byte
{
    /// <summary>The null object (<see cref="PdfNull"/>).</summary>
    Null = 0,

    /// <summary>A boolean (<see cref="PdfBoolean"/>).</summary>
    Boolean,

    /// <summary>An integer number (<see cref="PdfInteger"/>).</summary>
    Integer,

    /// <summary>A real number (<see cref="PdfReal"/>).</summary>
    Real,

    /// <summary>A literal or hexadecimal string (<see cref="PdfString"/>).</summary>
    String,

    /// <summary>A name (<see cref="PdfName"/>).</summary>
    Name,

    /// <summary>An array (<see cref="PdfArray"/>).</summary>
    Array,

    /// <summary>A dictionary (<see cref="PdfDictionary"/>).</summary>
    Dictionary,

    /// <summary>A stream (<see cref="PdfStream"/>).</summary>
    Stream,

    /// <summary>An indirect reference <c>N G R</c> (<see cref="PdfReference"/>).</summary>
    Reference,
}

/// <summary>
/// A value of the PDF object model (ISO 32000-2 section 7.3, spec 31 FR-IMP-025): the base of the null, boolean, integer, real, string, name, array,
/// dictionary, stream and indirect-reference types. Every type is immutable, so objects are shared freely between the cache of the object store, the
/// importers and several threads.
/// </summary>
/// <remarks>
/// <para>
/// The <c>As</c> accessors answer the question "is this value of that kind, and if so what is it" without a cast: each returns the value when the
/// kind matches and <see langword="null"/> for every other kind, and none of them throws. <see cref="AsNumber"/> is the one that accepts two kinds, because
/// a PDF number is an integer or a real wherever the standard says "number". No accessor follows an indirect reference; resolving is the work of the
/// object store (spec 31 FR-IMP-028), so a <see cref="PdfReference"/> is a reference and nothing else here.
/// </para>
/// <para>The class cannot be derived outside this assembly; the kinds are exactly those of <see cref="PdfObjectKind"/>.</para>
/// </remarks>
internal abstract class PdfObject
{
    private protected PdfObject()
    {
    }

    /// <summary>Gets the kind of the value.</summary>
    public abstract PdfObjectKind Kind { get; }

    /// <summary>Gets a value that tells whether this is the null object.</summary>
    public bool IsNull => Kind == PdfObjectKind.Null;

    /// <summary>Gets the value of a boolean.</summary>
    /// <returns>The value, or <see langword="null"/> when this is not a boolean.</returns>
    public bool? AsBoolean()
    {
        return this is PdfBoolean boolean ? boolean.Value : null;
    }

    /// <summary>Gets the value of an integer; a real is not an integer, whatever its value.</summary>
    /// <returns>The value, or <see langword="null"/> when this is not an integer.</returns>
    public long? AsInteger()
    {
        return this is PdfInteger integer ? integer.Value : null;
    }

    /// <summary>Gets the value of a number, as an integer converted to <see cref="double"/> or as a real.</summary>
    /// <returns>The value, or <see langword="null"/> when this is neither an integer nor a real.</returns>
    public double? AsNumber()
    {
        return this switch
        {
            PdfInteger integer => integer.Value,
            PdfReal real => real.Value,
            _ => null,
        };
    }

    /// <summary>Gets this value as a string.</summary>
    /// <returns>The string, or <see langword="null"/> when this is not a string.</returns>
    public PdfString? AsString()
    {
        return this as PdfString;
    }

    /// <summary>Gets this value as a name.</summary>
    /// <returns>The name, or <see langword="null"/> when this is not a name.</returns>
    public PdfName? AsName()
    {
        return this as PdfName;
    }

    /// <summary>Gets this value as an array.</summary>
    /// <returns>The array, or <see langword="null"/> when this is not an array.</returns>
    public PdfArray? AsArray()
    {
        return this as PdfArray;
    }

    /// <summary>Gets this value as a dictionary; a stream is not a dictionary here, its dictionary is <see cref="PdfStream.Dictionary"/>.</summary>
    /// <returns>The dictionary, or <see langword="null"/> when this is not a dictionary.</returns>
    public PdfDictionary? AsDictionary()
    {
        return this as PdfDictionary;
    }

    /// <summary>Gets this value as a stream.</summary>
    /// <returns>The stream, or <see langword="null"/> when this is not a stream.</returns>
    public PdfStream? AsStream()
    {
        return this as PdfStream;
    }

    /// <summary>Gets this value as an indirect reference.</summary>
    /// <returns>The reference, or <see langword="null"/> when this is not an indirect reference.</returns>
    public PdfReference? AsReference()
    {
        return this as PdfReference;
    }
}

/// <summary>The null object (ISO 32000-2 section 7.3.9). There is one instance.</summary>
internal sealed class PdfNull : PdfObject
{
    private PdfNull()
    {
    }

    /// <summary>Gets the null object.</summary>
    public static PdfNull Instance { get; } = new();

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Null;

    /// <inheritdoc />
    public override string ToString()
    {
        return "null";
    }
}

/// <summary>A boolean (ISO 32000-2 section 7.3.2). There are two instances, <see cref="True"/> and <see cref="False"/>.</summary>
internal sealed class PdfBoolean : PdfObject
{
    private PdfBoolean(bool value)
    {
        Value = value;
    }

    /// <summary>Gets the boolean <c>true</c>.</summary>
    public static PdfBoolean True { get; } = new(true);

    /// <summary>Gets the boolean <c>false</c>.</summary>
    public static PdfBoolean False { get; } = new(false);

    /// <summary>Gets the value.</summary>
    public bool Value { get; }

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Boolean;

    /// <summary>Gets the boolean with a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns><see cref="True"/> or <see cref="False"/>.</returns>
    public static PdfBoolean Of(bool value)
    {
        return value ? True : False;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Value ? "true" : "false";
    }
}

/// <summary>An integer number (ISO 32000-2 section 7.3.3), as the lexer reads it: a <see cref="long"/>.</summary>
internal sealed class PdfInteger : PdfObject
{
    /// <summary>Initializes an integer.</summary>
    /// <param name="value">The value.</param>
    public PdfInteger(long value)
    {
        Value = value;
    }

    /// <summary>Gets the value.</summary>
    public long Value { get; }

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Integer;

    /// <inheritdoc />
    public override string ToString()
    {
        return Value.ToString(CultureInfo.InvariantCulture);
    }
}

/// <summary>A real number (ISO 32000-2 section 7.3.3), as the lexer reads it: a <see cref="double"/>.</summary>
internal sealed class PdfReal : PdfObject
{
    /// <summary>Initializes a real.</summary>
    /// <param name="value">The value.</param>
    public PdfReal(double value)
    {
        Value = value;
    }

    /// <summary>Gets the value.</summary>
    public double Value { get; }

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Real;

    /// <inheritdoc />
    public override string ToString()
    {
        return Value.ToString("R", CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// A string (ISO 32000-2 section 7.3.4): the decoded bytes and whether the source wrote them as a hexadecimal string. The flag is kept because
/// some consumers treat the two spellings differently (an encryption dictionary's <c>/O</c>, a signature's <c>/Contents</c>); the bytes are the same either way.
/// </summary>
internal sealed class PdfString : PdfObject
{
    private readonly byte[] _bytes;

    private PdfString(byte[] bytes, bool isHex)
    {
        _bytes = bytes;
        IsHex = isHex;
    }

    /// <summary>Gets a value that tells whether the string was written as a hexadecimal string.</summary>
    public bool IsHex { get; }

    /// <summary>Gets the decoded bytes. They are not text: see spec 31 FR-IMP-026 for text strings.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>Gets the bytes as memory, for a consumer that keeps them past the call.</summary>
    public ReadOnlyMemory<byte> Memory => _bytes;

    /// <summary>Gets the number of bytes.</summary>
    public int Length => _bytes.Length;

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.String;

    /// <summary>Makes a string from a copy of bytes.</summary>
    /// <param name="bytes">The decoded bytes.</param>
    /// <param name="isHex">Whether the source wrote a hexadecimal string.</param>
    /// <returns>The string.</returns>
    public static PdfString Create(ReadOnlySpan<byte> bytes, bool isHex)
    {
        return new PdfString(bytes.ToArray(), isHex);
    }

    /// <summary>Makes a string that takes over an array, without copying it: the caller must not use or change the array afterwards.</summary>
    /// <param name="bytes">The decoded bytes, owned by the string from now on.</param>
    /// <param name="isHex">Whether the source wrote a hexadecimal string.</param>
    /// <returns>The string.</returns>
    public static PdfString FromOwnedArray(byte[] bytes, bool isHex)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return new PdfString(bytes, isHex);
    }

    /// <summary>Copies the bytes.</summary>
    /// <returns>A new array.</returns>
    public byte[] ToArray()
    {
        return _bytes.AsSpan().ToArray();
    }

    /// <summary>Tells whether the string has exactly the given bytes.</summary>
    /// <param name="bytes">The bytes to compare with.</param>
    /// <returns><see langword="true"/> when they are equal; the hexadecimal flag is not compared.</returns>
    public bool BytesEqual(ReadOnlySpan<byte> bytes)
    {
        return bytes.SequenceEqual(_bytes);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return "(string, " + Length.ToString(CultureInfo.InvariantCulture) + " bytes)";
    }
}

/// <summary>An array (ISO 32000-2 section 7.3.6): a fixed sequence of values, possibly of different kinds.</summary>
internal sealed class PdfArray : PdfObject
{
    private readonly PdfObject[] _items;

    private PdfArray(PdfObject[] items)
    {
        _items = items;
    }

    /// <summary>Gets the empty array.</summary>
    public static PdfArray Empty { get; } = new([]);

    /// <summary>Gets the number of elements.</summary>
    public int Count => _items.Length;

    /// <summary>Gets the elements, in order.</summary>
    public ReadOnlySpan<PdfObject> Items => _items;

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Array;

    /// <summary>Gets an element.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <returns>The element, or <see langword="null"/> when the index is outside the array; damaged files have arrays that are shorter than a consumer expects, so this does not throw.</returns>
    public PdfObject? this[int index] => (uint)index < (uint)_items.Length ? _items[index] : null;

    /// <summary>Makes an array from a copy of values.</summary>
    /// <param name="items">The elements.</param>
    /// <returns>The array.</returns>
    /// <exception cref="ArgumentException">An element is <see langword="null"/>; the PDF null is <see cref="PdfNull.Instance"/>.</exception>
    public static PdfArray Create(ReadOnlySpan<PdfObject> items)
    {
        return items.IsEmpty ? Empty : FromOwnedArray(items.ToArray());
    }

    /// <summary>Makes an array that takes over an array, without copying it: the caller must not use or change the array afterwards.</summary>
    /// <param name="items">The elements, owned by the array from now on.</param>
    /// <returns>The array.</returns>
    /// <exception cref="ArgumentException">An element is <see langword="null"/>.</exception>
    public static PdfArray FromOwnedArray(PdfObject[] items)
    {
        ArgumentNullException.ThrowIfNull(items);
        foreach (PdfObject item in items)
        {
            if (item is null)
            {
                throw new ArgumentException("An element of an array is null; the PDF null is PdfNull.Instance.", nameof(items));
            }
        }

        return items.Length == 0 ? Empty : new PdfArray(items);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return "[" + Count.ToString(CultureInfo.InvariantCulture) + " elements]";
    }
}

/// <summary>
/// A stream (ISO 32000-2 section 7.3.8): its dictionary and where its data is. The data is not held here: it stays in the file as a range
/// (spec 31 FR-IMP-031) that the object store turns into a read of the blob store, so a stream object costs the same whatever its size.
/// </summary>
internal sealed class PdfStream : PdfObject
{
    /// <summary>Initializes a stream.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="dataOffset">The offset in the file of the first byte of the data, after the <c>stream</c> keyword and its end of line.</param>
    /// <param name="dataLength">The number of bytes of encoded data, after any correction of <c>/Length</c>.</param>
    /// <param name="reference">The number and generation of the stream object, which the keys of an encrypted document need; <see langword="null"/> for a stream that was not read from a file.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dataOffset"/> or <paramref name="dataLength"/> is negative, or their sum overflows.</exception>
    public PdfStream(PdfDictionary dictionary, long dataOffset, long dataLength, PdfReference? reference = null)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentOutOfRangeException.ThrowIfNegative(dataOffset);
        ArgumentOutOfRangeException.ThrowIfNegative(dataLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dataLength, long.MaxValue - dataOffset);
        Dictionary = dictionary;
        DataOffset = dataOffset;
        DataLength = dataLength;
        Reference = reference;
    }

    /// <summary>Gets the stream dictionary.</summary>
    public PdfDictionary Dictionary { get; }

    /// <summary>Gets the offset in the file of the first byte of the encoded data.</summary>
    public long DataOffset { get; }

    /// <summary>Gets the number of bytes of encoded data.</summary>
    public long DataLength { get; }

    /// <summary>Gets the number and generation of the object, or <see langword="null"/> for a stream that was not read from a file.</summary>
    public PdfReference? Reference { get; }

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Stream;

    /// <inheritdoc />
    public override string ToString()
    {
        return "stream, " + DataLength.ToString(CultureInfo.InvariantCulture) + " bytes";
    }
}

/// <summary>
/// An indirect reference <c>N G R</c> (ISO 32000-2 section 7.3.10): the number and the generation of another object. Two references are equal when both
/// numbers are, so a reference works as the key of a cache.
/// </summary>
internal sealed class PdfReference : PdfObject, IEquatable<PdfReference>
{
    /// <summary>Initializes a reference.</summary>
    /// <param name="objectNumber">The object number.</param>
    /// <param name="generation">The generation number.</param>
    /// <exception cref="ArgumentOutOfRangeException">A number is negative.</exception>
    public PdfReference(int objectNumber, int generation)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(objectNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        ObjectNumber = objectNumber;
        Generation = generation;
    }

    /// <summary>Gets the object number.</summary>
    public int ObjectNumber { get; }

    /// <summary>Gets the generation number.</summary>
    public int Generation { get; }

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Reference;

    /// <inheritdoc />
    public bool Equals(PdfReference? other)
    {
        return other is not null && other.ObjectNumber == ObjectNumber && other.Generation == Generation;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as PdfReference);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(ObjectNumber, Generation);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return ObjectNumber.ToString(CultureInfo.InvariantCulture) + " " + Generation.ToString(CultureInfo.InvariantCulture) + " R";
    }
}
