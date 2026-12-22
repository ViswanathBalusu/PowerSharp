// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Export.Web.Html;

/// <summary>The directives of the content security policy that a web export fills, in the order in which they are written.</summary>
internal enum CspDirective
{
    /// <summary><c>img-src</c>.</summary>
    Image = 0,

    /// <summary><c>media-src</c>.</summary>
    Media = 1,

    /// <summary><c>font-src</c>.</summary>
    Font = 2,

    /// <summary><c>style-src</c>.</summary>
    Style = 3,

    /// <summary><c>script-src</c>.</summary>
    Script = 4,
}

/// <summary>A source that is not a hash.</summary>
internal enum CspSource
{
    /// <summary><c>'self'</c>: files that the export wrote next to the page.</summary>
    Self = 0,

    /// <summary><c>data:</c>: resources that the export embedded in the page.</summary>
    Data = 1,
}

/// <summary>
/// Builds the content security policy string of a web export (spec 30 FR-WEB-007, IR-WEB-005): <c>default-src 'none'</c>, then the <c>img-src</c>,
/// <c>media-src</c>, <c>font-src</c>, <c>style-src</c> and <c>script-src</c> sources that the files need, with the SHA-256 hash of every inline script
/// and style.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is hashed.</b> A hash source covers the exact text that the browser sees in the element: the UTF-8 bytes of the content of a
/// <c>script</c> or <c>style</c> element after the HTML parser's preprocessing, which turns a carriage return (alone or before a line feed) into a
/// line feed and a NUL into U+FFFD. <see cref="NormalizeInlineText"/> does exactly that, <see cref="WriteInlineScript"/> and
/// <see cref="WriteInlineStyle"/> write the normalized text and hash it, so the hash and the written bytes cannot differ; a caller that writes the
/// element by itself writes <see cref="NormalizeInlineText"/> of its text and passes the same text to <see cref="AddInlineScript"/>. A lone surrogate
/// is written and hashed as U+FFFD, the same replacement the encoder makes.
/// </para>
/// <para>
/// <b>What is not hashed.</b> A <c>script</c> element with a JSON type (<c>application/json</c>) is data, not script, and the policy does not apply to it.
/// A <c>style</c> attribute is hashed with <see cref="AddStyleAttribute"/>, which adds <c>'unsafe-hashes'</c> to <c>style-src</c>, as CSP 3 requires for
/// attributes. No page of PowerSharp has an event-handler attribute (FR-WEB-007), so there is nothing to hash for those.
/// </para>
/// <para>
/// <b>The string.</b> <c>default-src 'none'</c> comes first. A directive that has no source is left out (<c>default-src</c> forbids it). The
/// other directives follow in the order <c>img-src</c>, <c>media-src</c>, <c>font-src</c>, <c>style-src</c>, <c>script-src</c>, separated by <c>; </c>
/// with no trailing separator. In a directive, <c>'self'</c> comes first, then <c>data:</c>, then <c>'unsafe-hashes'</c>, then the hashes in ordinal order, each
/// once. The string therefore depends only on the set of sources and hashes, not on the order in which pages were written or on how many threads wrote
/// them (FR-WEB-002); <see cref="Merge"/> combines the builders of pages that were written in parallel.
/// </para>
/// <para>The builder is not thread-safe. It never reads the clock or the culture.</para>
/// </remarks>
internal sealed class ContentSecurityPolicyBuilder
{
    private const int DirectiveCount = 5;

    private static readonly string[] s_directiveNames = ["img-src", "media-src", "font-src", "style-src", "script-src"];

    private readonly bool[] _self = new bool[DirectiveCount];

    private readonly bool[] _data = new bool[DirectiveCount];

    private readonly SortedSet<string>[] _origins = [.. Enumerable.Range(0, DirectiveCount).Select(static _ => new SortedSet<string>(StringComparer.Ordinal))];

    private readonly SortedSet<string> _scriptHashes = new(StringComparer.Ordinal);

    private readonly SortedSet<string> _styleHashes = new(StringComparer.Ordinal);

    private bool _unsafeHashes;

    /// <summary>Gets the number of different inline scripts that were added.</summary>
    public int InlineScriptCount { get; private set; }

    /// <summary>Gets the number of different inline styles and style attributes that were added.</summary>
    public int InlineStyleCount { get; private set; }

