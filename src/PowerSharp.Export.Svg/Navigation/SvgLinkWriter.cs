// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Text;
using PowerSharp.Export.Svg.Diagnostics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Diagnostics;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Navigation;

/// <summary>What <see cref="SvgLinkWriter.CheckUri"/> decided about a URI.</summary>
internal enum SvgLinkVerdict
{
    /// <summary>The URI may be written; its encoded form is returned with the verdict.</summary>
    Allowed = 0,

    /// <summary>There is no URI: it is <see langword="null"/>, empty or only white space and control characters. Nothing is dropped, so nothing is reported.</summary>
    Empty = 1,

    /// <summary>The scheme is <c>javascript</c>, <c>vbscript</c> or <c>data</c>, however it is spelled. The link is dropped (<c>PS2907</c>).</summary>
    ForbiddenScheme = 2,
}

/// <summary>
/// Writes a link region of the display list as an <c>&lt;a&gt;</c> element (spec 29 FR-SVG-080, FR-SVG-081, SR-SVG-005): the element wraps a copy of the region path,
/// filled <c>#000</c> with <c>fill-opacity="0"</c> and <c>pointer-events="all"</c>, so the region is invisible and the pointer still finds it. A target that the policy
/// forbids is dropped and reported as <c>PS2907</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Element.</b> <c>&lt;a xlink:href="…"&gt;&lt;path d="…" fill="#000" fill-opacity="0" pointer-events="all" /&gt;&lt;/a&gt;</c> for <see cref="SvgProfile.Svg11"/> and <c>href</c> without the
/// XLink namespace for <see cref="SvgProfile.Svg2"/>. The region is a <c>&lt;rect&gt;</c> when it is an axis-aligned rectangle, as every shape of the exporter is (FR-SVG-020). The pending
/// transforms of the page are written first, so that the region is in the space of the display list. A region without geometry cannot be clicked and writes nothing, not even a diagnostic.
/// The link is written where the <c>Link</c> command stands, so it covers what was drawn before it and is covered by what is drawn after it, as the order of the display list says.
/// </para>
/// <para>
/// <b>Name.</b> The region holds no text, so an accessible export gives the element an <c>aria-label</c>: the screen tip of the link, or where it leads (TR-SVG-006, WCAG 2.2 success criterion 2.4.4).
/// Tools that know <c>&lt;a href&gt;</c> only do not see a link in <c>xlink:href</c> and allow no name on it, so an element of <see cref="SvgProfile.Svg11"/> says <c>role="link"</c> as well.
/// </para>
/// <para>
/// <b>Policy (FR-SVG-081).</b> The schemes <c>javascript</c>, <c>vbscript</c> and <c>data</c> are dropped in every configuration. The scheme is read the way a browser reads it: white
/// space and control characters at the start are ignored, tab, line feed and carriage return are ignored anywhere, the letters are compared without regard to case, and a scheme whose
/// letters are broken up by white space, controls or invisible format characters (<c>java&lt;tab&gt;script:</c>) is the scheme without them. The URI is then read a second time with the
/// numeric character references and the few named ones that can spell a scheme (<c>&amp;#106;avascript:</c>, <c>javascript&amp;colon;</c>) decoded, up to three levels, because a consumer
/// that decodes the attribute value once more would see a scheme the first reading did not. Other schemes (<c>http</c>, <c>https</c>, <c>mailto</c>, <c>tel</c>, <c>file</c>,
/// <c>ftp</c>…) and relative references pass, as in PDF and XPS export; the allow-list of HTML export (spec 30 FR-WEB-005) is stricter, and spec 29 names the three schemes only.
/// </para>
/// <para>
/// <b>Encoding.</b> An e-mail target is <c>mailto:</c> followed by the address and, when there is a subject, <c>?subject=</c> and the subject; the characters of the address that mean
/// something in a <c>mailto:</c> URI (<c>?</c>, <c>&amp;</c>, <c>#</c>, <c>%</c>, white space) and every character of the subject but the unreserved ones are percent-encoded, and control characters in the
/// subject become spaces so that a subject cannot start a header. Any other URI is written percent-encoded (FR-SVG-081): the characters that RFC 3986 allows in a URI stay as they are
/// (letters, digits, <c>-._~</c> and the reserved <c>:/?#[]@!$&amp;'()*+,;=</c>), a <c>%</c> followed by two hexadecimal digits stays, and everything else (white space, controls, <c>"&lt;&gt;\^`{|}</c>, a
/// stray <c>%</c> and every non-ASCII character as its UTF-8 bytes; a lone surrogate as U+FFFD) is written as <c>%XX</c> with upper-case digits, so an IRI becomes a 7-bit URI (RFC 3987 section 3.1) and a
/// URI that was encoded already is not encoded twice. The writer then escapes the value as XML (FR-SVG-019).
/// </para>
/// <para>
/// <b>Slide jumps.</b> A target of a slide or a navigation action is resolved to a file name before it gets here (T29.10.02); the file name is a relative reference like any other.
/// </para>
/// <para>The writer is not thread-safe; one page is written by one thread.</para>
/// </remarks>
internal sealed class SvgLinkWriter
{
    /// <summary>The fill of the region of a link: black, with no opacity, so that nothing shows (FR-SVG-080).</summary>
    public const string RegionFill = "#000";

