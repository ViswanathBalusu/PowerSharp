// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The name of a part of an Open Packaging Conventions package, such as <c>/ppt/slides/slide1.xml</c> (ECMA-376-2:2021 clause 9.1.1,
/// FR-PKG-100 to FR-PKG-103 and FR-PKG-110). A value is always valid and in canonical form; the only invalid value is <c>default</c>, which
/// reads as the empty string and equals no parsed name.
/// </summary>
/// <remarks>
/// <para>
/// The syntax is the grammar of the standard, which builds on RFC 3986 and RFC 3987: the name starts with <c>/</c> and has one or more
/// non-empty segments separated by <c>/</c>; it does not end with <c>/</c>; no segment ends with a dot (so none is <c>.</c> or <c>..</c>);
/// and every character is an RFC 3986 <c>pchar</c> (letters, digits, <c>- . _ ~ ! $ &amp; ' ( ) * + , ; = : @</c>), a percent-encoded
/// octet, or a non-ASCII RFC 3987 <c>ucschar</c>. A percent-encoded slash or backslash and a percent-encoded unreserved character are
/// not allowed (FR-PKG-101), and the canonical form has at most 1,024 characters (FR-PKG-110).
/// </para>
/// <para>
/// The canonical form (<see cref="Value"/>) is the text with every non-ASCII character replaced by the percent-encoding of its UTF-8
/// bytes in uppercase hexadecimal, and the hexadecimal digits of the percent-encoded octets already in the text turned to uppercase; every
/// other character is kept as written, including the case of letters. It is the name of the item in the ZIP archive without the
/// leading slash (FR-PKG-102). Two names are the same part when their canonical forms are equal up to the case of ASCII letters
/// (FR-PKG-103); <see cref="Equals(PartName)"/>, <see cref="GetHashCode"/> and <see cref="CompareTo(PartName)"/> use that rule. The
/// canonical form contains ASCII characters only, so these members compare and hash without allocating.
/// </para>
/// </remarks>
public readonly partial record struct PartName : IComparable<PartName>
{
    // The longest canonical form that is accepted, in characters (FR-PKG-110). The parser works on a buffer of this size.
    internal const int MaxLength = 1024;

    private const string HexDigits = "0123456789ABCDEF";

    private readonly string? _value;

    private PartName(string value)
    {
        _value = value;
    }

    /// <summary>Gets the canonical form of the name, for example <c>/ppt/slides/slide1.xml</c>; the empty string for <c>default</c>.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>
    /// Gets the extension of the last segment: the ASCII letters of the text after its last dot turned to lowercase, without the dot, or the
    /// empty string when the last segment has no dot. For <c>/_rels/.rels</c> it is <c>rels</c>.
    /// </summary>
    public string Extension
    {
        get
        {
            string value = Value;
            int dot = value.LastIndexOf('.');
            if (dot < 0 || dot < value.LastIndexOf('/'))
            {
                return string.Empty;
            }

            // The last segment does not end with a dot, so the text after the last dot is not empty. The canonical form is ASCII only.
            return string.Create(value.Length - dot - 1, (Text: value, Start: dot + 1), static (span, state) =>
            {
                for (int i = 0; i < span.Length; i++)
                {
                    char c = state.Text[state.Start + i];
                    span[i] = char.IsAsciiLetterUpper(c) ? (char)(c + ('a' - 'A')) : c;
                }
            });
        }
    }

    /// <summary>
    /// Parses a part name (FR-PKG-100): checks every syntax rule and returns the name in canonical form.
    /// </summary>
    /// <param name="value">The text, such as <c>/ppt/slides/slide1.xml</c> or <c>/docProps/caf%C3%A9.xml</c>. Non-ASCII characters are allowed and are percent-encoded in the result.</param>
    /// <returns>The name. A text that is already in canonical form is not copied: the name holds <paramref name="value"/> itself.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="value"/> is not a valid part name.</exception>
    public static PartName Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (TryParse(value, out PartName name, out PartNameError error))
        {
            return name;
        }

        throw new FormatException("The text is not a valid part name: " + Describe(error));
    }

    /// <summary>
    /// Tries to parse a part name (FR-PKG-100). The text is read once and never beyond its length; its length is checked before anything is
    /// allocated, so hostile input costs at most one string of 1,024 characters.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <param name="name">The name in canonical form, or <c>default</c> when the text is not a valid part name.</param>
    /// <param name="error">The first rule that the text breaks, or <see cref="PartNameError.None"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is a valid part name.</returns>
    public static bool TryParse(ReadOnlySpan<char> value, out PartName name, out PartNameError error)
    {
        error = Scan(value, out int length, out bool rewrite);
        if (error != PartNameError.None)
        {
            name = default;
            return false;
        }

        name = new PartName(rewrite ? BuildCanonical(value, length) : new string(value));
        return true;
    }

    /// <summary>
    /// Tries to parse a part name from a string (FR-PKG-100). A text that is already in canonical form is not copied: the name holds
    /// <paramref name="value"/> itself, so parsing a canonical ASCII name allocates nothing (NFR-PKG-008).
    /// </summary>
    /// <param name="value">The text, or <see langword="null"/>, which is reported as <see cref="PartNameError.Empty"/>.</param>
    /// <param name="name">The name in canonical form, or <c>default</c> when the text is not a valid part name.</param>
    /// <param name="error">The first rule that the text breaks, or <see cref="PartNameError.None"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is a valid part name.</returns>
    public static bool TryParse(string? value, out PartName name, out PartNameError error)
    {
        if (value is null)
        {
            name = default;
            error = PartNameError.Empty;
            return false;
        }

        error = Scan(value, out int length, out bool rewrite);
        if (error != PartNameError.None)
        {
            name = default;
            return false;
        }

        name = new PartName(rewrite ? BuildCanonical(value, length) : value);
        return true;
    }

    /// <summary>
    /// Tells whether another name is the same part: the canonical forms are equal up to the case of ASCII letters (FR-PKG-103).
    /// </summary>
    /// <param name="other">The other name.</param>
    /// <returns><see langword="true"/> when both names denote the same part.</returns>
    public bool Equals(PartName other)
    {
        // The canonical form is ASCII only, so the ordinal ignore-case comparison is the ASCII case-insensitive one on every platform.
        return string.Equals(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Gets a hash code that is equal for names that differ only in the case of ASCII letters. It is the same in every process (FNV-1a over
    /// the lowercased ASCII letters of the canonical form), so hash-ordered output of names does not change between runs.
    /// </summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        unchecked
        {
            uint hash = 2166136261;
            foreach (char c in Value)
            {
                hash = (hash ^ (char.IsAsciiLetterUpper(c) ? (uint)(c + ('a' - 'A')) : c)) * 16777619;
            }

            return (int)hash;
        }
    }

    /// <summary>
    /// Orders two names by their canonical forms, compared ordinally with the letters <c>a</c> to <c>z</c> treated as <c>A</c> to <c>Z</c>
    /// (so that names that are equal compare as zero). In that order the underscore (0x5F) comes after every letter.
    /// </summary>
    /// <param name="other">The name to compare with.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    public int CompareTo(PartName other)
    {
        return string.Compare(Value, other.Value, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Tells whether a name sorts before another (<see cref="CompareTo(PartName)"/> is negative).</summary>
    /// <param name="left">The first name.</param>
    /// <param name="right">The second name.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> sorts first.</returns>
    public static bool operator <(PartName left, PartName right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Tells whether a name sorts before another or is the same part.</summary>
    /// <param name="left">The first name.</param>
    /// <param name="right">The second name.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> does not sort after <paramref name="right"/>.</returns>
    public static bool operator <=(PartName left, PartName right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Tells whether a name sorts after another.</summary>
    /// <param name="left">The first name.</param>
    /// <param name="right">The second name.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> sorts last.</returns>
    public static bool operator >(PartName left, PartName right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Tells whether a name sorts after another or is the same part.</summary>
    /// <param name="left">The first name.</param>
    /// <param name="right">The second name.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> does not sort before <paramref name="right"/>.</returns>
    public static bool operator >=(PartName left, PartName right)
    {
        return left.CompareTo(right) >= 0;
    }

    /// <summary>Gets the canonical form of the name.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString()
    {
        return Value;
    }

    // Reads the text once from left to right and decides whether it is a part name. The canonical length comes out as soon as the text is valid;
    // `rewrite` says that the canonical form differs from the text (a non-ASCII character or a lowercase hexadecimal digit of an escape).
    private static PartNameError Scan(ReadOnlySpan<char> text, out int canonicalLength, out bool rewrite)
    {
        canonicalLength = 0;
        rewrite = false;
        if (text.IsEmpty)
        {
            return PartNameError.Empty;
        }

        // The canonical form is never shorter than the text, so a longer text is too long without being read.
        if (text.Length > MaxLength)
        {
            return PartNameError.TooLong;
        }

        if (text[0] != '/')
        {
            return PartNameError.MissingLeadingSlash;
        }

        int length = 1;
        int segmentStart = 1;
        for (int i = 1; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '/')
            {
                if (i == segmentStart)
                {
                    return PartNameError.EmptySegment;
                }

                if (text[i - 1] == '.')
                {
                    return PartNameError.SegmentEndsWithDot;
                }

                segmentStart = i + 1;
                length++;
            }
            else if (IsAsciiPathCharacter(c))
            {
                length++;
            }
            else if (c == '%')
            {
                if (i + 2 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]) || !char.IsAsciiHexDigit(text[i + 2]))
                {
                    return PartNameError.InvalidPercentEncoding;
                }

                int octet = (HexValue(text[i + 1]) << 4) | HexValue(text[i + 2]);
                if (octet is '/' or '\\')
                {
                    return PartNameError.EncodedSeparator;
                }

                if (octet < 0x80 && IsUnreserved((char)octet))
                {
                    return PartNameError.EncodedUnreservedCharacter;
                }

                rewrite |= char.IsAsciiLetterLower(text[i + 1]) || char.IsAsciiLetterLower(text[i + 2]);
                length += 3;
                i += 2;
            }
            else if (c >= 0x80)
            {
                int codePoint = c;
                if (char.IsHighSurrogate(c))
                {
                    if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                    {
                        return PartNameError.InvalidCharacter;
                    }

                    codePoint = char.ConvertToUtf32(c, text[i + 1]);
                    i++;
                }
                else if (char.IsLowSurrogate(c))
                {
                    return PartNameError.InvalidCharacter;
                }

                if (!IsUcsChar(codePoint))
                {
                    return PartNameError.InvalidCharacter;
                }

                // Every UTF-8 byte becomes three characters: the percent sign and two digits.
                length += 3 * Utf8Length(codePoint);
                rewrite = true;
            }
            else
            {
                return PartNameError.InvalidCharacter;
            }
        }

        if (segmentStart == text.Length)
        {
            return PartNameError.TrailingSlash;
        }

        if (text[^1] == '.')
        {
            return PartNameError.SegmentEndsWithDot;
        }

        if (length > MaxLength)
        {
            return PartNameError.TooLong;
        }

        canonicalLength = length;
        return PartNameError.None;
    }

    // Builds the canonical form of a text that Scan accepted; `length` is the canonical length that Scan computed, at most MaxLength.
    private static string BuildCanonical(ReadOnlySpan<char> text, int length)
    {
        Span<char> buffer = stackalloc char[MaxLength];
        Span<byte> utf8 = stackalloc byte[4];
        int written = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '%')
            {
                buffer[written++] = '%';
                buffer[written++] = char.ToUpperInvariant(text[i + 1]);
                buffer[written++] = char.ToUpperInvariant(text[i + 2]);
                i += 2;
            }
            else if (c < 0x80)
            {
                buffer[written++] = c;
            }
            else
            {
                Rune rune;
                if (char.IsHighSurrogate(c))
                {
                    rune = new Rune(c, text[i + 1]);
                    i++;
                }
                else
                {
                    rune = new Rune(c);
                }

                int count = rune.EncodeToUtf8(utf8);
                for (int k = 0; k < count; k++)
                {
                    buffer[written++] = '%';
                    buffer[written++] = HexDigits[utf8[k] >> 4];
                    buffer[written++] = HexDigits[utf8[k] & 0xF];
                }
            }
        }

        return new string(buffer[..length]);
    }

    // The ASCII characters of an RFC 3986 pchar other than '%': unreserved, sub-delims, ':' and '@'. The slash is not one of them.
    private static bool IsAsciiPathCharacter(char c)
    {
        return IsUnreserved(c) || c is '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=' or ':' or '@';
    }

    private static bool IsUnreserved(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
    }

    // RFC 3987 ucschar: the non-ASCII characters of an IRI path, which exclude the C1 controls, the private-use areas, the non-characters and the
    // last two code points of each plane.
    private static bool IsUcsChar(int codePoint)
    {
        return codePoint switch
        {
            >= 0xA0 and <= 0xD7FF => true,
            >= 0xF900 and <= 0xFDCF => true,
            >= 0xFDF0 and <= 0xFFEF => true,
            >= 0x10000 and <= 0xDFFFD => (codePoint & 0xFFFF) < 0xFFFE,
            >= 0xE1000 and <= 0xEFFFD => true,
            _ => false,
        };
    }

    private static int Utf8Length(int codePoint)
    {
        return codePoint < 0x800 ? 2 : codePoint < 0x10000 ? 3 : 4;
    }

    private static int HexValue(char digit)
    {
        return digit <= '9' ? digit - '0' : (digit | 0x20) - 'a' + 10;
    }

    private static string Describe(PartNameError error)
    {
        return error switch
        {
            PartNameError.Empty => "it is empty.",
            PartNameError.MissingLeadingSlash => "it does not start with '/'.",
            PartNameError.TooLong => "it is longer than 1,024 characters.",
            PartNameError.EmptySegment => "a segment is empty.",
            PartNameError.TrailingSlash => "it ends with '/'.",
            PartNameError.SegmentEndsWithDot => "a segment ends with '.'.",
            PartNameError.InvalidCharacter => "it contains a character that is not allowed.",
            PartNameError.InvalidPercentEncoding => "a '%' is not followed by two hexadecimal digits.",
            PartNameError.EncodedSeparator => "it contains a percent-encoded '/' or '\\'.",
            PartNameError.EncodedUnreservedCharacter => "it contains a percent-encoded unreserved character.",
            _ => "it breaks a rule.",
        };
    }
}
