// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Html;

/// <summary>Where a URL is used: it decides whether a <c>data:</c> URL can pass.</summary>
internal enum UrlUse
{
    /// <summary>A hyperlink (<c>href</c>, <c>cite</c>, <c>action</c> and the like): a person or a script navigates to it, so no <c>data:</c> URL passes.</summary>
    Link = 0,

    /// <summary>An embedded resource (<c>src</c>, <c>poster</c>, a CSS <c>url()</c>): <c>data:image/*</c> and <c>data:font/*</c> pass.</summary>
    Resource = 1,
}

/// <summary>What the URL policy decided.</summary>
internal enum UrlVerdict
{
    /// <summary>The URL may be written.</summary>
    Allowed = 0,

    /// <summary>There is no URL: it is <see langword="null"/>, empty or only white space and control characters. Nothing is dropped, so nothing is reported.</summary>
    Empty = 1,

    /// <summary>The scheme is not in the allow list, or it is hidden by white space or control characters. The URL is dropped (<c>PS3002</c>).</summary>
    ForbiddenScheme = 2,

    /// <summary>A <c>data:</c> URL that is not an image or a font, is malformed, or is a hyperlink. The URL is dropped (<c>PS3002</c>).</summary>
    ForbiddenData = 3,
}

/// <summary>What kind of reference an allowed URL is, as a browser reads it.</summary>
internal enum UrlKind
{
    /// <summary>There is no URL.</summary>
    None = 0,

    /// <summary>A relative reference: a path, a query, or an absolute path.</summary>
    Relative = 1,

    /// <summary>A fragment of the same page, starting with <c>#</c>.</summary>
    Fragment = 2,

    /// <summary>A network-path reference, <c>//host/path</c>: the page's scheme and another host.</summary>
    NetworkPath = 3,

    /// <summary>An <c>http:</c> URL.</summary>
    Http = 4,

    /// <summary>An <c>https:</c> URL.</summary>
    Https = 5,

    /// <summary>A <c>mailto:</c> URL.</summary>
    Mailto = 6,

    /// <summary>A <c>tel:</c> URL.</summary>
    Tel = 7,

    /// <summary>An <c>ftp:</c> URL.</summary>
    Ftp = 8,

    /// <summary>A <c>data:</c> URL of an image or a font.</summary>
    Data = 9,
}

/// <summary>The result of <see cref="UrlPolicy.Check"/>.</summary>
internal readonly struct UrlCheck
{
    /// <summary>Initializes a result.</summary>
    /// <param name="verdict">What the policy decided.</param>
    /// <param name="kind">The kind of the reference; <see cref="UrlKind.None"/> unless the URL is allowed or empty.</param>
    /// <param name="url">The URL to write, without the white space and control characters around it, or <see langword="null"/> when it is not allowed.</param>
    public UrlCheck(UrlVerdict verdict, UrlKind kind, string? url)
    {
        Verdict = verdict;
        Kind = kind;
        Url = url;
    }

    /// <summary>Gets what the policy decided.</summary>
    public UrlVerdict Verdict { get; }

    /// <summary>Gets the kind of the reference.</summary>
    public UrlKind Kind { get; }

    /// <summary>Gets the URL to write: the given text without the white space and control characters at its ends, or <see langword="null"/> when it is not allowed.</summary>
    public string? Url { get; }

    /// <summary>Gets a value that tells whether the URL may be written.</summary>
    public bool IsAllowed => Verdict == UrlVerdict.Allowed;

    /// <summary>Gets a value that tells whether the URL leaves the page for another site: <c>http</c>, <c>https</c>, <c>ftp</c> and network-path references (FR-WEB-006).</summary>
    public bool IsExternal => Kind is UrlKind.Http or UrlKind.Https or UrlKind.Ftp or UrlKind.NetworkPath;
}

