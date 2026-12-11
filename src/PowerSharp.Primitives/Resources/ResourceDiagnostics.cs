// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Resources;

/// <summary>
/// The text that resource diagnostics (PS0530 to PS0540) are made of (FR-DIA-267, FR-DIA-007): it names the target as written and
/// nothing else about the resource. It never carries content of the resource, the message of a resolver exception, or a resolved
/// absolute path; and it removes what a target can hold that must not reach a log, namely user information, query and fragment of a
/// URI, and the payload of a data URI (which is the content itself).
/// </summary>
internal static class ResourceDiagnostics
{
    /// <summary>The marker that stands for the query and the fragment of a URI, and for the payload of a data URI, after redaction.</summary>
    internal const string Redacted = "[redacted]";

    private const string DataPrefix = "data:";
    private const string AuthorityPrefix = "//";
    private const string SchemeAuthoritySeparator = "://";

    /// <summary>
    /// Makes a target fit for a message or an argument: removes user information, query, fragment and data payload, then truncates
    /// to 64 characters and escapes control characters as FR-DIA-007 says.
    /// </summary>
    /// <param name="target">The target as written, a redirect target, or <see langword="null"/>.</param>
    /// <returns>The safe text; empty for <see langword="null"/> or an empty target.</returns>
    internal static string Target(string? target)
    {
        return MessageText.Sanitize(Redact(target));
    }

    /// <summary>
    /// Makes a reason that a resolver gave, or that the library chose, fit for an argument. The text is the resolver's own; it is
    /// truncated and escaped like every value that does not come from the library, and a resolver must not put content into it.
    /// </summary>
    /// <param name="reason">The reason, or <see langword="null"/>.</param>
    /// <param name="fallback">The text to use when there is no reason.</param>
    /// <returns>The safe text.</returns>
    internal static string Reason(string? reason, string fallback)
    {
        return MessageText.Sanitize(string.IsNullOrEmpty(reason) ? fallback : reason);
    }

    /// <summary>Gets the name of the type of an exception: the only thing about a resolver failure that a diagnostic carries.</summary>
    /// <param name="exception">The exception; its message, data, stack and inner exceptions are not looked at.</param>
    /// <returns>The full type name.</returns>
    internal static string ExceptionType(Exception exception)
    {
        return exception.GetType().FullName ?? exception.GetType().Name;
    }

    /// <summary>Removes from a target what must never be logged, without truncating or escaping.</summary>
    /// <param name="target">The target, or <see langword="null"/>.</param>
    /// <returns>The target as written, except for the removed parts.</returns>
    internal static string Redact(string? target)
    {
        if (string.IsNullOrEmpty(target))
        {
            return string.Empty;
        }

        ReadOnlySpan<char> text = target.AsSpan().TrimStart();
        if (text.StartsWith(DataPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return RedactData(text);
        }

        // The query and the fragment come first: they can hold anything, including "@" and "//".
        string suffix = string.Empty;
        int cut = text.IndexOfAny('?', '#');
        if (cut >= 0)
        {
            suffix = (text[cut] == '?' ? "?" : "#") + Redacted;
            text = text[..cut];
        }

        int authority = AuthorityStart(text);
        if (authority >= 0)
        {
            ReadOnlySpan<char> rest = text[authority..];
            int end = rest.IndexOfAny('/', '\\');
            ReadOnlySpan<char> host = end < 0 ? rest : rest[..end];
            int at = host.LastIndexOf('@');
            if (at >= 0)
            {
                // "scheme://user:secret@host/path" becomes "scheme://host/path".
                return string.Concat(text[..authority], text[(authority + at + 1)..], suffix);
            }
        }

        return cut < 0 ? target : string.Concat(text, suffix);
    }

    private static string RedactData(ReadOnlySpan<char> text)
    {
        // A data URI is its content: keep the media type and the encoding up to the comma, drop the payload.
        int comma = text.IndexOf(',');
        if (comma < 0)
        {
            return string.Concat(text[..DataPrefix.Length], Redacted);
        }

        return comma == text.Length - 1 ? text.ToString() : string.Concat(text[..(comma + 1)], Redacted);
    }

    // The index of the first character of the authority in "scheme://authority/..." or "//authority/...", otherwise -1.
    private static int AuthorityStart(ReadOnlySpan<char> text)
    {
        if (text.StartsWith(AuthorityPrefix, StringComparison.Ordinal))
        {
            return AuthorityPrefix.Length;
        }

        int separator = text.IndexOf(SchemeAuthoritySeparator, StringComparison.Ordinal);
        if (separator <= 0)
        {
            return -1;
        }

        // Only a scheme (RFC 3986 section 3.1) may stand before "://"; "a/b://c" is a path.
        ReadOnlySpan<char> scheme = text[..separator];
        if (!char.IsAsciiLetter(scheme[0]))
        {
            return -1;
        }

        foreach (char c in scheme)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '-' or '.'))
            {
                return -1;
            }
        }

        return separator + SchemeAuthoritySeparator.Length;
    }
}