    /// <summary>The value of <c>fill-opacity</c> on the region of a link.</summary>
    public const string RegionFillOpacity = "0";

    /// <summary>The value of <c>pointer-events</c> on the region of a link, which makes an invisible fill receive the pointer.</summary>
    public const string RegionPointerEvents = "all";

    // The longest scheme name that is forbidden is "javascript".
    private const int LongestForbiddenScheme = 10;

    // Of a URI that is longer, only this many characters are read a second time with the references decoded.
    private const int DecodeLimit = 4096;

    private const int MaxDecodePasses = 3;

    private const string HexDigits = "0123456789ABCDEF";

    private readonly SvgPageBuffer _body;
    private readonly SvgGroupWriter _groups;
    private readonly string _hrefAttribute;
    private readonly DiagnosticsReporter? _diagnostics;
    private readonly bool _writesNames;

    /// <summary>Creates a writer.</summary>
    /// <param name="body">The buffer that receives the markup of the page body.</param>
    /// <param name="groups">The group writer of the page, whose pending transforms are written before a link.</param>
    /// <param name="profile">The profile: <c>xlink:href</c> for <see cref="SvgProfile.Svg11"/> (the root declares the XLink namespace), <c>href</c> for <see cref="SvgProfile.Svg2"/>.</param>
    /// <param name="diagnostics">The reporter of <c>PS2907</c>, or <see langword="null"/> to report nothing.</param>
    /// <param name="writesNames">Whether each link gets a name for assistive technology.</param>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> or <paramref name="groups"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="profile"/> is not a defined profile.</exception>
    public SvgLinkWriter(SvgPageBuffer body, SvgGroupWriter groups, SvgProfile profile, DiagnosticsReporter? diagnostics = null, bool writesNames = false)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(groups);
        _hrefAttribute = profile switch
        {
            SvgProfile.Svg11 => "xlink:href",
            SvgProfile.Svg2 => "href",
            _ => throw new ArgumentOutOfRangeException(nameof(profile), "The profile is Svg11 or Svg2."),
        };
        _body = body;
        _groups = groups;
        _diagnostics = diagnostics;
        _writesNames = writesNames;
    }

    /// <summary>Writes the region of a link whose target is a URI.</summary>
    /// <param name="region">The region, in the current space of the page.</param>
    /// <param name="uri">The target, or <see langword="null"/> or empty for none.</param>
    /// <param name="elementRef">The canonical ref of the element that holds the link, for the diagnostic, or <see langword="null"/>.</param>
    /// <param name="name">What assistive technology calls the link, or <see langword="null"/> or empty for its target.</param>
    /// <returns><see langword="true"/> when an <c>&lt;a&gt;</c> was written; <see langword="false"/> when the target is absent or forbidden (<c>PS2907</c>) or the region is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="region"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate of the region is not finite.</exception>
    public bool WriteUri(Path region, string? uri, string? elementRef = null, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(region);
        switch (CheckUri(uri, out string? href))
        {
            case SvgLinkVerdict.Allowed:
                return WriteRegion(region, href!, name);
            case SvgLinkVerdict.ForbiddenScheme:
                ReportDropped(elementRef);
                return false;
            default:
                return false;
        }
    }

    /// <summary>Writes the region of a link whose target is an e-mail address, as a <c>mailto:</c> URI.</summary>
    /// <param name="region">The region, in the current space of the page.</param>
    /// <param name="address">The address; a leading <c>mailto:</c> is not repeated. Absent or empty: no link.</param>
    /// <param name="subject">The subject, or <see langword="null"/> or empty for none.</param>
    /// <param name="name">What assistive technology calls the link, or <see langword="null"/> or empty for the address.</param>
    /// <returns><see langword="true"/> when an <c>&lt;a&gt;</c> was written; <see langword="false"/> when there is no address or the region is empty.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="region"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate of the region is not finite.</exception>
    public bool WriteEmail(Path region, string? address, string? subject, string? name = null)
    {
        ArgumentNullException.ThrowIfNull(region);
        string? href = CreateMailto(address, subject);
        return href is not null && WriteRegion(region, href, string.IsNullOrWhiteSpace(name) ? address : name);
    }

    /// <summary>Decides whether a URI may be written and gives its encoded form (FR-SVG-081).</summary>
    /// <param name="uri">The URI, or <see langword="null"/> for none.</param>
    /// <param name="href">The percent-encoded URI without the white space and control characters at its ends when the verdict is <see cref="SvgLinkVerdict.Allowed"/>, otherwise <see langword="null"/>.</param>
    /// <returns>The verdict.</returns>
    public static SvgLinkVerdict CheckUri(string? uri, out string? href)
    {
        href = null;
        if (string.IsNullOrEmpty(uri))
        {
            return SvgLinkVerdict.Empty;
        }

        ReadOnlySpan<char> trimmed = Trim(uri);
        if (trimmed.IsEmpty)
        {
            return SvgLinkVerdict.Empty;
        }

        if (IsForbidden(trimmed))
        {
            return SvgLinkVerdict.ForbiddenScheme;
        }

        if (trimmed.Contains('&') && DecodeReferences(trimmed) is { } decoded && IsForbidden(decoded))
        {
            return SvgLinkVerdict.ForbiddenScheme;
        }

        href = PercentEncode(trimmed, EncodeMode.Uri);
        return SvgLinkVerdict.Allowed;
    }

    /// <summary>Builds the <c>mailto:</c> URI of an e-mail target.</summary>
    /// <param name="address">The address; a leading <c>mailto:</c> (any case) is removed first.</param>
    /// <param name="subject">The subject, or <see langword="null"/> or empty for none.</param>
    /// <returns>The URI, or <see langword="null"/> when there is no address.</returns>
    public static string? CreateMailto(string? address, string? subject)
    {
        if (string.IsNullOrEmpty(address))
        {
            return null;
        }

        ReadOnlySpan<char> name = Trim(address);
        const string Scheme = "mailto:";
        if (name.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            name = Trim(name[Scheme.Length..]);
        }

        if (name.IsEmpty)
        {
            return null;
        }

        var uri = new StringBuilder(Scheme.Length + name.Length + 16);
        _ = uri.Append(Scheme).Append(PercentEncode(name, EncodeMode.Address));
        if (!string.IsNullOrEmpty(subject))
        {
            // A line end or another control in a subject would end the header in a client that decodes it; a space keeps the words apart.
            string flat = string.Create(subject.Length, subject, static (span, text) =>
            {
                for (int i = 0; i < span.Length; i++)
                {
                    span[i] = text[i] is < ' ' or '\u007F' ? ' ' : text[i];
                }
            });
            _ = uri.Append("?subject=").Append(PercentEncode(flat, EncodeMode.Component));
        }

        return uri.ToString();
    }

    private enum EncodeMode
    {
        // A whole URI: unreserved and reserved characters, and a valid %XX, stay.
        Uri,

        // A component such as a subject: only the unreserved characters stay.
        Component,

        // The address of a mailto: URI: the unreserved characters and the ones an address may hold that mean nothing in the URI.
        Address,
    }

    private bool WriteRegion(Path region, string href, string? name)
    {
        if (region.IsEmpty)
        {
            return false;
        }

        _groups.Flush();
        _ = _body.StartElement("a").Attribute(_hrefAttribute, href);
        if (_writesNames)
        {
            if (_hrefAttribute != "href")
            {
                _ = _body.Attribute("role", "link");
            }

            _ = _body.Attribute("aria-label", string.IsNullOrWhiteSpace(name) ? href : name);
        }

        if (!SvgPathData.StartShape(_body, region, FillRule.NonZero))
        {
            // Cannot happen after the check above; the element must not be left open.
            _ = _body.EndElement();
            return false;
        }

        _ = _body.Attribute(SvgPaintWriter.FillAttribute, RegionFill)
            .Attribute(SvgPaintWriter.FillOpacityAttribute, RegionFillOpacity)
            .Attribute("pointer-events", RegionPointerEvents)
            .EndElement()
            .EndElement();
        return true;
    }

    private void ReportDropped(string? elementRef)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped3))
        {
            // The URI is document text and stays out of the message; one diagnostic per element, or one for all when the caller gives no element.
            reporter.Report(DiagnosticDescriptors.LinkWithForbiddenSchemeDropped3, deduplicationKey: elementRef ?? "link", elementRef: elementRef);
        }
    }

    // ------------------------------------------------------------------ reading a URI

    private static ReadOnlySpan<char> Trim(ReadOnlySpan<char> text)
    {
        int start = 0;
        int end = text.Length;
        while (start < end && text[start] <= ' ')
        {
            start++;
        }

        while (end > start && text[end - 1] <= ' ')
        {
            end--;
        }

        return text[start..end];
    }

    // A character that some browser ignores in a scheme: the controls (including DEL and the C1 controls), white space and invisible format characters.
    private static bool IsIgnorable(char c)
    {
        return c <= ' '
            || (c >= '\u007F' && c <= '\u009F')
            || char.IsWhiteSpace(c)
            || char.GetUnicodeCategory(c) == UnicodeCategory.Format;
    }

    // Reads the beginning of a URI as a browser does: the scheme is what stands before the first ':' when only letters, digits, '+', '-' and '.' (and ignorable characters) come
    // before it and a letter comes first. A text that is no scheme is a relative reference whose first segment holds a colon.
    private static bool IsForbidden(ReadOnlySpan<char> text)
    {
        int start = 0;
        while (start < text.Length && text[start] <= ' ')
        {
            start++;
        }

        ReadOnlySpan<char> rest = text[start..];
        int colon = -1;
        for (int i = 0; i < rest.Length; i++)
        {
            char c = rest[i];
            if (c == ':')
            {
                colon = i;
                break;
            }

            if (c is '/' or '?' or '#' or '\\')
            {
                break;
            }
        }

        if (colon < 0)
        {
            return false;
        }

        Span<char> scheme = stackalloc char[LongestForbiddenScheme];
        int count = 0;
        foreach (char c in rest[..colon])
        {
            if (IsIgnorable(c))
            {
                continue;
            }

            bool valid = count == 0 ? char.IsAsciiLetter(c) : char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.';
            if (!valid)
            {
                return false;
            }

            if (count < scheme.Length)
            {
                scheme[count] = c;
            }

            count++;
        }

        if (count == 0 || count > LongestForbiddenScheme)
        {
            return false;
        }

        ReadOnlySpan<char> name = scheme[..count];
        return name.Equals("javascript", StringComparison.OrdinalIgnoreCase)
            || name.Equals("vbscript", StringComparison.OrdinalIgnoreCase)
            || name.Equals("data", StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ the second reading

    // The beginning of the text with the references that can spell a scheme decoded, up to three levels deep; null when nothing was decoded.
    private static string? DecodeReferences(ReadOnlySpan<char> text)
    {
        string current = (text.Length <= DecodeLimit ? text : text[..DecodeLimit]).ToString();
        bool changed = false;
        for (int pass = 0; pass < MaxDecodePasses; pass++)
        {
            string? next = DecodeOnce(current);
            if (next is null)
            {
                break;
            }

            current = next;
            changed = true;
        }

        return changed ? current : null;
    }

    private static string? DecodeOnce(string text)
    {
        StringBuilder? decoded = null;
        int run = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '&' || !TryDecodeReference(text, i, out string replacement, out int length))
            {
                continue;
            }

            decoded ??= new StringBuilder(text.Length);
            _ = decoded.Append(text, run, i - run).Append(replacement);
            i += length - 1;
            run = i + 1;
        }

        return decoded?.Append(text, run, text.Length - run).ToString();
    }

    // At text[index] is '&'. Decodes a numeric reference (the semicolon is optional) or one of the named references below (the semicolon is required).
    private static bool TryDecodeReference(string text, int index, out string replacement, out int length)
    {
        replacement = string.Empty;
        length = 0;
        if (index + 1 >= text.Length)
        {
            return false;
        }

        if (text[index + 1] == '#')
        {
            int j = index + 2;
            bool hex = j < text.Length && text[j] is 'x' or 'X';
            if (hex)
            {
                j++;
            }

            long value = 0;
            int digits = 0;
            while (j < text.Length && (hex ? char.IsAsciiHexDigit(text[j]) : char.IsAsciiDigit(text[j])))
            {
                int digit = char.IsAsciiDigit(text[j]) ? text[j] - '0' : (text[j] | 0x20) - 'a' + 10;
                value = Math.Min((value * (hex ? 16 : 10)) + digit, 0x110000);
                digits++;
                j++;
            }

            if (digits == 0)
            {
                return false;
            }

            if (j < text.Length && text[j] == ';')
            {
                j++;
            }

            bool valid = value is > 0 and <= 0x10FFFF && !(value is >= 0xD800 and <= 0xDFFF);
            replacement = valid ? char.ConvertFromUtf32((int)value) : "\uFFFD";
            length = j - index;
            return true;
        }

        int semicolon = text.IndexOf(';', index + 1, Math.Min(12, text.Length - index - 1));
        if (semicolon < 0)
        {
            return false;
        }

        string? named = text.AsSpan(index + 1, semicolon - index - 1) switch
        {
            "Tab" => "\t",
            "NewLine" => "\n",
            "colon" => ":",
            "sol" => "/",
            "bsol" => "\\",
            "amp" or "AMP" => "&",
            _ => null,
        };

        if (named is null)
        {
            return false;
        }

        replacement = named;
        length = semicolon - index + 1;
        return true;
    }

    // ------------------------------------------------------------------ percent-encoding

    private static string PercentEncode(ReadOnlySpan<char> text, EncodeMode mode)
    {
        var encoded = new StringBuilder(text.Length + 16);
        Span<byte> utf8 = stackalloc byte[4];
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c < '\u0080')
            {
                if (IsKept(c, mode) || (mode == EncodeMode.Uri && c == '%' && i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2])))
                {
                    _ = encoded.Append(c);
                }
                else
                {
                    AppendEscaped(encoded, (byte)c);
                }

                i++;
                continue;
            }

            // A character outside ASCII is written as the percent-encoded bytes of its UTF-8 form; a lone surrogate has none and becomes U+FFFD.
            if (Rune.DecodeFromUtf16(text[i..], out Rune rune, out int consumed) != OperationStatus.Done)
            {
                rune = Rune.ReplacementChar;
                consumed = Math.Max(consumed, 1);
            }

            int bytes = rune.EncodeToUtf8(utf8);
            for (int k = 0; k < bytes; k++)
            {
                AppendEscaped(encoded, utf8[k]);
            }

            i += consumed;
        }

        return encoded.ToString();
    }

    private static bool IsKept(char c, EncodeMode mode)
    {
        if (char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~')
        {
            return true;
        }

        return mode switch
        {
            EncodeMode.Uri => c is ':' or '/' or '?' or '#' or '[' or ']' or '@' or '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=',
            EncodeMode.Address => c is '@' or '+' or '!' or '$' or '\'' or '*' or ',',
            _ => false,
        };
    }

    private static void AppendEscaped(StringBuilder text, byte value)
    {
        _ = text.Append('%').Append(HexDigits[value >> 4]).Append(HexDigits[value & 0xF]);
    }
}