/// <summary>
/// The URL policy of the web exporters (spec 30 FR-WEB-005, FR-WEB-006, FR-WEB-112): every URL that comes from a deck (a hyperlink, a picture source,
/// a <c>ResourceUrl</c> result, a custom stylesheet reference) passes through it before it is written, and a URL that it refuses is dropped.
/// </summary>
/// <remarks>
/// <para>
/// <b>What passes.</b> Relative references, fragments and network-path references (<c>//host/path</c>), and the schemes <c>http</c>, <c>https</c>,
/// <c>mailto</c>, <c>tel</c> and <c>ftp</c>, compared without regard to case. <c>data:</c> passes only for <see cref="UrlUse.Resource"/> and only for
/// <c>image/*</c> and <c>font/*</c> (the media type and its parameters are checked, the payload is not; an image or a font is never run as a script, and
/// the exporters write such URLs only to <c>img</c>, <c>source</c>, <c>video</c> poster and CSS <c>url()</c>). Every other scheme (<c>javascript</c>,
/// <c>vbscript</c>, <c>file</c>, <c>blob</c>, <c>about</c>, <c>view-source</c>, any <c>data:</c> type that is not an image or a font and any scheme
/// that this list does not name) is dropped and reported as <c>PS3002</c> (warning). The check is the same for every output format; it is the
/// <c>SkipJavaScriptLinks</c> behaviour, always on.
/// </para>
/// <para>
/// <b>Reading the scheme the way a browser does.</b> A browser ignores white space and control characters at the start of a URL, ignores tab, line feed
/// and carriage return anywhere, reads <c>\</c> as <c>/</c>, and takes as scheme what stands before the first <c>:</c> when nothing but letters, digits,
/// <c>+</c>, <c>-</c> and <c>.</c> comes before it and a letter comes first. Older browsers ignored more. The policy therefore drops a URL whose scheme
/// part (before the first <c>:</c>, <c>/</c>, <c>?</c>, <c>#</c> or <c>\</c>) is a valid scheme once white space and control characters are taken out of it,
/// whether or not that scheme is on the list: <c>java&lt;tab&gt;script:</c>, <c>java&lt;NUL&gt;script:</c> and <c>ht tp:</c> are dropped, as is
/// <c>&lt;space&gt;javascript:</c> after the white space at the start is ignored. A text that is no valid scheme once these are removed (<c>a&amp;b:c</c>,
/// <c>1x:y</c>, <c>:x</c>) is a relative reference whose first segment holds a colon; the browser reads it as such and so does the policy.
/// </para>
/// <para>
/// <b>Entity references.</b> A URL is text of the document and is written through <see cref="HtmlWriter.UrlAttribute"/>, which escapes <c>&amp;</c>, so
/// an entity in it is never decoded by the page: <c>&amp;#106;avascript:x</c> reaches the browser as exactly that, a relative reference. A consumer that
/// decoded the text once more (a template, a Markdown renderer, a script) would see a scheme, so the policy checks the text a second time with the
/// numeric references and the named references that can spell a scheme (<c>&amp;Tab;</c>, <c>&amp;NewLine;</c>, <c>&amp;colon;</c>, <c>&amp;sol;</c>,
/// <c>&amp;amp;</c> and a few more) decoded, up to three levels deep and within the first 4096 characters, and drops the URL when that reading is forbidden.
/// </para>
/// <para>
/// <b>Reporting.</b> <see cref="Filter"/>, <see cref="WriteUrlAttribute"/> and <see cref="WriteLink"/> report a dropped URL as <c>PS3002</c> without the
/// URL itself in the message (it is document text). The de-duplication key is the element reference when there is one, so each element is reported once.
/// An absent URL is not dropped and not reported.
/// </para>
/// <para><b>New-tab links.</b> <see cref="WriteLink"/> adds <c>target="_blank"</c> and <c>rel="noopener noreferrer"</c> to an external link when asked (FR-WEB-006). <c>mailto</c> and <c>tel</c> leave no page behind and get neither.</para>
/// <para>All methods are culture-invariant and deterministic and allocate at most the trimmed URL; they scan only as far as the scheme and a data URL's header, never the payload of a data URL.</para>
/// </remarks>
internal static class UrlPolicy
{
    // Of a URL that is longer, only this many characters are read a second time with the entity references decoded.
    private const int DecodeLimit = 4096;

    // The longest header of a data URL (media type and parameters) that is accepted.
    private const int MaxDataHeaderLength = 256;

