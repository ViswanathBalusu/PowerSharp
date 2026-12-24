// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Primitives.Resources;

/// <summary>The outcome of <see cref="ResourceUris.Evaluate"/>: what the resolution service does with a target.</summary>
public enum ResourceTargetOutcome
{
    /// <summary>
    /// The target is a valid URI reference whose scheme is allowed. The resolution service goes on: it decodes a <c>data:</c> URI
    /// when the options ask for it and otherwise passes the request to the resolver.
    /// </summary>
    Accepted,

    /// <summary>The target is empty or is not a URI reference (RFC 3986); the service reports PS0534.</summary>
    Malformed,

    /// <summary>
    /// The scheme of the target is not in the allowed set, or is one of the always-denied schemes (FR-DIA-260); the service reports
    /// PS0535 and does not call a resolver.
    /// </summary>
    SchemeNotAllowed,
}

/// <summary>
/// The result of <see cref="ResourceUris.Evaluate"/> (spec 05 section 6.6, steps 1 to 3).
/// </summary>
/// <param name="Outcome">What to do with the target.</param>
/// <param name="Scheme">
/// The scheme of the resolved URI in lower case, for example <c>file</c>; <see langword="null"/> when the target is a relative
/// reference and there is no base URI, or when the target is malformed and has no recognizable scheme.
/// </param>
/// <param name="ResolvedUri">
/// The absolute URI of the target after resolution against the base URI. It is <see langword="null"/> when the outcome is not
/// <see cref="ResourceTargetOutcome.Accepted"/>, when the target is relative and there is no base URI, and for a <c>data:</c> URI
/// that <see cref="Uri"/> cannot represent (a data URI is decoded from its text, not from this value).
/// </param>
public sealed record ResourceTargetCheck(ResourceTargetOutcome Outcome, string? Scheme, Uri? ResolvedUri);

/// <summary>
/// URI handling for external resources (spec 05 section 6.6 steps 2 and 3, FR-DIA-232, FR-DIA-235, FR-DIA-260): parsing a target as
/// a URI reference, resolving it against a base URI, the scheme policy, and the normalization that compares URIs. Relative
/// references are resolved by the algorithm of RFC 3986 section 5.2, which gives the same result on every platform; the text
/// that is parsed is the document's, not the platform's idea of a path.
/// </summary>
/// <remarks>
/// <para>
/// The class never touches the file system or the network: it only transforms text. All members are thread-safe.
/// </para>
/// <para>
/// Targets in real documents are not always strict URI references. A target may hold spaces or non-ASCII characters, which are
/// percent-encoded as UTF-8 in the resolved URI (RFC 3987 section 3.1). A control character, an invalid percent escape, an
/// invalid scheme or a character that cannot be in a host makes the target malformed. In the path of a <c>file:</c> URI a backslash is
/// a separator, because PowerPoint writes linked files as <c>file:///C:\folder\song.wav</c>.
/// </para>
/// </remarks>
public static class ResourceUris
{
    private const string HexDigits = "0123456789ABCDEF";

    private static readonly FrozenSet<string> s_alwaysDenied =
        FrozenSet.ToFrozenSet(["javascript", "vbscript", "mhtml", "jar", "smb"], StringComparer.Ordinal);

    /// <summary>
    /// Gets the schemes that are denied whatever the allowed set says (FR-DIA-260): <c>javascript</c>, <c>vbscript</c>,
    /// <c>mhtml</c>, <c>jar</c> and <c>smb</c>, in lower case.
    /// </summary>
    public static IReadOnlySet<string> AlwaysDeniedSchemes => s_alwaysDenied;

