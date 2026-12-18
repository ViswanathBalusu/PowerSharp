// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The strict parser of the element ref grammar (spec 38 section 4.1, FR-AIX-001, FR-AIX-210). It reads the text once, left to right,
/// without backtracking and without regular expressions; a successful parse allocates the ref, its step array and the strings of node
/// keys, image hashes and theme names, nothing else.
/// </summary>
/// <remarks>
/// <para>
/// The parser accepts exactly the canonical form: case-sensitive ASCII names, decimal numbers without leading zeros or signs, lowercase
/// image hashes, no whitespace. So every accepted text is its own canonical form and <c>Parse(text).ToString() == text</c>. Input
/// aliases (<c>slide#3</c>, <c>shape[name="…"]</c>) are not part of this grammar; the alias layer rewrites them (T38.01.03).
/// </para>
/// <para>
/// The parser is context-free: it does not check that a step may follow its parent (a <c>point</c> under a <c>shape</c>, say) or that a
/// range follows a text step. Those are resolution errors (spec 38 section 4.2), because area chapters register their steps under parents
/// the grammar does not fix.
/// </para>
/// </remarks>
internal static class RefParser
{
    private const string ScopeList = "deck, slide:<id>, layout:<id>, master:<id>, notes:<id>, notesMaster, handoutMaster, section:<id>, image:<hash> or theme:<name>";

    /// <summary>Parses a ref.</summary>
    /// <param name="text">The text.</param>
    /// <param name="source">The same text as a string when the caller has one, so the ref keeps it as its canonical text; otherwise <see langword="null"/>.</param>
    /// <param name="result">The ref, or <see langword="null"/> on failure.</param>
    /// <param name="error">The error, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> when the text is an element ref.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, string? source, [NotNullWhen(true)] out ElementRef? result, [NotNullWhen(false)] out RefSyntaxError? error)
    {
        Debug.Assert(source is null || text.SequenceEqual(source), "The source is the text.");
        result = null;
        var reader = new Reader(text);
        if (!TryReadScope(ref reader, out RefScope scope))
        {
            error = reader.Error!;
            return false;
        }

        // A '/' occurs only between steps: no key, hash or name may contain one, and nothing may follow the range.
        int stepCount = text[reader.Position..].Count('/');
        RefStep[] steps = stepCount == 0 ? [] : new RefStep[stepCount];
        int count = 0;
        RefRange? range = null;
        while (!reader.AtEnd)
        {
            char c = reader.Current;
            if (c == '/')
            {
                reader.Position++;
                if (!TryReadStep(ref reader, out steps[count]))
                {
                    error = reader.Error!;
                    return false;
                }

                count++;
            }
            else if (c == '@')
            {
                reader.Position++;
                if (!TryReadRange(ref reader, out RefRange parsed))
                {
                    error = reader.Error!;
                    return false;
                }

                if (!reader.AtEnd)
                {
                    error = new RefSyntaxError(reader.Position, "expected the end of the ref after the range" + reader.Found());
                    return false;
                }

                range = parsed;
            }
            else
            {
                error = new RefSyntaxError(reader.Position, "expected '/' and a step, '@' and a range, or the end of the ref" + reader.Found());
                return false;
            }
        }

        Debug.Assert(count == stepCount, "Every '/' starts a step.");
        result = ElementRef.CreateParsed(scope, steps, range, source ?? new string(text));
        error = null;
        return true;
    }

