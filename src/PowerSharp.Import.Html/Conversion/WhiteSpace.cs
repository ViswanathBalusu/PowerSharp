// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Import.Html;

/// <summary>A piece of a paragraph: text with one formatting, or a line break.</summary>
/// <param name="Format">The formatting of the element that has the text.</param>
/// <param name="Text">The text, or <see langword="null"/> for a line break.</param>
internal readonly record struct HtmlInline(InlineFormat Format, string? Text);

/// <summary>
/// Collects the text of one paragraph and processes its white space as CSS Text Module Level 3 section 4 says (FR-IMP-361): collapsible white space becomes one
/// space, also across elements, and none is left at the start and end of a line; preserved white space stays, tabs as tab characters and line feeds as line
/// breaks (FR-IMP-362).
/// </summary>
/// <remarks>
/// A line break at the end of a paragraph is dropped, because the box of a browser has no line after it: <c>&lt;p&gt;a&lt;br&gt;&lt;/p&gt;</c> is one line, and
/// <c>&lt;p&gt;&lt;br&gt;&lt;/p&gt;</c> an empty one. U+2028 and U+2029 are line breaks. Characters that XML 1.0 has no place for are dropped, unpaired surrogates become U+FFFD.
/// </remarks>
internal sealed class WhiteSpace
{
    private readonly List<HtmlInline> _items = [];
    private readonly StringBuilder _text = new();
    private InlineFormat? _format;
    private InlineFormat? _space;
    private bool _atLineStart = true;

    /// <summary>Gets a value indicating whether the paragraph has no content yet.</summary>
    internal bool IsEmpty => _items.Count == 0 && _text.Length == 0;

    /// <summary>Appends the text of a text node.</summary>
    /// <param name="text">The text.</param>
    /// <param name="format">The formatting, with the <c>white-space</c> value.</param>
    internal void Append(string text, InlineFormat format)
    {
        WhiteSpaceKind kind = format.Style.WhiteSpace;
        bool keepsSpaces = kind is WhiteSpaceKind.Pre or WhiteSpaceKind.PreWrap or WhiteSpaceKind.BreakSpaces;
        bool keepsBreaks = keepsSpaces || kind == WhiteSpaceKind.PreLine;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            switch (c)
            {
                case ' ' or '\t' or '\f' when !keepsSpaces:
                case '\n' or '\r' when !keepsBreaks:
                    AppendSpace(format);
                    break;
                case '\n':
                case '\u2028' or '\u2029':
                    AppendBreak(format);
                    break;
                case '\r':
                    // A line feed after it is the same break. The tokenizer leaves only the characters that a reference wrote.
                    if (i + 1 >= text.Length || text[i + 1] != '\n')
                    {
                        AppendBreak(format);
                    }

                    break;
                case '\f':
                    Add(' ', format);
                    break;
                case '\t':
                    Add(c, format);
                    break;
                case < ' ' or '\uFFFE' or '\uFFFF':
                    break;
                default:
                    if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                    {
                        Add(c, format);
                        _text.Append(text[++i]);
                    }
                    else
                    {
                        Add(char.IsSurrogate(c) ? '\uFFFD' : c, format);
                    }

                    break;
            }
        }
    }

    /// <summary>Appends collapsible white space: it is there only between two other characters of a line.</summary>
    /// <param name="format">The formatting of the space.</param>
    internal void AppendSpace(InlineFormat format)
    {
        if (!_atLineStart)
        {
            _space ??= format;
        }
    }

    /// <summary>Appends a line break. Collapsible spaces around it are removed.</summary>
    /// <param name="format">The formatting of the break.</param>
    internal void AppendBreak(InlineFormat format)
    {
        _space = null;
        CloseText();
        _items.Add(new HtmlInline(format, null));
        _atLineStart = true;
    }

    /// <summary>Appends the tab character between two cells. Collapsible spaces around it are removed.</summary>
    /// <param name="format">The formatting of the tab.</param>
    internal void AppendCellTab(InlineFormat format)
    {
        _space = null;
        Add('\t', format);
        _atLineStart = true;
    }

    /// <summary>Ends the paragraph and starts the next one.</summary>
    /// <returns>The content, or <see langword="null"/> when the paragraph has none. A paragraph of one line break has empty content.</returns>
    internal IReadOnlyList<HtmlInline>? Finish()
    {
        _space = null;
        _atLineStart = true;
        CloseText();
        _format = null;
        if (_items.Count == 0)
        {
            return null;
        }

        int count = _items[^1].Text is null ? _items.Count - 1 : _items.Count;
        HtmlInline[] result = [.. _items[..count]];
        _items.Clear();
        TextCase.Apply(result);
        return result;
    }

    private void Add(char c, InlineFormat format)
    {
        if (_space is { } space)
        {
            _space = null;
            Switch(space);
            _text.Append(' ');
        }

        Switch(format);
        _text.Append(c);
        _atLineStart = false;
    }

    private void Switch(InlineFormat format)
    {
        if (!ReferenceEquals(_format, format))
        {
            CloseText();
            _format = format;
        }
    }

    private void CloseText()
    {
        if (_text.Length > 0)
        {
            _items.Add(new HtmlInline(_format!, _text.ToString()));
            _text.Clear();
        }
    }
}
