// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Unicode;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// A PDF name object (ISO 32000-2 section 7.3.5, spec 31 FR-IMP-024): a sequence of bytes, without the solidus and with the <c>#xx</c> escapes decoded.
/// </summary>
/// <remarks>
/// <para>
/// Names are compared byte-wise: two names are equal when their bytes are equal, whatever text encoding a producer meant (the standard recommends UTF-8
/// but does not require it). The names of one document are interned by a <see cref="PdfNameTable"/>, so inside a document two equal names are the same
/// object and <see cref="object.ReferenceEquals(object?, object?)"/> is enough; <see cref="Equals(PdfName?)"/> also works across tables, with a reference check
/// first. The type is immutable.
/// </para>
/// <para><see cref="Text"/> is for messages and diagnostics only: it reads the bytes as UTF-8 when they are valid UTF-8 and as Latin-1 otherwise.</para>
/// </remarks>
internal sealed class PdfName : PdfObject, IEquatable<PdfName>
{
    private readonly byte[] _bytes;
    private string? _text;
    private int _hash;

    // Only a PdfNameTable creates names, so that equal names are shared; it passes an array that nobody else holds.
    internal PdfName(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <inheritdoc />
    public override PdfObjectKind Kind => PdfObjectKind.Name;

    /// <summary>Gets the decoded bytes of the name, without the solidus.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>Gets the number of decoded bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>Gets the name as text for messages: UTF-8 when the bytes are valid UTF-8, otherwise Latin-1; the solidus is not included.</summary>
    public string Text => _text ??= Utf8.IsValid(_bytes) ? Encoding.UTF8.GetString(_bytes) : Encoding.Latin1.GetString(_bytes);

    /// <summary>Tells whether the name has exactly the given bytes.</summary>
    /// <param name="bytes">The bytes to compare with, decoded and without the solidus.</param>
    /// <returns><see langword="true"/> when the bytes are equal.</returns>
    public bool Equals(ReadOnlySpan<byte> bytes)
    {
        return bytes.SequenceEqual(_bytes);
    }

    /// <summary>Tells whether the name equals another name byte by byte.</summary>
    /// <param name="other">The other name.</param>
    /// <returns><see langword="true"/> when both have the same bytes.</returns>
    public bool Equals(PdfName? other)
    {
        return ReferenceEquals(this, other) || (other is not null && _bytes.AsSpan().SequenceEqual(other._bytes));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as PdfName);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        int hash = _hash;
        if (hash == 0)
        {
            hash = HashOf(_bytes);
            _hash = hash;
        }

        return hash;
    }

    /// <summary>Returns the name in PDF notation for messages: a solidus and <see cref="Text"/>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return "/" + Text;
    }

    // The hash is seeded per process (HashCode), so that names chosen by the author of a PDF cannot be made to collide on purpose; it never reaches an output.
    internal static int HashOf(ReadOnlySpan<byte> bytes)
    {
        var hash = default(HashCode);
        hash.AddBytes(bytes);
        int value = hash.ToHashCode();
        return value == 0 ? 1 : value;
    }
}
