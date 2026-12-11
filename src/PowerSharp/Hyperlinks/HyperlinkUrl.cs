// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp;

/// <summary>
/// URL handling of hyperlinks (spec 07 FR-DOM-223, FR-DOM-228, FR-DOM-229): reading the scheme the way applications read it,
/// the RFC 3986 test <see cref="IsValidUri"/>, the unsafe-scheme check and the risk class of a URL string. The strings are
/// never altered; nothing here touches the network, the file system or <see cref="Uri"/>, whose results depend on the platform.
/// </summary>
internal static class HyperlinkUrl
{
    /// <summary>
    /// Reads the scheme of <paramref name="url"/> the way applications read it, in lower case. Control characters and spaces
    /// before it are skipped and tabs and line breaks inside it are ignored, so that <c>"\tjava\nscript:"</c> is found as well
    /// as <c>"JavaScript:"</c>. A string without a valid scheme, such as a relative reference, is not an error.
    /// </summary>
    /// <param name="url">The URL string, or <see langword="null"/>.</param>
    /// <returns>The lower-case scheme (RFC 3986 section 3.1 syntax), or <see langword="null"/> when there is none.</returns>
    internal static string? GetScheme(string? url)
    {
        if (url is null)
        {
            return null;
        }

        int start = 0;
        while (start < url.Length && url[start] <= ' ')
        {
            start++;
        }

        if (start >= url.Length || !char.IsAsciiLetter(url[start]))
        {
            return null;
        }

        int length = 0;
        int colon = -1;
        for (int i = start; i < url.Length; i++)
        {
            char c = url[i];
            if (c == ':')
            {
                colon = i;
                break;
            }

            if (c is '\t' or '\r' or '\n')
            {
                continue;
            }

            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            {
                return null;
            }

            length++;
        }

        if (colon < 0)
        {
            return null;
        }

        return string.Create(length, (url, start, colon), static (span, state) =>
        {
            int written = 0;
            for (int i = state.start; i < state.colon; i++)
            {
                char c = state.url[i];
                if (c is '\t' or '\r' or '\n')
                {
                    continue;
                }

                span[written++] = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
            }
        });
    }