    private static bool TryReadScope(ref Reader reader, out RefScope scope)
    {
        scope = default;
        int start = reader.Position;
        ReadOnlySpan<char> word = reader.ReadWhile(RefGrammar.IsLetter);
        if (word.IsEmpty)
        {
            return reader.AtEnd
                ? reader.Fail(start, "the ref is empty; expected a scope: " + ScopeList)
                : reader.Fail(start, "expected a scope (" + ScopeList + ")" + reader.Found());
        }

        if (!RefGrammar.TryFindScope(word, out RefScopeKind kind))
        {
            return reader.Fail(start, "unknown scope '" + MessageText.Sanitize(word) + "'; expected " + ScopeList + " (names are case-sensitive)");
        }

        string name = RefGrammar.NameOf(kind);
        if (RefGrammar.HasId(kind))
        {
            if (!reader.TryExpectColon(name, "id"))
            {
                return false;
            }

            if (!TryReadNumber(ref reader, uint.MaxValue, RefGrammar.MaxIdText, name, "id", out uint id))
            {
                return false;
            }

            scope = RefScope.CreateUnchecked(kind, id, null);
            return true;
        }

        if (kind == RefScopeKind.Image)
        {
            if (!reader.TryExpectColon(name, "hash"))
            {
                return false;
            }

            int at = reader.Position;
            ReadOnlySpan<char> hash = reader.ReadWhile(char.IsAsciiLetterOrDigit);
            if (hash.IsEmpty)
            {
                return reader.Fail(at, "expected the image hash, 8 to 64 lowercase hexadecimal digits" + reader.Found());
            }

            for (int i = 0; i < hash.Length; i++)
            {
                if (!RefGrammar.IsLowerHex(hash[i]))
                {
                    return reader.Fail(at + i, "the image hash has '" + hash[i] + "'; it is 8 to 64 lowercase hexadecimal digits (0-9, a-f)");
                }
            }

            if (hash.Length is < RefGrammar.MinImageHashLength or > RefGrammar.MaxImageHashLength)
            {
                return reader.Fail(at, "the image hash has " + hash.Length.ToString(CultureInfo.InvariantCulture) + " digits; it has 8 to 64");
            }

            scope = RefScope.CreateUnchecked(kind, 0, new string(hash));
            return true;
        }

        if (kind == RefScopeKind.Theme)
        {
            if (!reader.TryExpectColon(name, "name"))
            {
                return false;
            }

            int at = reader.Position;
            ReadOnlySpan<char> theme = reader.ReadWhile(RefGrammar.IsThemeNameChar);
            if (theme.IsEmpty)
            {
                return reader.Fail(at, "expected the theme name: ASCII letters, digits, '-', '_' and '.'" + reader.Found());
            }

            scope = RefScope.CreateUnchecked(kind, 0, new string(theme));
            return true;
        }

        if (!reader.AtEnd && reader.Current == ':')
        {
            return reader.Fail(reader.Position, "the scope '" + name + "' takes no argument");
        }

        scope = RefScope.CreateUnchecked(kind, 0, null);
        return true;
    }

    private static bool TryReadStep(ref Reader reader, out RefStep step)
    {
        step = default;
        int start = reader.Position;
        ReadOnlySpan<char> word = reader.ReadWhile(RefGrammar.IsLetter);
        if (word.IsEmpty)
        {
            return reader.Fail(start, "expected a step name after '/'" + reader.Found());
        }

        if (!RefGrammar.TryFindStep(word, out RefStepKind kind))
        {
            return reader.Fail(start, "unknown step '" + MessageText.Sanitize(word) + "' (names are case-sensitive)");
        }

        string name = RefGrammar.NameOf(kind);
        RefArgumentForm form = RefGrammar.FormOf(kind);
        if (form == RefArgumentForm.None)
        {
            if (!reader.AtEnd && reader.Current == ':')
            {
                return reader.Fail(reader.Position, "the step '" + name + "' takes no argument");
            }

            step = RefStep.CreateUnchecked(kind, 0, 0, null);
            return true;
        }

        switch (form)
        {
            case RefArgumentForm.Id:
                {
                    if (!reader.TryExpectColon(name, "id") || !TryReadNumber(ref reader, uint.MaxValue, RefGrammar.MaxIdText, name, "id", out uint id))
                    {
                        return false;
                    }

                    step = RefStep.CreateUnchecked(kind, id, 0, null);
                    return true;
                }

            case RefArgumentForm.Index:
                {
                    if (!reader.TryExpectColon(name, "index") || !TryReadNumber(ref reader, int.MaxValue, RefGrammar.MaxIndexText, name, "index", out uint index))
                    {
                        return false;
                    }

                    step = RefStep.CreateUnchecked(kind, index, 0, null);
                    return true;
                }

            case RefArgumentForm.Cell:
                {
                    if (!reader.TryExpectColon(name, "cell address r<row>c<column>"))
                    {
                        return false;
                    }

                    if (!reader.TryExpect('r', "expected 'r' and the zero-based row, as in cell:r0c2")
                        || !TryReadNumber(ref reader, int.MaxValue, RefGrammar.MaxIndexText, name, "row", out uint row)
                        || !reader.TryExpect('c', "expected 'c' and the zero-based column, as in cell:r0c2")
                        || !TryReadNumber(ref reader, int.MaxValue, RefGrammar.MaxIndexText, name, "column", out uint column))
                    {
                        return false;
                    }

                    step = RefStep.CreateUnchecked(kind, row, (int)column, null);
                    return true;
                }

            case RefArgumentForm.Key:
                {
                    if (!reader.TryExpectColon(name, "key"))
                    {
                        return false;
                    }

                    int at = reader.Position;
                    ReadOnlySpan<char> key = reader.ReadWhile(RefGrammar.IsKeyChar);
                    if (key.IsEmpty)
                    {
                        return reader.Fail(at, "expected the node key: ASCII letters, digits, '-', '{' and '}'" + reader.Found());
                    }

                    step = RefStep.CreateUnchecked(kind, 0, 0, new string(key));
                    return true;
                }

            case RefArgumentForm.Axis:
                {
                    if (!reader.TryExpectColon(name, "name"))
                    {
                        return false;
                    }

                    int at = reader.Position;
                    ReadOnlySpan<char> axis = reader.ReadWhile(RefGrammar.IsLetter);
                    string? known = RefGrammar.Find(RefGrammar.AxisNames, axis);
                    if (known is null)
                    {
                        return reader.Fail(
                            at,
                            (axis.IsEmpty ? "expected an axis name" : "unknown axis '" + MessageText.Sanitize(axis) + "'")
                                + "; expected category, value, secondaryValue, secondaryCategory or series");
                    }

                    step = RefStep.CreateUnchecked(kind, 0, 0, known);
                    return true;
                }

            default:
                {
                    Debug.Assert(form == RefArgumentForm.Direction, "The last form is the error-bar direction.");
                    if (!reader.TryExpectColon(name, "direction"))
                    {
                        return false;
                    }

                    int at = reader.Position;
                    ReadOnlySpan<char> direction = reader.ReadWhile(RefGrammar.IsLetter);
                    string? known = RefGrammar.Find(RefGrammar.Directions, direction);
                    if (known is null)
                    {
                        return reader.Fail(at, "expected the error-bar direction x or y" + (direction.IsEmpty ? reader.Found() : ", found '" + MessageText.Sanitize(direction) + "'"));
                    }

                    step = RefStep.CreateUnchecked(kind, 0, 0, known);
                    return true;
                }
        }
    }