    /// <summary>
    /// Tells whether a scheme may be passed to a resolver: it is in <paramref name="allowedSchemes"/>, compared without regard to
    /// case, and is not one of <see cref="AlwaysDeniedSchemes"/> (FR-DIA-260).
    /// </summary>
    /// <param name="scheme">The scheme, without the colon.</param>
    /// <param name="allowedSchemes">The schemes that the options allow.</param>
    /// <returns><see langword="true"/> when the scheme is allowed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scheme"/> or <paramref name="allowedSchemes"/> is <see langword="null"/>.</exception>
    public static bool IsSchemeAllowed(string scheme, IReadOnlySet<string> allowedSchemes)
    {
        ArgumentNullException.ThrowIfNull(scheme);
        ArgumentNullException.ThrowIfNull(allowedSchemes);

        string lower = ToAsciiLower(scheme);
        if (s_alwaysDenied.Contains(lower))
        {
            return false;
        }

        if (allowedSchemes.Contains(lower))
        {
            return true;
        }

        // A caller's set may be case-sensitive and hold "File"; the sets are a handful of entries.
        foreach (string allowed in allowedSchemes)
        {
            if (string.Equals(allowed, lower, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks a target as steps 1 to 3 of the resolution pipeline do (spec 05 section 6.6): rejects an empty or malformed target,
    /// resolves a relative one against <paramref name="baseUri"/>, and applies the scheme policy (FR-DIA-260) to the scheme of the
    /// resolved URI, or to the scheme that the target names even when the rest of it is malformed.
    /// </summary>
    /// <param name="target">The target as written in the document. Leading and trailing white space is ignored.</param>
    /// <param name="baseUri">The absolute base URI for relative targets, or <see langword="null"/> when there is none.</param>
    /// <param name="allowedSchemes">The schemes that the options allow.</param>
    /// <returns>The outcome with the resolved URI; see <see cref="ResourceTargetCheck"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="allowedSchemes"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseUri"/> is not absolute.</exception>
    public static ResourceTargetCheck Evaluate(string target, Uri? baseUri, IReadOnlySet<string> allowedSchemes)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(allowedSchemes);
        ThrowIfRelative(baseUri);

        string text = target.Trim(' ', '\t', '\r', '\n', '\f');
        if (text.Length == 0)
        {
            return new ResourceTargetCheck(ResourceTargetOutcome.Malformed, null, null);
        }

        // The scheme policy runs before anything else that could fail: a javascript: target is denied, not "malformed".
        string? written = GetScheme(text);
        if (written is not null && !IsSchemeAllowed(written, allowedSchemes))
        {
            return new ResourceTargetCheck(ResourceTargetOutcome.SchemeNotAllowed, written, null);
        }

        if (written == "data")
        {
            // The payload of a data URI is arbitrary text (RFC 2397); DataUri checks it. The URI value is only for resolvers.
            return new ResourceTargetCheck(
                ResourceTargetOutcome.Accepted,
                written,
                Uri.TryCreate(text, UriKind.Absolute, out Uri? dataUri) ? dataUri : null);
        }

        if (!TryParse(text, out Parts reference))
        {
            return new ResourceTargetCheck(ResourceTargetOutcome.Malformed, written, null);
        }

        Parts resolved;
        if (reference.Scheme is not null)
        {
            resolved = reference with { Path = HasHierarchicalPath(reference) ? RemoveDotSegments(reference.Path) : reference.Path };
        }
        else if (baseUri is null)
        {
            return new ResourceTargetCheck(ResourceTargetOutcome.Accepted, null, null);
        }
        else
        {
            if (!TryParse(baseUri.AbsoluteUri, out Parts basis) || basis.Scheme is null)
            {
                throw new ArgumentException("The value is not a valid absolute URI.", nameof(baseUri));
            }

            resolved = Resolve(reference, basis);
        }

        string resolvedScheme = resolved.Scheme!;
        if (!IsSchemeAllowed(resolvedScheme, allowedSchemes))
        {
            return new ResourceTargetCheck(ResourceTargetOutcome.SchemeNotAllowed, resolvedScheme, null);
        }

        return Uri.TryCreate(Recompose(Encode(resolved)), UriKind.Absolute, out Uri? uri)
            ? new ResourceTargetCheck(ResourceTargetOutcome.Accepted, resolvedScheme, uri)
            : new ResourceTargetCheck(ResourceTargetOutcome.Malformed, resolvedScheme, null);
    }

    /// <summary>
    /// Resolves a URI reference against a base URI by the algorithm of RFC 3986 section 5.2 (strict), for example when a resolver
    /// redirects to a relative target.
    /// </summary>
    /// <param name="reference">The URI reference: an absolute URI or a relative reference.</param>
    /// <param name="baseUri">The absolute base URI, or <see langword="null"/> when there is none.</param>
    /// <param name="resolved">
    /// The absolute URI, or <see langword="null"/> when <paramref name="reference"/> is relative and there is no base URI.
    /// </param>
    /// <returns>
    /// <see langword="true"/> when the reference is well formed; <see langword="false"/> when it is malformed or when <see cref="Uri"/>
    /// cannot represent the result (for example a one-letter scheme, which <see cref="Uri"/> reads as a drive letter).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="baseUri"/> is not absolute.</exception>
    public static bool TryResolve(string reference, Uri? baseUri, out Uri? resolved)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ThrowIfRelative(baseUri);

        resolved = null;
        string text = reference.Trim(' ', '\t', '\r', '\n', '\f');
        if (!TryParse(text, out Parts parsed))
        {
            return false;
        }

        if (parsed.Scheme is null && baseUri is null)
        {
            return true;
        }

        Parts target = parsed;
        if (parsed.Scheme is null)
        {
            if (!TryParse(baseUri!.AbsoluteUri, out Parts basis) || basis.Scheme is null)
            {
                throw new ArgumentException("The value is not a valid absolute URI.", nameof(baseUri));
            }

            target = Resolve(parsed, basis);
        }
        else if (HasHierarchicalPath(parsed))
        {
            target = parsed with { Path = RemoveDotSegments(parsed.Path) };
        }

        return Uri.TryCreate(Recompose(Encode(target)), UriKind.Absolute, out resolved);
    }

    /// <summary>
    /// Normalizes an absolute URI as RFC 3986 section 6.2.2 and 6.2.3 describe, to a text that is equal for equivalent URIs: the
    /// scheme and the host in lower case, percent escapes in upper case and, for unreserved characters, decoded (<c>%7E</c> is
    /// <c>~</c>), dot segments removed, an empty path of a URI with an authority made <c>/</c>, and a default port dropped.
    /// The fragment is dropped too, because it names a place in the resource and never reaches a resolver.
    /// </summary>
    /// <param name="uri">The absolute URI.</param>
    /// <returns>The normalized text, for comparing and for use as a dictionary key; it is not meant to be displayed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="uri"/> is not absolute.</exception>
    public static string Normalize(Uri uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        if (!uri.IsAbsoluteUri)
        {
            throw new ArgumentException("The value must be an absolute URI.", nameof(uri));
        }

        if (!TryParse(uri.AbsoluteUri, out Parts parts) || parts.Scheme is null)
        {
            throw new ArgumentException("The value cannot be normalized.", nameof(uri));
        }

        string? authority = parts.Authority is null ? null : NormalizeAuthority(parts.Scheme, parts.Authority);
        string path = NormalizePercent(parts.Path);
        if (HasHierarchicalPath(parts))
        {
            path = RemoveDotSegments(path);
        }

        if (authority is not null && path.Length == 0)
        {
            path = "/";
        }

        string? query = parts.Query is null ? null : NormalizePercent(parts.Query);
        return Recompose(new Parts(parts.Scheme, authority, path, query, null));
    }

    // ------------------------------------------------------------------ parsing

    private readonly record struct Parts(string? Scheme, string? Authority, string Path, string? Query, string? Fragment);

    // The scheme that a reference names, in lower case, or null when it is a relative reference (RFC 3986 section 4.2: the first
    // segment of a relative path holds no colon, so a colon before any of "/?#" ends a scheme).
    private static string? GetScheme(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '/' or '?' or '#')
            {
                return null;
            }

            if (c == ':')
            {
                return i > 0 && IsSchemeName(text.AsSpan(0, i)) ? ToAsciiLower(text[..i]) : null;
            }
        }

        return null;
    }

