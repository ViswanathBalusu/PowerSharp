// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Why a text is not a part name (FR-PKG-100, FR-PKG-101, FR-PKG-110). Every value other than <see cref="None"/> is the reason for the
/// invalid-part-name warning PS0613 when an item name of a package is ignored.
/// </summary>
/// <remarks>
/// When a text breaks several rules, <see cref="PartName.TryParse(System.ReadOnlySpan{char}, out PartName, out PartNameError)"/> names the
/// first problem it meets: the length and the leading slash are checked before the text is read, and the rest of the text is read from left
/// to right, so a name that is too long to read is always <see cref="TooLong"/> and the same text always gets the same value.
/// </remarks>
public enum PartNameError
{
    /// <summary>The text is a valid part name.</summary>
    None = 0,

    /// <summary>The text is empty.</summary>
    Empty,

    /// <summary>The text does not start with a slash (<c>/</c>).</summary>
    MissingLeadingSlash,

    /// <summary>The name is longer than 1,024 characters, counted in its canonical form (FR-PKG-110).</summary>
    TooLong,

    /// <summary>A segment between two slashes is empty, as in <c>/a//b.xml</c>.</summary>
    EmptySegment,

    /// <summary>The text ends with a slash, which includes the text <c>/</c> alone: a part name needs at least one segment and does not end in a folder.</summary>
    TrailingSlash,

    /// <summary>A segment ends with a dot, which includes the segments <c>.</c> and <c>..</c>.</summary>
    SegmentEndsWithDot,

    /// <summary>
    /// A character is not allowed in a part name: a character outside the RFC 3986 <c>pchar</c> set that is also not an RFC 3987 <c>ucschar</c>
    /// (a space, a backslash, a control character, <c>?</c>, <c>#</c>, <c>[</c>, <c>]</c>, a private-use character, a non-character or a lone surrogate).
    /// </summary>
    InvalidCharacter,

    /// <summary>A percent sign is not followed by two hexadecimal digits.</summary>
    InvalidPercentEncoding,

    /// <summary>A percent-encoded slash or backslash (<c>%2F</c>, <c>%5C</c>) appears in the name (FR-PKG-101).</summary>
    EncodedSeparator,

    /// <summary>A percent-encoded unreserved character (a letter, digit, <c>-</c>, <c>.</c>, <c>_</c> or <c>~</c>) appears in the name (FR-PKG-101).</summary>
    EncodedUnreservedCharacter,
}