    /// <summary>Tells whether <paramref name="scheme"/> is <c>javascript</c>, <c>vbscript</c> or <c>data</c>, ignoring case.</summary>
    /// <param name="scheme">A scheme without the colon, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an unsafe scheme.</returns>
    internal static bool IsUnsafeScheme(string? scheme)
    {
        return scheme is not null
            && (scheme.Equals("javascript", StringComparison.OrdinalIgnoreCase)
                || scheme.Equals("vbscript", StringComparison.OrdinalIgnoreCase)
                || scheme.Equals("data", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tells whether the scheme of <paramref name="url"/>, read by <see cref="GetScheme"/>, is unsafe (FR-DOM-228).</summary>
    /// <param name="url">The URL string, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the URL has the scheme <c>javascript</c>, <c>vbscript</c> or <c>data</c>.</returns>
    internal static bool HasUnsafeScheme(string? url)
    {
        return IsUnsafeScheme(GetScheme(url));
    }

    /// <summary>
    /// Classifies a URL string (FR-DOM-229): an unsafe scheme, the <c>file</c> scheme, a drive-letter or UNC path or a relative
    /// reference is a file, a reference that only names a fragment of the same document (or is empty) is internal, and every
    /// other scheme is web.
    /// </summary>
    /// <param name="url">The URL string, or <see langword="null"/>, which is classified as internal.</param>
    /// <returns>The risk class.</returns>
    internal static HyperlinkRisk Classify(string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return HyperlinkRisk.Internal;
        }

        string? scheme = GetScheme(url);
        if (scheme is null)
        {
            int start = 0;
            while (start < url.Length && url[start] <= ' ')
            {
                start++;
            }

            return start >= url.Length || url[start] == '#' ? HyperlinkRisk.Internal : HyperlinkRisk.ExternalFile;
        }

        if (IsUnsafeScheme(scheme))
        {
            return HyperlinkRisk.UnsafeScheme;
        }

        // A single letter is a drive letter ("C:\deck.pptx"), not a scheme.
        if (scheme.Length == 1 || scheme == "file")
        {
            return HyperlinkRisk.ExternalFile;
        }

        return HyperlinkRisk.ExternalWeb;
    }

    /// <summary>
    /// Tells whether <paramref name="url"/> is a URI reference of RFC 3986 section 4.1, that is an absolute URI or a relative
    /// reference, by the ABNF of the RFC: ASCII only, no spaces, no backslashes, percent signs only as escapes, and a
    /// well-formed host, port and IP literal. The empty string is a valid (same-document) reference.
    /// </summary>
    /// <param name="url">The string to test, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the string is a valid URI reference; <see langword="false"/> for <see langword="null"/>.</returns>
    internal static bool IsValidUri(string? url)
    {
        if (url is null)
        {
            return false;
        }

        ReadOnlySpan<char> rest = url;
        int hash = rest.IndexOf('#');
        if (hash >= 0)
        {
            if (!IsQueryOrFragment(rest[(hash + 1)..]))
            {
                return false;
            }

            rest = rest[..hash];
        }

        int question = rest.IndexOf('?');
        if (question >= 0)
        {
            if (!IsQueryOrFragment(rest[(question + 1)..]))
            {
                return false;
            }

            rest = rest[..question];
        }

        // A colon before the first slash starts a scheme; a relative reference cannot have one in its first segment.
        int colon = rest.IndexOf(':');
        int slash = rest.IndexOf('/');
        if (colon >= 0 && (slash < 0 || colon < slash))
        {
            if (!IsScheme(rest[..colon]))
            {
                return false;
            }

            rest = rest[(colon + 1)..];
        }

        if (rest.StartsWith("//", StringComparison.Ordinal))
        {
            rest = rest[2..];
            int end = rest.IndexOf('/');
            ReadOnlySpan<char> authority = end < 0 ? rest : rest[..end];
            if (!IsAuthority(authority))
            {
                return false;
            }

            rest = end < 0 ? default : rest[end..];
        }

        return IsPath(rest);
    }

    // scheme = ALPHA *( ALPHA / DIGIT / "+" / "-" / "." )
    private static bool IsScheme(ReadOnlySpan<char> scheme)
    {
        if (scheme.IsEmpty || !char.IsAsciiLetter(scheme[0]))
        {
            return false;
        }

        foreach (char c in scheme[1..])
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    // authority = [ userinfo "@" ] host [ ":" port ]
    private static bool IsAuthority(ReadOnlySpan<char> authority)
    {
        int at = authority.IndexOf('@');
        if (at >= 0)
        {
            if (!IsEscaped(authority[..at], allowColon: true, allowAt: false, allowSlashAndQuestion: false))
            {
                return false;
            }

            authority = authority[(at + 1)..];
        }

        if (!authority.IsEmpty && authority[0] == '[')
        {
            int close = authority.IndexOf(']');
            if (close < 0 || !IsIpLiteral(authority[1..close]))
            {
                return false;
            }

            ReadOnlySpan<char> after = authority[(close + 1)..];
            return after.IsEmpty || (after[0] == ':' && IsPort(after[1..]));
        }

        int portColon = authority.LastIndexOf(':');
        if (portColon >= 0)
        {
            if (!IsPort(authority[(portColon + 1)..]))
            {
                return false;
            }

            authority = authority[..portColon];
        }

        // reg-name (which also covers IPv4address): *( unreserved / pct-encoded / sub-delims )
        return IsEscaped(authority, allowColon: false, allowAt: false, allowSlashAndQuestion: false);
    }

    // port = *DIGIT
    private static bool IsPort(ReadOnlySpan<char> port)
    {
        foreach (char c in port)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    // IP-literal = "[" ( IPv6address / IPvFuture ) "]" (without the brackets)
    private static bool IsIpLiteral(ReadOnlySpan<char> literal)
    {
        if (literal.Length > 0 && literal[0] is 'v' or 'V')
        {
            return IsIpVersionFuture(literal);
        }

        return IsIPv6(literal);
    }

    // IPvFuture = "v" 1*HEXDIG "." 1*( unreserved / sub-delims / ":" )
    private static bool IsIpVersionFuture(ReadOnlySpan<char> literal)
    {
        int dot = literal.IndexOf('.');
        if (dot < 2 || dot == literal.Length - 1)
        {
            return false;
        }

        foreach (char c in literal[1..dot])
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        foreach (char c in literal[(dot + 1)..])
        {
            if (!(IsUnreserved(c) || IsSubDelimiter(c) || c == ':'))
            {
                return false;
            }
        }

        return true;
    }

    // IPv6address (RFC 3986 section 3.2.2): eight groups of h16, or fewer around one "::", the last two groups possibly an IPv4address.
    private static bool IsIPv6(ReadOnlySpan<char> address)
    {
        int groups = 0;
        bool compressed = false;
        int i = 0;
        if (address.StartsWith("::", StringComparison.Ordinal))
        {
            compressed = true;
            i = 2;
        }
        else if (address.Length > 0 && address[0] == ':')
        {
            return false;
        }

        while (i < address.Length)
        {
            int next = address[i..].IndexOf(':');
            bool last = next < 0;
            int end = last ? address.Length : i + next;
            ReadOnlySpan<char> token = address[i..end];
            if (last && token.Contains('.'))
            {
                if (!IsIPv4(token))
                {
                    return false;
                }

                groups += 2;
            }
            else
            {
                if (token.Length is 0 or > 4)
                {
                    return false;
                }

                foreach (char c in token)
                {
                    if (!char.IsAsciiHexDigit(c))
                    {
                        return false;
                    }
                }

                groups++;
            }

            if (last)
            {
                break;
            }

            i = end + 1;
            if (i == address.Length)
            {
                return false;
            }

            if (address[i] == ':')
            {
                if (compressed)
                {
                    return false;
                }

                compressed = true;
                i++;
            }
        }

        return compressed ? groups <= 7 : groups == 8;
    }

    // IPv4address = dec-octet "." dec-octet "." dec-octet "." dec-octet, no leading zeros.
    private static bool IsIPv4(ReadOnlySpan<char> address)
    {
        int octets = 0;
        while (true)
        {
            int dot = address.IndexOf('.');
            ReadOnlySpan<char> octet = dot < 0 ? address : address[..dot];
            if (octet.Length is 0 or > 3 || (octet.Length > 1 && octet[0] == '0'))
            {
                return false;
            }

            int value = 0;
            foreach (char c in octet)
            {
                if (!char.IsAsciiDigit(c))
                {
                    return false;
                }

                value = (value * 10) + (c - '0');
            }

            if (value > 255)
            {
                return false;
            }

            octets++;
            if (dot < 0)
            {
                return octets == 4;
            }

            address = address[(dot + 1)..];
        }
    }

    // path-abempty / path-absolute / path-noscheme / path-rootless / path-empty without an authority: *( pchar / "/" ).
    // The leading "//" of an authority and a colon in the first segment of a relative reference are handled by the caller.
    private static bool IsPath(ReadOnlySpan<char> path)
    {
        return IsEscaped(path, allowColon: true, allowAt: true, allowSlashAndQuestion: true, allowQuestion: false);
    }

    // query = *( pchar / "/" / "?" ), fragment = *( pchar / "/" / "?" )
    private static bool IsQueryOrFragment(ReadOnlySpan<char> text)
    {
        return IsEscaped(text, allowColon: true, allowAt: true, allowSlashAndQuestion: true, allowQuestion: true);
    }

    // Characters of unreserved / sub-delims and pct-encoded escapes, plus the optional ones of the arguments.
    private static bool IsEscaped(ReadOnlySpan<char> text, bool allowColon, bool allowAt, bool allowSlashAndQuestion, bool allowQuestion = false)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsUnreserved(c) || IsSubDelimiter(c))
            {
                continue;
            }

            switch (c)
            {
                case '%':
                    if (i + 2 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]) || !char.IsAsciiHexDigit(text[i + 2]))
                    {
                        return false;
                    }

                    i += 2;
                    break;
                case ':' when allowColon:
                case '@' when allowAt:
                case '/' when allowSlashAndQuestion:
                case '?' when allowQuestion:
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    private static bool IsUnreserved(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
    }

    private static bool IsSubDelimiter(char c)
    {
        return c is '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';
    }
}
