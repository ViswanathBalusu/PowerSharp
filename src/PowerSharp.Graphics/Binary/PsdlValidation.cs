// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Binary;

/// <summary>The error classes of docs/formats/psdl.md section 9.2 that the managed decoder reports in the message of its exception.</summary>
internal enum PsdlErrorClass
{
    /// <summary>The bytes violate the format document.</summary>
    Malformed,

    /// <summary>The major version is not the one the decoder reads.</summary>
    UnsupportedVersion,

    /// <summary>The file is valid for its minor version but uses something that this decoder does not know or cannot represent.</summary>
    Unsupported,

    /// <summary>A size computation overflows, or a count exceeds a limit of section 9.4.</summary>
    Limit,
}

/// <summary>
/// The bounds-checked reads and the field checks of the PSDL decoder (docs/formats/psdl.md sections 3 and 9). Every read checks its offset
/// and length against the buffer before it touches a byte, so damaged input never reads past the buffer, and every check that fails throws
/// <see cref="InvalidDataException"/> with the error class and the absolute byte offset of the field in its message.
/// </summary>
internal readonly ref struct PsdlValidation
{
    private readonly ReadOnlySpan<byte> _bytes;

    /// <summary>Creates the reader of a file.</summary>
    /// <param name="bytes">The whole file.</param>
    /// <param name="fileMinor">The minor version of the file, which decides whether an unknown value is malformed or unsupported.</param>
    internal PsdlValidation(ReadOnlySpan<byte> bytes, ushort fileMinor)
    {
        _bytes = bytes;
        FileMinor = fileMinor;
    }

    /// <summary>Gets the length of the file in bytes.</summary>
    internal int Length => _bytes.Length;

    /// <summary>Gets the minor version of the file.</summary>
    internal ushort FileMinor { get; }

    /// <summary>
    /// Gets the class of an enumeration value, opcode or flag bit that this decoder does not know: unsupported when the file is of a newer
    /// minor version than the decoder, which may have defined it, and malformed otherwise (docs/formats/psdl.md section 11).
    /// </summary>
    internal PsdlErrorClass UnknownValueClass => FileMinor > PsdlWriter.MinorVersion ? PsdlErrorClass.Unsupported : PsdlErrorClass.Malformed;

    /// <summary>Creates the exception of a violation.</summary>
    /// <param name="errorClass">The error class.</param>
    /// <param name="offset">The absolute byte offset of the field that violates the format.</param>
    /// <param name="message">What is wrong, as a clause that completes the message.</param>
    /// <returns>The exception to throw.</returns>
    internal static InvalidDataException Error(PsdlErrorClass errorClass, long offset, string message)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"PSDL {ClassName(errorClass)} at byte offset {offset}: {message}."));
    }

    /// <summary>Gets bytes of the file after checking that they lie inside it.</summary>
    /// <param name="offset">The absolute offset of the first byte.</param>
    /// <param name="length">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    internal ReadOnlySpan<byte> Slice(long offset, long length)
    {
        if (offset < 0 || length < 0 || offset > _bytes.Length || length > _bytes.Length - offset)
        {
            throw Error(PsdlErrorClass.Malformed, Math.Clamp(offset, 0, _bytes.Length), "a field runs past the end of the file");
        }

        return _bytes.Slice((int)offset, (int)length);
    }

    internal byte U8(long offset)
    {
        return Slice(offset, 1)[0];
    }

    internal ushort U16(long offset)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(Slice(offset, 2));
    }

    internal uint U32(long offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(Slice(offset, 4));
    }

    internal ulong U64(long offset)
    {
        return BinaryPrimitives.ReadUInt64LittleEndian(Slice(offset, 8));
    }

    internal int I32(long offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(Slice(offset, 4));
    }

    /// <summary>Reads an <c>f32</c>, which is finite (section 3.1); <c>-0</c> is kept.</summary>
    internal float F32(long offset, string field)
    {
        float value = BinaryPrimitives.ReadSingleLittleEndian(Slice(offset, 4));
        if (!float.IsFinite(value))
        {
            throw Error(PsdlErrorClass.Malformed, offset, field + " is NaN or infinite");
        }

        return value;
    }

    /// <summary>Reads an <c>f32</c> that is finite and at least 0.</summary>
    internal float NonNegative(long offset, string field)
    {
        float value = F32(offset, field);
        if (value < 0f)
        {
            throw Error(PsdlErrorClass.Malformed, offset, string.Create(CultureInfo.InvariantCulture, $"{field} is {value}, below 0"));
        }

        return value;
    }

    /// <summary>Reads an <c>f32</c> in [0, 1].</summary>
    internal float Unit(long offset, string field)
    {
        float value = F32(offset, field);
        if (!(value >= 0f && value <= 1f))
        {
            throw Error(PsdlErrorClass.Malformed, offset, string.Create(CultureInfo.InvariantCulture, $"{field} is {value}, outside [0, 1]"));
        }

        return value;
    }

    /// <summary>Reads a <c>bool</c>: a byte that is 0 or 1.</summary>
    internal bool Bool(long offset, string field)
    {
        byte value = U8(offset);
        if (value > 1)
        {
            throw Error(PsdlErrorClass.Malformed, offset, string.Create(CultureInfo.InvariantCulture, $"{field} is {value}; a bool is 0 or 1"));
        }

        return value == 1;
    }

    /// <summary>Reads an <c>enum</c> byte whose defined values in the newest minor version that the decoder knows are 0 to <paramref name="max"/>, or <paramref name="min"/> to <paramref name="max"/>.</summary>
    internal byte Enum(long offset, int max, string type, int min = 0)
    {
        byte value = U8(offset);
        if (value < min || value > max)
        {
            throw Error(UnknownValueClass, offset, string.Create(CultureInfo.InvariantCulture, $"{value} is not a {type} value of format version 1.{PsdlWriter.MinorVersion}"));
        }

        return value;
    }

    /// <summary>Requires that a reserved or unused field is 0.</summary>
    internal void Zero(long offset, int length, string field)
    {
        ReadOnlySpan<byte> bytes = Slice(offset, length);
        int nonZero = bytes.IndexOfAnyExcept((byte)0);
        if (nonZero >= 0)
        {
            throw Error(PsdlErrorClass.Malformed, offset + nonZero, field + " is not 0");
        }
    }

    /// <summary>Reads a <c>u32</c> that is at most <see cref="int.MaxValue"/>.</summary>
    internal int Int31(long offset, string field)
    {
        uint value = U32(offset);
        if (value > int.MaxValue)
        {
            throw Error(PsdlErrorClass.Malformed, offset, string.Create(CultureInfo.InvariantCulture, $"{field} is {value}, above {int.MaxValue}"));
        }

        return (int)value;
    }

    /// <summary>Reads an <c>index</c> that must name an entry of a table.</summary>
    internal int Index(long offset, int count, string table)
    {
        uint value = U32(offset);
        if (value >= (uint)count)
        {
            throw Error(
                PsdlErrorClass.Malformed,
                offset,
                value == PsdlSectionWriter.None
                    ? "the index is NONE, which this field does not allow"
                    : string.Create(CultureInfo.InvariantCulture, $"the index {value} is not less than the {count} entries of {table}"));
        }

        return (int)value;
    }

    /// <summary>Reads an <c>index</c> that names an entry of a table or is NONE.</summary>
    internal int? OptionalIndex(long offset, int count, string table)
    {
        return U32(offset) == PsdlSectionWriter.None ? null : Index(offset, count, table);
    }

    internal PointF Point(long offset, string field)
    {
        return new PointF(F32(offset, field), F32(offset + 4, field));
    }

    internal RectangleF Rect(long offset, string field)
    {
        return new RectangleF(F32(offset, field), F32(offset + 4, field), F32(offset + 8, field), F32(offset + 12, field));
    }

    /// <summary>Reads a <c>rect</c> whose width and height are at least 0.</summary>
    internal RectangleF SizedRect(long offset, string field)
    {
        return new RectangleF(F32(offset, field), F32(offset + 4, field), NonNegative(offset + 8, field + " width"), NonNegative(offset + 12, field + " height"));
    }

    internal ColorF Color(long offset, string field)
    {
        return new ColorF(F32(offset, field), F32(offset + 4, field), F32(offset + 8, field), F32(offset + 12, field));
    }

    internal Matrix3x2 Matrix(long offset, string field)
    {
        return new Matrix3x2(
            F32(offset, field),
            F32(offset + 4, field),
            F32(offset + 8, field),
            F32(offset + 12, field),
            F32(offset + 16, field),
            F32(offset + 20, field));
    }

    private static string ClassName(PsdlErrorClass errorClass)
    {
        return errorClass switch
        {
            PsdlErrorClass.Malformed => "Malformed",
            PsdlErrorClass.UnsupportedVersion => "UnsupportedVersion",
            PsdlErrorClass.Unsupported => "Unsupported",
            _ => "Limit",
        };
    }
}

