// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PowerSharp.Export.Web.Html;

/// <summary>
/// The markup writer of the web exporters (spec 30 FR-WEB-009, FR-WEB-004): it writes HTML syntax, never XML syntax, and escapes everything it is
/// given through <see cref="HtmlEscaper"/>, so a page is built without the exporters ever concatenating markup by hand.
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> The output is UTF-8 without a byte order mark. Line ends are <c>LF</c>. The writer adds no white space of its own: <see cref="NewLine"/>
/// writes a line end where the exporter wants one. Names are lowercase (<c>^[a-z][a-z0-9-]*$</c> for elements and <c>^[a-z][a-z0-9_.:-]*$</c> for
/// attributes, as <c>IHtmlBuilder</c> requires in FR-WEB-101); a name that does not match is a mistake of the caller and is refused with an
/// <see cref="ArgumentException"/> rather than repaired. Void elements (<c>area</c>, <c>base</c>, <c>br</c>, <c>col</c>, <c>embed</c>, <c>hr</c>,
/// <c>img</c>, <c>input</c>, <c>link</c>, <c>meta</c>, <c>source</c>, <c>track</c>, <c>wbr</c>) are written as a start tag only, without a slash and without an
/// end tag; the caller still calls <see cref="EndElement"/> for them, so that every <see cref="StartElement"/> has its end. All other elements get their
/// end tag.
/// </para>
/// <para>
/// <b>Attributes.</b> They are always written as <c>name="value"</c> with a double-quoted, escaped value, except a boolean attribute, which is the bare
/// name. They are collected until the start tag is complete and written in a fixed order that does not depend on the order of the calls: <c>id</c>,
/// then <c>class</c>, then all others in ordinal order of their names. An attribute that is set twice on one element is refused. Names that start
/// with <c>on</c> (event handlers) are refused always, because no page of PowerSharp has an inline handler (FR-WEB-007).
/// </para>
/// <para>
/// <b>Raw text elements.</b> The content of <c>script</c> and <c>style</c> is not HTML text: <see cref="RawText"/> writes it unchanged after checking that
/// it cannot end the element or open a comment (<c>&lt;/script</c> or <c>&lt;/style</c> in any case, and <c>&lt;!--</c>), and <see cref="Text"/> and child
/// elements are refused there. JSON data goes through <see cref="JsonScript"/>, which escapes it with <see cref="HtmlEscaper.HardenJson"/>.
/// </para>
/// <para>
/// <b>Trust.</b> <see cref="Raw"/> writes markup unchanged and exists for markup that PowerSharp itself produced (slide SVG, the semantic layer, the
/// player). <see cref="UrlAttribute"/> encodes a URL but does not check its scheme; the URL policy does that before.
/// </para>
/// <para>The writer is not thread-safe. <see cref="Dispose"/> flushes it and leaves a stream that it was given open. Elements that are still open at that point are not closed.</para>
/// </remarks>
internal sealed class HtmlWriter : IDisposable
{
    /// <summary>The document type declaration of every page (FR-WEB-008).</summary>
    public const string Doctype = "<!DOCTYPE html>";

    private static readonly UTF8Encoding s_utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

    private static readonly HashSet<string> s_voidElements = new(StringComparer.Ordinal)
    {
        "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr",
    };

    private readonly TextWriter _text;

    private readonly bool _ownsText;

    private readonly StringBuilder _scratch = new();

    private readonly List<KeyValuePair<string, string?>> _attributes = [];

    private readonly Stack<string> _open = new();

    // The element whose start tag is still collecting attributes, or null.
    private string? _pending;

    private bool _disposed;

    /// <summary>Initializes a writer that writes UTF-8 without a byte order mark to a stream. The stream is left open.</summary>
    /// <param name="output">The stream to write to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written to.</exception>
    public HtmlWriter(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written to.", nameof(output));
        }