    private const int MaxDecodePasses = 3;

    /// <summary>Decides whether a URL may be written.</summary>
    /// <param name="url">The URL, or <see langword="null"/> for none.</param>
    /// <param name="use">Where the URL is used.</param>
    /// <returns>The verdict, the kind of reference and, when it is allowed, the URL without the white space around it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="use"/> is not defined.</exception>
    public static UrlCheck Check(string? url, UrlUse use)
    {
        if (!Enum.IsDefined(use))
        {
            throw new ArgumentOutOfRangeException(nameof(use));
        }

        if (string.IsNullOrEmpty(url))
        {
            return new UrlCheck(UrlVerdict.Empty, UrlKind.None, null);
        }

        (UrlVerdict verdict, UrlKind kind) raw = Examine(url, use, complete: true);
        if (raw.verdict != UrlVerdict.Allowed)
        {
            return new UrlCheck(raw.verdict, UrlKind.None, null);
        }

        if (url.Contains('&', StringComparison.Ordinal))
        {
            string? decoded = DecodeReferences(url);
            if (decoded is not null)
            {
                (UrlVerdict verdict, UrlKind kind) second = Examine(decoded, use, complete: url.Length <= DecodeLimit);
                if (second.verdict is UrlVerdict.ForbiddenScheme or UrlVerdict.ForbiddenData)
                {
                    return new UrlCheck(second.verdict, UrlKind.None, null);
                }
            }
        }

        return new UrlCheck(UrlVerdict.Allowed, raw.kind, TrimEnds(url));
    }

    /// <summary>Checks a URL and reports a refused one as <c>PS3002</c>.</summary>
    /// <param name="url">The URL, or <see langword="null"/> for none.</param>
    /// <param name="use">Where the URL is used.</param>
    /// <param name="reporter">The reporter of the diagnostics, or <see langword="null"/> to report none.</param>
    /// <param name="elementRef">The canonical element reference of the element that the URL belongs to, or <see langword="null"/>.</param>
    /// <returns>The URL to write, or <see langword="null"/> when there is none or it was dropped.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="use"/> is not defined.</exception>
    public static string? Filter(string? url, UrlUse use, DiagnosticsReporter? reporter, string? elementRef = null)
    {
        UrlCheck check = Check(url, use);
        if (check.IsAllowed)
        {
            return check.Url;
        }

        if (check.Verdict != UrlVerdict.Empty)
        {
            ReportDropped(reporter, elementRef);
        }

        return null;
    }

    /// <summary>
    /// Says how an attribute uses its URL: <c>src</c>, <c>srcset</c>, <c>poster</c> and <c>data</c> embed a resource; every other name, including
    /// <c>href</c>, <c>cite</c>, <c>action</c> and <c>formaction</c>, is a link, the stricter use.
    /// </summary>
    /// <param name="attributeName">The lowercase attribute name.</param>
    /// <returns>The use.</returns>
    public static UrlUse UseOfAttribute(string attributeName)
    {
        ArgumentNullException.ThrowIfNull(attributeName);
        return attributeName is "src" or "srcset" or "poster" or "data" ? UrlUse.Resource : UrlUse.Link;
    }

    /// <summary>
    /// Writes a URL attribute on the element that was just started, after the policy accepted the URL; the use follows from the attribute name
    /// (<see cref="UseOfAttribute"/>). A URL that is refused or absent writes nothing. The URL of a <c>srcset</c> attribute is a list of candidates and must be checked and written one by one by the caller.
    /// </summary>
    /// <param name="writer">The writer; it must have a start tag open.</param>
    /// <param name="attributeName">The lowercase attribute name.</param>
    /// <param name="url">The URL, or <see langword="null"/> for none.</param>
    /// <param name="reporter">The reporter of the diagnostics, or <see langword="null"/> to report none.</param>
    /// <param name="elementRef">The canonical element reference, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the attribute was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="attributeName"/> is <see langword="null"/>.</exception>
    public static bool WriteUrlAttribute(HtmlWriter writer, string attributeName, string? url, DiagnosticsReporter? reporter, string? elementRef = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        string? allowed = Filter(url, UseOfAttribute(attributeName), reporter, elementRef);
        if (allowed is null)
        {
            return false;
        }

        _ = writer.UrlAttribute(attributeName, allowed);
        return true;
    }