    private static bool TryReadRange(ref Reader reader, out RefRange range)
    {
        range = default;
        if (!TryReadNumber(ref reader, int.MaxValue, RefGrammar.MaxIndexText, "range", "start", out uint start))
        {
            return false;
        }

        if (!reader.TryExpect('.', "expected '..' between the start and the end of the range") || !reader.TryExpect('.', "expected '..' between the start and the end of the range"))
        {
            return false;
        }

        int at = reader.Position;
        if (!TryReadNumber(ref reader, int.MaxValue, RefGrammar.MaxIndexText, "range", "end", out uint end))
        {
            return false;
        }

        if (end < start)
        {
            return reader.Fail(
                at,
                "the range end " + end.ToString(CultureInfo.InvariantCulture) + " is before its start " + start.ToString(CultureInfo.InvariantCulture)
                    + "; the end is exclusive and not less than the start");
        }

        range = new RefRange((int)start, (int)end);
        return true;
    }

    private static bool TryReadNumber(ref Reader reader, uint max, string maxText, string owner, string noun, out uint value)
    {
        value = 0;
        int start = reader.Position;
        ReadOnlySpan<char> digits = reader.ReadWhile(RefGrammar.IsDigit);
        if (digits.IsEmpty)
        {
            return reader.Fail(start, "expected the " + owner + " " + noun + " as decimal digits" + reader.Found());
        }

        if (digits.Length > 1 && digits[0] == '0')
        {
            return reader.Fail(start, "the " + owner + " " + noun + " has a leading zero; write numbers without leading zeros");
        }

        ulong accumulated = 0;
        foreach (char c in digits)
        {
            accumulated = (accumulated * 10) + (uint)(c - '0');
            if (accumulated > max)
            {
                return reader.Fail(start, "the " + owner + " " + noun + " is greater than " + maxText);
            }
        }

        value = (uint)accumulated;
        return true;
    }

    /// <summary>The position in the text and the first error.</summary>
    private ref struct Reader
    {
        private readonly ReadOnlySpan<char> _text;

        public Reader(ReadOnlySpan<char> text)
        {
            _text = text;
            Position = 0;
            Error = null;
        }

        public int Position { get; set; }

        public RefSyntaxError? Error { get; private set; }

        public readonly bool AtEnd => Position >= _text.Length;

        public readonly char Current => _text[Position];

        public bool Fail(int position, string message)
        {
            Error = new RefSyntaxError(position, message);
            return false;
        }

        public ReadOnlySpan<char> ReadWhile(Func<char, bool> isAllowed)
        {
            int start = Position;
            while (Position < _text.Length && isAllowed(_text[Position]))
            {
                Position++;
            }

            return _text[start..Position];
        }

        public bool TryExpect(char expected, string message)
        {
            if (Position < _text.Length && _text[Position] == expected)
            {
                Position++;
                return true;
            }

            return Fail(Position, message + Found());
        }

        public bool TryExpectColon(string name, string argument)
        {
            if (Position < _text.Length && _text[Position] == ':')
            {
                Position++;
                return true;
            }

            return Fail(Position, "expected ':' and the " + argument + " after '" + name + "'" + Found());
        }

        /// <summary>Describes what is at the current position, for the end of a message.</summary>
        /// <returns><c>, but the ref ends</c> or <c>, found 'x'</c> with the character made safe.</returns>
        public readonly string Found()
        {
            if (Position >= _text.Length)
            {
                return ", but the ref ends";
            }

            int length = char.IsHighSurrogate(_text[Position]) && Position + 1 < _text.Length && char.IsLowSurrogate(_text[Position + 1]) ? 2 : 1;
            return ", found '" + MessageText.Sanitize(_text.Slice(Position, length)) + "'";
        }
    }
}