        _text = new StreamWriter(output, s_utf8, bufferSize: 16 * 1024, leaveOpen: true) { NewLine = "\n" };
        _ownsText = true;
    }

    /// <summary>Initializes a writer that writes to a text writer, for strings and tests. The writer is left open.</summary>
    /// <param name="output">The writer to write to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    public HtmlWriter(TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _text = output;
    }

    /// <summary>Gets the number of elements that are open, including one whose start tag is still collecting attributes.</summary>
    public int OpenElementCount => _open.Count;

    /// <summary>Writes the document type declaration and a line end.</summary>
    /// <returns>This writer.</returns>
    public HtmlWriter WriteDoctype()
    {
        FlushStartTag();
        _text.Write(Doctype);
        _text.Write('\n');
        return this;
    }

    /// <summary>Starts an element. Its attributes are set with the attribute methods until the first content or the end of the element.</summary>
    /// <param name="name">The lowercase element name.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a valid element name.</exception>
    /// <exception cref="InvalidOperationException">The open element is a void element or a raw text element, which cannot have children.</exception>
    public HtmlWriter StartElement(string name)
    {
        RequireValidElementName(name);
        FlushStartTag();
        RequireContentAllowed("an element");
        _pending = name;
        _open.Push(name);
        return this;
    }

    /// <summary>Sets an attribute of the element that was just started.</summary>
    /// <param name="name">The lowercase attribute name; it must not start with <c>on</c>.</param>
    /// <param name="value">The value; it is escaped. <see langword="null"/> is the empty value.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException">The name is not valid, starts with <c>on</c>, or the attribute is already set.</exception>
    /// <exception cref="InvalidOperationException">No start tag is open.</exception>
    public HtmlWriter Attribute(string name, string? value)
    {
        RequirePendingStartTag();
        RequireNewAttribute(name);
        _scratch.Clear();
        HtmlEscaper.AppendAttribute(_scratch, value);
        _attributes.Add(new KeyValuePair<string, string?>(name, _scratch.ToString()));
        return this;
    }

    /// <summary>Sets a boolean attribute, which is written as the bare name.</summary>
    /// <param name="name">The lowercase attribute name; it must not start with <c>on</c>.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException">The name is not valid, starts with <c>on</c>, or the attribute is already set.</exception>
    /// <exception cref="InvalidOperationException">No start tag is open.</exception>
    public HtmlWriter BooleanAttribute(string name)
    {
        RequirePendingStartTag();
        RequireNewAttribute(name);
        _attributes.Add(new KeyValuePair<string, string?>(name, null));
        return this;
    }

    /// <summary>
    /// Sets an attribute whose value is a URL: it is percent-encoded and escaped (<see cref="HtmlEscaper.AppendUrl"/>). The scheme is not checked
    /// here; pass only a URL that the URL policy accepted.
    /// </summary>
    /// <param name="name">The lowercase attribute name; it must not start with <c>on</c>.</param>
    /// <param name="url">The URL. <see langword="null"/> is the empty value.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentException">The name is not valid, starts with <c>on</c>, or the attribute is already set.</exception>
    /// <exception cref="InvalidOperationException">No start tag is open.</exception>
    public HtmlWriter UrlAttribute(string name, string? url)
    {
        RequirePendingStartTag();
        RequireNewAttribute(name);
        _scratch.Clear();
        HtmlEscaper.AppendUrl(_scratch, url);
        _attributes.Add(new KeyValuePair<string, string?>(name, _scratch.ToString()));
        return this;
    }

    /// <summary>Writes text content, escaped.</summary>
    /// <param name="text">The text. <see langword="null"/> is the empty text.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">The open element is a void element or a raw text element.</exception>
    public HtmlWriter Text(string? text)
    {
        FlushStartTag();
        RequireContentAllowed("text");
        _scratch.Clear();
        HtmlEscaper.AppendText(_scratch, text);
        _text.Write(_scratch);
        return this;
    }

    /// <summary>Writes markup that PowerSharp produced itself, unchanged. Never pass text that comes from a document.</summary>
    /// <param name="trustedHtml">The markup.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="trustedHtml"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The open element is a void element or a raw text element.</exception>
    public HtmlWriter Raw(string trustedHtml)
    {
        ArgumentNullException.ThrowIfNull(trustedHtml);
        FlushStartTag();
        RequireContentAllowed("markup");
        _text.Write(trustedHtml);
        return this;
    }

    /// <summary>Writes the content of the open <c>script</c> or <c>style</c> element, unchanged.</summary>
    /// <param name="content">The script or style text. It must not contain <c>&lt;!--</c> or the end tag of the open element (compared without regard to case).</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The content could end the element or open a comment.</exception>
    /// <exception cref="InvalidOperationException">The open element is not <c>script</c> or <c>style</c>.</exception>
    public HtmlWriter RawText(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        FlushStartTag();
        if (_open.Count == 0 || !IsRawTextElement(_open.Peek()))
        {
            throw new InvalidOperationException("Raw text can only be written inside a script or style element.");
        }

        if (content.Contains("<!--", StringComparison.Ordinal) || content.Contains("</" + _open.Peek(), StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The content could close the element or open a comment.", nameof(content));
        }

        _text.Write(content);
        return this;
    }

    /// <summary>
    /// Writes a complete <c>&lt;script type="application/json"&gt;</c> element with a JSON text that is made safe with
    /// <see cref="HtmlEscaper.HardenJson"/> (FR-WEB-004, FR-WEB-162).
    /// </summary>
    /// <param name="id">The <c>id</c> of the element, or <see langword="null"/> for none.</param>
    /// <param name="json">The JSON text; it must be valid JSON.</param>
    /// <returns>This writer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The open element cannot have children.</exception>
    public HtmlWriter JsonScript(string? id, string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        StartElement("script");
        Attribute("type", "application/json");
        if (id is not null)
        {
            Attribute("id", id);
        }

        FlushStartTag();
        _text.Write(HtmlEscaper.HardenJson(json));
        return EndElement();
    }

    /// <summary>Writes a line end.</summary>
    /// <returns>This writer.</returns>
    public HtmlWriter NewLine()
    {
        FlushStartTag();
        _text.Write('\n');
        return this;
    }

    /// <summary>Ends the innermost open element: its end tag, or nothing for a void element.</summary>
    /// <returns>This writer.</returns>
    /// <exception cref="InvalidOperationException">No element is open.</exception>
    public HtmlWriter EndElement()
    {
        if (_open.Count == 0)
        {
            throw new InvalidOperationException("There is no open element to end.");
        }

        FlushStartTag();
        string name = _open.Pop();
        if (!s_voidElements.Contains(name))
        {
            _text.Write("</");
            _text.Write(name);
            _text.Write('>');
        }

        return this;
    }

    /// <summary>Ends every open element, innermost first.</summary>
    /// <returns>The number of elements that were open.</returns>
    public int EndAllElements()
    {
        int count = _open.Count;
        while (_open.Count > 0)
        {
            _ = EndElement();
        }

        return count;
    }

    /// <summary>Completes a pending start tag and flushes the output.</summary>
    public void Flush()
    {
        FlushStartTag();
        _text.Flush();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Flush();
        if (_ownsText)
        {
            _text.Dispose();
        }
    }

    /// <summary>Tells whether an element is a void element (no content and no end tag).</summary>
    /// <param name="name">The lowercase element name.</param>
    /// <returns><see langword="true"/> for a void element.</returns>
    public static bool IsVoidElement(string name)
    {
        return s_voidElements.Contains(name);
    }

    /// <summary>Tells whether a text is a valid element name: <c>^[a-z][a-z0-9-]*$</c>.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    public static bool IsValidElementName(string? name)
    {
        if (string.IsNullOrEmpty(name) || !char.IsAsciiLetterLower(name[0]))
        {
            return false;
        }

        foreach (char c in name.AsSpan(1))
        {
            if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a text is a valid attribute name: <c>^[a-z][a-z0-9_.:-]*$</c>.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    public static bool IsValidAttributeName(string? name)
    {
        if (string.IsNullOrEmpty(name) || !char.IsAsciiLetterLower(name[0]))
        {
            return false;
        }

        foreach (char c in name.AsSpan(1))
        {
            if (!(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '_' or '.' or ':' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsRawTextElement(string name)
    {
        return name is "script" or "style";
    }

    private static void RequireValidElementName(string name)
    {
        if (!IsValidElementName(name))
        {
            throw new ArgumentException("The element name is not lowercase letters, digits and hyphens that start with a letter.", nameof(name));
        }
    }

    private static int Rank(string name)
    {
        return name == "id" ? 0 : name == "class" ? 1 : 2;
    }

    private void RequirePendingStartTag()
    {
        if (_pending is null)
        {
            throw new InvalidOperationException("An attribute can only be set right after an element was started.");
        }
    }

    private void RequireNewAttribute(string name)
    {
        if (!IsValidAttributeName(name))
        {
            throw new ArgumentException("The attribute name is not lowercase letters, digits and the characters _ . : - that start with a letter.", nameof(name));
        }

        if (name.StartsWith("on", StringComparison.Ordinal))
        {
            throw new ArgumentException("Event handler attributes are never written.", nameof(name));
        }

        foreach (KeyValuePair<string, string?> existing in _attributes)
        {
            if (string.Equals(existing.Key, name, StringComparison.Ordinal))
            {
                throw new ArgumentException("The attribute is already set on this element.", nameof(name));
            }
        }
    }

    private void RequireContentAllowed(string what)
    {
        if (_open.Count == 0)
        {
            return;
        }

        string parent = _open.Peek();
        if (s_voidElements.Contains(parent))
        {
            throw new InvalidOperationException("A void element cannot have content, but " + what + " was written inside <" + parent + ">.");
        }

        if (IsRawTextElement(parent) && what != "raw text")
        {
            throw new InvalidOperationException("A " + parent + " element holds raw text only, but " + what + " was written inside it.");
        }
    }

    // Writes the start tag that has been collecting attributes: name, then id, class and the rest in ordinal order.
    private void FlushStartTag()
    {
        if (_pending is not { } name)
        {
            return;
        }

        _pending = null;
        _attributes.Sort(static (a, b) =>
        {
            int byRank = Rank(a.Key).CompareTo(Rank(b.Key));
            return byRank != 0 ? byRank : string.CompareOrdinal(a.Key, b.Key);
        });

        _text.Write('<');
        _text.Write(name);
        foreach (KeyValuePair<string, string?> attribute in _attributes)
        {
            _text.Write(' ');
            _text.Write(attribute.Key);
            if (attribute.Value is { } value)
            {
                _text.Write("=\"");
                _text.Write(value);
                _text.Write('"');
            }
        }

        _text.Write('>');
        _attributes.Clear();
    }
}
