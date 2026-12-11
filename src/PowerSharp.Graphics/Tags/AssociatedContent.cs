// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;

namespace PowerSharp.Graphics.Tags;

/// <summary>
/// One payload that a <see cref="StructureTag"/> carries besides its attributes: a media type, the bytes and an optional name
/// (spec 03 section 4.8, FR-DLS-101). The typical payload is the MathML of a <see cref="StructureRole.Formula"/>, with the media type
/// <see cref="MathMlMediaType"/>.
/// </summary>
/// <remarks>
/// <para>
/// PDF 2.0 export writes each item as an associated file of the structure element and HTML export inlines MathML; backends without
/// structure tags ignore it. The item owns a private copy of its bytes, so it is immutable and may be shared between threads.
/// </para>
/// <para>
/// The media type is validated when the item is created: exactly <c>type "/" subtype</c> with the restricted names of RFC 6838
/// section 4.2 (1 to 127 characters each, the first an ASCII letter or digit, the others ASCII letters, digits or one of
/// <c>! # $ &amp; - ^ _ . +</c>). Parameters such as <c>; charset=utf-8</c> are not part of the syntax checked here and are rejected, so the text
/// is the same in every backend. It is kept as given and compared ordinally. Sizes are checked against limits by the display-list builder
/// when the tag is added, not here.
/// </para>
/// <para>Two items are equal when their media types, names and bytes are equal. Equal items have equal hash codes.</para>
/// </remarks>
public sealed class AssociatedContent : IEquatable<AssociatedContent>
{
    /// <summary>The media type of MathML content, <c>application/mathml+xml</c> (W3C MathML Core, RFC 7303).</summary>
    public const string MathMlMediaType = "application/mathml+xml";

    /// <summary>The longest name part of a media type (the type or the subtype) in characters (RFC 6838 section 4.2).</summary>
    public const int MaxMediaTypeNameLength = 127;

