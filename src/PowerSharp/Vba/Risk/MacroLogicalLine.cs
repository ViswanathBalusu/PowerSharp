// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Vba.Risk;

/// <summary>A string literal of a logical line: where its opening quote is and how long it is, quotes included.</summary>
/// <param name="Start">The offset of the opening quote.</param>
/// <param name="Length">The length including the quotes; an unterminated literal runs to the end of the line.</param>
/// <param name="Terminated">Whether the closing quote is present.</param>
internal readonly record struct MacroLiteral(int Start, int Length, bool Terminated);

/// <summary>
/// One statement line as the rules see it: the code of one physical line, or of several that are joined by line continuations, without
/// comments. It offers the text, the same text with the inside of string literals blanked (so that a word inside a string is never matched
/// as code) and the string literals. The scanner reuses one instance for a whole module, so scanning allocates per module, not per line.
/// </summary>
internal sealed class MacroLogicalLine
{
    private readonly List<MacroLiteral> _literals = [];
    private readonly List<(int Offset, int Line)> _segments = [];
    private ReadOnlyMemory<char> _text;
    private char[] _joined = [];
    private char[] _blanked = [];
    private ReadOnlyMemory<char> _masked;
    private int _joinedLength;
    private bool _isJoined;

    /// <summary>Gets the number of physical lines that were added.</summary>
    internal int PhysicalLines => _segments.Count;

    /// <summary>Gets the code text of the line.</summary>
    internal ReadOnlySpan<char> Text => _text.Span;

    /// <summary>Gets the code text with the inside of every string literal replaced by spaces; the quotes stay.</summary>
    internal ReadOnlySpan<char> Masked => _masked.Span;

    /// <summary>Gets the string literals in order of their position.</summary>
    internal IReadOnlyList<MacroLiteral> Literals => _literals;

    /// <summary>Gets a value indicating whether the line has no code.</summary>
    internal bool IsBlank
    {
        get
        {
            foreach (char c in Text)
            {
                if (c is not (' ' or '\t'))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>Empties the line for the next statement.</summary>
    internal void Reset()
    {
        _text = default;
        _masked = default;
        _joinedLength = 0;
        _isJoined = false;
        _literals.Clear();
        _segments.Clear();
    }

    /// <summary>Adds the code of one physical line: the first one is used in place, further ones are joined with one space.</summary>
    /// <param name="source">The whole source text.</param>
    /// <param name="start">The offset of the code in <paramref name="source"/>.</param>
    /// <param name="length">The length of the code.</param>
    /// <param name="line">The 1-based number of the physical line.</param>
    internal void Add(string source, int start, int length, int line)
    {
        if (_segments.Count == 0)
        {
            _text = source.AsMemory(start, length);
            _segments.Add((0, line));
            return;
        }

        if (!_isJoined)
        {
            _joinedLength = 0;
            Append(_text.Span);
            _isJoined = true;
        }

        _segments.Add((_joinedLength + 1, line));
        Append(" ");
        Append(source.AsSpan(start, length));
        _text = _joined.AsMemory(0, _joinedLength);
    }

    /// <summary>Returns the 1-based physical line that holds the character at <paramref name="offset"/>.</summary>
    /// <param name="offset">An offset into <see cref="Text"/>.</param>
    /// <returns>The line number.</returns>
    internal int LineAt(int offset)
    {
        int result = _segments[0].Line;
        for (int i = 1; i < _segments.Count && _segments[i].Offset <= offset; i++)
        {
            result = _segments[i].Line;
        }

        return result;
    }

    /// <summary>Finds the literal that starts at <paramref name="offset"/>, using binary search.</summary>
    /// <param name="offset">The offset of an opening quote.</param>
    /// <param name="literal">The literal.</param>
    /// <returns><see langword="true"/> when a literal starts there.</returns>
    internal bool TryGetLiteralAt(int offset, out MacroLiteral literal)
    {
        int low = 0;
        int high = _literals.Count - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            MacroLiteral candidate = _literals[middle];
            if (candidate.Start == offset)
            {
                literal = candidate;
                return true;
            }

            if (candidate.Start < offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        literal = default;
        return false;
    }

    /// <summary>Returns the text of a literal without its quotes (doubled quotes stay doubled).</summary>
    /// <param name="literal">The literal.</param>
    /// <returns>The content.</returns>
    internal ReadOnlySpan<char> ContentOf(MacroLiteral literal)
    {
        int length = literal.Length - (literal.Terminated ? 2 : 1);
        return Text.Slice(literal.Start + 1, length);
    }

    /// <summary>Finds the string literals and builds <see cref="Masked"/>. Call it once after the last <see cref="Add"/>.</summary>
    internal void Prepare()
    {
        _literals.Clear();
        ReadOnlySpan<char> text = Text;
        if (text.IndexOf('"') < 0)
        {
            _masked = _text;
            return;
        }

        if (_blanked.Length < text.Length)
        {
            _blanked = new char[text.Length];
        }

        text.CopyTo(_blanked);
        int i = 0;
        while (i < text.Length)
        {
            if (text[i] != '"')
            {
                i++;
                continue;
            }

            int start = i;
            i++;
            bool terminated = false;
            while (i < text.Length)
            {
                if (text[i] == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        _blanked[i] = ' ';
                        _blanked[i + 1] = ' ';
                        i += 2;
                        continue;
                    }

                    terminated = true;
                    break;
                }

                _blanked[i] = ' ';
                i++;
            }

            int end = terminated ? i + 1 : text.Length;
            _literals.Add(new MacroLiteral(start, end - start, terminated));
            i = end;
        }

        _masked = _blanked.AsMemory(0, text.Length);
    }

    private void Append(ReadOnlySpan<char> value)
    {
        int needed = _joinedLength + value.Length;
        if (_joined.Length < needed)
        {
            // Doubling bounds the copies; the size is that of text that already exists in memory (FR-VBA-181).
            Array.Resize(ref _joined, Math.Max(needed, Math.Min(_joined.Length * 2, int.MaxValue / 2)));
        }

        value.CopyTo(_joined.AsSpan(_joinedLength));
        _joinedLength = needed;
    }
}
