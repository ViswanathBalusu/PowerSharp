// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Parsing;

/// <content>
/// Formulas between two pairs of dollar signs (spec 40 FR-ENH-063), which CommonMark does not know. Such a formula begins at the start of a line and ends at the end of the same or of a later line; a blank line
/// cannot be in it. Dollar signs that nothing closes are text.
/// </content>
internal sealed partial class BlockParser
{
    private const string MathMark = "$$";

    private bool TryStartMath()
    {
        if (!_math || _indented || !LineFrom(_nextNonspace).StartsWith(MathMark, StringComparison.Ordinal))
        {
            return false;
        }

        int start = _nextNonspace + MathMark.Length;
        ReadOnlySpan<char> rest = LineFrom(start).TrimEnd(" \t");
        int mark = rest.IndexOf(MathMark, StringComparison.Ordinal);
        bool closes = mark > 0 && mark == rest.Length - MathMark.Length;
        if (!closes && (mark >= 0 || !MathCloses()))
        {
            return false;
        }

        CloseUnmatchedBlocks();
        BlockState block = AddChild(BlockKind.Math, _nextNonspace);
        block.IsClosed = closes;
        block.Lines = [new LineSlice(_lineNumber, start + 1, _lineStart + start, closes ? mark : rest.Length, 0)];
        Attach(block, new MathBlockNode(SourceSpan.None));
        AdvanceNextNonspace();
        AdvanceOffset(_lineLength - _offset, false);
        return true;
    }

    private int ContinueMath(BlockState block)
    {
        if (_blank || block.IsClosed)
        {
            return 1;
        }

        ReadOnlySpan<char> rest = LineFrom(_offset);
        if (!EndsMath(rest))
        {
            return 0;
        }

        block.Lines!.Add(new LineSlice(_lineNumber, _offset + 1, _lineStart + _offset, rest.IndexOf(MathMark, StringComparison.Ordinal), 0));
        TouchChain(block);
        Finalize(block);
        return 2;
    }

    // Whether a line before the next blank one ends a formula. The answer holds for every line up to the one that gave it, so no line is read twice.
    private bool MathCloses()
    {
        int position = _lineStart + _lineLength;
        if (position < _mathScanEnd)
        {
            return _mathScanFound;
        }

        _mathScanFound = false;
        while (position < _text.Length)
        {
            position += _text[position] == '\r' && position + 1 < _text.Length && _text[position + 1] == '\n' ? 2 : 1;
            int length = _text.AsSpan(position).IndexOfAny('\r', '\n');
            ReadOnlySpan<char> line = length < 0 ? _text.AsSpan(position) : _text.AsSpan(position, length);
            if (EndsMath(line))
            {
                _mathScanFound = true;
                break;
            }

            if (line.Trim(" \t").IsEmpty)
            {
                break;
            }

            position += line.Length;
        }

        _mathScanEnd = position;
        return _mathScanFound;
    }

    private static bool EndsMath(ReadOnlySpan<char> line)
    {
        line = line.TrimEnd(" \t");
        int mark = line.IndexOf(MathMark, StringComparison.Ordinal);
        return mark >= 0 && mark == line.Length - MathMark.Length;
    }
}
