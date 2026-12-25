// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Html;

/// <summary>
/// Reads the addresses of a document: the steps of the WHATWG URL parser that come before the parts of an address, and the resolution of RFC 3986 section 5.2
/// against the base address (FR-IMP-365, FR-IMP-402). Nothing is opened or looked up.
/// </summary>
internal sealed class LinkMapper
{
    private static readonly FrozenSet<string> s_special = FrozenSet.Create(StringComparer.Ordinal, "ftp", "file", "http", "https", "ws", "wss");

    private readonly FrozenSet<string> _schemes;
    private readonly ImportDiagnosticAggregator? _diagnostics;

    /// <summary>Initializes the mapper of one import.</summary>
    /// <param name="baseUri">The base address, which is absolute, or <see langword="null"/>.</param>
    /// <param name="schemes">The schemes that links may have.</param>
    /// <param name="diagnostics">Receives PS3134 for every link that is left out.</param>
    internal LinkMapper(Uri? baseUri, IReadOnlyList<string> schemes, ImportDiagnosticAggregator? diagnostics)
    {
        BaseUri = baseUri;
        _schemes = schemes.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        _diagnostics = diagnostics;
    }

    /// <summary>Gets the base address, or <see langword="null"/>.</summary>
    internal Uri? BaseUri { get; }

    /// <summary>Finds the base address of a document: that of the caller, else the first <c>base</c> element with a usable address (FR-IMP-402).</summary>
    /// <param name="given">The address of the options, or <see langword="null"/>.</param>
    /// <param name="document">The document.</param>
    /// <param name="sourceUrl">The address that a clipboard text names as its source, or <see langword="null"/>.</param>
    /// <returns>The address, or <see langword="null"/>.</returns>
    internal static Uri? FindBase(Uri? given, HtmlDocument document, string? sourceUrl)
    {
        if (given is not null)
        {
            return given;
        }

        Uri? source = sourceUrl is not null && Resolve(sourceUrl, null) is { Scheme: "http" or "https" } known ? known : null;
        foreach (HtmlNode node in document.Head.Children)
        {
            if (node.IsElement("base") && node.GetAttribute("href") is { } href && Resolve(href, source) is { Scheme: "http" or "https" } address)
            {
                return address;
            }
        }

        return source;
    }

    /// <summary>Makes the hyperlink of an <c>a</c> element.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The hyperlink, or <see langword="null"/> when the text has none.</returns>
    internal Hyperlink? Map(HtmlNode element)
    {
        if (element.GetAttribute("href") is not { } href)
        {
            return null;
        }

        string text = Clean(href);

        // An empty address and a fragment are places in the document that is imported.
        if (text.Length == 0 || text[0] == '#')
        {
            return null;
        }

        string? scheme = SchemeOf(text);
        if (scheme is not null && !ResourceUris.IsSchemeAllowed(scheme, _schemes))
        {
            return Reject(scheme);
        }

        if (Resolve(text, BaseUri) is not { } address)
        {
            return Reject(scheme ?? "relative");
        }

        // A relative address takes the scheme of the base, which can be one that links may not have.
        if (!ResourceUris.IsSchemeAllowed(address.Scheme, _schemes))
        {
            return Reject(address.Scheme);
        }

        var link = Hyperlink.ToUrl(address.AbsoluteUri, allowUnsafeScheme: true);
        return element.GetAttribute("title") is { } title && ToolTip(title) is { Length: > 0 } tip ? link with { Tooltip = tip } : link;
    }

    /// <summary>Resolves an address of the document.</summary>
    /// <param name="reference">The value of an attribute.</param>
    /// <param name="baseUri">The base address, or <see langword="null"/>.</param>
    /// <returns>The absolute address, or <see langword="null"/> when there is none.</returns>
    internal static Uri? Resolve(string reference, Uri? baseUri)
    {
        string text = Clean(reference);
        string? scheme = SchemeOf(text);
        if (scheme is not null ? s_special.Contains(scheme) : baseUri is not null && s_special.Contains(baseUri.Scheme))
        {
            text = WithSlashes(text, scheme);
        }

        return ResourceUris.TryResolve(EscapePercent(text), baseUri, out Uri? resolved) && resolved is { IsAbsoluteUri: true } ? resolved : null;
    }

    /// <summary>Gets the scheme that an address names.</summary>
    /// <param name="text">The address after <see cref="Clean"/>.</param>
    /// <returns>The scheme in lower case, or <see langword="null"/> for a relative address.</returns>
    internal static string? SchemeOf(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == ':')
            {
                return i == 0 ? null : text[..i].ToLowerInvariant();
            }

            if (!(char.IsAsciiLetter(c) || (i > 0 && (char.IsAsciiDigit(c) || c is '+' or '-' or '.'))))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>Removes what the URL parser removes first: control characters and spaces at both ends, and tabs and line breaks everywhere.</summary>
    /// <param name="address">The address as the document has it.</param>
    /// <returns>The address.</returns>
    internal static string Clean(string address)
    {
        ReadOnlySpan<char> text = address;
        while (!text.IsEmpty && text[0] <= ' ')
        {
            text = text[1..];
        }

        while (!text.IsEmpty && text[^1] <= ' ')
        {
            text = text[..^1];
        }

        if (!text.ContainsAny('\t', '\n', '\r'))
        {
            return text.Length == address.Length ? address : text.ToString();
        }

        var result = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is not ('\t' or '\n' or '\r'))
            {
                result.Append(c);
            }
        }

        return result.ToString();
    }

    // In an address with a special scheme a backslash is a slash, and any number of slashes stands before the host.
    private static string WithSlashes(string text, string? scheme)
    {
        int end = text.AsSpan().IndexOfAny('?', '#');
        end = end < 0 ? text.Length : end;
        string path = text[..end].Replace('\\', '/');
        if (scheme is not null and not "file")
        {
            path = scheme + "://" + path[(scheme.Length + 1)..].TrimStart('/');
        }

        return end == text.Length ? path : path + text[end..];
    }

    // The URL parser keeps a percent sign that starts no escape; RFC 3986 has it only as %25.
    private static string EscapePercent(string text)
    {
        if (!text.Contains('%', StringComparison.Ordinal))
        {
            return text;
        }

        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            result.Append(text[i]);
            if (text[i] == '%' && !(i + 2 < text.Length && char.IsAsciiHexDigit(text[i + 1]) && char.IsAsciiHexDigit(text[i + 2])))
            {
                result.Append("25");
            }
        }

        return result.ToString();
    }

    private static string ToolTip(string title)
    {
        var result = new StringBuilder(title.Length);
        foreach (Rune rune in title.EnumerateRunes())
        {
            if (rune.Value is '\t' or '\n' or '\r')
            {
                result.Append(' ');
            }
            else if (rune.Value >= ' ' && rune.Value is not (0xFFFE or 0xFFFF))
            {
                result.Append(rune);
            }
        }

        return result.ToString().Trim();
    }

    private Hyperlink? Reject(string scheme)
    {
        _diagnostics?.Report(DiagnosticDescriptors.HtmlUrlRejected, [new KeyValuePair<string, string>("scheme", PowerSharp.Primitives.Diagnostics.MessageText.Sanitize(scheme))]);
        return null;
    }
}