/// <summary>
/// The text of a decoder message, formatted with the invariant culture whatever the culture of the thread, so that the messages are the
/// same on every machine.
/// </summary>
[InterpolatedStringHandler]
internal ref struct PsdlMessage
{
    private DefaultInterpolatedStringHandler _inner;

    public PsdlMessage(int literalLength, int formattedCount)
    {
        _inner = new DefaultInterpolatedStringHandler(literalLength, formattedCount, CultureInfo.InvariantCulture);
    }

    public void AppendLiteral(string value)
    {
        _inner.AppendLiteral(value);
    }

    public void AppendFormatted<T>(T value)
    {
        _inner.AppendFormatted(value);
    }

    public void AppendFormatted<T>(T value, string? format)
    {
        _inner.AppendFormatted(value, format);
    }

    /// <summary>Gets the text and releases the buffer.</summary>
    /// <returns>The message.</returns>
    public string ToStringAndClear()
    {
        return _inner.ToStringAndClear();
    }
}

/// <summary>A section of a PSDL file as its table entry and array header give it (docs/formats/psdl.md sections 2.2 and 2.4).</summary>
/// <param name="Present">Whether the file has the section; an absent section is an empty array.</param>
/// <param name="HeaderOffset">The absolute offset of the array header (its count field); 0 when absent.</param>
/// <param name="Count">The number of records.</param>
/// <param name="Stride">The number of bytes of one record.</param>
internal readonly record struct PsdlSection(bool Present, long HeaderOffset, int Count, int Stride)
{
    /// <summary>Gets the absolute offset of a record.</summary>
    /// <param name="index">The record index, less than <see cref="Count"/>.</param>
    /// <returns>The offset of its first byte.</returns>
    internal long Record(long index)
    {
        return HeaderOffset + PsdlSectionWriter.ArrayHeaderLength + (index * Stride);
    }
}
