// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Import.Markdown.Parsing;

/// <summary>One line of the source, without its line ending.</summary>
/// <param name="Number">The 1-based line number.</param>
/// <param name="Start">The index of the first character of the line in <see cref="LineReader.Text"/>.</param>
/// <param name="Length">The number of UTF-16 code units of the line, without the line ending.</param>
internal readonly record struct SourceLine(int Number, int Start, int Length);

/// <summary>
/// Splits a Markdown source into lines (CommonMark 0.31.2, section 2.1): a line ends at <c>\n</c>, <c>\r</c> or
/// <c>\r\n</c>, and a source that ends with a line ending has no extra empty line.
/// </summary>
/// <remarks>
/// A byte order mark (U+FEFF) at the very start is skipped and is not counted: column 1 of line 1 is the first
/// character after it. NUL characters are replaced with U+FFFD (section 2.3), which keeps every column. Reading
/// does not copy the source except for that replacement, and it takes time linear in the length of the source.
/// </remarks>
internal sealed class LineReader
{
    private int _position;
    private int _lineNumber;

    /// <summary>Creates a reader.</summary>
    /// <param name="text">The Markdown source.</param>
    public LineReader(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Text = text.Contains('\0', StringComparison.Ordinal) ? text.Replace('\0', '�') : text;
        _position = Text.Length > 0 && Text[0] == '﻿' ? 1 : 0;
    }

    /// <summary>Gets the source after the NUL replacement; the <see cref="SourceLine.Start"/> of lines index into it.</summary>
    public string Text { get; }

    /// <summary>Reads the next line.</summary>
    /// <param name="line">The line.</param>
    /// <returns><see langword="false"/> when the source is used up.</returns>
    public bool TryReadLine(out SourceLine line)
    {
        if (_position >= Text.Length)
        {
            line = default;
            return false;
        }

        int start = _position;
        int end = Text.AsSpan(start).IndexOfAny('\n', '\r');
        int length;
        if (end < 0)
        {
            length = Text.Length - start;
            _position = Text.Length;
        }
        else
        {
            length = end;
            int terminator = start + end;
            _position = terminator + 1;
            if (Text[terminator] == '\r' && _position < Text.Length && Text[_position] == '\n')
            {
                _position++;
            }
        }

        _lineNumber++;
        line = new SourceLine(_lineNumber, start, length);
        return true;
    }
}