    /// <summary>
    /// Writes the <c>href</c> of a hyperlink on the element that was just started and, for an external link when <paramref name="openExternalInNewTab"/>
    /// is set, <c>target="_blank"</c> and <c>rel="noopener noreferrer"</c> (FR-WEB-006). A URL that is refused or absent writes nothing.
    /// </summary>
    /// <param name="writer">The writer; it must have a start tag open.</param>
    /// <param name="url">The URL, or <see langword="null"/> for none.</param>
    /// <param name="openExternalInNewTab">The <c>OpenExternalLinksInNewTab</c> option.</param>
    /// <param name="reporter">The reporter of the diagnostics, or <see langword="null"/> to report none.</param>
    /// <param name="elementRef">The canonical element reference, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the link was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public static bool WriteLink(HtmlWriter writer, string? url, bool openExternalInNewTab, DiagnosticsReporter? reporter, string? elementRef = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        UrlCheck check = Check(url, UrlUse.Link);
        if (!check.IsAllowed)
        {
            if (check.Verdict != UrlVerdict.Empty)
            {
                ReportDropped(reporter, elementRef);
            }

            return false;
        }

        _ = writer.UrlAttribute("href", check.Url);
        if (openExternalInNewTab && check.IsExternal)
        {
            _ = writer.Attribute("target", "_blank").Attribute("rel", "noopener noreferrer");
        }