    private static bool IsSchemeName(ReadOnlySpan<char> scheme)
    {
        if (scheme.IsEmpty || !char.IsAsciiLetter(scheme[0]))
        {
            return false;
        }

        foreach (char c in scheme[1..])
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('+' or '-' or '.'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryParse(string text, out Parts parts)
    {
        parts = default;
        if (!IsWellFormedText(text))
        {
            return false;
        }

        int position = 0;
        string? scheme = null;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '/' or '?' or '#')
            {
                break;
            }

            if (c == ':')
            {
                if (i == 0 || !IsSchemeName(text.AsSpan(0, i)))
                {
                    return false;
                }

                scheme = ToAsciiLower(text[..i]);
                position = i + 1;
                break;
            }
        }

        string? authority = null;
        if (text.AsSpan(position).StartsWith("//", StringComparison.Ordinal))
        {
            int start = position + 2;
            int end = start;
            while (end < text.Length && text[end] is not ('/' or '?' or '#'))
            {
                end++;
            }

            authority = text[start..end];
            if (!IsValidAuthority(authority))
            {
                return false;
            }

            position = end;
        }

        int pathEnd = position;
        while (pathEnd < text.Length && text[pathEnd] is not ('?' or '#'))
        {
            pathEnd++;
        }

        string path = text[position..pathEnd];
        string? query = null;
        string? fragment = null;
        position = pathEnd;
        if (position < text.Length && text[position] == '?')
        {
            int queryEnd = text.IndexOf('#', position);
            queryEnd = queryEnd < 0 ? text.Length : queryEnd;
            query = text[(position + 1)..queryEnd];
            position = queryEnd;
        }

        if (position < text.Length)
        {
            fragment = text[(position + 1)..];
        }

        // PowerPoint writes a linked file as file:///C:\folder\song.wav. Uri reads the escaped form of the backslash as a part of the drive and refuses the whole target.
        if (scheme == "file")
        {
            path = path.Replace('\\', '/');
        }

        parts = new Parts(scheme, authority, path, query, fragment);
        return true;
    }