    private static readonly UTF8Encoding s_strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] _bytes;

    private AssociatedContent(string mediaType, byte[] bytes, string? name)
    {
        MediaType = mediaType;
        _bytes = bytes;
        Name = name;
    }

    /// <summary>Gets the media type of the bytes, for example <c>application/mathml+xml</c>, as given.</summary>
    public string MediaType { get; }

    /// <summary>Gets the bytes of the payload. The memory is owned by the item and must not be written to.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>Gets the length of the payload in bytes.</summary>
    public int Length => _bytes.Length;

    /// <summary>
    /// Gets the name of the payload, for example the file name of an associated file of a PDF structure element, or <see langword="null"/>
    /// when it has none.
    /// </summary>
    public string? Name { get; }

    /// <summary>Tells whether a text is a media type with the syntax of RFC 6838 section 4.2: <c>type "/" subtype</c>, without parameters.</summary>
    /// <param name="mediaType">The text; it is not trimmed.</param>
    /// <returns><see langword="true"/> when the text has the syntax; <see langword="false"/> for <see langword="null"/>, the empty text and anything else.</returns>
    public static bool IsValidMediaType(string? mediaType)
    {
        if (string.IsNullOrEmpty(mediaType))
        {
            return false;
        }

        int slash = mediaType.IndexOf('/', StringComparison.Ordinal);
        if (slash < 0)
        {
            return false;
        }

        return IsRestrictedName(mediaType.AsSpan(0, slash)) && IsRestrictedName(mediaType.AsSpan(slash + 1));
    }

    /// <summary>Tells whether two items are equal.</summary>
    /// <param name="left">The first item, or <see langword="null"/>.</param>
    /// <param name="right">The second item, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or equal.</returns>
    public static bool operator ==(AssociatedContent? left, AssociatedContent? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two items differ.</summary>
    /// <param name="left">The first item, or <see langword="null"/>.</param>
    /// <param name="right">The second item, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the items are not equal.</returns>
    public static bool operator !=(AssociatedContent? left, AssociatedContent? right)
    {
        return !(left == right);
    }

    /// <summary>Creates an item from bytes; the bytes are copied.</summary>
    /// <param name="mediaType">The media type, <c>type/subtype</c> without parameters (see <see cref="IsValidMediaType"/>).</param>
    /// <param name="bytes">The payload; it may be empty.</param>
    /// <param name="name">The name of the payload, or <see langword="null"/>. It must not be empty or contain a control character.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mediaType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="mediaType"/> is not a valid media type, or <paramref name="name"/> is empty or contains a control character.
    /// </exception>
    public static AssociatedContent Create(string mediaType, ReadOnlySpan<byte> bytes, string? name = null)
    {
        Validate(mediaType, name);
        return new AssociatedContent(mediaType, bytes.ToArray(), name);
    }

    /// <summary>Creates an item from text, which is encoded as UTF-8 without a byte order mark.</summary>
    /// <param name="mediaType">The media type, <c>type/subtype</c> without parameters (see <see cref="IsValidMediaType"/>), for example <see cref="MathMlMediaType"/>.</param>
    /// <param name="text">The text of the payload; it may be empty.</param>
    /// <param name="name">The name of the payload, or <see langword="null"/>. It must not be empty or contain a control character.</param>
    /// <returns>The item.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mediaType"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="mediaType"/> is not a valid media type, <paramref name="name"/> is empty or contains a control character, or
    /// <paramref name="text"/> has an unpaired surrogate and so has no UTF-8 form (<see cref="EncoderFallbackException"/>).
    /// </exception>
    public static AssociatedContent CreateText(string mediaType, string text, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        Validate(mediaType, name);
        return new AssociatedContent(mediaType, s_strictUtf8.GetBytes(text), name);
    }

    /// <summary>Tells whether another item has the same media type, name and bytes; text compares ordinally.</summary>
    /// <param name="other">The other item, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the items are equal.</returns>
    public bool Equals(AssociatedContent? other)
    {
        if (other is null)
        {
            return false;
        }

        return ReferenceEquals(this, other)
            || (string.Equals(MediaType, other.MediaType, StringComparison.Ordinal)
                && string.Equals(Name, other.Name, StringComparison.Ordinal)
                && _bytes.AsSpan().SequenceEqual(other._bytes));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is AssociatedContent other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(MediaType, StringComparer.Ordinal);
        hash.Add(Name, StringComparer.Ordinal);
        hash.AddBytes(_bytes);
        return hash.ToHashCode();
    }

    /// <summary>Formats the media type, the name and the length with the invariant culture, for debugging; the bytes are not shown.</summary>
    /// <returns>For example <c>AssociatedContent application/mathml+xml, 214 bytes</c>.</returns>
    public override string ToString()
    {
        string name = Name is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" \"{Name}\"");
        return string.Create(CultureInfo.InvariantCulture, $"AssociatedContent {MediaType}{name}, {_bytes.Length} bytes");
    }

    private static void Validate(string mediaType, string? name)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        if (!IsValidMediaType(mediaType))
        {
            throw new ArgumentException(
                "The media type must have the syntax type/subtype of RFC 6838 section 4.2 (ASCII letters, digits and ! # $ & - ^ _ . + , at most 127 characters on each side) and no parameters.",
                nameof(mediaType));
        }

        if (name is null)
        {
            return;
        }

        if (name.Length == 0)
        {
            throw new ArgumentException("The name is empty; pass null when the content has no name.", nameof(name));
        }

        foreach (char c in name)
        {
            if (char.IsControl(c))
            {
                throw new ArgumentException("The name must not contain a control character.", nameof(name));
            }
        }
    }

    // restricted-name = restricted-name-first *126restricted-name-chars (RFC 6838 section 4.2).
    private static bool IsRestrictedName(ReadOnlySpan<char> name)
    {
        if (name.Length is 0 or > MaxMediaTypeNameLength || !IsAsciiLetterOrDigit(name[0]))
        {
            return false;
        }

        foreach (char c in name[1..])
        {
            if (!IsAsciiLetterOrDigit(c) && c is not ('!' or '#' or '$' or '&' or '-' or '^' or '_' or '.' or '+'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsAsciiLetterOrDigit(char c)
    {
        return char.IsAsciiLetterOrDigit(c);
    }
}