        return true;
    }

    private static void ReportDropped(DiagnosticsReporter? reporter, string? elementRef)
    {
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.URLWithForbiddenSchemeDropped;
        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, null, default, elementRef, elementRef);
        }

        reporter.ThrowIfAborted();
    }

    // ------------------------------------------------------------------ reading a URL

    // Reads a text as a browser reads a URL as far as the scheme and decides on it. 'complete' is false when the text is the beginning of a longer URL.
    private static (UrlVerdict Verdict, UrlKind Kind) Examine(ReadOnlySpan<char> text, UrlUse use, bool complete)
    {
        int start = 0;
        while (start < text.Length && text[start] <= ' ')
        {
            start++;
        }

        if (start == text.Length)
        {
            return (UrlVerdict.Empty, UrlKind.None);
        }

        ReadOnlySpan<char> rest = text[start..];

        // //host and the forms that a browser reads the same (\\host, /\host, a tab between the two).
        int slashes = 0;
        for (int i = 0; i < rest.Length && slashes < 2; i++)
        {
            char c = rest[i];
            if (c is '\t' or '\n' or '\r')
            {
                continue;
            }

            if (c is '/' or '\\')
            {
                slashes++;
            }
            else
            {
                break;
            }
        }

        if (slashes == 2)
        {
            return (UrlVerdict.Allowed, UrlKind.NetworkPath);
        }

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
            return (UrlVerdict.Allowed, rest[0] == '#' ? UrlKind.Fragment : UrlKind.Relative);
        }

        ReadOnlySpan<char> prefix = rest[..colon];
        bool hidden = false;
        bool validScheme = true;
        int length = 0;
        foreach (char c in prefix)
        {
            if (IsIgnorable(c))
            {
                hidden = true;
                continue;
            }

            bool ok = length == 0 ? char.IsAsciiLetter(c) : char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.';
            validScheme &= ok;
            length++;
        }

        if (!validScheme || length == 0)
        {
            // Not a scheme to a browser: a relative reference whose first segment holds a colon.
            return (UrlVerdict.Allowed, UrlKind.Relative);
        }

        if (hidden)
        {
            return (UrlVerdict.ForbiddenScheme, UrlKind.None);
        }

        if (prefix.Equals("http", StringComparison.OrdinalIgnoreCase))
        {
            return (UrlVerdict.Allowed, UrlKind.Http);
        }

        if (prefix.Equals("https", StringComparison.OrdinalIgnoreCase))
        {
            return (UrlVerdict.Allowed, UrlKind.Https);
        }

        if (prefix.Equals("mailto", StringComparison.OrdinalIgnoreCase))
        {
            return (UrlVerdict.Allowed, UrlKind.Mailto);
        }

        if (prefix.Equals("tel", StringComparison.OrdinalIgnoreCase))
        {
            return (UrlVerdict.Allowed, UrlKind.Tel);
        }

        if (prefix.Equals("ftp", StringComparison.OrdinalIgnoreCase))
        {
            return (UrlVerdict.Allowed, UrlKind.Ftp);
        }

        if (prefix.Equals("data", StringComparison.OrdinalIgnoreCase))
        {
            return use == UrlUse.Resource && IsImageOrFontData(rest[(colon + 1)..], complete)
                ? (UrlVerdict.Allowed, UrlKind.Data)
                : (UrlVerdict.ForbiddenData, UrlKind.None);
        }

        return (UrlVerdict.ForbiddenScheme, UrlKind.None);
    }

    // A character that some browser ignores in a scheme: the controls (including DEL and the C1 controls) and white space.
    private static bool IsIgnorable(char c)
    {
        return c <= ' ' || (c >= '\u007F' && c <= '\u009F') || char.IsWhiteSpace(c);
    }

    // The part after "data:": media type, parameters, a comma and the payload, which is not examined.
    private static bool IsImageOrFontData(ReadOnlySpan<char> afterScheme, bool complete)
    {
        int comma = afterScheme.IndexOf(',');
        if (comma < 0)
        {
            // The header of a text that was cut cannot be judged; the reading of the whole text decided.
            return !complete && afterScheme.Length <= MaxDataHeaderLength;
        }

        if (comma > MaxDataHeaderLength)
        {
            return false;
        }

        ReadOnlySpan<char> header = afterScheme[..comma];
        int semicolon = header.IndexOf(';');
        ReadOnlySpan<char> mediaType = semicolon < 0 ? header : header[..semicolon];
        ReadOnlySpan<char> parameters = semicolon < 0 ? default : header[semicolon..];
        return IsImageOrFontType(mediaType) && AreSafeParameters(parameters);
    }

    private static bool IsImageOrFontType(ReadOnlySpan<char> mediaType)
    {
        int slash = mediaType.IndexOf('/');
        if (slash <= 0)
        {
            return false;
        }

        ReadOnlySpan<char> type = mediaType[..slash];
        ReadOnlySpan<char> subtype = mediaType[(slash + 1)..];
        if (!type.Equals("image", StringComparison.OrdinalIgnoreCase) && !type.Equals("font", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (subtype.IsEmpty || !char.IsAsciiLetterOrDigit(subtype[0]))
        {
            return false;
        }

        foreach (char c in subtype)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    // ";base64", ";charset=utf-8", ";utf8": letters, digits and a few separators; no white space, quote, angle bracket or control.
    private static bool AreSafeParameters(ReadOnlySpan<char> parameters)
    {
        foreach (char c in parameters)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is ';' or '=' or '_' or '.' or '+' or '-' or '/' or '%'))
            {
                return false;
            }
        }

        return true;
    }

    private static string TrimEnds(string url)
    {
        int start = 0;
        int end = url.Length;
        while (start < end && url[start] <= ' ')
        {
            start++;
        }

        while (end > start && url[end - 1] <= ' ')
        {
            end--;
        }

        return start == 0 && end == url.Length ? url : url[start..end];
    }

    // ------------------------------------------------------------------ the second reading

    // The beginning of the text with the references that can spell a scheme decoded, up to three levels deep; null when nothing was decoded.
    private static string? DecodeReferences(string text)
    {
        string current = text.Length <= DecodeLimit ? text : text[..DecodeLimit];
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
            "quest" => "?",
            "num" => "#",
            "period" => ".",
            "plus" => "+",
            "comma" => ",",
            "semi" => ";",
            "equals" => "=",
            "excl" => "!",
            "lpar" => "(",
            "rpar" => ")",
            "amp" or "AMP" => "&",
            "lt" or "LT" => "<",
            "gt" or "GT" => ">",
            "quot" or "QUOT" => "\"",
            "apos" => "'",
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
}