    // No control character, every '%' is followed by two hexadecimal digits, and surrogates are paired.
    private static bool IsWellFormedText(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c < 0x20 || c == 0x7F)
            {
                return false;
            }

            if (c == '%')
            {
                if (i + 2 >= text.Length || !char.IsAsciiHexDigit(text[i + 1]) || !char.IsAsciiHexDigit(text[i + 2]))
                {
                    return false;
                }
            }
            else if (char.IsHighSurrogate(c))
            {
                if (i + 1 >= text.Length || !char.IsLowSurrogate(text[i + 1]))
                {
                    return false;
                }

                i++;
            }
            else if (char.IsLowSurrogate(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsValidAuthority(string authority)
    {
        foreach (char c in authority)
        {
            bool valid = char.IsAsciiLetterOrDigit(c)
                || c > 0x7F
                || c is '-' or '.' or '_' or '~' or '%' or '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=' or ':' or '@' or '[' or ']';
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }

    private static bool HasHierarchicalPath(Parts parts)
    {
        return parts.Authority is not null || parts.Path.StartsWith('/');
    }

    // ------------------------------------------------------------------ RFC 3986 section 5

    private static Parts Resolve(Parts reference, Parts basis)
    {
        string? authority;
        string path;
        string? query;
        if (reference.Authority is not null)
        {
            authority = reference.Authority;
            path = RemoveDotSegments(reference.Path);
            query = reference.Query;
        }
        else
        {
            if (reference.Path.Length == 0)
            {
                path = basis.Path;
                query = reference.Query ?? basis.Query;
            }
            else
            {
                path = reference.Path[0] == '/'
                    ? RemoveDotSegments(reference.Path)
                    : RemoveDotSegments(Merge(basis, reference.Path));
                query = reference.Query;
            }

            authority = basis.Authority;
        }

        return new Parts(basis.Scheme, authority, path, query, reference.Fragment);
    }

    private static string Merge(Parts basis, string referencePath)
    {
        if (basis.Authority is not null && basis.Path.Length == 0)
        {
            return "/" + referencePath;
        }

        int lastSlash = basis.Path.LastIndexOf('/');
        return lastSlash < 0 ? referencePath : string.Concat(basis.Path.AsSpan(0, lastSlash + 1), referencePath);
    }

    // RFC 3986 section 5.2.4, step by step.
    private static string RemoveDotSegments(string path)
    {
        if (path.Length == 0 || !path.Contains('.', StringComparison.Ordinal))
        {
            return path;
        }

        StringBuilder output = new(path.Length);
        ReadOnlySpan<char> input = path;
        while (!input.IsEmpty)
        {
            if (input.StartsWith("../", StringComparison.Ordinal))
            {
                input = input[3..];
            }
            else if (input.StartsWith("./", StringComparison.Ordinal))
            {
                input = input[2..];
            }
            else if (input.StartsWith("/./", StringComparison.Ordinal))
            {
                input = input[2..];
            }
            else if (input.SequenceEqual("/."))
            {
                input = "/";
            }
            else if (input.StartsWith("/../", StringComparison.Ordinal))
            {
                input = input[3..];
                RemoveLastSegment(output);
            }
            else if (input.SequenceEqual("/.."))
            {
                input = "/";
                RemoveLastSegment(output);
            }
            else if (input.SequenceEqual(".") || input.SequenceEqual(".."))
            {
                input = default;
            }
            else
            {
                int next = input[0] == '/' ? input[1..].IndexOf('/') + 1 : input.IndexOf('/');
                if (next <= 0)
                {
                    next = input.Length;
                }

                output.Append(input[..next]);
                input = input[next..];
            }
        }

        return output.ToString();
    }

    private static void RemoveLastSegment(StringBuilder output)
    {
        int length = output.Length;
        while (length > 0 && output[length - 1] != '/')
        {
            length--;
        }

        output.Length = length > 0 ? length - 1 : 0;
    }

    // ------------------------------------------------------------------ composition and encoding

    private static string Recompose(Parts parts)
    {
        StringBuilder builder = new();
        if (parts.Scheme is not null)
        {
            builder.Append(parts.Scheme).Append(':');
        }

        if (parts.Authority is not null)
        {
            builder.Append("//").Append(parts.Authority);
        }

        builder.Append(parts.Path);
        if (parts.Query is not null)
        {
            builder.Append('?').Append(parts.Query);
        }

        if (parts.Fragment is not null)
        {
            builder.Append('#').Append(parts.Fragment);
        }

        return builder.ToString();
    }

    // Percent-encodes the characters that a URI cannot hold (space, quotes, brackets of the path, non-ASCII) as UTF-8.
    private static Parts Encode(Parts parts)
    {
        return parts with
        {
            Path = EncodeIllegal(parts.Path),
            Query = parts.Query is null ? null : EncodeIllegal(parts.Query),
            Fragment = parts.Fragment is null ? null : EncodeIllegal(parts.Fragment),
        };
    }

    private static string EncodeIllegal(string text)
    {
        bool clean = true;
        foreach (char c in text)
        {
            if (!IsLegal(c))
            {
                clean = false;
                break;
            }
        }

        if (clean)
        {
            return text;
        }

        StringBuilder builder = new(text.Length + 8);
        Span<byte> buffer = stackalloc byte[4];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (IsLegal(c))
            {
                builder.Append(c);
                continue;
            }

            var rune = Rune.GetRuneAt(text, i);
            if (!rune.IsBmp)
            {
                i++;
            }

            int count = rune.EncodeToUtf8(buffer);
            for (int b = 0; b < count; b++)
            {
                AppendEscape(builder, buffer[b]);
            }
        }

        return builder.ToString();
    }

    private static bool IsLegal(char c)
    {
        return IsUnreserved(c) || c is '%' or ':' or '/' or '?' or '#' or '[' or ']' or '@' or '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';
    }

    private static bool IsUnreserved(char c)
    {
        return char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~';
    }

    private static void AppendEscape(StringBuilder builder, byte value)
    {
        builder.Append('%').Append(HexDigits[value >> 4]).Append(HexDigits[value & 0xF]);
    }

    // ------------------------------------------------------------------ normalization

    private static string NormalizeAuthority(string scheme, string authority)
    {
        string userInfo = string.Empty;
        string hostAndPort = authority;
        int at = authority.LastIndexOf('@');
        if (at >= 0)
        {
            userInfo = NormalizePercent(authority[..at]) + "@";
            hostAndPort = authority[(at + 1)..];
        }

        string host = hostAndPort;
        string port = string.Empty;
        int colon = hostAndPort.LastIndexOf(':');
        if (colon >= 0 && hostAndPort.IndexOf(']', colon) < 0)
        {
            host = hostAndPort[..colon];
            port = hostAndPort[(colon + 1)..];
        }

        host = ToAsciiLower(NormalizePercent(host));
        if (port.Length == 0 || port == DefaultPort(scheme))
        {
            return userInfo + host;
        }

        return userInfo + host + ":" + port;
    }

    private static string? DefaultPort(string scheme)
    {
        return scheme switch
        {
            "http" or "ws" => "80",
            "https" or "wss" => "443",
            "ftp" => "21",
            _ => null,
        };
    }

    // Percent escapes in upper case, unreserved characters decoded (RFC 3986 section 6.2.2.1 and 6.2.2.2), illegal characters encoded.
    private static string NormalizePercent(string text)
    {
        StringBuilder builder = new(text.Length);
        Span<byte> buffer = stackalloc byte[4];
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '%')
            {
                int value = (HexValue(text[i + 1]) << 4) | HexValue(text[i + 2]);
                if (IsUnreserved((char)value))
                {
                    builder.Append((char)value);
                }
                else
                {
                    AppendEscape(builder, (byte)value);
                }

                i += 2;
            }
            else if (IsLegal(c))
            {
                builder.Append(c);
            }
            else
            {
                var rune = Rune.GetRuneAt(text, i);
                if (!rune.IsBmp)
                {
                    i++;
                }

                int count = rune.EncodeToUtf8(buffer);
                for (int b = 0; b < count; b++)
                {
                    AppendEscape(builder, buffer[b]);
                }
            }
        }

        return builder.ToString();
    }

    private static int HexValue(char c)
    {
        return c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;
    }

    private static string ToAsciiLower(string text)
    {
        bool hasUpper = false;
        foreach (char c in text)
        {
            if (char.IsAsciiLetterUpper(c))
            {
                hasUpper = true;
                break;
            }
        }

        if (!hasUpper)
        {
            return text;
        }

        return string.Create(text.Length, text, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = char.IsAsciiLetterUpper(c) ? (char)(c | 0x20) : c;
            }
        });
    }

    private static void ThrowIfRelative(Uri? baseUri)
    {
        if (baseUri is { IsAbsoluteUri: false })
        {
            throw new ArgumentException("The value must be an absolute URI.", nameof(baseUri));
        }
    }
}
