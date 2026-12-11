// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.RichText;

/// <summary>The kind of a field type that the text model recognizes (spec 11 FR-TXT-161).</summary>
public enum FieldKind
{
    /// <summary>A type that the text model does not know; its cached text is kept and shown (FR-TXT-167).</summary>
    Unknown = 0,

    /// <summary>The slide number (<c>slidenum</c>).</summary>
    SlideNumber = 1,

    /// <summary>A date and time (<c>datetime</c>, <c>datetime1</c> to <c>datetime13</c> and <c>datetimeFigureOut</c>).</summary>
    DateTime = 2,

    /// <summary>The header text (<c>header</c>).</summary>
    Header = 3,

    /// <summary>The footer text (<c>footer</c>).</summary>
    Footer = 4,
}

/// <summary>
/// The type of a field (<c>a:fld@type</c>, spec 11 FR-TXT-160, FR-TXT-161, SR-TXT-127, SR-TXT-128). The set of types is open:
/// the token is kept exactly as read, compared ordinally, and a token the model does not know has the kind
/// <see cref="FieldKind.Unknown"/>. A field without a <c>type</c> attribute has the empty token, which is the default value.
/// </summary>
public readonly record struct FieldType
{
    private const string SlideNumberToken = "slidenum";
    private const string DateTimeToken = "datetime";
    private const string DateTimeFigureOutToken = "datetimeFigureOut";
    private const string HeaderToken = "header";
    private const string FooterToken = "footer";
    private const int MaxDateTimeFormat = 13;

    private readonly string? _token;

    /// <summary>Initializes a field type from its token.</summary>
    /// <param name="token">The <c>type</c> attribute. May be empty for a field without one.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> contains a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    public FieldType(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        if (TextValueChecks.FindInvalidXmlCharacter(token) >= 0)
        {
            throw new ArgumentException("A field type must be valid XML 1.0 text without unpaired surrogates.", nameof(token));
        }

        _token = token.Length == 0 ? null : token;
    }

    /// <summary>Gets the slide number field, <c>slidenum</c>.</summary>
    public static FieldType SlideNumber => new(SlideNumberToken);

    /// <summary>Gets the date and time field in the default format, <c>datetime</c>.</summary>
    public static FieldType DateTime => new(DateTimeToken);

    /// <summary>Gets the date and time field that PowerPoint writes for the date placeholder of a layout, <c>datetimeFigureOut</c>.</summary>
    public static FieldType DateTimeFigureOut => new(DateTimeFigureOutToken);

    /// <summary>Gets the header field, <c>header</c>.</summary>
    public static FieldType Header => new(HeaderToken);

    /// <summary>Gets the footer field, <c>footer</c>.</summary>
    public static FieldType Footer => new(FooterToken);

    /// <summary>Gets the field type that is written as <c>datetime1</c> to <c>datetime13</c>.</summary>
    /// <param name="n">The format number, from 1 to 13.</param>
    /// <returns>The field type.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="n"/> is outside 1 to 13.</exception>
    public static FieldType DateTimeFormat(int n)
    {
        if (n < 1 || n > MaxDateTimeFormat)
        {
            throw new ArgumentOutOfRangeException(nameof(n), n, "A date and time format number must be from 1 to 13.");
        }

        return new FieldType(DateTimeToken + n.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Gets the token exactly as read or created; empty for a field without a type.</summary>
    public string Token => _token ?? string.Empty;

    /// <summary>Gets the kind of the field type; <see cref="FieldKind.Unknown"/> for a token the model does not know.</summary>
    public FieldKind Kind
    {
        get
        {
            string token = Token;
            if (string.Equals(token, SlideNumberToken, StringComparison.Ordinal))
            {
                return FieldKind.SlideNumber;
            }

            if (string.Equals(token, HeaderToken, StringComparison.Ordinal))
            {
                return FieldKind.Header;
            }

            if (string.Equals(token, FooterToken, StringComparison.Ordinal))
            {
                return FieldKind.Footer;
            }

            return DateTimeFormatNumber is not null || string.Equals(token, DateTimeFigureOutToken, StringComparison.Ordinal)
                ? FieldKind.DateTime
                : FieldKind.Unknown;
        }
    }

    /// <summary>
    /// Gets the format number of a date and time field: 0 for <c>datetime</c>, 1 to 13 for <c>datetime1</c> to <c>datetime13</c>,
    /// and <see langword="null"/> for every other token, including <c>datetimeFigureOut</c>.
    /// </summary>
    public int? DateTimeFormatNumber
    {
        get
        {
            string token = Token;
            if (!token.StartsWith(DateTimeToken, StringComparison.Ordinal))
            {
                return null;
            }

            ReadOnlySpan<char> suffix = token.AsSpan(DateTimeToken.Length);
            if (suffix.IsEmpty)
            {
                return 0;
            }

            // Canonical digits only: "datetime01", "datetime+1" and "datetime 1" are unknown types.
            if (suffix.Length > 2 || suffix[0] is < '1' or > '9' || (suffix.Length == 2 && suffix[1] is < '0' or > '9'))
            {
                return null;
            }

            int number = suffix[0] - '0';
            if (suffix.Length == 2)
            {
                number = (number * 10) + (suffix[1] - '0');
            }

            return number <= MaxDateTimeFormat ? number : null;
        }
    }
}