    /// <summary>
    /// Makes a text what the HTML parser makes of the content of a <c>script</c> or <c>style</c> element: a carriage return before a line feed is
    /// dropped, a lone one becomes a line feed, and NUL becomes U+FFFD.
    /// </summary>
    /// <param name="content">The text.</param>
    /// <returns>The text as the browser sees it; <paramref name="content"/> itself when nothing changes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public static string NormalizeInlineText(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.AsSpan().IndexOfAny('\r', '\0') < 0)
        {
            return content;
        }

        var sb = new StringBuilder(content.Length);
        for (int i = 0; i < content.Length; i++)
        {
            char c = content[i];
            if (c == '\r')
            {
                _ = sb.Append('\n');
                if (i + 1 < content.Length && content[i + 1] == '\n')
                {
                    i++;
                }
            }
            else
            {
                _ = sb.Append(c == '\0' ? '\uFFFD' : c);
            }
        }

        return sb.ToString();
    }

    /// <summary>Makes the hash source of a text: <c>'sha256-</c>, the Base64 of the SHA-256 of its UTF-8 bytes, and <c>'</c>. The text is hashed as it is; normalize it first with <see cref="NormalizeInlineText"/>.</summary>
    /// <param name="text">The text of the element.</param>
    /// <returns>The hash source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string HashSource(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return "'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(text))) + "'";
    }

    /// <summary>Allows a source for a directive.</summary>
    /// <param name="directive">The directive.</param>
    /// <param name="source">The source.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="directive"/> or <paramref name="source"/> is not defined.</exception>
    public void Allow(CspDirective directive, CspSource source)
    {
        if (!Enum.IsDefined(directive))
        {
            throw new ArgumentOutOfRangeException(nameof(directive));
        }

        switch (source)
        {
            case CspSource.Self:
                _self[(int)directive] = true;
                break;
            case CspSource.Data:
                _data[(int)directive] = true;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(source));
        }
    }

    /// <summary>Allows what an address that passed the URL policy needs: <c>data:</c>, the origin of an absolute address, or <c>'self'</c>.</summary>
    /// <param name="directive">The directive.</param>
    /// <param name="url">The address.</param>
    public void AllowUrl(CspDirective directive, string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        string text = url.Trim();
        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            Allow(directive, CspSource.Data);
            return;
        }

        // An address without a scheme uses that of the page, and so does a source without one.
        bool isNetworkPath = text.StartsWith("//", StringComparison.Ordinal) || text.StartsWith("\\\\", StringComparison.Ordinal);
        if (!Uri.TryCreate(isNetworkPath ? "https:" + text : text, UriKind.Absolute, out Uri? uri) || uri.IsFile || uri.Host.Length == 0)
        {
            Allow(directive, CspSource.Self);
            return;
        }

        string host = uri.HostNameType == UriHostNameType.Dns ? uri.IdnHost : uri.Host;
        string port = uri.IsDefaultPort ? string.Empty : ":" + uri.Port.ToString(CultureInfo.InvariantCulture);
        _ = _origins[(int)directive].Add((isNetworkPath ? string.Empty : uri.Scheme + "://") + host + port);
    }

    /// <summary>Adds the hash of an inline script to <c>script-src</c>.</summary>
    /// <param name="content">The content of the <c>script</c> element, as it is written (it is normalized here, so a text that is written through <see cref="NormalizeInlineText"/> is hashed correctly).</param>
    /// <returns>The hash source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public string AddInlineScript(string content)
    {
        string source = HashSource(NormalizeInlineText(content));
        if (_scriptHashes.Add(source))
        {
            InlineScriptCount++;
        }

        return source;
    }

    /// <summary>Adds the hash of an inline style to <c>style-src</c>.</summary>
    /// <param name="content">The content of the <c>style</c> element, as it is written.</param>
    /// <returns>The hash source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    public string AddInlineStyle(string content)
    {
        string source = HashSource(NormalizeInlineText(content));
        if (_styleHashes.Add(source))
        {
            InlineStyleCount++;
        }

        return source;
    }

    /// <summary>Adds the hash of the value of a <c>style</c> attribute to <c>style-src</c>, with <c>'unsafe-hashes'</c>.</summary>
    /// <param name="value">The value as the browser reads it: the attribute text with its entities decoded, which is the text before it was escaped.</param>
    /// <returns>The hash source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public string AddStyleAttribute(string value)
    {
        string source = HashSource(NormalizeInlineText(value));
        _unsafeHashes = true;
        if (_styleHashes.Add(source))
        {
            InlineStyleCount++;
        }

        return source;
    }

    /// <summary>Writes an inline <c>script</c> element and adds its hash.</summary>
    /// <param name="writer">The writer; no start tag may be pending except the parent's.</param>
    /// <param name="content">The script text. It must not hold <c>&lt;!--</c> or <c>&lt;/script</c> (the writer refuses it).</param>
    /// <param name="id">The <c>id</c> of the element, or <see langword="null"/> for none.</param>
    /// <returns>The hash source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The content could end the element or open a comment.</exception>
    public string WriteInlineScript(HtmlWriter writer, string content, string? id = null)
    {
        string text = WriteRawElement(writer, "script", content, id);
        return AddInlineScript(text);
    }

    /// <summary>Writes an inline <c>style</c> element and adds its hash.</summary>
    /// <param name="writer">The writer; no start tag may be pending except the parent's.</param>
    /// <param name="content">The style sheet text. It must not hold <c>&lt;!--</c> or <c>&lt;/style</c> (the writer refuses it).</param>
    /// <param name="id">The <c>id</c> of the element, or <see langword="null"/> for none.</param>
    /// <returns>The hash source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The content could end the element or open a comment.</exception>
    public string WriteInlineStyle(HtmlWriter writer, string content, string? id = null)
    {
        string text = WriteRawElement(writer, "style", content, id);
        return AddInlineStyle(text);
    }

    /// <summary>Adds everything that another builder holds, for the pages of an export that were written apart.</summary>
    /// <param name="other">The other builder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    public void Merge(ContentSecurityPolicyBuilder other)
    {
        ArgumentNullException.ThrowIfNull(other);
        for (int i = 0; i < DirectiveCount; i++)
        {
            _self[i] |= other._self[i];
            _data[i] |= other._data[i];
            _origins[i].UnionWith(other._origins[i]);
        }

        foreach (string hash in other._scriptHashes)
        {
            if (_scriptHashes.Add(hash))
            {
                InlineScriptCount++;
            }
        }

        foreach (string hash in other._styleHashes)
        {
            if (_styleHashes.Add(hash))
            {
                InlineStyleCount++;
            }
        }

        _unsafeHashes |= other._unsafeHashes;
    }

    /// <summary>Builds the policy string.</summary>
    /// <returns>For example <c>default-src 'none'; img-src 'self' data:; style-src 'sha256-...'; script-src 'sha256-...'</c>.</returns>
    public string Build()
    {
        var sb = new StringBuilder("default-src 'none'");
        for (int i = 0; i < DirectiveCount; i++)
        {
            bool script = i == (int)CspDirective.Script;
            bool style = i == (int)CspDirective.Style;
            SortedSet<string>? hashes = script ? _scriptHashes : style ? _styleHashes : null;
            if (!_self[i] && !_data[i] && _origins[i].Count == 0 && (hashes is null || hashes.Count == 0))
            {
                continue;
            }

            _ = sb.Append("; ").Append(s_directiveNames[i]);
            if (_self[i])
            {
                _ = sb.Append(" 'self'");
            }

            if (_data[i])
            {
                _ = sb.Append(" data:");
            }

            foreach (string origin in _origins[i])
            {
                _ = sb.Append(' ').Append(origin);
            }

            if (style && _unsafeHashes)
            {
                _ = sb.Append(" 'unsafe-hashes'");
            }

            if (hashes is not null)
            {
                foreach (string hash in hashes)
                {
                    _ = sb.Append(' ').Append(hash);
                }
            }
        }

        return sb.ToString();
    }

    // Writes <name id="..."> text </name>; returns the text that was written.
    private static string WriteRawElement(HtmlWriter writer, string name, string content, string? id)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(content);
        string text = NormalizeInlineText(content);
        _ = writer.StartElement(name);
        if (id is not null)
        {
            _ = writer.Attribute("id", id);
        }

        _ = writer.RawText(text).EndElement();
        return text;
    }
}
